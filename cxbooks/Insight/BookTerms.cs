using Cxbooks.Library;

namespace Cxbooks.Insight;

/// <summary>A word of one book, with its endings taken together.</summary>
/// <param name="Stem">The beginning that all its forms share.</param>
/// <param name="Form">The form the book uses most, to show.</param>
/// <param name="Count">How often the book has it.</param>
/// <param name="IsName">Whether the book writes it like a name.</param>
public sealed record Term(string Stem, string Form, int Count, bool IsName);

/// <summary>Counts what a book talks about.</summary>
public static class BookTerms
{
    /// <summary>Shorter words are mostly grammar, in Greek and in English.</summary>
    public const int ShortestWord = 5;
    // Seven letters join the endings of most Greek and English words and still keep different words apart.
    private const int StemLength = 7;
    private const int FewestTimes = 3;
    private const int MostTerms = 1500;
    private const double NameShare = 0.6;

    /// <summary>The beginning that stands for all forms of a word; null for a word that is too short or has digits.</summary>
    public static string? StemOf(string folded) =>
        folded.Length < ShortestWord || !folded.All(char.IsLetter) ? null : folded[..Math.Min(StemLength, folded.Length)];

    private sealed class Tally
    {
        public int Count, Inside, Named;
        public readonly Dictionary<string, int> Forms = [];
    }

    /// <summary>The words the book uses most, the most used first.</summary>
    public static Term[] Of(string[] pages)
    {
        var tallies = new Dictionary<string, Tally>();
        foreach (var page in BookText.WithoutRunningLines(pages))
        {
            foreach (var word in BookText.Words(page))
            {
                if (StemOf(word.Folded) is not { } stem || BookText.IsGarbled(word.Text)) continue;
                if (!tallies.TryGetValue(stem, out var tally)) tallies[stem] = tally = new Tally();
                tally.Count++;
                if (!word.StartsSentence) tally.Inside++;
                if (word.LooksLikeName) tally.Named++;
                var form = word.Text.ToLowerInvariant();
                // A word in capitals does not say which sigma ends it.
                if (form[^1] == 'σ') form = form[..^1] + 'ς';
                tally.Forms[form] = tally.Forms.GetValueOrDefault(form) + 1;
            }
        }
        return [.. tallies.Where(pair => pair.Value.Count >= FewestTimes)
            .OrderByDescending(pair => pair.Value.Count).ThenBy(pair => pair.Key, StringComparer.Ordinal)
            .Take(MostTerms)
            .Select(pair => new Term(pair.Key, pair.Value.Forms.MaxBy(form => form.Value).Key, pair.Value.Count,
                pair.Value.Named > pair.Value.Inside * NameShare))];
    }

    public static void Save(string file, Term[] terms) =>
        File.WriteAllLines(file, terms.Select(term => $"{term.Stem}\t{term.Form}\t{term.Count}\t{(term.IsName ? 1 : 0)}"));

    public static Term[] Load(string file) => [.. File.ReadLines(file).Select(line =>
    {
        var parts = line.Split('\t');
        return new Term(parts[0], parts[1], int.Parse(parts[2]), parts[3] == "1");
    })];
}
