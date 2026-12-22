namespace XRay.Office.Core.Formats;

/// <summary>Reads the base64 a document holds.</summary>
public static class Base64Text
{
    /// <summary>
    /// <see cref="Convert.FromBase64String"/>, also for text whose last symbol before the padding has unused
    /// bits set. .NET 11 rejects those, as RFC 4648 3.5 allows; careless encoders write them, and the data
    /// is whole.
    /// </summary>
    /// <exception cref="FormatException">The text is not base64.</exception>
    public static byte[] Decode(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        int end = text.Length, padding = 0;
        while (end > 0 && (text[end - 1] == '=' || char.IsWhiteSpace(text[end - 1])))
        {
            if (text[--end] == '=') padding++;
        }

        if (end == 0 || padding is not (1 or 2)) return Convert.FromBase64String(text);

        const string Alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789+/";
        int value = Alphabet.IndexOf(text[end - 1], StringComparison.Ordinal);
        int kept = value & (padding == 2 ? 0b110000 : 0b111100);
        return value < 0 || kept == value
            ? Convert.FromBase64String(text)
            : Convert.FromBase64String(string.Concat(text.AsSpan(0, end - 1), Alphabet.AsSpan(kept, 1), text.AsSpan(end)));
    }
}
