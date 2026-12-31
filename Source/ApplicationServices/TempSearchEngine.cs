using DataLayer;
using LibationSearchEngine;
using System.Collections.Generic;

namespace ApplicationServices;

/// <summary>Searches a set of books other than the library, such as the trash bin, without touching the library's index.</summary>
public class TempSearchEngine : ISearchEngine
{
	// Volatile because the trash bin fills it on one thread and searches it on another.
	private volatile SearchEngine? searchEngine;

	public bool ReindexSearchEngine(IEnumerable<LibraryBook> books)
	{
		try
		{
			searchEngine = new SearchEngine(books);
			return true;
		}
		catch
		{
			return false;
		}
	}
	public SearchResultSet? GetSearchResultSet(string? searchString)
	{
		if (string.IsNullOrEmpty(searchString))
			return null;

		try
		{
			return searchEngine?.Search(searchString);
		}
		catch
		{
			return null;
		}
	}
}
