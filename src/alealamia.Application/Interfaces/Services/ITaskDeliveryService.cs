using alealamia.Application.DTOs.Delivery;
using alealamia.Application.DTOs.TaskReview;
using alealamia.Application.DTOs.TaskSubmission;

namespace alealamia.Application.Interfaces.Services
{
    /// <summary>
    /// The delivery workflow: a freelancer submits, the admin approves, asks for a revision or rejects.
    /// Each step changes the task status, writes the history, and (on approval) the ledger, in one transaction.
    /// </summary>
    public interface ITaskDeliveryService
    {
        Task<TaskSubmissionDetailsDto> SubmitAsync(int freelancerProfileId, string freelancerUserId, SubmitTaskDto dto);

        Task<TaskReviewDto> ReviewAsync(string reviewerUserId, int submissionId, ReviewSubmissionRequest dto);

        Task<IEnumerable<SubmissionFileInfoDto>> GetFilesAsync(int submissionId);
    }
}
