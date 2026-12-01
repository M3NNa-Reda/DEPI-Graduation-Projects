using alealamia.API.Helpers.Extensions;
using alealamia.Application.DTOs.Delivery;
using alealamia.Application.DTOs.TaskSubmission;
using alealamia.Application.Interfaces.Services;
using alealamia.Domain.Constants;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace alealamia.API.Controllers
{
    [Route("api/task-submissions")]
    [ApiController]
    [Authorize]

    public class TaskSubmissionsController : ControllerBase
    {
        private readonly IFreelancerProfileService _freelancerProfile;
        private readonly ITaskSubmissionService _taskSubmission;
        private readonly ITaskDeliveryService _delivery;

        public TaskSubmissionsController(
            IFreelancerProfileService freelancerProfile,
            ITaskSubmissionService taskSubmission,
            ITaskDeliveryService delivery)
        {
            _freelancerProfile = freelancerProfile;
            _taskSubmission = taskSubmission;
            _delivery = delivery;
        }

        [Authorize(Roles = AppRoles.Freelancer)]
        [HttpPost]
        public async Task<ActionResult<TaskSubmissionDetailsDto>> Create(CreateTaskSubmissionDto dto)
        {
            var me = await _freelancerProfile.GetApprovedFreelancerAsync(User);

            // Goes through the delivery service: it checks the assignment, the status and the deadline,
            // moves the task to Submitted and closes an open revision, all in one transaction.
            var result = await _delivery.SubmitAsync(me.Id, User.GetUserId(), new SubmitTaskDto
            {
                TaskId = dto.TaskId,
                SubmissionNotes = dto.SubmissionNotes
            });
            return CreatedAtAction(nameof(GetById), new { id = result.Id }, result);
        }

        [Authorize(Roles = AppRoles.Freelancer)]
        [HttpGet("my-submissions")]
        public async Task<ActionResult<IEnumerable<TaskSubmissionDto>>> GetMySubmissions()
        {
            var me = await _freelancerProfile.GetApprovedFreelancerAsync(User);

            var result = await _taskSubmission.GetByFreelancerProfileIdAsync(me.Id);
            
            return Ok(result);
        }

        [Authorize(Roles = $"{AppRoles.Admin},{AppRoles.Freelancer}")]
        [HttpGet("{id:int}")]
        public async Task<ActionResult<TaskSubmissionDetailsDto>> GetById(int id)
        {
            var result = await _taskSubmission.GetByIdAsync(id);

            if (result == null)
                return NotFound();

            if (!User.IsInRole(AppRoles.Admin))
            {
                var me = await _freelancerProfile.GetApprovedFreelancerAsync(User);

                if (result.FreelancerProfileId != me.Id)
                    return NotFound();
            }
            return Ok(result);
        }

        [Authorize(Roles = AppRoles.Freelancer)]
        [HttpPut("{id:int}")]
        public async Task<ActionResult<TaskSubmissionDetailsDto>> Update(int id, UpdateTaskSubmissionDto dto)
        {
            var me = await _freelancerProfile.GetApprovedFreelancerAsync(User);
            var result = await _taskSubmission.UpdateSubmissionAsync(id, me.Id, dto);
            return Ok(result);
        }

        [Authorize(Roles = AppRoles.Admin)]
        [HttpGet("task/{taskId:int}")]
        public async Task<ActionResult<IEnumerable<TaskSubmissionDto>>> GetByTaskId(int taskId)
        {
            var result = await _taskSubmission.GetByTaskIdAsync(taskId);

            return Ok(result);
        }
    }
}
