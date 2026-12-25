using ApplicationServices;
using LibationUiBase;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace LibationUiBase.Tests;

[TestClass]
public class LocalLibraryVerificationUiTests
{
	[TestMethod]
	public void Summary_of_a_clean_check_reports_nothing_missing()
	{
		var message = LocalLibraryVerificationUi.GetSummary(new LocalLibraryVerificationResult(LocalLibraryVerificationOutcome.Completed, DownloadedCount: 12, CheckedCount: 12, ResetCount: 0, SkippedCount: 0));

		StringAssert.Contains(message, "Checked 12 books marked 'Downloaded'");
		StringAssert.Contains(message, "Every audio file was found");
		Assert.IsFalse(message.Contains("Download Pending"));
	}

	[TestMethod]
	public void Summary_reports_how_many_books_were_marked_Download_Pending()
	{
		var message = LocalLibraryVerificationUi.GetSummary(new LocalLibraryVerificationResult(LocalLibraryVerificationOutcome.Completed, DownloadedCount: 12, CheckedCount: 12, ResetCount: 3, SkippedCount: 0));

		StringAssert.Contains(message, "3 had no audio file in the Books folder and were marked 'Download Pending'");
		StringAssert.Contains(message, "They will be downloaded again");
	}

	[TestMethod]
	public void Summary_uses_the_singular_for_one_reset_book()
	{
		var message = LocalLibraryVerificationUi.GetSummary(new LocalLibraryVerificationResult(LocalLibraryVerificationOutcome.Completed, DownloadedCount: 12, CheckedCount: 12, ResetCount: 1, SkippedCount: 0));

		StringAssert.Contains(message, "1 had no audio file in the Books folder and was marked 'Download Pending'");
		StringAssert.Contains(message, "It will be downloaded again");
	}

	[TestMethod]
	public void Summary_mentions_books_marked_Downloaded_manually()
	{
		var message = LocalLibraryVerificationUi.GetSummary(new LocalLibraryVerificationResult(LocalLibraryVerificationOutcome.Completed, DownloadedCount: 5, CheckedCount: 3, ResetCount: 1, SkippedCount: 2));

		StringAssert.Contains(message, "Checked 3 books marked 'Downloaded'");
		StringAssert.Contains(message, "2 more were left alone");
	}

	[TestMethod]
	public void Summary_explains_when_only_manual_books_were_found()
	{
		var message = LocalLibraryVerificationUi.GetSummary(new LocalLibraryVerificationResult(LocalLibraryVerificationOutcome.Completed, DownloadedCount: 4, CheckedCount: 0, ResetCount: 0, SkippedCount: 4));

		StringAssert.Contains(message, "None of the 4 books marked 'Downloaded'");
		StringAssert.Contains(message, "manually");
	}

	[TestMethod]
	public void Summary_says_there_is_nothing_to_check_without_downloaded_books()
	{
		var message = LocalLibraryVerificationUi.GetSummary(new LocalLibraryVerificationResult(LocalLibraryVerificationOutcome.Completed, DownloadedCount: 0, CheckedCount: 0, ResetCount: 0, SkippedCount: 0));

		StringAssert.Contains(message, "nothing to check");
	}

	[TestMethod]
	public void Summary_explains_an_empty_Books_folder_without_claiming_changes()
	{
		var message = LocalLibraryVerificationUi.GetSummary(new LocalLibraryVerificationResult(LocalLibraryVerificationOutcome.BooksFolderEmpty, DownloadedCount: 4, CheckedCount: 0, ResetCount: 0, SkippedCount: 4));

		StringAssert.Contains(message, "Books folder is missing, offline, or empty");
		StringAssert.Contains(message, "No books were changed");
	}

	[TestMethod]
	public void Summary_explains_a_template_without_the_id_tag()
	{
		var message = LocalLibraryVerificationUi.GetSummary(new LocalLibraryVerificationResult(LocalLibraryVerificationOutcome.TemplateMissingId, DownloadedCount: 4, CheckedCount: 0, ResetCount: 0, SkippedCount: 4));

		StringAssert.Contains(message, "<id>");
		StringAssert.Contains(message, "No books were changed");
	}
}