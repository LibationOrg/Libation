using AudibleApi;
using AudibleApi.Common;
using DataLayer;
using Dinah.Core.ErrorHandling;
using LibationFileManager;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace FileLiberator;

/// <summary>
/// Downloads only a book's clips and bookmarks, into the same file the audiobook download would write.
/// <para>
/// A bookmarks file is fetched again when the user marks the book's bookmarks 'Download Pending'
/// (issue #1396): bookmarks are usually added long after the audiobook was downloaded, and until now the
/// only way to refresh the file was to export them by hand from View Bookmarks/Clips. Modelled on
/// <see cref="DownloadPdf"/>: the same status marks a title as needing this step, and selecting the title
/// for download runs it without touching the audio.
/// </para>
/// </summary>
public class DownloadRecords : Processable, IProcessable<DownloadRecords>
{
	public override string Name => "Download Clips & Bookmarks";

	/// <summary>
	/// True for a title in the library whose bookmarks are marked 'Download Pending'. The status check
	/// matches <see cref="LibraryBookQueries.NeedsBookmarksDownload"/>.
	/// </summary>
	public override bool Validate(LibraryBook libraryBook)
		=> libraryBook.NeedsBookmarksDownload;

	/// <summary>
	/// Test seam: fetches the book's clips and bookmarks. Replaced in tests so a download can run without an
	/// Audible account. An empty list stands for "Audible has no bookmarks for this title", which is also what
	/// AudibleApi returns for a failed request today, so the download leaves the earlier file and the status
	/// alone.
	/// </summary>
	internal Func<LibraryBook, Task<IReadOnlyList<IRecord>>>? RecordsProvider { get; set; }

	public override async Task<StatusHandler> ProcessAsync(LibraryBook libraryBook)
	{
		OnBegin(libraryBook);
		string? createdDirectory = null;
		var recordsPath = "[null]";

		try
		{
			var destinationDir = BookmarksFile.GetDestinationDirectory(libraryBook, Configuration);
			if (!Directory.Exists(destinationDir))
			{
				Directory.CreateDirectory(destinationDir);
				createdDirectory = destinationDir;
			}

			recordsPath = BookmarksFile.GetFilePath(libraryBook, destinationDir, Configuration);

			var records = RecordsProvider is not null
				? await RecordsProvider(libraryBook)
				: await fetchRecordsAsync(libraryBook);

			var written = await BookmarksFile.SaveAsync(libraryBook, recordsPath, Configuration, records);

			if (written)
			{
				OnFileCreated(libraryBook, recordsPath);
				SetFileTime(libraryBook, recordsPath);
				if (Path.GetDirectoryName(recordsPath) is string outputDir)
					SetDirectoryTime(libraryBook, outputDir);
			}
			else
			{
				Serilog.Log.Logger.Information(
					"Audible returned no clips or bookmarks for {@Book}, so no bookmarks file was written and any earlier export was left alone. Its bookmarks stay marked Download Pending; a failed Audible request looks the same as an empty bookmarks list.",
					libraryBook.LogFriendly());
			}

			return new StatusHandler();
		}
		// Failures Libation attributes to Audible are left to reach ProcessSingleAsync, as DownloadPdf does.
		// A title whose download failed keeps its bookmarks marked 'Download Pending', so it is tried again.
		catch (Exception ex) when (DownloadFailureClassifier.Classify(ex) is null)
		{
			Serilog.Log.Logger.Error(ex, "Error downloading clips and bookmarks for {@Book} to {recordsPath}.", libraryBook.LogFriendly(), recordsPath);

			var result = new StatusHandler();
			result.AddError($"Error downloading clips and bookmarks. See log for details. Error summary: {ex.Message}");

			return result;
		}
		finally
		{
			removeIfLeftEmpty(createdDirectory);
			OnCompleted(libraryBook);
		}
	}

	private async Task<IReadOnlyList<IRecord>> fetchRecordsAsync(LibraryBook libraryBook)
	{
		var api = await libraryBook.GetApiAsync();
		return await api.GetRecordsAsync(libraryBook.Book.AudibleProductId);
	}

	/// <summary>
	/// A bookmarks-only download may have to create the book's folder before it has anything to put in it.
	/// Without this, every failed download would leave an empty folder in the library.
	/// </summary>
	private static void removeIfLeftEmpty(string? directory)
	{
		try
		{
			if (directory is not null && Directory.Exists(directory) && !Directory.EnumerateFileSystemEntries(directory).Any())
				Directory.Delete(directory);
		}
		catch (Exception ex)
		{
			Serilog.Log.Logger.Debug(ex, "Could not remove the empty folder left by a failed bookmarks download: {directory}", directory);
		}
	}

	public static DownloadRecords Create(Configuration config) => new() { Configuration = config };
	private DownloadRecords() { }
}