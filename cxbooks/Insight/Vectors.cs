namespace Cxbooks.Insight;

/// <summary>What sets each book apart from the others: its words, weighed by how few other books have them.</summary>
/// <param name="Weights">For each book, its words and their weights; the squares of one book add up to one.</param>
/// <param name="Forms">For each word, a form to show.</param>
public sealed record Vectors(Dictionary<string, float>[] Weights, Dictionary<string, string> Forms)
{
    private const int FewestBooks = 3;
    // A word that a third of the books have says little about any of them.
    private const double MostBooks = 0.34;

    /// <summary>Weighs the words of all the books. Names are left out: a hero called John makes no two books alike.</summary>
    public static Vectors Of(IReadOnlyList<Term[]> books)
    {
        var inBooks = new Dictionary<string, int>();
        var named = new Dictionary<string, int>();
        var forms = new Dictionary<string, (string Form, int Count)>();
        foreach (var term in books.SelectMany(terms => terms))
        {
            inBooks[term.Stem] = inBooks.GetValueOrDefault(term.Stem) + 1;
            if (term.IsName) named[term.Stem] = named.GetValueOrDefault(term.Stem) + 1;
            if (term.Count > forms.GetValueOrDefault(term.Stem).Count) forms[term.Stem] = (term.Form, term.Count);
        }
        bool Counts(string stem) => inBooks[stem] >= FewestBooks && inBooks[stem] <= Math.Max(FewestBooks, books.Count * MostBooks)
            && named.GetValueOrDefault(stem) * 2 < inBooks[stem];

        var weights = books.Select(terms =>
        {
            var book = terms.Where(term => Counts(term.Stem))
                .ToDictionary(term => term.Stem, term => (float)((1 + Math.Log(term.Count)) * Math.Log((double)books.Count / inBooks[term.Stem])));
            var length = MathF.Sqrt(book.Values.Sum(weight => weight * weight));
            return length == 0 ? book : book.ToDictionary(pair => pair.Key, pair => pair.Value / length);
        }).ToArray();
        return new Vectors(weights, forms.ToDictionary(pair => pair.Key, pair => pair.Value.Form));
    }

    /// <summary>How alike every two books are, from zero to one.</summary>
    public float[][] Similarities()
    {
        var having = new Dictionary<string, List<(int Book, float Weight)>>();
        for (int i = 0; i < Weights.Length; i++)
        {
            foreach (var (stem, weight) in Weights[i])
            {
                if (!having.TryGetValue(stem, out var list)) having[stem] = list = [];
                list.Add((i, weight));
            }
        }
        var result = new float[Weights.Length][];
        Parallel.For(0, Weights.Length, i =>
        {
            var row = new float[Weights.Length];
            foreach (var (stem, weight) in Weights[i])
            {
                foreach (var (book, other) in having[stem]) row[book] += weight * other;
            }
            result[i] = row;
        });
        return result;
    }
}
