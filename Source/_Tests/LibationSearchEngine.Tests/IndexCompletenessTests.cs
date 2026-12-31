using System;
using System.Linq;
using AssertionHelper;
using DataLayer;
using LibationSearchEngine;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace SearchEngineTests;

/// <summary>
/// A book the index does not hold is worse off than a book the index gets wrong. Filtering keeps the grid rows
/// whose product id the query returned, so a missing book cannot be found by any positive term, and every
/// negated term - which resolves to "every document in the index" - drops it from the grid instead. Reported as
/// issue #1989, where <c>Absent</c> found nothing while <c>-Absent</c> appeared to work perfectly.
/// </summary>
[TestClass]
public class IndexCompletenessTests
{
	private const string PRESENT = "B0PRESENT01";
	private const string ABSENT = "B0ABSENT001";
	private const string THIRD = "B0THIRD0001";

	private static LibraryBook book(string asin, bool absentFromLastScan = false)
	{
		var contributor = Contributor.GetEmpty();
		var b = new Book(new AudibleProductId(asin), $"Title {asin}", null, null, 1, ContentType.Product, [contributor], [contributor], "us");
		return new LibraryBook(b, new DateTime(2026, 8, 15), "account") { AbsentFromLastScan = absentFromLastScan };
	}

	/// <summary>
	/// EF materializes entities through the private parameterless constructor, so a <see cref="LibraryBook"/>
	/// row whose <c>BookId</c> matches nothing in the Books table arrives with a null <see cref="LibraryBook.Book"/>.
	/// <see cref="DtoImporterService.LibraryBookImporter"/> says as much where it marks those rows absent.
	/// Every index rule reads through that property, so such a row throws while it is being indexed.
	/// </summary>
	private static LibraryBook bookThatCannotBeIndexed()
		=> (LibraryBook)Activator.CreateInstance(typeof(LibraryBook), nonPublic: true)!;

	private static string[] search(SearchEngine engine, string query)
		=> [.. engine.Search(query).Docs.Select(d => d.ProductId).Order()];

	[TestMethod]
	public void an_unindexable_book_does_not_cost_the_books_after_it_their_place()
	{
		var engine = new SearchEngine([book(PRESENT), bookThatCannotBeIndexed(), book(ABSENT, absentFromLastScan: true), book(THIRD)]);

		search(engine, "*:*").Should().BeEquivalentTo([PRESENT, ABSENT, THIRD]);
		search(engine, "Absent").Should().BeEquivalentTo([ABSENT]);
		search(engine, "-Absent").Should().BeEquivalentTo([PRESENT, THIRD]);
	}

	[TestMethod]
	public void an_unindexable_book_does_not_cost_the_books_after_it_their_update()
	{
		var engine = new SearchEngine([book(PRESENT), book(THIRD)]);

		engine.UpdateBooks([bookThatCannotBeIndexed(), book(THIRD, absentFromLastScan: true)]);

		search(engine, "Absent").Should().BeEquivalentTo([THIRD]);
		search(engine, "*:*").Should().BeEquivalentTo([PRESENT, THIRD]);
	}

	/// <summary>
	/// A library this size is indexed on several threads. The CLI lists equally good matches in this order, page by page.
	/// </summary>
	[TestMethod]
	public void a_large_library_is_indexed_completely_and_in_order()
	{
		string[] ids = [.. Enumerable.Range(0, 1_003).Select(i => $"B0{i:D8}")];

		var engine = new SearchEngine(ids.Select(id => book(id)));

		CollectionAssert.AreEqual(ids, engine.Search("*:*").Docs.Select(d => d.ProductId).ToArray());
	}

	[TestMethod]
	public void an_empty_library_can_be_searched_and_added_to()
	{
		var engine = new SearchEngine([]);
		search(engine, "*:*").Should().BeEquivalentTo([]);

		engine.UpdateBooks([book(PRESENT)]);
		search(engine, "*:*").Should().BeEquivalentTo([PRESENT]);
	}
}
