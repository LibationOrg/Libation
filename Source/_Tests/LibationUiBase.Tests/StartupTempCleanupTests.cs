using DataLayer;
using LibationFileManager;

namespace LibationUiBase.Tests;

[TestClass]
public class StartupTempCleanupTests
{
	private static LibraryBook LibraryBook(string asin, LiberatedStatus bookStatus, bool isDeleted = false)
	{
		var contributor = Contributor.GetEmpty();
		var book = new Book(new AudibleProductId(asin), asin, null, null, 1, ContentType.Product, [contributor], [contributor], "us");
		book.UserDefinedItem.BookStatus = bookStatus;
		return new LibraryBook(book, new DateTime(2026, 8, 10), "account") { IsDeleted = isDeleted };
	}

	[TestMethod]
	public void classifier_maps_library_state_to_partial_owner()
	{
		var classify = StartupTempCleanup.CreateClassifier(
		[
			LibraryBook("B000000001", LiberatedStatus.Liberated),
			LibraryBook("B000000002", LiberatedStatus.NotLiberated),
			LibraryBook("B000000003", LiberatedStatus.Error),
			LibraryBook("B000000004", LiberatedStatus.Liberated, isDeleted: true),
		]);

		Assert.AreEqual(PartialDownloadOwner.Liberated, classify("B000000001"));
		Assert.AreEqual(PartialDownloadOwner.Liberated, classify("b000000001"), "file names may differ in case");
		Assert.AreEqual(PartialDownloadOwner.Pending, classify("B000000002"));
		Assert.AreEqual(PartialDownloadOwner.Pending, classify("B000000003"), "an errored book may still be retried");
		Assert.AreEqual(PartialDownloadOwner.NotInLibrary, classify("B000000004"), "trashed");
		Assert.AreEqual(PartialDownloadOwner.NotInLibrary, classify("B0UNKNOWN0"));
	}

	[TestMethod]
	public void only_search_indexes_nothing_has_written_to_for_a_day_are_removed()
	{
		var root = Directory.CreateTempSubdirectory("libation-old-index-tests-").FullName;
		try
		{
			string Index(string name, int ageInDays, string fileName = "segments.gen")
			{
				var folder = Directory.CreateDirectory(Path.Combine(root, name, "sub")).Parent!.FullName;
				var file = Path.Combine(folder, "sub", fileName);
				File.WriteAllText(file, "x");
				File.SetLastWriteTimeUtc(file, DateTime.UtcNow.AddDays(-ageInDays));
				return folder;
			}
			var unused = Index("SearchEngine", ageInDays: 3);
			var inUse = Index("TempSearchEngine", ageInDays: 0);
			var notAnIndex = Index("Mine", ageInDays: 3, "notes.txt");

			Assert.AreEqual(1, StartupTempCleanup.SweepOldSearchIndex(unused));
			Assert.AreEqual(0, StartupTempCleanup.SweepOldSearchIndex(inUse));
			Assert.AreEqual(0, StartupTempCleanup.SweepOldSearchIndex(notAnIndex));
			Assert.AreEqual(0, StartupTempCleanup.SweepOldSearchIndex(Path.Combine(root, "missing")));

			Assert.IsFalse(Directory.Exists(unused));
			Assert.IsTrue(Directory.Exists(inUse), "an earlier version may be using it");
			Assert.IsTrue(Directory.Exists(notAnIndex), "it holds no search index");
		}
		finally
		{
			Directory.Delete(root, recursive: true);
		}
	}

	[TestMethod]
	public void empty_library_never_sweeps()
		=> Assert.AreEqual(0, StartupTempCleanup.SweepPartialDownloads([]));
}
