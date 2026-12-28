using System.IO.Compression;
using System.Text;
using Cxbooks.Library;
using Cxbooks.Reading;

namespace Cxbooks.Tests;

public sealed class ReadingTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("cxbooks-test-").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private string Write(string name, byte[] bytes)
    {
        var path = Path.Combine(_folder, name);
        File.WriteAllBytes(path, bytes);
        return path;
    }

    private string Zip(string name, params (string Name, string Text)[] files)
    {
        using var memory = new MemoryStream();
        using (var zip = new ZipArchive(memory, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var file in files)
            {
                using var writer = new StreamWriter(zip.CreateEntry(file.Name).Open());
                writer.Write(file.Text);
            }
        }
        return Write(name, memory.ToArray());
    }

    private string Epub() => Zip("odd name.epub",
        ("META-INF/container.xml", "<container xmlns='urn:oasis:names:tc:opendocument:xmlns:container'><rootfiles><rootfile full-path='OPS/book.opf'/></rootfiles></container>"),
        ("OPS/book.opf", """
            <package xmlns="http://www.idpf.org/2007/opf"><metadata xmlns:dc="http://purl.org/dc/elements/1.1/"><dc:title>Το Νησί</dc:title><dc:creator>A. Writer</dc:creator><meta name="cover" content="pic"/></metadata>
            <manifest><item id="two" href="text/second%20part.xhtml"/><item id="one" href="text/../one.xhtml"/><item id="pic" href="cover.png"/></manifest>
            <spine><itemref idref="one"/><itemref idref="two"/></spine></package>
            """),
        ("OPS/one.xhtml", "<html><head><title>x</title><style>p{}</style></head><body><h1>First</h1><p>The light&shy;house &amp; the sea.</p></body></html>"),
        ("OPS/text/second part.xhtml", "<html><body><p>Second<br/>part</p></body></html>"),
        ("OPS/cover.png", "picture"));

    [Fact]
    public void An_epub_is_read_in_its_own_order_with_its_own_title()
    {
        var book = new EpubReader().Read(Epub(), default)!;
        Assert.Equal(("Το Νησί", "A. Writer", true), (book.Title, book.Author, book.HasText));
        Assert.Equal("First\nThe light\u00ADhouse & the sea.\nSecond\npart", Assert.Single(book.Pages));
        var cover = Path.Combine(_folder, "cover");
        new EpubReader().SaveCover(Epub(), cover, default);
        Assert.Equal("picture", File.ReadAllText(cover));
    }

    [Fact]
    public void A_word_document_gives_its_paragraphs()
    {
        var path = Zip("a.docx", ("word/document.xml", "<w:document xmlns:w='http://schemas.openxmlformats.org/wordprocessingml/2006/main'><w:body><w:p><w:r><w:t>Hello </w:t></w:r><w:r><w:t>world</w:t><w:tab/><w:t>again</w:t></w:r></w:p><w:p><w:r><w:t>Γεια</w:t></w:r></w:p></w:body></w:document>"));
        Assert.Equal("Hello world again\nΓεια", Assert.Single(new WordReader().Read(path, default)!.Pages));
    }

    [Fact]
    public void A_web_page_gives_its_text_without_scripts()
    {
        var path = Write("a.html", Encoding.UTF8.GetBytes("<html><head><meta charset='utf-8'><title> My\n page </title></head><body><script>var hidden;</script><div>One <b>bold</b> word</div><p>Δύο</p></body></html>"));
        var page = new HtmlReader().Read(path, default)!;
        Assert.Equal("My page", page.Title);
        Assert.Equal("One bold word\nΔύο", Assert.Single(page.Pages));
    }

    [Theory]
    [InlineData(65001, "Η θάλασσα")]
    [InlineData(1200, "Η θάλασσα")]
    [InlineData(1253, "Η θάλασσα ήταν ήσυχη")]
    [InlineData(1252, "The café in Zürich")]
    public void Text_is_read_in_the_encoding_it_was_written_in(int codePage, string text)
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        var encoding = Encoding.GetEncoding(codePage);
        Assert.Equal(text, TextFileReader.Decode([.. encoding.GetPreamble(), .. encoding.GetBytes(text)]));
    }

    [Fact]
    public void Broken_files_and_binaries_are_not_read()
    {
        var noise = Write("noise", [1, 0, 2, 0, 255, 254]);
        Assert.Null(new TextFileReader().Read(noise, default));
        Assert.Null(new EpubReader().Read(noise, default));
        Assert.Null(new WordReader().Read(noise, default));
        Assert.Null(new EpubReader().Read(Zip("empty.epub"), default));
    }

    [Fact]
    public void Long_text_becomes_pages_and_no_word_is_lost()
    {
        var words = Enumerable.Range(0, 5000).Select(i => $"w{i}").ToArray();
        var pages = Paging.Paginate([string.Join(' ', words[..3000]), .. words[3000..]]);
        Assert.All(pages, page => Assert.InRange(page.Length, 1, Paging.PageLength));
        Assert.Equal(words, pages.SelectMany(page => page.Split([' ', '\n'], StringSplitOptions.RemoveEmptyEntries)));
    }

    [Fact]
    public async Task A_folder_with_every_kind_is_searched_together()
    {
        Epub();
        Write("notes.md", Encoding.UTF8.GetBytes("# Notes\nA lighthouse here"));
        Write("page.HTM", Encoding.UTF8.GetBytes("<p>lighthouse</p>"));
        Write("program.exe", Encoding.UTF8.GetBytes("lighthouse"));
        using var library = new LibraryStore(Path.Combine(_folder, "data"), new EpubReader(), new HtmlReader(), new TextFileReader());
        library.Start(new Options([_folder]));
        await library.Completion;
        Assert.Null(library.Error);
        Assert.Equal(["Notes", "page", "Το Νησί"], library.Search("light", new Options([]))!.Hits.Select(hit => hit.Book.Title == "notes" ? "Notes" : hit.Book.Title).Order(StringComparer.Ordinal));
        Assert.Equal(3, library.Search("lighthouse", new Options([]))!.Hits.Length);

        await library.RestartAsync(new Options([_folder], OffKinds: ["Web pages"]));
        await library.Completion;
        Assert.Equal(2, library.Search("lighthouse", new Options([]))!.Hits.Length);
        Assert.DoesNotContain(library.Books, book => book.Title == "page");
    }
}
