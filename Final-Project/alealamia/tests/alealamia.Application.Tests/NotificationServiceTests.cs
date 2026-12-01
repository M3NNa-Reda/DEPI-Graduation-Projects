using alealamia.Application.Interfaces.Repositories;
using alealamia.Application.Services;
using alealamia.Domain.Entities;
using alealamia.Domain.Enums;
using Task = System.Threading.Tasks.Task;
using NSubstitute;

namespace alealamia.Application.Tests;

public class NotificationServiceTests
{
    private readonly IUnitOfWork _uow = Substitute.For<IUnitOfWork>();
    private readonly IGenericRepository<Notification> _repo = Substitute.For<IGenericRepository<Notification>>();
    private readonly NotificationService _svc;

    public NotificationServiceTests()
    {
        _uow.Repository<Notification>().Returns(_repo);
        _svc = new NotificationService(_uow, TimeProvider.System);
    }

    [Fact]
    public async Task Notify_StoresUnreadNotificationAndTrimsLongText()
    {
        await _svc.NotifyAsync("u1", new string('t', 300), new string('m', 2000), NotificationType.TaskUpdate);

        await _repo.Received(1).AddAsync(Arg.Is<Notification>(n =>
            n.UserId == "u1" && !n.IsRead && n.Title.Length == 200 && n.Message.Length == 1000));
        await _uow.Received(1).CompleteAsync();
    }

    [Fact]
    public async Task Notify_RejectsMissingRecipient()
        => await Assert.ThrowsAsync<ArgumentException>(() => _svc.NotifyAsync(" ", "t", "m", NotificationType.General));

    [Fact]
    public async Task MarkRead_OfAnotherUsersNotification_ReturnsFalseAndChangesNothing()
    {
        _repo.GetByIdAsync(5).Returns(new Notification { Id = 5, UserId = "other" });

        Assert.False(await _svc.MarkReadAsync(5, "u1"));
        await _uow.DidNotReceive().CompleteAsync();
    }

    [Fact]
    public async Task MarkRead_SetsReadAt()
    {
        var n = new Notification { Id = 5, UserId = "u1" };
        _repo.GetByIdAsync(5).Returns(n);

        Assert.True(await _svc.MarkReadAsync(5, "u1"));
        Assert.True(n.IsRead);
        Assert.NotNull(n.ReadAt);
    }

    [Fact]
    public async Task MarkRead_Unknown_ReturnsFalse()
        => Assert.False(await _svc.MarkReadAsync(99, "u1"));

    [Fact]
    public async Task GetMine_NewestFirstAndCapped()
    {
        var items = Enumerable.Range(1, 5).Select(i => new Notification { Id = i, UserId = "u1", CreatedAt = new DateTime(2026, 1, i) }).ToList();
        _repo.FindByConditionAsync(Arg.Any<System.Linq.Expressions.Expression<Func<Notification, bool>>>()).Returns(items);

        var result = (await _svc.GetMineAsync("u1", false, 3)).ToList();

        Assert.Equal(new[] { 5, 4, 3 }, result.Select(r => r.Id));
    }

    [Fact]
    public async Task MarkAllRead_MarksEveryUnreadOne()
    {
        var items = new List<Notification> { new() { Id = 1, UserId = "u1" }, new() { Id = 2, UserId = "u1" } };
        _repo.FindByConditionAsync(Arg.Any<System.Linq.Expressions.Expression<Func<Notification, bool>>>()).Returns(items);

        Assert.Equal(2, await _svc.MarkAllReadAsync("u1"));
        Assert.All(items, n => Assert.True(n.IsRead));
    }
}
