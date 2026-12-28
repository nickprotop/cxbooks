using System.IO.Compression;
using System.Xml;
using System.Xml.Linq;
using AngleSharp.Html.Parser;

namespace Cxbooks.Reading;

/// <summary>Reads EPUB books: a zip with web pages, and a file that says their order.</summary>
public sealed class EpubReader : IBookReader
{
    /// <inheritdoc/>
    public string Name => "EPUB";

    /// <inheritdoc/>
    public IReadOnlyList<string> Extensions => [".epub"];

    /// <inheritdoc/>
    public BookContent? Read(string path, CancellationToken stop)
    {
        try
        {
            using var zip = ZipFile.OpenRead(path);
            // A protected book has its text encrypted; the same file is also there for fonts only, which is fine.
            if (zip.GetEntry("META-INF/rights.xml") is not null || Package(zip) is not { } package) return null;
            var paragraphs = new List<string>();
            foreach (var chapter in package.Reading)
            {
                stop.ThrowIfCancellationRequested();
                if (Find(zip, chapter) is not { } entry) continue;
                using var stream = entry.Open();
                paragraphs.AddRange(HtmlReader.Paragraphs(new HtmlParser().ParseDocument(stream).Body));
            }
            return BookContent.OfText(Paging.Paginate(paragraphs), package.Title, package.Author);
        }
        catch (Exception e) when (e is InvalidDataException or XmlException) { return null; }
    }

    /// <inheritdoc/>
    public void SaveCover(string path, string picture, CancellationToken stop)
    {
        try
        {
            using var zip = ZipFile.OpenRead(path);
            if (Package(zip)?.Cover is { } cover) Find(zip, cover)?.ExtractToFile(picture, overwrite: true);
        }
        catch (Exception e) when (e is InvalidDataException or XmlException) { }
    }

    private sealed record Contents(string? Title, string? Author, string[] Reading, string? Cover);

    private static Contents? Package(ZipArchive zip)
    {
        var file = Load(zip, "META-INF/container.xml")?.Descendants().FirstOrDefault(e => e.Name.LocalName == "rootfile")?.Attribute("full-path")?.Value;
        if (file is null || Load(zip, file) is not { } package) return null;
        var folder = file.Contains('/') ? file[..(file.LastIndexOf('/') + 1)] : "";
        var items = Named("item").Where(item => item.Attribute("id") is not null && item.Attribute("href") is not null)
            .DistinctBy(item => item.Attribute("id")!.Value).ToDictionary(item => item.Attribute("id")!.Value);
        string? Text(string name) => Named(name).Select(e => e.Value.Trim()).FirstOrDefault(value => value.Length > 0);
        string Path(XElement item) => folder + Uri.UnescapeDataString(item.Attribute("href")!.Value);

        // EPUB 3 marks the cover among the items, EPUB 2 names it in the data of the book.
        var cover = items.Values.FirstOrDefault(item => item.Attribute("properties")?.Value.Split(' ').Contains("cover-image") == true)
            ?? items.GetValueOrDefault(Named("meta").FirstOrDefault(meta => meta.Attribute("name")?.Value == "cover")?.Attribute("content")?.Value ?? "");
        return new Contents(Text("title"), Text("creator"),
            [.. Named("itemref").Select(item => items.GetValueOrDefault(item.Attribute("idref")?.Value ?? "")).OfType<XElement>().Select(Path)],
            cover is null ? null : Path(cover));

        IEnumerable<XElement> Named(string name) => package.Descendants().Where(e => e.Name.LocalName == name);
    }

    private static ZipArchiveEntry? Find(ZipArchive zip, string path)
    {
        // "../" is allowed in the names inside.
        var parts = new List<string>();
        foreach (var part in path.Split('/'))
        {
            if (part == ".." && parts.Count > 0) parts.RemoveAt(parts.Count - 1);
            else if (part is not (".." or ".")) parts.Add(part);
        }
        return zip.GetEntry(string.Join('/', parts));
    }

    private static XDocument? Load(ZipArchive zip, string path)
    {
        if (Find(zip, path) is not { } entry) return null;
        using var stream = entry.Open();
        using var reader = XmlReader.Create(stream, new XmlReaderSettings { DtdProcessing = DtdProcessing.Ignore });
        return XDocument.Load(reader);
    }
}
