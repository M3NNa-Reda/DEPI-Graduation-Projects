using alealamia.Domain.Enums;

namespace alealamia.Application.DTOs.Delivery
{
    /// <summary>A freelancer delivers the work for an assigned task (or for a revision of it).</summary>
    public class SubmitTaskDto
    {
        public int TaskId { get; set; }
        public string? SubmissionNotes { get; set; }

        /// <summary>Files uploaded earlier through api/files by the same freelancer.</summary>
        public List<int> FileIds { get; set; } = new();
    }

    /// <summary>The admin's decision on a submission.</summary>
    public class ReviewSubmissionRequest
    {
        public ReviewDecision Decision { get; set; }

        /// <summary>Required for a revision request or a rejection.</summary>
        public string? Feedback { get; set; }

        /// <summary>
        /// Required for a revision request (the deadline for the corrected delivery) and for a rejection
        /// (the deadline of the task when it goes back to the pool).
        /// </summary>
        public DateTime? NewDeadline { get; set; }
    }

    public class SubmissionFileInfoDto
    {
        public int FileId { get; set; }
        public string FileName { get; set; } = string.Empty;
        public long SizeInBytes { get; set; }
        public string ContentType { get; set; } = string.Empty;
    }
}
