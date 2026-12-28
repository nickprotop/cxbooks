namespace Cxbooks.Insight;

/// <summary>
/// Finds what the parts of a book are about: words that are used a lot in a few parts and hardly in the others. A word
/// that is everywhere says nothing about any part.
/// </summary>
internal static class Concentration
{
    private const int MostParts = 60;
    private const int PagesInPart = 4;
    private const int FewestPages = 4;
    // Below this a word is spread so evenly that it is part of the language of the book.
    private const double LeastPerUse = 0.25;
    // Two words with more alike places than this are about the same chapter, and one of them is enough.
    private const double MostAlike = 0.5;

    /// <summary>The subjects, in the order of the book.</summary>
    public static IEnumerable<XRay.Tally> Subjects(XRay.Tally[] words, int pages, int most)
    {
        int parts = Math.Clamp(pages / PagesInPart, 1, MostParts);
        var sizes = new double[parts];
        foreach (var word in words) Fill(word, sizes);
        double all = sizes.Sum();

        var chosen = new List<(XRay.Tally Word, double[] Places)>();
        foreach (var (word, places, _) in words.Where(word => word.On.Count >= FewestPages)
            .Select(word => (word, places: Fill(word, new double[parts])))
            .Select(pair => (pair.word, pair.places, strength: Strength(pair.places, pair.word.Total)))
            .Where(candidate => candidate.strength >= candidate.word.Total * LeastPerUse)
            .OrderByDescending(candidate => candidate.strength))
        {
            if (chosen.Count == most) break;
            if (chosen.All(other => Alike(places, other.Places) < MostAlike)) chosen.Add((word, places));
        }
        return chosen.OrderBy(subject => Array.IndexOf(subject.Places, subject.Places.Max())).Select(subject => subject.Word);

        double[] Fill(XRay.Tally word, double[] places)
        {
            foreach (var (page, times) in word.On) places[(int)((long)page * parts / pages)] += times;
            return places;
        }

        double Strength(double[] places, int total)
        {
            double strength = 0;
            for (int i = 0; i < parts; i++)
                if (places[i] > 0) strength += places[i] * Math.Log(places[i] / total / (sizes[i] / all));
            return strength;
        }
    }

    private static double Alike(double[] a, double[] b)
    {
        double both = 0, inA = 0, inB = 0;
        for (int i = 0; i < a.Length; i++)
        {
            both += a[i] * b[i];
            inA += a[i] * a[i];
            inB += b[i] * b[i];
        }
        return both / Math.Sqrt(inA * inB);
    }
}
