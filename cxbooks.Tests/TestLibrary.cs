using Cxbooks.Library;
using Cxbooks.Reading;

namespace Cxbooks.Tests;

/// <summary>Reads "PDFs" that are plain text files, a form feed between the pages.</summary>
internal sealed class TextReaderStub : IBookReader
{
    public int Reads;
    /// <summary>When set, every book after this many waits until the reading is stopped.</summary>
    public int? HoldAfter;

    public string Name => "Test";

    public IReadOnlyList<string> Extensions => [".pdf"];

    public BookContent? Read(string path, CancellationToken stop)
    {
        int number = Interlocked.Increment(ref Reads);
        if (number > HoldAfter)
        {
            stop.WaitHandle.WaitOne();
            stop.ThrowIfCancellationRequested();
        }
        var text = File.ReadAllText(path);
        return text == "broken" ? null : BookContent.OfText(text.Split('\f'));
    }
}

/// <summary>A folder with invented books, and a library that reads them.</summary>
internal sealed class TestLibrary : IDisposable
{
    /// <summary>A page in words that no test looks for.</summary>
    public static readonly string Filler = string.Concat(Enumerable.Repeat("plain words that fill the page again and again ", 45));

    public string Folder { get; } = Directory.CreateTempSubdirectory("cxbooks-test-").FullName;
    public TextReaderStub Reader { get; } = new();
    public LibraryStore Library { get; private set; }

    public string Novels => Path.Combine(Folder, "books", "Novels");
    public string Medicine => Path.Combine(Folder, "books", "Medicine");
    public string Data => Path.Combine(Folder, "data");

    public TestLibrary()
    {
        Directory.CreateDirectory(Novels);
        Directory.CreateDirectory(Medicine);
        Library = new LibraryStore(Data, Reader);
    }

    public string Add(string folder, string name, params string[] pages)
    {
        var path = Path.Combine(folder, name + ".pdf");
        File.WriteAllText(path, string.Join('\f', pages));
        return path;
    }

    public void AddSea()
    {
        Add(Novels, "Venezis - The Sea", Filler, "Η θάλασσα ήταν ήσυχη.", "Κοντά στις ΘΑΛΑΣΣΕΣ του νότου.", "Τίποτα εδώ.");
        Add(Medicine, "Harrison - Medicine", Filler, "The inﬂuenza virus", "influenzal symptoms", "MS and more", "arms and legs");
    }

    public async Task<LibraryStore> ReadAsync(params string[] folders)
    {
        Library.Start(new Options(folders.Length > 0 ? folders : [Novels, Medicine], Readers: 2));
        await Library.Completion.WaitAsync(TimeSpan.FromSeconds(30));
        Assert.Null(Library.Error);
        return Library;
    }

    /// <summary>Closes the library and opens it again, like the next start of the program.</summary>
    public void Reopen()
    {
        Library.Dispose();
        Library = new LibraryStore(Data, Reader);
    }

    public void Dispose()
    {
        Library.Dispose();
        // A closed index can stay mapped until it is collected.
        try { Directory.Delete(Folder, recursive: true); } catch (IOException) { }
    }
}
