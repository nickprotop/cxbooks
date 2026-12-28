using System.Text;

namespace Cxbooks.Reading;

/// <summary>Reads plain text and Markdown.</summary>
public sealed class TextFileReader : IBookReader
{
    private const int GreekWindows = 1253, WesternWindows = 1252;
    // Greek text in an old encoding is almost only high bytes; French or German has a few.
    private const double GreekShare = 0.3;

    static TextFileReader() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    /// <inheritdoc/>
    public string Name => "Text and Markdown";

    /// <inheritdoc/>
    public IReadOnlyList<string> Extensions => [".txt", ".md", ".markdown"];

    /// <inheritdoc/>
    public BookContent? Read(string path, CancellationToken stop) =>
        Decode(File.ReadAllBytes(path)) is { } text ? BookContent.OfText(Paging.Paginate(text.Split('\n'))) : null;

    /// <summary>The text of a file in UTF-8, in UTF-16 with a mark, or in the old encodings of Windows; null for a binary.</summary>
    public static string? Decode(byte[] bytes)
    {
        if (bytes.AsSpan().StartsWith(Encoding.Unicode.Preamble) || bytes.AsSpan().StartsWith(Encoding.BigEndianUnicode.Preamble))
        {
            using var reader = new StreamReader(new MemoryStream(bytes), detectEncodingFromByteOrderMarks: true);
            return reader.ReadToEnd();
        }
        if (bytes.Contains((byte)0)) return null;
        try
        {
            return new UTF8Encoding(false, throwOnInvalidBytes: true).GetString(bytes).TrimStart('\uFEFF');
        }
        catch (DecoderFallbackException)
        {
            int high = bytes.Count(b => b >= 0x80), letters = high + bytes.Count(b => char.IsAsciiLetter((char)b));
            return Encoding.GetEncoding(high > letters * GreekShare ? GreekWindows : WesternWindows).GetString(bytes);
        }
    }
}
