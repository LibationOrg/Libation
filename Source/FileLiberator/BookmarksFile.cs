using ApplicationServices;
using AudibleApi.Common;
using DataLayer;
using FileManager;
using LibationFileManager;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace FileLiberator;

/// <summary>
/// Where a book's clips/bookmarks file goes and how it is (re)written. Shared by the automatic download
/// that runs alongside the audiobook and by the bookmarks-only <see cref="DownloadRecords"/> step, so both
/// put the file in the same place, in the same format, and record the same download status.
/// </summary>
internal static class BookmarksFile
{
	/// <summary>The configured export format as a file extension.</summary>
	public static string GetExtension(Configuration config)
		=> FileUtility.GetStandardizedExtension(config.ClipsBookmarksFileFormat.ToString().ToLowerInvariant());

	/// <summary>
	/// The book's folder: the folder its audio file is in, or where the naming templates would put it when no
	/// audio file is on disk. Same choice a PDF-only download makes, so a bookmarks export joins the book's
	/// other files even if they were named by an older template or moved by hand.
	/// </summary>
	public static string GetDestinationDirectory(LibraryBook libraryBook, Configuration config)
		=> Path.GetDirectoryName(AudibleFileStorage.Audio.GetPath(libraryBook.Book.AudibleProductId))
		?? AudibleFileStorage.Audio.GetDestinationDirectory(libraryBook, config);

	/// <summary>
	/// The path a clips/bookmarks file is written to. A refresh replaces the earlier export of this book instead
	/// of leaving Title (1).csv, Title (2).csv beside it. Where two books share a folder and file template, the
	/// file already recorded for this book's ASIN is replaced, so refreshing one book cannot overwrite another
	/// book's export.
	/// </summary>
	public static string GetFilePath(LibraryBook libraryBook, string destinationDirectory, Configuration config)
	{
		var extension = GetExtension(config);

		var recorded = FilePathCache.GetFiles(libraryBook.Book.AudibleProductId)
			.Select(file => (string)file.path)
			.FirstOrDefault(path => isRecordedExport(path, destinationDirectory, extension));

		return recorded
			?? AudibleFileStorage.Audio.GetCustomDirFilename(
				libraryBook,
				destinationDirectory,
				extension: extension,
				returnFirstExisting: config.OverwriteExisting);
	}

	private static bool isRecordedExport(string path, string destinationDirectory, string extension)
	{
		// The metadata sidecar is recorded under the same ASIN and, for JSON exports, has the same extension.
		if (path.EndsWith(".metadata.json", StringComparison.OrdinalIgnoreCase)
			|| !path.EndsWith(extension, StringComparison.OrdinalIgnoreCase))
			return false;

		var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
		var pathDirectory = Path.GetDirectoryName(path) is string directory
			? Path.TrimEndingDirectorySeparator(directory)
			: string.Empty;
		return string.Equals(pathDirectory, Path.TrimEndingDirectorySeparator(destinationDirectory), comparison);
	}

	/// <summary>
	/// Writes <paramref name="records"/> to <paramref name="recordsPath"/> in the configured format, replacing
	/// any earlier export there, and records the bookmarks as saved once the new file is in place.
	/// </summary>
	/// <returns>
	/// False when there are no records to write. An empty list is also what AudibleApi returns today for a
	/// failed request other than 404, so it cannot be told from "this book has no bookmarks": no file is
	/// written or deleted and the bookmarks status is left as it was. A file is only swapped in once the
	/// export has succeeded, so a failed export leaves the earlier file intact.
	/// </returns>
	public static async Task<bool> SaveAsync(LibraryBook libraryBook, string recordsPath, Configuration config, IEnumerable<IRecord> records)
	{
		var recordList = records.ToList();
		if (recordList.Count == 0)
			return false;

		// Export beside the destination and move it over the old file, so a failed export cannot destroy the
		// previous one.
		var tempPath = Path.Combine(
			Path.GetDirectoryName(recordsPath) ?? string.Empty,
			Path.GetFileNameWithoutExtension(recordsPath) + ".tmp" + Path.GetExtension(recordsPath));

		try
		{
			if (!RecordExporter.Export(tempPath, libraryBook, config.ClipsBookmarksFileFormat, recordList))
				return false;

			File.Move(tempPath, recordsPath, overwrite: true);

			await libraryBook.UpdateBookmarksStatusAsync(LiberatedStatus.Liberated);

			return true;
		}
		finally
		{
			try
			{
				if (File.Exists(tempPath))
					File.Delete(tempPath);
			}
			catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
			{
				Serilog.Log.Logger.Debug(ex, "Could not remove the temporary bookmarks export {tempPath}", tempPath);
			}
		}
	}
}