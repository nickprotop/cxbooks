using System.Drawing;
using Cxbooks.UI;
using SharpConsoleUI;
using SharpConsoleUI.Configuration;
using SharpConsoleUI.Drivers;
using SharpConsoleUI.Surfaces;

namespace Cxbooks.Tests;

/// <summary>Uses the whole app like a user: real keys and clicks, and what the screen shows.</summary>
public class AppTests
{
    private sealed class App : IDisposable
    {
        private readonly ConsoleWindowSystem _system;
        private readonly IDisposable _running;
        public HeadlessConsoleDriver Driver { get; }
        public Session Session { get; }

        public App(TestLibrary test, int width = 150, int height = 46, string query = "")
        {
            Driver = new HeadlessConsoleDriver(width, height);
            _system = new ConsoleWindowSystem(Driver, options: new ConsoleWindowSystemOptions(ShowTopPanel: false, ShowBottomPanel: false));
            _system.ThemeStateService.SetTheme(Look.Theme());
            var file = Path.Combine(test.Data, "options.json");
            if (!File.Exists(file)) new Options([test.Novels, test.Medicine]).Save(file);
            Session = new Session(_system, test.Library, file);
            var window = new MainWindow(_system, Session);
            _running = _system.RunInBackground();
            _system.EnqueueOnUIThread(() => window.Start(query));
        }

        public string Screen => _system.ComposedSurface().ToText();

        public void Key(ConsoleKey key, char c = '\0', ConsoleModifiers modifiers = 0) => Driver.SimulateKeyPress(new ConsoleKeyInfo(c, key,
            modifiers.HasFlag(ConsoleModifiers.Shift), modifiers.HasFlag(ConsoleModifiers.Alt), modifiers.HasFlag(ConsoleModifiers.Control)));

        public void Type(string text)
        {
            foreach (var c in text) Key(0, c);
        }

        public async Task Sees(string text)
        {
            for (int i = 0; i < 200; i++)
            {
                if (Screen.Contains(text)) return;
                await Task.Delay(50);
            }
            Assert.Fail($"The screen never showed '{text}':\n{Screen}");
        }

        public async Task SeesNoMore(string text)
        {
            for (int i = 0; i < 200 && Screen.Contains(text); i++) await Task.Delay(50);
            Assert.DoesNotContain(text, Screen);
        }

        public void Dispose() => _running.Dispose();
    }

    private static TestLibrary Books()
    {
        var test = new TestLibrary();
        test.AddSea();
        for (int i = 0; i < 6; i++)
            test.Add(i % 2 == 0 ? test.Novels : test.Medicine, $"Author {i} - Extra {i}", [TestLibrary.Filler, .. Enumerable.Range(0, 12).Select(page => $"and then she said to Sonia that Peter left. seizure seizure seizure captain{page}")]);
        return test;
    }

    [Fact]
    public async Task Typing_greek_finds_the_book_and_shows_the_page()
    {
        using var test = Books();
        using var app = new App(test);
        await app.Sees("The library is ready");
        app.Type("θάλασσ");
        await app.Sees("2 pages in 1 of 8 books");
        await app.Sees("ήταν ήσυχη");
        app.Key(ConsoleKey.RightArrow);
        await app.Sees("ΘΑΛΑΣΣΕΣ του νότου");
        app.Key(ConsoleKey.Escape);
        await app.Sees("type a word");
    }

    [Fact]
    public async Task Another_word_in_the_same_book_opens_at_its_own_place()
    {
        using var test = new TestLibrary();
        test.Add(test.Novels, "One", [TestLibrary.Filler, "alpha", "x", "x", "x", "x", "x", "x", "x", "x", "x", "x", "x", "beta", "beta", "beta"]);
        using var app = new App(test, query: "alpha");
        await app.Sees("page 2 of 16");
        app.Key(ConsoleKey.U, '\u0015', ConsoleModifiers.Control);
        app.Type("beta");
        await app.Sees("page 14 of 16");
    }

    [Fact]
    public async Task The_xray_shows_what_goes_with_the_search_and_F2_the_rest()
    {
        using var test = new TestLibrary();
        test.Add(test.Medicine, "Textbook", [.. Enumerable.Range(0, 60).Select(page =>
            $"top\npatients of the Smith group with {(page < 30 ? "kidney kidney dialysis" : "epilepsy epilepsy seizure")} {new string((char)('a' + page % 26), 6)}\nbottom")]);
        using var app = new App(test, query: "epilepsy");
        await app.Sees("30 pages in 1 of 1 books");
        app.Key(ConsoleKey.Enter, '\r');
        await app.Sees("what goes with epilepsy");
        await app.Sees("seizure   ");
        Assert.DoesNotContain("kidney", app.Screen);
        Assert.DoesNotContain("patients   ", app.Screen);
        app.Key(ConsoleKey.F2);
        await app.Sees("kidney   ");
        app.Key(ConsoleKey.F2);
        await app.Sees("Smith   ");
        app.Key(ConsoleKey.F2);
        await app.Sees("what goes with epilepsy");
        // Without a search the subjects come by themselves, never the names of a textbook.
        app.Key(ConsoleKey.U, '\u0015', ConsoleModifiers.Control);
        await app.Sees("kidney   ");
        // And the page is one of the first line, not the one of the old search.
        await app.Sees("page 4 ");
        Assert.DoesNotContain("Smith   ", app.Screen);
        Assert.Null(app.Session.Map);
    }

    /// <summary>Where a text is on the map, without the card at its right.</summary>
    private static Point Where(App app, string text)
    {
        const int MapColumns = 106;
        var lines = app.Screen.Split('\n').Select(line => line[..Math.Min(line.Length, MapColumns)]).ToArray();
        int row = Array.FindIndex(lines, line => line.Contains(text));
        return row < 0 ? new Point(-1, -1) : new Point(lines[row].IndexOf(text, StringComparison.Ordinal), row);
    }

    private static async Task MovesTo(App app, string text, Point place)
    {
        for (int i = 0; i < 100 && Where(app, text) != place; i++) await Task.Delay(30);
        Assert.Equal(place, Where(app, text));
    }

    private static async Task<(App App, string Title, Point At)> OpenMap(TestLibrary test)
    {
        var app = new App(test);
        await app.Sees("The library is ready");
        app.Key(ConsoleKey.Tab, '\t');
        app.Key(ConsoleKey.Tab, '\t');
        await app.Sees("Closest books");
        await Task.Delay(200);
        // A title near the middle can move without leaving the map. The one of the chosen book is drawn differently,
        // and some titles are at the left of their dot.
        var (title, at) = Enumerable.Range(0, 6).Select(i => $"Extra {i}").Where(title => title != app.Session.Current!.Title)
            .Select(title => (title, Where(app, title))).Where(p => p.Item2.X >= 3 && app.Screen.Split('\n')[p.Item2.Y][p.Item2.X - 3] != ' ').OrderBy(p => Math.Abs(p.Item2.X - 50) + Math.Abs(p.Item2.Y - 24)).First();
        return (app, title, at);
    }

    [Fact]
    public async Task The_map_moves_with_the_mouse()
    {
        using var test = Books();
        var (app, title, at) = await OpenMap(test);
        using var _ = app;
        var chosen = app.Session.Current;
        void Mouse(int x, int y, params MouseFlags[] flags) => app.Driver.SimulateMouseEvent([.. flags], new Point(x, y));
        // Towards the middle, or a title at the edge would leave the map.
        int right = at.X > 50 ? -1 : 1, down = at.Y > 24 ? -1 : 1;
        var moved = new Point(at.X + 4 * right, at.Y + 2 * down);
        Mouse(50, 20, MouseFlags.Button1Pressed);
        // A held button moves in steps, and terminals repeat the button with every step.
        for (int step = 1; step <= 4; step++) Mouse(50 + step * right, 20 + step / 2 * down, MouseFlags.Button1Pressed, MouseFlags.ReportMousePosition);
        Mouse(50 + 4 * right, 20 + 2 * down, MouseFlags.Button1Released);
        await MovesTo(app, title, moved);
        // The end of a drag is not a click on what is there.
        Assert.Equal(chosen, app.Session.Current);
        // Moving without the button does nothing.
        Mouse(70, 30, MouseFlags.ReportMousePosition);
        await Task.Delay(150);
        Assert.Equal(moved, Where(app, title));
        app.Key(ConsoleKey.Home);
        await MovesTo(app, title, at);
    }

    [Fact]
    public async Task The_wheel_and_a_double_click_zoom_where_the_mouse_is()
    {
        using var test = Books();
        var (app, title, at) = await OpenMap(test);
        using var _ = app;
        // The pointer is on the dot of the book, which is three columns before its title.
        var dot = new Point(at.X - 3, at.Y);
        string all = app.Screen;
        for (int i = 0; i < 3; i++) app.Driver.SimulateMouseEvent([MouseFlags.WheeledUp], dot);
        for (int i = 0; i < 100 && app.Screen == all; i++) await Task.Delay(30);
        await Task.Delay(150);
        Assert.NotEqual(all, app.Screen);
        var now = Where(app, title);
        Assert.InRange(now.X, at.X - 2, at.X + 2);
        Assert.InRange(now.Y, at.Y - 1, at.Y + 1);
        for (int i = 0; i < 3; i++) app.Driver.SimulateMouseEvent([MouseFlags.WheeledDown], dot);
        await MovesTo(app, title, at);

        // A click also chooses the book, and the title of the chosen one is a column further.
        var chosen = new Point(at.X + 1, at.Y);
        app.Driver.SimulateClick(dot);
        await MovesTo(app, title, chosen);
        await Task.Delay(700);
        string before = app.Screen;
        app.Driver.SimulateDoubleClick(dot);
        for (int i = 0; i < 100 && app.Screen == before; i++) await Task.Delay(30);
        await Task.Delay(150);
        Assert.NotEqual(before, app.Screen);
        now = Where(app, title);
        Assert.InRange(now.X, chosen.X - 3, chosen.X + 3);
        Assert.InRange(now.Y, chosen.Y - 1, chosen.Y + 1);
        app.Key(ConsoleKey.Home);
        await MovesTo(app, title, chosen);
    }

    [Fact]
    public async Task From_near_the_books_of_a_search_that_does_not_light_them_have_titles_too()
    {
        using var test = Books();
        for (int i = 0; i < 30; i++)
            test.Add(test.Novels, $"More {i:00}", [TestLibrary.Filler, $"{(i % 3 == 0 ? "schooner" : i % 3 == 1 ? "kitchen" : "electrode")} {(i % 2 == 0 ? "treasure" : "butter")} again and again"]);
        using var app = new App(test, query: "θάλασσ");
        await app.Sees("2 pages in 1 of 38 books");
        app.Key(ConsoleKey.Tab, '\t');
        await app.Sees("Closest books");
        await Task.Delay(200);
        int Titles() => app.Screen.Split('\n').Sum(line => System.Text.RegularExpressions.Regex.Count(line[..Math.Min(line.Length, 106)], "(More|Extra) \\d+"));
        Assert.Equal(0, Titles());
        app.Key(ConsoleKey.PageUp);
        app.Key(ConsoleKey.PageUp);
        for (int i = 0; i < 100 && Titles() == 0; i++) await Task.Delay(30);
        Assert.InRange(Titles(), 1, 37);
        // Every title is there once.
        var seen = System.Text.RegularExpressions.Regex.Matches(string.Join('\n', app.Screen.Split('\n').Select(line => line[..Math.Min(line.Length, 106)])), "(More|Extra) \\d+").Select(match => match.Value).ToArray();
        Assert.Equal(seen.Distinct(), seen);
        app.Key(ConsoleKey.Home);
        for (int i = 0; i < 100 && Titles() > 0; i++) await Task.Delay(30);
        Assert.Equal(0, Titles());
    }

    [Theory]
    [InlineData(ConsoleKey.LeftArrow, '\0', ConsoleModifiers.Shift, ConsoleKey.RightArrow, '\0')]
    [InlineData(ConsoleKey.A, 'a', ConsoleModifiers.Alt, ConsoleKey.D, 'd')]
    [InlineData(ConsoleKey.W, 'w', ConsoleModifiers.Alt, ConsoleKey.S, 's')]
    public async Task Keys_move_the_map_and_not_the_book(ConsoleKey key, char c, ConsoleModifiers modifier, ConsoleKey back, char b)
    {
        using var test = Books();
        var (app, title, at) = await OpenMap(test);
        using var _ = app;
        var chosen = app.Session.Current;
        app.Key(key, c, modifier);
        for (int i = 0; i < 100 && Where(app, title) == at; i++) await Task.Delay(30);
        Assert.NotEqual(at, Where(app, title));
        Assert.Equal(chosen, app.Session.Current);
        Assert.Equal("", app.Session.Query);
        app.Key(back, b, modifier);
        await MovesTo(app, title, at);
    }

    [Fact]
    public async Task Tab_and_clicks_go_through_the_screens()
    {
        using var test = Books();
        using var app = new App(test, query: "seizure");
        await app.Sees("72 pages in 6 of 8 books");
        app.Key(ConsoleKey.Tab, '\t');
        await app.Sees("Closest books");
        app.Key(ConsoleKey.Tab, '\t');
        await app.Sees("Sonia");
        app.Key(ConsoleKey.F2);
        await app.Sees("subjects");
        var tabs = app.Screen.Split('\n').Select((line, row) => (line, row)).First(p => p.line.Contains("Library"));
        app.Driver.SimulateClick(new Point(tabs.line.IndexOf("Library", StringComparison.Ordinal) + 1, tabs.row));
        await app.Sees("The library is ready");
    }

    [Fact]
    public async Task The_options_take_effect_only_when_they_are_saved()
    {
        using var test = Books();
        using var app = new App(test, query: "influenza");
        await app.Sees("2 pages in 1 of 8 books");
        app.Key(ConsoleKey.O, '\u000f', ConsoleModifiers.Control);
        await app.Sees("Search in this folder");
        app.Key(ConsoleKey.Tab, '\t');
        app.Key(ConsoleKey.DownArrow);
        // To the buttons, and to the check box.
        app.Key(ConsoleKey.Tab, '\t');
        app.Key(ConsoleKey.Tab, '\t');
        app.Key(ConsoleKey.Spacebar, ' ');
        await app.Sees("Not saved yet");
        Assert.Empty(app.Session.Options.OffFolders);
        app.Key(ConsoleKey.S, '\u0013', ConsoleModifiers.Control);
        await app.Sees("Saved");
        app.Key(ConsoleKey.Escape);
        await app.Sees("No page has this word");
        Assert.Equal([test.Medicine], Options.Load(Path.Combine(test.Data, "options.json")).OffFolders);
    }

    [Fact]
    public async Task Esc_goes_back_to_changes_that_are_not_saved_and_discard_drops_them()
    {
        using var test = Books();
        using var app = new App(test, query: "influenza");
        await app.Sees("2 pages in 1 of 8 books");
        app.Key(ConsoleKey.O, '\u000f', ConsoleModifiers.Control);
        await app.Sees("Search in this folder");
        app.Key(ConsoleKey.Tab, '\t');
        app.Key(ConsoleKey.Tab, '\t');
        app.Key(ConsoleKey.Tab, '\t');
        app.Key(ConsoleKey.Spacebar, ' ');
        await app.Sees("Ctrl+S saves");
        for (int i = 0; i < 2; i++)
        {
            app.Key(ConsoleKey.Escape);
            await app.Sees("Save the changes before closing?");
            app.Key(ConsoleKey.Escape);
            await app.SeesNoMore("Save the changes before closing?");
            await app.Sees("Ctrl+S saves");
        }
        app.Key(ConsoleKey.Escape);
        await app.Sees("Save the changes before closing?");
        app.Key(ConsoleKey.RightArrow);
        app.Key(ConsoleKey.Enter, '\r');
        await app.SeesNoMore("Search in this folder");
        Assert.Empty(app.Session.Options.OffFolders);
        await app.Sees("2 pages in 1 of 8 books");
    }

    [Fact]
    public async Task The_first_start_asks_for_a_folder()
    {
        using var test = new TestLibrary();
        new Options([]).Save(Path.Combine(test.Data, "options.json"));
        using var app = new App(test);
        await app.Sees("Add a folder with books");
        app.Key(ConsoleKey.Escape);
        await app.Sees("No books yet");
    }

    [Theory]
    [InlineData(40, 12)]
    [InlineData(62, 22)]
    [InlineData(80, 24)]
    [InlineData(101, 24)]
    [InlineData(230, 70)]
    public async Task Every_screen_draws_at_every_size(int width, int height)
    {
        using var test = Books();
        using var app = new App(test, width, height, "seizure");
        bool small = width < 60;
        await app.Sees(small ? "Make the window larger" : "in 6 of 8 books");
        foreach (var name in new[] { "Map", "X-ray", "Library", "Search" })
        {
            app.Key(ConsoleKey.Tab, '\t');
            app.Key(ConsoleKey.DownArrow);
            app.Key(ConsoleKey.RightArrow);
            app.Key(ConsoleKey.PageUp);
            await Task.Delay(150);
            Assert.Contains(small ? "Make the window larger" : name, app.Screen);
        }
        Assert.Null(app.Session.Error);
    }
}
