using Cxbooks.Library;
using SharpConsoleUI;
using SharpConsoleUI.Builders;
using SharpConsoleUI.Controls;
using SharpConsoleUI.Drawing;
using SharpConsoleUI.Layout;
using SharpConsoleUI.Parsing;

namespace Cxbooks.UI;

/// <summary>The one window: the search box, the four screens, and the keys that work on all of them.</summary>
public sealed class MainWindow
{
    private const int MinColumns = 60, MinRows = 20;
    private const int DrawEveryMilliseconds = 200;
    private readonly ConsoleWindowSystem _system;
    private readonly Session _session;
    private readonly Covers _covers;
    private readonly Screen[] _screens;
    private readonly LibraryScreen _library;
    private readonly PixelSurface _pixels = new();
    private readonly MouseCanvas _canvas;
    private readonly Window _window;
    private readonly List<(int From, int To, Screen Screen)> _tabs = [];
    private Screen _screen;
    private long _lastDraw;
    private int _drawWaits;

    public MainWindow(ConsoleWindowSystem system, Session session)
    {
        (_system, _session, _covers) = (system, session, new Covers(system, session.Library));
        _library = new LibraryScreen(session, _covers);
        _screens = [new SearchScreen(session, _covers), new MapScreen(session, _covers), new XRayScreen(session, _covers), _library];
        _screen = _library;

        _canvas = new MouseCanvas { Name = "canvas", AutoSize = true, HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Fill };
        _canvas.Paint += (_, e) => Draw(e.Graphics);
        _canvas.CanvasMouseClick += (_, e) => Click(e.CanvasX, e.CanvasY);
        _canvas.Dragged += (column, row, columns, rows) => Mouse(() => _screen.Drag(column, row, columns, rows));
        _canvas.Wheeled += (column, row, up) => Mouse(() => _screen.Wheel(column, row, up));
        _canvas.DoubleClicked += (column, row) => Mouse(() => DoubleClick(column, row));
        _window = new WindowBuilder(system).HideTitle().Borderless().Maximized().WithBackgroundColor(Look.Back).AddControl(_canvas).BuildAndShow();
        _window.PreviewKeyPressed += (_, e) =>
        {
            if (!Key(e.KeyInfo)) return;
            e.Handled = true;
            _canvas.Refresh();
        };
        session.Changed += _canvas.Refresh;
        _covers.Ready += _canvas.Refresh;
        session.Library.Changed += LibraryChanged;
        session.Library.Updated += () => system.EnqueueOnUIThread(() => session.SearchAgain(keepBook: true));
    }

    /// <summary>Starts to read, and shows the search when a query is given.</summary>
    public void Start(string query)
    {
        if (query.Length > 0)
        {
            Show(_screens[0]);
            _session.SetQuery(query);
        }
        _session.Library.Start(_session.Options);
        if (_session.Options.Folders.Length == 0) OpenOptions();
    }

    /// <summary>Comes from the reading thread, for every book; draws only a few times each second.</summary>
    private void LibraryChanged()
    {
        var library = _session.Library;
        long now = Environment.TickCount64;
        bool soon = now - Interlocked.Read(ref _lastDraw) < DrawEveryMilliseconds && !library.Done && library.Error is null;
        if (soon || Interlocked.Exchange(ref _drawWaits, 1) == 1) return;
        Interlocked.Exchange(ref _lastDraw, now);
        _system.EnqueueOnUIThread(() =>
        {
            Interlocked.Exchange(ref _drawWaits, 0);
            _library.Measure();
            _canvas.Refresh();
        });
    }

    private void Show(Screen screen)
    {
        // The first screen is there before it is shown, and a click on the tab in front changes nothing.
        if (screen != _screen || screen is not XRayScreen)
        {
            (_session.Holds, _session.WantsMostAbout) = (false, false);
            _screen = screen;
            screen.Shown();
        }
        _canvas.Refresh();
    }

    private void OpenOptions() => OptionsDialog.Show(_system, _window, _session, _covers);

    private bool Key(ConsoleKeyInfo key)
    {
        if ((key.Modifiers & ConsoleModifiers.Control) != 0)
        {
            switch (key.Key)
            {
                case ConsoleKey.O: OpenOptions(); return true;
                case ConsoleKey.U: _session.SetQuery(""); return true;
                default: return false;
            }
        }
        if (_screen.Key(key)) return true;
        var query = _session.Query;
        switch (key.Key)
        {
            case ConsoleKey.Tab:
                int by = (key.Modifiers & ConsoleModifiers.Shift) != 0 ? _screens.Length - 1 : 1;
                Show(_screens[(Array.IndexOf(_screens, _screen) + by) % _screens.Length]);
                return true;
            case ConsoleKey.Enter:
                if (_session.Current is not null || _screen is XRayScreen) Show(_screens[_screen is XRayScreen ? 0 : 2]);
                return true;
            case ConsoleKey.Escape: _session.SetQuery(""); return true;
            case ConsoleKey.Backspace:
                if (query.Length > 0) _session.SetQuery(query[..^1]);
                return true;
        }
        if (char.IsControl(key.KeyChar)) return false;
        // The wall of covers has nothing to show for a word; the other three screens do.
        if (_screen is LibraryScreen) Show(_screens[0]);
        _session.SetQuery(query + key.KeyChar);
        return true;
    }

    private void Click(int column, int row)
    {
        if (row == 0)
        {
            if (_tabs.Find(tab => column >= tab.From && column < tab.To).Screen is { } screen) Show(screen);
            return;
        }
        _screen.Click(column, row);
        _canvas.Refresh();
    }

    private void DoubleClick(int column, int row)
    {
        if (_screen.BookAt(column, row) is not { } book)
        {
            _screen.DoubleClick(column, row);
            return;
        }
        _screen.Click(column, row);
        if (book.State == BookState.Text) Show(_screens[2]);
    }

    private void Mouse(Action act)
    {
        act();
        _canvas.Refresh();
    }

    private void Draw(CanvasGraphics graphics)
    {
        var s = _pixels;
        s.EnsureSize(graphics.Width, graphics.Height);
        s.Fill(Look.Back);
        s.ClearText();
        if (s.Width < MinColumns || s.Rows < MinRows)
        {
            s.Text(1, 1, "Make the window larger".Cut(s.Width - 2), Look.Ink);
        }
        else
        {
            // The box after the screen, or the light of a star near the top would shine over it.
            _screen.Draw(s);
            if (_screen is not LibraryScreen) DrawSearchBox(s);
            DrawFrame(s);
        }
        s.Present(graphics, Look.Back);
    }

    private void DrawFrame(PixelSurface s)
    {
        s.FillRect(0, 0, s.Width, 2, Look.Panel);
        s.Text(2, 0, "[bold]CXBOOKS[/]", Look.Amber);
        _tabs.Clear();
        int x = 13;
        foreach (var screen in _screens)
        {
            bool front = screen == _screen;
            s.Text(x, 0, front ? $"[bold underline]{screen.Name}[/]" : screen.Name, front ? Look.Ink : Look.Dim);
            _tabs.Add((x, x + screen.Name.Length, screen));
            x += screen.Name.Length + 3;
        }
        var library = _session.Library;
        if (library is { Done: false, Total: > 0 })
        {
            if (_screen is not LibraryScreen)
            {
                var reading = $"reading {library.Books.Length:N0} of {library.Total:N0}";
                s.Text(s.Width - 2 - reading.Length, 0, reading, Look.Dim);
            }
            int width = (int)((long)s.Width * library.Books.Length / library.Total);
            for (int i = 0; i < width; i++) s.Set(i, 2, PixelSurface.Lerp(Look.Rose, Look.Amber, (double)i / s.Width));
        }
        s.FillRect(0, s.Height - 2, s.Width, 2, Look.Panel);
        s.Text(2, s.Rows - 1, $"{_screen.Hint}   Tab next screen   Ctrl+O options   Ctrl+Q quit".Cut(s.Width - 4), Look.Dim);
    }

    private void DrawSearchBox(PixelSurface s)
    {
        s.FillRect(2, 4, s.Width - 4, 6, Look.Panel);
        s.FillRect(2, 4, 1, 6, Look.Amber);
        var library = _session.Library;
        int searched = library.Books.Count(book => book.State == BookState.Text && _session.Options.Searches(book));
        var info = _session.Error is { } error ? error
            : _session.Found is { } found ? _screen.Counts(found, searched) ?? $"{found.TotalPages:N0} pages in {found.Hits.Length:N0} of {searched:N0} books, {found.Milliseconds:0} ms"
            : $"{searched:N0} books";
        info = info.Cut(s.Width / 2);
        s.Text(s.Width - 5 - info.Length, 3, MarkupParser.Escape(info), _session.Error is null ? Look.Dim : Look.Rose);
        const string Cursor = "▏";
        var query = _session.Query;
        int room = s.Width - 14 - info.Length;
        // The end of a long query is where the user types.
        if (query.Length > room) query = query[^Math.Max(0, room)..];
        s.Text(5, 3, _session.Query.Length == 0 ? Cursor.In(Look.Amber) + "type a word".In(Look.Dim) : query.Bold() + Cursor.In(Look.Amber), Look.Ink);
    }
}
