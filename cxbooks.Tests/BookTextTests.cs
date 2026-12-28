using Cxbooks.Library;

namespace Cxbooks.Tests;

public class BookTextTests
{
    [Theory]
    [InlineData("θάλασσας", "θαλασσασ")]
    [InlineData("ΘΑΛΑΣΣΑΣ", "θαλασσασ")]
    [InlineData("Ὀδυσσεύς", "οδυσσευσ")]
    [InlineData("inﬂuenza", "influenza")]
    [InlineData("Café", "cafe")]
    public void Words_that_a_reader_calls_equal_are_equal(string written, string folded) => Assert.Equal(folded, BookText.Fold(written));

    [Fact]
    public void A_matcher_finds_the_beginning_or_the_whole_word_and_never_the_middle()
    {
        Assert.Matches(BookText.Matcher("ms", wholeWord: false)!, "msec");
        Assert.DoesNotMatch(BookText.Matcher("ms", wholeWord: true)!, "msec");
        Assert.DoesNotMatch(BookText.Matcher("ms", wholeWord: false)!, "arms");
        Assert.Null(BookText.Matcher(" (. ", wholeWord: false));
    }

    [Fact]
    public void A_capital_after_a_full_stop_is_no_name()
    {
        var words = BookText.Words("He saw Sonia, and Peter. Then he left. MS").ToArray();
        Assert.Equal(["Sonia", "Peter"], words.Where(word => word.LooksLikeName).Select(word => word.Text));
    }

    [Fact]
    public void The_line_on_top_of_every_page_is_taken_away()
    {
        var pages = Enumerable.Range(1, 20).Select(page => $"The Great Book {page}\nLine {(char)('a' + page)} of the story\nThe end of {(char)('a' + page)}").ToArray();
        var clean = BookText.WithoutRunningLines(pages);
        Assert.All(clean, page => Assert.DoesNotContain("Great Book", page));
        Assert.All(clean, page => Assert.Contains("of the story", page));
    }

    [Theory]
    [InlineData("/x/ΒΕΝΕΖΗΣ ΗΛΙΑΣ - Αιολική Γη.pdf", "ΒΕΝΕΖΗΣ ΗΛΙΑΣ", "Αιολική Γη")]
    [InlineData("/x/Brown, Dan  -  Hackers_part - 2.pdf", "Brown, Dan", "Hackers part - 2")]
    [InlineData("/x/Epilepsy.pdf", "", "Epilepsy")]
    public void The_file_name_gives_the_author_and_the_title(string path, string author, string title) => Assert.Equal((author, title), LibraryStore.NameOf(path));

    [Fact]
    public void The_noise_of_old_greek_fonts_is_recognised()
    {
        Assert.True(BookText.IsGarbled("ûùèîô"));
        Assert.False(BookText.IsGarbled("θάλασσα"));
        Assert.False(BookText.IsGarbled("Ménière"));
    }
}
