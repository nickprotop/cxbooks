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
    private const double WheelStep = 1.25;
    // A key moves the map by this part of what is seen.
    private const double KeyStep = 0.15;
    // From here there is room between the books for their titles.
    private const double TitlesFrom = 2;
    private double _zoom = 1;
    private (double X, double Y) _centre = (0.5, 0.5);
    private string? _followed;
    /// <summary>Where the map was drawn, in pixels, and the first column after it.</summary>
    private (int Left, int Top, int Across, int Down, int End) _area;
    private Dictionary<string, Book> _books = [];
    private (int X, int Y, string Id)[] _shown = [];

    public override string Name => "Map";
    public override string Hint => "arrows book   Shift+arrows move   PgUp PgDn zoom   Home all   Enter X-ray";

    public override void Shown() => Session.WantMap();

    private MapPoint? Chosen => Session.Map?.Points.FirstOrDefault(point => point.Id == Session.Current?.Id);

    public override bool Key(ConsoleKeyInfo key)
    {
        // The letters alone go to the search box.
        bool shift = (key.Modifiers & ConsoleModifiers.Shift) != 0, alt = (key.Modifiers & ConsoleModifiers.Alt) != 0;
        switch (key.Key)
        {
            case ConsoleKey.UpArrow when shift:
            case ConsoleKey.W when alt: Move(0, -KeyStep); return true;
            case ConsoleKey.DownArrow when shift:
            case ConsoleKey.S when alt: Move(0, KeyStep); return true;
            case ConsoleKey.LeftArrow when shift:
            case ConsoleKey.A when alt: Move(-KeyStep, 0); return true;
            case ConsoleKey.RightArrow when shift:
            case ConsoleKey.D when alt: Move(KeyStep, 0); return true;
            case ConsoleKey.UpArrow: Go(0, -1); return true;
            case ConsoleKey.DownArrow: Go(0, 1); return true;
            case ConsoleKey.LeftArrow: Go(-1, 0); return true;
            case ConsoleKey.RightArrow: Go(1, 0); return true;
            case ConsoleKey.PageUp: ZoomWithKey(ZoomStep); return true;
            case ConsoleKey.PageDown: ZoomWithKey(1 / ZoomStep); return true;
            case ConsoleKey.Home: ShowAll(); return true;
            default: return false;
        }
    }

    /// <summary>Moves what is seen, by a part of it. The edge of the map can come to the middle, not further.</summary>
    private void Move(double across, double down) =>
        _centre = (Math.Clamp(_centre.X + across / _zoom, 0, 1), Math.Clamp(_centre.Y + down / _zoom, 0, 1));

    private void ShowAll() => (_zoom, _centre) = (1, (0.5, 0.5));

    /// <summary>Zooms so that a place of the map stays where it is on the screen.</summary>
    private void ZoomAt((double X, double Y) place, double by)
    {
        const double Rounding = 1e-6;
        double zoom = Math.Clamp(_zoom * by, 1, MostZoom), kept = _zoom / zoom;
        // From far away it is the whole map again, wherever it was moved.
        if (zoom <= 1 + Rounding) ShowAll();
        else
        {
            _zoom = zoom;
            _centre = (Math.Clamp(place.X + (_centre.X - place.X) * kept, 0, 1), Math.Clamp(place.Y + (_centre.Y - place.Y) * kept, 0, 1));
        }
    }

    /// <summary>The keys zoom around the book in front, when it is seen.</summary>
    private void ZoomWithKey(double by) => ZoomAt(Chosen is { } chosen && Sees(chosen, 1) ? (chosen.X, chosen.Y) : _centre, by);

    private bool Sees(MapPoint point, double part) => Math.Max(Math.Abs(point.X - _centre.X), Math.Abs(point.Y - _centre.Y)) * _zoom <= part / 2;

    private (double X, double Y) PlaceAt(int column, int row) =>
        (((column + 0.5 - _area.Left) / _area.Across - 0.5) / _zoom + _centre.X, ((row * 2 + 1.0 - _area.Top) / _area.Down - 0.5) / _zoom + _centre.Y);

    private bool IsOnMap(int column, int row) => _area.Across > 0 && _area.Down > 0 && row >= Top && column < _area.End;

    public override void Drag(int column, int row, int columns, int rows)
    {
        if (IsOnMap(column, row)) Move(-(double)columns / _area.Across, -2.0 * rows / _area.Down);
    }

    public override void Wheel(int column, int row, bool up)
    {
        if (IsOnMap(column, row)) ZoomAt(PlaceAt(column, row), up ? WheelStep : 1 / WheelStep);
    }

    /// <summary>Goes nearer, and from the nearest back to the whole map.</summary>
    public override void DoubleClick(int column, int row)
    {
        if (!IsOnMap(column, row)) return;
        if (_zoom >= MostZoom) ShowAll(); else ZoomAt(PlaceAt(column, row), ZoomStep * ZoomStep);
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
        Session.StartSomewhere();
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
        _area = (left, top, across, down, width);
        // Another book came to the front: the map goes to it when it is outside or at the very edge.
        const double Middle = 0.9;
        if (Chosen is { } chosen && chosen.Id != _followed)
        {
            _followed = chosen.Id;
            if (_zoom > 1 ? !Sees(chosen, Middle) : !Sees(chosen, 1)) _centre = (chosen.X, chosen.Y);
        }
        (int X, int Y) At(double x, double y) =>
            (left + (int)Math.Floor(((x - _centre.X) * _zoom + 0.5) * across), top + (int)Math.Floor(((y - _centre.Y) * _zoom + 0.5) * down));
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
        var titled = new HashSet<string> { Session.Current?.Id ?? "" };
        if (byId.TryGetValue(Session.Current?.Id ?? "", out var here))
        {
            Ring(s, here.X, here.Y);
            Label(s, taken, here.X + 4, here.Y / 2, Session.Current!.Title.Cut(30).Bold(), Look.White, width, here.X - 3);
        }
        foreach (var id in light.OrderByDescending(pair => pair.Value).Take(MostTitles).Select(pair => pair.Key).Where(byId.ContainsKey))
            if (id != Session.Current?.Id && Label(s, taken, byId[id].X + 3, byId[id].Y / 2, MarkupParser.Escape(_books[id].Title.Cut(24)), PixelSurface.Lerp(Look.Dim, Look.Ink, light[id]), width, byId[id].X - 2)) titled.Add(id);
        foreach (var region in light.Count > 0 ? [] : map.Regions)
        {
            var at = At(region.X, region.Y);
            if (Inside(at)) Label(s, taken, at.X - region.Name.Length / 2, at.Y / 2, MarkupParser.Escape(region.Name), Look.Amber, width, null);
        }
        // A small library has no regions, and room for the titles.
        if (_zoom >= TitlesFrom || light.Count == 0 && map.Regions.Length == 0) DrawTitles(s, taken, [.. places.Where(p => !titled.Contains(p.point.Id))], places.ToLookup(p => p.at.Y / 2, p => p.at.X), width);
    }

    /// <summary>
    /// The titles that fit without covering another title or another book. The long books come first, so that a title
    /// stays while the map moves.
    /// </summary>
    private void DrawTitles(PixelSurface s, List<(int Row, int From, int To)> taken, (MapPoint Point, (int X, int Y) At)[] places, ILookup<int, int> dots, int width)
    {
        const int Longest = 24;
        foreach (var (point, at) in places.OrderByDescending(p => _books[p.Point.Id].Pages).ThenBy(p => p.Point.Id, StringComparer.Ordinal))
        {
            var title = MarkupParser.Escape(_books[point.Id].Title.Cut(Longest));
            int row = at.Y / 2, length = MarkupParser.StripLength(title), right = at.X + 3, left = at.X - 2 - length;
            bool Fits(int x) => x >= 1 && x + length < width && !dots[row].Any(dot => dot >= x - 1 && dot <= x + length);
            if (Fits(right) && Label(s, taken, right, row, title, Look.Text, width, null)) continue;
            if (Fits(left)) Label(s, taken, left, row, title, Look.Text, width, null);
        }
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
    private static bool Label(PixelSurface s, List<(int Row, int From, int To)> taken, int x, int row, string markup, SharpConsoleUI.Color color, int width, int? leftOf)
    {
        int length = MarkupParser.StripLength(markup);
        if (x + length > width - 1) x = leftOf is { } edge ? edge - length : width - 1 - length;
        if (x < 1 || row < Top || row > s.Rows - 2 || taken.Exists(t => t.Row == row && x <= t.To + 1 && t.From <= x + length + 1)) return false;
        taken.Add((row, x, x + length));
        s.Text(x, row, markup, color, Look.Back);
        return true;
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
