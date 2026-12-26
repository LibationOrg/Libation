using ApplicationServices;
using Dinah.Core;
using System.Collections.Generic;
using System.Text;

namespace LibationUiBase;

/// <summary>Copy for Verify Local Library (issue #1257), shared by both front ends.</summary>
public static class LocalLibraryVerificationUi
{
	public const string Caption = "Verify Local Library";

	/// <summary>
	/// Question shown before anything is changed, the way BulkSetDownloadStatus asks. Tells the user how many
	/// books are missing out of how many are marked Downloaded, and points to Locate Audiobooks in case the files
	/// were moved.
	/// </summary>
	public static string GetConfirmation(LocalLibraryVerificationResult result)
	{
		var lines = new List<string>();
		if (result.MissingAudioCount > 0)
			lines.Add($"{result.MissingAudioCount} of {result.DownloadedCount} books marked 'Downloaded' {(result.MissingAudioCount == 1 ? "has" : "have")} no audio file in the Books folder.");
		if (result.MissingPdfCount > 0)
			lines.Add($"{result.MissingPdfCount} of {result.DownloadedCount} books marked 'Downloaded' {(result.MissingPdfCount == 1 ? "has" : "have")} a PDF marked 'Downloaded' but no PDF file.");

		string question = (result.MissingAudioCount > 0, result.MissingPdfCount > 0) switch
		{
			(true, true) => "Mark these books and PDFs 'Download Pending'?",
			(true, false) => "Mark them 'Download Pending'?",
			_ => "Mark their PDFs 'Download Pending'?"
		};

		return string.Join("\r\n", lines)
			+ $"\r\n\r\n{question} If you moved files to another folder, choose No and run Import > Locate Audiobooks on the new folder first. "
			+ "Books marked 'Downloaded' manually are included when Libation can't find their file.";
	}

	/// <summary>Shown when the check could not run, found nothing missing, or after the missing files were reset.</summary>
	public static string GetSummary(LocalLibraryVerificationResult result)
	{
		switch (result.Outcome)
		{
			case LocalLibraryVerificationOutcome.BooksFolderEmpty:
				return "Libation can't check your downloaded books because the Books folder is missing, offline, or has no audio files.\r\n\r\nCheck the Books location in Settings and try again. No books were changed.";
			case LocalLibraryVerificationOutcome.TemplateMissingId:
				return "Libation can't check your downloaded books because your naming template doesn't include <id> (the ASIN), so files can't be matched to books.\r\n\r\n"
					+ "Add <id> to the folder template, or to the file template (and to the chapter file template if you split books into files by chapter), in Settings and try again. "
					+ "Adding <id> only affects new downloads: it does not rename the files you already have. Import > Locate Audiobooks can find your existing files again. No books were changed.";
			default:
				return getCompletedSummary(result);
		}
	}

	private static string getCompletedSummary(LocalLibraryVerificationResult result)
	{
		if (result.DownloadedCount == 0)
			return "No books are marked 'Downloaded', so there is nothing to check.";

		string summary = $"Checked {"book".PluralizeWithCount(result.DownloadedCount)} marked 'Downloaded'.";

		if (!result.HasMissingFiles)
			return $"{summary}\r\n\r\nEvery audio file was found.";

		var missing = new StringBuilder();
		if (result.MissingAudioCount > 0)
			missing.Append($"{result.MissingAudioCount} had no audio file in the Books folder");
		if (result.MissingAudioCount > 0 && result.MissingPdfCount > 0)
			missing.Append(" and ");
		if (result.MissingPdfCount > 0)
			missing.Append($"{result.MissingPdfCount} had a PDF marked 'Downloaded' but no PDF file");

		return $"{summary}\r\n\r\n{missing}. They were marked 'Download Pending' so Libation downloads them again the next time you liberate your library.";
	}
}
