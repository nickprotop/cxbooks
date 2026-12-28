namespace Cxbooks;

/// <summary>What the program was started with.</summary>
public sealed record CommandLine(string Query, string? DataFolder, bool Headless, int Width, int Height, bool Help, string? Error)
{
    private const int DefaultWidth = 152, DefaultHeight = 48;

    public const string Usage = """
        cxbooks: search your books and documents from the terminal

        cxbooks [words]           start, and search for these words
          --data <folder>         keep the library in another folder
          --headless              run without a terminal, for tests and pictures
          --size <W>x<H>          the size when it runs without a terminal
          --help                  this text
        """;

    public static CommandLine Parse(string[] args)
    {
        var words = new List<string>();
        var line = new CommandLine("", null, false, DefaultWidth, DefaultHeight, false, null);
        for (int i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--help" or "-h": return line with { Help = true };
                case "--headless": line = line with { Headless = true }; break;
                case "--data" when i + 1 < args.Length: line = line with { DataFolder = Path.GetFullPath(args[++i]) }; break;
                case "--size" when i + 1 < args.Length:
                    var parts = args[++i].Split('x');
                    if (parts.Length != 2 || !int.TryParse(parts[0], out int width) || !int.TryParse(parts[1], out int height) || width < 1 || height < 1)
                        return line with { Error = $"'{args[i]}' is not a size like 120x40" };
                    line = line with { Width = width, Height = height };
                    break;
                case ['-', '-', ..]: return line with { Error = $"unknown option or missing value: {args[i]}" };
                default: words.Add(args[i]); break;
            }
        }
        return line with { Query = string.Join(' ', words) };
    }
}
