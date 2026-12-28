using Cxbooks.Library;
using SharpConsoleUI;
using SharpConsoleUI.Imaging;

namespace Cxbooks.UI;

/// <summary>
/// The covers, made small once for each size. They are opened in the background, because the cover inside an EPUB
/// can be a large picture and a wall of them would hold the screen for seconds. Used on the UI thread.
/// </summary>
public sealed class Covers(ConsoleWindowSystem system, LibraryStore library)
{
    private const int AtTheSameTime = 4;
    private readonly Dictionary<(string Id, int Width, int Height), PixelBuffer?> _ready = [];
    private readonly HashSet<(string Id, int Width, int Height)> _loading = [];
    private readonly SemaphoreSlim _free = new(AtTheSameTime);

    /// <summary>One more cover can be drawn.</summary>
    public event Action? Ready;

    /// <summary>A cover in pixels, two for each row; null when the book has none, or while it is loading.</summary>
    public PixelBuffer? Get(Book book, int width, int height, out bool loading)
    {
        var key = (book.Id, width, height);
        loading = false;
        if (_ready.TryGetValue(key, out var cover)) return cover;
        loading = true;
        if (_loading.Add(key)) _ = LoadAsync(key, library.CoverPath(book));
        return null;
    }

    private async Task LoadAsync((string Id, int Width, int Height) key, string file)
    {
        await _free.WaitAsync().ConfigureAwait(false);
        PixelBuffer? cover = null;
        try
        {
            cover = await Task.Run(() => File.Exists(file) ? PixelBuffer.FromFile(file).Resize(key.Width, key.Height) : null).ConfigureAwait(false);
        }
        catch (Exception)
        {
            // A damaged picture is the same as none: the book gets a plain cover.
        }
        finally
        {
            _free.Release();
        }
        system.EnqueueOnUIThread(() =>
        {
            _loading.Remove(key);
            _ready[key] = cover;
            Ready?.Invoke();
        });
    }
}
