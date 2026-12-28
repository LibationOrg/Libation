using ApplicationServices;
using AudibleApi.Common;
using DataLayer;
using DtoImporterService;
using LibationFileManager;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;

namespace ApplicationServices.Tests;

/// <summary>
/// User edits to title and description (issue #1542) are stored on the book and survive later library scans.
/// </summary>
[TestClass]
[DoNotParallelize]
public class BookMetadataEditTests
{
	private const string Asin = "B0EDITMETA";
	private string directory = string.Empty;
	private string? previousDirectory;

	[TestInitialize]
	public void Initialize()
	{
		directory = Path.Combine(Path.GetTempPath(), $"libation-book-metadata-{Guid.NewGuid():N}");
		Directory.CreateDirectory(directory);
		previousDirectory = Environment.GetEnvironmentVariable(LibationFiles.LIBATION_FILES_DIR);
		Environment.SetEnvironmentVariable(LibationFiles.LIBATION_FILES_DIR, directory);
		Configuration.CreateMockInstance();
		using var context = DbContexts.GetContext();
		var book = CreateBook();
		context.LibraryBooks.Add(new LibraryBook(book, DateTime.UtcNow, "account"));
		context.SaveChanges();
	}

	[TestCleanup]
	public void Cleanup()
	{
		Configuration.RestoreSingletonInstance();
		Environment.SetEnvironmentVariable(LibationFiles.LIBATION_FILES_DIR, previousDirectory);
		Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
		try { Directory.Delete(directory, recursive: true); } catch (IOException) { }
	}

	private static Book CreateBook() => new(
		new AudibleProductId(Asin),
		"Original Title",
		"",
		"Original description",
		600,
		DataLayer.ContentType.Product,
		[new Contributor("Author")],
		[new Contributor("Narrator")],
		"us");

	private static Item Scanned(string? title, string? publisherSummary = null)
		=> new() { Asin = Asin, Title = title, PublisherSummary = publisherSummary };

	private static LibraryBook Load() => DbContexts.GetLibraryBook_Flat_NoTracking(Asin)!;

	[TestMethod]
	public void a_user_edited_title_survives_a_later_scan()
	{
		var book = CreateBook();
		book.UpdateUserEditedTitle("  Edited Title  ");

		BookImporter.syncTitle(Scanned("Scan Title"), book);

		Assert.AreEqual("Edited Title", book.Title);
		Assert.IsTrue(book.HasUserEditedTitle);
	}

	[TestMethod]
	public void a_user_edited_description_survives_a_later_scan()
	{
		var book = CreateBook();
		book.UpdateUserEditedDescription("  Edited description  ");

		BookImporter.syncDescription(Scanned("Scan Title", "<p>New blurb.</p>"), book);

		Assert.AreEqual("Edited description", book.Description);
		Assert.IsTrue(book.HasUserEditedDescription);
	}

	[TestMethod]
	public void a_cleared_description_stays_empty_after_a_scan()
	{
		var book = CreateBook();
		book.UpdateUserEditedDescription("");

		BookImporter.syncDescription(Scanned("Scan Title", "<p>New blurb.</p>"), book);

		Assert.AreEqual("", book.Description);
		Assert.IsTrue(book.HasUserEditedDescription);
	}

	[TestMethod]
	public void a_scan_still_updates_fields_the_user_has_not_edited()
	{
		var book = CreateBook();

		BookImporter.syncTitle(Scanned("Scan Title"), book);
		BookImporter.syncDescription(Scanned("Scan Title", "<p>New blurb.</p>"), book);

		Assert.AreEqual("Scan Title", book.Title);
		Assert.AreEqual("New blurb.", book.Description);
		Assert.IsFalse(book.HasUserEditedTitle);
		Assert.IsFalse(book.HasUserEditedDescription);
	}

	[TestMethod]
	public async Task editing_title_and_description_persists_and_notifies()
	{
		var details = Load();
		var committed = new List<LibraryBook>();
		void onCommitted(object? sender, IEnumerable<LibraryBook> books) => committed.AddRange(books);
		LibraryCommands.BookMetadataCommitted += onCommitted;
		try
		{
			var changed = await details.UpdateBookMetadataAsync("  New Title  ", "  New description  ");

			Assert.AreEqual(1, changed);
			var saved = Load().Book;
			Assert.AreEqual("New Title", saved.Title);
			Assert.AreEqual("New description", saved.Description);
			Assert.IsTrue(saved.HasUserEditedTitle);
			Assert.IsTrue(saved.HasUserEditedDescription);

			// The detached copy held by the grid/details dialog is updated for the UI and search index.
			Assert.AreEqual("New Title", details.Book.Title);
			Assert.AreEqual("New description", details.Book.Description);
			Assert.AreEqual(1, committed.Count);
			Assert.AreSame(details, committed[0]);
		}
		finally
		{
			LibraryCommands.BookMetadataCommitted -= onCommitted;
		}
	}

	[TestMethod]
	public async Task update_only_touches_provided_fields_and_ignores_a_blank_title()
	{
		var details = Load();

		var changed = await details.UpdateBookMetadataAsync(description: "Only description");

		Assert.AreEqual(1, changed);
		var saved = Load().Book;
		Assert.AreEqual("Original Title", saved.Title);
		Assert.IsFalse(saved.HasUserEditedTitle);
		Assert.AreEqual("Only description", saved.Description);
		Assert.IsTrue(saved.HasUserEditedDescription);

		Assert.AreEqual(0, await details.UpdateBookMetadataAsync("   ", null));
		Assert.AreEqual("Original Title", Load().Book.Title);
	}
}
