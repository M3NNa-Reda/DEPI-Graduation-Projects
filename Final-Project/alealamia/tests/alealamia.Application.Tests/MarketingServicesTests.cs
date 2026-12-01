using alealamia.Application.DTOs.MarketingPackages;
using alealamia.Application.Interfaces.Repositories;
using alealamia.Application.Services;
using alealamia.Domain.Entities;
using alealamia.Domain.Enums;
using NSubstitute;
using Task = System.Threading.Tasks.Task;

namespace alealamia.Application.Tests;

public class MarketingServicesTests
{
    private readonly IProjectMarketingPackageRepository _purchases = Substitute.For<IProjectMarketingPackageRepository>();
    private readonly IMarketingPackageRepository _packages = Substitute.For<IMarketingPackageRepository>();
    private readonly IMarketingPackageItemRepository _items = Substitute.For<IMarketingPackageItemRepository>();
    private readonly IProjectRepository _projects = Substitute.For<IProjectRepository>();
    private readonly IUnitOfWork _uow = Substitute.For<IUnitOfWork>();
    private readonly ProjectMarketingPackageService _subscriptions;
    private readonly MarketingPackageService _catalogue;

    public MarketingServicesTests()
    {
        _subscriptions = new ProjectMarketingPackageService(_purchases, _packages, _projects, _uow);
        _catalogue = new MarketingPackageService(_packages, _items, _uow);
        _purchases.GetByProjectIdAsync(Arg.Any<int>()).Returns(new List<ProjectMarketingPackage>());
    }

    private void GivenProject(ProjectStatus status = ProjectStatus.Pending)
        => _projects.GetByIdAsync(1).Returns(new Project { Id = 1, Status = status });

    private static MarketingPackage Package(bool active = true) => new()
    {
        Id = 7,
        Name = "Track your presence",
        DefaultPrice = 3000m,
        DurationMonths = 6,
        IsActive = active,
        Items =
        {
            new MarketingPackageItem { Id = 1, Name = "Posts", DefaultQuantity = 12, IsActive = true },
            new MarketingPackageItem { Id = 2, Name = "Retired item", DefaultQuantity = 1, IsActive = false }
        }
    };

    // ------------------------------------------------------------ purchase

    [Fact]
    public async Task Purchase_CopiesThePriceAndTheActiveItems_AndLastsTheWholeDuration()
    {
        GivenProject();
        _packages.GetWithItemsAsync(7).Returns(Package());
        ProjectMarketingPackage? saved = null;
        await _purchases.AddAsync(Arg.Do<ProjectMarketingPackage>(p => saved = p));
        var start = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);

        var dto = await _subscriptions.PurchaseAsync(new PurchaseMarketingPackageDto { ProjectId = 1, MarketingPackageId = 7, StartDate = start });

        Assert.Equal(3000m, dto.PriceAtPurchase);
        Assert.Equal(start, dto.StartDate);
        Assert.Equal(start.AddMonths(6), dto.EndDate);
        var item = Assert.Single(saved!.Items);
        Assert.Equal("Posts", item.NameSnapshot);
        Assert.Equal(12, item.Quantity);
        await _uow.Received(1).CompleteAsync();
    }

    [Fact]
    public async Task Purchase_WithoutAStartDate_StartsNow()
    {
        GivenProject();
        _packages.GetWithItemsAsync(7).Returns(Package());

        var dto = await _subscriptions.PurchaseAsync(new PurchaseMarketingPackageDto { ProjectId = 1, MarketingPackageId = 7 });

        Assert.InRange(dto.StartDate, DateTime.UtcNow.AddMinutes(-1), DateTime.UtcNow.AddMinutes(1));
    }

    [Fact]
    public async Task Purchase_ForACancelledProject_IsRefused()
    {
        GivenProject(ProjectStatus.Cancelled);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            _subscriptions.PurchaseAsync(new PurchaseMarketingPackageDto { ProjectId = 1, MarketingPackageId = 7 }));
    }

    [Fact]
    public async Task Purchase_AnInactivePackage_IsRefused()
    {
        GivenProject();
        _packages.GetWithItemsAsync(7).Returns(Package(active: false));

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            _subscriptions.PurchaseAsync(new PurchaseMarketingPackageDto { ProjectId = 1, MarketingPackageId = 7 }));
    }

    [Fact]
    public async Task Purchase_TheSamePackageWhileItIsStillActive_IsRefused()
    {
        GivenProject();
        _packages.GetWithItemsAsync(7).Returns(Package());
        _purchases.GetByProjectIdAsync(1).Returns(new List<ProjectMarketingPackage>
        {
            new() { MarketingPackageId = 7, Status = MarketingSubscriptionStatus.Active, EndDate = DateTime.UtcNow.AddMonths(2) }
        });

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            _subscriptions.PurchaseAsync(new PurchaseMarketingPackageDto { ProjectId = 1, MarketingPackageId = 7 }));
    }

    [Fact]
    public async Task Purchase_AgainAfterTheFirstOneEndedOrWasCancelled_IsAllowed()
    {
        GivenProject();
        _packages.GetWithItemsAsync(7).Returns(Package());
        _purchases.GetByProjectIdAsync(1).Returns(new List<ProjectMarketingPackage>
        {
            new() { MarketingPackageId = 7, Status = MarketingSubscriptionStatus.Active, EndDate = DateTime.UtcNow.AddDays(-1) },
            new() { MarketingPackageId = 7, Status = MarketingSubscriptionStatus.Cancelled, EndDate = DateTime.UtcNow.AddMonths(3) }
        });

        await _subscriptions.PurchaseAsync(new PurchaseMarketingPackageDto { ProjectId = 1, MarketingPackageId = 7 });

        await _uow.Received(1).CompleteAsync();
    }

    [Fact]
    public async Task Purchase_OfAMissingProjectOrPackage_IsNotFound()
    {
        _projects.GetByIdAsync(404).Returns((Project?)null);
        await Assert.ThrowsAsync<KeyNotFoundException>(() =>
            _subscriptions.PurchaseAsync(new PurchaseMarketingPackageDto { ProjectId = 404, MarketingPackageId = 7 }));

        GivenProject();
        _packages.GetWithItemsAsync(404).Returns((MarketingPackage?)null);
        await Assert.ThrowsAsync<KeyNotFoundException>(() =>
            _subscriptions.PurchaseAsync(new PurchaseMarketingPackageDto { ProjectId = 1, MarketingPackageId = 404 }));
    }

    // ------------------------------------------------------------ expiry and cancel

    [Fact]
    public async Task ASubscriptionPastItsEndDate_IsReportedAsExpired()
    {
        _purchases.GetWithItemsAsync(5).Returns(new ProjectMarketingPackage
        {
            Id = 5, ProjectId = 1, MarketingPackageId = 7, Status = MarketingSubscriptionStatus.Active, EndDate = DateTime.UtcNow.AddDays(-1)
        });

        var dto = await _subscriptions.GetByIdAsync(5);

        Assert.Equal(MarketingSubscriptionStatus.Expired, dto!.Status);
    }

    [Fact]
    public async Task ASubscriptionBeforeItsEndDate_StaysActive()
    {
        _purchases.GetWithItemsAsync(5).Returns(new ProjectMarketingPackage
        {
            Id = 5, ProjectId = 1, MarketingPackageId = 7, Status = MarketingSubscriptionStatus.Active, EndDate = DateTime.UtcNow.AddDays(30)
        });

        Assert.Equal(MarketingSubscriptionStatus.Active, (await _subscriptions.GetByIdAsync(5))!.Status);
    }

    [Fact]
    public async Task Cancel_AnActiveSubscription_CancelsIt()
    {
        var purchase = new ProjectMarketingPackage { Id = 5, Status = MarketingSubscriptionStatus.Active };
        _purchases.GetByIdAsync(5).Returns(purchase);

        await _subscriptions.CancelAsync(5);

        Assert.Equal(MarketingSubscriptionStatus.Cancelled, purchase.Status);
        await _uow.Received(1).CompleteAsync();
    }

    [Theory]
    [InlineData(MarketingSubscriptionStatus.Cancelled)]
    [InlineData(MarketingSubscriptionStatus.Expired)]
    public async Task Cancel_OnlyAnActiveSubscriptionCanBeCancelled(MarketingSubscriptionStatus status)
    {
        _purchases.GetByIdAsync(5).Returns(new ProjectMarketingPackage { Id = 5, Status = status });

        await Assert.ThrowsAsync<InvalidOperationException>(() => _subscriptions.CancelAsync(5));
    }

    // ------------------------------------------------------------ catalogue

    [Fact]
    public async Task Catalogue_CreatesAnActivePackage()
    {
        var dto = await _catalogue.CreateAsync(new CreateMarketingPackageDto { Name = " Gold ", DurationMonths = 6, DefaultPrice = 100m });

        Assert.Equal("Gold", dto.Name);
        Assert.True(dto.IsActive);
        await _uow.Received(1).CompleteAsync();
    }

    [Theory]
    [InlineData("", 6, 10)]
    [InlineData("Gold", 0, 10)]
    [InlineData("Gold", 6, -1)]
    public async Task Catalogue_RefusesAnInvalidPackage(string name, int months, int price)
        => await Assert.ThrowsAsync<ArgumentException>(() =>
            _catalogue.CreateAsync(new CreateMarketingPackageDto { Name = name, DurationMonths = months, DefaultPrice = price }));

    [Fact]
    public async Task Catalogue_ActiveOnly_UsesTheActiveList()
    {
        _packages.GetActivePackagesAsync().Returns(new[] { Package() });

        var list = await _catalogue.GetAllAsync(activeOnly: true);

        Assert.Single(list);
        await _packages.DidNotReceive().GetAllAsync();
    }

    [Fact]
    public async Task Catalogue_Deactivate_HidesThePackage_WithoutDeletingIt()
    {
        var package = Package();
        _packages.GetByIdAsync(7).Returns(package);

        await _catalogue.DeactivateAsync(7);

        Assert.False(package.IsActive);
        _packages.DidNotReceiveWithAnyArgs().Delete(default!);
    }

    [Fact]
    public async Task Catalogue_AddItem_NeedsAnExistingPackageAndAPositiveQuantity()
    {
        _packages.GetByIdAsync(404).Returns((MarketingPackage?)null);
        await Assert.ThrowsAsync<KeyNotFoundException>(() =>
            _catalogue.AddItemAsync(new CreateMarketingPackageItemDto { MarketingPackageId = 404, Name = "Posts", DefaultQuantity = 1 }));

        _packages.GetByIdAsync(7).Returns(Package());
        await Assert.ThrowsAsync<ArgumentException>(() =>
            _catalogue.AddItemAsync(new CreateMarketingPackageItemDto { MarketingPackageId = 7, Name = "Posts", DefaultQuantity = 0 }));

        var item = await _catalogue.AddItemAsync(new CreateMarketingPackageItemDto { MarketingPackageId = 7, Name = " Posts ", DefaultQuantity = 4 });
        Assert.Equal("Posts", item.Name);
    }
}
