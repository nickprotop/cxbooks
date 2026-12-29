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

    [Fact]
    public async Task The_xray_takes_the_book_that_is_most_about_the_word_and_shows_the_covers_of_the_others()
    {
        using var test = new TestLibrary();
        string[] Pages(int with, int all) => [.. Enumerable.Range(0, all).Select(page => $"top\n{(page < with ? "tendon" : "nothing")} here\nbottom")];
        test.Add(test.Medicine, "Thick", Pages(30, 200));
        test.Add(test.Medicine, "Middle", Pages(20, 60));
        test.Add(test.Medicine, "Thin", Pages(18, 20));
        test.Add(test.Medicine, "Leaflet", Pages(2, 2));
        using var app = new App(test);
        await app.Sees("The library is ready");
        for (int i = 0; i < 3; i++) app.Key(ConsoleKey.Tab, '\t');
        await app.Sees("No book is chosen");
        app.Type("tendon");
        await app.Sees("18 pages of this book, in 4 of 4 books");
        await app.Sees("1 of 4");
        app.Key(ConsoleKey.PageDown);
        await app.Sees("2 of 4");
        // The covers come over the lines, and go by themselves.
        await app.Sees("Medicine   20 pages   2 of 4");
        Assert.Equal("Middle", app.Session.Current!.Title);
        await app.SeesNoMore("Medicine   20 pages   2 of 4");
        app.Key(ConsoleKey.PageDown);
        await app.Sees("Medicine   30 pages   3 of 4");
        // The cover at the left of the one in front is the book before.
        int row = Array.FindIndex(app.Screen.Split('\n'), line => line.Contains("Medicine   30 pages"));
        app.Driver.SimulateClick(new Point(75 - 14, row - 7));
        await app.Sees("Medicine   20 pages   2 of 4");
        Assert.Equal("Middle", app.Session.Current!.Title);
        // Another key puts them away at once.
        app.Key(ConsoleKey.DownArrow);
        await app.SeesNoMore("Medicine   20 pages   2 of 4");
        // The search still begins with the most pages.
        Assert.Equal("Thick", app.Session.Found!.Hits[0].Book.Title);
        // Without a word they are in the order of their titles.
        app.Key(ConsoleKey.U, '\u0015', ConsoleModifiers.Control);
        await app.SeesNoMore("of this book, in");
        app.Key(ConsoleKey.PageUp);
        await app.Sees("1 of 4");
        Assert.Equal("Leaflet", app.Session.Current!.Title);
    }

    [Fact]
    public async Task Joined_letters_are_shown_apart()
    {
        using var test = Books();
        using var app = new App(test, query: "influenza");
        await app.Sees("The influenza virus");
    }

    /// <summary>The sea in the X-ray, chosen in the search, and nothing typed.</summary>
    private static async Task<App> OpenSea(TestLibrary test)
    {
        var app = new App(test, query: "θάλασσ");
        await app.Sees("2 pages in 1 of 8 books");
        app.Key(ConsoleKey.Enter, '\r');
        await app.Sees("2 pages of this book, in 1 of 8 books");
        app.Key(ConsoleKey.Escape);
        await app.Sees("type a word");
        Assert.Equal("The Sea", app.Session.Current!.Title);
        return app;
    }

    [Fact]
    public async Task Typing_in_the_xray_keeps_the_book()
    {
        using var test = Books();
        using var app = await OpenSea(test);
        await app.Sees("this book");
        app.Type("seizure");
        await app.Sees("not in this book, in 6 of 8 books");
        await app.Sees("seizure is not in this book");
        Assert.Equal("The Sea", app.Session.Current!.Title);
        app.Key(ConsoleKey.U, '\u0015', ConsoleModifiers.Control);
        app.Type("νότ");
        await app.Sees("1 page of this book, in 1 of 8 books");
        await app.SeesNoMore("is not in this book");
        Assert.Equal("The Sea", app.Session.Current!.Title);
    }

    [Fact]
    public async Task A_second_Esc_in_the_xray_lets_the_book_go_until_another_is_chosen()
    {
        using var test = Books();
        using var app = await OpenSea(test);
        await app.Sees("Esc no book");
        app.Key(ConsoleKey.Escape);
        await app.Sees("No book is chosen");
        Assert.DoesNotContain("The Sea", app.Screen);
        Assert.Null(app.Session.Current);
        app.Type("seizure");
        await app.Sees("12 pages of this book, in 6 of 8 books");
        await app.Sees("best match");
        Assert.StartsWith("Extra", app.Session.Current!.Title);
        // It came with the word, and goes with it.
        app.Key(ConsoleKey.Escape);
        await app.Sees("No book is chosen");
        await app.Sees("type a word");
        // Every screen can do without a book.
        foreach (var next in new[] { "The library is ready", "Type a word, or a few", "Closest books", "No book is chosen" })
        {
            app.Key(ConsoleKey.Tab, '\t');
            await app.Sees(next);
        }
        app.Type("seizure");
        await app.Sees("best match");
        // When no page has the words, the last match is not one.
        app.Type(" giraffe");
        await app.Sees("No page has all these words");
        Assert.DoesNotContain("best match", app.Screen);
        for (int i = 0; i < " giraffe".Length; i++) app.Key(ConsoleKey.Backspace, '\b');
        await app.Sees("best match");
        app.Key(ConsoleKey.PageDown);
        await app.SeesNoMore("best match");
        var chosen = app.Session.Current;
        app.Key(ConsoleKey.Escape);
        app.Type("θάλασσ");
        await app.Sees("not in this book, in 1 of 8 books");
        Assert.Equal(chosen, app.Session.Current);
    }

    [Fact]
    public async Task The_search_shows_the_best_match_when_the_book_of_the_xray_does_not_have_the_word()
    {
        using var test = Books();
        using var app = await OpenSea(test);
        app.Type("seizure");
        await app.Sees("seizure is not in this book");
        app.Key(ConsoleKey.Enter, '\r');
        await app.Sees("72 pages in 6 of 8 books");
        Assert.Equal(app.Session.Found!.Hits[0].Book, app.Session.Current);
        // And a book chosen there is held again.
        app.Key(ConsoleKey.DownArrow);
        app.Key(ConsoleKey.Enter, '\r');
        await app.Sees("12 pages of this book, in 6 of 8 books");
        Assert.Equal(app.Session.Found.Hits[1].Book, app.Session.Current);
        app.Key(ConsoleKey.Escape);
        app.Type("θάλασσ");
        await app.Sees("not in this book, in 1 of 8 books");
        Assert.Single(app.Session.Found.Hits);
        Assert.StartsWith("Extra", app.Session.Current!.Title);
    }

    [Fact]
    public async Task The_library_is_used_with_keys_clicks_and_the_wheel()
    {
        using var test = new TestLibrary();
        // More than the wall has room for, in one order: a small screen, and one reader.
        for (int i = 0; i < 90; i++) test.Add(test.Novels, $"Book {i:00}", TestLibrary.Filler);
        new Options([test.Novels], Readers: 1).Save(Path.Combine(test.Data, "options.json"));
        using var app = new App(test, 80, 40);
        await app.Sees("The library is ready");
        string[] titles = [.. test.Library.Books.Select(book => book.Title)];
        string? Chosen() => app.Session.Current?.Title;
        async Task Chooses(int at)
        {
            await app.Sees(titles[at] + "  ");
            Assert.Equal(titles[at], Chosen());
        }

        app.Key(ConsoleKey.Home);
        await Chooses(0);
        app.Key(ConsoleKey.RightArrow);
        await Chooses(1);
        app.Key(ConsoleKey.LeftArrow);
        await Chooses(0);
        app.Key(ConsoleKey.UpArrow);
        await Chooses(0);
        app.Key(ConsoleKey.End);
        await Chooses(89);
        app.Key(ConsoleKey.DownArrow);
        await Chooses(89);
        app.Key(ConsoleKey.Home);
        await Chooses(0);

        // One click chooses and stays here, and the wheel moves the wall under it.
        app.Driver.SimulateClick(new Point(4, 10));
        await Task.Delay(200);
        await Chooses(0);
        app.Driver.SimulateMouseEvent([MouseFlags.WheeledDown], new Point(4, 10));
        await Task.Delay(200);
        Assert.Equal(titles[0], Chosen());
        await Task.Delay(600);
        app.Driver.SimulateClick(new Point(4, 10));
        for (int i = 0; i < 100 && Chosen() == titles[0]; i++) await Task.Delay(30);
        int columns = Array.IndexOf(titles, Chosen());
        Assert.InRange(columns, 5, 20);
        await Chooses(columns);

        // From here a row is known.
        app.Key(ConsoleKey.DownArrow);
        await Chooses(columns * 2);
        app.Key(ConsoleKey.UpArrow);
        await Chooses(columns);
        app.Key(ConsoleKey.PageDown);
        for (int i = 0; i < 100 && Chosen() == titles[columns]; i++) await Task.Delay(30);
        Assert.Equal(0, Array.IndexOf(titles, Chosen()) % columns);
        app.Key(ConsoleKey.PageUp);
        await Chooses(columns);

        await Task.Delay(600);
        app.Key(ConsoleKey.Home);
        await Chooses(0);
        app.Driver.SimulateDoubleClick(new Point(4, 10));
        await app.Sees("PgUp PgDn book");
        Assert.Equal(titles[0], Chosen());
    }

    [Fact]
    public async Task A_scan_can_be_chosen_in_the_library_but_has_no_xray()
    {
        using var test = new TestLibrary();
        test.Add(test.Novels, "Scan", "");
        using var app = new App(test);
        await app.Sees("The library is ready");
        app.Key(ConsoleKey.Home);
        await app.Sees("a scan without text");
        app.Key(ConsoleKey.Enter, '\r');
        await Task.Delay(200);
        await app.Sees("The library is ready");
        Assert.Null(app.Session.Current);
    }

    [Fact]
    public async Task The_wheel_scrolls_the_results_and_the_page()
    {
        using var test = new TestLibrary();
        for (int i = 0; i < 20; i++)
            test.Add(test.Novels, $"Book {i:00}", TestLibrary.Filler, "whale " + string.Join(' ', Enumerable.Range(0, 1500).Select(word => $"w{word}")));
        using var app = new App(test, query: "whale");
        await app.Sees("20 pages in 20 of 20 books");
        var hits = app.Session.Found!.Hits;
        await app.Sees(hits[0].Book.Title);
        void Wheel(int column, MouseFlags way) => app.Driver.SimulateMouseEvent([way], new Point(column, 25));

        for (int i = 0; i < 30; i++) Wheel(20, MouseFlags.WheeledDown);
        await app.Sees(hits[19].Book.Title);
        Assert.Equal(hits[0].Book, app.Session.Current);
        // A key brings the chosen book back.
        app.Key(ConsoleKey.DownArrow);
        await app.SeesNoMore(hits[19].Book.Title);
        Assert.Equal(hits[1].Book, app.Session.Current);
        app.Key(ConsoleKey.End);
        await app.Sees(hits[19].Book.Title);
        Assert.Equal(hits[19].Book, app.Session.Current);

        await app.Sees(" w20 ");
        Assert.DoesNotContain("w1499", app.Screen);
        for (int i = 0; i < 100; i++) Wheel(130, MouseFlags.WheeledDown);
        await app.Sees("w1499");
        for (int i = 0; i < 100; i++) Wheel(130, MouseFlags.WheeledUp);
        await app.Sees("whale w0 ");
        Assert.Equal(hits[19].Book, app.Session.Current);

        app.Driver.SimulateDoubleClick(new Point(20, 8));
        await app.Sees("PgUp PgDn book");
    }

    [Fact]
    public async Task Two_words_have_a_line_each_in_the_xray_and_open_where_they_meet()
    {
        using var test = new TestLibrary();
        test.Add(test.Novels, "Voyage", [.. Enumerable.Range(0, 60).Select(page => "top\n" + page switch
        {
            < 20 => "ship ship ship anchor",
            40 => "ship and captain",
            > 30 and < 50 => "captain captain bridge",
            _ => "nothing"
        } + "\nbottom")]);
        using var app = new App(test, query: "ship captain");
        await app.Sees("1 pages in 1 of 1 books");
        app.Key(ConsoleKey.Enter, '\r');
        await app.Sees("1 page of this book, in 1 of 1 books");
        await app.Sees("page 41 ");
        string? Line(string word) => app.Screen.Split('\n').FirstOrDefault(line => line.TrimStart().StartsWith(word + "  "))?.Trim();
        Assert.EndsWith(" 61", Line("ship"));
        Assert.EndsWith(" 37", Line("captain"));
        // They meet too seldom to say what goes with both, so it is what goes with one of them.
        await app.Sees("what goes with ship or captain");

        // A word that is not there says so, and the other keeps its line.
        app.Key(ConsoleKey.U, '\u0015', ConsoleModifiers.Control);
        app.Type("ship giraffe");
        await app.Sees("giraffe is not in this book");
        await app.Sees("no page of this book, in 0 of 1 books");
        Assert.EndsWith(" 61", Line("ship"));
        Assert.Null(Line("giraffe"));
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
