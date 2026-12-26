using StayFlow.Modules.Media.Domain;
using StayFlow.SharedKernel.Common;

namespace StayFlow.Modules.Media.Services;

public interface IFileValidator
{
    Result ValidateImage(string contentType, long sizeBytes, byte[] content);
}

public sealed class FileValidator : IFileValidator
{
    public Result ValidateImage(string contentType, long sizeBytes, byte[] content)
    {
        if (!MediaLimits.AllowedImageContentTypes.Contains(contentType, StringComparer.OrdinalIgnoreCase))
        {
            return Fail("image_content_type_not_allowed", "Only JPEG, PNG and WebP images are accepted.", ErrorType.Validation);
        }

        if (sizeBytes <= 0 || sizeBytes > MediaLimits.MaxImageSizeBytes)
        {
            return Fail("image_size_invalid", "The image file exceeds the 10 MB limit.", ErrorType.PayloadTooLarge);
        }

        if (content.Length != sizeBytes)
        {
            return Fail("image_size_mismatch", "The declared size does not match the uploaded content.", ErrorType.Validation);
        }

        if (!IsJpeg(content) && !IsPng(content) && !IsWebP(content))
        {
            return Fail("image_magic_bytes_invalid", "The file content does not match an allowed image type.", ErrorType.Validation);
        }

        return Result.Success();
    }

    private static bool IsJpeg(byte[] bytes) =>
        bytes.Length >= 3 && bytes[0] == 0xFF && bytes[1] == 0xD8 && bytes[2] == 0xFF;

    private static bool IsPng(byte[] bytes) =>
        bytes.Length >= 8 && bytes[0] == 0x89 && bytes[1] == (byte)'P' && bytes[2] == (byte)'N' &&
        bytes[3] == (byte)'G' && bytes[4] == 0x0D && bytes[5] == 0x0A && bytes[6] == 0x1A && bytes[7] == 0x0A;

    private static bool IsWebP(byte[] bytes) =>
        bytes.Length >= 12 &&
        bytes[0] == (byte)'R' && bytes[1] == (byte)'I' && bytes[2] == (byte)'F' && bytes[3] == (byte)'F' &&
        bytes[8] == (byte)'W' && bytes[9] == (byte)'E' && bytes[10] == (byte)'B' && bytes[11] == (byte)'P';

    private static Result Fail(string code, string description, ErrorType type) =>
        Result.Failure(new Error(code, description, type));
}
