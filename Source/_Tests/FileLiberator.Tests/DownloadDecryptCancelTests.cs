using AaxDecrypter;
using LibationFileManager;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;

namespace FileLiberator.Tests;

/// <summary>
/// Cancelling a download has to come back as "Cancelled". It used to come back as "Decrypt failed" (which opens
/// the bad-book dialog) when the cancel landed during the download, and as success when it landed during the
/// move to Books.
/// </summary>
[TestClass]
[DoNotParallelize]
public class DownloadDecryptCancelTests
{
	private string root = string.Empty;

	[TestInitialize]
	public void Initialize()
	{
		root = Directory.CreateTempSubdirectory("DownloadDecryptCancelTests").FullName;
		Environment.SetEnvironmentVariable(LibationFiles.LIBATION_FILES_DIR, root);
		Configuration.CreateMockInstance();
	}

	[TestCleanup]
	public void Cleanup()
	{
		Configuration.RestoreSingletonInstance();
		Environment.SetEnvironmentVariable(LibationFiles.LIBATION_FILES_DIR, null);
		Directory.Delete(root, recursive: true);
	}

	// Stopping the downloader makes ProcessAsync resume on another thread and check the token straight away.
	[TestMethod]
	public async Task cancel_cancels_the_token_before_stopping_the_downloader()
	{
		using var cts = new CancellationTokenSource();
		var downloader = new RecordingDownloader(root, cts.Token);
		var step = DownloadDecryptBook.Create(Configuration.Instance);
		SetField(step, "cancellationTokenSource", cts);
		SetField(step, "abDownloader", downloader);

		await step.CancelAsync();

		Assert.IsTrue(downloader.Cancelled);
		Assert.IsTrue(downloader.TokenWasCancelledFirst);
	}

	[TestMethod]
	public async Task a_cancelled_move_throws()
	{
		var move = Task.FromCanceled(new CancellationToken(canceled: true));

		await Assert.ThrowsAsync<TaskCanceledException>(() => DownloadDecryptBook.AwaitFinalizationTasksAsync(move, Task.CompletedTask));
	}

	[TestMethod]
	public async Task a_failed_move_throws_its_own_exception()
	{
		var move = Task.FromException(new IOException("disk"));
		var coverArt = Task.FromException(new InvalidOperationException("cover"));

		var ex = await Assert.ThrowsAsync<IOException>(() => DownloadDecryptBook.AwaitFinalizationTasksAsync(move, coverArt));
		Assert.AreEqual("disk", ex.Message);
	}

	[TestMethod]
	public async Task other_failures_are_ignored_once_the_move_succeeded()
	{
		var coverArt = Task.FromException(new InvalidOperationException("cover"));

		await DownloadDecryptBook.AwaitFinalizationTasksAsync(Task.CompletedTask, coverArt);
	}

	private static void SetField(object target, string name, object value)
	{
		var field = typeof(DownloadDecryptBook).GetField(name, BindingFlags.NonPublic | BindingFlags.Instance)
			?? throw new MissingFieldException(nameof(DownloadDecryptBook), name);
		field.SetValue(target, value);
	}

	private sealed class RecordingDownloader(string root, CancellationToken token)
		: UnencryptedAudiobookDownloader(Path.Combine(root, "out"), Path.Combine(root, "cache"), new UnencryptedDownloadTests.Options("http://127.0.0.1/"))
	{
		public bool Cancelled { get; private set; }
		public bool TokenWasCancelledFirst { get; private set; }

		public override Task CancelAsync()
		{
			Cancelled = true;
			TokenWasCancelledFirst = token.IsCancellationRequested;
			return Task.CompletedTask;
		}
	}
}
