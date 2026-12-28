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
    private const int FewestPages = 3;
    private const double NameShare = 0.85;
    private const int ShortestName = 3;
    private const int ShortestRoot = 4;
    // Stories talk: someone says something to somebody, over and over. Textbooks hardly do.
    private const double StoryShare = 0.004;
    private static readonly HashSet<string> Talk = ["ειπε", "ειπα", "ρωτησε", "απαντησε", "μου", "σου", "said", "asked", "she", "her", "him"];
    private static readonly HashSet<string> Addresses = ["https"];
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

    /// <summary>A word or a name of the book while it is being read, and afterwards to compare with others.</summary>
    internal sealed class Tally
    {
        public int Inside, Named, Total;
        public readonly List<(int Page, int Times)> On = [];
        public readonly Dictionary<string, int> Written = [];
        public readonly HashSet<string> Forms = [];

        public void Add(Word word, string written, int page)
        {
            Total++;
            if (On.Count > 0 && On[^1].Page == page) On[^1] = (page, On[^1].Times + 1); else On.Add((page, 1));
            Written[written] = Written.GetValueOrDefault(written) + 1;
            Forms.Add(word.Folded);
        }

        public Strand ToStrand(int pages)
        {
            var onPage = new int[pages];
            foreach (var (page, times) in On) onPage[page] = times;
            return new Strand(Written.MaxBy(form => form.Value).Key, Forms, onPage);
        }
    }

    /// <summary>Reads a book.</summary>
    public static XRay Of(string bookId, string[] pages)
    {
        var names = new Dictionary<string, Tally>();
        var topics = new Dictionary<string, Tally>();
        long words = 0, talk = 0;
        var clean = BookText.WithoutRunningLines(pages);
        for (int page = 0; page < clean.Length; page++)
        {
            foreach (var word in BookText.Words(clean[page]))
            {
                words++;
                if (Talk.Contains(word.Folded)) talk++;
                if (BookTerms.StemOf(word.Folded) is { } stem && !BookText.IsGarbled(word.Text) && !Addresses.Contains(word.Folded))
                    Of(topics, stem).Add(word, word.LooksLikeName ? word.Text : BookText.Lower(word.Text), page);
                if (word.Folded.Length < ShortestName || char.IsDigit(word.Folded[0])) continue;
                var name = Of(names, RootOf(word.Folded));
                if (!word.StartsSentence)
                {
                    name.Inside++;
                    if (word.LooksLikeName) name.Named++;
                }
                if (char.IsUpper(word.Text[0])) name.Add(word, word.Text, page);
            }
        }
        bool story = talk > words * StoryShare;
        var people = names.Values.Where(name => name.Named >= FewestTimes && name.Named >= name.Inside * NameShare).OrderByDescending(name => name.Total).ToArray();
        var subjects = Concentration.Subjects([.. topics.Values.Where(topic => topic.Total >= FewestTimes)], pages.Length, MostStrands);
        // Short words are mostly grammar, but Mina is somebody. In a textbook short names are only abbreviations.
        var shortNames = story ? people.Where(name => name.Forms.All(form => form.Length < BookTerms.ShortestWord)) : [];
        return new XRay(bookId, story, pages.Length, [.. people.Take(MostStrands).Select(name => name.ToStrand(pages.Length))], [.. subjects.Select(topic => topic.ToStrand(pages.Length))])
        {
            Words = [.. topics.Values.Concat(shortNames).Where(word => word.On.Count >= FewestPages)]
        };

        static Tally Of(Dictionary<string, Tally> tallies, string key) => tallies.TryGetValue(key, out var tally) ? tally : tallies[key] = new Tally();
    }

    /// <summary>Every word that is on a few pages.</summary>
    internal Tally[] Words { get; init; } = [];

    /// <summary>
    /// The words that go together with something: they are on its pages much more often than on the other pages.
    /// </summary>
    /// <param name="onPage">How often each page has it.</param>
    /// <param name="isItself">Whether a word is what was asked for, so that it does not go with itself.</param>
    public Strand[] GoingWith(int[] onPage, Func<string, bool> isItself)
    {
        int with = onPage.Count(times => times > 0), without = Pages - with;
        if (with < FewestPages || without == 0) return [];
        return [.. Words.Select(word => (word, bond: Bond(word))).Where(pair => pair.bond > 0).OrderByDescending(pair => pair.bond)
            .Where(pair => !pair.word.Forms.Any(isItself)).Take(MostStrands).Select(pair => pair.word.ToStrand(Pages))];

        // How surprising the shared pages would be if the two had nothing to do with each other (the log-likelihood ratio).
        double Bond(Tally word)
        {
            int both = word.On.Count(on => onPage[on.Page] > 0), alone = word.On.Count - both;
            if (both < FewestPages || (double)both / with <= (double)alone / without) return 0;
            return Part(both) + Part(with - both) + Part(alone) + Part(without - alone) - Part(with) - Part(without)
                - Part(both + alone) - Part(Pages - both - alone) + Part(Pages);
        }
        static double Part(double count) => count > 0 ? count * Math.Log(count) : 0;
    }
}
