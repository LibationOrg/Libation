using ApplicationServices;
using DataLayer;
using LibationFileManager;
using LibationUiBase.Forms;
using LibationUiBase.ProcessQueue;

namespace LibationUiBase.Tests;

/// <summary>
/// A failed later step (bookmarks, PDF) on a title whose audio is already downloaded must not turn the
/// audiobook into an error row: that disables its stoplight, Convert to Mp3 and Upload, and with automatic
/// download on the Error status makes a recount queue the title again forever (issue #1396).
/// </summary>
[TestClass]
[DoNotParallelize]
public class BookmarksFailureStatusTests
{
	/// <summary>Like on a UI thread, this is still the current context after an await.</summary>
	private sealed class QueueSynchronizationContext : SynchronizationContext
	{
		public override void Post(SendOrPostCallback d, object? state)
			=> base.Post(s =>
			{
				SetSynchronizationContext(this);
				d(s);
			}, state);
	}

	private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);
	private string tempDir = "";
	private string? previousDirectory;

	[TestInitialize]
	public void Initialize()
	{
		// ProcessQueueViewModel raises property changes through the current SynchronizationContext.
		SynchronizationContext.SetSynchronizationContext(new QueueSynchronizationContext());

		tempDir = Path.Combine(Path.GetTempPath(), "LibationBookmarksFailureTests", Path.GetRandomFileName());
		Directory.CreateDirectory(tempDir);

		previousDirectory = Environment.GetEnvironmentVariable(LibationFiles.LIBATION_FILES_DIR);
		Environment.SetEnvironmentVariable(LibationFiles.LIBATION_FILES_DIR, tempDir);
		var config = Configuration.CreateMockInstance();
		config.BadBook = Configuration.BadBookAction.Ignore;
		MessageBoxBase.ShowAsyncImpl = (_, _, _, _, _, _, _) => Task.FromResult(DialogResult.OK);
	}

	[TestCleanup]
	public void Cleanup()
	{
		MessageBoxBase.ShowAsyncImpl = null!;
		Configuration.RestoreSingletonInstance();
		Environment.SetEnvironmentVariable(LibationFiles.LIBATION_FILES_DIR, previousDirectory);
		Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
		try { Directory.Delete(tempDir, recursive: true); } catch (IOException) { }
	}

	private static LibraryBook SeededBook(string asin, LiberatedStatus bookStatus, LiberatedStatus? bookmarksStatus)
	{
		var book = new Book(new AudibleProductId(asin), asin, null, null, 1, ContentType.Product,
			[new Contributor(asin + " author")], [new Contributor(asin + " narrator")], "us");
		book.UserDefinedItem.BookStatus = bookStatus;
		book.UserDefinedItem.SetBookmarksStatus(bookmarksStatus);
		var libraryBook = new LibraryBook(book, new DateTime(2026, 8, 10), "account");
		using var context = DbContexts.GetContext();
		context.LibraryBooks.Add(libraryBook);
		context.SaveChanges();
		return libraryBook;
	}

	private static LibraryBook Load(string asin) => DbContexts.GetLibraryBook_Flat_NoTracking(asin)!;

	[TestMethod]
	public async Task a_failed_step_on_a_downloaded_book_keeps_the_audiobook_out_of_error()
	{
		SeededBook("B0FAILGOOD", LiberatedStatus.Liberated, LiberatedStatus.NotLiberated);
		var viewModel = new ProcessBookViewModel(Load("B0FAILGOOD"), Configuration.Instance);
		viewModel.AddSimulateBadBookFailure();

		var result = await viewModel.ProcessOneAsync();

		Assert.AreEqual(ProcessBookResult.FailedSkip, result);
		var saved = Load("B0FAILGOOD").Book.UserDefinedItem;
		Assert.AreEqual(LiberatedStatus.Liberated, saved.BookStatus, "the audiobook was marked Error by a failed later step");
		Assert.AreEqual(LiberatedStatus.NotLiberated, saved.BookmarksStatus);
	}

	[TestMethod]
	public async Task a_failed_step_through_the_queue_only_marks_error_when_the_audio_is_not_downloaded()
	{
		SeededBook("B0FAILAUDIO", LiberatedStatus.Liberated, LiberatedStatus.NotLiberated);
		SeededBook("B0FAILMISSING", LiberatedStatus.NotLiberated, null);

		// Each row fails through ProcessOneAsync -> GetFailureActionAsync, which returns FailedSkip and is the
		// only place that sets Error for a failed book that cannot be skipped quietly.
		var downloaded = new ProcessBookViewModel(Load("B0FAILAUDIO"), Configuration.Instance);
		downloaded.AddSimulateBadBookFailure();
		var missing = new ProcessBookViewModel(Load("B0FAILMISSING"), Configuration.Instance);
		missing.AddSimulateBadBookFailure();

		var queue = new ProcessQueueViewModel { MaxConcurrentDownloads = 2, MachineCeilingOverride = 2 };
		queue.AddToQueue([downloaded, missing]);

		var runner = queue.QueueRunner;
		Assert.IsNotNull(runner);
		Assert.AreSame(runner, await Task.WhenAny(runner, Task.Delay(Patience)), "the queue loop did not finish");
		await runner;

		Assert.AreEqual(LiberatedStatus.Liberated, Load("B0FAILAUDIO").Book.UserDefinedItem.BookStatus,
			"the downloaded audiobook was marked Error by a failed later step");
		Assert.AreEqual(LiberatedStatus.Error, Load("B0FAILMISSING").Book.UserDefinedItem.BookStatus,
			"an undownloaded book that failed was not marked Error");
	}
}