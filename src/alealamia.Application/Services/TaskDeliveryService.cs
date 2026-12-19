using alealamia.Application.DTOs.Delivery;
using alealamia.Application.DTOs.FreelancerBlock;
using alealamia.Application.DTOs.TaskReview;
using alealamia.Application.DTOs.TaskSubmission;
using alealamia.Application.Interfaces.Repositories;
using alealamia.Application.Interfaces.Services;
using alealamia.Domain.Constants;
using alealamia.Domain.Entities;
using alealamia.Domain.Enums;
using Task = System.Threading.Tasks.Task;
using TaskEntity = alealamia.Domain.Entities.Task;
using TaskStatus = alealamia.Domain.Enums.TaskStatus;

namespace alealamia.Application.Services;

public class TaskDeliveryService : ITaskDeliveryService
{
    /// <summary>A freelancer whose delivery is finally rejected cannot receive new offers for this many days (BR-12).</summary>
    public const int RejectionBlockDays = 7;

    public const string LateDeductionReason = "Late delivery: 20% platform deduction (BR-07).";

    private readonly ITaskRepository _taskRepository;
    private readonly ITaskStatusHistoryRepository _historyRepository;
    private readonly ITaskOfferService _offerService;
    private readonly IFreelancerFinanceService _financeService;
    private readonly IFreelancerBlockService _blockService;
    private readonly IUnitOfWork _unitOfWork;
    private readonly TimeProvider _timeProvider;

    public TaskDeliveryService(
        ITaskRepository taskRepository,
        ITaskStatusHistoryRepository historyRepository,
        ITaskOfferService offerService,
        IFreelancerFinanceService financeService,
        IFreelancerBlockService blockService,
        IUnitOfWork unitOfWork,
        TimeProvider timeProvider)
    {
        _taskRepository = taskRepository;
        _historyRepository = historyRepository;
        _offerService = offerService;
        _financeService = financeService;
        _blockService = blockService;
        _unitOfWork = unitOfWork;
        _timeProvider = timeProvider;
    }

    // ------------------------------------------------------------------ submit

    public async Task<TaskSubmissionDetailsDto> SubmitAsync(int freelancerProfileId, string freelancerUserId, SubmitTaskDto dto)
    {
        var fileIds = dto.FileIds.Distinct().ToList();
        if (string.IsNullOrWhiteSpace(dto.SubmissionNotes) && fileIds.Count == 0)
            throw new ArgumentException("A delivery needs notes or at least one file.");

        var task = await _taskRepository.GetReadOnlyByIdAsync(dto.TaskId)
            ?? throw new KeyNotFoundException($"Task {dto.TaskId} was not found.");

        if (task.AssignedFreelancerId != freelancerProfileId)
            throw new UnauthorizedAccessException("The task is not assigned to this freelancer.");

        if (task.Status != TaskStatus.Assigned && task.Status != TaskStatus.RevisionRequested)
            throw new InvalidOperationException("Only an assigned task, or a task waiting for a revision, can be delivered.");

        var now = _timeProvider.GetUtcNow().UtcDateTime;
        var revision = task.Status == TaskStatus.RevisionRequested ? await GetOpenRevisionAsync(task.Id) : null;

        var finalDeadline = revision?.NewDeadline
            ?? task.ExtensionDeadline
            ?? task.PublishedDeadline.AddDays(TaskRules.LateGraceDays);
        if (now > finalDeadline)
            throw new InvalidOperationException("The final deadline has passed, so the task can no longer be delivered.");

        foreach (var fileId in fileIds)
        {
            var file = await _unitOfWork.FileRepository.GetByIdAsync(fileId);
            if (file is null || file.UploadedByUserId != freelancerUserId)
                throw new InvalidOperationException($"File {fileId} was not found among your uploads.");
        }

        await _unitOfWork.BeginTransactionAsync();
        try
        {
            var changed = await _taskRepository.TryChangeStatusAsync(task.Id, task.Status, TaskStatus.Submitted, now);
            if (!changed)
                throw new InvalidOperationException("The task status was changed by someone else. Reload and try again.");

            var submission = new TaskSubmission
            {
                TaskId = task.Id,
                FreelancerProfileId = freelancerProfileId,
                SubmissionNotes = dto.SubmissionNotes?.Trim(),
                SubmittedAt = now,
                Status = SubmissionStatus.Submitted
            };
            await _unitOfWork.TaskSubmissionRepository.AddAsync(submission);
            await _unitOfWork.CompleteAsync();

            foreach (var fileId in fileIds)
            {
                await _unitOfWork.Repository<SubmissionFile>().AddAsync(new SubmissionFile
                {
                    TaskSubmissionId = submission.Id,
                    FileId = fileId,
                    UploadedAt = now
                });
            }

            if (revision is not null)
            {
                revision.Status = RevisionStatus.Completed;
                revision.CompletedAt = now;
                _unitOfWork.TaskRevisionRepository.Update(revision);
            }

            await _historyRepository.AddAsync(new TaskStatusHistory
            {
                TaskId = task.Id,
                OldStatus = task.Status,
                NewStatus = TaskStatus.Submitted,
                ChangedByUserId = freelancerUserId,
                Notes = revision is null ? "Work delivered." : "Revised work delivered.",
                ChangedAt = now
            });

            await _unitOfWork.CompleteAsync();
            await _unitOfWork.CommitTransactionAsync();

            return new TaskSubmissionDetailsDto
            {
                Id = submission.Id,
                TaskId = submission.TaskId,
                FreelancerProfileId = submission.FreelancerProfileId,
                SubmissionNotes = submission.SubmissionNotes,
                SubmittedAt = submission.SubmittedAt,
                Status = submission.Status
            };
        }
        catch
        {
            await _unitOfWork.RollbackTransactionAsync();
            throw;
        }
    }

    // ------------------------------------------------------------------ review

    public async Task<TaskReviewDto> ReviewAsync(string reviewerUserId, int submissionId, ReviewSubmissionRequest dto)
    {
        if (string.IsNullOrWhiteSpace(reviewerUserId))
            throw new ArgumentException("The reviewer is required.");

        var now = _timeProvider.GetUtcNow().UtcDateTime;

        if (dto.Decision != ReviewDecision.Approved)
        {
            if (string.IsNullOrWhiteSpace(dto.Feedback))
                throw new ArgumentException("Feedback is required when the delivery is not approved.");
            if (dto.NewDeadline is null || dto.NewDeadline <= now)
                throw new ArgumentException("A new deadline in the future is required.");
        }

        var submission = await _unitOfWork.TaskSubmissionRepository.GetByIdAsync(submissionId)
            ?? throw new KeyNotFoundException($"Submission {submissionId} was not found.");

        if (submission.Status != SubmissionStatus.Submitted)
            throw new InvalidOperationException("This submission has already been reviewed.");

        var task = await _taskRepository.GetReadOnlyByIdAsync(submission.TaskId)
            ?? throw new KeyNotFoundException($"Task {submission.TaskId} was not found.");

        if (task.Status != TaskStatus.Submitted || task.AssignedFreelancerId != submission.FreelancerProfileId)
            throw new InvalidOperationException("The task is not waiting for a review.");

        var onTimeDeadline = await GetOnTimeDeadlineAsync(task);

        await _unitOfWork.BeginTransactionAsync();
        try
        {
            var review = new TaskReview
            {
                TaskSubmissionId = submission.Id,
                ReviewedByUserId = reviewerUserId,
                Decision = dto.Decision,
                Feedback = dto.Feedback?.Trim(),
                ReviewedAt = now
            };
            await _unitOfWork.TaskReviewRepository.AddAsync(review);

            switch (dto.Decision)
            {
                case ReviewDecision.Approved:
                    await ApproveAsync(task, submission, reviewerUserId, now, onTimeDeadline);
                    break;

                case ReviewDecision.RevisionRequested:
                    await RequestRevisionAsync(task, submission, review, dto, reviewerUserId, now);
                    break;

                case ReviewDecision.Rejected:
                    await RejectAsync(task, submission, dto, reviewerUserId, now);
                    break;

                default:
                    throw new ArgumentException("Unknown review decision.");
            }

            await _unitOfWork.CompleteAsync();

            if (dto.Decision == ReviewDecision.Rejected)
                await _offerService.SendOffersAsync(task.Id);

            await _unitOfWork.CommitTransactionAsync();

            return new TaskReviewDto
            {
                Id = review.Id,
                TaskSubmissionId = review.TaskSubmissionId,
                ReviewedByUserId = review.ReviewedByUserId,
                Decision = review.Decision,
                Feedback = review.Feedback,
                ReviewedAt = review.ReviewedAt
            };
        }
        catch
        {
            await _unitOfWork.RollbackTransactionAsync();
            throw;
        }
    }

    public async Task<IEnumerable<SubmissionFileInfoDto>> GetFilesAsync(int submissionId)
    {
        var links = await _unitOfWork.SubmissionFileRepository.GetByTaskSubmissionIdAsync(submissionId);

        var result = new List<SubmissionFileInfoDto>();
        foreach (var link in links)
        {
            var file = await _unitOfWork.FileRepository.GetByIdAsync(link.FileId);
            if (file is null)
                continue;

            result.Add(new SubmissionFileInfoDto
            {
                FileId = file.Id,
                FileName = file.OriginalFileName,
                SizeInBytes = file.SizeInBytes,
                ContentType = file.ContentType
            });
        }

        return result;
    }

    // ------------------------------------------------------------------ decisions

    private async Task ApproveAsync(TaskEntity task, TaskSubmission submission, string reviewerUserId, DateTime now, DateTime onTimeDeadline)
    {
        if (!await _taskRepository.TryChangeStatusAsync(task.Id, TaskStatus.Submitted, TaskStatus.Completed, now))
            throw new InvalidOperationException("The task status was changed by someone else. Reload and try again.");

        submission.Status = SubmissionStatus.Approved;
        _unitOfWork.TaskSubmissionRepository.Update(submission);

        await AddHistoryAsync(task.Id, TaskStatus.Submitted, TaskStatus.Completed, reviewerUserId, "Delivery approved.", now);
        await _unitOfWork.CompleteAsync();

        await _financeService.RecordEarningAsync(task.Id, reviewerUserId);

        // BR-07: delivered in the grace day after the published deadline costs the freelancer 20% of the reward.
        if (submission.SubmittedAt > onTimeDeadline)
            await _financeService.ApplyPlatformDeductionAsync(task.Id, LateDeductionReason, reviewerUserId);
    }

    private async Task RequestRevisionAsync(
        TaskEntity task, TaskSubmission submission, TaskReview review, ReviewSubmissionRequest dto, string reviewerUserId, DateTime now)
    {
        if (!await _taskRepository.TryChangeStatusAsync(task.Id, TaskStatus.Submitted, TaskStatus.RevisionRequested, now))
            throw new InvalidOperationException("The task status was changed by someone else. Reload and try again.");

        submission.Status = SubmissionStatus.RevisionRequested;
        _unitOfWork.TaskSubmissionRepository.Update(submission);

        await AddHistoryAsync(task.Id, TaskStatus.Submitted, TaskStatus.RevisionRequested, reviewerUserId, dto.Feedback!.Trim(), now);
        await _unitOfWork.CompleteAsync(); // gives the review its id

        await _unitOfWork.TaskRevisionRepository.AddAsync(new TaskRevision
        {
            TaskId = task.Id,
            TaskReviewId = review.Id,
            RevisionNotes = dto.Feedback!.Trim(),
            NewDeadline = dto.NewDeadline!.Value,
            Status = RevisionStatus.Pending,
            CreatedAt = now
        });
    }

    private async Task RejectAsync(TaskEntity task, TaskSubmission submission, ReviewSubmissionRequest dto, string reviewerUserId, DateTime now)
    {
        var freelancerId = task.AssignedFreelancerId!.Value;

        if (!await _taskRepository.TryReleaseAsync(task.Id, freelancerId, TaskStatus.Submitted, dto.NewDeadline!.Value, now))
            throw new InvalidOperationException("The task status was changed by someone else. Reload and try again.");

        submission.Status = SubmissionStatus.Rejected;
        _unitOfWork.TaskSubmissionRepository.Update(submission);

        await AddHistoryAsync(task.Id, TaskStatus.Submitted, TaskStatus.Published, reviewerUserId, dto.Feedback!.Trim(), now);

        // The block is written before the new offers go out, so this freelancer is not offered the task again.
        var block = await _blockService.CreateBlockAsync(new CreateFreelancerBlockDto
        {
            FreelancerProfileId = freelancerId,
            TaskId = task.Id,
            Reason = $"Delivery for task #{task.Id} was finally rejected.",
            StartedAt = now,
            EndsAt = now.AddDays(RejectionBlockDays),
            CreatedByUserId = reviewerUserId
        });

        if (!block.Succeeded)
            throw new InvalidOperationException(string.Join(" ", block.Errors));
    }

    // ------------------------------------------------------------------ helpers

    private async Task<TaskRevision?> GetOpenRevisionAsync(int taskId)
    {
        var revisions = await _unitOfWork.TaskRevisionRepository.GetByTaskIdAsync(taskId);
        return revisions
            .Where(r => r.Status == RevisionStatus.Pending || r.Status == RevisionStatus.InProgress)
            .OrderByDescending(r => r.CreatedAt)
            .FirstOrDefault();
    }

    /// <summary>The deadline before which a delivery is on time: the last revision's deadline, else the task's own.</summary>
    private async Task<DateTime> GetOnTimeDeadlineAsync(TaskEntity task)
    {
        var revisions = await _unitOfWork.TaskRevisionRepository.GetByTaskIdAsync(task.Id);
        var latest = revisions.OrderByDescending(r => r.CreatedAt).FirstOrDefault();

        return latest?.NewDeadline ?? task.ExtensionDeadline ?? task.PublishedDeadline;
    }

    private Task AddHistoryAsync(int taskId, TaskStatus from, TaskStatus to, string userId, string notes, DateTime now)
        => _historyRepository.AddAsync(new TaskStatusHistory
        {
            TaskId = taskId,
            OldStatus = from,
            NewStatus = to,
            ChangedByUserId = userId,
            Notes = notes,
            ChangedAt = now
        });
}
