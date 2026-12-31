using DataLayer;
using Dinah.Core;
using LibationFileManager;
using Lucene.Net.Analysis.Standard;
using Lucene.Net.Documents;
using Lucene.Net.Index;
using Lucene.Net.Search;
using Lucene.Net.Store;
using System;
using System.Collections.Generic;
using System.Linq;

namespace LibationSearchEngine;

public class SearchEngine
{
	public const Lucene.Net.Util.Version Version = Lucene.Net.Util.Version.LUCENE_30;

	public const string _ID_ = "_ID_";
	public const string TAGS = "tags";
	public const string TITLE = "title";
	// special field for each book which includes all major parts of the book's metadata. enables non-targetting searching
	public const string ALL = "all";

	#region index rules

	private static bool isAuthorNarrated(Book book)
	{
		var authors = book.Authors.Select(a => a.Name).ToArray();
		var narrators = book.Narrators.Select(a => a.Name).ToArray();
		return authors.Intersect(narrators).Any();
	}

	/// <summary>
	/// True when <c>&lt;title short&gt;</c> cuts the title itself rather than merely dropping Audible's subtitle
	/// field. Audible ships plenty of titles with a colon in them, and those are the ones where shortening loses
	/// something the user may need: "Omnibus: Volume One" and "Omnibus: Volume Two" both shorten to "Omnibus".
	/// </summary>
	private static bool titleIsShortened(Book book)
		=> LibationFileManager.Templates.Templates.GetTitleShort(book.Title) != book.Title;

	// use these common fields in the "all" default search field
	public static IndexRuleCollection FieldIndexRules { get; } = new IndexRuleCollection
		{
			{ FieldType.ID, lb => lb.Book.AudibleProductId.ToLowerInvariant(), nameof(Book.AudibleProductId), "ProductId", "Id", "ASIN" },
			{ FieldType.Raw, lb => lb.Book.AudibleProductId, _ID_ },
			{ FieldType.String, lb => lb.Book.TitleWithSubtitle, "Title" },
			{ FieldType.String, lb => lb.Book.AuthorNames, "AuthorNames", "Author", "Authors" },
			{ FieldType.String, lb => lb.Book.NarratorNames, "NarratorNames", "Narrator", "Narrators" },
			{ FieldType.String, lb => lb.Book.Publisher, nameof(Book.Publisher) },
			{ FieldType.String, lb => lb.Book.SeriesNames(), "SeriesNames", "Series" },
			{ FieldType.String, lb => string.Join(", ", lb.Book.SeriesLink.Select(s => s.Series.AudibleSeriesId)), "SeriesId" },
			{ FieldType.String, lb => lb.Book.AllCategoryIds() is not { } categories ? null : string.Join(", ", categories), "CategoriesId", "CategoryId" },
			{ FieldType.String, lb => lb.Book.AllCategoryNames() is null ? null : string.Join(", ", lb.Book.AllCategoryNames()), "Category", "Categories", "CategoriesNames" },
			{ FieldType.String, lb => lb.Book.UserDefinedItem.Tags, TAGS.FirstCharToUpper() },
			{ FieldType.String, lb => lb.Book.Locale, "Locale", "Region" },
			{ FieldType.String, lb => lb.Account, "Account", "Email" },
			{ FieldType.String, lb => lb.Book.UserDefinedItem.LastDownloadedFormat?.CodecString, "Codec", "DownloadedCodec" },
			{ FieldType.Bool, lb => lb.Book.HasPdf.ToString(), "HasDownloads", "HasDownload", "Downloads" , "Download", "HasPDFs", "HasPDF" , "PDFs", "PDF" },
			{ FieldType.Bool, lb => (lb.Book.UserDefinedItem.Rating.OverallRating > 0f).ToString(), "IsRated", "Rated" },
			{ FieldType.Bool, lb => isAuthorNarrated(lb.Book).ToString(), "IsAuthorNarrated", "AuthorNarrated" },
			{ FieldType.Bool, lb => lb.Book.IsAbridged.ToString(), nameof(Book.IsAbridged), "Abridged" },
			{ FieldType.Bool, lb => lb.Book.IsSpatial.ToString(), nameof(Book.IsSpatial), "Spatial" },
			{ FieldType.Bool, lb => (lb.Book.UserDefinedItem.BookStatus == LiberatedStatus.Liberated).ToString(), "IsLiberated", "Liberated" },
			{ FieldType.Bool, lb => (lb.Book.UserDefinedItem.BookStatus == LiberatedStatus.Error).ToString(), "LiberatedError" },
			{ FieldType.Bool, lb => lb.Book.IsEpisodeChild().ToString(), "Podcast", "Podcasts", "IsPodcast", "Episode", "Episodes", "IsEpisode" },
			{ FieldType.Bool, lb => lb.AbsentFromLastScan.ToString(), "AbsentFromLastScan", "Absent" },
			{ FieldType.Bool, lb => (!string.IsNullOrWhiteSpace(lb.Book.SeriesNames())).ToString(), "IsInSeries", "InSeries" },
			{ FieldType.Bool, lb => (!string.IsNullOrWhiteSpace(lb.Book.Subtitle)).ToString(), "HasSubtitle", "HasSubtitles" },
			{ FieldType.Bool, lb => titleIsShortened(lb.Book).ToString(), "TitleHasColon", "ColonInTitle" },
			{ FieldType.Bool, lb => lb.Book.UserDefinedItem.IsFinished.ToString(), nameof(UserDefinedItem.IsFinished), "Finished" },
			{ FieldType.Bool, lb => lb.IsAudiblePlus.ToString(), nameof(LibraryBook.IsAudiblePlus), "AudiblePlus", "Plus" },
            // all numbers are padded to 8 char.s
            // This will allow a single method to auto-pad numbers. The method will match these as well as date: yyyymmdd
            { FieldType.Number, lb => lb.Book.LengthInMinutes.ToLuceneString(), nameof(Book.LengthInMinutes), "Length", "Minutes" },
			{ FieldType.Number, lb => (lb.Book.LengthInMinutes / 60).ToLuceneString(), "Hours" },
			{ FieldType.Number, lb => lb.Book.Rating.OverallRating.ToLuceneString(), "ProductRating", "Rating" },
			{ FieldType.Number, lb => lb.Book.UserDefinedItem.Rating.OverallRating.ToLuceneString(), "UserRating", "MyRating" },
			{ FieldType.Number, lb => lb.Book.DatePublished?.ToLuceneString() ?? "", nameof(Book.DatePublished) },
			{ FieldType.Number, lb => lb.Book.UserDefinedItem.LastDownloaded.ToLuceneString(), nameof(UserDefinedItem.LastDownloaded), "LastDownload" },
		{ FieldType.Number, lb => lb.Book.UserDefinedItem.LastDownloadedFormat?.BitRate.ToLuceneString(), "Bitrate", "DownloadedBitrate" },
		{ FieldType.Number, lb => lb.Book.UserDefinedItem.LastDownloadedFormat?.SampleRate.ToLuceneString(), "SampleRate", "DownloadedSampleRate" },
		{ FieldType.Number, lb => lb.DateAdded.ToLuceneString(), nameof(LibraryBook.DateAdded) }
	};
	#endregion

	#region create and update index
	private readonly RAMDirectory index = new();

	/// <summary>
	/// Indexes these books in memory. The database stays the only copy on disk, so there is nothing to lock, damage or
	/// fall out of step between runs.
	/// </summary>
	/// <remarks>
	/// One bad book must not cost the others their place. A missing book is worse than an unsearchable one, because a
	/// negated filter drops it from the grid entirely.
	/// </remarks>
	public SearchEngine(IEnumerable<LibraryBook> library)
	{
		// Each thread indexes its own part of the library. Threads sharing one writer would add the books in a different
		// order every time, and books that match a query equally well are listed in that order.
		var books = library.ToArray();
		var booksPerThread = int.Max(minBooksPerThread, books.Length / maxThreads + 1);
		if (books.Length <= booksPerThread)
		{
			indexBooks(index, books);
			return;
		}

		var parts = books
			.Chunk(booksPerThread)
			.AsParallel()
			.AsOrdered()
			.WithDegreeOfParallelism(maxThreads)
			.Select(chunk =>
			{
				var part = new RAMDirectory();
				indexBooks(part, chunk);
				return part;
			})
			.ToArray();

		using (var analyzer = new StandardAnalyzer(Version))
		using (var ixWriter = new IndexWriter(index, analyzer, create: true, IndexWriter.MaxFieldLength.UNLIMITED))
			ixWriter.AddIndexesNoOptimize(parts);

		foreach (var part in parts)
			part.Dispose();
	}

	private static readonly int maxThreads = int.Min(8, Environment.ProcessorCount);
	private const int minBooksPerThread = 100;

	private static void indexBooks(RAMDirectory directory, LibraryBook[] books)
	{
		// analyzer for tokenizing text. same analyzer should be used for indexing and searching
		using var analyzer = new StandardAnalyzer(Version);
		using var ixWriter = new IndexWriter(directory, analyzer, create: true, IndexWriter.MaxFieldLength.UNLIMITED);

		foreach (var libraryBook in books)
		{
			try
			{
				ixWriter.AddDocument(createBookIndexDocument(libraryBook));
			}
			catch (Exception ex)
			{
				Serilog.Log.Logger.Error(ex, "Could not add {Book} to the search index. It will not be found by search or filter, and a negated filter will hide it.", describeForLog(libraryBook));
			}
		}
	}

	/// <summary>Name a book for a log line without risking a second exception from the book that just threw.</summary>
	private static string describeForLog(LibraryBook libraryBook)
	{
		try
		{
			return libraryBook?.Book?.AudibleProductId ?? "a book with no product id";
		}
		catch
		{
			return "an unreadable book";
		}
	}

	/// <summary>
	/// Replaces the entries of these books, or adds the missing ones. All of them go into one commit, which costs
	/// more than indexing a book does.
	/// </summary>
	/// <param name="books">As they are in the database. Any other copy can hold changes which were not saved.</param>
	/// <param name="removedProductIds">Books whose entries are deleted.</param>
	public void UpdateBooks(IEnumerable<LibraryBook> books, IEnumerable<string>? removedProductIds = null)
	{
		using var analyzer = new StandardAnalyzer(Version);
		using var ixWriter = new IndexWriter(index, analyzer, create: false, IndexWriter.MaxFieldLength.UNLIMITED);

		foreach (var productId in removedProductIds ?? [])
			ixWriter.DeleteDocuments(new Term(_ID_, productId));

		foreach (var book in books)
		{
			Document document;
			try
			{
				document = createBookIndexDocument(book);
			}
			catch (Exception ex)
			{
				// As in a rebuild, one bad book must not cost the others their update.
				Serilog.Log.Logger.Error(ex, "Could not update {Book} in the search index. Search and filter use its old details.", describeForLog(book));
				continue;
			}
			ixWriter.UpdateDocument(new Term(_ID_, book.Book.AudibleProductId), document);
		}
	}

	private static Document createBookIndexDocument(LibraryBook libraryBook)
	{
		var doc = new Document();

		foreach (var rule in FieldIndexRules)
			doc.AddIndexRule(rule, libraryBook);

		addAllField(doc);
		return doc;
	}

	/// <summary>Concatenates the other fields into the default 'all' field.</summary>
	private static void addAllField(Document doc)
		=> doc.AddAnalyzed(ALL, string.Join(" ", FieldIndexRules.Select(doc.GetStoredValue).OfType<string>()));
	#endregion

	// the workaround which allows displaying all books when query is empty
	public const string ALL_QUERY = "*:*";

	#region search
	public SearchResultSet Search(string searchString)
	{
		using var analyzer = new StandardAnalyzer(Lucene.Net.Util.Version.LUCENE_30);

		Serilog.Log.Logger.Debug("original search string: {@DebugInfo}", new { searchString });
		searchString = QuerySanitizer.Sanitize(searchString, analyzer);
		Serilog.Log.Logger.Debug("formatted search string: {@DebugInfo}", new { searchString });

		var results = generalSearch(searchString, analyzer);
		Serilog.Log.Logger.Debug("Hit(s): {@DebugInfo}", new { count = results.Docs.Count() });
		displayResults(results);

		return results;
	}

	/// <summary>
	/// Reads only the fields a <see cref="ScoreDocExplicit"/> exposes, and stops once it has them. The index stores
	/// every field of every book, and a filter such as <c>-absent</c> hits the whole library.
	/// Counts the fields it has seen, so each document needs its own.
	/// </summary>
	private sealed class HitFieldSelector : FieldSelector
	{
		private int remaining = 2;

		public FieldSelectorResult Accept(string fieldName)
			=> fieldName is not (_ID_ or TITLE) ? FieldSelectorResult.NO_LOAD
			: --remaining == 0 ? FieldSelectorResult.LOAD_AND_BREAK
			: FieldSelectorResult.LOAD;
	}

	private SearchResultSet generalSearch(string searchString, StandardAnalyzer analyzer)
	{
		var defaultField = ALL;

		using var searcher = new IndexSearcher(index);
		var query = analyzer.GetQuery(defaultField, searchString);

		allowPureNegation(query);

		var docs = searcher
			.Search(query, searcher.MaxDoc + 1)
			.ScoreDocs
			.Select(ds => new ScoreDocExplicit(searcher.Doc(ds.Doc, new HitFieldSelector()), ds.Score))
			.ToList();
		var queryString = query.ToString();
		Serilog.Log.Logger.Debug("query: {@DebugInfo}", new { queryString });
		return new SearchResultSet(queryString, docs);
	}

	/// <summary>
	/// Gives every all-negative <see cref="BooleanQuery"/> in the tree something positive to subtract from.
	/// Lucene matches nothing for a query that only excludes, so <c>-tags:hidden</c> needs a
	/// <see cref="MatchAllDocsQuery"/> added alongside it.
	/// <para>
	/// Whether a query needs one is decided by its own clauses and nothing deeper. Judging it by every
	/// clause in the tree read <c>-(tags:hidden OR tags:archived)</c> as mixed, because of the two SHOULD
	/// clauses inside the negation, and returned nothing at all. Recursing also reaches a parenthesized
	/// negation used as a subquery, as in <c>(-tags:hidden) AND (-tags:archived)</c>, where each group
	/// matches nothing on its own and so the whole query did too.
	/// </para>
	/// <para>
	/// Adding one anywhere else would make everything a match, so recurse first and test afterwards: the
	/// clause added to a subquery must not be counted when deciding about its parent.
	/// </para>
	/// </summary>
	/// <seealso href="https://kb.ucla.edu/articles/pure-negation-query-in-lucene"/>
	private static void allowPureNegation(Query query)
	{
		if (query is not BooleanQuery boolQuery)
			return;

		var clauses = boolQuery.ToList();

		foreach (var clause in clauses)
			allowPureNegation(clause.Query);

		if (clauses.Count > 0 && clauses.TrueForAll(c => c.Occur == Occur.MUST_NOT))
			boolQuery.Add(new MatchAllDocsQuery(), Occur.MUST);
	}

	private void displayResults(SearchResultSet docs)
	{
		//for (int i = 0; i < docs.Docs.Count(); i++)
		//{
		//    var sde = docs.Docs.First();
		//    Serilog.Log.Logger.Debug($"{(i + 1)}) score={sde.Score} id={sde.ProductId} title={sde.Title}");
		//}
	}
	#endregion
}
