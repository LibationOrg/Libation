using DataLayer;
using LibationSearchEngine;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.IO;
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

	private string indexDirectory = null!;

	[TestInitialize]
	public void Initialize()
	{
		indexDirectory = Path.Combine(Path.GetTempPath(), $"libation-search-tests-{Guid.NewGuid():N}");
		System.IO.Directory.CreateDirectory(indexDirectory);
	}

	[TestCleanup]
	public void Cleanup() => System.IO.Directory.Delete(indexDirectory, recursive: true);

	private bool Finds(string query)
		=> new SearchEngine(indexDirectory).Search(query).Docs.Any(d => d.ProductId == ProductId);

	[TestMethod]
	public void A_bare_search_follows_tag_edits()
	{
		var contributor = new Contributor("Jane Author");
		var book = new Book(new AudibleProductId(ProductId), "Some Title", null, null, 1, ContentType.Product, [contributor], [contributor], "us");
		var engine = new SearchEngine(indexDirectory);
		engine.CreateNewIndex([new LibraryBook(book, new DateTime(2026, 8, 15), "account")]);
		Assert.IsFalse(Finds("favourite"));

		engine.UpdateTags(ProductId, "favourite");
		Assert.IsTrue(Finds("favourite"), "a new tag");
		Assert.IsTrue(Finds("title AND jane AND favourite"), "together with the other fields");

		engine.UpdateTags(ProductId, "");
		Assert.IsFalse(Finds("favourite"), "a removed tag");
		Assert.IsTrue(Finds("jane"), "the other fields");
	}
}
