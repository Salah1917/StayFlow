using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using StayFlow.Modules.Media.Contracts;
using StayFlow.SharedKernel.Common;

namespace StayFlow.Modules.Media.Controllers;

[Route("api/host/listings/{listingId:guid}/photos")]
[ApiController]
[Authorize(Policy = "Host")]
public sealed class ListingPhotosController(IMediaApi media) : ControllerBase
{
    [HttpPost]
    [Consumes("multipart/form-data")]
    [ProducesResponseType<ListingPhotoResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    [ProducesResponseType(StatusCodes.Status413PayloadTooLarge)]
    [ProducesResponseType(StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> UploadPhoto(
        Guid listingId,
        IFormFile file,
        [FromForm] string? caption = null,
        CancellationToken cancellationToken = default)
    {
        if (file is null || file.Length == 0)
        {
            return ProblemFor(new Error("file_required", "A non-empty image file is required.", ErrorType.Validation));
        }

        using var stream = new MemoryStream();
        await file.CopyToAsync(stream, cancellationToken);

        var result = await media.AddListingPhotoAsync(
            listingId,
            GetUserId(),
            file.FileName,
            file.ContentType,
            stream.ToArray(),
            caption,
            cancellationToken);

        return result.IsSuccess
            ? StatusCode(StatusCodes.Status201Created, result.Value)
            : ProblemFor(result.Error);
    }

    [HttpPut("order")]
    [ProducesResponseType<IReadOnlyList<ListingPhotoResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> ReorderPhotos(
        Guid listingId,
        ReorderListingPhotosRequest request,
        CancellationToken cancellationToken = default)
    {
        var result = await media.ReorderListingPhotosAsync(listingId, GetUserId(), request, cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : ProblemFor(result.Error);
    }

    [HttpPut("{photoId:guid}")]
    [ProducesResponseType<ListingPhotoResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> UpdatePhoto(
        Guid listingId,
        Guid photoId,
        UpdateListingPhotoRequest request,
        CancellationToken cancellationToken = default)
    {
        var result = await media.UpdateListingPhotoAsync(listingId, photoId, GetUserId(), request, cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : ProblemFor(result.Error);
    }

    [HttpDelete("{photoId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DeletePhoto(
        Guid listingId,
        Guid photoId,
        CancellationToken cancellationToken = default)
    {
        var result = await media.DeleteListingPhotoAsync(listingId, photoId, GetUserId(), cancellationToken);
        return result.IsSuccess ? NoContent() : ProblemFor(result.Error);
    }

    private Guid GetUserId()
    {
        var raw = User.FindFirstValue("user_id")
            ?? User.FindFirstValue("sub")
            ?? User.FindFirstValue(ClaimTypes.NameIdentifier);
        return Guid.TryParse(raw, out var id) ? id : throw new UnauthorizedAccessException();
    }

    private IActionResult ProblemFor(Error? error)
    {
        if (error is null)
        {
            return Problem(statusCode: StatusCodes.Status500InternalServerError);
        }

        var status = error.Type switch
        {
            ErrorType.NotFound => StatusCodes.Status404NotFound,
            ErrorType.Validation => StatusCodes.Status422UnprocessableEntity,
            ErrorType.Unauthorized => StatusCodes.Status401Unauthorized,
            ErrorType.Forbidden => StatusCodes.Status403Forbidden,
            ErrorType.Conflict => StatusCodes.Status409Conflict,
            ErrorType.PayloadTooLarge => StatusCodes.Status413PayloadTooLarge,
            _ => StatusCodes.Status500InternalServerError
        };

        return Problem(
            statusCode: status,
            title: ReasonPhrases.GetReasonPhrase(status),
            detail: error.Description,
            extensions: new Dictionary<string, object?> { ["code"] = error.Code });
    }
}
