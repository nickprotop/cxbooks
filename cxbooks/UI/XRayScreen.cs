using System.Drawing;
using Cxbooks.Insight;
using Cxbooks.Library;
using SharpConsoleUI.Drawing;
using SharpConsoleUI.Parsing;

namespace Cxbooks.UI;

/// <summary>One book from its first page to its last: who or what is on which pages.</summary>
public sealed class XRayScreen : Screen
{
    private const int StrandHeight = 3;
    private const int FirstStrand = Top + 4;
    private const int TextRows = 9;
    private const int NameWidth = 18;
    private const int CountWidth = 9;
    private View? _view;
    private const int TextRowsOnce = 3;
    private int _strand, _page, _textFrom = int.MaxValue;
    private string? _placedFor;
    private (Found?, int) _readableFor = (null, -1);
    private Book[] _readable = [];
    private static readonly TimeSpan RowStays = TimeSpan.FromSeconds(1.6);
    // The book in front, and the ones beside it.
    private static readonly ((int Width, int Height) Front, (int Width, int Height) Beside)[] RowSizes = [((15, 22), (11, 16)), ((11, 16), (7, 11)), ((7, 11), (7, 11))];
    private long _rowUntil;
    private string _rowQuery = "";
    private readonly List<(Rectangle Place, Book Book)> _row = [];
    private Search? _typed;

    public XRayScreen(Session session, Covers covers) : base(session, covers) => session.CurrentChanged += Forget;

    public override string Name => "X-ray";
    public override string Hint => "↑↓ line   ←→ page   PgUp PgDn book   " + (Session.Holds && Session.Query.Length == 0 ? "Esc no book   " : "") + "F2 related, subjects, names";

    private void Forget()
    {
        _view = null;
        _strand = 0;
        _placedFor = null;
    }

    public override void Shown()
    {
        if (Session.IsOnlyAStart) Session.Bring(null);
        // A search that is already there chooses its best match.
        if (Session.Current is null && Session.Found is { Hits.Length: > 0 } found) Session.Bring(Session.MostAbout(found)[0]);
        Session.WantsMostAbout = true;
        Session.Holds = Session.Current is not null;
    }

    /// <summary>The book to show: the held one, or the best match. Nothing is a match for words that no page has.</summary>
    private Book? Front => Session.Holds || Session.Found is not { Hits.Length: 0 } ? Session.Current : null;

    public override string? Counts(Found found, int searched)
    {
        // A search skips the folders that are switched off, so it cannot say what is in their books.
        if (Front is not { State: BookState.Text } book || !Session.Options.Searches(book)) return null;
        var pages = found.Hits.FirstOrDefault(hit => hit.Book.Id == book.Id)?.Pages.Length ?? 0;
        // Several words can all be in the book and never on one page.
        var none = BookText.QueryWords(found.Query).Length > 1 ? "no page of" : "not in";
        return $"{pages switch { 0 => none, 1 => "1 page of", _ => $"{pages:N0} pages of" }} this book, in {found.Hits.Length:N0} of {searched:N0} books";
    }

    /// <summary>The books that PgUp and PgDn go through: the ones with the words, or all of them by title.</summary>
    private Book[] Readable()
    {
        var all = Session.Library.Books;
        if (_readableFor == (Session.Found, all.Length)) return _readable;
        _readableFor = (Session.Found, all.Length);
        return _readable = Session.Found is { Hits.Length: > 0 } found ? Session.MostAbout(found)
            : [.. all.Where(book => book.State == BookState.Text).OrderBy(book => book.Title, StringComparer.CurrentCulture)];
    }

    /// <summary>Which of the books is in front: "2 of 23", or how many there are when it is none of them.</summary>
    private string PlaceOf(Book front)
    {
        var books = Readable();
        int at = Array.FindIndex(books, book => book.Id == front.Id);
        return at < 0 ? $"{books.Length:N0} other books" : $"{at + 1:N0} of {books.Length:N0}";
    }

    /// <summary>Whether the row of covers is there: for a moment after another book was brought from here.</summary>
    private bool RowShows => Environment.TickCount64 < _rowUntil && _rowQuery == Session.Query;

    private void ShowRow()
    {
        (_rowUntil, _rowQuery) = (Environment.TickCount64 + (long)RowStays.TotalMilliseconds, Session.Query);
        Session.DrawLater(RowStays + TimeSpan.FromMilliseconds(30));
    }

    /// <summary>How many rows the covers and their text take of what there is, and which of the sizes.</summary>
    private static (int Rows, int Size) RowIn(int rows)
    {
        const int Around = 5;
        int size = Array.FindIndex(RowSizes, sizes => (sizes.Front.Height + 1) / 2 + Around <= rows);
        return size < 0 ? (StrandHeight, size) : ((RowSizes[size].Front.Height + 1) / 2 + Around, size);
    }

    /// <summary>The books around the one in front, like the windows of Alt+Tab: where PgUp and PgDn go.</summary>
    private void DrawRow(PixelSurface s, Book front, int row, int rows, int size)
    {
        const int Gap = 2;
        const double BesideStrength = 0.6;
        s.FillRect(0, row * 2, s.Width, rows * 2, Look.Panel);
        s.FillRect(0, row * 2, s.Width, 1, Look.Faint);
        s.FillRect(0, (row + rows) * 2 - 1, s.Width, 1, Look.Faint);
        var pages = Session.Found?.Hits.FirstOrDefault(hit => hit.Book.Id == front.Id)?.Pages.Length;
        var facts = string.Join("   ", new[] { front.By.Cut(30), pages is { } with ? $"{with:N0} pages" : "", PlaceOf(front) }.Where(fact => fact.Length > 0));
        int text = row + rows - (size < 0 ? 2 : 3);
        var books = Readable();
        int at = Array.FindIndex(books, book => book.Id == front.Id);
        if (size < 0)
        {
            // No room for covers: the titles of the two neighbours.
            int part = s.Width / 3 - 3;
            var next = at >= 0 && at + 1 < books.Length ? books[at + 1].Title.Cut(part - 2) + " ›" : "";
            if (at > 0) s.Text(2, text, MarkupParser.Escape("‹ " + books[at - 1].Title.Cut(part - 2)), Look.Dim);
            s.TextCentered(text, front.Title.Cut(part).Bold(), Look.Amber);
            s.Text(s.Width - 2 - next.Length, text, MarkupParser.Escape(next), Look.Dim);
            return;
        }
        s.TextCentered(text, front.Title.Cut(s.Width - 8).Bold(), Look.Amber);
        s.TextCentered(text + 1, MarkupParser.Escape(facts), Look.Dim);

        int top = row * 2 + 2;
        var (large, small) = RowSizes[size];
        int left = (s.Width - large.Width) / 2;
        s.FillRect(left - 1, top - 1, large.Width + 2, large.Height + 2, Look.Amber);
        Cover(front, left, large, 1);
        if (at < 0) return;
        for (int i = at - 1, x = left - Gap - 1 - small.Width; i >= 0 && x >= 1; i--, x -= small.Width + Gap) Cover(books[i], x, small, BesideStrength);
        for (int i = at + 1, x = left + large.Width + Gap + 1; i < books.Length && x + small.Width < s.Width; i++, x += small.Width + Gap) Cover(books[i], x, small, BesideStrength);

        void Cover(Book book, int x, (int Width, int Height) cover, double strength)
        {
            int y = top + (large.Height - cover.Height) / 2;
            DrawCover(s, book, x, y, cover.Width, cover.Height, strength);
            _row.Add((new Rectangle(x, y / 2, cover.Width, (cover.Height + 1) / 2), book));
        }
    }

    private enum View { GoingWith, Subjects, People }

    /// <summary>What there is to show of the book, what fits it best first.</summary>
    private View[] Views(XRay xray)
    {
        var views = xray.IsStory ? new[] { View.GoingWith, View.People, View.Subjects } : [View.GoingWith, View.Subjects, View.People];
        return [.. views.Where(view => view switch
        {
            View.GoingWith => Typed(xray) is { GoingWith.Length: > 0 },
            View.People => xray.People.Length > 0,
            _ => xray.Subjects.Length > 0
        })];
    }

    private View? Shows(XRay xray) => Views(xray) is not { Length: > 0 } views ? null : _view is { } wanted && views.Contains(wanted) ? wanted : views[0];

    /// <summary>The lines: the searched words first, and then what goes with them, the subjects or the people.</summary>
    private Strand[] Strands(XRay xray)
    {
        var typed = Typed(xray);
        var strands = Shows(xray) switch { View.GoingWith => typed!.GoingWith, View.Subjects => xray.Subjects, View.People => xray.People, _ => [] };
        if (typed is not { Words.Length: > 0 } || BookText.Matcher(Session.Query, Session.Options.WholeWord) is not { } matcher) return strands;
        // Somebody the search already shows needs no second line.
        return [.. typed.Words, .. strands.Where(strand => !strand.Forms.All(matcher.IsMatch))];
    }

    /// <param name="Words">A line for each word that is in the book.</param>
    /// <param name="Missing">The words that are not.</param>
    /// <param name="Together">The pages that have all of them.</param>
    /// <param name="GoingWith">What goes with the search.</param>
    /// <param name="GoesWith">What that is: all the words, or one of them when they are too seldom together.</param>
    private sealed record Search(string Key, Strand[] Words, string[] Missing, int[] Together, Strand[] GoingWith, string GoesWith);

    private Search? Typed(XRay xray)
    {
        if (BookText.Matcher(Session.Query, Session.Options.WholeWord) is not { } matcher)
        {
            if (_typed is not null) Forget();
            return _typed = null;
        }
        var key = $"{xray.BookId} {Session.Options.WholeWord} {Session.Query}";
        if (_typed?.Key == key) return _typed;
        string[] pages = [.. Enumerable.Range(0, xray.Pages).Select(page => BookText.Fold(PageOf(Session.Current!, page)))];
        Strand[] all = [.. Session.Query.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).DistinctBy(BookText.Fold)
            .Select(word => (word, one: BookText.Matcher(word, Session.Options.WholeWord))).Where(pair => pair.one is not null)
            .Select(pair => new Strand(pair.word, [], [.. pages.Select(page => pair.one!.Count(page))]))];
        Strand[] words = [.. all.Where(word => word.Total > 0)];
        int[] together = [.. Enumerable.Range(0, xray.Pages).Where(page => all.All(word => word.OnPage[page] > 0))];
        var (goingWith, with) = (xray.GoingWith([.. Enumerable.Range(0, xray.Pages).Select(page => all.Min(word => word.OnPage[page]))], matcher.IsMatch), string.Join(' ', all.Select(word => word.Name)));
        if (goingWith.Length == 0 && all.Length > 1)
            (goingWith, with) = (xray.GoingWith([.. Enumerable.Range(0, xray.Pages).Select(page => all.Sum(word => word.OnPage[page]))], matcher.IsMatch), string.Join(" or ", words.Select(word => word.Name)));
        _typed = new Search(key, words, [.. all.Where(word => word.Total == 0).Select(word => word.Name)], together, goingWith, with);
        Forget();
        return _typed;
    }

    public override bool Key(ConsoleKeyInfo key)
    {
        // Another key is for the lines, and they are under the covers.
        _rowUntil = 0;
        switch (key.Key)
        {
            case ConsoleKey.UpArrow: Pick(_strand - 1); return true;
            case ConsoleKey.DownArrow: Pick(_strand + 1); return true;
            case ConsoleKey.LeftArrow: Turn(-1); return true;
            case ConsoleKey.RightArrow: Turn(1); return true;
            // The first Esc clears the word, which the main window does; the next one lets the book go. A best match
            // goes together with its word.
            case ConsoleKey.Escape:
                bool cleared = Session.Query.Length == 0;
                if (cleared) Session.Holds = false;
                if (!Session.Holds) Session.Bring(null);
                return cleared;
            case ConsoleKey.PageUp: Step(-1); return true;
            case ConsoleKey.PageDown: Step(1); return true;
            case ConsoleKey.F2:
                if (Session.CurrentXRay() is { } xray && Shows(xray) is { } shown)
                {
                    var views = Views(xray);
                    _view = views[(Array.IndexOf(views, shown) + 1) % views.Length];
                    Pick(0);
                }
                return true;
            default: return false;
        }
    }

    private void Pick(int strand)
    {
        _strand = Math.Max(0, strand);
        _placedFor = null;
    }

    /// <summary>To the next page that has the chosen line.</summary>
    private void Turn(int by)
    {
        if (Session.CurrentXRay() is not { } xray || Strands(xray) is not { Length: > 0 } strands) return;
        var on = strands[Math.Min(_strand, strands.Length - 1)].OnPage;
        for (int page = _page + by; page >= 0 && page < on.Length; page += by)
        {
            if (on[page] == 0) continue;
            _page = page;
            return;
        }
    }

    private void Step(int by)
    {
        var books = Readable();
        if (books.Length == 0) return;
        int at = Array.FindIndex(books, book => book.Id == Session.Current?.Id);
        Session.Holds = true;
        Session.Bring(books[Math.Clamp(at + by, 0, books.Length - 1)]);
        ShowRow();
    }

    public override void Click(int column, int row)
    {
        if (_row.Find(cover => cover.Place.Contains(column, row)).Book is { } book)
        {
            Session.Holds = true;
            Session.Bring(book);
            ShowRow();
            return;
        }
        if (row >= _textFrom) return;
        if (row >= FirstStrand && Session.CurrentXRay() is { } xray && (row - FirstStrand) / StrandHeight < Strands(xray).Length) Pick((row - FirstStrand) / StrandHeight);
    }

    public override void Wheel(int column, int row, bool up)
    {
        if (row >= _textFrom) ScrollText(up ? -TextRowsOnce : TextRowsOnce);
        else Pick(_strand + (up ? -1 : 1));
    }

    public override void Draw(PixelSurface s)
    {
        _row.Clear();
        if (Front is not { } book)
        {
            bool nothing = Session.Query.Length > 0 && Session.Found is { Hits.Length: 0 };
            s.TextCentered(s.Rows / 2 - 1, nothing ? NothingFound(Session.Query) : "No book is chosen", Look.Ink);
            s.TextCentered(s.Rows / 2 + 1, nothing ? "Esc clears the words" : "Type a word, and the book that has it most comes here", Look.Dim);
            s.TextCentered(s.Rows / 2 + 2, "PgUp and PgDn go through the books", Look.Dim);
            return;
        }
        s.FillRect(2, Top * 2 - 1, s.Width - 4, 7, Look.Panel);
        DrawCover(s, book, 4, Top * 2 - 1, 5, 7);
        var held = PlaceOf(book) + "   " + (Session.Holds ? "this book" : "best match");
        s.Text(11, Top, book.Title.Cut(s.Width - 17 - held.Length).Bold(), Look.Ink);
        s.Text(s.Width - 4 - held.Length, Top, held, Session.Holds ? Look.Amber : Look.Dim);
        if (Session.CurrentXRay() is not { } xray)
        {
            var waiting = RowIn(s.Rows - 2 - FirstStrand);
            if (RowShows) DrawRow(s, book, FirstStrand + 2, waiting.Rows, waiting.Size);
            else s.TextCentered(s.Rows / 2, "Reading the whole book", Look.Dim);
            return;
        }
        var facts = $"{book.Pages:N0} pages   {book.Words:N0} words   {Shows(xray) switch { View.GoingWith => $"what goes with {_typed!.GoesWith.Cut(30)}", View.Subjects => "subjects", View.People => "names", _ => "" }}";
        s.Text(s.Width - 4 - facts.Length, Top + 1, MarkupParser.Escape(facts), Look.Dim);
        s.Text(11, Top + 1, MarkupParser.Escape(book.By.Cut(Math.Min(30, s.Width - 17 - facts.Length))), Look.Dim);

        var strands = Strands(xray);
        var typed = Typed(xray);
        if (typed is { Missing.Length: > 0 and var missing })
            s.Text(11, Top + 2, MarkupParser.Escape($"{string.Join(", ", typed.Missing)} {(missing == 1 ? "is" : "are")} not in this book".Cut(s.Width - 16)), Look.Rose);
        if (strands.Length == 0)
        {
            s.TextCentered(s.Rows / 2, "This book has too little text for an X-ray", Look.Dim);
            return;
        }
        _strand = Math.Min(_strand, strands.Length - 1);
        var chosen = strands[_strand];
        if (_placedFor is null)
        {
            // Several words open where they are together, as the search does.
            _page = _strand == 0 && typed is { Words.Length: > 1, Together.Length: > 0 } ? typed.Together[Session.Densest(typed.Together)] : Strongest(chosen);
            _placedFor = chosen.Name;
        }
        int fits = Math.Max(1, (s.Rows - FirstStrand - TextRows - 2) / StrandHeight), first = Math.Clamp(_strand - fits + 1, 0, Math.Max(0, strands.Length - fits));
        int shown = Math.Min(fits, strands.Length - first), columns = s.Width - NameWidth - CountWidth - 4;
        // The covers are over the lower lines, and the one of the searched word stays.
        bool row = RowShows;
        int lines = row ? fits : shown;
        var covers = RowIn(lines * StrandHeight);
        int coversFrom = FirstStrand + lines * StrandHeight - covers.Rows;
        for (int i = 0; i < shown; i++) if (!row || FirstStrand + (i + 1) * StrandHeight <= coversFrom) DrawStrand(s, strands[first + i], Look.Strands[(first + i) % Look.Strands.Length], FirstStrand + i * StrandHeight, columns, first + i == _strand);

        int axis = FirstStrand + lines * StrandHeight, at = NameWidth + (int)((long)_page * columns / Math.Max(1, xray.Pages));
        for (int y = FirstStrand * 2; y < axis * 2; y++) s.Blend(at, y, Look.White, 0.5);
        if (row) DrawRow(s, book, coversFrom, covers.Rows, covers.Size);
        s.Text(NameWidth, axis, "1", Look.Dim);
        var last = $"{xray.Pages:N0}";
        s.Text(NameWidth + columns - last.Length, axis, last, Look.Dim);
        var label = $"page {_page + 1:N0}";
        s.Text(Math.Clamp(at - label.Length / 2, NameWidth + 3, NameWidth + columns - last.Length - label.Length - 2), axis, label.Bold(), Look.White);

        int textRow = axis + 2, textRows = s.Rows - 2 - textRow;
        s.FillRect(2, textRow * 2 - 1, s.Width - 4, Math.Max(0, s.Height - textRow * 2 - 2), Look.Panel);
        var matcher = chosen.Forms.Count == 0 ? BookText.Matcher(Session.Query, Session.Options.WholeWord) : null;
        bool IsLit(string word) => matcher?.IsMatch(word) ?? BookText.QueryWords(word).Any(chosen.Forms.Contains);
        _textFrom = textRow;
        DrawPageText(s, book, _page, IsLit, 5, textRow, s.Width - 10, textRows);
    }

    private static int Strongest(Strand strand)
    {
        const int Reach = 3;
        int best = 0, most = -1;
        for (int page = 0; page < strand.OnPage.Length; page++)
        {
            if (strand.OnPage[page] == 0) continue;
            int near = 0;
            for (int i = Math.Max(0, page - Reach); i <= Math.Min(strand.OnPage.Length - 1, page + Reach); i++) near += strand.OnPage[i];
            if (near <= most) continue;
            (best, most) = (page, near);
        }
        return best;
    }

    private static void DrawStrand(PixelSurface s, Strand strand, SharpConsoleUI.Color color, int row, int columns, bool chosen)
    {
        const int HalfHeight = 3;
        int middle = row * 2 + 2;
        if (chosen) s.FillRect(1, row * 2, 1, StrandHeight * 2 - 1, color);
        s.Text(3, row + 1, chosen ? strand.Name.Cut(NameWidth - 4).Bold() : MarkupParser.Escape(strand.Name.Cut(NameWidth - 4)), color);
        var count = $"{strand.Total:N0}";
        s.Text(s.Width - 3 - count.Length, row + 1, count, chosen ? Look.Ink : Look.Dim);
        var heights = Heights(strand.OnPage.Select((times, page) => (page, times)).Where(p => p.times > 0), strand.OnPage.Length, columns);
        for (int i = 0; i < columns; i++)
        {
            s.Set(NameWidth + i, middle, Look.Rgb(34, 41, 64));
            if (heights[i] == 0) continue;
            int half = Math.Max(1, (int)Math.Round(heights[i] * HalfHeight));
            for (int j = 0; j < half; j++)
            {
                var shade = PixelSurface.Scale(color, 1 - j * 0.18);
                s.Set(NameWidth + i, middle - j, shade);
                s.Set(NameWidth + i, middle + j, shade);
            }
        }
    }
}
