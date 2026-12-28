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
    private int _strand, _page;
    private string? _placedFor;
    private Search? _typed;

    public XRayScreen(Session session, Covers covers) : base(session, covers) => session.CurrentChanged += Forget;

    public override string Name => "X-ray";
    public override string Hint => "↑↓ line   ←→ page   PgUp PgDn book   F2 related, subjects, names";

    private void Forget()
    {
        _view = null;
        _strand = 0;
        _placedFor = null;
    }

    public override void Shown()
    {
        if (Session.Current is null) Session.Bring(Readable().FirstOrDefault());
    }

    private Book[] Readable() => Session.Found is { Hits.Length: > 0 } found
        ? [.. found.Hits.Select(hit => hit.Book)]
        : [.. Session.Library.Books.Where(book => book.State == BookState.Text).OrderBy(book => book.Title, StringComparer.CurrentCulture)];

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

    /// <summary>The lines: the searched word first, and then what goes with it, the subjects or the people.</summary>
    private Strand[] Strands(XRay xray)
    {
        var typed = Typed(xray);
        var strands = Shows(xray) switch { View.GoingWith => typed!.GoingWith, View.Subjects => xray.Subjects, View.People => xray.People, _ => [] };
        if (typed is not { Strand.Total: > 0 } || BookText.Matcher(Session.Query, Session.Options.WholeWord) is not { } matcher) return strands;
        // Somebody the search already shows needs no second line.
        return [typed.Strand, .. strands.Where(strand => !strand.Forms.All(matcher.IsMatch))];
    }

    private sealed record Search(string Key, Strand Strand, Strand[] GoingWith);

    private Search? Typed(XRay xray)
    {
        if (BookText.Matcher(Session.Query, Session.Options.WholeWord) is not { } matcher)
        {
            if (_typed is not null) Forget();
            return _typed = null;
        }
        var key = $"{xray.BookId} {Session.Options.WholeWord} {Session.Query}";
        if (_typed?.Key == key) return _typed;
        var strand = new Strand(Session.Query.Trim(), [], [.. Enumerable.Range(0, xray.Pages).Select(page => matcher.Count(BookText.Fold(PageOf(Session.Current!, page))))]);
        _typed = new Search(key, strand, xray.GoingWith(strand.OnPage, matcher.IsMatch));
        Forget();
        return _typed;
    }

    public override bool Key(ConsoleKeyInfo key)
    {
        switch (key.Key)
        {
            case ConsoleKey.UpArrow: Pick(_strand - 1); return true;
            case ConsoleKey.DownArrow: Pick(_strand + 1); return true;
            case ConsoleKey.LeftArrow: Turn(-1); return true;
            case ConsoleKey.RightArrow: Turn(1); return true;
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
        Session.Bring(books[Math.Clamp(at + by, 0, books.Length - 1)]);
    }

    public override void Click(int column, int row)
    {
        if (row >= FirstStrand && Session.CurrentXRay() is { } xray && (row - FirstStrand) / StrandHeight < Strands(xray).Length) Pick((row - FirstStrand) / StrandHeight);
    }

    public override void Draw(PixelSurface s)
    {
        if (Session.Current is not { } book)
        {
            s.TextCentered(s.Rows / 2, "Choose a book in Search or on the map first", Look.Dim);
            return;
        }
        s.FillRect(2, Top * 2 - 1, s.Width - 4, 7, Look.Panel);
        DrawCover(s, book, 4, Top * 2 - 1, 5, 7);
        s.Text(11, Top, book.Title.Cut(s.Width - 16).Bold(), Look.Ink);
        s.Text(11, Top + 1, MarkupParser.Escape(book.By.Cut(30)), Look.Dim);
        if (Session.CurrentXRay() is not { } xray)
        {
            s.TextCentered(s.Rows / 2, "Reading the whole book", Look.Dim);
            return;
        }
        var facts = $"{book.Pages:N0} pages   {book.Words:N0} words   {Shows(xray) switch { View.GoingWith => $"what goes with {Session.Query.Trim().Cut(20)}", View.Subjects => "subjects", View.People => "names", _ => "" }}";
        s.Text(s.Width - 4 - facts.Length, Top + 1, MarkupParser.Escape(facts), Look.Dim);

        var strands = Strands(xray);
        if (strands.Length == 0)
        {
            s.TextCentered(s.Rows / 2, "This book has too little text for an X-ray", Look.Dim);
            return;
        }
        _strand = Math.Min(_strand, strands.Length - 1);
        var chosen = strands[_strand];
        if (_placedFor is null)
        {
            _page = Strongest(chosen);
            _placedFor = chosen.Name;
        }
        int fits = Math.Max(1, (s.Rows - FirstStrand - TextRows - 2) / StrandHeight), first = Math.Clamp(_strand - fits + 1, 0, Math.Max(0, strands.Length - fits));
        int shown = Math.Min(fits, strands.Length - first), columns = s.Width - NameWidth - CountWidth - 4;
        for (int i = 0; i < shown; i++) DrawStrand(s, strands[first + i], Look.Strands[(first + i) % Look.Strands.Length], FirstStrand + i * StrandHeight, columns, first + i == _strand);

        int axis = FirstStrand + shown * StrandHeight, at = NameWidth + (int)((long)_page * columns / Math.Max(1, xray.Pages));
        for (int y = FirstStrand * 2; y < axis * 2; y++) s.Blend(at, y, Look.White, 0.5);
        s.Text(NameWidth, axis, "1", Look.Dim);
        var last = $"{xray.Pages:N0}";
        s.Text(NameWidth + columns - last.Length, axis, last, Look.Dim);
        var label = $"page {_page + 1:N0}";
        s.Text(Math.Clamp(at - label.Length / 2, NameWidth + 3, NameWidth + columns - last.Length - label.Length - 2), axis, label.Bold(), Look.White);

        int textRow = axis + 2;
        s.FillRect(2, textRow * 2 - 1, s.Width - 4, Math.Max(0, s.Height - textRow * 2 - 2), Look.Panel);
        var matcher = chosen.Forms.Count == 0 ? BookText.Matcher(Session.Query, Session.Options.WholeWord) : null;
        bool IsLit(string word) => matcher?.IsMatch(word) ?? BookText.QueryWords(word).Any(chosen.Forms.Contains);
        DrawPageText(s, PageOf(book, _page), IsLit, 5, textRow, s.Width - 10, s.Rows - 2 - textRow);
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
