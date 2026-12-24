using CommandLine;
using DataLayer;
using LibationFileManager;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace LibationCli;

[Verb("copydb", HelpText = "Copy the local sqlite database to postgres.")]
public class CopyDbOptions : OptionsBase
{
	[Option(shortName: 'c', longName: "connectionString", HelpText = "Postgres Database connection string")]
	public string? PostgresConnectionString { get; set; }
	protected override async Task ProcessAsync()
	{
		var srcConnectionString = SqliteStorage.ConnectionString;
		var destConnectionString = PostgresConnectionString ?? Configuration.Instance.PostgresqlConnectionString;
		if (string.IsNullOrEmpty(destConnectionString))
		{
			Console.Error.WriteLine("Postgres connection string is not set. Please provide it using --connectionString or set it in the configuration.");
			Environment.ExitCode = (int)ExitCode.RunTimeError;
			return;
		}

		Console.WriteLine("Copying database to Postgres...");
		Console.WriteLine("Source: " + RedactConnectionString(srcConnectionString));
		Console.WriteLine("Destination: " + RedactConnectionString(destConnectionString));
		Console.WriteLine();

		using var source = LibationContextFactory.CreateSqlite(srcConnectionString);
		using var destination = LibationContextFactory.CreatePostgres(destConnectionString);

		await LibationContextFactory.ApplyMigrationsAsync(source, SqliteStorage.DatabasePath);

		try
		{
			Console.WriteLine("Creating destination database...");
			await LibationContextFactory.ApplyMigrationsAsync(destination, null);
			Console.WriteLine("Destination database recreated.");
			Console.WriteLine();
		}
		catch (Exception ex)
		{
			Console.Error.WriteLine($"Error recreating destination database: {ex}");
			Environment.ExitCode = (int)ExitCode.RunTimeError;
			return;
		}

		try
		{
			// Load all data from source with all navigation properties
			// EF Core will track all relationships automatically
			Console.WriteLine("Loading data from source database...");

			var books = await source.Books
				.AsNoTracking()
				.Include(b => b.UserDefinedItem)
				.Include(b => b.Supplements)
				.ToListAsync();
			Console.WriteLine($"Loaded {books.Count} books");

			var libraryBooks = await source.LibraryBooks.AsNoTracking().ToListAsync();
			Console.WriteLine($"Loaded {libraryBooks.Count} library books");

			var contributors = await source.Contributors.AsNoTracking().ToListAsync();
			Console.WriteLine($"Loaded {contributors.Count} contributors");

			var series = await source.Series.AsNoTracking().ToListAsync();
			Console.WriteLine($"Loaded {series.Count} series");

			var categories = await source.Categories.AsNoTracking().ToListAsync();
			Console.WriteLine($"Loaded {categories.Count} categories");

			var categoryLadders = await source.CategoryLadders.AsNoTracking().ToListAsync();
			Console.WriteLine($"Loaded {categoryLadders.Count} category ladders");

			// Load junction tables explicitly
			var bookContributors = await source.Set<BookContributor>().AsNoTracking().ToListAsync();
			Console.WriteLine($"Loaded {bookContributors.Count} book-contributor links");

			var seriesBooks = await source.Set<SeriesBook>().AsNoTracking().ToListAsync();
			Console.WriteLine($"Loaded {seriesBooks.Count} series-book links");

			var bookCategories = await source.Set<BookCategory>().AsNoTracking().ToListAsync();
			Console.WriteLine($"Loaded {bookCategories.Count} book-category links");

			var categoryCategoryLadders = await ReadCategoryCategoryLaddersAsync(source);
			Console.WriteLine($"Loaded {categoryCategoryLadders.Count} category-category links");

			var downloadHistory = await source.DownloadHistory.AsNoTracking().ToListAsync();
			Console.WriteLine($"Loaded {downloadHistory.Count} download history rows");

			var downloadAttemptFailures = await source.DownloadAttemptFailures.AsNoTracking().ToListAsync();
			Console.WriteLine($"Loaded {downloadAttemptFailures.Count} download attempt failures");

			Console.WriteLine();
			Console.WriteLine("Copying data to destination database...");

			// Add everything to destination context
			// Order matters due to foreign keys: independent tables first
			destination.Contributors.AddRange(contributors.Where(c => !c.IsEmpty));
			destination.Series.AddRange(series);
			destination.Categories.AddRange(categories);
			destination.CategoryLadders.AddRange(categoryLadders);
			destination.Books.AddRange(books);
			destination.LibraryBooks.AddRange(libraryBooks);
			destination.DownloadHistory.AddRange(downloadHistory);
			destination.DownloadAttemptFailures.AddRange(downloadAttemptFailures);

			// Add junction tables
			destination.Set<BookContributor>().AddRange(bookContributors);
			destination.Set<SeriesBook>().AddRange(seriesBooks);
			destination.Set<BookCategory>().AddRange(bookCategories);

			// Save all changes before inserting rows that reference the categories they point at
			await destination.SaveChangesAsync();

			// Batch CategoryCategoryLadder inserts inside a transaction: 240k+ individual
			// autocommitted INSERTs take over an hour due to per-statement round trips and fsyncs.
			const int batchSize = 1000;
			await using (var tx = await destination.Database.BeginTransactionAsync())
			{
				for (var offset = 0; offset < categoryCategoryLadders.Count; offset += batchSize)
				{
					var end = Math.Min(offset + batchSize, categoryCategoryLadders.Count);
					var values = string.Join(", ",
						categoryCategoryLadders
							.Skip(offset)
							.Take(end - offset)
							.Select(link => $"({link.CategoryId}, {link.CategoryLadderId})"));
#pragma warning disable EF1002 // values are strictly int literals (CategoryId, CategoryLadderId)
					await destination.Database.ExecuteSqlRawAsync(
						$"INSERT INTO \"CategoryCategoryLadder\" (\"_categoriesCategoryId\", \"_categoryLaddersCategoryLadderId\") VALUES {values}");
#pragma warning restore EF1002
				}
				await tx.CommitAsync();
			}

			await ResetIdentitySequencesAsync(destination);

			Console.WriteLine("All data copied successfully.");
		}
		catch (Exception ex)
		{
			Console.Error.WriteLine($"Error copying database: {ex}");
			Environment.ExitCode = (int)ExitCode.RunTimeError;
			return;
		}

		Console.WriteLine();
		Console.WriteLine("Database copy completed successfully.");
	}

	/// <summary>
	/// The Category &lt;-&gt; CategoryLadder relationship is an implicit many-to-many join table, so it has no
	/// DbSet and has to be read through SQL. Without these rows every copied ladder has no categories.
	/// </summary>
	internal static async Task<List<(int CategoryId, int CategoryLadderId)>> ReadCategoryCategoryLaddersAsync(LibationContext source)
		=> (await source.Database
			.SqlQueryRaw<CategoryCategoryLadderLink>(
				"SELECT \"_categoriesCategoryId\" AS \"CategoryId\", \"_categoryLaddersCategoryLadderId\" AS \"CategoryLadderId\" FROM \"CategoryCategoryLadder\"")
			.ToListAsync())
			.Select(link => (link.CategoryId, link.CategoryLadderId))
			.ToList();

	/// <summary>
	/// Connection strings can contain a password, and this command prints both ends to the console (and so
	/// into logs and terminal scrollback). Mask any password-like keyword before displaying one.
	/// </summary>
	internal static string RedactConnectionString(string? connectionString)
		=> string.IsNullOrEmpty(connectionString)
		? string.Empty
		// Keep the connection string as written apart from the value; quoted values may contain semicolons.
		: Regex.Replace(connectionString, @"(?i)(^|;)(\s*(?:[^=;]*password[^=;]*|pwd)\s*=\s*)(?:""(?:[^""]|"""")*""|[^;]*)", "$1$2***");

	/// <summary>
	/// Rows added to a PostgreSQL identity column keep the explicit ids that SQLite assigned, which leaves
	/// the identity sequence at 1: the first row Libation inserts after copydb then reuses an existing id.
	/// Advance every generated single-column key sequence past the copied data.
	/// </summary>
	private static async Task ResetIdentitySequencesAsync(LibationContext destination)
	{
		foreach (var (schema, table, column) in GetIdentityColumns(destination))
		{
			var qualifiedTable = string.IsNullOrEmpty(schema) ? QuoteIdentifier(table!) : $"{QuoteIdentifier(schema)}.{QuoteIdentifier(table!)}";
			var sequenceRelation = string.IsNullOrEmpty(schema) ? QuoteIdentifier(table!) : $"{QuoteIdentifier(schema)}.{QuoteIdentifier(table!)}";
			var sql = $"""
				SELECT setval(
					pg_get_serial_sequence('{sequenceRelation.Replace("'", "''")}', '{column.Replace("'", "''")}'),
					COALESCE(MAX({QuoteIdentifier(column)}), 1),
					MAX({QuoteIdentifier(column)}) IS NOT NULL)
				FROM {qualifiedTable}
				""";
			await destination.Database.ExecuteSqlRawAsync(sql);
		}
	}

	/// <summary>The single-column generated keys that PostgreSQL fills from an identity sequence.</summary>
	internal static IReadOnlyList<(string? Schema, string Table, string Column)> GetIdentityColumns(LibationContext destination)
		=> destination.Model.GetEntityTypes()
			.Select(entity =>
			{
				var table = entity.GetTableName();
				var key = entity.FindPrimaryKey();
				if (table is null || key is null || key.Properties.Count != 1)
					return default;

				var property = key.Properties[0];
				var clrType = Nullable.GetUnderlyingType(property.ClrType) ?? property.ClrType;
				if (property.ValueGenerated != ValueGenerated.OnAdd || (clrType != typeof(int) && clrType != typeof(long)))
					return default;

				return (Schema: entity.GetSchema(), Table: table, Column: property.GetColumnName());
			})
			.Where(column => column.Table is not null)
			.Distinct()
			.ToList();

	private static string QuoteIdentifier(string identifier)
		=> "\"" + identifier.Replace("\"", "\"\"") + "\"";

	private sealed class CategoryCategoryLadderLink
	{
		public int CategoryId { get; set; }
		public int CategoryLadderId { get; set; }
	}
}
