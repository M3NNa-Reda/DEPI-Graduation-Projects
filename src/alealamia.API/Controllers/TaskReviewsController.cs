using alealamia.Application.DTOs.TaskReview;
using alealamia.Application.DTOs.TaskSubmission;
using alealamia.Application.Interfaces.Services;
using alealamia.Domain.Constants;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace alealamia.API.Controllers
{
    [Route("api/admin/task-reviews")]
    [ApiController]
    [Authorize(Roles = AppRoles.Admin)]
    public class TaskReviewsController : ControllerBase
    {
        private readonly ITaskReviewService _taskReview;

        public TaskReviewsController(ITaskReviewService taskReview)
        {
            _taskReview = taskReview;
        }

        [HttpPost("{submissionId:int}/review")]
        public async Task<ActionResult<TaskReviewDto>> Add(int submissionId,ReviewTaskSubmissionDto dto)
        {
            dto.TaskSubmissionId = submissionId;

            var result = await _taskReview.CreateReviewAsync(dto);
            return CreatedAtAction(nameof(GetById),new {id = result.Id },result);
        }

        [HttpGet("{id:int}")]
        public async Task<ActionResult<TaskReviewDto>> GetById(int id)
        {
            var result = await _taskReview.GetByIdAsync(id);

            if (result == null)
                return NotFound();

            return Ok(result);
        }

        [HttpGet("submission/{submissionId:int}")]
        public async Task<ActionResult<IEnumerable<TaskReviewDto>>> GetBySubmissionId(int submissionId)
        {
            var result = await _taskReview.GetBySubmissionIdAsync(submissionId);

            return Ok(result);
        }

        [HttpGet("pending")]
        public async Task<ActionResult<IEnumerable<TaskSubmissionDto>>> GetByPending()
        {
            var result = await _taskReview.GetPendingSubmissionsAsync();
            return Ok(result);
        }
    }
}
