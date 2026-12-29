using System.Text.RegularExpressions;
using Cxbooks.Library;
using SharpConsoleUI;
using SharpConsoleUI.Drawing;
using SharpConsoleUI.Parsing;

namespace Cxbooks.UI;

/// <summary>One of the four screens. It draws below the search box and above the last row.</summary>
public abstract class Screen(Session session, Covers covers)
{
    /// <summary>The first row a screen may draw on.</summary>
    protected const int Top = 6;
    private static readonly Regex Spaces = new(@"\s+");
    private (string Id, string[] Pages)? _text;

    protected Session Session { get; } = session;

    public abstract string Name { get; }

    /// <summary>The keys of this screen, for the last row.</summary>
    public abstract string Hint { get; }

    /// <summary>What a search found, for the search box, when this screen says it in its own way.</summary>
    public virtual string? Counts(Found found, int searched) => null;

    public abstract void Draw(PixelSurface s);

    /// <summary>Handles a key; false leaves it to the main window.</summary>
    public abstract bool Key(ConsoleKeyInfo key);

    /// <summary>The book on a cell that a double click opens in the X-ray, or null.</summary>
    public virtual Book? BookAt(int column, int row) => null;

    /// <summary>A click on a cell.</summary>
    public virtual void Click(int column, int row) { }

    /// <summary>The mouse moved to a cell with the button down, by so many cells.</summary>
    public virtual void Drag(int column, int row, int columns, int rows) { }

    /// <summary>The wheel turned over a cell.</summary>
    public virtual void Wheel(int column, int row, bool up) { }

    public virtual void DoubleClick(int column, int row) { }

    /// <summary>The screen came to the front.</summary>
    public virtual void Shown() { }

    protected void DrawCover(PixelSurface s, Book book, int x, int y, int width, int height, double strength = 1)
    {
        if (covers.Get(book, width, height, out bool loading) is not { } cover)
        {
            if (loading) s.FillRect(x, y, width, height, Look.Panel);
            else DrawPlainCover(s, book, x, y, width, height, strength);
            return;
        }
        for (int j = 0; j < height; j++)
        {
            for (int i = 0; i < width; i++)
            {
                var pixel = cover.GetPixel(i, j);
                s.Set(x + i, y + j, PixelSurface.Lerp(Look.Back, new Color(pixel.R, pixel.G, pixel.B), strength));
            }
        }
    }

    /// <summary>A cover for a book that has none: a color of its own, with a band for the title.</summary>
    internal static void DrawPlainCover(PixelSurface s, Book book, int x, int y, int width, int height, double strength = 1)
    {
        var color = PixelSurface.Lerp(Look.Back, Look.Strands[Convert.ToInt32(book.Id[..4], 16) % Look.Strands.Length], strength * 0.55);
        s.FillRect(x, y, width, height, color);
        s.FillRect(x, y, 1, height, PixelSurface.Scale(color, 0.6));
        int band = Math.Max(1, height / 6);
        s.FillRect(x + 2, y + height / 4, Math.Max(1, width - 3), band, PixelSurface.Lerp(color, Look.Ink, 0.7));
        s.FillRect(x + 2, y + height / 4 + band + 1, Math.Max(1, width / 2 - 1), 1, PixelSurface.Lerp(color, Look.Ink, 0.4));
    }

    /// <summary>A page of a book, or nothing when its text is gone.</summary>
    protected string PageOf(Book book, int page)
    {
        if (_text?.Id != book.Id)
        {
            try { _text = (book.Id, Session.Library.PagesOf(book)); }
            catch (IOException) { _text = (book.Id, []); }
        }
        return page < _text!.Value.Pages.Length ? _text.Value.Pages[page] : "";
    }

    protected static string NothingFound(string query) => BookText.QueryWords(query).Length > 1 ? "No page has all these words" : "No page has this word";

    /// <summary>
    /// PDFs have joined letters like ﬁ, and many terminals draw them wider than their one cell, over the next letter.
    /// </summary>
    private static readonly (string Joined, string Letters)[] Joined = [("ﬀ", "ff"), ("ﬁ", "fi"), ("ﬂ", "fl"), ("ﬃ", "ffi"), ("ﬄ", "ffl"), ("ﬅ", "st"), ("ﬆ", "st")];

    private static string Apart(string text) => Joined.Aggregate(text, (all, pair) => all.Replace(pair.Joined, pair.Letters));

    private (string Id, int Page, string Query) _scrolledFor;
    private int _scrolled;

    /// <summary>Moves the text of the page in front by some rows.</summary>
    protected void ScrollText(int rows) => _scrolled += rows;

    /// <summary>
    /// Writes a page of a book into a box, from a little before the first word that is lit, or from where it was
    /// scrolled to. Another page or another search starts at its own place.
    /// </summary>
    protected void DrawPageText(PixelSurface s, Book book, int page, Func<string, bool> isLit, int x, int row, int width, int rows)
    {
        const int RowsBefore = 3;
        if (_scrolledFor != (book.Id, page, Session.Query)) (_scrolledFor, _scrolled) = ((book.Id, page, Session.Query), 0);
        if (rows <= 0) return;
        var lines = Lines(PageOf(book, page), width);
        int lit = Math.Max(0, lines.FindIndex(line => line.Any(word => isLit(BookText.Fold(word.Text)))));
        // Near the end of a page it starts earlier, so that the box is full.
        int last = Math.Max(0, lines.Count - rows), start = Math.Clamp(lit - RowsBefore, 0, last), first = Math.Clamp(start + _scrolled, 0, last);
        _scrolled = first - start;
        for (int i = 0; i < Math.Min(rows, lines.Count - first); i++)
        {
            foreach (var word in lines[first + i])
            {
                bool light = isLit(BookText.Fold(word.Text));
                s.Text(x + word.Column, row + i, MarkupParser.Escape(word.Text), light ? Look.Dark : Look.Text, light ? Look.Amber : null);
            }
        }
        if (lines.Count > rows) DrawScrollbar(s, x + width + 1, row * 2, rows * 2, first, rows, lines.Count);
    }

    /// <summary>The words of a page in lines that fit a width.</summary>
    private static List<List<(int Column, string Text)>> Lines(string page, int width)
    {
        var lines = new List<List<(int, string)>>();
        int column = 0;
        foreach (var whole in Spaces.Split(Apart(page.Normalize().Trim())))
        {
            var word = whole.Cut(width);
            if (word.Length == 0) continue;
            int length = MarkupParser.StripLength(MarkupParser.Escape(word));
            if (lines.Count == 0 || column + length > width)
            {
                lines.Add([]);
                column = 0;
            }
            lines[^1].Add((column, word));
            column += length + 1;
        }
        return lines;
    }

    /// <summary>Which part of something long is on the screen.</summary>
    protected static void DrawScrollbar(PixelSurface s, int x, int y, int height, int first, int shown, int all)
    {
        if (shown >= all || height <= 0) return;
        int thumb = Math.Max(2, (int)((long)height * shown / all)), at = (int)((long)(height - thumb) * first / (all - shown));
        s.FillRect(x, y, 1, height, Look.Faint);
        s.FillRect(x, y + at, 1, thumb, Look.Cyan);
    }

    /// <summary>
    /// How much of something every column of a line has, from zero to one, when the line is a whole book. Columns
    /// close to each other help each other, so a chapter stands higher than one page alone.
    /// </summary>
    internal static double[] Heights(IEnumerable<(int Page, int Count)> pages, int pageCount, int columns)
    {
        const int Reach = 2;
        var raw = new double[columns];
        int span = Math.Max(1, columns / Math.Max(1, pageCount));
        foreach (var (page, count) in pages)
        {
            int at = (int)((long)page * columns / Math.Max(1, pageCount));
            for (int i = at; i < Math.Min(columns, at + span); i++) raw[i] += count;
        }
        var smooth = new double[columns];
        for (int i = 0; i < columns; i++)
        {
            if (raw[i] == 0) continue;
            for (int d = -Reach; d <= Reach; d++)
                if (i + d >= 0 && i + d < columns) smooth[i] += raw[i + d] * (Reach + 1 - Math.Abs(d));
        }
        double top = Math.Max(1e-9, smooth.Max());
        return [.. smooth.Select(value => value / top)];
    }
}
