using System.Text.RegularExpressions;
using AngleSharp.Dom;
using AngleSharp.Html.Parser;

namespace Cxbooks.Reading;

/// <summary>Reads web pages that were saved to disk.</summary>
public sealed partial class HtmlReader : IBookReader
{
    private static readonly HashSet<string> Blocks =
        ["P", "DIV", "BR", "LI", "TR", "H1", "H2", "H3", "H4", "H5", "H6", "BLOCKQUOTE", "PRE", "SECTION", "ARTICLE", "DT", "DD", "TD", "TH", "TABLE", "UL", "OL"];
    private static readonly HashSet<string> Skipped = ["SCRIPT", "STYLE", "NOSCRIPT", "TEMPLATE", "HEAD"];

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();

    /// <inheritdoc/>
    public string Name => "Web pages";

    /// <inheritdoc/>
    public IReadOnlyList<string> Extensions => [".html", ".htm", ".xhtml"];

    /// <inheritdoc/>
    public BookContent? Read(string path, CancellationToken stop)
    {
        var bytes = File.ReadAllBytes(path);
        // The parser finds the encoding that the page itself names; without one, UTF-8 that is not valid is an old page.
        using var stream = new MemoryStream(bytes);
        var document = new HtmlParser().ParseDocument(stream);
        if (document.Body?.TextContent.Contains('\uFFFD') == true && TextFileReader.Decode(bytes) is { } text) document = new HtmlParser().ParseDocument(text);
        var title = document.Title is { } given ? Spaces().Replace(given, " ").Trim() : "";
        return BookContent.OfText(Paging.Paginate(Paragraphs(document.Body)), title.Length > 0 ? title : null);
    }

    /// <summary>The text of an element, a paragraph for each block.</summary>
    public static IEnumerable<string> Paragraphs(INode? root)
    {
        if (root is null) return [];
        var paragraphs = new List<string>();
        var line = new System.Text.StringBuilder();
        Walk(root);
        End();
        return paragraphs;

        void End()
        {
            var text = Spaces().Replace(line.ToString(), " ").Trim();
            if (text.Length > 0) paragraphs.Add(text);
            line.Clear();
        }
        void Walk(INode node)
        {
            foreach (var child in node.ChildNodes)
            {
                if (child is IText text) line.Append(text.Data);
                if (child is not IElement element) continue;
                var name = element.TagName.ToUpperInvariant();
                if (Skipped.Contains(name)) continue;
                bool block = Blocks.Contains(name);
                if (block) End();
                Walk(element);
                if (block) End();
            }
        }
    }
}
