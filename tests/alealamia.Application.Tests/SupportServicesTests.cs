using alealamia.Application.DTOs.Support;
using alealamia.Application.Interfaces.Repositories;
using alealamia.Application.Services;
using alealamia.Domain.Entities;
using alealamia.Domain.Enums;
using NSubstitute;
using Task = System.Threading.Tasks.Task;

namespace alealamia.Application.Tests;

public class SupportServicesTests
{
    private readonly ISupportTicketRepository _ticketRepository = Substitute.For<ISupportTicketRepository>();
    private readonly ISupportMessageRepository _messageRepository = Substitute.For<ISupportMessageRepository>();
    private readonly IUnitOfWork _uow = Substitute.For<IUnitOfWork>();
    private readonly SupportTicketService _tickets;
    private readonly SupportMessageService _messages;

    public SupportServicesTests()
    {
        _tickets = new SupportTicketService(_ticketRepository, _messageRepository, _uow);
        _messages = new SupportMessageService(_messageRepository, _ticketRepository, _uow);
    }

    private static CreateSupportTicketDto NewTicket(string subject = "Help", string message = "It broke")
        => new() { CreatedByUserId = "user-1", Subject = subject, InitialMessage = message, Priority = SupportPriority.Low };

    [Fact]
    public async Task CreateTicket_StartsOpen_WithTheFirstMessageInside()
    {
        SupportTicket? saved = null;
        await _ticketRepository.AddAsync(Arg.Do<SupportTicket>(t => saved = t));

        var dto = await _tickets.CreateAsync(NewTicket(" Help ", " It broke "));

        Assert.Equal(SupportTicketStatus.Open, dto.Status);
        Assert.Equal("Help", dto.Subject);
        var message = Assert.Single(saved!.SupportMessages);
        Assert.Equal("It broke", message.MessageText);
        Assert.Equal("user-1", message.SenderUserId);
        await _uow.Received(1).CompleteAsync();
    }

    [Theory]
    [InlineData("", "text")]
    [InlineData("   ", "text")]
    [InlineData("Subject", "")]
    [InlineData("Subject", "   ")]
    public async Task CreateTicket_NeedsASubjectAndAMessage(string subject, string message)
    {
        await Assert.ThrowsAsync<ArgumentException>(() => _tickets.CreateAsync(NewTicket(subject, message)));

        await _uow.DidNotReceive().CompleteAsync();
    }

    [Fact]
    public async Task CreateTicket_SubjectOver200Characters_IsRefused()
        => await Assert.ThrowsAsync<ArgumentException>(() => _tickets.CreateAsync(NewTicket(new string('x', 201))));

    [Fact]
    public async Task UpdateStatus_ToClosed_SetsTheClosingTime()
    {
        var ticket = new SupportTicket { Id = 1, Status = SupportTicketStatus.InProgress };
        _ticketRepository.GetByIdAsync(1).Returns(ticket);

        var dto = await _tickets.UpdateStatusAsync(1, new UpdateSupportTicketStatusDto { Status = SupportTicketStatus.Closed });

        Assert.Equal(SupportTicketStatus.Closed, dto.Status);
        Assert.NotNull(dto.ClosedAt);
    }

    [Fact]
    public async Task UpdateStatus_AClosedTicketCannotBeChanged()
    {
        _ticketRepository.GetByIdAsync(1).Returns(new SupportTicket { Id = 1, Status = SupportTicketStatus.Closed });

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            _tickets.UpdateStatusAsync(1, new UpdateSupportTicketStatusDto { Status = SupportTicketStatus.Open }));
    }

    [Fact]
    public async Task UpdateStatus_APriorityChange_IsApplied()
    {
        var ticket = new SupportTicket { Id = 1, Status = SupportTicketStatus.Open, Priority = SupportPriority.Low };
        _ticketRepository.GetByIdAsync(1).Returns(ticket);

        var dto = await _tickets.UpdateStatusAsync(1, new UpdateSupportTicketStatusDto { Status = SupportTicketStatus.InProgress, Priority = SupportPriority.Urgent });

        Assert.Equal(SupportPriority.Urgent, dto.Priority);
    }

    [Fact]
    public async Task UpdateStatus_OfAMissingTicket_IsNotFound()
    {
        _ticketRepository.GetByIdAsync(404).Returns((SupportTicket?)null);

        await Assert.ThrowsAsync<KeyNotFoundException>(() =>
            _tickets.UpdateStatusAsync(404, new UpdateSupportTicketStatusDto { Status = SupportTicketStatus.Closed }));
    }

    [Fact]
    public async Task GetDetails_ReturnsTheTicketWithItsMessages()
    {
        _ticketRepository.GetByIdAsync(1).Returns(new SupportTicket { Id = 1, Subject = "Help" });
        _messageRepository.GetByTicketIdAsync(1).Returns(new[] { new SupportMessage { Id = 5, SupportTicketId = 1, MessageText = "Hi" } });

        var details = await _tickets.GetDetailsAsync(1);

        Assert.Equal("Help", details!.Subject);
        Assert.Equal("Hi", Assert.Single(details.Messages).MessageText);
    }

    [Fact]
    public async Task GetDetails_OfAMissingTicket_IsNull()
    {
        _ticketRepository.GetByIdAsync(404).Returns((SupportTicket?)null);

        Assert.Null(await _tickets.GetDetailsAsync(404));
    }

    [Fact]
    public async Task SendMessage_AddsItToAnOpenTicket()
    {
        _ticketRepository.GetByIdAsync(1).Returns(new SupportTicket { Id = 1, Status = SupportTicketStatus.Open });

        var message = await _messages.SendAsync(new CreateSupportMessageDto { SupportTicketId = 1, SenderUserId = "user-1", MessageText = " Thanks ", FileIds = new List<int> { 3, 3, 4 } });

        Assert.Equal("Thanks", message.MessageText);
        Assert.Equal(new[] { 3, 4 }, message.Files.Select(f => f.FileId));
        await _uow.Received(1).CompleteAsync();
    }

    [Fact]
    public async Task SendMessage_ToAClosedTicket_IsRefused()
    {
        _ticketRepository.GetByIdAsync(1).Returns(new SupportTicket { Id = 1, Status = SupportTicketStatus.Closed });

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            _messages.SendAsync(new CreateSupportMessageDto { SupportTicketId = 1, SenderUserId = "user-1", MessageText = "Hello" }));
    }

    [Fact]
    public async Task SendMessage_NeedsText_AndAnExistingTicket()
    {
        await Assert.ThrowsAsync<ArgumentException>(() =>
            _messages.SendAsync(new CreateSupportMessageDto { SupportTicketId = 1, SenderUserId = "user-1", MessageText = "  " }));

        _ticketRepository.GetByIdAsync(404).Returns((SupportTicket?)null);
        await Assert.ThrowsAsync<KeyNotFoundException>(() =>
            _messages.SendAsync(new CreateSupportMessageDto { SupportTicketId = 404, SenderUserId = "user-1", MessageText = "Hello" }));
    }
}
