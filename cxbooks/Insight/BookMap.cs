using System.Text.Json;
using Cxbooks.Library;

namespace Cxbooks.Insight;

/// <summary>A book on the map.</summary>
/// <param name="Id">The book.</param>
/// <param name="X">From zero at the left to one.</param>
/// <param name="Y">From zero at the top to one.</param>
/// <param name="Closest">The books most like it, the closest first.</param>
/// <param name="Words">The words that set it apart from the others.</param>
public sealed record MapPoint(string Id, double X, double Y, string[] Closest, string[] Words);

/// <summary>A part of the map, named after the words its books share.</summary>
public sealed record MapRegion(double X, double Y, string Name);

/// <summary>All the books with text on a plane, alike ones near each other.</summary>
public sealed record BookMap(MapPoint[] Points, MapRegion[] Regions)
{
    private const int CloseBooks = 4;
    private const int OwnWords = 10;
    private const int BooksInRegion = 45;
    private const int MostRegions = 14;
    private const int GroupRounds = 30;

    private sealed record Saved(int Version, string[] Books, BookMap Map);
    /// <summary>Goes up when words are counted or compared in another way.</summary>
    private const int Version = 2;

    /// <summary>
    /// Makes the map, or loads the last one when the books are still the same. The words of each book are kept in
    /// <paramref name="folder"/>, so that a new book costs only its own reading.
    /// </summary>
    public static BookMap Make(LibraryStore library, string folder, CancellationToken stop, Action<double>? progress = null)
    {
        Directory.CreateDirectory(folder);
        var books = library.Books.Where(book => book.State == BookState.Text).OrderBy(book => book.Id, StringComparer.Ordinal).ToArray();
        var ids = books.Select(book => book.Id).ToArray();
        var file = Path.Combine(folder, "map.json");
        if (Load(file) is { } saved && saved.Version == Version && saved.Books.SequenceEqual(ids)) return saved.Map;

        var terms = new Term[books.Length][];
        int done = 0;
        Parallel.For(0, books.Length, new ParallelOptions { CancellationToken = stop, MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount / 2) }, i =>
        {
            var own = Path.Combine(folder, $"{books[i].Id}.v{Version}.terms");
            if (File.Exists(own))
            {
                terms[i] = BookTerms.Load(own);
            }
            else
            {
                terms[i] = BookTerms.Of(library.PagesOf(books[i]));
                BookTerms.Save(own, terms[i]);
            }
            progress?.Invoke((double)Interlocked.Increment(ref done) / books.Length);
        });
        stop.ThrowIfCancellationRequested();
        var map = From(ids, terms);
        File.WriteAllText(file, JsonSerializer.Serialize(new Saved(Version, ids, map)));
        return map;
    }

    private static Saved? Load(string file)
    {
        try { return File.Exists(file) ? JsonSerializer.Deserialize<Saved>(File.ReadAllText(file)) : null; }
        catch (JsonException) { return null; }
    }

    /// <summary>Places books by their words.</summary>
    public static BookMap From(string[] ids, IReadOnlyList<Term[]> terms)
    {
        var vectors = Vectors.Of(terms);
        var alike = vectors.Similarities();
        var places = Layout2D.Place(alike);
        var names = terms.Select(book => book.Where(term => term.IsName).Select(term => term.Stem).ToHashSet()).ToArray();
        var points = ids.Select((id, i) => new MapPoint(id, places[i].X, places[i].Y,
            [.. Enumerable.Range(0, ids.Length).Where(j => j != i && alike[i][j] > 0).OrderByDescending(j => alike[i][j]).Take(CloseBooks).Select(j => ids[j])],
            [.. vectors.Weights[i].OrderByDescending(pair => pair.Value).Where(pair => !names[i].Contains(pair.Key)).Take(OwnWords).Select(pair => vectors.Forms[pair.Key])])).ToArray();
        return new BookMap(points, NameRegions(places, vectors));
    }

    private static MapRegion[] NameRegions((double X, double Y)[] places, Vectors vectors)
    {
        int count = Math.Min(MostRegions, places.Length / BooksInRegion);
        if (count < 2) return [];
        // Centres start far from each other, so the groups do not depend on luck.
        var centres = new List<(double X, double Y)> { places[0] };
        while (centres.Count < count) centres.Add(places.MaxBy(place => centres.Min(centre => Far(place, centre))));
        var group = new int[places.Length];
        for (int round = 0; round < GroupRounds; round++)
        {
            for (int i = 0; i < places.Length; i++) group[i] = Enumerable.Range(0, count).MinBy(c => Far(places[i], centres[c]));
            for (int c = 0; c < count; c++)
            {
                var members = places.Where((_, i) => group[i] == c).ToArray();
                if (members.Length > 0) centres[c] = (members.Average(m => m.X), members.Average(m => m.Y));
            }
        }

        var everywhere = Sum(Enumerable.Range(0, places.Length));
        var used = new HashSet<string>();
        var regions = new List<MapRegion>();
        foreach (var c in Enumerable.Range(0, count).OrderByDescending(c => group.Count(g => g == c)))
        {
            var members = Enumerable.Range(0, places.Length).Where(i => group[i] == c).ToArray();
            if (members.Length < 3) continue;
            var here = Sum(members);
            var name = here.Where(pair => !used.Contains(pair.Key))
                .OrderByDescending(pair => pair.Value / members.Length - (everywhere[pair.Key] - pair.Value) / Math.Max(1, places.Length - members.Length))
                .Take(2).Select(pair => pair.Key).ToArray();
            used.UnionWith(name);
            regions.Add(new MapRegion(centres[c].X, centres[c].Y, string.Join(", ", name.Select(stem => vectors.Forms[stem]))));
        }
        return [.. regions];

        static double Far((double X, double Y) a, (double X, double Y) b) => (a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y);
        Dictionary<string, float> Sum(IEnumerable<int> members)
        {
            var sum = new Dictionary<string, float>();
            foreach (var i in members)
                foreach (var (stem, weight) in vectors.Weights[i]) sum[stem] = sum.GetValueOrDefault(stem) + weight;
            return sum;
        }
    }
}
