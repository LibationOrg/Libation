using ApplicationServices;
using AudibleApi.Common;
using DataLayer;
using LibationFileManager;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace FileLiberator.Tests;

/// <summary>
/// Downloading clips/bookmarks on their own, and their download status (issue #1396 item 3). A bookmarks file is
/// fetched when its status is Download Pending, into the same place and format the audiobook download would use.
/// </summary>
[TestClass]
[DoNotParallelize]
public class BookmarksDownloadTests
{
	private string tempLibationFiles = string.Empty;
	private string booksDir = string.Empty;
	private static int seeded;

	[TestInitialize]
	public void Initialize()
	{
		tempLibationFiles = Path.Combine(Path.GetTempPath(), $"libation-bookmarks-tests-{Guid.NewGuid():N}");
		booksDir = Path.Combine(tempLibationFiles, "Books");
		Directory.CreateDirectory(booksDir);

		Environment.SetEnvironmentVariable(LibationFiles.LIBATION_FILES_DIR, tempLibationFiles);
		var config = Configuration.CreateMockInstance();
		config.Books = booksDir;

		// The naming templates read a book's account nickname from here.
		AudibleUtilities.AudibleApiStorage.EnsureAccountsSettingsFileExists();

		// Each test uses its own Books directory, so the cached file list has to be rebuilt against it.
		AudibleFileStorage.Audio.Refresh();
	}

	[TestCleanup]
	public void Cleanup()
	{
		Configuration.RestoreSingletonInstance();
		Environment.SetEnvironmentVariable(LibationFiles.LIBATION_FILES_DIR, null);
		Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();

		try
		{
			Directory.Delete(tempLibationFiles, recursive: true);
		}
		catch (IOException)
		{
			// A leftover temp directory is not worth failing a test over.
		}
	}

	private static Clip NewClip(string title)
		=> new(DateTimeOffset.Now, TimeSpan.FromMinutes(1), "start", DateTimeOffset.Now, TimeSpan.FromMinutes(2), "note: " + title, title);

	private static LibraryBook Load(string asin) => DbContexts.GetLibraryBook_Flat_NoTracking(asin)!;

	/// <summary>A title as a real row: saving a download status is a change to the database.</summary>
	private static LibraryBook SeededBook(LiberatedStatus? bookmarksStatus, string title = "Bookmarks Title")
	{
		var asin = $"B0BOOKMARK{++seeded:000}";
		var book = new Book(new AudibleProductId(asin), title, "", "", 600, DataLayer.ContentType.Product, [new Contributor("Test Author")], [new Contributor("Test Narrator")], "us");
		book.UserDefinedItem.BookStatus = LiberatedStatus.Liberated;
		book.UserDefinedItem.SetBookmarksStatus(bookmarksStatus);

		var libraryBook = new LibraryBook(book, new DateTime(2026, 1, 1), "test-account");
		using var context = DbContexts.GetContext();
		context.LibraryBooks.Add(libraryBook);
		context.SaveChanges();
		return libraryBook;
	}

	private static string? Normalize(string? path) => ((FileManager.LongPath?)path)?.Path;

	[TestMethod]
	public void the_bookmarks_step_selects_only_titles_marked_download_pending()
	{
		LibraryBook[] library =
		[
			MockLibraryBook.CreateBook(title: "Pending", bookmarksStatus: LiberatedStatus.NotLiberated),
			MockLibraryBook.CreateBook(title: "Saved", bookmarksStatus: LiberatedStatus.Liberated),
			MockLibraryBook.CreateBook(title: "Unknown"),
			MockLibraryBook.CreateBook(title: "Gone", bookmarksStatus: LiberatedStatus.NotLiberated, absentFromLastScan: true),
		];

		var selected = DownloadRecords.Create(Configuration.Instance)
			.GetValidLibraryBooks(library)
			.Select(lb => lb.Book.Title)
			.ToArray();

		CollectionAssert.AreEqual(new[] { "Pending" }, selected);
	}

	[TestMethod]
	public void the_extension_follows_the_configured_records_format()
	{
		var config = Configuration.Instance;

		config.ClipsBookmarksFileFormat = Configuration.ClipBookmarkFormat.CSV;
		Assert.AreEqual(".csv", BookmarksFile.GetExtension(config));

		config.ClipsBookmarksFileFormat = Configuration.ClipBookmarkFormat.Xlsx;
		Assert.AreEqual(".xlsx", BookmarksFile.GetExtension(config));

		config.ClipsBookmarksFileFormat = Configuration.ClipBookmarkFormat.Json;
		Assert.AreEqual(".json", BookmarksFile.GetExtension(config));
	}

	[TestMethod]
	public void the_file_goes_beside_the_audio_files_already_on_disk()
	{
		var libraryBook = SeededBook(LiberatedStatus.NotLiberated);
		// Named by an older template, so not where the current folder template would put it.
		var audioDir = Path.Combine(booksDir, "Some Old Folder Name");
		Directory.CreateDirectory(audioDir);
		File.WriteAllText(Path.Combine(audioDir, $"whatever [{libraryBook.Book.AudibleProductId}].m4b"), "audio");
		AudibleFileStorage.Audio.Refresh();

		var directory = BookmarksFile.GetDestinationDirectory(libraryBook, Configuration.Instance);

		Assert.AreEqual(Normalize(audioDir), Normalize(directory));
	}

	[TestMethod]
	public void a_book_with_no_audio_on_disk_gets_the_folder_the_folder_template_names()
	{
		var libraryBook = SeededBook(LiberatedStatus.NotLiberated);

		var directory = BookmarksFile.GetDestinationDirectory(libraryBook, Configuration.Instance);

		Assert.AreNotEqual(Normalize(booksDir), Normalize(directory), "the bookmarks file was saved loose in the Books directory");
		Assert.AreEqual(Normalize(AudibleFileStorage.Audio.GetDestinationDirectory(libraryBook, Configuration.Instance)), Normalize(directory));
	}

	[TestMethod]
	public void the_file_name_comes_from_the_file_template()
	{
		var libraryBook = SeededBook(LiberatedStatus.NotLiberated);
		var config = Configuration.Instance;
		var directory = Directory.CreateDirectory(Path.Combine(booksDir, "Named By The Template")).FullName;

		var path = BookmarksFile.GetFilePath(libraryBook, directory, config);

		StringAssert.Contains(Path.GetFileName(path), "Bookmarks Title");
		StringAssert.Contains(Path.GetFileName(path), libraryBook.Book.AudibleProductId);
		Assert.AreEqual(".csv", Path.GetExtension(path));
	}

	[TestMethod]
	public async Task saving_bookmarks_writes_them_and_marks_them_saved()
	{
		var libraryBook = SeededBook(LiberatedStatus.NotLiberated);
		var config = Configuration.Instance;
		config.ClipsBookmarksFileFormat = Configuration.ClipBookmarkFormat.CSV;
		var directory = Directory.CreateDirectory(Path.Combine(booksDir, "Saved")).FullName;
		var path = BookmarksFile.GetFilePath(libraryBook, directory, config);

		var written = await BookmarksFile.SaveAsync(libraryBook, path, config, [NewClip("first clip"), NewClip("second clip")]);

		Assert.IsTrue(written);
		Assert.IsTrue(File.Exists(path));
		var csv = File.ReadAllText(path);
		StringAssert.Contains(csv, "note: first clip");
		StringAssert.Contains(csv, "note: second clip");
		Assert.AreEqual(LiberatedStatus.Liberated, Load(libraryBook.Book.AudibleProductId).Book.UserDefinedItem.BookmarksStatus);
	}

	[TestMethod]
	public async Task saving_bookmarks_replaces_an_earlier_export()
	{
		var libraryBook = SeededBook(LiberatedStatus.NotLiberated);
		var config = Configuration.Instance;
		var directory = Directory.CreateDirectory(Path.Combine(booksDir, "Replaced")).FullName;
		var path = BookmarksFile.GetFilePath(libraryBook, directory, config);
		File.WriteAllText(path, "old export");

		await BookmarksFile.SaveAsync(libraryBook, path, config, [NewClip("fresh clip")]);

		Assert.AreEqual(1, Directory.GetFiles(directory).Length);
		var csv = File.ReadAllText(path);
		StringAssert.Contains(csv, "note: fresh clip");
		Assert.IsFalse(csv.Contains("old export"));
	}

	[TestMethod]
	public async Task a_book_with_no_bookmarks_is_recorded_as_saved_without_writing_a_file()
	{
		var libraryBook = SeededBook(LiberatedStatus.NotLiberated);
		var config = Configuration.Instance;
		var directory = Directory.CreateDirectory(Path.Combine(booksDir, "Empty")).FullName;
		var path = BookmarksFile.GetFilePath(libraryBook, directory, config);
		// An export from before every bookmark was deleted on Audible.
		File.WriteAllText(path, "old export");

		var written = await BookmarksFile.SaveAsync(libraryBook, path, config, []);

		Assert.IsFalse(written);
		Assert.IsFalse(File.Exists(path), "an export with no records left behind the old file");
		Assert.AreEqual(LiberatedStatus.Liberated, Load(libraryBook.Book.AudibleProductId).Book.UserDefinedItem.BookmarksStatus);
	}

	[TestMethod]
	public async Task a_failed_bookmarks_download_leaves_no_empty_folder_and_stays_pending()
	{
		// No account exists for the book's locale, so the download fails before it can fetch anything.
		var libraryBook = SeededBook(LiberatedStatus.NotLiberated);
		var directory = BookmarksFile.GetDestinationDirectory(libraryBook, Configuration.Instance);

		var status = await DownloadRecords.Create(Configuration.Instance).ProcessAsync(libraryBook);

		Assert.IsFalse(status.IsSuccess);
		Assert.IsFalse(Directory.Exists(directory), $"{directory} was left behind");
		Assert.AreEqual(LiberatedStatus.NotLiberated, Load(libraryBook.Book.AudibleProductId).Book.UserDefinedItem.BookmarksStatus);
	}

	[TestMethod]
	public async Task a_failed_bookmarks_download_leaves_an_existing_folder_alone()
	{
		var libraryBook = SeededBook(LiberatedStatus.NotLiberated);
		var directory = BookmarksFile.GetDestinationDirectory(libraryBook, Configuration.Instance);
		Directory.CreateDirectory(directory);

		await DownloadRecords.Create(Configuration.Instance).ProcessAsync(libraryBook);

		Assert.IsTrue(Directory.Exists(directory), "a folder this run did not create was removed");
	}
}