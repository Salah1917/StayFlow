using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using StayFlow.Modules.Search.Contracts;
using StayFlow.SharedKernel.Common;

namespace StayFlow.Modules.Search.Controllers;

[ApiController]
public sealed class SearchController(ISearchApi search) : ControllerBase
{
    [HttpGet("api/search/listings")]
    [AllowAnonymous]
    [ProducesResponseType<SearchListingsResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> SearchListings(
        [FromQuery] double? lat,
        [FromQuery] double? lng,
        [FromQuery(Name = "radius_km")] double? radiusKm,
        [FromQuery(Name = "sw_lat")] double? swLat,
        [FromQuery(Name = "sw_lng")] double? swLng,
        [FromQuery(Name = "ne_lat")] double? neLat,
        [FromQuery(Name = "ne_lng")] double? neLng,
        [FromQuery(Name = "check_in")] DateOnly? checkIn,
        [FromQuery(Name = "check_out")] DateOnly? checkOut,
        [FromQuery] int? guests,
        [FromQuery(Name = "min_price")] long? minPrice,
        [FromQuery(Name = "max_price")] long? maxPrice,
        [FromQuery(Name = "property_type")] string? propertyType,
        [FromQuery(Name = "room_type")] string? roomType,
        [FromQuery] string? amenities,
        [FromQuery] int? bedrooms,
        [FromQuery(Name = "instant_book")] bool? instantBook,
        [FromQuery(Name = "min_rating")] decimal? minRating,
        [FromQuery] string? sort,
        [FromQuery] string? cursor,
        [FromQuery] int limit = 20,
        CancellationToken cancellationToken = default)
    {
        var query = new SearchListingsQuery(
            lat, lng, radiusKm, swLat, swLng, neLat, neLng,
            checkIn, checkOut, guests, minPrice, maxPrice,
            propertyType, roomType, amenities, bedrooms, instantBook, minRating,
            sort, cursor, limit);

        var result = await search.SearchListingsAsync(query, cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : ProblemFor(result.Error);
    }

    [HttpGet("api/search/map-pins")]
    [AllowAnonymous]
    [ProducesResponseType<IReadOnlyList<MapPinResponse>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetMapPins(
        [FromQuery] double? lat,
        [FromQuery] double? lng,
        [FromQuery(Name = "radius_km")] double? radiusKm,
        [FromQuery(Name = "sw_lat")] double? swLat,
        [FromQuery(Name = "sw_lng")] double? swLng,
        [FromQuery(Name = "ne_lat")] double? neLat,
        [FromQuery(Name = "ne_lng")] double? neLng,
        [FromQuery(Name = "check_in")] DateOnly? checkIn,
        [FromQuery(Name = "check_out")] DateOnly? checkOut,
        [FromQuery] int? guests,
        [FromQuery(Name = "min_price")] long? minPrice,
        [FromQuery(Name = "max_price")] long? maxPrice,
        [FromQuery(Name = "property_type")] string? propertyType,
        [FromQuery(Name = "room_type")] string? roomType,
        [FromQuery] string? amenities,
        [FromQuery] int? bedrooms,
        [FromQuery(Name = "instant_book")] bool? instantBook,
        [FromQuery(Name = "min_rating")] decimal? minRating,
        [FromQuery] int? zoom,
        CancellationToken cancellationToken = default)
    {
        var query = new SearchListingsQuery(
            lat, lng, radiusKm, swLat, swLng, neLat, neLng,
            checkIn, checkOut, guests, minPrice, maxPrice,
            propertyType, roomType, amenities, bedrooms, instantBook, minRating,
            null, null, 500);

        var result = await search.GetMapPinsAsync(query, zoom, cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : ProblemFor(result.Error);
    }

    [HttpGet("api/places/suggest")]
    [AllowAnonymous]
    [ProducesResponseType<IReadOnlyList<PlaceSuggestionResponse>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> SuggestPlaces(
        [FromQuery] string q = "",
        CancellationToken cancellationToken = default)
    {
        var result = await search.SuggestPlacesAsync(q, cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : ProblemFor(result.Error);
    }

    [HttpPost("api/admin/search/reindex")]
    [Authorize(Policy = "Admin")]
    [ProducesResponseType<ReindexResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Reindex(CancellationToken cancellationToken)
    {
        var result = await search.ReindexAllAsync(cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : ProblemFor(result.Error);
    }

    private IActionResult ProblemFor(Error? error)
    {
        if (error is null)
        {
            return Problem(statusCode: StatusCodes.Status500InternalServerError);
        }

        var status = error.Type switch
        {
            ErrorType.Validation => StatusCodes.Status422UnprocessableEntity,
            ErrorType.NotFound => StatusCodes.Status404NotFound,
            _ => StatusCodes.Status500InternalServerError
        };

        return Problem(
            statusCode: status,
            title: ReasonPhrases.GetReasonPhrase(status),
            detail: error.Description,
            extensions: new Dictionary<string, object?> { ["code"] = error.Code });
    }
}
