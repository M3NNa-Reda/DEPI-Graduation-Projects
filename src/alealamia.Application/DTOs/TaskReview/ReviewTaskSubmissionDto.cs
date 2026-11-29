namespace alealamia.Application.DTOs.TaskReview
{
    public class ReviewTaskSubmissionDto
    {
        public int TaskSubmissionId { get; set; }
        public ReviewDecision Decision { get; set; }
        public string? Feedback { get; set; }

        /// <summary>Required when the decision is not Approved: the deadline for the next delivery.</summary>
        public DateTime? NewDeadline { get; set; }
    }
}
