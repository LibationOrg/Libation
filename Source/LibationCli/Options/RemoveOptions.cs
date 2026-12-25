using ApplicationServices;
using CommandLine;
using DataLayer;
using FileManager;
using LibationFileManager;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace LibationCli;

/// <summary>
/// Moves books out of the library the way the GUI's "Remove from library" does: they go to the Trash Bin,
/// where a later scan leaves them and the GUI can restore them (issue #1597: Docker and headless users
/// had no way to remove a book). Local files are only touched when <c>--delete-files</c> asks for it.
/// </summary>
[Verb("remove", HelpText = "Remove books from your library. They move to the Trash Bin and their local files are kept unless --delete-files is given.")]
public class RemoveOptions : OptionsBase
{
	[Option("delete-files", HelpText = "Also delete the files Libation finds on disk for each removed book (audio, PDFs, cover art, cue sheets, exports). Without this, no files are touched.")]
	public bool DeleteFiles { get; set; }

	[Value(0, MetaName = "asins", Required = true, HelpText = "Product IDs (ASINs) of the books to remove from your library (moved to Trash Bin).")]
	public IEnumerable<string>? Asins { get; set; }

	protected override async Task ProcessAsync()
	{
		var asins = (Asins ?? [])
			.Select(asin => asin?.Trim().TrimStart('[').TrimEnd(']') ?? string.Empty)
			.Where(asin => asin.Length > 0)
			.Distinct(StringComparer.OrdinalIgnoreCase)
			.ToArray();

		if (asins.Length == 0)
		{
			Console.Error.WriteLine("No ASINs given. Name at least one book: libationcli remove <ASIN> [<ASIN> ...]");
			Environment.ExitCode = (int)ExitCode.RunTimeError;
			return;
		}

		var found = new List<(string Asin, LibraryBook Book)>();
		var notFound = new List<string>();
		foreach (var asin in asins)
		{
			if (DbContexts.GetLibraryBook_Flat_NoTracking(asin, caseSensative: false) is LibraryBook book)
				found.Add((book.Book.AudibleProductId, book));
			else
				notFound.Add(asin);
		}

		if (found.Count > 0)
		{
			await found.Select(f => f.Book).RemoveBooksAsync();

			foreach (var (asin, book) in found)
				Console.WriteLine($"Removed \"{book.Book.TitleWithSubtitle}\" ({asin}) from your library (moved to Trash Bin).");

			if (DeleteFiles)
				DeleteBookFiles(found);
		}

		if (notFound.Count > 0)
		{
			var inTrash = DbContexts.GetDeletedLibraryBooks()
				.Where(lb => lb.IsDeleted)
				.Select(lb => lb.Book.AudibleProductId)
				.ToHashSet(StringComparer.OrdinalIgnoreCase);

			foreach (var asin in notFound)
				Console.Error.WriteLine(inTrash.Contains(asin)
					? $"Book with ASIN '{asin}' is already in the Trash Bin."
					: $"Book with ASIN '{asin}' not found in library.");

			Environment.ExitCode = (int)ExitCode.RunTimeError;
		}
	}

	private static void DeleteBookFiles(IReadOnlyList<(string Asin, LibraryBook Book)> removedBooks)
	{
		LongPath[] booksFiles;
		try
		{
			booksFiles = AudibleFileStorage.BooksDirectory is { } books
				? FileUtility.SaferEnumerateFiles(books, "*", SearchOption.AllDirectories).ToArray()
				: [];
		}
		catch (Exception ex)
		{
			Console.Error.WriteLine($"Could not read the Books directory, so no local files were deleted: {ex.Message}");
			Serilog.Log.Logger.Error(ex, "Could not read the Books directory while removing books");
			Environment.ExitCode = (int)ExitCode.RunTimeError;
			return;
		}

		foreach (var (asin, _) in removedBooks)
		{
			var files = booksFiles
				.Where(path => path.Path.Contains(asin, StringComparison.OrdinalIgnoreCase))
				.Concat(FilePathCache.GetFiles(asin).Select(cached => cached.path))
				.Distinct()
				.OrderBy(path => path.PathWithoutPrefix, StringComparer.OrdinalIgnoreCase)
				.ToArray();

			if (files.Length == 0)
			{
				Console.WriteLine($"No local files found for {asin}.");
				continue;
			}

			foreach (var file in files)
			{
				if (FileUtility.TrySaferDelete(file))
					Console.WriteLine($"Deleted file: {file.PathWithoutPrefix}");
				else
				{
					Console.Error.WriteLine($"Could not delete file: {file.PathWithoutPrefix}");
					Environment.ExitCode = (int)ExitCode.RunTimeError;
				}
			}
		}
	}
}