using DataLayer;
using LibationFileManager;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NuGet.Versioning;
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace ApplicationServices.Tests;

/// <summary>
/// Verify Local Library (issue #1257): books marked Downloaded whose audio file, or downloaded PDF, is gone are
/// found first, and only reset to Download Pending when the user agrees to it.
/// </summary>
[TestClass]
[DoNotParallelize]
public class LocalLibraryVerificationTests
{
	private string filesDirectory = string.Empty;
	private string booksDirectory = string.Empty;
	private string archiveDirectory = string.Empty;
	private string? previousDirectory;

	[TestInitialize]
	public void Initialize()
	{
		filesDirectory = Path.Combine(Path.GetTempPath(), $"libation-verify-files-{Guid.NewGuid():N}");
		booksDirectory = Path.Combine(filesDirectory, "Books");
		archiveDirectory = Path.Combine(filesDirectory, "Archive");
		Directory.CreateDirectory(booksDirectory);
		Directory.CreateDirectory(archiveDirectory);
		// A real Books folder is never empty; also keeps these tests from hitting the empty-folder guard.
		File.WriteAllText(Path.Combine(booksDirectory, "some-other-book.m4b"), "test content");
		previousDirectory = Environment.GetEnvironmentVariable(LibationFiles.LIBATION_FILES_DIR);
		Environment.SetEnvironmentVariable(LibationFiles.LIBATION_FILES_DIR, filesDirectory);
		var config = Configuration.CreateMockInstance();
		config.Books = booksDirectory;
	}

	[TestCleanup]
	public void Cleanup()
	{
		Configuration.RestoreSingletonInstance();
		Environment.SetEnvironmentVariable(LibationFiles.LIBATION_FILES_DIR, previousDirectory);
		Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
		try { Directory.Delete(filesDirectory, recursive: true); }
		catch (IOException) { }
	}

	private static LibraryBook NewBook(string asin, LiberatedStatus bookStatus, bool downloadedByLibation = true, LiberatedStatus? pdfStatus = null, bool deleted = false)
	{
		var book = new Book(new AudibleProductId(asin), asin, "", "", 600, ContentType.Product, [new Contributor(asin + " author")], [new Contributor(asin + " narrator")], "us");
		book.UserDefinedItem.BookStatus = bookStatus;
		if (pdfStatus is not null)
		{
			book.SetSupplementDownloadUrl($"https://example.com/{asin}.pdf");
			book.UserDefinedItem.PdfStatus = pdfStatus;
		}
		if (downloadedByLibation)
			book.UserDefinedItem.SetLastDownloaded(new NuGetVersion(14, 6, 0), new AudioFormat(Codec.AAC_LC, 128, 44100, 2), "1");
		return new LibraryBook(book, new DateTime(2026, 8, 15), "account") { IsDeleted = deleted };
	}

	private static void AddBooks(params LibraryBook[] books)
	{
		using var context = DbContexts.GetContext();
		context.LibraryBooks.AddRange(books);
		context.SaveChanges();
	}

	private static LiberatedStatus BookStatusOf(string asin)
	{
		using var context = DbContexts.GetContext();
		return context.Books.Single(b => b.AudibleProductId == asin).UserDefinedItem.BookStatus;
	}

	private static LiberatedStatus? PdfStatusOf(string asin)
	{
		using var context = DbContexts.GetContext();
		return context.Books.Single(b => b.AudibleProductId == asin).UserDefinedItem.PdfStatus;
	}

	private static bool IsDeletedOf(string asin)
	{
		using var context = DbContexts.GetContext();
		return context.LibraryBooks.Single(lb => lb.Book.AudibleProductId == asin).IsDeleted;
	}

	private string WriteBookFile(string asin, string extension)
		=> WriteBookFile(booksDirectory, asin, extension);

	private static string WriteBookFile(string booksRoot, string asin, string extension)
	{
		var folder = Path.Combine(booksRoot, $"{asin} Book [{asin}]");
		Directory.CreateDirectory(folder);
		var path = Path.Combine(folder, $"{asin} Book [{asin}].{extension}");
		File.WriteAllText(path, "test content");
		return path;
	}

	/// <summary>The test helper does not refresh the Books listing; FindMissing has to do that itself.</summary>
	private static async Task<LocalLibraryVerificationResult> VerifyAsync()
	{
		var result = LocalLibraryVerification.FindMissing();
		await LocalLibraryVerification.ApplyAsync(result);
		return result;
	}

	private static bool TryCreateSymbolicLink(string linkPath, string targetPath)
	{
		try
		{
			Directory.CreateSymbolicLink(linkPath, targetPath);
			return true;
		}
		catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or PlatformNotSupportedException)
		{
			return false;
		}
	}

	[TestMethod]
	public async Task Missing_books_are_reported_before_anything_is_changed()
	{
		AddBooks(NewBook("B0VERIFY01", LiberatedStatus.Liberated));

		var result = LocalLibraryVerification.FindMissing();

		Assert.AreEqual(LocalLibraryVerificationOutcome.Completed, result.Outcome);
		Assert.AreEqual(1, result.DownloadedCount);
		Assert.AreEqual(1, result.MissingAudioCount);
		Assert.AreEqual(0, result.MissingPdfCount);
		Assert.AreEqual("B0VERIFY01", result.MissingAudioBooks.Single().Book.AudibleProductId);
		// Nothing is reset until the user has seen the counts and ApplyAsync is called.
		Assert.AreEqual(LiberatedStatus.Liberated, BookStatusOf("B0VERIFY01"));

		await LocalLibraryVerification.ApplyAsync(result);
		Assert.AreEqual(LiberatedStatus.NotLiberated, BookStatusOf("B0VERIFY01"));
	}

	[TestMethod]
	public async Task A_downloaded_book_whose_audio_file_is_on_disk_stays_Downloaded()
	{
		WriteBookFile("B0VERIFY02", "m4b");
		AddBooks(NewBook("B0VERIFY02", LiberatedStatus.Liberated));

		var result = await VerifyAsync();

		Assert.AreEqual(LocalLibraryVerificationOutcome.Completed, result.Outcome);
		Assert.AreEqual(1, result.DownloadedCount);
		Assert.AreEqual(0, result.MissingAudioCount);
		Assert.AreEqual(0, result.MissingPdfCount);
		Assert.AreEqual(LiberatedStatus.Liberated, BookStatusOf("B0VERIFY02"));
	}

	[TestMethod]
	public async Task A_book_whose_file_appears_in_the_Books_folder_after_it_was_listed_is_not_reset()
	{
		var asin = "B0VERIFY03";

		// Libation lists the Books folder at startup. If the drive holding it is mounted afterwards, the listing
		// made while it was away is empty while the files are on disk. Pointing the Books path at a folder through
		// a symbolic link and then swapping the link to a folder that holds the book does the same: the file
		// watcher stays on the old folder, so only rebuilding the listing finds the file.
		Directory.Delete(booksDirectory, recursive: true);
		var emptyDrive = Path.Combine(filesDirectory, "empty-drive");
		Directory.CreateDirectory(emptyDrive);
		if (!TryCreateSymbolicLink(booksDirectory, emptyDrive))
			Assert.Inconclusive("Skipped because this machine does not allow creating symbolic links.");

		AudibleFileStorage.Audio.Refresh();
		Assert.IsNull(AudibleFileStorage.Audio.GetPath(asin));

		var mountedDrive = Path.Combine(filesDirectory, "mounted-drive");
		WriteBookFile(mountedDrive, asin, "m4b");
		Directory.Delete(booksDirectory);
		Directory.CreateSymbolicLink(booksDirectory, mountedDrive);

		AddBooks(NewBook(asin, LiberatedStatus.Liberated));

		var result = await VerifyAsync();

		Assert.AreEqual(LocalLibraryVerificationOutcome.Completed, result.Outcome);
		Assert.AreEqual(0, result.MissingAudioCount);
		Assert.AreEqual(LiberatedStatus.Liberated, BookStatusOf(asin));
	}

	[TestMethod]
	public async Task A_book_in_the_trash_is_not_checked_or_changed()
	{
		AddBooks(NewBook("B0VERIFY04", LiberatedStatus.Liberated, deleted: true));

		var result = await VerifyAsync();

		Assert.AreEqual(0, result.DownloadedCount);
		Assert.AreEqual(0, result.MissingAudioCount);
		Assert.AreEqual(LiberatedStatus.Liberated, BookStatusOf("B0VERIFY04"));
		Assert.IsTrue(IsDeletedOf("B0VERIFY04"));
	}

	[TestMethod]
	public async Task A_book_whose_audio_file_is_missing_is_reset_together_with_its_missing_PDF()
	{
		// The whole book folder was deleted, so the PDF marked Downloaded is missing too.
		AddBooks(NewBook("B0VERIFY05", LiberatedStatus.Liberated, pdfStatus: LiberatedStatus.Liberated));

		var result = LocalLibraryVerification.FindMissing();

		Assert.AreEqual(1, result.MissingAudioCount);
		Assert.AreEqual(1, result.MissingPdfCount);
		// Both wait for confirmation before anything is changed.
		Assert.AreEqual(LiberatedStatus.Liberated, BookStatusOf("B0VERIFY05"));
		Assert.AreEqual(LiberatedStatus.Liberated, PdfStatusOf("B0VERIFY05"));

		await LocalLibraryVerification.ApplyAsync(result);

		Assert.AreEqual(LiberatedStatus.NotLiberated, BookStatusOf("B0VERIFY05"));
		Assert.AreEqual(LiberatedStatus.NotLiberated, PdfStatusOf("B0VERIFY05"));
	}

	[TestMethod]
	public async Task A_missing_PDF_is_reset_while_the_audio_file_on_disk_stays_Downloaded()
	{
		WriteBookFile("B0VERIFY06", "m4b");
		AddBooks(NewBook("B0VERIFY06", LiberatedStatus.Liberated, pdfStatus: LiberatedStatus.Liberated));

		var result = await VerifyAsync();

		Assert.AreEqual(0, result.MissingAudioCount);
		Assert.AreEqual(1, result.MissingPdfCount);
		Assert.AreEqual(LiberatedStatus.Liberated, BookStatusOf("B0VERIFY06"));
		Assert.AreEqual(LiberatedStatus.NotLiberated, PdfStatusOf("B0VERIFY06"));
	}

	[TestMethod]
	public async Task A_book_whose_audio_and_PDF_are_on_disk_stays_Downloaded()
	{
		WriteBookFile("B0VERIFY07", "m4b");
		WriteBookFile("B0VERIFY07", "pdf");
		AddBooks(NewBook("B0VERIFY07", LiberatedStatus.Liberated, pdfStatus: LiberatedStatus.Liberated));

		var result = await VerifyAsync();

		Assert.AreEqual(0, result.MissingAudioCount);
		Assert.AreEqual(0, result.MissingPdfCount);
		Assert.AreEqual(LiberatedStatus.Liberated, BookStatusOf("B0VERIFY07"));
		Assert.AreEqual(LiberatedStatus.Liberated, PdfStatusOf("B0VERIFY07"));
	}

	[TestMethod]
	public async Task A_book_with_an_Error_status_is_not_changed()
	{
		AddBooks(NewBook("B0VERIFY08", LiberatedStatus.Error));

		var result = await VerifyAsync();

		Assert.AreEqual(0, result.DownloadedCount);
		Assert.AreEqual(0, result.MissingAudioCount);
		Assert.AreEqual(LiberatedStatus.Error, BookStatusOf("B0VERIFY08"));
	}

	[TestMethod]
	public async Task A_book_marked_Downloaded_by_hand_is_reported_like_any_other()
	{
		// No record of a download by Libation and no recorded path. That is also all a book located with
		// Locate Audiobooks looks like after a restart, so it is reported and only reset when the user confirms.
		AddBooks(NewBook("B0VERIFY09", LiberatedStatus.Liberated, downloadedByLibation: false));

		var result = LocalLibraryVerification.FindMissing();

		Assert.AreEqual(1, result.MissingAudioCount);
		Assert.AreEqual(LiberatedStatus.Liberated, BookStatusOf("B0VERIFY09"));

		await LocalLibraryVerification.ApplyAsync(result);

		Assert.AreEqual(LiberatedStatus.NotLiberated, BookStatusOf("B0VERIFY09"));
	}

	[TestMethod]
	public async Task A_located_book_is_still_reset_after_a_restart_dropped_its_missing_path()
	{
		// Import > Locate Audiobooks marks the book Downloaded and records the path, without LastDownloaded.
		// At every startup FilePathCache drops recorded paths whose file is gone, so after a restart nothing
		// distinguishes the book from one marked Downloaded by hand.
		AddBooks(NewBook("B0VERIFY10", LiberatedStatus.Liberated, downloadedByLibation: false));
		FilePathCache.Insert("B0VERIFY10", Path.Combine(booksDirectory, "deleted folder", "B0VERIFY10 Book.m4b"));
		// what FilePathCache.ValidateAllFiles does once at startup
		Assert.IsNull(FilePathCache.GetFirstPath("B0VERIFY10", FileType.Audio));

		var result = await VerifyAsync();

		Assert.AreEqual(1, result.MissingAudioCount);
		Assert.AreEqual(LiberatedStatus.NotLiberated, BookStatusOf("B0VERIFY10"));
	}

	[TestMethod]
	public async Task A_book_whose_recorded_file_exists_outside_the_Books_folder_stays_Downloaded()
	{
		var archived = Path.Combine(archiveDirectory, "B0VERIFY11 Book.m4b");
		File.WriteAllText(archived, "test content");
		AddBooks(NewBook("B0VERIFY11", LiberatedStatus.Liberated, downloadedByLibation: false));
		FilePathCache.Insert("B0VERIFY11", archived);

		var result = await VerifyAsync();

		Assert.AreEqual(0, result.MissingAudioCount);
		Assert.AreEqual(0, result.MissingPdfCount);
		Assert.AreEqual(LiberatedStatus.Liberated, BookStatusOf("B0VERIFY11"));
	}

	[TestMethod]
	public async Task Nothing_is_changed_when_the_naming_template_has_no_id()
	{
		var config = Configuration.Instance;
		config.FolderTemplate = "<title short>";
		config.FileTemplate = "<title>";
		AddBooks(NewBook("B0VERIFY12", LiberatedStatus.Liberated));

		var result = await VerifyAsync();

		Assert.AreEqual(LocalLibraryVerificationOutcome.TemplateMissingId, result.Outcome);
		Assert.AreEqual(0, result.MissingAudioCount);
		Assert.AreEqual(LiberatedStatus.Liberated, BookStatusOf("B0VERIFY12"));
	}

	[TestMethod]
	public async Task Nothing_is_changed_when_books_are_split_by_chapter_and_no_template_has_id()
	{
		// Split by chapter names the audio files with the chapter file template, not the file template.
		var config = Configuration.Instance;
		config.SplitFilesByChapter = true;
		config.FolderTemplate = "<title short>";
		config.FileTemplate = "<title> [<id>]";
		config.ChapterFileTemplate = "<title> - <ch# 0>";
		AddBooks(NewBook("B0VERIFY13", LiberatedStatus.Liberated));

		var result = await VerifyAsync();

		Assert.AreEqual(LocalLibraryVerificationOutcome.TemplateMissingId, result.Outcome);
		Assert.AreEqual(0, result.MissingAudioCount);
		Assert.AreEqual(LiberatedStatus.Liberated, BookStatusOf("B0VERIFY13"));
	}

	[TestMethod]
	public async Task A_chapter_split_book_is_found_by_its_chapter_file_template()
	{
		var asin = "B0VERIFY14";
		var config = Configuration.Instance;
		config.SplitFilesByChapter = true;
		config.FolderTemplate = "<title short>";
		config.FileTemplate = "<title> [<id>]";
		config.ChapterFileTemplate = "<title> - <ch# 0> - <id>";
		var folder = Path.Combine(booksDirectory, "Some Book");
		Directory.CreateDirectory(folder);
		File.WriteAllText(Path.Combine(folder, $"Some Book - 01 - {asin}.m4b"), "test content");
		AddBooks(NewBook(asin, LiberatedStatus.Liberated));

		var result = await VerifyAsync();

		Assert.AreEqual(LocalLibraryVerificationOutcome.Completed, result.Outcome);
		Assert.AreEqual(0, result.MissingAudioCount);
		Assert.AreEqual(LiberatedStatus.Liberated, BookStatusOf(asin));
	}

	[TestMethod]
	public async Task Nothing_is_changed_when_the_Books_folder_is_empty()
	{
		Directory.Delete(booksDirectory, recursive: true);
		Directory.CreateDirectory(booksDirectory);
		AddBooks(NewBook("B0VERIFY15", LiberatedStatus.Liberated));

		var result = await VerifyAsync();

		Assert.AreEqual(LocalLibraryVerificationOutcome.BooksFolderEmpty, result.Outcome);
		Assert.AreEqual(0, result.MissingAudioCount);
		Assert.AreEqual(LiberatedStatus.Liberated, BookStatusOf("B0VERIFY15"));
	}

	[TestMethod]
	public async Task Nothing_is_changed_when_the_Books_folder_only_has_stray_files()
	{
		Directory.Delete(booksDirectory, recursive: true);
		Directory.CreateDirectory(booksDirectory);
		File.WriteAllText(Path.Combine(booksDirectory, ".DS_Store"), "");
		AddBooks(NewBook("B0VERIFY16", LiberatedStatus.Liberated));

		var result = await VerifyAsync();

		Assert.AreEqual(LocalLibraryVerificationOutcome.BooksFolderEmpty, result.Outcome);
		Assert.AreEqual(0, result.MissingAudioCount);
		Assert.AreEqual(LiberatedStatus.Liberated, BookStatusOf("B0VERIFY16"));
	}

	[TestMethod]
	public async Task Nothing_is_changed_when_no_Books_folder_is_configured()
	{
		Configuration.Instance.Books = null;
		AddBooks(NewBook("B0VERIFY17", LiberatedStatus.Liberated));

		var result = await VerifyAsync();

		Assert.AreEqual(LocalLibraryVerificationOutcome.BooksFolderEmpty, result.Outcome);
		Assert.AreEqual(0, result.MissingAudioCount);
		Assert.AreEqual(LiberatedStatus.Liberated, BookStatusOf("B0VERIFY17"));
	}
}
