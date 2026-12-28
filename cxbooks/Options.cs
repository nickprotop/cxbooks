using System.Text.Json;
using System.Text.Json.Serialization;
using Cxbooks.Library;

namespace Cxbooks;

/// <summary>Which book a search shows first.</summary>
public enum ResultOrder { MostPages, ShareOfBook }

/// <summary>What the user chose in the Options dialog.</summary>
/// <param name="Folders">The folders to read.</param>
/// <param name="Order">Which book comes first.</param>
/// <param name="ShowScans">Whether the library wall shows the books without text.</param>
/// <param name="Readers">How many files are read at the same time.</param>
/// <param name="WholeWord">Whether a search means the whole word or its beginning.</param>
/// <param name="Off">The folders a search skips.</param>
/// <param name="OffKinds">The kinds of file that are not read, by the names of their readers.</param>
public sealed record Options(string[] Folders, ResultOrder Order = ResultOrder.MostPages, bool ShowScans = true,
    int Readers = Options.DefaultReaders, bool WholeWord = false, string[]? Off = null, string[]? OffKinds = null)
{
    public const int DefaultReaders = 6;
    public const int MaxReaders = 8;
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    /// <summary>The folders a search skips; never null.</summary>
    [JsonIgnore]
    public string[] OffFolders => Off ?? [];

    /// <summary>Whether files of this kind are read.</summary>
    public bool Reads(string kind) => OffKinds?.Contains(kind) != true;

    /// <summary>Whether a search looks in this book.</summary>
    public bool Searches(Book book) => !OffFolders.Any(folder => IsUnder(book.Path, folder));

    /// <summary>Whether two sets of choices are the same; the lists are compared by what is in them.</summary>
    public bool SameAs(Options other) => ToJson() == other.ToJson();

    /// <summary>Whether a path is a folder or somewhere inside it.</summary>
    public static bool IsUnder(string path, string folder)
    {
        folder = Path.TrimEndingDirectorySeparator(folder);
        return path == folder || path.StartsWith(folder + Path.DirectorySeparatorChar, StringComparison.Ordinal);
    }

    /// <summary>Reads the saved choices; without any, or when the file is damaged, starts with no folders.</summary>
    public static Options Load(string file)
    {
        try
        {
            if (File.Exists(file) && JsonSerializer.Deserialize<Options>(File.ReadAllText(file)) is { Folders: not null } saved)
                return saved with { Readers = Math.Clamp(saved.Readers, 1, MaxReaders) };
        }
        catch (JsonException) { }
        return new Options([]);
    }

    public void Save(string file)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, ToJson());
    }

    private string ToJson() => JsonSerializer.Serialize(this with { Off = OffFolders, OffKinds = [.. (OffKinds ?? []).Order(StringComparer.Ordinal)] }, Json);
}
