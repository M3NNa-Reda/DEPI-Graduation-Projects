using alealamia.API.Helpers.Extensions;
using alealamia.Application.DTOs.TaskRevision;
using alealamia.Application.Interfaces.Services;
using alealamia.Domain.Constants;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace alealamia.API.Controllers;

/// <summary>
/// Manages task revision requests and completion status.
/// </summary>
[Route("api/task-revisions")]
[ApiController]
[Authorize]
public class TaskRevisionsController : ControllerBase
{
    private readonly ITaskRevisionService _taskRevision;
    private readonly ITaskService _tasks;
    private readonly IFreelancerProfileService _freelancerProfiles;

    public TaskRevisionsController(
        ITaskRevisionService taskRevision,
        ITaskService tasks,
        IFreelancerProfileService freelancerProfiles)
    {
        _taskRevision = taskRevision;
        _tasks = tasks;
        _freelancerProfiles = freelancerProfiles;
    }

    [Authorize(Roles = AppRoles.Freelancer)]
    [HttpPost("{id:int}/complete")]
    public async Task<ActionResult<TaskRevisionDto>> Complete(int id)
    {
        // Only the freelancer the task is assigned to may close a revision; anything else answers 404.
        var revision = await _taskRevision.GetByIdAsync(id);
        if (revision is null)
            return NotFound();

        var me = await _freelancerProfiles.GetApprovedFreelancerAsync(User);
        var task = await _tasks.GetDetailsAsync(revision.TaskId);
        if (task is null || task.AssignedFreelancerId != me.Id)
            return NotFound();

        var result = await _taskRevision.CompleteRevisionAsync(id);
        if (result == null)
            return NotFound();

        return Ok(result);
    }

    [Authorize(Roles = $"{AppRoles.Admin},{AppRoles.Freelancer}")]
    [HttpGet("{id:int}")]
    public async Task<ActionResult<TaskRevisionDto>> GetById(int id)
    {
        var result = await _taskRevision.GetByIdAsync(id);
        if (result == null)
            return NotFound();

        return Ok(result);
    }

    [Authorize(Roles = $"{AppRoles.Admin},{AppRoles.Freelancer}")]
    [HttpGet("/api/tasks/{taskId:int}/revisions")] // url Mohamed
    [HttpGet("task/{taskId:int}")] // def url in pdf
    public async Task<ActionResult<IEnumerable<TaskRevisionDto>>> GetByTaskId(int taskId)
    {
        var task = await _tasks.GetDetailsAsync(taskId);
        if (task is null)
            return NotFound();

        if (User.IsInRole(AppRoles.Freelancer))
        {
            var me = await _freelancerProfiles.GetApprovedFreelancerAsync(User);
            if (task.AssignedFreelancerId != me.Id)
                return NotFound();
        }

        var result = await _taskRevision.GetByTaskIdAsync(taskId);
        return Ok(result.OrderBy(r => r.CreatedAt));
    }

    [Authorize(Roles = $"{AppRoles.Admin},{AppRoles.Freelancer}")]
    [HttpGet("review/{taskReviewId:int}")]
    public async Task<ActionResult<IEnumerable<TaskRevisionDto>>> GetByTaskReviewId(int taskReviewId)
    {
        var result = await _taskRevision.GetByTaskReviewIdAsync(taskReviewId);
        return Ok(result);
    }
}



#region Old Api
/*
using alealamia.Application.DTOs.TaskRevision;
using alealamia.Application.Interfaces.Services;
using alealamia.Domain.Constants;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace alealamia.API.Controllers;

//founded in SubmissionsController
[Route("api/task-revisions")]
[ApiController]
[Authorize]
public class TaskRevisionsController : ControllerBase
{
    private readonly ITaskRevisionService _taskRevision;

    public TaskRevisionsController(ITaskRevisionService taskRevision)
    {
        _taskRevision = taskRevision;
    }

    [Authorize(Roles = AppRoles.Freelancer)]
    [HttpPost("{id:int}/complete")]
    public async Task<ActionResult<TaskRevisionDto>> Complete(int id)
    {
        var result = await _taskRevision.CompleteRevisionAsync(id);
        if (result == null)
            return NotFound();

        return Ok(result);
    }

    [Authorize(Roles = $"{AppRoles.Admin},{AppRoles.Freelancer}")]
    [HttpGet("{id:int}")]
    public async Task<ActionResult<TaskRevisionDto>> GetById(int id)
    {
        var result = await _taskRevision.GetByIdAsync(id);
        if (result == null)
            return NotFound();

        return Ok(result);
    }

    [Authorize(Roles = AppRoles.Admin)]
    [HttpGet("task/{taskId:int}")]
    public async Task<ActionResult<IEnumerable<TaskRevisionDto>>> GetByTaskId(int taskId)
    {
        var result = await _taskRevision.GetByTaskIdAsync(taskId);
        return Ok(result);
    }

    [Authorize(Roles = $"{AppRoles.Admin},{AppRoles.Freelancer}")]
    [HttpGet("review/{taskReviewId:int}")]
    public async Task<ActionResult<IEnumerable<TaskRevisionDto>>> GetByTaskReviewId(int taskReviewId)
    {
        var result = await _taskRevision.GetByTaskReviewIdAsync(taskReviewId);
        return Ok(result);
    }
} 
*/
#endregion
