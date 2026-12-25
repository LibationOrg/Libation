using DataLayer;
using FileManager;
using LibationFileManager;
using LibationFileManager.Templates;
using Templates = LibationFileManager.Templates.Templates;
using Serilog;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace ApplicationServices;

public enum LocalLibraryVerificationOutcome
{
	/// <summary>Downloaded books were checked. Any whose audio file is missing were reset to Download Pending.</summary>
	Completed,
	/// <summary>The Books folder is missing, offline, or empty, so no missing file could be proven.</summary>
	BooksFolderEmpty,
	/// <summary>Neither the folder nor the file naming template contains &lt;id&gt; (ASIN), so files cannot be matched to books.</summary>
	TemplateMissingId
}

public sealed record LocalLibraryVerificationResult(
	LocalLibraryVerificationOutcome Outcome,
	int DownloadedCount,
	int CheckedCount,
	int ResetCount,
	int SkippedCount);

/// <summary>
/// Checks that books marked Downloaded still have an audio file in the Books folder, and marks the ones whose
/// file is missing as Download Pending so the next liberate downloads them again (issue #1257).
/// </summary>
public static class LocalLibraryVerification
{
	/// <summary>
	/// Conservative on purpose. Only books marked <see cref="LiberatedStatus.Liberated"/> that Libation has a
	/// record of downloading are checked, and a book is only reset when its audio file cannot be found by the same
	/// lookup Libation uses everywhere else (<see cref="AudibleFileStorage.Audio"/>): the path cache and an ASIN
	/// search of the Books folder. Books in the trash, books with an Error status, PDF-only downloads and books
	/// marked Downloaded by hand (no download record) are left alone. When the Books folder or the naming
	/// template cannot locate files, nothing is changed.
	/// </summary>
	public static async Task<LocalLibraryVerificationResult> VerifyLocalLibraryAsync(CancellationToken cancellationToken = default)
	{
		var downloaded = DbContexts.GetLibrary_Flat_NoTracking()
			.Where(lb => lb.Book.UserDefinedItem.BookStatus is LiberatedStatus.Liberated)
			.ToList();

		if (downloaded.Count == 0)
			return new(LocalLibraryVerificationOutcome.Completed, 0, 0, 0, 0);

		if (!BooksFolderHasFiles())
			return new(LocalLibraryVerificationOutcome.BooksFolderEmpty, downloaded.Count, 0, 0, downloaded.Count);

		if (!TemplatesIncludeId())
			return new(LocalLibraryVerificationOutcome.TemplateMissingId, downloaded.Count, 0, 0, downloaded.Count);

		var missing = new List<LibraryBook>();
		var checkedCount = 0;
		foreach (var libraryBook in downloaded)
		{
			cancellationToken.ThrowIfCancellationRequested();

			if (!HasDownloadRecord(libraryBook))
				continue;

			checkedCount++;
			if (AudibleFileStorage.Audio.GetPath(libraryBook.Book.AudibleProductId) is null)
				missing.Add(libraryBook);
		}

		if (missing.Count > 0)
			await missing.UpdateBookStatusAsync(LiberatedStatus.NotLiberated);

		Log.Information("Local library verification checked {CheckedCount} of {DownloadedCount} books marked Downloaded; {ResetCount} missing audio files were marked Download Pending",
			checkedCount, downloaded.Count, missing.Count);

		return new(LocalLibraryVerificationOutcome.Completed, downloaded.Count, checkedCount, missing.Count, downloaded.Count - checkedCount);
	}

	/// <summary>
	/// A book marked Downloaded by hand (Visible Books > Set book 'Downloaded' status manually, or a CLI status
	/// override) has neither record. It may have no file by design, for example a book renamed without an ASIN
	/// or stored offline, so it is not checked.
	/// </summary>
	private static bool HasDownloadRecord(LibraryBook libraryBook)
		=> libraryBook.Book.UserDefinedItem.LastDownloaded is not null
		|| FilePathCache.HasEntry(libraryBook.Book.AudibleProductId, FileType.Audio);

	/// <summary>
	/// A missing or unmounted Books folder is recreated as an empty folder, so an empty folder is treated like an
	/// unavailable one instead of resetting every book in the library.
	/// </summary>
	private static bool BooksFolderHasFiles()
	{
		if (AudibleFileStorage.BooksDirectory is not LongPath books)
			return false;

		try
		{
			return Directory.EnumerateFileSystemEntries(books).Any();
		}
		catch (Exception ex)
		{
			Log.Warning(ex, "Could not read the Books folder {@BooksDirectory}", (string)books);
			return false;
		}
	}

	private static bool TemplatesIncludeId()
	{
		static bool UsesId(Templates template)
			=> template.TagsInUse.Any(tag => tag.TagName == TemplateTags.Id.TagName);

		var folder = Templates.GetTemplate<Templates.FolderTemplate>(Configuration.Instance.FolderTemplate);
		var file = Templates.GetTemplate<Templates.FileTemplate>(Configuration.Instance.FileTemplate);
		return UsesId(folder) || UsesId(file);
	}
}