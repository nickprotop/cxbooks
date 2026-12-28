using Cxbooks.Insight;
using Cxbooks.Library;
using SharpConsoleUI.Drawing;
using SharpConsoleUI.Parsing;

namespace Cxbooks.UI;

/// <summary>All the books on a plane, alike ones near each other. A search lights them up.</summary>
public sealed class MapScreen(Session session, Covers covers) : Screen(session, covers)
{
    private const int CardWidth = 40;
    private const int WideEnough = 100;
    private const int MostTitles = 14;
    private const double MostZoom = 8;
    private const double ZoomStep = 1.5;
    private double _zoom = 1;
    private Dictionary<string, Book> _books = [];
    private (int X, int Y, string Id)[] _shown = [];

    public override string Name => "Map";
    public override string Hint => "arrows book   PgUp PgDn zoom   Enter X-ray";

    public override void Shown() => Session.WantMap();

    private MapPoint? Chosen => Session.Map?.Points.FirstOrDefault(point => point.Id == Session.Current?.Id);

    public override bool Key(ConsoleKeyInfo key)
    {
        switch (key.Key)
        {
            case ConsoleKey.UpArrow: Go(0, -1); return true;
            case ConsoleKey.DownArrow: Go(0, 1); return true;
            case ConsoleKey.LeftArrow: Go(-1, 0); return true;
            case ConsoleKey.RightArrow: Go(1, 0); return true;
            case ConsoleKey.PageUp: _zoom = Math.Min(MostZoom, _zoom * ZoomStep); return true;
            case ConsoleKey.PageDown: _zoom = Math.Max(1, _zoom / ZoomStep); return true;
            default: return false;
        }
    }

    /// <summary>To the closest book in a direction. A book far to the side counts as further.</summary>
    private void Go(int dx, int dy)
    {
        const double Side = 2;
        if (Session.Map is not { } map || Chosen is not { } from) return;
        var next = map.Points
            .Select(point => (point, along: (point.X - from.X) * dx + (point.Y - from.Y) * dy, side: Math.Abs((point.X - from.X) * dy) + Math.Abs((point.Y - from.Y) * dx)))
            .Where(p => p.along > 1e-6 && p.along >= p.side / Side)
            .OrderBy(p => p.along + p.side * Side).Select(p => p.point).FirstOrDefault();
        if (next is not null && _books.TryGetValue(next.Id, out var book)) Session.Bring(book);
    }

    public override void Click(int column, int row)
    {
        const int Reach = 6;
        var near = _shown.Select(p => (p.Id, far: Math.Abs(p.X - column) + Math.Abs(p.Y - row * 2))).OrderBy(p => p.far).FirstOrDefault();
        if (near.Id is not null && near.far <= Reach && _books.TryGetValue(near.Id, out var book)) Session.Bring(book);
    }

    public override void Draw(PixelSurface s)
    {
        Session.WantMap();
        if (Session.Map is not { } map)
        {
            var progress = Session.MapProgress is { } part ? $"Comparing the words of all the books, {part:P0}" : "The map needs a few books first";
            s.TextCentered(s.Rows / 2, progress, Look.Dim);
            return;
        }
        _books = Session.Library.Books.ToDictionary(book => book.Id);
        bool wide = s.Width >= WideEnough;
        int width = wide ? s.Width - CardWidth - 2 : s.Width;
        DrawBooks(s, map, width);
        if (Session.MapProgress is { } more) s.Text(3, s.Rows - 2, $"making it again with the new books, {more:P0}", Look.Dim);
        if (wide && Session.Current is { } book) DrawCard(s, book, s.Width - CardWidth);
    }

    private void DrawBooks(PixelSurface s, BookMap map, int width)
    {
        // Two pixels to a row, so the plane keeps its shape.
        int left = 4, top = Top * 2 + 2, across = width - 10, down = s.Height - top - 6;
        double centreX = 0.5, centreY = 0.5;
        if (_zoom > 1 && Chosen is { } chosen)
        {
            double half = 0.5 / _zoom;
            centreX = Math.Clamp(chosen.X, half, 1 - half);
            centreY = Math.Clamp(chosen.Y, half, 1 - half);
        }
        (int X, int Y) At(double x, double y) =>
            (left + (int)(((x - centreX) * _zoom + 0.5) * across), top + (int)(((y - centreY) * _zoom + 0.5) * down));
        bool Inside((int X, int Y) p) => p.X >= 1 && p.X < width - 1 && p.Y >= top - 1 && p.Y < s.Height - 3;

        var places = map.Points.Where(point => _books.ContainsKey(point.Id)).Select(point => (point, at: At(point.X, point.Y))).Where(p => Inside(p.at)).ToArray();
        _shown = [.. places.Select(p => (p.at.X, p.at.Y, p.point.Id))];
        var byId = places.ToDictionary(p => p.point.Id, p => p.at);
        foreach (var (point, at) in places)
            if (point.Closest.Length > 0 && byId.TryGetValue(point.Closest[0], out var to)) s.DrawLine(at.X, at.Y, to.X, to.Y, Look.Rgb(24, 31, 52));

        var light = Lights();
        foreach (var (point, at) in places.OrderBy(p => light.GetValueOrDefault(p.point.Id)))
        {
            double value = light.GetValueOrDefault(point.Id);
            if (value > 0.15) s.Glow(at.X, at.Y, 2 + 6 * value, Look.Rgb(255, 50, 80), 0.6 * value);
            var plain = _books[point.Id].Shelf.Length == 0 ? Look.Dim : ShelfColor(_books[point.Id].Shelf);
            if (value > 0) s.FillCircle(at.X, at.Y, 0.6 + 1.2 * value, PixelSurface.Lerp(Look.Rgb(140, 70, 110), Look.Rgb(255, 215, 200), value));
            else s.Set(at.X, at.Y, light.Count > 0 ? PixelSurface.Lerp(Look.Back, plain, 0.45) : plain);
        }

        var taken = new List<(int Row, int From, int To)>();
        if (byId.TryGetValue(Session.Current?.Id ?? "", out var here))
        {
            Ring(s, here.X, here.Y);
            Label(s, taken, here.X + 4, here.Y / 2, Session.Current!.Title.Cut(30).Bold(), Look.White, width, here.X - 3);
        }
        foreach (var id in light.OrderByDescending(pair => pair.Value).Take(MostTitles).Select(pair => pair.Key).Where(byId.ContainsKey))
            Label(s, taken, byId[id].X + 3, byId[id].Y / 2, MarkupParser.Escape(_books[id].Title.Cut(24)), PixelSurface.Lerp(Look.Dim, Look.Ink, light[id]), width, byId[id].X - 2);
        if (light.Count > 0) return;
        foreach (var region in map.Regions)
        {
            var at = At(region.X, region.Y);
            if (Inside(at)) Label(s, taken, at.X - region.Name.Length / 2, at.Y / 2, MarkupParser.Escape(region.Name), Look.Amber, width, null);
        }
        // A small library has no regions, and room for the titles.
        if (map.Regions.Length > 0) return;
        foreach (var (point, at) in places) Label(s, taken, at.X + 3, at.Y / 2, MarkupParser.Escape(_books[point.Id].Title.Cut(24)), Look.Text, width, at.X - 2);
    }

    /// <summary>How strongly the search is in each book: the share of its pages, against the strongest ones.</summary>
    private Dictionary<string, double> Lights()
    {
        const int StrongBooks = 4;
        const int FewestPages = 20;
        if (Session.Found is not { Hits.Length: > 0 } found) return [];
        // A leaflet of two pages would outshine every book.
        double Share(Hit hit) => (double)hit.Pages.Length / Math.Max(FewestPages, hit.Book.Pages);
        double strong = found.Hits.Select(Share).OrderDescending().Take(StrongBooks).Last();
        return found.Hits.ToDictionary(hit => hit.Book.Id, hit => Math.Min(1, Share(hit) / strong));
    }

    private SharpConsoleUI.Color ShelfColor(string shelf)
    {
        int at = Array.FindIndex(Session.Options.Folders, folder => Path.GetFileName(folder) == shelf);
        return Look.Strands[(Math.Max(0, at) + 2) % Look.Strands.Length];
    }

    private static void Ring(PixelSurface s, int x, int y)
    {
        for (int d = -1; d <= 1; d++)
        {
            s.Set(x + d, y - 2, Look.White);
            s.Set(x + d, y + 2, Look.White);
            s.Set(x - 2, y + d, Look.White);
            s.Set(x + 2, y + d, Look.White);
        }
    }

    /// <summary>Writes a label where no other is; at the left of <paramref name="leftOf"/> when it does not fit at the right.</summary>
    private static void Label(PixelSurface s, List<(int Row, int From, int To)> taken, int x, int row, string markup, SharpConsoleUI.Color color, int width, int? leftOf)
    {
        int length = MarkupParser.StripLength(markup);
        if (x + length > width - 1) x = leftOf is { } edge ? edge - length : width - 1 - length;
        if (x < 1 || row < Top || row > s.Rows - 2 || taken.Exists(t => t.Row == row && x <= t.To + 1 && t.From <= x + length + 1)) return;
        taken.Add((row, x, x + length));
        s.Text(x, row, markup, color, Look.Back);
    }

    private void DrawCard(PixelSurface s, Book book, int x)
    {
        const int CloseRow = 31;
        int width = CardWidth - 2, text = width - 4;
        s.FillRect(x, Top * 2 - 1, width, s.Height - Top * 2 - 2, Look.Panel);
        DrawCover(s, book, x + (width - 18) / 2, 13, 18, 26);
        s.Text(x + 2, 21, book.Title.Cut(text).Bold(), Look.Ink);
        s.Text(x + 2, 22, MarkupParser.Escape(book.By.Cut(text)), Look.Dim);
        if (Session.Found?.Hits.FirstOrDefault(hit => hit.Book.Id == book.Id) is { } hit)
            s.Text(x + 2, 23, $"{hit.Pages.Length:N0} of {book.Pages:N0} pages have it", Look.Rose);
        else
            s.Text(x + 2, 23, $"{book.Pages:N0} pages", Look.Dim);
        if (Chosen is not { } point) return;

        s.Text(x + 2, 25, "Its own words".Bold(), Look.Cyan);
        int row = 26, column = 0;
        foreach (var word in point.Words)
        {
            if (column + word.Length > text)
            {
                column = 0;
                if (++row > 27) break;
            }
            s.Text(x + 2 + column, row, MarkupParser.Escape(word), Look.Text);
            column += word.Length + 2;
        }
        s.Text(x + 2, CloseRow - 2, "Closest books".Bold(), Look.Cyan);
        row = CloseRow;
        foreach (var close in point.Closest.Where(_books.ContainsKey).Select(id => _books[id]))
        {
            if (row + 4 > s.Rows - 2) break;
            DrawCover(s, close, x + 2, row * 2, 6, 8);
            s.Text(x + 10, row, MarkupParser.Escape(close.Title.Cut(text - 8)), Look.Ink);
            s.Text(x + 10, row + 1, MarkupParser.Escape(close.By.Cut(text - 8)), Look.Dim);
            row += 5;
        }
    }
}
