using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using alealamia.Application.DTOs.Common;
using alealamia.Application.DTOs.TaskOffers;
using alealamia.Application.DTOs.Tasks;
using alealamia.Integration.Tests.Support;
using Task = System.Threading.Tasks.Task;
using TaskStatus = alealamia.Domain.Enums.TaskStatus;

namespace alealamia.Integration.Tests.Api;

/// <summary>
/// The documented routes (api/task-submissions, api/admin/task-reviews, api/task-revisions) must enforce the same
/// rules as the delivery service: assignment, status, deadline, payment, one review per delivery.
/// </summary>
[Collection(ApiCollection.Name)]
public class DeliveryRoutesSafetyEndToEndTests
{
    private readonly ApiFixture _api;

    public DeliveryRoutesSafetyEndToEndTests(ApiFixture api)
    {
        _api = api;
    }

    [SqlServerFact]
    public async Task AFreelancer_CannotSubmitATaskThatIsNotAssignedToThem()
    {
        var (_, task, world) = await AssignedTaskAsync();
        var stranger = await _api.CreateFreelancerAsync(await _api.CreateWorldAsync());

        var response = await stranger.Http.PostJsonAsync("api/task-submissions", new { taskId = task.Id, submissionNotes = "I did it" });

        await response.ExpectAsync(HttpStatusCode.Forbidden);
        Assert.Equal((int)TaskStatus.Assigned, await TaskStatusAsync(task.Id));
        Assert.NotNull(world);
    }

    [SqlServerFact]
    public async Task ADeliveryThroughTheDocumentedRoutes_IsPaidOnce_AndCannotBeReviewedOrEditedAgain()
    {
        var (freelancer, task, _) = await AssignedTaskAsync();

        var created = await freelancer.Http.PostJsonAsync("api/task-submissions", new { taskId = task.Id, submissionNotes = "Done" });
        await created.ExpectAsync(HttpStatusCode.Created);
        var submissionId = (await created.ReadAsync<JsonElement>()).GetProperty("id").GetInt32();
        Assert.Equal((int)TaskStatus.Submitted, await TaskStatusAsync(task.Id));

        var approved = await _api.Admin.PostJsonAsync($"api/admin/task-reviews/{submissionId}/review", new { decision = 0 });
        await approved.ExpectAsync(HttpStatusCode.Created);
        Assert.Equal((int)TaskStatus.Completed, await TaskStatusAsync(task.Id));

        var summary = await freelancer.Http.GetAsAsync<JsonElement>("api/finance/summary");
        Assert.Equal(1000m, summary.GetProperty("totalEarnings").GetDecimal());

        await (await _api.Admin.PostJsonAsync($"api/admin/task-reviews/{submissionId}/review", new { decision = 0 }))
            .ExpectAsync(HttpStatusCode.Conflict);
        await (await freelancer.Http.PutAsJsonAsync($"api/task-submissions/{submissionId}", new { submissionNotes = "Changed after approval" }, ApiJson.Options))
            .ExpectAsync(HttpStatusCode.Conflict);

        var after = await freelancer.Http.GetAsAsync<JsonElement>("api/finance/summary");
        Assert.Equal(1000m, after.GetProperty("totalEarnings").GetDecimal());
    }

    [SqlServerFact]
    public async Task ARevisionRequest_NeedsFeedbackAndADeadline_AndOnlyTheAssignedFreelancerCanCloseIt()
    {
        var (freelancer, task, _) = await AssignedTaskAsync();
        var created = await freelancer.Http.PostJsonAsync("api/task-submissions", new { taskId = task.Id, submissionNotes = "First version" });
        var submissionId = (await created.ReadAsync<JsonElement>()).GetProperty("id").GetInt32();

        await (await _api.Admin.PostJsonAsync($"api/admin/task-reviews/{submissionId}/review", new { decision = 1, feedback = "Fix the logo" }))
            .ExpectAsync(HttpStatusCode.BadRequest);

        await (await _api.Admin.PostJsonAsync($"api/admin/task-reviews/{submissionId}/review",
                new { decision = 1, feedback = "Fix the logo", newDeadline = DateTime.UtcNow.AddDays(3) }))
            .ExpectAsync(HttpStatusCode.Created);
        Assert.Equal((int)TaskStatus.RevisionRequested, await TaskStatusAsync(task.Id));

        var revisions = await freelancer.Http.GetAsAsync<JsonElement>($"api/task-revisions/task/{task.Id}");
        var revisionId = Assert.Single(revisions.EnumerateArray()).GetProperty("id").GetInt32();

        var stranger = await _api.CreateFreelancerAsync(await _api.CreateWorldAsync());
        await (await stranger.Http.PostAsync($"api/task-revisions/{revisionId}/complete", null))
            .ExpectAsync(HttpStatusCode.NotFound);

        await (await freelancer.Http.PostAsync($"api/task-revisions/{revisionId}/complete", null))
            .ExpectAsync(HttpStatusCode.OK);
    }

    private async Task<int> TaskStatusAsync(int taskId)
        => (await _api.Admin.GetAsAsync<JsonElement>($"api/admin/tasks/{taskId}")).GetProperty("status").GetInt32();

    private async Task<(FreelancerAccount Freelancer, TaskDto Task, object World)> AssignedTaskAsync()
    {
        var world = await _api.CreateWorldAsync();
        var freelancer = await _api.CreateFreelancerAsync(world);

        var created = await _api.Admin.PostJsonAsync("api/admin/tasks", new
        {
            projectId = _api.ProjectId,
            trackId = world.TrackId,
            title = "E2E delivery routes task",
            description = "Created by the delivery routes tests.",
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

        return (freelancer, task, world);
    }
}
