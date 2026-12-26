using ApplicationServices;
using DataLayer;
using LibationFileManager;
using Microsoft.EntityFrameworkCore;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace LibationCli.Tests;

/// <summary>
/// <c>remove</c> is how a Docker or headless user removes a book from the library (issue #1597), which the GUI
/// does with Remove from library. It moves the book to the Trash Bin and only deletes local files with --delete-files.
/// Drives the verb against a real SQLite database.
/// </summary>
[TestClass]
[DoNotParallelize]
public class RemoveOptionsTests
{
	private const string Account = "reader@example.com";

	private string tempLibationFiles = string.Empty;
	private string tempBooks = string.Empty;
	private TextWriter originalOut = Console.Out;
	private TextWriter originalError = Console.Error;
	private StringWriter capturedOut = new();
	private StringWriter capturedError = new();

	[TestInitialize]
	public void Initialize()
	{
		tempLibationFiles = Path.Combine(Path.GetTempPath(), $"libation-cli-remove-tests-{Guid.NewGuid():N}");
		tempBooks = Path.Combine(tempLibationFiles, "Books");
		Directory.CreateDirectory(tempBooks);

		Environment.SetEnvironmentVariable(LibationFiles.LIBATION_FILES_DIR, tempLibationFiles);
		Configuration.CreateMockInstance();
		Configuration.Instance.Books = tempBooks;
		Environment.ExitCode = 0;

		originalOut = Console.Out;
		originalError = Console.Error;
		capturedOut = new StringWriter();
		capturedError = new StringWriter();
		Console.SetOut(capturedOut);
		Console.SetError(capturedError);
	}

	[TestCleanup]
	public void Cleanup()
	{
		Console.SetOut(originalOut);
		Console.SetError(originalError);
		Environment.ExitCode = 0;
		Configuration.RestoreSingletonInstance();
		Environment.SetEnvironmentVariable(LibationFiles.LIBATION_FILES_DIR, null);

		try
		{
			Directory.Delete(tempLibationFiles, recursive: true);
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
		{
			// A leftover temp directory is not worth failing a test over.
		}
	}

	private string Output => capturedOut.ToString();
	private string ErrorOutput => capturedError.ToString();

	private static Book NewBook(string productId, string title, ContentType contentType)
		=> new(
			new AudibleProductId(productId),
			title,
			"",
			"",
			600,
			contentType,
			[new Contributor("Test Author")],
			[new Contributor("Test Narrator")],
			"us");

	private static LibraryBook Seed(string productId, string title, LiberatedStatus status = LiberatedStatus.NotLiberated, bool withPdf = false)
	{
		var book = NewBook(productId, title, ContentType.Product);
		book.UserDefinedItem.BookStatus = status;
		if (withPdf)
		{
			book.SetSupplementDownloadUrl($"https://example.com/{productId}.pdf");
			book.UserDefinedItem.SetPdfStatus(LiberatedStatus.Liberated);
		}

		using (var context = DbContexts.GetContext())
		{
			context.LibraryBooks.Add(new LibraryBook(book, new DateTime(2026, 1, 1), Account));
			context.SaveChanges();
		}

		return DbContexts.GetLibraryBook_Flat_NoTracking(productId, account: Account)!;
	}

	private static void SeedPodcast(string parentAsin, string parentTitle, LiberatedStatus episodeStatus, params (string Asin, string Title)[] episodes)
	{
		var date = new DateTime(2026, 1, 1);
		using var context = DbContexts.GetContext();

		var series = new Series(new AudibleSeriesId(parentAsin), parentTitle);
		context.Series.Add(series);
		context.SaveChanges();

		var parentBook = NewBook(parentAsin, parentTitle, ContentType.Parent);
		parentBook.UserDefinedItem.BookStatus = LiberatedStatus.NotLiberated;

		var episodeBooks = episodes
			.Select(episode => NewBook(episode.Asin, episode.Title, ContentType.Episode))
			.ToList();
		foreach (var episodeBook in episodeBooks)
			episodeBook.UserDefinedItem.BookStatus = episodeStatus;

		context.LibraryBooks.Add(new LibraryBook(parentBook, date, Account));
		foreach (var episodeBook in episodeBooks)
			context.LibraryBooks.Add(new LibraryBook(episodeBook, date, Account));
		context.SaveChanges();

		parentBook.UpsertSeries(series, "1", context);
		foreach (var episodeBook in episodeBooks)
			episodeBook.UpsertSeries(series, "1", context);
		context.SaveChanges();
	}

	private static bool IsInTrash(string productId)
	{
		using var context = DbContexts.GetContext();
		return context.LibraryBooks.Include(lb => lb.Book).Single(lb => lb.Book.AudibleProductId == productId).IsDeleted;
	}

	private static (bool IsDeleted, LiberatedStatus BookStatus, LiberatedStatus? PdfStatus) GetState(string productId)
	{
		using var context = DbContexts.GetContext();
		var libraryBook = context.LibraryBooks.Include(lb => lb.Book).Single(lb => lb.Book.AudibleProductId == productId);
		return (libraryBook.IsDeleted, libraryBook.Book.UserDefinedItem.BookStatus, libraryBook.Book.UserDefinedItem.PdfStatus);
	}

	private static string Touch(string path)
	{
		Directory.CreateDirectory(Path.GetDirectoryName(path)!);
		File.WriteAllText(path, "test");
		return path;
	}

	private static void MakeUndeletable(string file, string folder)
	{
		if (OperatingSystem.IsWindows())
			File.SetAttributes(file, FileAttributes.ReadOnly);
		else
			File.SetUnixFileMode(folder, UnixFileMode.UserRead | UnixFileMode.UserExecute);
	}

	private static void MakeDeletable(string file, string folder)
	{
		if (OperatingSystem.IsWindows())
		{
			if (File.Exists(file))
				File.SetAttributes(file, FileAttributes.Normal);
		}
		else
			File.SetUnixFileMode(folder, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
	}

	private static bool IsPrivilegedUnixUser()
		=> !OperatingSystem.IsWindows() && (Environment.UserName == "root" || Environment.IsPrivilegedProcess);

	[TestMethod]
	public async Task Removing_a_book_moves_it_to_the_trash_and_leaves_its_files_alone()
	{
		Seed("B0REMOVE01", "Removable Title");
		var audio = Touch(Path.Combine(tempBooks, "Test Author", "Removable Title [B0REMOVE01]", "Removable Title [B0REMOVE01].m4b"));

		await new TestableRemoveOptions { Asins = ["B0REMOVE01"] }.RunAsync();

		Assert.AreEqual(0, Environment.ExitCode);
		Assert.IsTrue(IsInTrash("B0REMOVE01"));
		Assert.IsFalse(DbContexts.GetLibrary_Flat_NoTracking().Any(lb => lb.Book.AudibleProductId == "B0REMOVE01"));
		Assert.IsTrue(File.Exists(audio), "Removing without --delete-files must not touch local files");
		StringAssert.Contains(Output, "Removable Title");
		StringAssert.Contains(Output, "B0REMOVE01");
		StringAssert.Contains(Output, "Trash Bin");
		Assert.AreEqual(string.Empty, ErrorOutput);
	}

	[TestMethod]
	public async Task Several_asins_are_removed_in_one_run_ignoring_case_brackets_and_duplicates()
	{
		Seed("B0FIRST001", "First Title");
		Seed("B0SECOND01", "Second Title");

		await new TestableRemoveOptions { Asins = ["[b0first001]", "B0SECOND01", "B0FIRST001"] }.RunAsync();

		Assert.AreEqual(0, Environment.ExitCode);
		Assert.IsTrue(IsInTrash("B0FIRST001"));
		Assert.IsTrue(IsInTrash("B0SECOND01"));
		StringAssert.Contains(Output, "First Title");
		StringAssert.Contains(Output, "Second Title");
		Assert.AreEqual(2, Output.Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries).Length);
		Assert.AreEqual(string.Empty, ErrorOutput);
	}

	[TestMethod]
	public async Task An_unknown_asin_is_reported_and_exits_3_while_known_books_are_still_removed()
	{
		Seed("B0KNOWN001", "Known Title");

		await new TestableRemoveOptions { Asins = ["B0KNOWN001", "B0MISSING1"] }.RunAsync();

		Assert.AreEqual((int)ExitCode.RunTimeError, Environment.ExitCode);
		Assert.IsTrue(IsInTrash("B0KNOWN001"));
		StringAssert.Contains(ErrorOutput, "Book with ASIN 'B0MISSING1' not found in library.");
		StringAssert.Contains(Output, "Known Title");
	}

	[TestMethod]
	public async Task A_book_already_in_the_trash_is_reported_as_such()
	{
		var book = Seed("B0INTRASH1", "Trashed Title");
		await new[] { book }.RemoveBooksAsync();

		await new TestableRemoveOptions { Asins = ["B0INTRASH1"] }.RunAsync();

		Assert.AreEqual((int)ExitCode.RunTimeError, Environment.ExitCode);
		Assert.IsTrue(IsInTrash("B0INTRASH1"));
		StringAssert.Contains(ErrorOutput, "Book with ASIN 'B0INTRASH1' is already in the Trash Bin.");
		Assert.AreEqual(string.Empty, Output);
	}

	[TestMethod]
	public async Task Delete_files_removes_the_files_of_the_removed_book_and_no_others()
	{
		Seed("B0DELETED1", "Delete Me");
		Seed("B0KEEPME01", "Keep Me");
		var folder = Path.Combine(tempBooks, "Test Author", "Delete Me [B0DELETED1]");
		var audio = Touch(Path.Combine(folder, "Delete Me [B0DELETED1].m4b"));
		var pdf = Touch(Path.Combine(folder, "Delete Me [B0DELETED1].pdf"));
		var cover = Touch(Path.Combine(folder, "Delete Me [B0DELETED1].jpg"));
		var otherBook = Touch(Path.Combine(tempBooks, "Test Author", "Keep Me [B0KEEPME01]", "Keep Me [B0KEEPME01].m4b"));

		await new TestableRemoveOptions { Asins = ["B0DELETED1"], DeleteFiles = true }.RunAsync();

		Assert.AreEqual(0, Environment.ExitCode);
		Assert.IsFalse(File.Exists(audio));
		Assert.IsFalse(File.Exists(pdf));
		Assert.IsFalse(File.Exists(cover));
		Assert.IsTrue(File.Exists(otherBook), "Another book's files must not be deleted");
		Assert.IsTrue(IsInTrash("B0DELETED1"));
		Assert.IsFalse(IsInTrash("B0KEEPME01"));
		StringAssert.Contains(Output, "Deleted file:");
		StringAssert.Contains(Output, "Delete Me [B0DELETED1].m4b");
		Assert.IsFalse(Output.Contains("B0KEEPME01", StringComparison.Ordinal));
		Assert.AreEqual(string.Empty, ErrorOutput);
	}

	[TestMethod]
	public async Task Delete_files_says_so_when_the_removed_book_has_no_files_on_disk()
	{
		Seed("B0NOFILES1", "No Files");

		await new TestableRemoveOptions { Asins = ["B0NOFILES1"], DeleteFiles = true }.RunAsync();

		Assert.AreEqual(0, Environment.ExitCode);
		Assert.IsTrue(IsInTrash("B0NOFILES1"));
		StringAssert.Contains(Output, "No local files found for B0NOFILES1.");
		Assert.AreEqual(string.Empty, ErrorOutput);
	}

	[TestMethod]
	public async Task Delete_files_exits_3_and_changes_nothing_when_a_downloaded_book_has_no_files_on_disk()
	{
		Seed("B0MISSINGDL", "Missing Downloaded", LiberatedStatus.Liberated, withPdf: true);

		await new TestableRemoveOptions { Asins = ["B0MISSINGDL"], DeleteFiles = true }.RunAsync();

		Assert.AreEqual((int)ExitCode.RunTimeError, Environment.ExitCode);
		StringAssert.Contains(ErrorOutput, "marked Downloaded");
		StringAssert.Contains(ErrorOutput, "without --delete-files");
		Assert.IsFalse(IsInTrash("B0MISSINGDL"), "A downloaded book whose files cannot be found must stay in the library");
		Assert.IsTrue(DbContexts.GetLibrary_Flat_NoTracking().Any(lb => lb.Book.AudibleProductId == "B0MISSINGDL"));
		var state = GetState("B0MISSINGDL");
		Assert.AreEqual(LiberatedStatus.Liberated, state.BookStatus);
		Assert.AreEqual<LiberatedStatus?>(LiberatedStatus.Liberated, state.PdfStatus);
		Assert.AreEqual(string.Empty, Output);
	}

	[TestMethod]
	public async Task Delete_files_exits_3_and_changes_nothing_when_a_downloaded_books_folder_cannot_be_read()
	{
		if (OperatingSystem.IsWindows())
		{
			Assert.Inconclusive("POSIX directory permissions are needed to make a folder unreadable");
			return;
		}
		if (IsPrivilegedUnixUser())
			Assert.Inconclusive("A privileged user can read a folder with no read permission");

		Seed("B0UNREADBK", "Unreadable Book Folder", LiberatedStatus.Liberated);
		var authorFolder = Path.Combine(tempBooks, "Author");
		var audio = Touch(Path.Combine(authorFolder, "Unreadable Book [B0UNREADBK]", "Unreadable Book [B0UNREADBK].m4b"));

		File.SetUnixFileMode(authorFolder, UnixFileMode.UserExecute);
		try
		{
			await new TestableRemoveOptions { Asins = ["B0UNREADBK"], DeleteFiles = true }.RunAsync();

			Assert.AreEqual((int)ExitCode.RunTimeError, Environment.ExitCode);
			Assert.IsFalse(string.IsNullOrWhiteSpace(ErrorOutput));
			Assert.IsFalse(IsInTrash("B0UNREADBK"));
			Assert.IsTrue(File.Exists(audio));
			Assert.AreEqual(LiberatedStatus.Liberated, GetState("B0UNREADBK").BookStatus);
			Assert.AreEqual(string.Empty, Output);
		}
		finally
		{
			File.SetUnixFileMode(authorFolder, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
		}
	}

	[TestMethod]
	public async Task Delete_files_with_a_podcast_series_asin_removes_its_episodes_and_their_files()
	{
		SeedPodcast("B0PODCAST1", "Test Podcast", LiberatedStatus.Liberated, ("B0EPISODE1", "Episode One"), ("B0EPISODE2", "Episode Two"));
		var seriesFolder = Path.Combine(tempBooks, "Test Author", "Test Podcast [B0PODCAST1]");
		var episodeOne = Touch(Path.Combine(seriesFolder, "Episode One [B0EPISODE1].m4b"));
		var episodeTwo = Touch(Path.Combine(seriesFolder, "Episode Two [B0EPISODE2].m4b"));
		Seed("B0KEEPME01", "Keep Me", LiberatedStatus.Liberated);
		var keep = Touch(Path.Combine(tempBooks, "Test Author", "Keep Me [B0KEEPME01]", "Keep Me [B0KEEPME01].m4b"));

		Assert.AreEqual(LiberatedStatus.Liberated, GetState("B0EPISODE1").BookStatus);

		await new TestableRemoveOptions { Asins = ["B0PODCAST1"], DeleteFiles = true }.RunAsync();

		Assert.AreEqual(0, Environment.ExitCode);
		Assert.IsFalse(File.Exists(episodeOne));
		Assert.IsFalse(File.Exists(episodeTwo));
		Assert.IsTrue(File.Exists(keep));
		Assert.IsTrue(IsInTrash("B0EPISODE1"));
		Assert.IsTrue(IsInTrash("B0EPISODE2"));
		Assert.IsFalse(IsInTrash("B0PODCAST1"), "The parent row stays in the database just as the GUI leaves it");
		Assert.AreEqual(LiberatedStatus.NotLiberated, GetState("B0EPISODE1").BookStatus);
		Assert.AreEqual(LiberatedStatus.NotLiberated, GetState("B0EPISODE2").BookStatus);
		StringAssert.Contains(Output, "Episode One");
		StringAssert.Contains(Output, "Episode Two");
		Assert.AreEqual(string.Empty, ErrorOutput);
	}

	[TestMethod]
	public async Task Delete_files_matches_only_the_path_below_the_books_folder()
	{
		Seed("1524779261", "Numeric Book", LiberatedStatus.Liberated);
		Seed("B0OTHER001", "Other Book", LiberatedStatus.Liberated);

		// The Books folder itself has the ASIN in its name. Only paths below it may be matched.
		var booksNamedWithAsin = Path.Combine(tempLibationFiles, "Books-1524779261");
		Directory.CreateDirectory(booksNamedWithAsin);
		Configuration.Instance.Books = booksNamedWithAsin;

		var own = Touch(Path.Combine(booksNamedWithAsin, "Author", "Numeric Book [1524779261]", "Numeric Book [1524779261].m4b"));
		var otherBook = Touch(Path.Combine(booksNamedWithAsin, "Author", "Other Book [B0OTHER001]", "Other Book [B0OTHER001].m4b"));
		var unrelatedText = Touch(Path.Combine(booksNamedWithAsin, "notes.txt"));

		await new TestableRemoveOptions { Asins = ["1524779261"], DeleteFiles = true }.RunAsync();

		Assert.AreEqual(0, Environment.ExitCode);
		Assert.IsFalse(File.Exists(own));
		Assert.IsTrue(File.Exists(otherBook), "Another book's audio must survive the Books folder name containing the ASIN");
		Assert.IsTrue(File.Exists(unrelatedText), "An unrelated file must survive the Books folder name containing the ASIN");
		Assert.IsTrue(IsInTrash("1524779261"));
		Assert.AreEqual(string.Empty, ErrorOutput);
	}

	[TestMethod]
	public async Task Delete_files_requires_a_whole_asin_and_does_not_match_similar_asins()
	{
		Seed("B0DELETED1", "Delete Me", LiberatedStatus.Liberated);
		Seed("B0DELETED2", "Similar Asin", LiberatedStatus.Liberated);
		var own = Touch(Path.Combine(tempBooks, "Author", "Delete Me [B0DELETED1]", "Delete Me [B0DELETED1].m4b"));
		var similar = Touch(Path.Combine(tempBooks, "Author", "Similar Asin [B0DELETED2]", "Similar Asin [B0DELETED2].m4b"));
		var longerToken = Touch(Path.Combine(tempBooks, "Author", "Misc", "xB0DELETED1y.m4b"));
		var prefixedToken = Touch(Path.Combine(tempBooks, "Author", "Misc", "B0DELETED1extra.txt"));

		await new TestableRemoveOptions { Asins = ["B0DELETED1"], DeleteFiles = true }.RunAsync();

		Assert.AreEqual(0, Environment.ExitCode);
		Assert.IsFalse(File.Exists(own));
		Assert.IsTrue(File.Exists(similar), "B0DELETED2 must not be treated as B0DELETED1");
		Assert.IsTrue(File.Exists(longerToken), "A longer token containing the ASIN must not match");
		Assert.IsTrue(File.Exists(prefixedToken), "A token that only starts with the ASIN must not match");
		Assert.IsFalse(IsInTrash("B0DELETED2"));
		StringAssert.Contains(Output, "Delete Me [B0DELETED1].m4b");
		Assert.IsFalse(Output.Contains("B0DELETED2", StringComparison.Ordinal));
		Assert.IsFalse(Output.Contains("xB0DELETED1y.m4b", StringComparison.Ordinal));
		Assert.IsFalse(Output.Contains("B0DELETED1extra.txt", StringComparison.Ordinal));
		Assert.AreEqual(string.Empty, ErrorOutput);
	}

	[TestMethod]
	public async Task Delete_files_skips_files_that_also_belong_to_a_book_staying_in_the_library()
	{
		Seed("B0SHARED01", "Shared Book One", LiberatedStatus.Liberated);
		Seed("B0SHARED02", "Shared Book Two", LiberatedStatus.Liberated);
		var shared = Touch(Path.Combine(tempBooks, "Box [B0SHARED01] [B0SHARED02]", "Shared Audio.m4b"));
		var own = Touch(Path.Combine(tempBooks, "Author", "Solo [B0SHARED01]", "Solo [B0SHARED01].m4b"));

		await new TestableRemoveOptions { Asins = ["B0SHARED01"], DeleteFiles = true }.RunAsync();

		Assert.AreEqual(0, Environment.ExitCode);
		Assert.IsTrue(File.Exists(shared), "A file in a folder shared with a remaining book must not be deleted");
		Assert.IsFalse(File.Exists(own));
		Assert.IsTrue(IsInTrash("B0SHARED01"));
		Assert.IsFalse(IsInTrash("B0SHARED02"));
		StringAssert.Contains(Output, "Skipped file");
		StringAssert.Contains(Output, "Shared Audio.m4b");
		Assert.AreEqual(string.Empty, ErrorOutput);
	}

	[TestMethod]
	public async Task Delete_files_follows_the_file_cache_but_keeps_files_shared_through_it()
	{
		Seed("B0CACHE001", "Cached Book", LiberatedStatus.Liberated);
		Seed("B0CACHE002", "Cached Keeper", LiberatedStatus.Liberated);

		var cachedFile = Touch(Path.Combine(tempBooks, "Author", "No Asin In Name.m4b"));
		FilePathCache.Insert("B0CACHE001", cachedFile);

		var sharedCached = Touch(Path.Combine(tempBooks, "Author", "Shared Cache.m4b"));
		FilePathCache.Insert("B0CACHE001", sharedCached);
		FilePathCache.Insert("B0CACHE002", sharedCached);

		await new TestableRemoveOptions { Asins = ["B0CACHE001"], DeleteFiles = true }.RunAsync();

		Assert.AreEqual(0, Environment.ExitCode);
		Assert.IsFalse(File.Exists(cachedFile), "A file known only through the file cache must be deleted");
		Assert.IsTrue(File.Exists(sharedCached), "A cached file shared with a remaining book must not be deleted");
		Assert.IsTrue(IsInTrash("B0CACHE001"));
		Assert.IsFalse(IsInTrash("B0CACHE002"));
		StringAssert.Contains(Output, "Skipped file");
		StringAssert.Contains(Output, "Shared Cache.m4b");
		Assert.AreEqual(string.Empty, ErrorOutput);
	}

	[TestMethod]
	public async Task Delete_files_detects_the_file_cache_at_all()
	{
		Seed("B0CACHE999", "Only In Cache", LiberatedStatus.Liberated);
		var cachedFile = Touch(Path.Combine(tempBooks, "Author", "Plain Name.m4b"));
		FilePathCache.Insert("B0CACHE999", cachedFile);

		await new TestableRemoveOptions { Asins = ["B0CACHE999"], DeleteFiles = true }.RunAsync();

		Assert.AreEqual(0, Environment.ExitCode);
		Assert.IsFalse(File.Exists(cachedFile));
		StringAssert.Contains(Output, "Deleted file:");
		Assert.AreEqual(string.Empty, ErrorOutput);
	}

	[TestMethod]
	public async Task Delete_files_refuses_to_run_when_the_books_folder_is_missing()
	{
		Seed("B0MISSING1", "Missing Folder Book", LiberatedStatus.Liberated);
		var missingBooks = Path.Combine(tempLibationFiles, "BooksNotMounted");
		Configuration.Instance.Books = missingBooks;

		await new TestableRemoveOptions { Asins = ["B0MISSING1"], DeleteFiles = true }.RunAsync();

		Assert.AreEqual((int)ExitCode.RunTimeError, Environment.ExitCode);
		StringAssert.Contains(ErrorOutput, "Books folder not found");
		Assert.IsFalse(Directory.Exists(missingBooks), "The Books folder must not be created as a side effect");
		Assert.IsFalse(IsInTrash("B0MISSING1"), "Nothing may be removed when the Books folder is unusable");
		Assert.AreEqual(LiberatedStatus.Liberated, GetState("B0MISSING1").BookStatus);
		Assert.AreEqual(string.Empty, Output);
	}

	[TestMethod]
	public async Task Delete_files_refuses_to_run_when_the_books_folder_cannot_be_read()
	{
		if (OperatingSystem.IsWindows())
		{
			Assert.Inconclusive("POSIX directory permissions are needed to make a folder unreadable");
			return;
		}
		if (IsPrivilegedUnixUser())
			Assert.Inconclusive("A privileged user can read a folder with no read permission");

		Seed("B0UNREAD01", "Unreadable Folder Book", LiberatedStatus.Liberated);
		var unreadableBooks = Path.Combine(tempLibationFiles, "UnreadableBooks");
		Directory.CreateDirectory(unreadableBooks);
		Configuration.Instance.Books = unreadableBooks;
		var audio = Touch(Path.Combine(unreadableBooks, "Author", "Book [B0UNREAD01]", "Book [B0UNREAD01].m4b"));

		File.SetUnixFileMode(unreadableBooks, UnixFileMode.UserExecute);
		try
		{
			await new TestableRemoveOptions { Asins = ["B0UNREAD01"], DeleteFiles = true }.RunAsync();

			Assert.AreEqual((int)ExitCode.RunTimeError, Environment.ExitCode);
			StringAssert.Contains(ErrorOutput, "cannot be read");
			Assert.IsFalse(IsInTrash("B0UNREAD01"));
			Assert.IsTrue(File.Exists(audio));
			Assert.AreEqual(LiberatedStatus.Liberated, GetState("B0UNREAD01").BookStatus);
		}
		finally
		{
			File.SetUnixFileMode(unreadableBooks, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
		}
	}

	[TestMethod]
	public async Task Delete_files_accepts_a_book_already_in_the_trash_so_a_failed_delete_can_be_retried()
	{
		var book = Seed("B0RETRY001", "Retry Book", LiberatedStatus.Liberated);
		var audio = Touch(Path.Combine(tempBooks, "Author", "Retry Book [B0RETRY001]", "Retry Book [B0RETRY001].m4b"));
		await new[] { book }.RemoveBooksAsync();
		Assert.IsTrue(IsInTrash("B0RETRY001"));

		await new TestableRemoveOptions { Asins = ["B0RETRY001"], DeleteFiles = true }.RunAsync();

		Assert.AreEqual(0, Environment.ExitCode);
		Assert.IsFalse(File.Exists(audio));
		Assert.IsTrue(IsInTrash("B0RETRY001"));
		Assert.AreEqual(LiberatedStatus.NotLiberated, GetState("B0RETRY001").BookStatus);
		StringAssert.Contains(Output, "already in the Trash Bin");
		StringAssert.Contains(Output, "Deleted file:");
		Assert.AreEqual(string.Empty, ErrorOutput);
	}

	[TestMethod]
	public async Task Delete_files_marks_the_book_and_pdf_as_download_pending_so_a_restored_book_can_be_downloaded_again()
	{
		Seed("B0RESTORE1", "Restorable Book", LiberatedStatus.Liberated, withPdf: true);
		var audio = Touch(Path.Combine(tempBooks, "Author", "Restorable Book [B0RESTORE1]", "Restorable Book [B0RESTORE1].m4b"));
		var pdf = Touch(Path.Combine(tempBooks, "Author", "Restorable Book [B0RESTORE1]", "Restorable Book [B0RESTORE1].pdf"));

		var before = GetState("B0RESTORE1");
		Assert.AreEqual(LiberatedStatus.Liberated, before.BookStatus);
		Assert.AreEqual<LiberatedStatus?>(LiberatedStatus.Liberated, before.PdfStatus);

		await new TestableRemoveOptions { Asins = ["B0RESTORE1"], DeleteFiles = true }.RunAsync();

		Assert.AreEqual(0, Environment.ExitCode);
		Assert.IsFalse(File.Exists(audio));
		Assert.IsFalse(File.Exists(pdf));
		var afterDelete = GetState("B0RESTORE1");
		Assert.AreEqual(LiberatedStatus.NotLiberated, afterDelete.BookStatus);
		Assert.AreEqual<LiberatedStatus?>(LiberatedStatus.NotLiberated, afterDelete.PdfStatus);

		var trashed = DbContexts.GetDeletedLibraryBooks().Single(lb => lb.Book.AudibleProductId == "B0RESTORE1");
		await new[] { trashed }.RestoreBooksAsync();

		Assert.IsFalse(IsInTrash("B0RESTORE1"));
		var afterRestore = GetState("B0RESTORE1");
		Assert.AreEqual(LiberatedStatus.NotLiberated, afterRestore.BookStatus);
		Assert.AreEqual<LiberatedStatus?>(LiberatedStatus.NotLiberated, afterRestore.PdfStatus);
		Assert.AreEqual(string.Empty, ErrorOutput);
	}

	[TestMethod]
	public async Task Delete_files_exits_3_when_a_file_cannot_be_deleted_and_keeps_the_book_downloadable()
	{
		if (IsPrivilegedUnixUser())
			Assert.Inconclusive("A privileged user can delete a file in a read-only folder");

		Seed("B0FAILED01", "Undeletable Book", LiberatedStatus.Liberated);
		var folder = Path.Combine(tempBooks, "Author", "Undeletable Book [B0FAILED01]");
		var audio = Touch(Path.Combine(folder, "Undeletable Book [B0FAILED01].m4b"));

		MakeUndeletable(audio, folder);
		try
		{
			await new TestableRemoveOptions { Asins = ["B0FAILED01"], DeleteFiles = true }.RunAsync();

			Assert.AreEqual((int)ExitCode.RunTimeError, Environment.ExitCode);
			StringAssert.Contains(ErrorOutput, "Could not delete file:");
			Assert.IsTrue(File.Exists(audio));
			Assert.IsTrue(IsInTrash("B0FAILED01"));
			Assert.AreEqual(LiberatedStatus.Liberated, GetState("B0FAILED01").BookStatus, "A failed delete must not mark the book as not downloaded");
		}
		finally
		{
			MakeDeletable(audio, folder);
		}
	}

	[TestMethod]
	public async Task Delete_files_deletes_files_for_every_removed_book_not_just_the_first()
	{
		Seed("B0MULTI001", "Multi One", LiberatedStatus.Liberated);
		Seed("B0MULTI002", "Multi Two", LiberatedStatus.Liberated);
		var first = Touch(Path.Combine(tempBooks, "Author", "Multi One [B0MULTI001]", "Multi One [B0MULTI001].m4b"));
		var second = Touch(Path.Combine(tempBooks, "Author", "Multi Two [B0MULTI002]", "Multi Two [B0MULTI002].m4b"));

		await new TestableRemoveOptions { Asins = ["B0MULTI001", "B0MULTI002"], DeleteFiles = true }.RunAsync();

		Assert.AreEqual(0, Environment.ExitCode);
		Assert.IsFalse(File.Exists(first));
		Assert.IsFalse(File.Exists(second));
		Assert.IsTrue(IsInTrash("B0MULTI001"));
		Assert.IsTrue(IsInTrash("B0MULTI002"));
		StringAssert.Contains(Output, "Deleted file:");
		Assert.IsFalse(Output.Contains("No local files found", StringComparison.Ordinal));
		Assert.AreEqual(string.Empty, ErrorOutput);
	}

	[TestMethod]
	public async Task Dry_run_lists_the_books_and_files_it_would_change_and_changes_nothing()
	{
		Seed("B0DRYRUN01", "Dry Run Book", LiberatedStatus.Liberated);
		var audio = Touch(Path.Combine(tempBooks, "Author", "Dry Run Book [B0DRYRUN01]", "Dry Run Book [B0DRYRUN01].m4b"));

		await new TestableRemoveOptions { Asins = ["B0DRYRUN01"], DeleteFiles = true, DryRun = true }.RunAsync();

		Assert.AreEqual(0, Environment.ExitCode);
		Assert.IsTrue(File.Exists(audio));
		Assert.IsFalse(IsInTrash("B0DRYRUN01"));
		Assert.IsTrue(DbContexts.GetLibrary_Flat_NoTracking().Any(lb => lb.Book.AudibleProductId == "B0DRYRUN01"));
		Assert.AreEqual(LiberatedStatus.Liberated, GetState("B0DRYRUN01").BookStatus);
		StringAssert.Contains(Output, "Would remove");
		StringAssert.Contains(Output, "Dry Run Book");
		StringAssert.Contains(Output, "Would delete file:");
		StringAssert.Contains(Output, "Dry Run Book [B0DRYRUN01].m4b");
		Assert.IsFalse(Output.Contains("Deleted file:", StringComparison.Ordinal));
		Assert.AreEqual(string.Empty, ErrorOutput);
	}

	[TestMethod]
	public async Task Dry_run_without_delete_files_does_not_touch_or_list_files()
	{
		Seed("B0DRYRUN02", "Dry Run Plain", LiberatedStatus.Liberated);
		var audio = Touch(Path.Combine(tempBooks, "Author", "Dry Run Plain [B0DRYRUN02]", "Dry Run Plain [B0DRYRUN02].m4b"));

		await new TestableRemoveOptions { Asins = ["B0DRYRUN02"], DryRun = true }.RunAsync();

		Assert.AreEqual(0, Environment.ExitCode);
		Assert.IsTrue(File.Exists(audio));
		Assert.IsFalse(IsInTrash("B0DRYRUN02"));
		StringAssert.Contains(Output, "Would remove");
		Assert.IsFalse(Output.Contains("Would delete file:", StringComparison.Ordinal));
		Assert.AreEqual(string.Empty, ErrorOutput);
	}

	[TestMethod]
	public async Task Running_with_no_asins_is_an_error_and_removes_nothing()
	{
		Seed("B0STAYS001", "Stays");

		await new TestableRemoveOptions { Asins = [] }.RunAsync();

		Assert.AreEqual((int)ExitCode.RunTimeError, Environment.ExitCode);
		Assert.IsFalse(IsInTrash("B0STAYS001"));
		StringAssert.Contains(ErrorOutput, "No ASINs given");
	}

	[TestMethod]
	public void Remove_verb_parses_asins_and_the_delete_files_flag()
	{
		using var error = new StringWriter();

		var outcome = Program.ParseInvocation(["remove", "B017V4IM1G", "B0SECOND01", "--delete-files", "--dry-run"], error);

		Assert.IsNull(outcome.ExitCode);
		var options = outcome.Result?.Value as RemoveOptions;
		Assert.IsNotNull(options);
		Assert.IsTrue(options.DeleteFiles);
		Assert.IsTrue(options.DryRun);
		CollectionAssert.AreEqual(new[] { "B017V4IM1G", "B0SECOND01" }, options.Asins?.ToArray());
		Assert.AreEqual(string.Empty, error.ToString());
	}

	[TestMethod]
	public void Remove_without_an_asin_is_a_parse_error()
	{
		using var error = new StringWriter();

		var outcome = Program.ParseInvocation(["remove"], error);

		Assert.AreEqual(ExitCode.ParseError, outcome.ExitCode);
		StringAssert.Contains(error.ToString(), "asins");
	}

	private sealed class TestableRemoveOptions : RemoveOptions
	{
		public Task RunAsync() => ProcessAsync();
	}
}