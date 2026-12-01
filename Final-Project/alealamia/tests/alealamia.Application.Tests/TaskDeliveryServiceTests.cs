using alealamia.Application.DTOs.Common;
using alealamia.Application.DTOs.Delivery;
using alealamia.Application.DTOs.FinanceLedger;
using alealamia.Application.DTOs.FreelancerBlock;
using alealamia.Application.Interfaces.Repositories;
using alealamia.Application.Interfaces.Services;
using alealamia.Application.Services;
using alealamia.Application.Tests.Support;
using alealamia.Domain.Entities;
using alealamia.Domain.Enums;
using NSubstitute;
using Task = System.Threading.Tasks.Task;
using TaskStatus = alealamia.Domain.Enums.TaskStatus;
using FileEntity = alealamia.Domain.Entities.File;

namespace alealamia.Application.Tests;

public class TaskDeliveryServiceTests
{
    private static readonly DateTime Now = TestData.Now;

    private readonly ITaskRepository _tasks = Substitute.For<ITaskRepository>();
    private readonly ITaskStatusHistoryRepository _history = Substitute.For<ITaskStatusHistoryRepository>();
    private readonly ITaskOfferService _offers = Substitute.For<ITaskOfferService>();
    private readonly IFreelancerFinanceService _finance = Substitute.For<IFreelancerFinanceService>();
    private readonly IFreelancerBlockService _blocks = Substitute.For<IFreelancerBlockService>();
    private readonly IUnitOfWork _uow = Substitute.For<IUnitOfWork>();
    private readonly ITaskSubmissionRepository _submissions = Substitute.For<ITaskSubmissionRepository>();
    private readonly ITaskReviewRepository _reviews = Substitute.For<ITaskReviewRepository>();
    private readonly ITaskRevisionRepository _revisions = Substitute.For<ITaskRevisionRepository>();
    private readonly IFileRepository _files = Substitute.For<IFileRepository>();
    private readonly ISubmissionFileRepository _submissionFileLinks = Substitute.For<ISubmissionFileRepository>();
    private readonly IGenericRepository<SubmissionFile> _submissionFiles = Substitute.For<IGenericRepository<SubmissionFile>>();
    private readonly TaskDeliveryService _service;

    public TaskDeliveryServiceTests()
    {
        _uow.TaskSubmissionRepository.Returns(_submissions);
        _uow.TaskReviewRepository.Returns(_reviews);
        _uow.TaskRevisionRepository.Returns(_revisions);
        _uow.FileRepository.Returns(_files);
        _uow.SubmissionFileRepository.Returns(_submissionFileLinks);
        _uow.Repository<SubmissionFile>().Returns(_submissionFiles);

        _revisions.GetByTaskIdAsync(Arg.Any<int>()).Returns(new List<TaskRevision>());
        _tasks.TryChangeStatusAsync(Arg.Any<int>(), Arg.Any<TaskStatus>(), Arg.Any<TaskStatus>(), Arg.Any<DateTime>()).Returns(true);
        _tasks.TryReleaseAsync(Arg.Any<int>(), Arg.Any<int>(), Arg.Any<TaskStatus>(), Arg.Any<DateTime>(), Arg.Any<DateTime>()).Returns(true);
        _blocks.CreateBlockAsync(Arg.Any<CreateFreelancerBlockDto>()).Returns(new ResultDto { Succeeded = true });

        _service = new TaskDeliveryService(_tasks, _history, _offers, _finance, _blocks, _uow, new FixedTimeProvider(Now));
    }

    private void GivenTask(TaskStatus status, DateTime? deadline = null, DateTime? extension = null)
        => _tasks.GetReadOnlyByIdAsync(1).Returns(TestData.NewTask(status: status, assignedFreelancerId: 5, deadline: deadline, extension: extension));

    private TaskSubmission GivenSubmission(SubmissionStatus status = SubmissionStatus.Submitted, DateTime? submittedAt = null)
    {
        var submission = new TaskSubmission
        {
            Id = 7,
            TaskId = 1,
            FreelancerProfileId = 5,
            Status = status,
            SubmittedAt = submittedAt ?? Now.AddHours(-1)
        };
        _submissions.GetByIdAsync(7).Returns(submission);
        return submission;
    }

    private static SubmitTaskDto Submit(string? notes = "Done", params int[] fileIds)
        => new() { TaskId = 1, SubmissionNotes = notes, FileIds = fileIds.ToList() };

    private static ReviewSubmissionRequest Decision(ReviewDecision decision, string? feedback = null, DateTime? newDeadline = null)
        => new() { Decision = decision, Feedback = feedback, NewDeadline = newDeadline };

    // ------------------------------------------------------------------ submit

    [Fact]
    public async Task Submit_AnAssignedTask_RecordsTheDeliveryAndMovesTheTaskToSubmitted()
    {
        GivenTask(TaskStatus.Assigned);
        _files.GetByIdAsync(3).Returns(new FileEntity { Id = 3, UploadedByUserId = "user-5" });

        var result = await _service.SubmitAsync(5, "user-5", Submit("Done", 3));

        Assert.Equal(SubmissionStatus.Submitted, result.Status);
        Assert.Equal(5, result.FreelancerProfileId);
        await _tasks.Received(1).TryChangeStatusAsync(1, TaskStatus.Assigned, TaskStatus.Submitted, Now);
        await _submissions.Received(1).AddAsync(Arg.Is<TaskSubmission>(s => s.TaskId == 1 && s.FreelancerProfileId == 5));
        await _submissionFiles.Received(1).AddAsync(Arg.Is<SubmissionFile>(f => f.FileId == 3));
        await _history.Received(1).AddAsync(Arg.Is<TaskStatusHistory>(h =>
            h.OldStatus == TaskStatus.Assigned && h.NewStatus == TaskStatus.Submitted && h.ChangedByUserId == "user-5"));
        await _uow.Received(1).CommitTransactionAsync();
    }

    [Fact]
    public async Task Submit_AfterARevisionRequest_CompletesTheRevision_AndUsesItsDeadline()
    {
        GivenTask(TaskStatus.RevisionRequested, deadline: Now.AddDays(-5));
        var revision = new TaskRevision { Id = 9, TaskId = 1, Status = RevisionStatus.Pending, NewDeadline = Now.AddDays(2), CreatedAt = Now.AddDays(-1) };
        _revisions.GetByTaskIdAsync(1).Returns(new List<TaskRevision> { revision });

        await _service.SubmitAsync(5, "user-5", Submit("Fixed"));

        Assert.Equal(RevisionStatus.Completed, revision.Status);
        Assert.Equal(Now, revision.CompletedAt);
        await _tasks.Received(1).TryChangeStatusAsync(1, TaskStatus.RevisionRequested, TaskStatus.Submitted, Now);
    }

    [Fact]
    public async Task Submit_AfterTheFinalDeadline_IsRefused_WithoutTouchingAnything()
    {
        GivenTask(TaskStatus.Assigned, deadline: Now.AddDays(-2));

        await Assert.ThrowsAsync<InvalidOperationException>(() => _service.SubmitAsync(5, "user-5", Submit()));

        await _uow.DidNotReceive().BeginTransactionAsync();
    }

    [Fact]
    public async Task Submit_InTheGraceDay_IsAccepted()
    {
        GivenTask(TaskStatus.Assigned, deadline: Now.AddHours(-12));

        await _service.SubmitAsync(5, "user-5", Submit());

        await _tasks.Received(1).TryChangeStatusAsync(1, TaskStatus.Assigned, TaskStatus.Submitted, Now);
    }

    [Fact]
    public async Task Submit_AnAdminExtension_MovesTheFinalDeadline()
    {
        GivenTask(TaskStatus.Assigned, deadline: Now.AddDays(-10), extension: Now.AddDays(1));

        await _service.SubmitAsync(5, "user-5", Submit());

        await _tasks.Received(1).TryChangeStatusAsync(1, TaskStatus.Assigned, TaskStatus.Submitted, Now);
    }

    [Fact]
    public async Task Submit_ATaskOfAnotherFreelancer_IsForbidden()
    {
        GivenTask(TaskStatus.Assigned);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => _service.SubmitAsync(6, "user-6", Submit()));
    }

    [Theory]
    [InlineData(TaskStatus.Published)]
    [InlineData(TaskStatus.Submitted)]
    [InlineData(TaskStatus.Completed)]
    [InlineData(TaskStatus.Cancelled)]
    public async Task Submit_OnlyAnAssignedOrRevisionTask_CanBeDelivered(TaskStatus status)
    {
        GivenTask(status);

        await Assert.ThrowsAsync<InvalidOperationException>(() => _service.SubmitAsync(5, "user-5", Submit()));
    }

    [Fact]
    public async Task Submit_NeedsNotesOrAFile()
    {
        GivenTask(TaskStatus.Assigned);

        await Assert.ThrowsAsync<ArgumentException>(() => _service.SubmitAsync(5, "user-5", Submit(notes: "  ")));
    }

    [Fact]
    public async Task Submit_AFileOfAnotherUser_IsRefused()
    {
        GivenTask(TaskStatus.Assigned);
        _files.GetByIdAsync(3).Returns(new FileEntity { Id = 3, UploadedByUserId = "someone-else" });

        await Assert.ThrowsAsync<InvalidOperationException>(() => _service.SubmitAsync(5, "user-5", Submit("Done", 3)));
        await _uow.DidNotReceive().BeginTransactionAsync();
    }

    [Fact]
    public async Task Submit_WhenTheTaskChangedUnderneath_RollsBack()
    {
        GivenTask(TaskStatus.Assigned);
        _tasks.TryChangeStatusAsync(1, TaskStatus.Assigned, TaskStatus.Submitted, Now).Returns(false);

        await Assert.ThrowsAsync<InvalidOperationException>(() => _service.SubmitAsync(5, "user-5", Submit()));

        await _uow.Received(1).RollbackTransactionAsync();
        await _uow.DidNotReceive().CommitTransactionAsync();
        await _submissions.DidNotReceiveWithAnyArgs().AddAsync(default!);
    }

    // ------------------------------------------------------------------ approve

    [Fact]
    public async Task Approve_OnTime_PaysTheReward_WithoutADeduction()
    {
        GivenTask(TaskStatus.Submitted, deadline: Now.AddDays(1));
        var submission = GivenSubmission();

        var review = await _service.ReviewAsync("admin-1", 7, Decision(ReviewDecision.Approved));

        Assert.Equal(ReviewDecision.Approved, review.Decision);
        Assert.Equal("admin-1", review.ReviewedByUserId);
        Assert.Equal(SubmissionStatus.Approved, submission.Status);
        await _tasks.Received(1).TryChangeStatusAsync(1, TaskStatus.Submitted, TaskStatus.Completed, Now);
        await _finance.Received(1).RecordEarningAsync(1, "admin-1");
        await _finance.DidNotReceiveWithAnyArgs().ApplyPlatformDeductionAsync(default, default!, default);
        await _uow.Received(1).CommitTransactionAsync();
    }

    [Fact]
    public async Task Approve_Late_AlsoAppliesTheTwentyPercentDeduction()
    {
        GivenTask(TaskStatus.Submitted, deadline: Now.AddHours(-10));
        GivenSubmission(submittedAt: Now.AddHours(-2));

        await _service.ReviewAsync("admin-1", 7, Decision(ReviewDecision.Approved));

        await _finance.Received(1).RecordEarningAsync(1, "admin-1");
        await _finance.Received(1).ApplyPlatformDeductionAsync(1, TaskDeliveryService.LateDeductionReason, "admin-1");
    }

    [Fact]
    public async Task Approve_ARevisionDeliveredBeforeItsDeadline_IsNotLate_EvenIfTheOriginalDeadlineIsPast()
    {
        GivenTask(TaskStatus.Submitted, deadline: Now.AddDays(-5));
        GivenSubmission(submittedAt: Now.AddHours(-2));
        _revisions.GetByTaskIdAsync(1).Returns(new List<TaskRevision>
        {
            new() { Id = 9, TaskId = 1, Status = RevisionStatus.Completed, NewDeadline = Now.AddDays(1), CreatedAt = Now.AddDays(-2) }
        });

        await _service.ReviewAsync("admin-1", 7, Decision(ReviewDecision.Approved));

        await _finance.DidNotReceiveWithAnyArgs().ApplyPlatformDeductionAsync(default, default!, default);
    }

    [Fact]
    public async Task Approve_WhenTheLedgerFails_RollsBackAndDoesNotCommit()
    {
        GivenTask(TaskStatus.Submitted, deadline: Now.AddDays(1));
        GivenSubmission();
        _finance.RecordEarningAsync(1, "admin-1")
            .Returns<FreelancerLedgerEntryDto>(_ => throw new InvalidOperationException("ledger down"));

        await Assert.ThrowsAsync<InvalidOperationException>(() => _service.ReviewAsync("admin-1", 7, Decision(ReviewDecision.Approved)));

        await _uow.Received(1).RollbackTransactionAsync();
        await _uow.DidNotReceive().CommitTransactionAsync();
    }

    // ------------------------------------------------------------------ revision

    [Fact]
    public async Task RevisionRequest_SendsTheTaskBack_AndCreatesTheRevisionWithItsDeadline()
    {
        GivenTask(TaskStatus.Submitted);
        var submission = GivenSubmission();
        var deadline = Now.AddDays(3);

        await _service.ReviewAsync("admin-1", 7, Decision(ReviewDecision.RevisionRequested, "  Fix the logo ", deadline));

        Assert.Equal(SubmissionStatus.RevisionRequested, submission.Status);
        await _tasks.Received(1).TryChangeStatusAsync(1, TaskStatus.Submitted, TaskStatus.RevisionRequested, Now);
        await _revisions.Received(1).AddAsync(Arg.Is<TaskRevision>(r =>
            r.TaskId == 1 && r.RevisionNotes == "Fix the logo" && r.NewDeadline == deadline && r.Status == RevisionStatus.Pending));
        await _finance.DidNotReceiveWithAnyArgs().RecordEarningAsync(default, default);
    }

    [Theory]
    [InlineData(ReviewDecision.RevisionRequested)]
    [InlineData(ReviewDecision.Rejected)]
    public async Task ANegativeDecision_NeedsFeedback(ReviewDecision decision)
    {
        GivenTask(TaskStatus.Submitted);
        GivenSubmission();

        await Assert.ThrowsAsync<ArgumentException>(() => _service.ReviewAsync("admin-1", 7, Decision(decision, "   ", Now.AddDays(2))));
        await _uow.DidNotReceive().BeginTransactionAsync();
    }

    [Theory]
    [InlineData(ReviewDecision.RevisionRequested, false)]
    [InlineData(ReviewDecision.RevisionRequested, true)]
    [InlineData(ReviewDecision.Rejected, false)]
    [InlineData(ReviewDecision.Rejected, true)]
    public async Task ANegativeDecision_NeedsADeadlineInTheFuture(ReviewDecision decision, bool inThePast)
    {
        GivenTask(TaskStatus.Submitted);
        GivenSubmission();
        DateTime? deadline = inThePast ? Now.AddMinutes(-1) : null;

        await Assert.ThrowsAsync<ArgumentException>(() => _service.ReviewAsync("admin-1", 7, Decision(decision, "Not good", deadline)));
    }

    // ------------------------------------------------------------------ reject

    [Fact]
    public async Task Reject_ReturnsTheTaskToThePool_BlocksTheFreelancerForSevenDays_ThenOffersIt()
    {
        GivenTask(TaskStatus.Submitted);
        var submission = GivenSubmission();
        var deadline = Now.AddDays(4);

        await _service.ReviewAsync("admin-1", 7, Decision(ReviewDecision.Rejected, "Does not meet the brief", deadline));

        Assert.Equal(SubmissionStatus.Rejected, submission.Status);
        await _tasks.Received(1).TryReleaseAsync(1, 5, TaskStatus.Submitted, deadline, Now);
        await _blocks.Received(1).CreateBlockAsync(Arg.Is<CreateFreelancerBlockDto>(b =>
            b.FreelancerProfileId == 5 && b.TaskId == 1 && b.StartedAt == Now && b.EndsAt == Now.AddDays(7) && b.CreatedByUserId == "admin-1"));
        await _history.Received(1).AddAsync(Arg.Is<TaskStatusHistory>(h => h.OldStatus == TaskStatus.Submitted && h.NewStatus == TaskStatus.Published));
        await _offers.Received(1).SendOffersAsync(1);
        await _finance.DidNotReceiveWithAnyArgs().RecordEarningAsync(default, default);
        await _uow.Received(1).CommitTransactionAsync();
    }

    [Fact]
    public async Task Reject_WhenTheBlockFails_RollsBackAndSendsNoOffers()
    {
        GivenTask(TaskStatus.Submitted);
        GivenSubmission();
        _blocks.CreateBlockAsync(Arg.Any<CreateFreelancerBlockDto>())
            .Returns(new ResultDto { Succeeded = false, Errors = new List<string> { "Freelancer not found." } });

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            _service.ReviewAsync("admin-1", 7, Decision(ReviewDecision.Rejected, "No", Now.AddDays(2))));

        await _uow.Received(1).RollbackTransactionAsync();
        await _offers.DidNotReceiveWithAnyArgs().SendOffersAsync(default);
        await _uow.DidNotReceive().CommitTransactionAsync();
    }

    // ------------------------------------------------------------------ guards

    [Theory]
    [InlineData(SubmissionStatus.Approved)]
    [InlineData(SubmissionStatus.RevisionRequested)]
    [InlineData(SubmissionStatus.Rejected)]
    public async Task ASubmission_ThatWasReviewed_CannotBeReviewedAgain(SubmissionStatus status)
    {
        GivenTask(TaskStatus.Submitted);
        GivenSubmission(status);

        await Assert.ThrowsAsync<InvalidOperationException>(() => _service.ReviewAsync("admin-1", 7, Decision(ReviewDecision.Approved)));
        await _uow.DidNotReceive().BeginTransactionAsync();
    }

    [Fact]
    public async Task Review_NeedsTheTaskToBeWaitingForIt()
    {
        GivenTask(TaskStatus.Assigned);
        GivenSubmission();

        await Assert.ThrowsAsync<InvalidOperationException>(() => _service.ReviewAsync("admin-1", 7, Decision(ReviewDecision.Approved)));
    }

    [Fact]
    public async Task Review_OfAMissingSubmission_IsNotFound()
    {
        _submissions.GetByIdAsync(404).Returns((TaskSubmission?)null);

        await Assert.ThrowsAsync<KeyNotFoundException>(() => _service.ReviewAsync("admin-1", 404, Decision(ReviewDecision.Approved)));
    }

    [Fact]
    public async Task Review_NeedsAReviewer()
        => await Assert.ThrowsAsync<ArgumentException>(() => _service.ReviewAsync(" ", 7, Decision(ReviewDecision.Approved)));

    [Fact]
    public async Task GetFiles_ListsTheFilesOfTheSubmission()
    {
        _submissionFileLinks.GetByTaskSubmissionIdAsync(7).Returns(new List<SubmissionFile> { new() { TaskSubmissionId = 7, FileId = 3 } });
        _files.GetByIdAsync(3).Returns(new FileEntity { Id = 3, OriginalFileName = "Brief.pdf", ContentType = "application/pdf", SizeInBytes = 120 });

        var files = (await _service.GetFilesAsync(7)).ToList();

        var file = Assert.Single(files);
        Assert.Equal("Brief.pdf", file.FileName);
        Assert.Equal(120, file.SizeInBytes);
    }
}
