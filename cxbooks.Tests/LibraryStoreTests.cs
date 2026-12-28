using Cxbooks.Library;

namespace Cxbooks.Tests;

public class LibraryStoreTests
{
    private static readonly Options Plain = new([]);

    [Fact]
    public async Task A_search_finds_the_pages_whatever_the_accents_and_joined_letters()
    {
        using var test = new TestLibrary();
        test.AddSea();
        var library = await test.ReadAsync();

        var sea = library.Search("θάλασσ", Plain)!;
        Assert.Equal("The Sea", Assert.Single(sea.Hits).Book.Title);
        Assert.Equal([1, 2], sea.Hits[0].Pages);
        Assert.Equal([1, 2], Assert.Single(library.Search("influenza", Plain)!.Hits).Pages);
        Assert.Empty(library.Search("nowhere", Plain)!.Hits);
        Assert.Null(library.Search(" ?! ", Plain));
    }

    [Fact]
    public async Task Whole_words_and_several_words()
    {
        using var test = new TestLibrary();
        test.AddSea();
        var library = await test.ReadAsync();

        Assert.Equal([1], library.Search("influenza", Plain with { WholeWord = true })!.Hits[0].Pages);
        Assert.Equal([3], library.Search("ms more", Plain)!.Hits[0].Pages);
        Assert.Empty(library.Search("ms virus", Plain)!.Hits);
    }

    [Fact]
    public async Task A_folder_that_is_off_or_removed_is_not_searched()
    {
        using var test = new TestLibrary();
        test.AddSea();
        var library = await test.ReadAsync();
        Assert.Empty(library.Search("influenza", Plain with { Off = [test.Medicine] })!.Hits);

        await library.RestartAsync(new Options([test.Novels]));
        await library.Completion;
        Assert.Empty(library.Search("influenza", Plain)!.Hits);
        Assert.Single(library.Books);
        Assert.Single(library.Search("θάλασσα", Plain)!.Hits);
    }

    [Fact]
    public async Task The_order_can_prefer_the_book_that_is_most_about_the_word()
    {
        using var test = new TestLibrary();
        test.Add(test.Medicine, "Large", [TestLibrary.Filler, .. Enumerable.Repeat("epilepsy", 3), .. Enumerable.Repeat("other", 20)]);
        test.Add(test.Medicine, "Small", TestLibrary.Filler, "epilepsy", "epilepsy");
        var library = await test.ReadAsync();
        Assert.Equal("Large", library.Search("epilepsy", Plain)!.Hits[0].Book.Title);
        Assert.Equal("Small", library.Search("epilepsy", Plain with { Order = ResultOrder.ShareOfBook })!.Hits[0].Book.Title);
    }

    [Fact]
    public async Task Scans_and_broken_files_are_counted_and_not_read_again()
    {
        using var test = new TestLibrary();
        test.AddSea();
        test.Add(test.Novels, "Scan", "", "");
        test.Add(test.Novels, "Broken", "broken");
        var library = await test.ReadAsync();
        Assert.Equal(BookState.Scan, library.Books.Single(book => book.Title == "Scan").State);
        Assert.Equal(BookState.Failed, library.Books.Single(book => book.Title == "Broken").State);

        test.Reopen();
        library = await test.ReadAsync();
        Assert.Equal(4, test.Reader.Reads);
        Assert.Equal(4, library.Books.Length);
        Assert.Single(library.Search("θάλασσα", Plain)!.Hits);
    }

    [Fact]
    public async Task Stopped_in_the_middle_it_continues_and_finds_every_book_once()
    {
        using var test = new TestLibrary();
        for (int i = 0; i < 12; i++) test.Add(test.Novels, $"Book {i}", TestLibrary.Filler, $"special{(char)('a' + i)} common");
        test.Reader.HoldAfter = 5;
        test.Library.Start(new Options([test.Novels], Readers: 2));
        for (int i = 0; i < 200 && test.Library.Books.Length < 5; i++) await Task.Delay(25);
        Assert.Equal(5, test.Library.Books.Length);

        test.Reader.HoldAfter = null;
        test.Reopen();
        var library = await test.ReadAsync(test.Novels);
        var all = library.Search("common", Plain)!;
        Assert.Equal(12, all.Hits.Length);
        Assert.Equal(12, all.TotalPages);
        for (int i = 0; i < 12; i++) Assert.Equal($"Book {i}", Assert.Single(library.Search($"special{(char)('a' + i)}", Plain)!.Hits).Book.Title);
    }

    [Fact]
    public async Task When_a_run_ended_in_the_middle_of_a_commit_the_index_is_made_again_from_the_saved_text()
    {
        using var test = new TestLibrary();
        test.AddSea();
        await test.ReadAsync();
        test.Reopen();
        File.WriteAllText(Path.Combine(test.Data, "committing"), "");
        var library = await test.ReadAsync();
        Assert.Equal(2, test.Reader.Reads);
        Assert.Equal([1, 2], Assert.Single(library.Search("θάλασσ", Plain)!.Hits).Pages);
        Assert.Equal(2, library.Books.Length);
    }

    [Fact]
    public async Task A_new_book_is_found_the_next_time()
    {
        using var test = new TestLibrary();
        test.AddSea();
        await test.ReadAsync();
        test.Add(test.Novels, "New", TestLibrary.Filler, "lighthouse");
        test.Reopen();
        var library = await test.ReadAsync();
        Assert.Equal("New", Assert.Single(library.Search("lighthouse", Plain)!.Hits).Book.Title);
        Assert.Equal(3, test.Reader.Reads);
    }
}
