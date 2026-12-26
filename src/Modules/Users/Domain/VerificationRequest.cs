using StayFlow.SharedKernel.Domain;

namespace StayFlow.Modules.Users.Domain;

public enum VerificationStatus
{
    Pending,
    Approved,
    Rejected
}

public sealed class VerificationRequest : Entity<Guid>
{
    public const int MaxDocumentTypeLength = 50;
    public const int MaxReferenceCodeLength = 256;
    public const int MaxReasonLength = 500;

    private VerificationRequest()
    {
    }

    private VerificationRequest(
        Guid id,
        Guid userId,
        string documentType,
        string referenceCode,
        DateTimeOffset now)
        : base(id)
    {
        UserId = userId;
        DocumentType = documentType;
        ReferenceCode = referenceCode;
        Status = VerificationStatus.Pending;
        CreatedAt = now;
    }

    public Guid UserId { get; private set; }

    public string DocumentType { get; private set; } = string.Empty;

    public string ReferenceCode { get; private set; } = string.Empty;

    public VerificationStatus Status { get; private set; }

    public Guid? ReviewedByAdminId { get; private set; }

    public string? RejectionReason { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset? ReviewedAt { get; private set; }

    public static VerificationRequest Submit(
        Guid userId,
        string documentType,
        string referenceCode,
        DateTimeOffset now)
    {
        if (userId == Guid.Empty)
        {
            throw new DomainException("User ID is required.");
        }

        var docType = (documentType ?? string.Empty).Trim().ToLowerInvariant();
        if (docType.Length == 0 || docType.Length > MaxDocumentTypeLength)
        {
            throw new DomainException($"Document type must be between 1 and {MaxDocumentTypeLength} characters.");
        }

        var refCode = (referenceCode ?? string.Empty).Trim();
        if (refCode.Length == 0 || refCode.Length > MaxReferenceCodeLength)
        {
            throw new DomainException($"Reference code must be between 1 and {MaxReferenceCodeLength} characters.");
        }

        return new VerificationRequest(Guid.NewGuid(), userId, docType, refCode, now);
    }

    public void Approve(Guid adminUserId, DateTimeOffset now)
    {
        if (Status != VerificationStatus.Pending)
        {
            throw new DomainException("Verification request has already been reviewed.");
        }

        Status = VerificationStatus.Approved;
        ReviewedByAdminId = adminUserId;
        ReviewedAt = now;
    }

    public void Reject(Guid adminUserId, string reason, DateTimeOffset now)
    {
        if (Status != VerificationStatus.Pending)
        {
            throw new DomainException("Verification request has already been reviewed.");
        }

        var trimmedReason = (reason ?? string.Empty).Trim();
        if (trimmedReason.Length == 0)
        {
            throw new DomainException("A rejection reason is required.");
        }

        if (trimmedReason.Length > MaxReasonLength)
        {
            throw new DomainException($"Reason cannot exceed {MaxReasonLength} characters.");
        }

        Status = VerificationStatus.Rejected;
        ReviewedByAdminId = adminUserId;
        RejectionReason = trimmedReason;
        ReviewedAt = now;
    }
}
