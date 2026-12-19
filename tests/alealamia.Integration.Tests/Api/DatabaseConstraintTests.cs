using System.Net;
using alealamia.API.Middleware;
using alealamia.Application.DTOs.TaskOffers;
using alealamia.Application.DTOs.Common;
using alealamia.Application.DTOs.Tasks;
using alealamia.Domain.Entities;
using alealamia.Domain.Enums;
using alealamia.Integration.Tests.Support;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Task = System.Threading.Tasks.Task;
using TaskStatus = alealamia.Domain.Enums.TaskStatus;

namespace alealamia.Integration.Tests.Api;

/// <summary>The database itself refuses duplicates, so races between two requests cannot corrupt money or the catalogue.</summary>
[Collection(ApiCollection.Name)]
public class DatabaseConstraintTests
{
    private readonly ApiFixture _api;

    public DatabaseConstraintTests(ApiFixture api)
    {
        _api = api;
    }

    [SqlServerFact]
    public async System.Threading.Tasks.Task ATaskCannotBePaidTwice_EvenIfTheCodeCheckIsBypassed()
    {
        var (freelancer, task) = await AssignedTaskAsync();

        await using var context = _api.CreateContext();
        context.Add(Entry(freelancer.ProfileId, task.Id, LedgerEntryType.Earning));
        await context.SaveChangesAsync();

        await using var second = _api.CreateContext();
        second.Add(Entry(freelancer.ProfileId, task.Id, LedgerEntryType.Earning));

        var failure = await Assert.ThrowsAsync<DbUpdateException>(() => second.SaveChangesAsync());
        var sql = Assert.IsType<SqlException>(failure.InnerException);
        Assert.Contains(sql.Number, new[] { 2601, 2627 });

        var mapped = DatabaseErrorMap.Classify(failure);
        Assert.Equal(StatusCodes409, mapped!.Value.Status);
    }

    [SqlServerFact]
    public async System.Threading.Tasks.Task ATask_CanHaveOneEarningAndOneDeduction()
    {
        var (freelancer, task) = await AssignedTaskAsync();

        await using var context = _api.CreateContext();
        context.Add(Entry(freelancer.ProfileId, task.Id, LedgerEntryType.Earning));
        context.Add(Entry(freelancer.ProfileId, task.Id, LedgerEntryType.Deduction));

        await context.SaveChangesAsync();
    }

    [SqlServerFact]
    public async System.Threading.Tasks.Task EntriesWithoutATask_AreNotLimited()
    {
        var (freelancer, _) = await AssignedTaskAsync();

        await using var context = _api.CreateContext();
        context.Add(Entry(freelancer.ProfileId, null, LedgerEntryType.Earning));
        context.Add(Entry(freelancer.ProfileId, null, LedgerEntryType.Earning));

        await context.SaveChangesAsync();
    }

    [SqlServerFact]
    public async System.Threading.Tasks.Task TwoSkillsOrTracksWithTheSameName_AreRefusedByTheDatabase()
    {
        var name = "Unique-" + Guid.NewGuid().ToString("N")[..10];

        await using (var first = _api.CreateContext())
        {
            first.Add(new Skill { Name = name, IsActive = true });
            first.Add(new Track { Name = name, IsActive = true });
            await first.SaveChangesAsync();
        }

        await using var skill = _api.CreateContext();
        skill.Add(new Skill { Name = name.ToLowerInvariant(), IsActive = true }); // the collation is case-insensitive
        await Assert.ThrowsAsync<DbUpdateException>(() => skill.SaveChangesAsync());

        await using var track = _api.CreateContext();
        track.Add(new Track { Name = name, IsActive = true });
        await Assert.ThrowsAsync<DbUpdateException>(() => track.SaveChangesAsync());
    }

    private const int StatusCodes409 = 409;

    private static FreelancerLedgerEntry Entry(int freelancerProfileId, int? taskId, LedgerEntryType type) => new()
    {
        FreelancerProfileId = freelancerProfileId,
        TaskId = taskId,
        EntryType = type,
        Amount = 100m,
        Reason = "Constraint test",
        CreatedAt = DateTime.UtcNow
    };

    private async Task<(FreelancerAccount Freelancer, TaskDto Task)> AssignedTaskAsync()
    {
        var world = await _api.CreateWorldAsync();
        var freelancer = await _api.CreateFreelancerAsync(world);

        var created = await _api.Admin.PostJsonAsync("api/admin/tasks", new
        {
            projectId = _api.ProjectId,
            trackId = world.TrackId,
            title = "E2E constraint task",
            description = "Created by the constraint tests.",
            rewardAmount = 1000m,
            publishedDeadline = DateTime.UtcNow.AddDays(7),
            requiredSkillIds = new[] { world.SkillId }
        });
        await created.ExpectAsync(HttpStatusCode.Created);
        var task = await created.ReadAsync<TaskDto>();

        await (await _api.Admin.PatchJsonAsync($"api/admin/tasks/{task.Id}/status", new { newStatus = (int)TaskStatus.Published }))
            .ExpectAsync(HttpStatusCode.OK);

        var offers = await freelancer.Http.GetAsAsync<PagedResultDto<TaskOfferDetailsDto>>("api/task-offers/my-offers");
        var offer = Assert.Single(offers.Items, o => o.TaskId == task.Id);
        await (await freelancer.Http.PostJsonAsync($"api/task-offers/{offer.Id}/respond", new { accept = true }))
            .ExpectAsync(HttpStatusCode.OK);

        return (freelancer, task);
    }
}
