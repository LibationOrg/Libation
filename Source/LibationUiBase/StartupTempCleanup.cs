using DataLayer;
using LibationFileManager;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace LibationUiBase;

/// <summary>
/// Best-effort removal of temporary files earlier runs left behind. Started by the GUI once it owns the
/// single-instance lock, on a background thread so it never delays startup. Every step is age-gated or
/// ownership-checked so it cannot disturb a LibationCli run or another Libation install working at the same time.
/// </summary>
public static class StartupTempCleanup
{
	public static Task RunInBackground(Task<List<LibraryBook>>? libraryTask)
		=> Task.Run(async () =>
		{
			Run("stale upgrade files", () => UpgradeTempFiles.SweepStale(UpgradeTempFiles.DefaultStaleAge));
			Run("search index from an earlier version", () => SweepOldSearchIndex(Path.Combine(Configuration.Instance.LibationFiles.Location, "SearchEngine")));
			Run("trash search index from an earlier version", () => SweepOldSearchIndex(Path.Combine(Configuration.Instance.InProgress, "TempSearchEngine")));

			if (libraryTask is not null)
			{
				List<LibraryBook> library;
				try { library = await libraryTask; }
				catch { return; } // the library load reports its own failure

				Run("stale partial downloads", () => SweepPartialDownloads(library));
			}
		});

	/// <summary>
	/// Libation used to keep its search indexes in folders and now keeps them in memory. A folder written to within
	/// the last day stays, because an earlier version may still be using it.
	/// </summary>
	internal static int SweepOldSearchIndex(string folder)
	{
		if (!Directory.Exists(folder))
			return 0;

		var files = Directory.GetFiles(folder, "*", SearchOption.AllDirectories);

		// Every Lucene index has files with such names. Without one, the folder may be the user's own.
		if (!files.Any(f => Path.GetFileName(f).StartsWith("segments")))
			return 0;
		if (files.Max(File.GetLastWriteTimeUtc) > DateTime.UtcNow.AddDays(-1))
			return 0;

		Directory.Delete(folder, recursive: true);
		return 1;
	}

	internal static int SweepPartialDownloads(IReadOnlyCollection<LibraryBook> library)
	{
		// An empty library more likely means it failed to load than that every partial is an orphan.
		if (library.Count == 0)
			return 0;

		var classify = CreateClassifier(library);
		return PartialDownloadCleanup.Sweep(AudibleFileStorage.DownloadsInProgressDirectory, classify);
	}

	internal static Func<string, PartialDownloadOwner> CreateClassifier(IEnumerable<LibraryBook> library)
	{
		var status = new Dictionary<string, LiberatedStatus>(StringComparer.OrdinalIgnoreCase);
		foreach (var lb in library.Where(lb => !lb.IsDeleted && lb.Book?.AudibleProductId is not null))
			status[lb.Book.AudibleProductId] = lb.Book.UserDefinedItem.BookStatus;

		return productId
			=> !status.TryGetValue(productId, out var s) ? PartialDownloadOwner.NotInLibrary
			: s is LiberatedStatus.Liberated ? PartialDownloadOwner.Liberated
			: PartialDownloadOwner.Pending;
	}

	private static void Run(string description, Func<int> step)
	{
		try
		{
			var count = step();
			if (count > 0)
				Serilog.Log.Logger.Information("Startup cleanup removed {Count} {Description}", count, description);
		}
		catch (Exception ex)
		{
			Serilog.Log.Logger.Warning(ex, "Startup cleanup of {Description} failed", description);
		}
	}
}
