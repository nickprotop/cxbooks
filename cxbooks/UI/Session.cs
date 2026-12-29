using Cxbooks.Insight;
using Cxbooks.Library;
using SharpConsoleUI;

namespace Cxbooks.UI;

/// <summary>What the screens share: the query, what it found, and the book in front. Used on the UI thread.</summary>
public sealed class Session
{
    private const int CloseTogether = 8;
    private const int FewestPages = 5;
    private readonly ConsoleWindowSystem _system;
    private readonly string _optionsFile;
    private readonly Dictionary<string, XRay> _xrays = [];
    private readonly HashSet<string> _reading = [];
    private int _search;
    private bool _mapping;
    private int _mappedBooks;

    public Session(ConsoleWindowSystem system, LibraryStore library, string optionsFile)
    {
        _system = system;
        _optionsFile = optionsFile;
        Library = library;
        Options = Options.Load(optionsFile);
    }

    public LibraryStore Library { get; }
    public Options Options { get; private set; }
    public string Query { get; private set; } = "";
    public Found? Found { get; private set; }
    public string? Error { get; private set; }

    /// <summary>The book in front, on every screen.</summary>
    public Book? Current { get; private set; }

    /// <summary>Whether nobody chose the book in front: the map took one, to have a place to start from.</summary>
    public bool IsOnlyAStart { get; private set; }

    /// <summary>Whether the book in front stays there while another word is typed, as in the X-ray.</summary>
    public bool Holds { get; set; }

    /// <summary>Whether the best match is the book that is most about the words, as in the X-ray, which shows only one.</summary>
    public bool WantsMostAbout { get; set; }

    /// <summary>
    /// The results with the books first that have the words on the largest part of their pages. A thick book has nearly
    /// every word on more pages than a thin one that is all about it. A few pages say nothing, so those books come last.
    /// </summary>
    public static Book[] MostAbout(Found found) =>
    [
        .. found.Hits.Where(hit => hit.Pages.Length >= FewestPages).OrderByDescending(hit => (double)hit.Pages.Length / hit.Book.Pages)
            .Concat(found.Hits.Where(hit => hit.Pages.Length < FewestPages).OrderByDescending(hit => hit.Pages.Length)).Select(hit => hit.Book)
    ];

    /// <summary>The map, or null before the first one is ready.</summary>
    public BookMap? Map { get; private set; }

    /// <summary>How much of the next map is ready, from zero to one; null when none is being made.</summary>
    public double? MapProgress { get; private set; }

    /// <summary>Something to draw changed.</summary>
    public event Action? Changed;

    /// <summary>Another book came to the front.</summary>
    public event Action? CurrentChanged;

    /// <summary>The place of the book in front among the results, or zero.</summary>
    public int CurrentHit => Found is null ? 0 : Math.Max(0, Array.FindIndex(Found.Hits, hit => hit.Book.Id == Current?.Id));

    public void Bring(Book? book)
    {
        IsOnlyAStart = false;
        if (book?.Id == Current?.Id) return;
        Current = book;
        CurrentChanged?.Invoke();
        Changed?.Invoke();
    }

    /// <summary>A book for the map to start from, when none is chosen.</summary>
    public void StartSomewhere()
    {
        if (Current is null) (Current, IsOnlyAStart) = (Library.Books.FirstOrDefault(book => book.State == BookState.Text), true);
    }

    /// <summary>Draws again after a while, for something that goes away by itself.</summary>
    public void DrawLater(TimeSpan wait) => Task.Delay(wait).ContinueWith(_ => _system.EnqueueOnUIThread(() => Changed?.Invoke()));

    public void SetQuery(string query)
    {
        Query = query;
        SearchAgain(keepBook: false);
        Changed?.Invoke();
    }

    /// <summary>Repeats the search, because the books, the options or the query changed.</summary>
    public void SearchAgain(bool keepBook)
    {
        int number = ++_search;
        keepBook |= Holds;
        var (query, options) = (Query, Options);
        Task.Run(() =>
        {
            Found? found = null;
            string? error = null;
            try { found = Library.Search(query, options); }
            catch (Exception e) { error = e.Message; }
            _system.EnqueueOnUIThread(() =>
            {
                // A newer key made this answer old.
                if (number != _search) return;
                (Found, Error) = (found, error);
                bool kept = Holds || keepBook && Current is not null && (found is null || found.Hits.Any(hit => hit.Book.Id == Current.Id));
                if (!kept && found is { Hits.Length: > 0 }) Bring(WantsMostAbout ? MostAbout(found)[0] : found.Hits[0].Book);
                Changed?.Invoke();
            });
        });
    }

    public void Apply(Options options)
    {
        bool read = options.Readers != Options.Readers || !options.Folders.SequenceEqual(Options.Folders)
            || Library.Readers.Any(reader => options.Reads(reader.Name) != Options.Reads(reader.Name));
        Options = options;
        options.Save(_optionsFile);
        if (read) ReadAgain(); else SearchAgain(keepBook: true);
        Changed?.Invoke();
    }

    /// <summary>Looks into the folders for new books.</summary>
    public void ReadAgain() => Library.RestartAsync(Options)
        .ContinueWith(_ => _system.EnqueueOnUIThread(() => SearchAgain(keepBook: true)));

    /// <summary>Makes the map when there is none, or when the books changed since and none is being read.</summary>
    public void WantMap()
    {
        int books = Library.Books.Count(book => book.State == BookState.Text);
        if (_mapping || books == 0 || (Map is not null && (books == _mappedBooks || !Library.Done))) return;
        _mapping = true;
        MapProgress = 0;
        Task.Run(() =>
        {
            BookMap? map = null;
            string? error = null;
            int shown = 0;
            try
            {
                map = BookMap.Make(Library, Path.Combine(Library.Root, "insight"), CancellationToken.None, part =>
                {
                    int percent = (int)(part * 100);
                    if (Interlocked.Exchange(ref shown, percent) != percent) _system.EnqueueOnUIThread(() => { MapProgress = part; Changed?.Invoke(); });
                });
            }
            catch (Exception e) { error = e.Message; }
            _system.EnqueueOnUIThread(() =>
            {
                (_mapping, _mappedBooks, MapProgress) = (false, books, null);
                if (map is not null) Map = map;
                Error = error ?? Error;
                Changed?.Invoke();
            });
        });
    }

    /// <summary>The X-ray of the book in front; null while it is being made.</summary>
    public XRay? CurrentXRay()
    {
        if (Current is not { State: BookState.Text } book) return null;
        if (_xrays.TryGetValue(book.Id, out var ready)) return ready;
        if (!_reading.Add(book.Id)) return null;
        Task.Run(() =>
        {
            XRay? made = null;
            string? error = null;
            try { made = XRay.Of(book.Id, Library.PagesOf(book)); }
            catch (Exception e) { error = e.Message; }
            _system.EnqueueOnUIThread(() =>
            {
                _reading.Remove(book.Id);
                Error = error ?? Error;
                if (made is not null) _xrays[book.Id] = made;
                Changed?.Invoke();
            });
        });
        return null;
    }

    /// <summary>
    /// Where to open a book: the first of the pages that have most others close to them. The first page with a word
    /// is usually only the contents. When a word is nearly everywhere, the wider neighbourhood decides.
    /// </summary>
    public static int Densest(int[] pages)
    {
        const int Wide = CloseTogether * 10;
        int best = 0, near = 0, far = 0;
        (int Near, int Far) most = (0, 0);
        for (int from = 0; from < pages.Length; from++)
        {
            while (near < pages.Length && pages[near] <= pages[from] + CloseTogether) near++;
            while (far < pages.Length && pages[far] <= pages[from] + Wide) far++;
            var here = (near - from, far - from);
            if (here.CompareTo(most) <= 0) continue;
            (most, best) = (here, from);
        }
        return best;
    }
}
