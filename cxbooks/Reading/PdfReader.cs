using System.Diagnostics;

namespace Cxbooks.Reading;

/// <summary>Reads PDFs with <c>pdftotext</c> and <c>pdftoppm</c> from poppler-utils. It never writes to the PDF.</summary>
public sealed class PdfReader : IBookReader
{
    private const string TextTool = "pdftotext", PictureTool = "pdftoppm";
    private const string FirstPages = "12";
    // Fewer letters are a stamp or a page number on a scan.
    private const int EnoughLetters = 1500;
    private const int CoverHeight = 240;
    private static readonly TimeSpan Short = TimeSpan.FromSeconds(20);
    // A textbook of three thousand pages takes most of a minute.
    private static readonly TimeSpan Long = TimeSpan.FromMinutes(5);

    /// <inheritdoc/>
    public string Name => "PDF";

    /// <inheritdoc/>
    public IReadOnlyList<string> Extensions => [".pdf"];

    /// <inheritdoc/>
    public string Uses { get; } = $"{TextTool} and {PictureTool}, from poppler";

    /// <inheritdoc/>
    public string? Missing { get; } = IsInstalled(TextTool) && IsInstalled(PictureTool) ? null
        : "To read PDFs, " + (OperatingSystem.IsWindows() ? "install poppler and put its bin folder on the PATH"
            : OperatingSystem.IsMacOS() ? "install poppler: brew install poppler" : "install poppler-utils, for example: sudo apt install poppler-utils");

    private static bool IsInstalled(string tool) =>
        (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator)
            .Any(folder => File.Exists(Path.Combine(folder, OperatingSystem.IsWindows() ? tool + ".exe" : tool)));

    /// <inheritdoc/>
    public BookContent? Read(string path, CancellationToken stop)
    {
        // The first pages are enough to know a scan, which can be hundreds of megabytes.
        if (Run(Short, stop, TextTool, "-l", FirstPages, path, "-") is not { } start) return null;
        if (start.Count(char.IsLetter) <= EnoughLetters) return new BookContent([], HasText: false);
        return Run(Long, stop, TextTool, path, "-") is { } all ? new BookContent(Split(all), HasText: true) : null;
    }

    /// <inheritdoc/>
    public void SaveCover(string path, string png, CancellationToken stop) =>
        Run(Short, stop, PictureTool, "-f", "1", "-l", "1", "-singlefile", "-scale-to", CoverHeight.ToString(), "-png", path, Path.ChangeExtension(png, null));

    /// <summary>pdftotext ends every page with a form feed, the last one too.</summary>
    private static string[] Split(string text)
    {
        var pages = text.Split('\f');
        return pages[^1].Length == 0 ? pages[..^1] : pages;
    }

    private static string? Run(TimeSpan limit, CancellationToken stop, string tool, params string[] args)
    {
        var info = new ProcessStartInfo(tool, args) { RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true };
        using var process = Process.Start(info) ?? throw new InvalidOperationException($"{tool} did not start.");
        using var timer = CancellationTokenSource.CreateLinkedTokenSource(stop);
        timer.CancelAfter(limit);
        process.StandardInput.Close();
        process.ErrorDataReceived += (_, _) => { };
        process.BeginErrorReadLine();
        try
        {
            var output = process.StandardOutput.ReadToEndAsync(timer.Token);
            process.WaitForExitAsync(timer.Token).GetAwaiter().GetResult();
            return process.ExitCode == 0 ? output.GetAwaiter().GetResult() : null;
        }
        catch (OperationCanceledException)
        {
            process.Kill();
            stop.ThrowIfCancellationRequested();
            return null;
        }
    }
}
