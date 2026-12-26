using DataLayer;
using FileManager;
using LibationFileManager;
using LibationFileManager.Templates;
using Serilog;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Templates = LibationFileManager.Templates.Templates;

namespace ApplicationServices;

public enum LocalLibraryVerificationOutcome
{
	/// <summary>Downloaded books were checked. See <see cref="LocalLibraryVerificationResult"/> for the missing files.</summary>
	Completed,
	/// <summary>The Books folder is missing, offline, or holds no audio files, so no missing file can be proven.</summary>
	BooksFolderEmpty,
	/// <summary>The naming template lacks &lt;id&gt; (ASIN), so files cannot be matched to books.</summary>
	TemplateMissingId
}

/// <summary>Result of <see cref="LocalLibraryVerification.FindMissing"/>.</summary>
public sealed record LocalLibraryVerificationResult(
	LocalLibraryVerificationOutcome Outcome,
	int DownloadedCount,
	IReadOnlyList<LibraryBook> MissingAudioBooks,
	IReadOnlyList<LibraryBook> MissingPdfBooks)
{
	public int MissingAudioCount => MissingAudioBooks.Count;
	public int MissingPdfCount => MissingPdfBooks.Count;
	public bool HasMissingFiles => MissingAudioCount > 0 || MissingPdfCount > 0;
}

/// <summary>
/// Checks that books marked Downloaded still have their audio file, and their PDF if it is marked Downloaded, in
/// the Books folder (issue #1257). <see cref="FindMissing"/> changes nothing so the user can first be told how many
/// books are missing; <see cref="ApplyAsync"/> then marks the missing ones Download Pending so the next liberate
/// downloads them again.
/// </summary>
public static class LocalLibraryVerification
{
	/// <summary>
	/// Finds books marked <see cref="LiberatedStatus.Liberated"/> whose audio file, or whose downloaded PDF, is no
	/// longer on disk. Files are looked up the same way Libation does everywhere else
	/// (<see cref="AudibleFileStorage.Audio"/>, <see cref="AudibleFileStorage.Supplement"/>): the recorded file
	/// paths, then an ASIN search of the Books folder. Recorded paths include files found earlier with
	/// Import &gt; Locate Audiobooks, so a located book is found wherever its file is.
	/// <para>
	/// The Books folder listing is rebuilt from disk first. It is built at startup and kept current by a file
	/// watcher, so it misses a drive that is mounted at the same path after Libation started, and it is empty
	/// when the folder is not responding. Looking books up against a listing like that would mark books that are
	/// on disk as missing.
	/// </para>
	/// Nothing is changed by this method. Books in the trash and books with an Error status are never considered.
	/// </summary>
	public static LocalLibraryVerificationResult FindMissing()
	{
		var downloaded = DbContexts.GetLibrary_Flat_NoTracking()
			.Where(lb => lb.Book.UserDefinedItem.BookStatus is LiberatedStatus.Liberated)
			.ToList();

		if (downloaded.Count == 0)
			return new(LocalLibraryVerificationOutcome.Completed, 0, [], []);

		if (!TemplatesIncludeId())
			return new(LocalLibraryVerificationOutcome.TemplateMissingId, downloaded.Count, [], []);

		if (AudibleFileStorage.BooksDirectory is null)
			return new(LocalLibraryVerificationOutcome.BooksFolderEmpty, downloaded.Count, [], []);

		AudibleFileStorage.Audio.Refresh();

		var missingAudio = new List<LibraryBook>();
		var missingPdf = new List<LibraryBook>();

		foreach (var libraryBook in downloaded)
		{
			var productId = libraryBook.Book.AudibleProductId;

			if (AudibleFileStorage.Audio.GetPath(productId) is null)
				missingAudio.Add(libraryBook);

			// The same rule as BulkSetDownloadStatus: only a PDF marked Downloaded is set back. Error records that
			// Audible has no PDF to give, which a missing file does nothing to contradict (issue #1973).
			if (libraryBook.Book.UserDefinedItem.PdfStatus is LiberatedStatus.Liberated
				&& AudibleFileStorage.Supplement.GetPath(productId) is null)
				missingPdf.Add(libraryBook);
		}

		// A missing or unmounted Books folder is recreated as an empty folder, and an unmounted drive can leave
		// only stray files such as .DS_Store behind. When not one book was found, a folder without a single audio
		// file means the location is unavailable, not that every book is gone. Files kept outside the Books folder
		// are still found through the path cache, so this cannot hide a missing book that was only moved.
		if (missingAudio.Count == downloaded.Count && !BooksFolderHasAudioFiles())
			return new(LocalLibraryVerificationOutcome.BooksFolderEmpty, downloaded.Count, [], []);

		return new(LocalLibraryVerificationOutcome.Completed, downloaded.Count, missingAudio, missingPdf);
	}

	/// <summary>Marks the missing books, and the PDFs whose file is missing, Download Pending.</summary>
	public static async Task ApplyAsync(LocalLibraryVerificationResult result)
	{
		if (!result.HasMissingFiles)
			return;

		if (result.MissingAudioBooks.Count > 0)
			await result.MissingAudioBooks.UpdateBookStatusAsync(LiberatedStatus.NotLiberated);

		if (result.MissingPdfBooks.Count > 0)
			await result.MissingPdfBooks.UpdatePdfStatusAsync(LiberatedStatus.NotLiberated);

		Log.Information("Local library verification marked {AudioCount} of {DownloadedCount} books marked Downloaded and {PdfCount} PDFs Download Pending",
			result.MissingAudioCount, result.DownloadedCount, result.MissingPdfCount);
	}

	/// <summary>
	/// Without &lt;id&gt; in the folder name, each file needs &lt;id&gt; in its own name to be found. Audio files
	/// are named by the chapter file template when splitting by chapter and by the file template otherwise; PDFs
	/// always use the file template.
	/// </summary>
	private static bool TemplatesIncludeId()
	{
		static bool UsesId<T>(string templateText) where T : Templates, ITemplate, new()
			=> Templates.GetTemplate<T>(templateText).TagsInUse.Any(tag => tag.TagName == TemplateTags.Id.TagName);

		var config = Configuration.Instance;
		if (UsesId<Templates.FolderTemplate>(config.FolderTemplate))
			return true;

		if (!UsesId<Templates.FileTemplate>(config.FileTemplate))
			return false;

		return !config.SplitFilesByChapter || UsesId<Templates.ChapterFileTemplate>(config.ChapterFileTemplate);
	}

	/// <summary>
	/// A missing or unmounted Books folder is recreated as an empty folder, so an empty folder is treated like an
	/// unavailable one instead of resetting every book in the library.
	/// </summary>
	private static bool BooksFolderHasAudioFiles()
	{
		if (AudibleFileStorage.BooksDirectory is not LongPath books)
			return false;

		try
		{
			var audioExtensions = FileTypes.GetExtensions(FileType.Audio)
				.Select(ext => "." + ext)
				.ToHashSet(StringComparer.OrdinalIgnoreCase);

			return FileUtility.SaferEnumerateFiles(books, "*", SearchOption.AllDirectories)
				.Any(file => audioExtensions.Contains(Path.GetExtension((string)file)));
		}
		catch (Exception ex)
		{
			Log.Warning(ex, "Could not read the Books folder {@BooksDirectory}", (string)books);
			return false;
		}
	}
}
