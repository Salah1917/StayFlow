using StayFlow.Modules.Payments.Contracts;
using StayFlow.SharedKernel.Common;

namespace StayFlow.Modules.Payments;

public interface IPaymentsApi
{
    Task<Result<CheckoutResponse>> CreateCheckoutAsync(
        Guid guestId,
        CheckoutRequest request,
        CancellationToken cancellationToken = default);

    Task<Result<WebhookResult>> ProcessWebhookAsync(
        string eventId,
        string eventType,
        string payload,
        CancellationToken cancellationToken = default);

    Task<Result<HostEarningsSummaryResponse>> GetHostEarningsAsync(
        Guid hostId,
        DateTimeOffset? from,
        DateTimeOffset? to,
        CancellationToken cancellationToken = default);

    Task<Result<PagedResult<HostEarningsTransactionResponse>>> GetHostTransactionsAsync(
        Guid hostId,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default);

    Task<Result<PagedResult<HostPayoutResponse>>> GetHostPayoutsAsync(
        Guid hostId,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default);

    Task<Result<DisputeResponse>> ReportIssueAsync(
        Guid bookingId,
        Guid guestId,
        ReportIssueRequest request,
        CancellationToken cancellationToken = default);

    Task<Result<PagedResult<DisputeResponse>>> GetAdminDisputesAsync(
        string? status,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default);

    Task<Result<DisputeResponse>> ResolveDisputeAsync(
        Guid disputeId,
        Guid adminUserId,
        ResolveDisputeRequest request,
        CancellationToken cancellationToken = default);
}
