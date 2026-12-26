using StayFlow.SharedKernel.Accounts;
using StayFlow.SharedKernel.Domain;

namespace StayFlow.Modules.Users.Domain;

public enum UserAuditAction
{
    StatusChanged,
    VerificationDecided
}

public sealed class UserAuditLogEntry : Entity<Guid>
{
    public const int MaxReasonLength = 1000;

    private UserAuditLogEntry()
    {
    }

    private UserAuditLogEntry(
        Guid id,
        Guid adminUserId,
        Guid targetUserId,
        UserAuditAction action,
        AccountStatus previousStatus,
        AccountStatus newStatus,
        string? reason,
        DateTimeOffset now)
        : base(id)
    {
        AdminUserId = adminUserId;
        TargetUserId = targetUserId;
        Action = action;
        PreviousStatus = previousStatus;
        NewStatus = newStatus;
        Reason = reason;
        CreatedAt = now;
    }

    public Guid AdminUserId { get; private set; }

    public Guid TargetUserId { get; private set; }

    public UserAuditAction Action { get; private set; }

    public AccountStatus PreviousStatus { get; private set; }

    public AccountStatus NewStatus { get; private set; }

    public string? Reason { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public static UserAuditLogEntry RecordStatusChange(
        Guid adminUserId,
        Guid targetUserId,
        AccountStatus previousStatus,
        AccountStatus newStatus,
        string? reason,
        DateTimeOffset now) =>
        new(Guid.NewGuid(), adminUserId, targetUserId, UserAuditAction.StatusChanged, previousStatus, newStatus, reason, now);

    public static UserAuditLogEntry RecordVerificationDecision(
        Guid adminUserId,
        Guid targetUserId,
        AccountStatus currentStatus,
        string? reason,
        DateTimeOffset now) =>
        new(Guid.NewGuid(), adminUserId, targetUserId, UserAuditAction.VerificationDecided, currentStatus, currentStatus, reason, now);
}
