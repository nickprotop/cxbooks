using System.IO.Compression;
using System.Xml;
using System.Xml.Linq;

namespace Cxbooks.Reading;

/// <summary>Reads Word documents, the <c>.docx</c> ones: a zip with the text as XML.</summary>
public sealed class WordReader : IBookReader
{
    private static readonly XNamespace Word = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";

    /// <inheritdoc/>
    public string Name => "Word";

    /// <inheritdoc/>
    public IReadOnlyList<string> Extensions => [".docx"];

    /// <inheritdoc/>
    public BookContent? Read(string path, CancellationToken stop)
    {
        try
        {
            using var zip = ZipFile.OpenRead(path);
            if (zip.GetEntry("word/document.xml") is not { } entry) return null;
            using var stream = entry.Open();
            using var reader = XmlReader.Create(stream, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit });
            var paragraphs = XDocument.Load(reader).Descendants(Word + "p").Select(paragraph => string.Concat(paragraph.Descendants().Select(Text)));
            return BookContent.OfText(Paging.Paginate(paragraphs));
        }
        catch (Exception e) when (e is InvalidDataException or XmlException) { return null; }
    }

    private static string Text(XElement element) => element.Name.LocalName switch
    {
        "t" when element.Name.Namespace == Word => element.Value,
        "tab" or "br" when element.Name.Namespace == Word => " ",
        _ => "",
    };
}
