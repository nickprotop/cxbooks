using Cxbooks.Insight;
using Cxbooks.UI;

namespace Cxbooks.Tests;

public class InsightTests
{
    [Theory]
    [InlineData("Σόνια", "Σόνιας")]
    [InlineData("Πορφύρης", "Πορφύρη")]
    [InlineData("Ραζουμίχιν", "ραζουμίχιν")]
    public void The_cases_of_a_greek_name_are_one_name(string one, string other) =>
        Assert.Equal(XRay.RootOf(Library.BookText.Fold(one)), XRay.RootOf(Library.BookText.Fold(other)));

    [Fact]
    public void An_xray_finds_the_people_of_a_story_and_their_pages()
    {
        var pages = Enumerable.Range(0, 30).Select(page =>
            (page < 15 ? "και τότε η Σόνια είπε στη μητέρα της Σόνιας πως θα φύγει. " : "και τότε ο Λούζιν είπε κάτι και έφυγε. ") + new string((char)('α' + page % 17), 3 + page)).ToArray();
        var xray = XRay.Of("book", pages, []);

        Assert.True(xray.IsStory);
        Assert.Equal(["Λούζιν", "Σόνια"], xray.People.Select(person => person.Name).Order());
        var sonia = xray.People.Single(person => person.Name == "Σόνια");
        Assert.Equal(30, sonia.Total);
        Assert.All(sonia.OnPage[15..], times => Assert.Equal(0, times));
    }

    [Fact]
    public void An_xray_of_a_textbook_shows_the_subjects_it_was_given()
    {
        var pages = Enumerable.Range(0, 20).Select(page => page == 7 ? "Seizures. The seizure stops." : "Common text about nothing.").ToArray();
        var xray = XRay.Of("book", pages, ["seizure"]);
        Assert.False(xray.IsStory);
        Assert.Equal(2, Assert.Single(xray.Subjects).OnPage[7]);
        Assert.Equal(2, xray.Subjects[0].Total);
    }

    [Fact]
    public void Books_about_the_same_thing_are_close_on_the_map()
    {
        string[][] subjects = [["epilepsy", "seizure", "cortex", "spikes", "electrode"], ["pirates", "island", "treasure", "schooner", "captain"], ["butter", "flour", "sugar", "kitchen", "baking"]];
        var random = new Random(1);
        var books = Enumerable.Range(0, 36).Select(book => BookTerms.Of([string.Join(' ', Enumerable.Range(0, 300)
            .Select(_ => subjects[book % 3][random.Next(5)]).Append(string.Concat(Enumerable.Repeat("everybody ", 9))))])).ToArray();
        var ids = Enumerable.Range(0, books.Length).Select(book => $"{book}").ToArray();
        var map = BookMap.From(ids, books);

        Assert.All(map.Points, point => Assert.All(point.Closest, close => Assert.Equal(int.Parse(point.Id) % 3, int.Parse(close) % 3)));
        Assert.All(map.Points, point => Assert.InRange(point.X, 0, 1));
        Assert.All(map.Points, point => Assert.DoesNotContain("everybody", point.Words));
        double Far(int a, int b) => Math.Sqrt(Math.Pow(map.Points[a].X - map.Points[b].X, 2) + Math.Pow(map.Points[a].Y - map.Points[b].Y, 2));
        var pairs = from a in Enumerable.Range(0, 36) from b in Enumerable.Range(0, a) select (same: a % 3 == b % 3, far: Far(a, b));
        Assert.True(pairs.Where(p => p.same).Average(p => p.far) * 2 < pairs.Where(p => !p.same).Average(p => p.far));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(3)]
    [InlineData(5)]
    public void A_map_of_very_few_books_works(int count)
    {
        var terms = Enumerable.Range(0, count).Select(_ => BookTerms.Of(["treasure treasure treasure island island island"])).ToArray();
        var map = BookMap.From([.. Enumerable.Range(0, count).Select(i => $"{i}")], terms);
        Assert.Equal(count, map.Points.Length);
        Assert.All(map.Points, point => Assert.True(double.IsFinite(point.X) && double.IsFinite(point.Y)));
    }

    [Fact]
    public void A_word_in_capitals_is_shown_with_the_right_final_sigma() =>
        Assert.Equal("βασιλιάς", Assert.Single(BookTerms.Of(["ΒΑΣΙΛΙΆΣ ΒΑΣΙΛΙΆΣ ΒΑΣΙΛΙΆΣ"])).Form);

    [Fact]
    public void Terms_survive_saving()
    {
        var terms = BookTerms.Of(["Treasure treasure treasure, said Silver to Silver and Silver"]);
        var file = Path.GetTempFileName();
        BookTerms.Save(file, terms);
        Assert.Equal(terms, BookTerms.Load(file));
        Assert.True(terms.Single(term => term.Stem == "silver").IsName);
        File.Delete(file);
    }

    [Fact]
    public void A_book_opens_where_the_word_is_densest()
    {
        Assert.Equal(2, Session.Densest([3, 40, 200, 201, 203, 400]));
        // Ten pages in a row at the start, and a hundred in the middle: both are full, the hundred are the chapter.
        int[] pages = [.. Enumerable.Range(0, 10), .. Enumerable.Range(300, 100)];
        Assert.Equal(300, pages[Session.Densest(pages)]);
        Assert.Equal(0, Session.Densest([]));
    }
}
