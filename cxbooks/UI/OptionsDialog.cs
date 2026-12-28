using Cxbooks.Library;
using SharpConsoleUI;
using SharpConsoleUI.Builders;
using SharpConsoleUI.Controls;
using SharpConsoleUI.Dialogs;
using SharpConsoleUI.Drawing;
using SharpConsoleUI.Layout;
using SharpConsoleUI.Parsing;
using SharpConsoleUI.Themes;

namespace Cxbooks.UI;

/// <summary>The options, with a rail at the left. Nothing changes before Save.</summary>
public sealed class OptionsDialog
{
    private const int MinWidth = 60, MaxWidth = 124, MinHeight = 18, MaxHeight = 36;
    private const int RailWidth = 18, FolderListWidth = 30;
    private readonly ConsoleWindowSystem _system;
    private readonly Session _session;
    private readonly Covers _covers;
    private readonly Window _window;
    private readonly NavigationView _rail;
    private readonly ListControl _folders;
    private readonly MarkupControl _folderName = new([""]) { Wrap = false }, _folderFacts = new([""]) { Wrap = true }, _hint = new([""]) { Wrap = false };
    private readonly CheckboxControl _searchIn, _scans;
    private readonly List<(string Kind, CheckboxControl Box)> _kinds = [];
    private readonly CanvasControl _picture;
    private readonly PixelSurface _pixels = new();
    private readonly RadioGroup<bool> _wholeWord = new();
    private readonly RadioGroup<ResultOrder> _order = new();
    private readonly SliderControl _readers;
    private readonly ButtonControl _revert, _save;
    private Options _saved, _draft;
    private Book[] _inFolder = [];
    // Filling the controls raises the same events as the user does.
    private bool _filling;

    public static void Show(ConsoleWindowSystem system, Window parent, Session session, Covers covers) => _ = new OptionsDialog(system, parent, session, covers);

    private OptionsDialog(ConsoleWindowSystem system, Window parent, Session session, Covers covers)
    {
        (_system, _session, _covers) = (system, session, covers);
        _saved = _draft = session.Options;

        _folders = new ListControl { Name = "folders", HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Fill, Margin = new Margin(1, 1, 1, 0) };
        _folders.SelectedIndexChanged += (_, _) => ShowFolder();
        _searchIn = Controls.Checkbox("Search in this folder").WithName("search-in").Build();
        _searchIn.CheckedChanged += (_, on) => SetSearched(on);
        _picture = new CanvasControl { AutoSize = true, IsEnabled = false, HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Fill };
        _picture.Paint += (_, e) => DrawFolder(e.Graphics);

        _wholeWord.SelectionChanged += (_, whole) => Change(_draft with { WholeWord = whole });
        _order.SelectionChanged += (_, order) => Change(_draft with { Order = order });
        _readers = Controls.Slider().WithRange(1, Options.MaxReaders).WithStep(1).WithValue(_draft.Readers).ShowValueLabel().WithName("readers").WithAlignment(HorizontalAlignment.Stretch).Build();
        _readers.ValueChanged += (_, value) => Change(_draft with { Readers = (int)value });
        _scans = Controls.Checkbox("Show scanned books on the library wall").WithName("scans").Build();
        _scans.CheckedChanged += (_, on) => Change(_draft with { ShowScans = on });

        _revert = Button(" Revert ", "revert", Revert);
        _save = Button(" Save ", "save", Save);
        _rail = Controls.NavigationView().WithName("rail").WithNavWidth(RailWidth).WithPaneDisplayMode(NavigationViewDisplayMode.Expanded)
            .WithSelectedColors(Look.Dark, Look.Amber).WithContentBorder(BorderStyle.None).WithContentBackground(Look.Panel)
            .WithContentPadding(1, 0, 1, 0).WithContentHeader(false).WithAnimateTransitions(false)
            .AddItem(new NavigationItem("Folders"), FoldersPage())
            .AddItem(new NavigationItem("Search"), SearchPage())
            .AddItem(new NavigationItem("Reading"), ReadingPage())
            .AddItem(new NavigationItem("Converters"), ConvertersPage())
            .WithSelectedIndex(0).Fill().Build();

        _window = new WindowBuilder(system).WithTitle("Options")
            .WithSize(Math.Clamp(parent.Width * 9 / 10, MinWidth, MaxWidth), Math.Clamp(parent.Height * 9 / 10, MinHeight, MaxHeight))
            .Centered().AsModal().WithParent(parent).WithBorderStyle(BorderStyle.Rounded).Resizable(true).Minimizable(false).Maximizable(false)
            .AddControl(_rail)
            .AddControl(new RuleControl { Color = Look.Faint, StickyPosition = StickyPosition.Bottom, HorizontalAlignment = HorizontalAlignment.Stretch })
            .AddControl(Footer())
            .Build();
        // Before the controls: the first Esc would otherwise only take the focus away from one.
        _window.PreviewKeyPressed += (_, e) =>
        {
            if (e.KeyInfo.Key == ConsoleKey.Escape) _ = CloseAsync();
            else if (e.KeyInfo is { Key: ConsoleKey.S, Modifiers: ConsoleModifiers.Control }) Save();
            else return;
            e.Handled = true;
        };
        covers.Ready += _picture.Refresh;
        _window.OnClosed += (_, _) => covers.Ready -= _picture.Refresh;
        FillControls();
        system.AddWindow(_window);
        _window.FocusManager.SetFocus(_rail, FocusReason.Programmatic);
    }

    #region Pages

    private GridControl FoldersPage()
    {
        var add = Controls.Button(" Add folder... ").WithName("add").Build();
        add.ClickAsync += async (_, _) => await AddFolderAsync();
        var left = Grid([GridLength.Star(1)], [GridLength.Star(1), GridLength.Cells(1)]);
        left.Place(_folders, 0, 0);
        left.Place(Controls.Toolbar().Add(add).Add(Button(" Remove ", "remove", RemoveFolder)).WithSpacing(1).WithMargin(1, 0, 0, 0).Build(), 1, 0);

        var right = Grid([GridLength.Star(1)], [GridLength.Cells(1), GridLength.Cells(2), GridLength.Cells(2), GridLength.Star(1)]);
        right.Margin = new Margin(1, 1, 1, 0);
        right.Place(_folderName, 0, 0);
        right.Place(_folderFacts, 1, 0);
        right.Place(_searchIn, 2, 0);
        right.Place(_picture, 3, 0);

        var page = Grid([GridLength.Cells(FolderListWidth), GridLength.Star(1)], [GridLength.Star(1)]);
        page.Place(left, 0, 0);
        page.Place(right, 0, 1);
        return page;
    }

    private ScrollablePanelControl SearchPage() => Page(
        Section("Which words count"),
        new RadioControl<bool>(_wholeWord, false, "The beginning of the word"),
        Help("depress finds depression and depressive. For Greek this is the better one: θάλασσ finds θάλασσα and θάλασσας."),
        Blank(),
        new RadioControl<bool>(_wholeWord, true, "The whole word"),
        Help("MS finds only MS. Good for short names. Accents never matter."),
        Blank(),
        Section("Which book comes first"),
        new RadioControl<ResultOrder>(_order, ResultOrder.MostPages, "The one with the most pages"),
        Help("Large textbooks come first."),
        Blank(),
        new RadioControl<ResultOrder>(_order, ResultOrder.ShareOfBook, "The one that is most about it"),
        Help("Counts the pages with the word against all the pages, so a small book on the subject comes before a large one."));

    private ScrollablePanelControl ReadingPage()
    {
        const double Megabyte = 1e6;
        long bytes = new DirectoryInfo(_session.Library.Root).EnumerateFiles("*", SearchOption.AllDirectories).Sum(file => file.Length);
        return Page(
            Section("Speed"),
            Line("Files to read at the same time"),
            _readers,
            Help("More is faster until the disk is busy. The search works while it reads."),
            Blank(),
            Section("Library"),
            _scans,
            Help("They have no text inside, so the search cannot find them."),
            Blank(),
            Line($"{bytes / Megabyte:N0} MB {"on this computer, in".In(Look.Dim)} {MarkupParser.Escape(_session.Library.Root)}"),
            Help("Your files are only read, never changed."),
            Blank(),
            Button(" Look for new books now ", "again", () =>
            {
                _session.ReadAgain();
                Say("Looking for new books", Look.Cyan);
            }));
    }

    /// <summary>Every kind of file the library reads, what does it, and whether that is there.</summary>
    private ScrollablePanelControl ConvertersPage()
    {
        var lines = new List<IWindowControl> { Section("What it reads, and with what") };
        foreach (var reader in _session.Library.Readers)
        {
            var box = Controls.Checkbox(reader.Name).WithName("kind " + reader.Name).Build();
            box.CheckedChanged += (_, on) => Change(_draft with { OffKinds = on ? [.. (_draft.OffKinds ?? []).Where(kind => kind != reader.Name)] : [.. _draft.OffKinds ?? [], reader.Name] });
            _kinds.Add((reader.Name, box));
            int files = _session.Library.Books.Count(book => reader.Extensions.Contains(Path.GetExtension(book.Path).ToLowerInvariant()));
            var state = reader.Missing is null ? "ready".In(Look.Cyan) : "missing".In(Look.Rose);
            lines.Add(box);
            lines.Add(new MarkupControl([$"{state}  {reader.Uses.In(Look.Dim)}", $"{files:N0} files, {string.Join(' ', reader.Extensions)}".In(Look.Dim)]) { Wrap = true, Margin = new Margin(5, 0, 0, 0) });
            if (reader.Missing is { } missing) lines.Add(new MarkupControl([missing.In(Look.Amber)]) { Wrap = true, Margin = new Margin(5, 0, 0, 0) });
            lines.Add(Blank());
        }
        return Page([.. lines]);
    }

    private GridControl Footer()
    {
        var close = Controls.Button(" Close ").WithName("close").Build();
        close.ClickAsync += async (_, _) => await CloseAsync();
        // The hint gives way in a narrow window, the buttons do not.
        var footer = Grid([GridLength.Star(1), GridLength.Auto()], [GridLength.Cells(1)]);
        footer.VerticalAlignment = VerticalAlignment.Top;
        footer.StickyPosition = StickyPosition.Bottom;
        footer.Margin = new Margin(1, 0, 1, 0);
        footer.Place(_hint, 0, 0);
        footer.Place(Controls.Toolbar().Add(_revert).Add(_save).Add(close).WithSpacing(1).Build(), 0, 1);
        return footer;
    }

    private static GridControl Grid(GridLength[] columns, GridLength[] rows)
    {
        var grid = new GridControl { HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Fill };
        foreach (var column in columns) grid.ColumnDefinitions.Add(column);
        foreach (var row in rows) grid.RowDefinitions.Add(row);
        return grid;
    }

    private static ScrollablePanelControl Page(params IWindowControl[] lines)
    {
        var page = new ScrollablePanelControl { HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Fill, Margin = new Margin(1, 1, 1, 0) };
        foreach (var line in lines) page.AddControl(line);
        return page;
    }

    private static ButtonControl Button(string text, string name, Action action)
    {
        var button = Controls.Button(text).WithName(name).Build();
        button.Click += (_, _) => action();
        return button;
    }

    private static MarkupControl Line(string markup) => new([markup]) { Wrap = true };
    private static MarkupControl Blank() => new([""]);
    private static MarkupControl Help(string text) => new([text.In(Look.Dim)]) { Wrap = true, Margin = new Margin(4, 0, 0, 0) };
    private static RuleControl Section(string title) =>
        Controls.RuleBuilder().WithTitle(title.In(Look.Cyan)).TitleLeft().WithColor(Look.Faint).WithMargin(0, 0, 0, 1).Build();

    #endregion

    #region Folders

    private string? Folder => _folders.SelectedIndex >= 0 && _folders.SelectedIndex < _draft.Folders.Length ? _draft.Folders[_folders.SelectedIndex] : null;

    private void FillFolders(int select)
    {
        _folders.ClearItems();
        foreach (var folder in _draft.Folders)
        {
            bool on = !_draft.OffFolders.Contains(folder);
            _folders.AddItem(new ListItem($"{(on ? "●" : "○").In(on ? Look.Cyan : Look.Dim)} {MarkupParser.Escape(Path.GetFileName(folder))}"));
        }
        if (_draft.Folders.Length > 0) _folders.SelectedIndex = Math.Clamp(select, 0, _draft.Folders.Length - 1);
        ShowFolder();
    }

    private void ShowFolder()
    {
        var folder = Folder;
        _inFolder = folder is null ? [] : _session.Library.In(folder);
        _filling = true;
        _searchIn.IsEnabled = folder is not null;
        _searchIn.Checked = folder is not null && !_draft.OffFolders.Contains(folder);
        _filling = false;
        _folderName.SetContent([folder?.Bold() ?? "Add a folder with books or documents".In(Look.Amber)]);
        _folderFacts.SetContent([folder is null ? ""
            : _inFolder.Length == 0 ? "Not read yet. It starts when you save.".In(Look.Dim)
            : $"{_inFolder.Length:N0} {"files".In(Look.Dim)}   {_inFolder.Sum(book => (long)book.Pages):N0} {"pages".In(Look.Dim)}   {_inFolder.Sum(book => (long)book.Words):N0} {"words".In(Look.Dim)}"]);
        _picture.Refresh();
    }

    private void SetSearched(bool on)
    {
        if (_filling || Folder is not { } folder) return;
        int at = _folders.SelectedIndex;
        Change(_draft with { Off = on ? [.. _draft.OffFolders.Where(off => off != folder)] : [.. _draft.OffFolders, folder] });
        FillFolders(at);
    }

    private async Task AddFolderAsync()
    {
        var beside = Folder is { } current ? Path.GetDirectoryName(current) : null;
        var picked = await FileDialogs.ShowFolderPickerAsync(_system, Directory.Exists(beside) ? beside : null, _window);
        if (picked is null) return;
        picked = Path.TrimEndingDirectorySeparator(picked);
        _system.EnqueueOnUIThread(() =>
        {
            int included = Array.FindIndex(_draft.Folders, folder => Options.IsUnder(picked, folder));
            if (included >= 0)
            {
                FillFolders(included);
                Say("That folder is already included here", Look.Amber);
                return;
            }
            Change(_draft with { Folders = [.. _draft.Folders.Where(folder => !Options.IsUnder(folder, picked)), picked] });
            FillFolders(_draft.Folders.Length - 1);
        });
    }

    private void RemoveFolder()
    {
        if (Folder is not { } folder) return;
        int at = _folders.SelectedIndex;
        Change(_draft with { Folders = [.. _draft.Folders.Where(other => other != folder)], Off = [.. _draft.OffFolders.Where(off => off != folder)] });
        FillFolders(at);
    }

    /// <summary>How much of the folder can be searched, and the covers of its largest books.</summary>
    private void DrawFolder(CanvasGraphics graphics)
    {
        const int Width = 12, Height = 16, FirstCover = 6;
        var s = _pixels;
        s.EnsureSize(graphics.Width, graphics.Height);
        s.Fill(Look.Panel);
        s.ClearText();
        if (_inFolder.Length > 0 && s.Rows >= 4)
        {
            var readable = _inFolder.Where(book => book.State == BookState.Text).ToArray();
            int split = (int)Math.Round((double)readable.Length / _inFolder.Length * s.Width);
            s.FillRect(0, 2, split, 2, Look.Cyan);
            s.FillRect(split, 2, s.Width - split, 2, Look.Rose);
            s.Text(0, 0, $"{readable.Length:N0} with text", Look.Cyan);
            var rest = $"{_inFolder.Length - readable.Length:N0} without";
            s.Text(s.Width - rest.Length, 0, rest, Look.Rose);
            int columns = Math.Max(1, (s.Width + 1) / (Width + 1)), rows = Math.Max(0, (s.Height - FirstCover) / (Height + 2)), at = 0;
            foreach (var book in readable.OrderByDescending(book => book.Words).Take(columns * rows))
            {
                if (_covers.Get(book, Width, Height, out bool loading) is { } cover)
                {
                    for (int y = 0; y < Height; y++)
                    {
                        for (int x = 0; x < Width; x++)
                        {
                            var pixel = cover.GetPixel(x, y);
                            s.Set(at % columns * (Width + 1) + x, FirstCover + at / columns * (Height + 2) + y, new Color(pixel.R, pixel.G, pixel.B));
                        }
                    }
                }
                else if (!loading)
                {
                    Screen.DrawPlainCover(s, book, at % columns * (Width + 1), FirstCover + at / columns * (Height + 2), Width, Height);
                }
                at++;
            }
        }
        s.Present(graphics, Look.Panel);
    }

    #endregion

    #region Saving

    private bool IsDirty => !_draft.SameAs(_saved);

    private void Say(string text, Color color) => _hint.SetContent([text.In(color)]);

    private void Change(Options draft)
    {
        if (_filling) return;
        _draft = draft;
        Mark();
    }

    /// <summary>Save lights up only when there is something to save.</summary>
    private void Mark()
    {
        _save.ColorRole = IsDirty ? ColorRole.Primary : ColorRole.Default;
        _revert.IsEnabled = IsDirty;
        if (IsDirty) _hint.SetContent([$"{"Not saved yet".In(Look.Amber)}   {"Ctrl+S saves".In(Look.Dim)}"]);
        else Say("Changes apply when you save   Esc closes", Look.Dim);
    }

    private void FillControls()
    {
        _filling = true;
        _wholeWord.SelectedValue = _draft.WholeWord;
        _order.SelectedValue = _draft.Order;
        _readers.Value = _draft.Readers;
        _scans.Checked = _draft.ShowScans;
        foreach (var (kind, box) in _kinds) box.Checked = _draft.Reads(kind);
        _filling = false;
        FillFolders(0);
        Mark();
    }

    private void Revert()
    {
        _draft = _saved;
        FillControls();
    }

    private void Save()
    {
        if (!IsDirty) return;
        _saved = _draft;
        _session.Apply(_draft);
        Mark();
        Say("Saved", Look.Cyan);
    }

    private async Task CloseAsync()
    {
        var answer = IsDirty ? await SaveQuestion.AskAsync(_system, _window) : SaveAnswer.Discard;
        if (answer == SaveAnswer.GoBack) return;
        _system.EnqueueOnUIThread(() =>
        {
            if (answer == SaveAnswer.Save) Save();
            _window.Close();
        });
    }

    #endregion
}
