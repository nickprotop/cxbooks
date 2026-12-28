using Cxbooks.Library;

namespace Cxbooks.Insight;

/// <summary>Someone or something in a book, and where.</summary>
/// <param name="Name">How the book writes it most often.</param>
/// <param name="Forms">Its forms, folded, to find it on a page.</param>
/// <param name="OnPage">How often each page has it.</param>
public sealed record Strand(string Name, HashSet<string> Forms, int[] OnPage)
{
    public int Total { get; } = OnPage.Sum();
}

/// <summary>What runs through a book from the first page to the last: the people of a story, the subjects of a textbook.</summary>
public sealed record XRay(string BookId, bool IsStory, int Pages, Strand[] People, Strand[] Subjects)
{
    private const int MostStrands = 10;
    private const int FewestTimes = 8;
    private const double NameShare = 0.85;
    private const int ShortestName = 3;
    private const int ShortestRoot = 4;
    // Stories talk: someone says something to somebody, over and over. Textbooks hardly do.
    private const double StoryShare = 0.004;
    private static readonly HashSet<string> Talk = ["ειπε", "ειπα", "ρωτησε", "απαντησε", "μου", "σου", "said", "asked", "she", "her", "him"];
    private static readonly char[] GreekEndings = ['α', 'ε', 'η', 'ι', 'ο', 'υ', 'ω'];

    /// <summary>
    /// The part of a name that stays the same in all its cases: Σόνια and Σόνιας, Πορφύρης and Πορφύρη. A name in
    /// Latin letters does not change.
    /// </summary>
    public static string RootOf(string folded)
    {
        if (folded.Length <= ShortestRoot || folded[^1] is < 'α' or > 'ω') return folded;
        var root = folded.AsSpan();
        if (root[^1] is 'σ' or 'ν') root = root[..^1];
        for (int i = 0; i < 2 && root.Length > ShortestRoot && GreekEndings.Contains(root[^1]); i++) root = root[..^1];
        return root.ToString();
    }

    private sealed class Tally(int pages)
    {
        public int Inside, Named;
        public readonly int[] OnPage = new int[pages];
        public readonly Dictionary<string, int> Written = [];
        public readonly HashSet<string> Forms = [];

        public void Add(Word word, int page)
        {
            OnPage[page]++;
            Written[word.Text] = Written.GetValueOrDefault(word.Text) + 1;
            Forms.Add(word.Folded);
        }

        public Strand ToStrand() => new(Written.MaxBy(form => form.Value).Key, Forms, OnPage);
    }

    /// <summary>Reads a book.</summary>
    /// <param name="subjects">The words that set the book apart, from the map; they become its subjects.</param>
    public static XRay Of(string bookId, string[] pages, IEnumerable<string> subjects)
    {
        var names = new Dictionary<string, Tally>();
        var topics = subjects.Select(word => BookTerms.StemOf(BookText.Fold(word))).OfType<string>().Distinct().ToDictionary(stem => stem, _ => new Tally(pages.Length));
        long words = 0, talk = 0;
        var clean = BookText.WithoutRunningLines(pages);
        for (int page = 0; page < clean.Length; page++)
        {
            foreach (var word in BookText.Words(clean[page]))
            {
                words++;
                if (Talk.Contains(word.Folded)) talk++;
                if (BookTerms.StemOf(word.Folded) is { } stem && topics.TryGetValue(stem, out var topic)) topic.Add(word, page);
                if (word.Folded.Length < ShortestName || char.IsDigit(word.Folded[0])) continue;
                var root = RootOf(word.Folded);
                if (!names.TryGetValue(root, out var name)) names[root] = name = new Tally(pages.Length);
                if (!word.StartsSentence)
                {
                    name.Inside++;
                    if (word.LooksLikeName) name.Named++;
                }
                if (char.IsUpper(word.Text[0])) name.Add(word, page);
            }
        }
        var people = names.Values.Where(name => name.Named >= FewestTimes && name.Named >= name.Inside * NameShare)
            .Select(name => name.ToStrand()).OrderByDescending(strand => strand.Total).Take(MostStrands).ToArray();
        var about = topics.Values.Where(topic => topic.Forms.Count > 0).Select(topic => topic.ToStrand()).Take(MostStrands).ToArray();
        return new XRay(bookId, talk > words * StoryShare, pages.Length, people, about);
    }
}
