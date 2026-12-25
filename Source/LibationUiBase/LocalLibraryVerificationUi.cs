using ApplicationServices;
using Dinah.Core;

namespace LibationUiBase;

/// <summary>Copy for Verify Local Library (issue #1257), shared by both front ends.</summary>
public static class LocalLibraryVerificationUi
{
	public const string Caption = "Verify Local Library";

	public const string Confirmation = """
		Libation will check that each book marked 'Downloaded' still has its audio file in your Books folder.

		Books whose audio file is missing will be marked 'Download Pending' so they can be downloaded again.

		Books in the trash, books with an Error status, PDF-only downloads and books with no record of being downloaded by Libation (such as books marked 'Downloaded' manually) are not changed. This may take a while for a large library.
		""";

	public static string GetSummary(LocalLibraryVerificationResult result)
	{
		switch (result.Outcome)
		{
			case LocalLibraryVerificationOutcome.BooksFolderEmpty:
				return "Libation can't check your downloaded books because the Books folder is missing, offline, or empty.\r\n\r\nCheck the Books location in Settings and try again. No books were changed.";
			case LocalLibraryVerificationOutcome.TemplateMissingId:
				return "Libation can't check your downloaded books because your naming template doesn't include <id> (the ASIN), so files can't be matched to books.\r\n\r\nAdd <id> to the folder or file template in Settings and try again. No books were changed.";
			default:
				return getCompletedSummary(result);
		}
	}

	private static string getCompletedSummary(LocalLibraryVerificationResult result)
	{
		if (result.DownloadedCount == 0)
			return "No books are marked 'Downloaded', so there is nothing to check.";

		if (result.CheckedCount == 0)
			return $"None of the {result.DownloadedCount} books marked 'Downloaded' have a record of being downloaded by Libation, so nothing was checked. Books marked 'Downloaded' manually (no download record) are left alone.";

		string summary;
		if (result.ResetCount == 0)
		{
			summary = $"Checked {"book".PluralizeWithCount(result.CheckedCount)} marked 'Downloaded'. Every audio file was found.";
		}
		else
		{
			string itThey = result.ResetCount == 1 ? "It" : "They";
			string wasWere = result.ResetCount == 1 ? "was" : "were";
			summary = $"Checked {"book".PluralizeWithCount(result.CheckedCount)} marked 'Downloaded'.\r\n\r\n{result.ResetCount} had no audio file in the Books folder and {wasWere} marked 'Download Pending'. {itThey} will be downloaded again the next time you liberate your library.";
		}

		if (result.SkippedCount > 0)
		{
			bool one = result.SkippedCount == 1;
			summary += $"\r\n\r\n{result.SkippedCount} more {(one ? "was" : "were")} left alone because Libation has no record of downloading {(one ? "it" : "them")} (they may have been marked 'Downloaded' manually).";
		}

		return summary;
	}
}