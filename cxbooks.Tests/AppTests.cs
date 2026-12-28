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
