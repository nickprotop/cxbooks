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
        var xray = XRay.Of("book", pages);

        Assert.True(xray.IsStory);
        Assert.Equal(["Λούζιν", "Σόνια"], xray.People.Select(person => person.Name).Order());
        var sonia = xray.People.Single(person => person.Name == "Σόνια");
        Assert.Equal(30, sonia.Total);
        Assert.All(sonia.OnPage[15..], times => Assert.Equal(0, times));
    }

    /// <summary>A textbook of three chapters. Every page has words of its own and "patients".</summary>
    private static string[] Textbook() => [.. Enumerable.Range(0, 60).Select(page =>
    {
        var chapter = page < 20 ? "kidney kidney kidney dialysis dialysis" : page < 40 ? "epilepsy epilepsy epilepsy seizure seizure" : "thyroid thyroid thyroid goitre goitre";
        var migraine = page is 25 or 31 or 36 or 55 ? "migraine" : "";
        return $"top\npatients with {chapter} {migraine} and other patients of page{(char)('a' + page % 26)}\nbottom";
    })];

    [Fact]
    public void The_subjects_of_a_textbook_are_its_chapters_in_their_order()
    {
        var xray = XRay.Of("book", Textbook());
        Assert.False(xray.IsStory);
        Assert.Equal(["kidney", "epilepsy", "thyroid"], xray.Subjects.Select(subject => subject.Name));
        Assert.Equal(60, xray.Subjects[1].OnPage[20..40].Sum());
        Assert.Equal(60, xray.Subjects[1].Total);
    }

    [Fact]
    public void What_goes_with_a_word_is_on_its_pages_and_not_everywhere()
    {
        var pages = Textbook();
        var xray = XRay.Of("book", pages);
        var going = xray.GoingWith([.. pages.Select(page => page.Contains("epilepsy") ? 3 : 0)], form => form == "epilepsy");
        Assert.Equal(["seizure", "migraine"], going.Select(strand => strand.Name));
        Assert.Empty(xray.GoingWith(new int[60], _ => false));
        Assert.Empty(xray.GoingWith([.. Enumerable.Repeat(1, 60)], _ => false));
    }

    [Fact]
    public void A_short_name_goes_with_another_in_a_story()
    {
        var pages = Enumerable.Range(0, 40).Select(page =>
            $"top\nand then {(page < 12 ? "Mina said to Dracula that she knew him, and Mina left" : "he said to her that she was late")} {new string((char)('a' + page % 26), 6)}\nbottom").ToArray();
        var xray = XRay.Of("book", pages);
        Assert.True(xray.IsStory);
        Assert.Contains("Mina", xray.GoingWith([.. pages.Select(page => page.Contains("Dracula") ? 1 : 0)], form => form == "dracula").Select(strand => strand.Name));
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
