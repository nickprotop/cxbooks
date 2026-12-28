using System.Collections.Concurrent;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Cxbooks.Reading;

namespace Cxbooks.Library;

/// <summary>
/// The books on this computer: reads the files of the chosen folders in the background, keeps their text and
/// covers, and searches them. Searching works while it reads.
/// </summary>
/// <remarks>The events come from the reading thread, not from the UI thread.</remarks>
public sealed partial class LibraryStore : IDisposable
{
    private const int WaitingBooks = 12;
    private const int ShuffleSeed = 5;
    /// <summary>Goes up when words are compared in another way, so that an older index is made again.</summary>
    private const string IndexVersion = "2";
    private static readonly TimeSpan CommitEvery = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan StopWithin = TimeSpan.FromSeconds(20);

    private readonly IBookReader[] _readers;
    private readonly string _text, _covers, _index, _list, _committing, _version;
    private readonly Lock _gate = new();
    private readonly List<Book> _books = [];
    private SearchIndex? _open;
    private Options _options = new([]);
    private CancellationTokenSource _stop = new();
    private Task _work = Task.CompletedTask;
    private long _wordsRead;

    public LibraryStore(string root, params IBookReader[] readers)
    {
        Root = Path.GetFullPath(root);
        _readers = readers;
        _text = Directory.CreateDirectory(Path.Combine(root, "text")).FullName;
        _covers = Directory.CreateDirectory(Path.Combine(root, "covers")).FullName;
        _index = Path.Combine(root, "index");
        _list = Path.Combine(root, "books.jsonl");
        _committing = Path.Combine(root, "committing");
        _version = Path.Combine(root, "index-version");
    }

    /// <summary>The folder with everything the library keeps.</summary>
    public string Root { get; }

    /// <summary>The books read so far, with the newest last, also those a search does not see yet.</summary>
    public Book[] Books { get; private set; } = [];

    /// <summary>How many files the folders have.</summary>
    public int Total { get; private set; }

    /// <summary>Whether everything has been read.</summary>
    public bool Done { get; private set; }

    /// <summary>Why the reading stopped, or null.</summary>
    public string? Error { get; private set; }

    /// <summary>Words read since the program started.</summary>
    public long WordsRead => Interlocked.Read(ref _wordsRead);

    /// <summary>Something in the properties changed.</summary>
    public event Action? Changed;

    /// <summary>A search can now find more books.</summary>
    public event Action? Updated;

    /// <summary>One reader for each kind of file.</summary>
    public IReadOnlyList<IBookReader> Readers => _readers;

    /// <summary>What must be installed to read every kind of file that is wanted; empty when nothing is missing.</summary>
    public string[] Missing => [.. _readers.Where(reader => _options.Reads(reader.Name)).Select(reader => reader.Missing).OfType<string>()];

    private IBookReader? ReaderOf(string path) =>
        Array.Find(_readers, reader => reader.Missing is null && _options.Reads(reader.Name) && reader.Extensions.Contains(Path.GetExtension(path).ToLowerInvariant()));

    public string CoverPath(Book book) => Path.Combine(_covers, book.Id + ".png");

    /// <summary>The text of a book, page by page.</summary>
    public string[] PagesOf(Book book) => File.ReadAllText(TextPath(book.Id)).Split('\f');

    private string TextPath(string id) => Path.Combine(_text, id + ".txt");

    /// <summary>Starts to read in the background, and continues where the last run stopped.</summary>
    public void Start(Options options)
    {
        _options = options;
        Done = false;
        Error = null;
        _stop = new CancellationTokenSource();
        var stop = _stop.Token;
        _work = Task.Run(() =>
        {
            try
            {
                Read(options, stop);
            }
            catch (OperationCanceledException) { }
            catch (Exception e)
            {
                Error = (e as AggregateException)?.InnerException?.Message ?? e.Message;
                File.WriteAllText(Path.Combine(Root, "error.log"), e.ToString());
                Changed?.Invoke();
            }
        });
    }

    /// <summary>Stops the reading, keeps what was read, and starts again with these options.</summary>
    public Task RestartAsync(Options options) => Task.Run(() =>
    {
        _stop.Cancel();
        _work.Wait();
        Start(options);
    });

    /// <summary>Waits until the reading ends.</summary>
    public Task Completion => _work;

    /// <summary>Searches the books; null when the query has no words or nothing has been read yet.</summary>
    public Found? Search(string query, Options options)
    {
        SearchIndex? index;
        Book[] books;
        lock (_gate) (index, books) = (_open, [.. _books]);
        return index?.Search(query, books, options, IsVisible);
    }

    /// <summary>The books of one folder.</summary>
    public Book[] In(string folder) => [.. Books.Where(book => Options.IsUnder(book.Path, folder))];

    private bool IsVisible(Book book) => ReaderOf(book.Path) is not null && Array.Exists(_options.Folders, folder => Options.IsUnder(book.Path, folder));

    private void Read(Options options, CancellationToken stop)
    {
        var known = LoadList();
        bool again = !OpenLast(known);
        if (again) known = StartIndexAgain(known);

        var files = FindFiles(options.Folders);
        var todo = files.Where(file => again || !known.ContainsKey(file.Id)).ToArray();
        Total = files.Length;
        if (todo.Length > 0) ReadFiles(todo, known, options.Readers, stop);
        Done = true;
        Changed?.Invoke();
    }

    private Dictionary<string, Book> LoadList() => File.Exists(_list)
        ? File.ReadLines(_list).Select(line => JsonSerializer.Deserialize<Book>(line)!).DistinctBy(book => book.Id).ToDictionary(book => book.Id)
        : [];

    /// <summary>Opens the index of the last run. False when it does not agree with the list of books.</summary>
    private bool OpenLast(Dictionary<string, Book> known)
    {
        // The marker stays when a run ended between the commit of the index and the list.
        if (File.Exists(_committing) || known.Count == 0 || !Directory.Exists(_index)) return false;
        if (!File.Exists(_version) || File.ReadAllText(_version) != IndexVersion) return false;
        var open = SearchIndex.Open(_index);
        if (open.BookCount > known.Count) return false;
        lock (_gate)
        {
            _books.Clear();
            _books.AddRange(known.Values);
            _open = open;
        }
        Books = [.. known.Values.Where(IsVisible)];
        Total = Books.Length;
        Changed?.Invoke();
        Updated?.Invoke();
        return true;
    }

    /// <summary>Drops the index and the list. The saved text stays, so the files need not be read again.</summary>
    private Dictionary<string, Book> StartIndexAgain(Dictionary<string, Book> known)
    {
        lock (_gate)
        {
            _books.Clear();
            _open = null;
        }
        if (Directory.Exists(_index)) Directory.Delete(_index, recursive: true);
        File.Delete(_list);
        File.Delete(_committing);
        File.WriteAllText(_version, IndexVersion);
        return known;
    }

    private readonly record struct BookFile(string Path, string Shelf, string Id);

    private BookFile[] FindFiles(string[] folders)
    {
        var search = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true };
        // @eaDir is where a Synology NAS keeps its thumbnails. The library keeps text files too, and they are no books.
        return [.. folders.Where(Directory.Exists)
            .SelectMany(folder => Directory.EnumerateFiles(folder, "*", search).Select(path => (path, shelf: Path.GetFileName(folder))))
            .Where(file => ReaderOf(file.path) is not null && !file.path.Contains($"{Path.DirectorySeparatorChar}@eaDir{Path.DirectorySeparatorChar}", StringComparison.Ordinal) && !Options.IsUnder(file.path, Root))
            .DistinctBy(file => file.path)
            .Select(file => new BookFile(file.path, file.shelf, IdOf(file.path)))];
    }

    private static string IdOf(string path) => Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(path)))[..14];

    private void ReadFiles(BookFile[] files, Dictionary<string, Book> known, int readers, CancellationToken stop)
    {
        // Mixed, so that the first minutes already have something from every shelf.
        new Random(ShuffleSeed).Shuffle(files);
        using var ready = new BlockingCollection<(Book Book, string[] Pages)>(WaitingBooks);
        using var index = new IndexBuilder(_index);
        var pending = new List<Book>();
        var sinceCommit = Stopwatch.StartNew();
        var reading = Task.Run(() =>
        {
            try
            {
                Parallel.ForEach(files, new ParallelOptions { MaxDegreeOfParallelism = readers, CancellationToken = stop },
                    file => ready.Add(ReadOne(file, known.GetValueOrDefault(file.Id), stop), stop));
            }
            finally
            {
                ready.CompleteAdding();
            }
        }, CancellationToken.None);

        try
        {
            foreach (var (book, pages) in ready.GetConsumingEnumerable(stop))
            {
                int place;
                lock (_gate) place = _books.Count + pending.Count;
                index.Add(place, pages);
                pending.Add(book);
                Interlocked.Add(ref _wordsRead, book.Words);
                lock (_gate) Books = [.. _books.Concat(pending).Where(IsVisible)];
                Changed?.Invoke();
                if (sinceCommit.Elapsed < CommitEvery) continue;
                Commit(index, pending);
                sinceCommit.Restart();
            }
        }
        catch (OperationCanceledException)
        {
            Commit(index, pending);
            try { reading.Wait(CancellationToken.None); } catch (AggregateException) { }
            throw;
        }
        Commit(index, pending);
        reading.GetAwaiter().GetResult();
    }

    private void Commit(IndexBuilder index, List<Book> pending)
    {
        if (pending.Count == 0) return;
        File.WriteAllText(_committing, "");
        index.Commit();
        File.AppendAllLines(_list, pending.Select(book => JsonSerializer.Serialize(book)));
        File.Delete(_committing);
        var open = SearchIndex.Open(_index);
        lock (_gate)
        {
            _books.AddRange(pending);
            _open = open;
        }
        pending.Clear();
        Updated?.Invoke();
    }

    private (Book, string[]) ReadOne(BookFile file, Book? known, CancellationToken stop)
    {
        var saved = TextPath(file.Id);
        if (known is { State: not BookState.Text }) return (known, []);
        if (known is not null && File.Exists(saved)) return (known, File.ReadAllText(saved).Split('\f'));

        var reader = ReaderOf(file.Path)!;
        var content = reader.Read(file.Path, stop);
        var (author, title) = NameOf(file.Path);
        Book Result(BookState state, string[] pages) =>
            new(file.Id, file.Path, content?.Title ?? title, content?.Author ?? author, file.Shelf, state, pages.Length, pages.Sum(CountWords));

        if (content is null) return (Result(BookState.Failed, []), []);
        reader.SaveCover(file.Path, Path.Combine(_covers, file.Id + ".png"), stop);
        if (!content.HasText) return (Result(BookState.Scan, []), []);

        // Soft hyphens only say where a line may break. Inside a word they would hide it from every search.
        string[] pages = [.. content.Pages.Select(page => page.Replace("\u00AD", ""))];
        File.WriteAllText(saved + ".tmp", string.Join('\f', pages));
        File.Move(saved + ".tmp", saved, overwrite: true);
        return (Result(BookState.Text, pages), pages);
    }

    private static int CountWords(string page) => page.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length;

    [GeneratedRegex(@"[\s_]+")]
    private static partial Regex Spaces();

    /// <summary>The author and the title of a file named "Author - Title.pdf".</summary>
    public static (string Author, string Title) NameOf(string path)
    {
        var name = Spaces().Replace(Path.GetFileNameWithoutExtension(path).Normalize(), " ").Trim();
        int dash = name.IndexOf(" - ", StringComparison.Ordinal);
        return dash > 0 ? (name[..dash].Trim(), name[(dash + 3)..].Trim()) : ("", name);
    }

    public void Dispose()
    {
        _stop.Cancel();
        try { _work.Wait(StopWithin); } catch (AggregateException) { }
    }
}
