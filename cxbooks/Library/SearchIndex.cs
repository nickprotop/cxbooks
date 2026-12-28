using System.Diagnostics;
using Rowles.LeanCorpus.Analysis.Analysers;
using Rowles.LeanCorpus.Document;
using Rowles.LeanCorpus.Document.Fields;
using Rowles.LeanCorpus.Index.Indexer;
using Rowles.LeanCorpus.Search;
using Rowles.LeanCorpus.Search.Queries;
using Rowles.LeanCorpus.Search.Searcher;
using Rowles.LeanCorpus.Store;

namespace Cxbooks.Library;

/// <summary>Where a page is: the place of its book in the list of books, and its number from zero.</summary>
public readonly record struct PageKey(int Book, int Page);

/// <summary>Writes the pages into the LeanCorpus index, one document for each page.</summary>
public sealed class IndexBuilder : IDisposable
{
    private const double RamBufferMegabytes = 128;
    internal const string TextField = "text";
    internal const string KeyField = "at";
    private readonly MMapDirectory _directory;
    private readonly IndexWriter _writer;

    public IndexBuilder(string folder)
    {
        Directory.CreateDirectory(folder);
        _directory = new MMapDirectory(folder);
        // No stop words: "he" is a word of the text, and the analyser only knows the English ones.
        _writer = new IndexWriter(_directory, new IndexWriterConfig { RamBufferSizeMB = RamBufferMegabytes, DefaultAnalyser = new StandardAnalyser(stopWords: []) });
    }

    public void Add(int book, string[] pages)
    {
        for (int page = 0; page < pages.Length; page++)
        {
            if (string.IsNullOrWhiteSpace(pages[page])) continue;
            var document = new LeanDocument();
            document.Add(new TextField(TextField, BookText.Fold(pages[page]), stored: false));
            document.Add(new StoredField(KeyField, $"{book} {page}"));
            _writer.AddDocument(document);
        }
    }

    public void Commit() => _writer.Commit();

    public void Dispose()
    {
        _writer.Dispose();
        _directory.Dispose();
    }
}

/// <summary>One commit of the index, open for searching.</summary>
public sealed class SearchIndex
{
    private readonly IndexSearcher _searcher;
    private readonly PageKey[] _keys;

    private SearchIndex(IndexSearcher searcher, PageKey[] keys) => (_searcher, _keys) = (searcher, keys);

    /// <summary>
    /// Opens the last commit. An index replaced by a newer one is left to the garbage collector, because a
    /// search may still be using it.
    /// </summary>
    public static SearchIndex Open(string folder)
    {
        var searcher = new IndexSearcher(new MMapDirectory(folder));
        var only = new HashSet<string> { IndexBuilder.KeyField };
        var keys = new PageKey[searcher.Stats.TotalDocCount];
        for (int i = 0; i < keys.Length; i++)
        {
            var value = searcher.GetStoredFields(i, only)[IndexBuilder.KeyField][0].AsSpan();
            int space = value.IndexOf(' ');
            keys[i] = new PageKey(int.Parse(value[..space]), int.Parse(value[(space + 1)..]));
        }
        return new SearchIndex(searcher, keys);
    }

    /// <summary>How many books the index knows: one more than the highest place it holds.</summary>
    public int BookCount => _keys.Length == 0 ? 0 : _keys.Max(k => k.Book) + 1;

    /// <summary>Searches for the pages that have every word of the query.</summary>
    public Found? Search(string query, Book[] books, Options options, Func<Book, bool> visible)
    {
        var words = BookText.QueryWords(query);
        if (words.Length == 0) return null;
        var time = Stopwatch.StartNew();

        Query One(string word) => options.WholeWord ? new TermQuery(IndexBuilder.TextField, word) : new PrefixQuery(IndexBuilder.TextField, word);
        Query lookFor;
        if (words.Length == 1)
        {
            lookFor = One(words[0]);
        }
        else
        {
            var all = new BooleanQuery.Builder();
            foreach (var word in words) all.Add(One(word), Occur.Must);
            lookFor = all.Build();
        }

        var hits = _searcher.Search(lookFor, Math.Max(1, _keys.Length)).ScoreDocs
            .Select(doc => _keys[doc.DocId])
            .GroupBy(key => key.Book)
            .Where(group => group.Key < books.Length && visible(books[group.Key]) && options.Searches(books[group.Key]))
            .Select(group => new Hit(books[group.Key], [.. group.Select(key => key.Page).Order()]))
            .OrderByDescending(hit => options.Order == ResultOrder.MostPages ? hit.Pages.Length : (double)hit.Pages.Length / Math.Max(1, hit.Book.Pages))
            .ThenByDescending(hit => hit.Pages.Length)
            .ToArray();
        return new Found(query, hits, hits.Sum(hit => hit.Pages.Length), time.Elapsed.TotalMilliseconds);
    }
}
