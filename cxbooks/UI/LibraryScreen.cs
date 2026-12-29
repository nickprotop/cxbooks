using Cxbooks.Library;
using SharpConsoleUI.Drawing;
using SharpConsoleUI.Parsing;

namespace Cxbooks.UI;

/// <summary>The wall of covers. While the library is read, they come in as you watch.</summary>
public sealed class LibraryScreen(Session session, Covers covers) : Screen(session, covers)
{
    // Largest first: a small library gets large covers.
    private static readonly (int Width, int Height)[] Sizes = [(23, 34), (15, 22), (11, 16), (7, 11)];
    private const int FirstPixel = 18;
    private (int Width, int Height) _cover = Sizes[^1];
    private const int BelowWall = 9;
    private const int GraphHeight = 10;
    private const int MostRates = 400;
    private static readonly TimeSpan RateOver = TimeSpan.FromSeconds(2.5);
    private readonly Queue<(long Time, long Words)> _recent = new();
    private readonly List<double> _rates = [];
    private (int Columns, int Rows) _wall = (1, 1);
    private Book[] _books = [], _shown = [];
    private int _first;
    private string? _chosen;
    private bool _bringChosen;

    public override string Name => "Library";
    public override string Hint => "arrows book   PgUp PgDn page   Enter X-ray";

    private int ChosenAt => _chosen is null ? -1 : Array.FindIndex(_books, book => book.Id == _chosen);

    public override void Shown()
    {
        _chosen = Session.IsOnlyAStart ? null : Session.Current?.Id;
        _bringChosen = true;
    }

    public override bool Key(ConsoleKeyInfo key)
    {
        int page = _wall.Columns * _wall.Rows, at = ChosenAt;
        switch (key.Key)
        {
            case ConsoleKey.LeftArrow: Go(at - 1); return true;
            case ConsoleKey.RightArrow: Go(at + 1); return true;
            case ConsoleKey.UpArrow: Go(at - _wall.Columns >= 0 ? at - _wall.Columns : at); return true;
            case ConsoleKey.DownArrow: Go(at + _wall.Columns); return true;
            case ConsoleKey.PageUp: Go(at - page); return true;
            case ConsoleKey.PageDown: Go(at + page); return true;
            case ConsoleKey.Home: Go(0); return true;
            case ConsoleKey.End: Go(_books.Length - 1); return true;
            // A book without text has no X-ray, and the one that was in front before is not what is chosen here.
            case ConsoleKey.Enter: return at >= 0 && _books[at].State != BookState.Text;
            default: return false;
        }

        // Before anything is chosen, a key starts from what is on the screen.
        void Go(int to)
        {
            if (_books.Length > 0) Choose(_books[Math.Clamp(at < 0 && key.Key is not (ConsoleKey.Home or ConsoleKey.End) ? _first * _wall.Columns : to, 0, _books.Length - 1)]);
        }
    }

    /// <summary>A book without text can be chosen too, to see what it is, but it is never in front on the other screens.</summary>
    private void Choose(Book book)
    {
        _chosen = book.Id;
        _bringChosen = true;
        if (book.State != BookState.Text) return;
        // New books do not take it away.
        Session.Holds = true;
        Session.Bring(book);
    }

    /// <summary>Moves the wall by one row of covers. The chosen book stays chosen.</summary>
    public override void Wheel(int column, int row, bool up) => _first += up ? -1 : 1;

    /// <summary>Takes one more point for the graph of the speed.</summary>
    public void Measure()
    {
        long now = Environment.TickCount64, words = Session.Library.WordsRead;
        _recent.Enqueue((now, words));
        while (_recent.Count > 2 && now - _recent.Peek().Time > RateOver.TotalMilliseconds) _recent.Dequeue();
        var from = _recent.Peek();
        if (now == from.Time) return;
        _rates.Add((words - from.Words) * 1000.0 / (now - from.Time));
        if (_rates.Count > MostRates) _rates.RemoveAt(0);
    }

    /// <summary>The book on a cell of the wall.</summary>
    public override Book? BookAt(int column, int row)
    {
        int x = (column - 3) / (_cover.Width + 1), y = (row * 2 - FirstPixel) / (_cover.Height + 2);
        if (column < 3 || row * 2 < FirstPixel || x >= _wall.Columns || y >= _wall.Rows) return null;
        int at = y * _wall.Columns + x;
        return at < _shown.Length ? _shown[at] : null;
    }

    public override void Click(int column, int row)
    {
        if (BookAt(column, row) is { } book) Choose(book);
    }

    public override void Draw(PixelSurface s)
    {
        var library = Session.Library;
        var books = library.Books;
        int scans = books.Count(book => book.State == BookState.Scan), failed = books.Count(book => book.State == BookState.Failed);
        long pages = books.Sum(book => (long)book.Pages), words = books.Sum(book => (long)book.Words);
        var (title, color) = library switch
        {
            { Error: { } error } => ("Stopped: " + error, Look.Rose),
            { Done: true, Total: 0 } => ("No books yet. Ctrl+O adds a folder", Look.Amber),
            { Done: true } => ("The library is ready", Look.Ink),
            { Total: 0 } => ("Looking for books", Look.Ink),
            _ => ("Reading the library", Look.Ink),
        };
        s.Text(3, 3, title.Cut(s.Width - 6).Bold(), color);
        s.Text(3, 4, $"{books.Length:N0} of {library.Total:N0} files   {pages:N0} pages   {words:N0} words", Look.Dim);
        if (library.Missing.FirstOrDefault() is { } missing) s.Text(3, 5, missing.Cut(s.Width - 6), Look.Amber);
        DrawProgress(s, library.Total == 0 ? 0 : (double)books.Length / library.Total, library.Done);
        DrawWall(s, books, library.Done);

        int row = s.Rows - BelowWall;
        if (ChosenAt is >= 0 and var at)
        {
            var book = _books[at];
            var what = book.State switch { BookState.Text => $"{book.Pages:N0} pages, {book.Words:N0} words", BookState.Scan => "a scan without text", _ => "could not be read" };
            s.Text(3, row, $"{book.Title.Cut(s.Width - 66).Bold()}  {book.Author.Cut(26).In(Look.Dim)}  {what.In(Look.Dim)}", Look.Amber);
        }
        else if (books.Length > 0)
            s.Text(3, row, $"{(library.Done ? "last" : "now")}  {books[^1].Title.Cut(s.Width - 50).Bold()}  {books[^1].Author.Cut(26).In(Look.Dim)}", Look.Ink);
        DrawSpeed(s, row + 1, library.Done);
        int right = s.Width - 32;
        s.Text(right, row + 2, $"{books.Length - scans - failed:N0} books with text", Look.Cyan);
        if (scans > 0) s.Text(right, row + 3, $"{scans:N0} scans without text", Look.Rose);
        if (failed > 0) s.Text(right, row + 4, $"{failed:N0} could not be read", Look.Dim);
    }

    private static void DrawProgress(PixelSurface s, double part, bool done)
    {
        int width = s.Width - 6, filled = (int)(width * Math.Min(1, part));
        s.FillRect(3, 12, width, 2, Look.Faint);
        for (int i = 0; i < filled; i++) s.FillRect(3 + i, 12, 1, 2, PixelSurface.Lerp(Look.Rose, Look.Amber, (double)i / width));
        if (!done && part > 0) s.Glow(3 + filled, 13, 6, Look.Amber, 0.7);
    }

    private void DrawWall(PixelSurface s, Book[] books, bool done)
    {
        const double ScanStrength = 0.28;
        // As many as there will be, so that the covers keep their size while the library is read.
        int expected = Math.Max(Session.Library.Total, books.Length);
        (int Columns, int Rows) Wall((int Width, int Height) size) =>
            (Math.Max(1, (s.Width - 5) / (size.Width + 1)), Math.Max(0, (s.Height - FirstPixel - BelowWall * 2 - 2) / (size.Height + 2)));
        _cover = Array.Find(Sizes, size => Wall(size) is var wall && wall.Columns * wall.Rows >= expected);
        if (_cover.Width == 0) _cover = Sizes[^1];
        _wall = Wall(_cover) is { Rows: > 0 } fits ? fits : (Wall(_cover).Columns, 1);
        _books = [.. books.Where(book => Session.Options.ShowScans || book.State == BookState.Text)];
        int rows = (_books.Length + _wall.Columns - 1) / _wall.Columns, chosen = ChosenAt, last = Math.Max(0, rows - _wall.Rows);
        bool comingIn = !done && chosen < 0 && Session.Library.WordsRead > 0;
        if (comingIn) _first = last;
        else if (_bringChosen && chosen >= 0) _first = Math.Clamp(_first, chosen / _wall.Columns - _wall.Rows + 1, chosen / _wall.Columns);
        _bringChosen = false;
        _first = Math.Clamp(_first, 0, last);
        _shown = [.. _books.Skip(_first * _wall.Columns).Take(_wall.Columns * _wall.Rows)];
        for (int i = 0; i < _shown.Length; i++)
        {
            int x = 3 + i % _wall.Columns * (_cover.Width + 1), y = FirstPixel + i / _wall.Columns * (_cover.Height + 2);
            bool newest = comingIn && i == _shown.Length - 1;
            if (newest || _shown[i].Id == _chosen) s.FillRect(x - 1, y - 1, _cover.Width + 2, _cover.Height + 2, newest ? Look.Cyan : Look.Amber);
            DrawCover(s, _shown[i], x, y, _cover.Width, _cover.Height, _shown[i].State == BookState.Text ? 1 : ScanStrength);
        }
        DrawScrollbar(s, s.Width - 2, FirstPixel - 1, _wall.Rows * (_cover.Height + 2), _first, _wall.Rows, rows);
    }

    private void DrawSpeed(PixelSurface s, int row, bool done)
    {
        if (_rates.Count < 2) return;
        double top = Math.Max(1, _rates.Max());
        s.Text(3, row, $"words per second, {(done ? "" : $"now {_rates[^1]:N0}, ")}best {top:N0}", Look.Dim);
        var shown = _rates.TakeLast(s.Width - 40).ToArray();
        for (int i = 0; i < shown.Length; i++)
        {
            int height = Math.Max(1, (int)(shown[i] / top * GraphHeight));
            for (int j = 0; j < height; j++) s.Set(3 + i, s.Height - 4 - j, PixelSurface.Lerp(Look.Deep, Look.Cyan, (double)j / GraphHeight));
        }
    }
}
