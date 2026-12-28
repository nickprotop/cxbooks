namespace Cxbooks.Library;

/// <summary>What reading a file gave.</summary>
public enum BookState { Text, Scan, Failed }

/// <summary>One book or document of the library.</summary>
/// <param name="Id">A name made from the path; the text and the cover are saved under it.</param>
/// <param name="Path">Where the file is.</param>
/// <param name="Title">The title, from the file itself or from its name.</param>
/// <param name="Author">The author, from the same place; empty when there is none.</param>
/// <param name="Shelf">The name of the folder it was found through.</param>
/// <param name="State">Whether it has text to search.</param>
/// <param name="Pages">Pages with text extracted; zero for a scan.</param>
/// <param name="Words">Words in all the pages.</param>
public sealed record Book(string Id, string Path, string Title, string Author, string Shelf, BookState State, int Pages, int Words)
{
    /// <summary>The author, or the shelf when the file name has no author.</summary>
    public string By => Author.Length > 0 ? Author : Shelf;
}

/// <summary>A book that has the searched words, and the pages that have them, in order from zero.</summary>
public sealed record Hit(Book Book, int[] Pages);

/// <summary>The answer to one search.</summary>
public sealed record Found(string Query, Hit[] Hits, int TotalPages, double Milliseconds);
