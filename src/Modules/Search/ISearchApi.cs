using StayFlow.Modules.Search.Contracts;
using StayFlow.SharedKernel.Common;

namespace StayFlow.Modules.Search;

public interface ISearchApi
{
    Task<Result<SearchListingsResponse>> SearchListingsAsync(
        SearchListingsQuery query,
        CancellationToken cancellationToken = default);

    Task<Result<IReadOnlyList<MapPinResponse>>> GetMapPinsAsync(
        SearchListingsQuery query,
        int? zoom = null,
        CancellationToken cancellationToken = default);

    Task<Result<IReadOnlyList<PlaceSuggestionResponse>>> SuggestPlacesAsync(
        string query,
        CancellationToken cancellationToken = default);

    Task<Result<ReindexResponse>> ReindexAllAsync(
        CancellationToken cancellationToken = default);
}
