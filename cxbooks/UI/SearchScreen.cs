using Cxbooks.Library;
using SharpConsoleUI.Drawing;
using SharpConsoleUI.Parsing;

namespace Cxbooks.UI;

/// <summary>The books that have the words, where in each book they are, and the page itself.</summary>
public sealed class SearchScreen(Session session, Covers covers) : Screen(session, covers)
{
    private const int RowHeight = 6;
    private const int WideEnough = 100;
    private const int BarLeft = 13;
    private const int BarPixels = 6;
    private int _top, _page, _rows = 1;
    private (string Query, string Book) _openFor;

    public override string Name => "Search";
    public override string Hint => "↑↓ book   ←→ page   Enter X-ray";

    private Hit? Hit => Session.Found is { Hits.Length: > 0 } found ? found.Hits[Session.CurrentHit] : null;

    /// <summary>Another word or another book starts at its strongest place. More results for the same ones do not move the page.</summary>
    private void Place(string query, Hit hit)
    {
        if (_openFor != (query, hit.Book.Id)) _page = Session.Densest(hit.Pages);
        _openFor = (query, hit.Book.Id);
        _page = Math.Clamp(_page, 0, hit.Pages.Length - 1);
    }

    public override bool Key(ConsoleKeyInfo key)
    {
        switch (key.Key)
        {
            case ConsoleKey.UpArrow: Move(-1); return true;
            case ConsoleKey.DownArrow: Move(1); return true;
            case ConsoleKey.PageUp: Move(-_rows); return true;
            case ConsoleKey.PageDown: Move(_rows); return true;
            case ConsoleKey.LeftArrow: _page = Math.Max(0, _page - 1); return true;
            case ConsoleKey.RightArrow: _page = Math.Min((Hit?.Pages.Length ?? 1) - 1, _page + 1); return true;
            default: return false;
        }
    }

    private void Move(int by)
    {
        if (Session.Found is not { Hits.Length: > 0 } found) return;
        Session.Bring(found.Hits[Math.Clamp(Session.CurrentHit + by, 0, found.Hits.Length - 1)].Book);
    }

    public override void Click(int column, int row)
    {
        int at = _top + (row - Top) / RowHeight;
        if (Session.Found is not { } found || row < Top || at >= found.Hits.Length || at >= _top + _rows) return;
        Session.Bring(found.Hits[at].Book);
    }

    public override void Draw(PixelSurface s)
    {
        if (Session.Found is not { } found)
        {
            s.TextCentered(s.Rows / 2, "Type a word, or a few", Look.Dim);
            return;
        }
        if (found.Hits.Length == 0)
        {
            s.TextCentered(s.Rows / 2, BookText.QueryWords(found.Query).Length > 1 ? "No page has all these words" : "No page has this word", Look.Dim);
            return;
        }
        int current = Session.CurrentHit;
        Place(found.Query, found.Hits[current]);
        bool wide = s.Width >= WideEnough;
        int width = wide ? s.Width * 62 / 100 : s.Width - 4;
        _rows = Math.Max(1, (s.Rows - Top - 1) / RowHeight);
        _top = Math.Clamp(_top, Math.Max(0, current - _rows + 1), current);
        for (int i = _top; i < Math.Min(found.Hits.Length, _top + _rows); i++) DrawHit(s, found.Hits[i], Top + (i - _top) * RowHeight, width, i == current);
        if (wide) DrawPage(s, found.Hits[current], found.Query, width + 3);
    }

    private void DrawHit(PixelSurface s, Hit hit, int row, int width, bool chosen)
    {
        const double HighBar = 0.8;
        int y = row * 2, bar = width - BarLeft, right = BarLeft + bar - 1;
        if (chosen)
        {
            s.FillRect(1, y - 1, width, RowHeight * 2, Look.Chosen);
            s.FillRect(1, y - 1, 1, RowHeight * 2, Look.Amber);
        }
        DrawCover(s, hit.Book, 3, y, 8, 10);
        string count = $"{hit.Pages.Length:N0} pages", of = $"of {hit.Book.Pages:N0}";
        s.Text(BarLeft, row, hit.Book.Title.Cut(bar - count.Length - 2).Bold(), Look.Ink);
        s.Text(BarLeft, row + 1, MarkupParser.Escape(hit.Book.By.Cut(bar - of.Length - 2)), Look.Dim);
        s.Text(right - count.Length, row, count.Bold(), Look.Amber);
        s.Text(right - of.Length, row + 1, of, Look.Dim);

        int bottom = y + 9;
        var heights = Heights(hit.Pages.Select(page => (page, 1)), hit.Book.Pages, bar - 1);
        for (int i = 0; i < heights.Length; i++)
        {
            s.Set(BarLeft + i, bottom, Look.Faint);
            int pixels = heights[i] > 0 ? Math.Max(1, (int)Math.Round(heights[i] * BarPixels)) : 0;
            for (int j = 0; j < pixels; j++)
                s.Set(BarLeft + i, bottom - j, PixelSurface.Lerp(Look.Deep, heights[i] > HighBar ? Look.Amber : Look.Cyan, Math.Min(1, 0.25 + j / 5.0)));
        }
        if (!chosen) return;
        int at = BarLeft + (int)((long)hit.Pages[_page] * (bar - 1) / Math.Max(1, hit.Book.Pages));
        s.FillRect(at, bottom, 1, 2, Look.White);
    }

    private void DrawPage(PixelSurface s, Hit hit, string query, int x)
    {
        int width = s.Width - 2 - x, page = hit.Pages[_page], beside = x + 18;
        s.FillRect(x, Top * 2 - 1, width, s.Height - Top * 2 - 2, Look.Panel);
        DrawCover(s, hit.Book, x + 2, 13, 14, 20);
        s.Text(beside, 7, hit.Book.Title.Cut(width - 19).Bold(), Look.Ink);
        s.Text(beside, 8, MarkupParser.Escape(hit.Book.By.Cut(width - 19)), Look.Dim);
        s.Text(beside, 10, $"page {page + 1:N0} of {hit.Book.Pages:N0}", Look.Cyan);
        s.Text(beside, 11, $"{_page + 1:N0} of {hit.Pages.Length:N0} found", Look.Dim);
        if (BookText.Matcher(query, Session.Options.WholeWord) is { } matcher)
            DrawPageText(s, PageOf(hit.Book, page), matcher.IsMatch, x + 2, 18, width - 4, s.Rows - 2 - 18);
    }
}
