using DataLayer;
using LibationSearchEngine;
using Serilog;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace ApplicationServices;

/// <summary>A search failed because the library could not be read. The query itself was never looked at.</summary>
public class LibraryUnreadableException(Exception innerException) : Exception(innerException.Message, innerException);

public static class SearchEngineCommands
{
	/// <summary>
	/// Held by an update until its <see cref="SearchEngineUpdated"/> handlers return, because the WinForms grid cannot
	/// take two at once. Separate from <see cref="IndexLock"/>, because a handler can wait for the UI thread while the UI
	/// thread waits to search. For the same reason, never update from the UI thread.
	/// </summary>
	private static readonly object UpdateLock = new();

	/// <summary>Held by searches and updates, so a search never sees a half-finished update.</summary>
	private static readonly object IndexLock = new();

	/// <summary>
	/// The library's index. Null until something searches, and again after an update fails. The next search then builds it
	/// from the database, so there is nothing to update while it is null.
	/// </summary>
	private static SearchEngine? index;

	/// <summary>True once any update has run, which makes a library loaded at startup too old to index.</summary>
	private static bool libraryChanged;

	private static SearchEngine buildIndex(List<LibraryBook>? libraryBooks = null)
	{
		try
		{
			return new(libraryBooks?.WithoutParents() ?? DbContexts.GetLibrary_Flat_NoTracking());
		}
		catch (Exception ex)
		{
			throw new LibraryUnreadableException(ex);
		}
	}

	#region Search
	public static SearchResultSet Search(string searchString)
	{
		lock (IndexLock)
			return (index ??= buildIndex()).Search(searchString);
	}

	/// <summary>Builds the index before the user searches, which spares them the wait.</summary>
	/// <param name="startupLibrary">
	/// The library as loaded at startup, which saves reading it again. Not used if a scan or an edit came in since, or if
	/// it is empty, because the GUIs also start with an empty library when they could not read it.
	/// </param>
	public static Task PrepareAsync(List<LibraryBook>? startupLibrary = null) => Task.Run(() =>
	{
		try
		{
			lock (IndexLock)
				index ??= buildIndex(libraryChanged || startupLibrary is not { Count: > 0 } ? null : startupLibrary);
		}
		catch (Exception ex)
		{
			Log.Warning(ex, "Could not prepare the search index.");
		}
	});
	#endregion

	public static event EventHandler? SearchEngineUpdated;

	#region Update
	/// <summary>Rebuilds the index after a scan, which can change any book.</summary>
	public static void OnLibrarySizeChanged(List<LibraryBook> libraryBooks)
		=> tryUpdate(_ => new SearchEngine(libraryBooks.WithoutParents()));

	/// <summary>Updates the index after these books, and no others, were added to or removed from the library.</summary>
	public static void OnBooksMoved(IEnumerable<LibraryBook> books)
		=> tryUpdate(engine => updateBooks(engine, books));

	/// <summary>Updates the index after book details, tags or statuses were committed.</summary>
	public static void OnBookUserDefinedItemCommitted(IEnumerable<LibraryBook> books)
		=> tryUpdate(engine => updateBooks(engine, books));

	/// <summary>
	/// The database change that triggers an update is committed before the update runs, so a failure here is logged
	/// instead of propagated. Letting it escape reported a successful scan as "Error importing library", and, since this
	/// is the first subscriber to those events, stopped the handlers that refresh the grid and the backup counts from
	/// running at all.
	/// </summary>
	private static void tryUpdate(Func<SearchEngine, SearchEngine> update)
	{
		lock (UpdateLock)
		{
			try
			{
				lock (IndexLock)
				{
					libraryChanged = true;
					var current = index;
					index = null; // stays null if the update throws, so no search sees half of it
					if (current is not null)
						index = update(current);
				}
				SearchEngineUpdated?.Invoke(null, EventArgs.Empty);
			}
			catch (Exception ex)
			{
				Log.Error(ex, "Failed to update the search index. Library changes are saved, and the next search builds a new index from them.");
			}
		}
	}

	/// <summary>Makes the entries of these books match the database. A book that is no longer in the library loses its entry.</summary>
	private static SearchEngine updateBooks(SearchEngine engine, IEnumerable<LibraryBook> books)
	{
		var saved = DbContexts.GetSavedBooks(books).WithoutParents().ToList();
		var savedIds = saved.Select(lb => lb.Book.AudibleProductId).ToHashSet();
		var ids = books.Select(lb => lb.Book.AudibleProductId).ToHashSet();

		// An update replaces every entry with the same product id, so it loses the other copy of a book that is
		// in the library twice.
		if (DbContexts.GetBackupStates().Count(b => ids.Contains(b.AudibleProductId)) != savedIds.Count)
			return buildIndex();

		engine.UpdateBooks(saved, ids.Except(savedIds));
		return engine;
	}
	#endregion

	/// <summary>Forgets the index, for a test that switches to another library.</summary>
	internal static void Reset()
	{
		lock (IndexLock)
		{
			index = null;
			libraryChanged = false;
		}
	}
}
