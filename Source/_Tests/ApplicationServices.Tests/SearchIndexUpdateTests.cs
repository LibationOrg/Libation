using ApplicationServices;
using DataLayer;
using LibationFileManager;
using Microsoft.Data.Sqlite;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace ApplicationServices.Tests;

/// <summary>The search index lives in memory and follows the database, which is the only copy on disk.</summary>
[TestClass]
[DoNotParallelize]
public class SearchIndexUpdateTests
{
	private const string Asin = "B0TEST0001";
	private string directory = string.Empty;
	private string? previousDirectory;

	[TestInitialize]
	public void Initialize()
	{
		directory = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), $"libation-search-index-tests-{Guid.NewGuid():N}")).FullName;
		previousDirectory = Environment.GetEnvironmentVariable(LibationFiles.LIBATION_FILES_DIR);
		Environment.SetEnvironmentVariable(LibationFiles.LIBATION_FILES_DIR, directory);
		MigratedDatabase.CreateIn(directory);
		SearchEngineCommands.Reset();
		Configuration.CreateMockInstance();
		using var context = DbContexts.GetContext();
		context.LibraryBooks.Add(NewBook(Asin, "Hound of the Baskervilles"));
		context.SaveChanges();
	}

	[TestCleanup]
	public void Cleanup()
	{
		Configuration.RestoreSingletonInstance();
		Environment.SetEnvironmentVariable(LibationFiles.LIBATION_FILES_DIR, previousDirectory);
		SqliteConnection.ClearAllPools();
		try { Directory.Delete(directory, recursive: true); } catch (IOException) { }
	}

	private static LibraryBook NewBook(string asin, string title)
		=> new(new Book(new AudibleProductId(asin), title, "", "", 600, ContentType.Product, [new Contributor(asin + " author")], [new Contributor(asin + " narrator")], "us"), new DateTime(2026, 8, 15), "account");

	private static LibraryBook Load() => DbContexts.GetLibraryBook_Flat_NoTracking(Asin)!;
	private static int Count(string query) => SearchEngineCommands.Search(query).Docs.Count();

	[TestMethod]
	public void searching_writes_nothing_to_disk()
	{
		var before = Directory.GetFileSystemEntries(directory, "*", SearchOption.AllDirectories);

		Assert.AreEqual(1, Count("Baskervilles"));

		CollectionAssert.AreEquivalent(before, Directory.GetFileSystemEntries(directory, "*", SearchOption.AllDirectories));
	}

	[TestMethod]
	public async Task the_first_search_finds_changes_made_before_it()
	{
		await Load().UpdateTagsAsync("edited");
		SearchEngineCommands.OnBookUserDefinedItemCommitted([Load()]);

		Assert.AreEqual(1, Count("tags:edited"));
	}

	[TestMethod]
	public void the_library_loaded_at_startup_is_not_read_again()
	{
		var library = DbContexts.GetLibrary_Flat_NoTracking(includeParents: true);

		WithUnreadableDatabase(() =>
		{
			SearchEngineCommands.PrepareAsync(library).GetAwaiter().GetResult();
			Assert.AreEqual(1, Count("Baskervilles"));
		});
	}

	/// <summary>An automatic scan starts with the window, so it can finish before the index is first built.</summary>
	[TestMethod]
	public async Task a_change_made_after_the_library_was_loaded_is_found()
	{
		var library = DbContexts.GetLibrary_Flat_NoTracking(includeParents: true);
		await Load().UpdateTagsAsync("edited");
		SearchEngineCommands.OnBookUserDefinedItemCommitted([Load()]);

		await SearchEngineCommands.PrepareAsync(library);

		Assert.AreEqual(1, Count("tags:edited"));
	}

	/// <summary>The GUIs start with an empty library when they could not read it.</summary>
	[TestMethod]
	public async Task an_empty_startup_library_is_not_trusted()
	{
		await SearchEngineCommands.PrepareAsync([]);

		Assert.AreEqual(1, Count("Baskervilles"));
	}

	[TestMethod]
	public void a_scan_replaces_what_the_index_holds()
	{
		Assert.AreEqual(1, Count("*:*"));

		SearchEngineCommands.OnLibrarySizeChanged([NewBook("B0SCANNED1", "Scanned one"), NewBook("B0SCANNED2", "Scanned two")]);

		Assert.AreEqual(2, Count("scanned"));
		Assert.AreEqual(0, Count("Baskervilles"));
	}

	/// <summary>
	/// A library change is saved before the index is updated. Letting this failure escape reported a successful scan as
	/// "Error importing library" and kept the other handlers of the change from running.
	/// </summary>
	[TestMethod]
	public async Task a_failed_update_does_not_escape_and_the_next_search_catches_up()
	{
		Assert.AreEqual(0, Count("tags:edited"));
		await Load().UpdateTagsAsync("edited");
		var changed = Load();

		WithUnreadableDatabase(() => SearchEngineCommands.OnBookUserDefinedItemCommitted([changed]));

		Assert.AreEqual(1, Count("tags:edited"));
	}

	/// <summary>Otherwise the user is told that a perfectly good filter is bad.</summary>
	[TestMethod]
	public void a_search_that_cannot_read_the_library_does_not_blame_the_query()
		=> WithUnreadableDatabase(() => Assert.ThrowsExactly<LibraryUnreadableException>(() => Count("Baskervilles")));

	/// <summary>
	/// The WinForms grid changes its list in this handler, waiting for the UI thread halfway. That thread may be waiting
	/// for a search, so searches have to go on meanwhile, while a second update has to wait.
	/// </summary>
	[TestMethod]
	public async Task update_handlers_run_one_at_a_time_and_do_not_block_searches()
	{
		Assert.AreEqual(1, Count("Baskervilles"));
		var book = Load();
		int running = 0, most = 0, handled = 0, searched = 0;

		void Handler(object? sender, EventArgs e)
		{
			most = Math.Max(most, Interlocked.Increment(ref running));
			if (Task.Run(() => Count("Baskervilles")).Wait(TimeSpan.FromSeconds(10)))
				Interlocked.Increment(ref searched);
			Thread.Sleep(50);
			Interlocked.Decrement(ref running);
			Interlocked.Increment(ref handled);
		}

		SearchEngineCommands.SearchEngineUpdated += Handler;
		try
		{
			await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => Task.Run(() => SearchEngineCommands.OnBookUserDefinedItemCommitted([book]))));
		}
		finally
		{
			SearchEngineCommands.SearchEngineUpdated -= Handler;
		}

		Assert.AreEqual(4, handled);
		Assert.AreEqual(1, most, "handlers running at once");
		Assert.AreEqual(4, searched, "searches that finished while a handler ran");
	}

	private void WithUnreadableDatabase(Action action)
	{
		var database = Path.Combine(directory, "LibationContext.db");
		SqliteConnection.ClearAllPools();
		var contents = File.ReadAllBytes(database);
		File.WriteAllText(database, "not a database");
		try
		{
			action();
		}
		finally
		{
			SqliteConnection.ClearAllPools();
			File.WriteAllBytes(database, contents);
		}
	}
}
