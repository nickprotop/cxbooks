namespace Cxbooks.Tests;

public class OptionsTests
{
    [Fact]
    public void Options_survive_saving_and_a_damaged_file_starts_again()
    {
        var file = Path.Combine(Directory.CreateTempSubdirectory("cxbooks-test-").FullName, "deep", "options.json");
        var options = new Options(["/books/a"], ResultOrder.ShareOfBook, false, 3, true, ["/books/a"], ["Word"]);
        options.Save(file);
        Assert.True(options.SameAs(Options.Load(file)));
        File.WriteAllText(file, "{ \"Folders\": [");
        Assert.Empty(Options.Load(file).Folders);
        Assert.Empty(Options.Load(file + ".missing").Folders);
    }

    [Theory]
    [InlineData("/books/Medical/x.pdf", "/books/Medical", true)]
    [InlineData("/books/Medical", "/books/Medical/", true)]
    [InlineData("/books/Medical old/x.pdf", "/books/Medical", false)]
    public void A_folder_has_only_what_is_inside_it(string path, string folder, bool inside) => Assert.Equal(inside, Options.IsUnder(path, folder));

    [Fact]
    public void The_command_line()
    {
        var line = CommandLine.Parse(["status", "epilepticus", "--headless", "--size", "90x30"]);
        Assert.Equal(("status epilepticus", true, 90, 30, null), (line.Query, line.Headless, line.Width, line.Height, line.Error));
        Assert.NotNull(CommandLine.Parse(["--size", "big"]).Error);
        Assert.NotNull(CommandLine.Parse(["--data"]).Error);
        Assert.NotNull(CommandLine.Parse(["--what"]).Error);
        Assert.True(CommandLine.Parse(["-h"]).Help);
    }
}
