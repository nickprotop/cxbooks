using System.Text.RegularExpressions;
using Cxbooks.Library;
using SharpConsoleUI;
using SharpConsoleUI.Drawing;
using SharpConsoleUI.Imaging;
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

    public abstract void Draw(PixelSurface s);

    /// <summary>Handles a key; false leaves it to the main window.</summary>
    public abstract bool Key(ConsoleKeyInfo key);

    /// <summary>A click on a cell.</summary>
    public virtual void Click(int column, int row) { }

    /// <summary>The screen came to the front.</summary>
    public virtual void Shown() { }

    protected void DrawCover(PixelSurface s, Book book, int x, int y, int width, int height, double strength = 1)
    {
        if (covers.Get(book, width, height) is not { } cover)
        {
            DrawPlainCover(s, book, x, y, width, height, strength);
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

    /// <summary>Writes a page into a box, from a little before the first word that is lit.</summary>
    protected static void DrawPageText(PixelSurface s, string page, Func<string, bool> isLit, int x, int row, int width, int rows)
    {
        const int WordsBefore = 40;
        const int LettersInWord = 6;
        var words = Spaces.Split(page.Normalize().Trim());
        int first = Math.Max(0, Array.FindIndex(words, word => isLit(BookText.Fold(word)))), column = 0, end = row + rows;
        // Near the end of a page it starts earlier, so that the box is full.
        int fits = width * rows / LettersInWord, from = Math.Max(0, Math.Min(first - WordsBefore, words.Length - fits));
        foreach (var whole in words.Skip(from))
        {
            var word = whole.Cut(width);
            if (word.Length == 0) continue;
            int length = MarkupParser.StripLength(MarkupParser.Escape(word));
            if (column + length > width)
            {
                column = 0;
                row++;
            }
            if (row >= end) return;
            bool lit = isLit(BookText.Fold(word));
            s.Text(x + column, row, MarkupParser.Escape(word), lit ? Look.Dark : Look.Text, lit ? Look.Amber : null);
            column += length + 1;
        }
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

/// <summary>The covers, made small once for each size.</summary>
public sealed class Covers(LibraryStore library)
{
    private readonly Dictionary<(string, int, int), PixelBuffer?> _ready = [];

    /// <summary>A cover in pixels, two for each row; null when the book has none.</summary>
    public PixelBuffer? Get(Book book, int width, int height)
    {
        if (_ready.TryGetValue((book.Id, width, height), out var cover)) return cover;
        var file = library.CoverPath(book);
        try { cover = File.Exists(file) ? PixelBuffer.FromFile(file).Resize(width, height) : null; }
        catch (Exception e) when (e is IOException or InvalidDataException or ArgumentException) { cover = null; }
        return _ready[(book.Id, width, height)] = cover;
    }
}
