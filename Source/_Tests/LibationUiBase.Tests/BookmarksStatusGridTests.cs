using ApplicationServices;
using DataLayer;
using LibationFileManager;
using LibationUiBase.GridView;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.IO;
using System.Threading.Tasks;

namespace LibationUiBase.Tests;

/// <summary>
/// The bookmarks download status in the grid (issue #1396 item 3): its column, the liberate tooltip, and the
/// right-click items that mark bookmarks downloaded or pending without touching the audiobook.
/// </summary>
[TestClass]
[DoNotParallelize]
public class BookmarksStatusGridTests
{
	private string tempDir = "";
	private string? previousDirectory;

	[TestInitialize]
	public void Initialize()
	{
		// GridEntry raises property changes through the current SynchronizationContext
		SynchronizationContext.SetSynchronizationContext(new SynchronizationContext());

		tempDir = Path.Combine(Path.GetTempPath(), "LibationBookmarksStatusGridTests", Path.GetRandomFileName());
		Directory.CreateDirectory(tempDir);

		previousDirectory = Environment.GetEnvironmentVariable(LibationFiles.LIBATION_FILES_DIR);
		Environment.SetEnvironmentVariable(LibationFiles.LIBATION_FILES_DIR, tempDir);
		Configuration.CreateMockInstance();
	}

	[TestCleanup]
	public void Cleanup()
	{
		Configuration.RestoreSingletonInstance();
		Environment.SetEnvironmentVariable(LibationFiles.LIBATION_FILES_DIR, previousDirectory);
		Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
		try { Directory.Delete(tempDir, recursive: true); } catch (IOException) { }
	}

	private static LibraryBook LibraryBook(string asin, LiberatedStatus? bookmarksStatus, bool absent = false)
	{
		var book = new Book(new AudibleProductId(asin), asin, null, null, 1, ContentType.Product,
			[new Contributor(asin + " author")], [new Contributor(asin + " narrator")], "us");
		book.UserDefinedItem.BookStatus = LiberatedStatus.Liberated;
		book.UserDefinedItem.SetBookmarksStatus(bookmarksStatus);
		return new LibraryBook(book, new DateTime(2026, 12, 25), "account") { AbsentFromLastScan = absent };
	}

	[TestMethod]
	public void the_grid_shows_bookmarks_download_status_as_a_column()
	{
		Assert.AreEqual("Download Pending", new LibraryBookEntry(LibraryBook("PENDING", LiberatedStatus.NotLiberated)).BookmarksStatus);
		Assert.AreEqual("Downloaded", new LibraryBookEntry(LibraryBook("SAVED", LiberatedStatus.Liberated)).BookmarksStatus);

		var unknown = new LibraryBookEntry(LibraryBook("UNKNOWN", bookmarksStatus: null));
		Assert.IsTrue(string.IsNullOrEmpty(unknown.BookmarksStatus), "a book with no recorded status shows nothing");
		Assert.IsTrue(unknown.MemberValueIsDefault(nameof(GridEntry.BookmarksStatus)));
	}

	[TestMethod]
	public void the_column_value_sorts_as_a_string()
	{
		var pending = new LibraryBookEntry(LibraryBook("PENDING", LiberatedStatus.NotLiberated));

		Assert.AreEqual("Download Pending", pending.GetMemberValue(nameof(GridEntry.BookmarksStatus)));
		Assert.IsNotNull(pending.GetMemberComparer(typeof(string)));
	}

	[TestMethod]
	public void update_library_book_refreshes_the_bookmarks_status()
	{
		var lb = LibraryBook("BOOK", bookmarksStatus: null);
		var entry = new LibraryBookEntry(lb);
		Assert.IsTrue(string.IsNullOrEmpty(entry.BookmarksStatus));

		lb.Book.UserDefinedItem.SetBookmarksStatus(LiberatedStatus.NotLiberated);
		entry.UpdateLibraryBook(lb);

		Assert.AreEqual("Download Pending", entry.BookmarksStatus);
	}

	[TestMethod]
	public void the_liberate_tooltip_says_bookmarks_are_pending_and_that_clicking_downloads_them()
	{
		var entry = new LibraryBookEntry(LibraryBook("PENDING", LiberatedStatus.NotLiberated));

		Assert.IsFalse(entry.Liberate!.IsUnavailable);
		StringAssert.Contains(entry.Liberate!.ToolTip, "Bookmarks download pending");
		StringAssert.Contains(entry.Liberate.ToolTip, "Click to download");
	}

	[TestMethod]
	public void the_liberate_tooltip_says_when_bookmarks_are_downloaded()
	{
		var entry = new LibraryBookEntry(LibraryBook("SAVED", LiberatedStatus.Liberated));

		StringAssert.Contains(entry.Liberate!.ToolTip, "Bookmarks downloaded");
		Assert.IsFalse(entry.Liberate.ToolTip.Contains("Click to download"));
	}

	[TestMethod]
	public void a_title_needing_only_its_bookmarks_can_be_queued_from_the_grid()
	{
		var entry = new LibraryBookEntry(LibraryBook("PENDING", LiberatedStatus.NotLiberated));
		var ctx = new GridContextMenu([entry], ' ');

		Assert.IsTrue(ctx.DownloadBookEnabled);
	}

	[TestMethod]
	public void bookmarks_can_be_marked_either_way_unless_already_in_that_state()
	{
		var unknown = new GridContextMenu([new LibraryBookEntry(LibraryBook("UNKNOWN", bookmarksStatus: null))], ' ');
		Assert.IsTrue(unknown.SetBookmarksDownloadedEnabled);
		Assert.IsTrue(unknown.SetBookmarksNotDownloadedEnabled);

		var saved = new GridContextMenu([new LibraryBookEntry(LibraryBook("SAVED", LiberatedStatus.Liberated))], ' ');
		Assert.IsFalse(saved.SetBookmarksDownloadedEnabled);
		Assert.IsTrue(saved.SetBookmarksNotDownloadedEnabled);

		var pending = new GridContextMenu([new LibraryBookEntry(LibraryBook("PENDING", LiberatedStatus.NotLiberated))], ' ');
		Assert.IsTrue(pending.SetBookmarksDownloadedEnabled);
		Assert.IsFalse(pending.SetBookmarksNotDownloadedEnabled);
	}

	[TestMethod]
	public async Task the_context_menu_saves_the_bookmarks_status_without_touching_the_audio()
	{
		using (var context = DbContexts.GetContext())
		{
			context.LibraryBooks.Add(LibraryBook("B0GRIDBM", LiberatedStatus.NotLiberated));
			context.SaveChanges();
		}

		var entry = new LibraryBookEntry(DbContexts.GetLibraryBook_Flat_NoTracking("B0GRIDBM")!);
		var ctx = new GridContextMenu([entry], ' ');

		await ctx.SetBookmarksDownloaded();
		var saved = DbContexts.GetLibraryBook_Flat_NoTracking("B0GRIDBM")!.Book.UserDefinedItem;
		Assert.AreEqual(LiberatedStatus.Liberated, saved.BookmarksStatus);
		Assert.AreEqual(LiberatedStatus.Liberated, saved.BookStatus);

		await ctx.SetBookmarksNotDownloaded();
		saved = DbContexts.GetLibraryBook_Flat_NoTracking("B0GRIDBM")!.Book.UserDefinedItem;
		Assert.AreEqual(LiberatedStatus.NotLiberated, saved.BookmarksStatus);
		Assert.AreEqual(LiberatedStatus.Liberated, saved.BookStatus);
	}
}