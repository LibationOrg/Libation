using DataLayer;
using LibationFileManager;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NuGet.Versioning;
using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace ApplicationServices.Tests;

/// <summary>
/// Verify Local Library (issue #1257): books marked Downloaded whose audio file is gone are set back to
/// Download Pending, without touching anything Libation cannot be sure about.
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
	{
		var folder = Path.Combine(booksDirectory, $"{asin} Book [{asin}]");
		Directory.CreateDirectory(folder);
		var path = Path.Combine(folder, $"{asin} Book [{asin}].{extension}");
		File.WriteAllText(path, "test content");
		return path;
	}

	private static async Task<LocalLibraryVerificationResult> VerifyAsync(CancellationToken cancellationToken = default)
	{
		// The Books folder listing is cached in the background; rebuild it from disk so the test is deterministic.
		AudibleFileStorage.Audio.Refresh();
		return await LocalLibraryVerification.VerifyLocalLibraryAsync(cancellationToken);
	}

	[TestMethod]
	public async Task A_downloaded_book_whose_audio_file_is_missing_is_set_to_Download_Pending()
	{
		AddBooks(NewBook("B0VERIFY01", LiberatedStatus.Liberated));

		var result = await VerifyAsync();

		Assert.AreEqual(LocalLibraryVerificationOutcome.Completed, result.Outcome);
		Assert.AreEqual(1, result.DownloadedCount);
		Assert.AreEqual(1, result.CheckedCount);
		Assert.AreEqual(1, result.ResetCount);
		Assert.AreEqual(0, result.SkippedCount);
		Assert.AreEqual(LiberatedStatus.NotLiberated, BookStatusOf("B0VERIFY01"));
	}

	[TestMethod]
	public async Task A_downloaded_book_whose_audio_file_is_on_disk_stays_Downloaded()
	{
		WriteBookFile("B0VERIFY02", "m4b");
		AddBooks(NewBook("B0VERIFY02", LiberatedStatus.Liberated));

		var result = await VerifyAsync();

		Assert.AreEqual(LocalLibraryVerificationOutcome.Completed, result.Outcome);
		Assert.AreEqual(1, result.CheckedCount);
		Assert.AreEqual(0, result.ResetCount);
		Assert.AreEqual(LiberatedStatus.Liberated, BookStatusOf("B0VERIFY02"));
	}

	[TestMethod]
	public async Task A_book_in_the_trash_is_not_checked_or_changed()
	{
		AddBooks(NewBook("B0VERIFY03", LiberatedStatus.Liberated, deleted: true));

		var result = await VerifyAsync();

		Assert.AreEqual(0, result.DownloadedCount);
		Assert.AreEqual(0, result.ResetCount);
		Assert.AreEqual(LiberatedStatus.Liberated, BookStatusOf("B0VERIFY03"));
		Assert.IsTrue(IsDeletedOf("B0VERIFY03"));
	}

	[TestMethod]
	public async Task A_book_with_only_a_PDF_downloaded_is_not_changed()
	{
		WriteBookFile("B0VERIFY04", "pdf");
		AddBooks(NewBook("B0VERIFY04", LiberatedStatus.NotLiberated, pdfStatus: LiberatedStatus.Liberated));

		var result = await VerifyAsync();

		Assert.AreEqual(0, result.DownloadedCount);
		Assert.AreEqual(0, result.ResetCount);
		Assert.AreEqual(LiberatedStatus.NotLiberated, BookStatusOf("B0VERIFY04"));
		Assert.AreEqual(LiberatedStatus.Liberated, PdfStatusOf("B0VERIFY04"));
	}

	[TestMethod]
	public async Task Resetting_a_missing_audio_file_leaves_the_PDF_status_alone()
	{
		// Only the PDF is left in the book's folder; the audio file is gone.
		WriteBookFile("B0VERIFY05", "pdf");
		AddBooks(NewBook("B0VERIFY05", LiberatedStatus.Liberated, pdfStatus: LiberatedStatus.Liberated));

		var result = await VerifyAsync();

		Assert.AreEqual(1, result.ResetCount);
		Assert.AreEqual(LiberatedStatus.NotLiberated, BookStatusOf("B0VERIFY05"));
		Assert.AreEqual(LiberatedStatus.Liberated, PdfStatusOf("B0VERIFY05"));
	}

	[TestMethod]
	public async Task A_book_with_an_Error_status_is_not_changed()
	{
		AddBooks(NewBook("B0VERIFY06", LiberatedStatus.Error));

		var result = await VerifyAsync();

		Assert.AreEqual(0, result.DownloadedCount);
		Assert.AreEqual(0, result.ResetCount);
		Assert.AreEqual(LiberatedStatus.Error, BookStatusOf("B0VERIFY06"));
	}

	[TestMethod]
	public async Task A_book_marked_Downloaded_manually_is_left_alone()
	{
		AddBooks(NewBook("B0VERIFY07", LiberatedStatus.Liberated, downloadedByLibation: false));

		var result = await VerifyAsync();

		Assert.AreEqual(LocalLibraryVerificationOutcome.Completed, result.Outcome);
		Assert.AreEqual(1, result.DownloadedCount);
		Assert.AreEqual(0, result.CheckedCount);
		Assert.AreEqual(0, result.ResetCount);
		Assert.AreEqual(1, result.SkippedCount);
		Assert.AreEqual(LiberatedStatus.Liberated, BookStatusOf("B0VERIFY07"));
	}

	[TestMethod]
	public async Task A_located_book_whose_recorded_file_is_gone_is_reset()
	{
		// Import > Locate Audiobooks marks the book Downloaded and records the path, without LastDownloaded.
		AddBooks(NewBook("B0VERIFY08", LiberatedStatus.Liberated, downloadedByLibation: false));
		FilePathCache.Insert("B0VERIFY08", Path.Combine(booksDirectory, "deleted folder", "B0VERIFY08 Book.m4b"));

		var result = await VerifyAsync();

		Assert.AreEqual(1, result.CheckedCount);
		Assert.AreEqual(1, result.ResetCount);
		Assert.AreEqual(LiberatedStatus.NotLiberated, BookStatusOf("B0VERIFY08"));
	}

	[TestMethod]
	public async Task A_book_whose_recorded_file_exists_outside_the_Books_folder_stays_Downloaded()
	{
		var archived = Path.Combine(archiveDirectory, "B0VERIFY09 Book.m4b");
		File.WriteAllText(archived, "test content");
		AddBooks(NewBook("B0VERIFY09", LiberatedStatus.Liberated, downloadedByLibation: false));
		FilePathCache.Insert("B0VERIFY09", archived);

		var result = await VerifyAsync();

		Assert.AreEqual(1, result.CheckedCount);
		Assert.AreEqual(0, result.ResetCount);
		Assert.AreEqual(LiberatedStatus.Liberated, BookStatusOf("B0VERIFY09"));
	}

	[TestMethod]
	public async Task Nothing_is_changed_when_the_naming_template_has_no_id()
	{
		var config = Configuration.Instance;
		config.FolderTemplate = "<title short>";
		config.FileTemplate = "<title>";
		AddBooks(NewBook("B0VERIFY10", LiberatedStatus.Liberated));

		var result = await VerifyAsync();

		Assert.AreEqual(LocalLibraryVerificationOutcome.TemplateMissingId, result.Outcome);
		Assert.AreEqual(0, result.ResetCount);
		Assert.AreEqual(LiberatedStatus.Liberated, BookStatusOf("B0VERIFY10"));
	}

	[TestMethod]
	public async Task Nothing_is_changed_when_the_Books_folder_is_empty()
	{
		Directory.Delete(booksDirectory, recursive: true);
		Directory.CreateDirectory(booksDirectory);
		AddBooks(NewBook("B0VERIFY11", LiberatedStatus.Liberated));

		var result = await VerifyAsync();

		Assert.AreEqual(LocalLibraryVerificationOutcome.BooksFolderEmpty, result.Outcome);
		Assert.AreEqual(0, result.ResetCount);
		Assert.AreEqual(LiberatedStatus.Liberated, BookStatusOf("B0VERIFY11"));
	}

	[TestMethod]
	public async Task Nothing_is_changed_when_no_Books_folder_is_configured()
	{
		Configuration.Instance.Books = null;
		AddBooks(NewBook("B0VERIFY12", LiberatedStatus.Liberated));

		var result = await VerifyAsync();

		Assert.AreEqual(LocalLibraryVerificationOutcome.BooksFolderEmpty, result.Outcome);
		Assert.AreEqual(0, result.ResetCount);
		Assert.AreEqual(LiberatedStatus.Liberated, BookStatusOf("B0VERIFY12"));
	}

	[TestMethod]
	public async Task Cancelling_leaves_the_library_unchanged()
	{
		AddBooks(NewBook("B0VERIFY13", LiberatedStatus.Liberated));

		await Assert.ThrowsAsync<OperationCanceledException>(() => VerifyAsync(new CancellationToken(canceled: true)));

		Assert.AreEqual(LiberatedStatus.Liberated, BookStatusOf("B0VERIFY13"));
	}

	[TestMethod]
	public async Task An_empty_library_has_nothing_to_check()
	{
		var result = await VerifyAsync();

		Assert.AreEqual(LocalLibraryVerificationOutcome.Completed, result.Outcome);
		Assert.AreEqual(0, result.DownloadedCount);
		Assert.AreEqual(0, result.CheckedCount);
		Assert.AreEqual(0, result.ResetCount);
	}
}