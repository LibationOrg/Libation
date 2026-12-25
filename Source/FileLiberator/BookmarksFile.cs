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
	/// The path a clips/bookmarks file is written to. With OverwriteExisting on, an existing file is the one
	/// that gets replaced, which is what lets an update replace the previous export.
	/// </summary>
	public static string GetFilePath(LibraryBook libraryBook, string destinationDirectory, Configuration config)
		=> AudibleFileStorage.Audio.GetCustomDirFilename(
			libraryBook,
			destinationDirectory,
			extension: GetExtension(config),
			returnFirstExisting: config.OverwriteExisting);

	/// <summary>
	/// Replaces the file at <paramref name="recordsPath"/> with <paramref name="records"/> in the configured
	/// format and records the bookmarks as saved.
	/// </summary>
	/// <returns>
	/// False when there are no records to write. No file is created then, and any earlier export has been
	/// deleted the same way a book download replaces one, but the bookmarks are still recorded as saved: the
	/// library now matches what Audible has.
	/// </returns>
	public static async Task<bool> SaveAsync(LibraryBook libraryBook, string recordsPath, Configuration config, IEnumerable<IRecord> records)
	{
		if (File.Exists(recordsPath))
			FileUtility.SaferDelete(recordsPath);

		var written = RecordExporter.Export(recordsPath, libraryBook, config.ClipsBookmarksFileFormat, records);

		await libraryBook.UpdateBookmarksStatusAsync(LiberatedStatus.Liberated);

		return written;
	}
}