using DataLayer;
using FileLiberator;
using LibationFileManager;
using LibationUiBase.Forms;
using LibationUiBase.ProcessQueue;

namespace LibationUiBase.Tests;

/// <summary>
/// Queueing titles that only need their bookmarks fetched (issue #1396). Selecting two or more used to put
/// them through the audiobook path, which waits on the daily download limit and appends an Audiobookshelf
/// upload to a title that has no audio to download.
/// </summary>
[TestClass]
[DoNotParallelize]
public class QueueBookmarksOnlyTests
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
	private List<(string Message, string Caption)> Dialogs { get; } = [];

	[TestInitialize]
	public void Initialize()
	{
		// ProcessQueueViewModel raises property changes through the current SynchronizationContext.
		SynchronizationContext.SetSynchronizationContext(new QueueSynchronizationContext());

		tempDir = Path.Combine(Path.GetTempPath(), "LibationQueueBookmarksOnlyTests", Path.GetRandomFileName());
		Directory.CreateDirectory(tempDir);

		var config = Configuration.CreateMockInstance();
		config.Books = Path.Combine(tempDir, "Books");
		config.InProgress = Path.Combine(tempDir, "InProgress");
		Directory.CreateDirectory(config.Books);
		Directory.CreateDirectory(config.InProgress);

		MessageBoxBase.ShowAsyncImpl = (_, message, caption, _, _, _, _) =>
		{
			Dialogs.Add((message, caption));
			return Task.FromResult(DialogResult.Yes);
		};
	}

	[TestCleanup]
	public void Cleanup()
	{
		MessageBoxBase.ShowAsyncImpl = null!;
		Configuration.RestoreSingletonInstance();
		AudibleFileStorage.ReleaseDecryptScratchDirectories();

		if (Directory.Exists(tempDir))
			Directory.Delete(tempDir, recursive: true);
	}

	private static LibraryBook BookmarksOnly(string asin)
	{
		var contributor = Contributor.GetEmpty();
		var book = new Book(new AudibleProductId(asin), asin, null, null, 1, ContentType.Product, [contributor], [contributor], "us");
		book.UserDefinedItem.BookStatus = LiberatedStatus.Liberated;
		book.UserDefinedItem.SetBookmarksStatus(LiberatedStatus.NotLiberated);
		return new LibraryBook(book, new DateTime(2026, 8, 10), "account");
	}

	/// <summary>A queue whose books finish at once, recording the rows it was handed.</summary>
	private static ProcessQueueViewModel RecordingQueue(List<ProcessBookViewModel> handled)
	{
		var queue = new ProcessQueueViewModel { MaxConcurrentDownloads = 2, MachineCeilingOverride = 2 };
		queue.ProcessBookHandler = book =>
		{
			handled.Add(book);
			book.Result = ProcessBookResult.Success;
			return Task.FromResult(ProcessBookResult.Success);
		};
		return queue;
	}

	private static async Task RunQueueToCompletionAsync(ProcessQueueViewModel queue)
	{
		var runner = queue.QueueRunner;
		Assert.IsNotNull(runner, "The queue loop never started.");
		var finished = await Task.WhenAny(runner, Task.Delay(Patience));
		Assert.AreSame(runner, finished, $"The queue loop did not finish within {Patience.TotalSeconds}s.");
		await runner;
	}

	[TestMethod]
	public async Task two_titles_waiting_only_for_their_bookmarks_are_queued_for_the_bookmarks_step_only()
	{
		var handled = new List<ProcessBookViewModel>();
		var queue = RecordingQueue(handled);

		var queued = await queue.QueueDownloadDecryptAsync([BookmarksOnly("BM1"), BookmarksOnly("BM2")]);
		Assert.IsTrue(queued);
		await RunQueueToCompletionAsync(queue);

		Assert.AreEqual(0, Dialogs.Count);
		Assert.AreEqual(2, handled.Count);
		foreach (var book in handled)
		{
			Assert.IsFalse(book.IncludesBookDownload, "a bookmarks-only title was queued as an audiobook download");
			CollectionAssert.AreEqual(
				new[] { typeof(DownloadRecords) },
				book.StepTypes.ToArray(),
				"a bookmarks-only title got steps other than the bookmarks download");
		}
	}

	[TestMethod]
	public async Task a_single_title_waiting_only_for_its_bookmarks_gets_the_bookmarks_step_before_its_pdf()
	{
		var handled = new List<ProcessBookViewModel>();
		var queue = RecordingQueue(handled);
		var book = MockLibraryBook.CreateBook(
			title: "BMBOTH",
			subtitle: "Pdf And Bookmarks",
			bookStatus: LiberatedStatus.Liberated,
			pdfStatus: LiberatedStatus.NotLiberated,
			bookmarksStatus: LiberatedStatus.NotLiberated);

		var queued = await queue.QueueDownloadDecryptAsync([book]);
		Assert.IsTrue(queued);
		await RunQueueToCompletionAsync(queue);

		Assert.AreEqual(1, handled.Count);
		Assert.IsFalse(handled[0].IncludesBookDownload);
		CollectionAssert.AreEqual(
			new[] { typeof(DownloadRecords), typeof(DownloadPdf) },
			handled[0].StepTypes.ToArray(),
			"a failing PDF would run before and block the bookmarks");
	}
}