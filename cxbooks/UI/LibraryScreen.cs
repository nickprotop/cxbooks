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
    private Book[] _shown = [];

    public override string Name => "Library";
    public override string Hint => "click a cover for its X-ray";

    public override bool Key(ConsoleKeyInfo key) => false;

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
    public Book? BookAt(int column, int row)
    {
        int x = (column - 3) / (_cover.Width + 1), y = (row * 2 - FirstPixel) / (_cover.Height + 2);
        if (column < 3 || row * 2 < FirstPixel || x >= _wall.Columns || y >= _wall.Rows) return null;
        int at = y * _wall.Columns + x;
        return at < _shown.Length ? _shown[at] : null;
    }

    public override void Click(int column, int row)
    {
        if (BookAt(column, row) is { State: BookState.Text } book) Session.Bring(book);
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
        if (books.Length > 0)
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
        _shown = [.. books.Where(book => Session.Options.ShowScans || book.State == BookState.Text).TakeLast(_wall.Columns * _wall.Rows)];
        for (int i = 0; i < _shown.Length; i++)
        {
            int x = 3 + i % _wall.Columns * (_cover.Width + 1), y = FirstPixel + i / _wall.Columns * (_cover.Height + 2);
            if (!done && i == _shown.Length - 1) s.FillRect(x - 1, y - 1, _cover.Width + 2, _cover.Height + 2, Look.Amber);
            DrawCover(s, _shown[i], x, y, _cover.Width, _cover.Height, _shown[i].State == BookState.Text ? 1 : ScanStrength);
        }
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
