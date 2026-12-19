using alealamia.Application.DTOs.Files;
using alealamia.Application.DTOs.Support;
using alealamia.Application.Interfaces.Services;
using alealamia.Application.Services;
using alealamia.Domain.Enums;
using NSubstitute;

namespace alealamia.Application.Tests;

public class SupportDeskServiceTests
{
    private readonly ISupportTicketService _tickets = Substitute.For<ISupportTicketService>();
    private readonly ISupportMessageService _messages = Substitute.For<ISupportMessageService>();
    private readonly IFileService _files = Substitute.For<IFileService>();
    private readonly SupportDeskService _desk;

    public SupportDeskServiceTests()
    {
        _desk = new SupportDeskService(_tickets, _messages, _files);
        _messages.SendAsync(Arg.Any<CreateSupportMessageDto>()).Returns(call => new SupportMessageDto { Id = 1, MessageText = call.Arg<CreateSupportMessageDto>().MessageText });
        _tickets.UpdateStatusAsync(Arg.Any<int>(), Arg.Any<UpdateSupportTicketStatusDto>()).Returns(call => new SupportTicketDto { Id = call.ArgAt<int>(0), Status = call.Arg<UpdateSupportTicketStatusDto>().Status });
    }

    private void GivenTicket(string owner = "user-1", SupportTicketStatus status = SupportTicketStatus.Open)
        => _tickets.GetDetailsAsync(10).Returns(new SupportTicketDetailsDto { Id = 10, CreatedByUserId = owner, Status = status });

    private static SupportReplyRequest Reply(string text = "Hello", params int[] files) => new() { MessageText = text, FileIds = files.ToList() };

    [Fact]
    public async Task Open_UsesTheSignedInUserAsTheOwner()
    {
        _tickets.CreateAsync(Arg.Any<CreateSupportTicketDto>()).Returns(new SupportTicketDto { Id = 10 });

        await _desk.OpenAsync("user-1", new OpenSupportTicketRequest { Subject = "Help", Priority = SupportPriority.High, InitialMessage = "It broke" });

        await _tickets.Received(1).CreateAsync(Arg.Is<CreateSupportTicketDto>(d =>
            d.CreatedByUserId == "user-1" && d.Subject == "Help" && d.Priority == SupportPriority.High && d.InitialMessage == "It broke"));
    }

    [Fact]
    public async Task Get_TheOwnerSeesTheirTicket()
    {
        GivenTicket("user-1");

        Assert.NotNull(await _desk.GetAsync(10, "user-1", isAdmin: false));
    }

    [Fact]
    public async Task Get_SomeoneElse_SeesNothing()
    {
        GivenTicket("user-1");

        Assert.Null(await _desk.GetAsync(10, "user-2", isAdmin: false));
    }

    [Fact]
    public async Task Get_AnAdminSeesEveryTicket()
    {
        GivenTicket("user-1");

        Assert.NotNull(await _desk.GetAsync(10, "admin-1", isAdmin: true));
    }

    [Fact]
    public async Task Get_AMissingTicket_IsNull()
    {
        _tickets.GetDetailsAsync(99).Returns((SupportTicketDetailsDto?)null);

        Assert.Null(await _desk.GetAsync(99, "admin-1", isAdmin: true));
    }

    [Fact]
    public async Task Reply_FromTheOwner_UsesTheirIdAsTheSender_AndDoesNotChangeTheStatus()
    {
        GivenTicket("user-1");

        await _desk.ReplyAsync(10, "user-1", isAdmin: false, Reply("More details"));

        await _messages.Received(1).SendAsync(Arg.Is<CreateSupportMessageDto>(m => m.SupportTicketId == 10 && m.SenderUserId == "user-1" && m.MessageText == "More details"));
        await _tickets.DidNotReceiveWithAnyArgs().UpdateStatusAsync(default, default!);
    }

    [Fact]
    public async Task Reply_FromSomeoneElse_IsNotFound_AndSendsNothing()
    {
        GivenTicket("user-1");

        await Assert.ThrowsAsync<KeyNotFoundException>(() => _desk.ReplyAsync(10, "user-2", isAdmin: false, Reply()));

        await _messages.DidNotReceiveWithAnyArgs().SendAsync(default!);
    }

    [Fact]
    public async Task Reply_TheFirstAnswerFromTheTeam_MovesAnOpenTicketToInProgress()
    {
        GivenTicket("user-1", SupportTicketStatus.Open);

        await _desk.ReplyAsync(10, "admin-1", isAdmin: true, Reply("On it"));

        await _tickets.Received(1).UpdateStatusAsync(10, Arg.Is<UpdateSupportTicketStatusDto>(d => d.Status == SupportTicketStatus.InProgress));
    }

    [Fact]
    public async Task Reply_FromTheTeam_LeavesAnInProgressTicketAlone()
    {
        GivenTicket("user-1", SupportTicketStatus.InProgress);

        await _desk.ReplyAsync(10, "admin-1", isAdmin: true, Reply("Still working"));

        await _tickets.DidNotReceiveWithAnyArgs().UpdateStatusAsync(default, default!);
    }

    [Fact]
    public async Task Reply_WithAFileTheSenderUploaded_AttachesIt()
    {
        GivenTicket("user-1");
        _files.GetByIdAsync(5).Returns(new FileDetailsDto { Id = 5, UploadedByUserId = "user-1" });

        await _desk.ReplyAsync(10, "user-1", isAdmin: false, Reply("See file", 5, 5));

        await _messages.Received(1).SendAsync(Arg.Is<CreateSupportMessageDto>(m => m.FileIds.SequenceEqual(new[] { 5 })));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Reply_WithAFileThatIsMissingOrNotTheirs_IsRefused(bool exists)
    {
        GivenTicket("user-1");
        _files.GetByIdAsync(5).Returns(exists ? new FileDetailsDto { Id = 5, UploadedByUserId = "someone-else" } : null);

        await Assert.ThrowsAsync<ArgumentException>(() => _desk.ReplyAsync(10, "user-1", isAdmin: false, Reply("See file", 5)));

        await _messages.DidNotReceiveWithAnyArgs().SendAsync(default!);
    }

    [Fact]
    public async Task Close_ByTheOwner_ClosesTheTicket()
    {
        GivenTicket("user-1");

        var closed = await _desk.CloseAsync(10, "user-1", isAdmin: false);

        Assert.Equal(SupportTicketStatus.Closed, closed.Status);
    }

    [Fact]
    public async Task Close_BySomeoneElse_IsNotFound()
    {
        GivenTicket("user-1");

        await Assert.ThrowsAsync<KeyNotFoundException>(() => _desk.CloseAsync(10, "user-2", isAdmin: false));

        await _tickets.DidNotReceiveWithAnyArgs().UpdateStatusAsync(default, default!);
    }

    [Fact]
    public async Task GetAll_WithoutAStatus_ReturnsEveryTicketNewestFirst()
    {
        var now = DateTime.UtcNow;
        _tickets.GetByStatusAsync(SupportTicketStatus.Open).Returns(new[] { new SupportTicketDto { Id = 1, CreatedAt = now.AddDays(-3) } });
        _tickets.GetByStatusAsync(SupportTicketStatus.InProgress).Returns(new[] { new SupportTicketDto { Id = 2, CreatedAt = now } });
        _tickets.GetByStatusAsync(SupportTicketStatus.Closed).Returns(new[] { new SupportTicketDto { Id = 3, CreatedAt = now.AddDays(-1) } });

        var all = (await _desk.GetAllAsync(null)).ToList();

        Assert.Equal(new[] { 2, 3, 1 }, all.Select(t => t.Id));
    }

    [Fact]
    public async Task GetAll_WithAStatus_AsksForThatStatusOnly()
    {
        _tickets.GetByStatusAsync(SupportTicketStatus.Closed).Returns(new[] { new SupportTicketDto { Id = 3 } });

        var closed = await _desk.GetAllAsync(SupportTicketStatus.Closed);

        Assert.Single(closed);
        await _tickets.Received(1).GetByStatusAsync(Arg.Any<SupportTicketStatus>());
    }
}
