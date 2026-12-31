using DataLayer;
using LibationSearchEngine;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.Linq;

namespace SearchEngineTests;

/// <summary>
/// A search term without a field looks in one combined field. Editing a single book has to update that field too,
/// not only the field that was edited.
/// </summary>
[TestClass]
public class DefaultFieldUpdateTests
{
	private const string ProductId = "B0TAGGED01";

	[TestMethod]
	public void A_bare_search_follows_tag_edits()
	{
		var contributor = new Contributor("Jane Author");
		var book = new Book(new AudibleProductId(ProductId), "Some Title", null, null, 1, ContentType.Product, [contributor], [contributor], "us");
		var libraryBook = new LibraryBook(book, new DateTime(2026, 8, 15), "account");
		var engine = new SearchEngine([libraryBook]);
		bool Finds(string query) => engine.Search(query).Docs.Any(d => d.ProductId == ProductId);
		Assert.IsFalse(Finds("favourite"));

		book.UserDefinedItem.Tags = "favourite";
		engine.UpdateBooks([libraryBook]);
		Assert.IsTrue(Finds("favourite"), "a new tag");
		Assert.IsTrue(Finds("title AND jane AND favourite"), "together with the other fields");

		book.UserDefinedItem.Tags = "";
		engine.UpdateBooks([libraryBook]);
		Assert.IsFalse(Finds("favourite"), "a removed tag");
		Assert.IsTrue(Finds("jane"), "the other fields");
	}

	[TestMethod]
	public void Many_books_update_at_once_and_a_missing_one_is_added()
	{
		static LibraryBook NewBook(string id)
		{
			var contributor = new Contributor("Jane Author");
			return new(new Book(new AudibleProductId(id), "Some Title", null, null, 1, ContentType.Product, [contributor], [contributor], "us"), new DateTime(2026, 8, 15), "account");
		}
		var books = Enumerable.Range(0, 30).Select(i => NewBook($"B0MANY{i:D4}")).ToList();
		var untouched = NewBook(ProductId);
		var engine = new SearchEngine([.. books, untouched]);
		string[] Search(string query) => [.. engine.Search(query).Docs.Select(d => d.ProductId).Order()];

		foreach (var book in books)
		{
			book.Book.UserDefinedItem.Tags = "favourite";
			book.Book.UserDefinedItem.BookStatus = LiberatedStatus.Liberated;
			book.Book.UserDefinedItem.UpdateRating(4, 0, 0);
		}
		engine.UpdateBooks([.. books, NewBook("B0NOTINDEX")]);

		var ids = books.Select(b => b.Book.AudibleProductId).ToArray();
		CollectionAssert.AreEqual(ids, Search("tags:favourite"));
		CollectionAssert.AreEqual(ids, Search("liberated"));
		CollectionAssert.AreEqual(ids, Search("myrating:4"));
		CollectionAssert.AreEqual(ids, Search("israted"));
		CollectionAssert.AreEqual(new[] { "B0NOTINDEX", ProductId }, Search("-liberated"));
		Assert.HasCount(32, Search(SearchEngine.ALL_QUERY));
		Assert.AreEqual("Some Title", engine.Search("israted").Docs.First().Title);
	}
}
