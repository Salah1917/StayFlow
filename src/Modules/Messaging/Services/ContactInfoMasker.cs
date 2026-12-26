using System.Text.RegularExpressions;

namespace StayFlow.Modules.Messaging.Services;

/// <summary>
/// Masks email addresses and phone-like patterns in pre-booking messages
/// to discourage moving off-platform before a confirmed booking exists.
/// </summary>
public static partial class ContactInfoMasker
{
    public static (string Body, bool WasMasked) MaskIfNeeded(string rawText, bool hasConfirmedBooking)
    {
        if (hasConfirmedBooking || string.IsNullOrWhiteSpace(rawText))
        {
            return (rawText, false);
        }

        var masked = rawText;
        var changed = false;

        var afterEmail = EmailRegex().Replace(masked, _ =>
        {
            changed = true;
            return "[email hidden]";
        });

        var afterPhone = PhoneRegex().Replace(afterEmail, _ =>
        {
            changed = true;
            return "[phone hidden]";
        });

        return (afterPhone, changed);
    }

    [GeneratedRegex(@"[a-zA-Z0-9._%+\-]+@[a-zA-Z0-9.\-]+\.[a-zA-Z]{2,}", RegexOptions.Compiled)]
    private static partial Regex EmailRegex();

    [GeneratedRegex(@"(?<!\d)(?:\+?\d[\d\s\-\(\)\.]{6,}\d)(?!\d)", RegexOptions.Compiled)]
    private static partial Regex PhoneRegex();
}
