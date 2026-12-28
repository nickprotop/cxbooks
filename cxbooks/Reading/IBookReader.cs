namespace Cxbooks.Reading;

/// <summary>What a file gave.</summary>
/// <param name="Pages">The text, page by page.</param>
/// <param name="HasText">False for a scan: it has pages, but only as pictures.</param>
/// <param name="Title">The title the file itself gives, or null to take the file name.</param>
/// <param name="Author">The author the file itself gives, or null.</param>
public sealed record BookContent(string[] Pages, bool HasText, string? Title = null, string? Author = null)
{
    /// <summary>The content of a file whose text can be read directly: any letters at all are its text.</summary>
    public static BookContent OfText(string[] pages, string? title = null, string? author = null) =>
        new(pages, pages.Any(page => page.Any(char.IsLetter)), title, author);
}

/// <summary>Takes the text and the cover out of one kind of file. It never writes to the file.</summary>
public interface IBookReader
{
    /// <summary>The kind of file, as people call it.</summary>
    string Name { get; }

    /// <summary>What does the reading, for the options.</summary>
    string Uses => "Built in, needs nothing else";

    /// <summary>The endings of the files it reads, with the dot, in small letters.</summary>
    IReadOnlyList<string> Extensions { get; }

    /// <summary>What must be installed first, or null when it can read.</summary>
    string? Missing => null;

    /// <summary>The text, or null when the file cannot be read.</summary>
    BookContent? Read(string path, CancellationToken stop);

    /// <summary>Saves a picture of the cover, as PNG or JPEG. A book without one is fine.</summary>
    void SaveCover(string path, string picture, CancellationToken stop) { }
}

/// <summary>Cuts text without pages of its own into pages.</summary>
public static class Paging
{
    /// <summary>About one page of a paperback.</summary>
    public const int PageLength = 1800;

    /// <summary>Joins paragraphs into pages. A paragraph is cut only when it is longer than a page.</summary>
    public static string[] Paginate(IEnumerable<string> paragraphs)
    {
        var pages = new List<string>();
        var page = new System.Text.StringBuilder();
        foreach (var paragraph in paragraphs)
        {
            foreach (var part in Parts(paragraph.TrimEnd()))
            {
                if (page.Length > 0 && page.Length + part.Length > PageLength) End();
                page.Append(part).Append('\n');
            }
        }
        if (page.Length > 0) End();
        return [.. pages];

        void End()
        {
            // A form feed separates the pages in the saved text.
            var text = page.ToString().Replace('\f', '\n').TrimEnd();
            if (text.Length > 0) pages.Add(text);
            page.Clear();
        }
    }

    private static IEnumerable<string> Parts(string paragraph)
    {
        while (paragraph.Length > PageLength)
        {
            int space = paragraph.LastIndexOf(' ', PageLength);
            int cut = space > 0 ? space : PageLength;
            yield return paragraph[..cut];
            paragraph = paragraph[cut..].TrimStart();
        }
        yield return paragraph;
    }
}
