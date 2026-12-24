using DataLayer;
using Microsoft.EntityFrameworkCore;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.Linq;
using System.Threading.Tasks;

namespace LibationCli.Tests;

[TestClass]
public class CopyDbOptionsTests
{
	[TestMethod]
	public void copydb_masks_the_password_before_printing_the_connection_string()
	{
		var shown = CopyDbOptions.RedactConnectionString(
			"Host=db.local;Port=5432;Database=libation;Username=libation;Password=s3cr3t");

		StringAssert.Contains(shown, "Host=db.local");
		StringAssert.Contains(shown, "Database=libation");
		StringAssert.Contains(shown, "***");
		Assert.IsFalse(shown.Contains("s3cr3t"), shown);
	}

	[TestMethod]
	[DataRow("Host=localhost;Pwd=hunter2;Database=libation")]
	[DataRow("host=localhost;PASSWORD=hunter2;database=libation")]
	[DataRow("Host=localhost;Password=\"hunter;2\";Database=libation")]
	public void copydb_masks_every_spelling_of_the_password_keyword(string connectionString)
	{
		var shown = CopyDbOptions.RedactConnectionString(connectionString);

		Assert.IsFalse(shown.Contains("hunter"), shown);
		StringAssert.Contains(shown, "***");
	}

	[TestMethod]
	public void copydb_prints_an_empty_connection_string_as_empty()
		=> Assert.AreEqual(string.Empty, CopyDbOptions.RedactConnectionString(null));

	[TestMethod]
	public void copydb_advances_the_identity_sequence_of_every_copied_table_with_a_generated_key()
	{
		using var context = LibationContextFactory.CreatePostgres("Host=localhost;Database=libation;Username=postgres");
		var columns = CopyDbOptions.GetIdentityColumns(context)
			.Select(c => (c.Table, c.Column))
			.ToHashSet();

		foreach (var expected in new[]
		{
			("Books", "BookId"),
			("Contributors", "ContributorId"),
			("Series", "SeriesId"),
			("Categories", "CategoryId"),
			("CategoryLadders", "CategoryLadderId"),
			("DownloadHistory", "DownloadHistoryId"),
			("DownloadAttemptFailures", "DownloadAttemptFailureId"),
			("Supplement", "SupplementId"),
		})
			Assert.Contains(expected, columns, $"missing identity column for {expected.Item1}.{expected.Item2}");

		// Junction tables have composite keys and no sequence.
		Assert.IsFalse(columns.Any(c => c.Table is "BookCategory" or "CategoryCategoryLadder"));
		Assert.AreEqual(8, columns.Count, string.Join(", ", columns.Select(c => $"{c.Table}.{c.Column}")));
	}
	[TestMethod]
	public async Task copydb_reads_the_implicit_category_category_ladder_links()
	{
		using var source = LibationContextFactory.CreateSqlite("Data Source=:memory:");
		await source.Database.OpenConnectionAsync();
		await source.Database.ExecuteSqlRawAsync("""CREATE TABLE "CategoryCategoryLadder" ("_categoriesCategoryId" INTEGER NOT NULL, "_categoryLaddersCategoryLadderId" INTEGER NOT NULL)""");
		await source.Database.ExecuteSqlRawAsync("""INSERT INTO "CategoryCategoryLadder" VALUES (7, 11), (8, 11)""");

		var links = await CopyDbOptions.ReadCategoryCategoryLaddersAsync(source);

		CollectionAssert.AreEquivalent(new[] { (7, 11), (8, 11) }, links);
	}

}
