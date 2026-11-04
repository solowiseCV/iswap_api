using ISwaps.Domain.Common;
using ISwaps.Domain.Enums;

namespace ISwaps.Domain.Entities;

public sealed class Report : Entity
{
    private Report()
    {
    }

    public Report(
        Guid reporterUserId,
        Guid? reportedUserId,
        Guid? listingId,
        Guid? messageId,
        Guid? conversationId,
        string reason,
        string? explanation)
    {
        if (reporterUserId == Guid.Empty
            || (reportedUserId is null && listingId is null && messageId is null && conversationId is null))
        {
            throw new ArgumentException("A report requires a reporter and at least one reported target.");
        }

        if (string.IsNullOrWhiteSpace(reason) || reason.Trim().Length > 100)
        {
            throw new ArgumentException("A report reason is required.", nameof(reason));
        }

        if (explanation?.Trim().Length > 2000)
        {
            throw new ArgumentException("Report explanation cannot exceed 2000 characters.", nameof(explanation));
        }

        ReporterUserId = reporterUserId;
        ReportedUserId = reportedUserId;
        ListingId = listingId;
        MessageId = messageId;
        ConversationId = conversationId;
        Reason = reason.Trim();
        Explanation = string.IsNullOrWhiteSpace(explanation) ? null : explanation.Trim();
        Status = ReportStatus.Open;
    }

    public Guid ReporterUserId { get; private set; }
    public Guid? ReportedUserId { get; private set; }
    public Guid? ListingId { get; private set; }
    public Guid? MessageId { get; private set; }
    public Guid? ConversationId { get; private set; }
    public string Reason { get; private set; } = null!;
    public string? Explanation { get; private set; }
    public ReportStatus Status { get; private set; }
    public Guid? ResolvedByUserId { get; private set; }
    public DateTimeOffset? ResolvedAt { get; private set; }

    public void Resolve(Guid adminUserId, ReportStatus status)
    {
        if (adminUserId == Guid.Empty || status is not (ReportStatus.Resolved or ReportStatus.Dismissed))
        {
            throw new ArgumentException("A report requires an administrator and a resolved status.");
        }

        if (Status is ReportStatus.Resolved or ReportStatus.Dismissed)
        {
            if (Status == status)
            {
                return;
            }

            throw new InvalidOperationException("A completed report cannot be reopened or changed.");
        }

        ResolvedByUserId = adminUserId;
        ResolvedAt = DateTimeOffset.UtcNow;
        Status = status;
        MarkUpdated();
    }

    public void StartReview()
    {
        if (Status == ReportStatus.UnderReview)
        {
            return;
        }

        if (Status != ReportStatus.Open)
        {
            throw new InvalidOperationException("Only an open report can be moved into review.");
        }

        Status = ReportStatus.UnderReview;
        MarkUpdated();
    }
}
