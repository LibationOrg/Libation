using ApplicationServices;
using AudibleApi.Common;
using DataLayer;
using LibationFileManager;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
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
		ClearTemplateCache();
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

	/// <summary>
	/// Templates caches the parsed folder and file templates and only refreshes them on a PropertyChanged from
	/// the Configuration instance it first saw. Each test creates a new mock instance, so clear that cache to
	/// make the templates configured by a test take effect.
	/// </summary>
	private static void ClearTemplateCache()
	{
		const BindingFlags flags = BindingFlags.Static | BindingFlags.NonPublic;
		foreach (var name in new[] { "_folder", "_file" })
			typeof(LibationFileManager.Templates.Templates).GetField(name, flags)?.SetValue(null, null);
	}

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
	public async Task an_empty_bookmarks_list_leaves_the_old_export_and_status_alone()
	{
		var libraryBook = SeededBook(LiberatedStatus.NotLiberated);
		var config = Configuration.Instance;
		var directory = Directory.CreateDirectory(Path.Combine(booksDir, "Empty")).FullName;
		var path = BookmarksFile.GetFilePath(libraryBook, directory, config);
		// An export from an earlier refresh.
		File.WriteAllText(path, "old export");

		var written = await BookmarksFile.SaveAsync(libraryBook, path, config, []);

		// AudibleApi returns an empty list for failed requests too, so an empty list cannot be told from a
		// failure: the earlier file and the pending status both stay.
		Assert.IsFalse(written);
		Assert.IsTrue(File.Exists(path), "an empty list deleted the earlier export");
		Assert.AreEqual("old export", File.ReadAllText(path));
		Assert.AreEqual(LiberatedStatus.NotLiberated, Load(libraryBook.Book.AudibleProductId).Book.UserDefinedItem.BookmarksStatus);
	}

	private static DownloadRecords RecordsStep(params IRecord[] records)
	{
		var step = DownloadRecords.Create(Configuration.Instance);
		step.RecordsProvider = _ => Task.FromResult<IReadOnlyList<IRecord>>(records);
		return step;
	}

	[TestMethod]
	public async Task a_bookmarks_download_writes_the_file_and_marks_the_bookmarks_downloaded()
	{
		var seeded = SeededBook(LiberatedStatus.NotLiberated);
		var asin = seeded.Book.AudibleProductId;
		var libraryBook = Load(asin);
		var config = Configuration.Instance;
		config.ClipsBookmarksFileFormat = Configuration.ClipBookmarkFormat.CSV;

		var status = await RecordsStep(NewClip("fresh clip")).ProcessAsync(libraryBook);

		Assert.IsTrue(status.IsSuccess);
		var directory = BookmarksFile.GetDestinationDirectory(libraryBook, config);
		var path = BookmarksFile.GetFilePath(libraryBook, directory, config);
		Assert.IsTrue(File.Exists(path), $"no bookmarks file at {path}");
		StringAssert.Contains(File.ReadAllText(path), "note: fresh clip");
		Assert.AreEqual(LiberatedStatus.Liberated, Load(asin).Book.UserDefinedItem.BookmarksStatus);
	}

	[TestMethod]
	public async Task a_failed_audible_response_that_returns_no_records_keeps_the_old_file_and_stays_pending()
	{
		// AudibleApi returns an empty list for every failed response, not only 404. A 503 must not delete the
		// earlier export or record the bookmarks as downloaded.
		var seeded = SeededBook(LiberatedStatus.NotLiberated);
		var asin = seeded.Book.AudibleProductId;
		var libraryBook = Load(asin);
		var config = Configuration.Instance;
		config.ClipsBookmarksFileFormat = Configuration.ClipBookmarkFormat.CSV;
		var directory = BookmarksFile.GetDestinationDirectory(libraryBook, config);
		Directory.CreateDirectory(directory);
		var path = BookmarksFile.GetFilePath(libraryBook, directory, config);
		File.WriteAllText(path, "old export");

		var status = await RecordsStep().ProcessAsync(libraryBook);

		Assert.IsTrue(status.IsSuccess);
		Assert.AreEqual(1, Directory.GetFiles(directory).Length);
		Assert.AreEqual("old export", File.ReadAllText(path));
		Assert.AreEqual(LiberatedStatus.NotLiberated, Load(asin).Book.UserDefinedItem.BookmarksStatus);
	}

	[TestMethod]
	public async Task a_second_refresh_replaces_the_earlier_export_instead_of_adding_a_numbered_copy()
	{
		var seeded = SeededBook(LiberatedStatus.NotLiberated);
		var asin = seeded.Book.AudibleProductId;
		var config = Configuration.Instance;
		config.ClipsBookmarksFileFormat = Configuration.ClipBookmarkFormat.CSV;

		var first = await RecordsStep(NewClip("first clip")).ProcessAsync(Load(asin));
		Assert.IsTrue(first.IsSuccess);

		await Load(asin).UpdateBookmarksStatusAsync(LiberatedStatus.NotLiberated);
		var second = await RecordsStep(NewClip("second clip")).ProcessAsync(Load(asin));

		Assert.IsTrue(second.IsSuccess);
		var libraryBook = Load(asin);
		var directory = BookmarksFile.GetDestinationDirectory(libraryBook, config);
		var path = BookmarksFile.GetFilePath(libraryBook, directory, config);
		var files = Directory.GetFiles(directory);
		Assert.AreEqual(1, files.Length, "the refresh left extra copies: " + string.Join(", ", files.Select(Path.GetFileName)));
		Assert.AreEqual(Path.GetFileName(path), Path.GetFileName(files[0]));
		var csv = File.ReadAllText(files[0]);
		StringAssert.Contains(csv, "note: second clip");
		Assert.IsFalse(csv.Contains("first clip"));
		Assert.AreEqual(LiberatedStatus.Liberated, libraryBook.Book.UserDefinedItem.BookmarksStatus);
	}

	[TestMethod]
	[DataRow(Configuration.ClipBookmarkFormat.CSV)]
	[DataRow(Configuration.ClipBookmarkFormat.Json)]
	public async Task two_books_that_share_a_folder_and_title_each_keep_their_own_latest_bookmarks(Configuration.ClipBookmarkFormat format)
	{
		// With folder template <first author> and file template <title>, both books want "Same Title.<ext>".
		var firstAsin = SeededBook(LiberatedStatus.NotLiberated, "Same Title").Book.AudibleProductId;
		var secondAsin = SeededBook(LiberatedStatus.NotLiberated, "Same Title").Book.AudibleProductId;
		var config = Configuration.Instance;
		config.FolderTemplate = "<first author>";
		config.FileTemplate = "<title>";
		config.ClipsBookmarksFileFormat = format;
		ClearTemplateCache();

		for (int refresh = 1; refresh <= 3; refresh++)
		{
			await Load(firstAsin).UpdateBookmarksStatusAsync(LiberatedStatus.NotLiberated);
			await Load(secondAsin).UpdateBookmarksStatusAsync(LiberatedStatus.NotLiberated);

			var first = await RecordsStep(NewClip($"first book {refresh}")).ProcessAsync(Load(firstAsin));
			Assert.IsTrue(first.IsSuccess);
			var second = await RecordsStep(NewClip($"second book {refresh}")).ProcessAsync(Load(secondAsin));
			Assert.IsTrue(second.IsSuccess);
		}

		var firstBook = Load(firstAsin);
		var secondBook = Load(secondAsin);
		var directory = BookmarksFile.GetDestinationDirectory(firstBook, config);
		Assert.AreEqual(Normalize(directory), Normalize(BookmarksFile.GetDestinationDirectory(secondBook, config)));

		var firstPath = BookmarksFile.GetFilePath(firstBook, directory, config);
		var secondPath = BookmarksFile.GetFilePath(secondBook, directory, config);
		Assert.AreNotEqual(Path.GetFileName(firstPath), Path.GetFileName(secondPath), "both books were given the same file");
		Assert.AreEqual(2, Directory.GetFiles(directory).Length, "a refresh left extra copies: " + string.Join(", ", Directory.GetFiles(directory).Select(Path.GetFileName)));

		var firstText = File.ReadAllText(firstPath);
		StringAssert.Contains(firstText, "first book 3");
		Assert.IsFalse(firstText.Contains("first book 2"), "an earlier refresh was not replaced");
		Assert.IsFalse(firstText.Contains("second book"), "the second book overwrote the first book's bookmarks");

		var secondText = File.ReadAllText(secondPath);
		StringAssert.Contains(secondText, "second book 3");
		Assert.IsFalse(secondText.Contains("second book 2"), "an earlier refresh was not replaced");
		Assert.IsFalse(secondText.Contains("first book"), "the first book overwrote the second book's bookmarks");
	}

	[TestMethod]
	public void a_recorded_metadata_sidecar_is_not_taken_for_the_bookmarks_export()
	{
		var libraryBook = SeededBook(LiberatedStatus.NotLiberated);
		var config = Configuration.Instance;
		config.ClipsBookmarksFileFormat = Configuration.ClipBookmarkFormat.Json;
		var directory = Directory.CreateDirectory(Path.Combine(booksDir, "Sidecar")).FullName;
		var metadataPath = Path.Combine(directory, "Title.metadata.json");
		File.WriteAllText(metadataPath, "{}");
		FilePathCache.Insert(libraryBook.Book.AudibleProductId, metadataPath);

		var path = BookmarksFile.GetFilePath(libraryBook, directory, config);

		Assert.AreNotEqual(Normalize(metadataPath), Normalize(path));
		Assert.AreEqual(".json", Path.GetExtension(path));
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