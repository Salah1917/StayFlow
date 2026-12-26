using System.Diagnostics;
using MediatR;

namespace StayFlow.Api.Infrastructure.Observability;

/// <summary>
/// Wraps MediatR request execution in an OpenTelemetry <see cref="Activity"/>
/// so traces span HTTP -> MediatR -> Outbox -> Hangfire -> Databases.
/// </summary>
public sealed class TracingMediatRBehavior<TRequest, TResponse> : IPipelineBehavior<TRequest, TResponse>
    where TRequest : notnull
{
    public static readonly ActivitySource ActivitySource = new("StayFlow.MediatR");

    public async Task<TResponse> Handle(
        TRequest request,
        RequestHandlerDelegate<TResponse> next,
        CancellationToken cancellationToken)
    {
        var requestName = typeof(TRequest).Name;
        using var activity = ActivitySource.StartActivity($"mediatr.{requestName}", ActivityKind.Internal);
        activity?.SetTag("mediatr.request", typeof(TRequest).FullName);

        try
        {
            return await next();
        }
        catch (Exception ex)
        {
            activity?.SetStatus(ActivityStatusCode.Error, ex.Message);
            throw;
        }
    }
}
