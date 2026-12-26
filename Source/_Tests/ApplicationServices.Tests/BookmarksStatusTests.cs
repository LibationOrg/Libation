using ApplicationServices;
using DataLayer;
using LibationFileManager;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace ApplicationServices.Tests;

/// <summary>
/// A book's clips and bookmarks download status (issue #1396 item 3): whether they are saved to disk, and
/// whether a fresh download has been asked for. Stored and counted apart from the audio status, the way the
/// PDF status is.
/// </summary>
[TestClass]
[DoNotParallelize]
public class BookmarksStatusTests
{
	private string directory = string.Empty;
	private string? previousDirectory;

	[TestInitialize]
	public void Initialize()
	{
		directory = Path.Combine(Path.GetTempPath(), $"libation-bookmarks-status-{Guid.NewGuid():N}");
		Directory.CreateDirectory(directory);
		previousDirectory = Environment.GetEnvironmentVariable(LibationFiles.LIBATION_FILES_DIR);
		Environment.SetEnvironmentVariable(LibationFiles.LIBATION_FILES_DIR, directory);
		Configuration.CreateMockInstance();
	}

	[TestCleanup]
	public void Cleanup()
	{
		Configuration.RestoreSingletonInstance();
		Environment.SetEnvironmentVariable(LibationFiles.LIBATION_FILES_DIR, previousDirectory);
		Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
		try { Directory.Delete(directory, recursive: true); }
		catch (IOException) { }
	}

	private static LibraryBook NewBook(string id, LiberatedStatus bookStatus, LiberatedStatus? pdfStatus = null, LiberatedStatus? bookmarksStatus = null, bool absent = false)
	{
		var book = new Book(new AudibleProductId(id), id, "", "", 600, ContentType.Product, [new Contributor(id + " author")], [new Contributor(id + " narrator")], "us");
		book.UserDefinedItem.BookStatus = bookStatus;
		book.UserDefinedItem.BookmarksStatus = bookmarksStatus;
		if (pdfStatus is not null)
		{
			book.SetSupplementDownloadUrl($"https://example.com/{id}.pdf");
			book.UserDefinedItem.PdfStatus = pdfStatus;
		}
		return new LibraryBook(book, new DateTime(2026, 12, 25), "account") { AbsentFromLastScan = absent };
	}

	private static LibraryBook Load(string id) => DbContexts.GetLibraryBook_Flat_NoTracking(id)!;

	[TestMethod]
	public async Task bookmarks_status_starts_unrecorded_and_is_saved_both_ways()
	{
		using (var context = DbContexts.GetContext())
		{
			context.LibraryBooks.Add(NewBook("B0BMSAVE", LiberatedStatus.Liberated));
			context.SaveChanges();
		}

		Assert.IsNull(Load("B0BMSAVE").Book.UserDefinedItem.BookmarksStatus);

		await Load("B0BMSAVE").UpdateBookmarksStatusAsync(LiberatedStatus.NotLiberated);
		Assert.AreEqual(LiberatedStatus.NotLiberated, Load("B0BMSAVE").Book.UserDefinedItem.BookmarksStatus);

		await Load("B0BMSAVE").UpdateBookmarksStatusAsync(LiberatedStatus.Liberated);
		Assert.AreEqual(LiberatedStatus.Liberated, Load("B0BMSAVE").Book.UserDefinedItem.BookmarksStatus);
	}

	[TestMethod]
	public async Task saving_bookmarks_status_leaves_the_audio_and_pdf_status_alone()
	{
		using (var context = DbContexts.GetContext())
		{
			context.LibraryBooks.Add(NewBook("B0BMONLY", LiberatedStatus.Liberated, pdfStatus: LiberatedStatus.Liberated));
			context.SaveChanges();
		}

		await Load("B0BMONLY").UpdateBookmarksStatusAsync(LiberatedStatus.NotLiberated);

		var saved = Load("B0BMONLY").Book.UserDefinedItem;
		Assert.AreEqual(LiberatedStatus.NotLiberated, saved.BookmarksStatus);
		Assert.AreEqual(LiberatedStatus.Liberated, saved.BookStatus);
		Assert.AreEqual(LiberatedStatus.Liberated, saved.PdfStatus);
	}

	[TestMethod]
	public async Task marking_the_audio_pending_keeps_the_saved_bookmarks_status()
	{
		using (var context = DbContexts.GetContext())
		{
			context.LibraryBooks.Add(NewBook("B0BMKEEP", LiberatedStatus.Liberated, bookmarksStatus: LiberatedStatus.Liberated));
			context.SaveChanges();
		}

		await Load("B0BMKEEP").UpdateBookStatusAsync(LiberatedStatus.NotLiberated);

		var saved = Load("B0BMKEEP").Book.UserDefinedItem;
		Assert.AreEqual(LiberatedStatus.NotLiberated, saved.BookStatus);
		Assert.AreEqual(LiberatedStatus.Liberated, saved.BookmarksStatus);
	}

	[TestMethod]
	public async Task bookmarks_pending_is_counted_for_books_whose_audio_is_already_done()
	{
		using (var context = DbContexts.GetContext())
		{
			context.LibraryBooks.AddRange(
				NewBook("B0BMFULL", LiberatedStatus.Liberated, pdfStatus: LiberatedStatus.Liberated, bookmarksStatus: LiberatedStatus.Liberated),
				NewBook("B0BMWANT", LiberatedStatus.Liberated, pdfStatus: LiberatedStatus.Liberated, bookmarksStatus: LiberatedStatus.NotLiberated),
				// also waiting for its audio: counted there, not in bookmarksPending as well
				NewBook("B0BMNEW", LiberatedStatus.NotLiberated, bookmarksStatus: LiberatedStatus.NotLiberated),
				// absent from the last scan: its statuses cannot be acted on
				NewBook("B0BMGONE", LiberatedStatus.Liberated, bookmarksStatus: LiberatedStatus.NotLiberated, absent: true));
			context.SaveChanges();
		}

		var counts = LibraryCommands.GetCounts();

		Assert.AreEqual(1, counts.bookmarksPending);
		Assert.AreEqual(counts.booksNoProgress + counts.booksDownloadedOnly + 1, counts.PendingBooks);
		Assert.IsTrue(counts.HasPendingBooks);
		StringAssert.Contains(counts.StatusString, "Bookmarks pending: 1");
	}

	[TestMethod]
	public void a_book_waiting_only_for_its_bookmarks_is_unliberated()
	{
		using (var context = DbContexts.GetContext())
		{
			context.LibraryBooks.AddRange(
				NewBook("B0BMWANT", LiberatedStatus.Liberated, pdfStatus: LiberatedStatus.Liberated, bookmarksStatus: LiberatedStatus.NotLiberated),
				NewBook("B0BMGONE", LiberatedStatus.Liberated, bookmarksStatus: LiberatedStatus.NotLiberated, absent: true),
				NewBook("B0BMDONE", LiberatedStatus.Liberated, bookmarksStatus: LiberatedStatus.Liberated));
			context.SaveChanges();
		}

		var unliberated = DbContexts.GetUnliberated_Flat_NoTracking();
		CollectionAssert.AreEqual(new[] { "B0BMWANT" }, unliberated.Select(lb => (string)lb.Book.AudibleProductId).ToArray());
		CollectionAssert.AreEqual(new[] { "B0BMWANT" }, DbContexts.GetLibrary_Flat_NoTracking().UnLiberated().Select(lb => (string)lb.Book.AudibleProductId).ToArray());
	}

	[TestMethod]
	public void bookmarks_pending_does_not_make_an_absent_title_downloadable()
	{
		var present = MockLibraryBook.CreateBook(bookmarksStatus: LiberatedStatus.NotLiberated);
		var absent = MockLibraryBook.CreateBook(bookmarksStatus: LiberatedStatus.NotLiberated);
		absent.AbsentFromLastScan = true;

		Assert.IsTrue(present.NeedsBookmarksDownload);
		Assert.IsFalse(absent.NeedsBookmarksDownload);
		Assert.IsFalse(MockLibraryBook.CreateBook(bookmarksStatus: LiberatedStatus.Liberated).NeedsBookmarksDownload);
		Assert.IsFalse(MockLibraryBook.CreateBook().NeedsBookmarksDownload);
	}
}