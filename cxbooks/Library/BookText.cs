using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Cxbooks.Library;

/// <summary>One word of a page.</summary>
/// <param name="Text">As it is written.</param>
/// <param name="Folded">Lower case, without accents.</param>
/// <param name="StartsSentence">Whether a capital here says nothing about the word.</param>
public readonly record struct Word(string Text, string Folded, bool StartsSentence)
{
    /// <summary>A capital and then small letters, in the middle of a sentence: written like a name.</summary>
    public bool LooksLikeName => !StartsSentence && Text.Length > 1 && char.IsUpper(Text[0]) && !char.IsUpper(Text[1]);
}

/// <summary>How the text of a book is cut into words and compared.</summary>
public static partial class BookText
{
    [GeneratedRegex(@"[\p{L}\p{N}]+")]
    private static partial Regex WordPattern();

    /// <summary>
    /// Lower case, without accents, with one form of sigma, and with joined letters taken apart, so that θάλασσας
    /// and ΘΑΛΑΣΣΑΣ are equal, and influenza is found where the print joined its f and l.
    /// </summary>
    public static string Fold(string text)
    {
        var decomposed = text.ToLowerInvariant().Normalize(NormalizationForm.FormKD);
        var folded = new StringBuilder(decomposed.Length);
        foreach (var c in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
                folded.Append(c == 'ς' ? 'σ' : c);
        }
        return folded.ToString();
    }

    /// <summary>The words of a query, folded.</summary>
    public static string[] QueryWords(string query) => [.. WordPattern().Matches(Fold(query)).Select(m => m.Value)];

    /// <summary>A pattern that finds the words of a query in folded text; null when the query has none.</summary>
    public static Regex? Matcher(string query, bool wholeWord)
    {
        var words = QueryWords(query);
        if (words.Length == 0) return null;
        return new Regex(@"(?<![\p{L}\p{N}])(" + string.Join('|', words) + ")" + (wholeWord ? @"(?![\p{L}\p{N}])" : ""));
    }

    /// <summary>The words of a page, in order.</summary>
    public static IEnumerable<Word> Words(string page)
    {
        int end = 0;
        bool first = true;
        foreach (Match m in WordPattern().Matches(page))
        {
            bool starts = first || BreaksSentence(page.AsSpan(end, m.Index - end));
            first = false;
            end = m.Index + m.Length;
            yield return new Word(m.Value.Normalize(NormalizationForm.FormKC), Fold(m.Value), starts);
        }
    }

    /// <summary>Small letters, with the right sigma at the end: a word in capitals does not say which one it is.</summary>
    public static string Lower(string word)
    {
        var lower = word.ToLowerInvariant();
        return lower.EndsWith('σ') ? lower[..^1] + 'ς' : lower;
    }

    /// <summary>
    /// Whether a word is the noise that some old PDFs give instead of Greek, where most letters are Latin ones
    /// with accents.
    /// </summary>
    public static bool IsGarbled(string word) => word.Count(c => c is >= '\u0080' and < '\u0250') * 3 > word.Length;

    private static bool BreaksSentence(ReadOnlySpan<char> between) => between.ContainsAnyExcept(" \n\r\t,'’");

    /// <summary>
    /// The pages without the line that repeats at their top or bottom. A title printed on every page is not what
    /// the book talks about.
    /// </summary>
    public static string[] WithoutRunningLines(string[] pages)
    {
        const int EnoughPages = 10;
        const double Repeats = 0.1;
        if (pages.Length < EnoughPages) return pages;

        var edges = new Dictionary<string, int>();
        foreach (var page in pages)
        {
            var lines = Lines(page);
            if (lines.Length == 0) continue;
            Count(Edge(lines[0]));
            if (lines.Length > 1) Count(Edge(lines[^1]));
        }
        return [.. pages.Select(Clean)];

        void Count(string line) => edges[line] = edges.GetValueOrDefault(line) + 1;
        bool Running(string line) => edges.GetValueOrDefault(Edge(line)) > pages.Length * Repeats;
        string Clean(string page)
        {
            var lines = Lines(page).AsSpan();
            if (lines.Length > 0 && Running(lines[0])) lines = lines[1..];
            if (lines.Length > 0 && Running(lines[^1])) lines = lines[..^1];
            return string.Join('\n', lines!);
        }
    }

    private static string[] Lines(string page) => page.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    /// <summary>A line without its page number, which differs on every page.</summary>
    private static string Edge(string line) => string.Concat(line.Where(char.IsLetter));
}
