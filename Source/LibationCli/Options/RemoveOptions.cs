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
	// Book paths on Windows can arrive with a \\?\ prefix (stripped by PathWithoutPrefix), and Windows and
	// macOS file systems are case-insensitive while Linux is not.
	private static readonly bool CaseInsensitivePaths = !OperatingSystem.IsLinux();
	private static readonly StringComparison PathComparison = CaseInsensitivePaths ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
	private static readonly StringComparer PathComparer = CaseInsensitivePaths ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

	[Option("delete-files", HelpText = "Also delete the local files Libation finds for each removed book (audio, PDFs, cover art, cue sheets, exports) and set the book and PDF back to Download Pending. Files shared with a book that stays in your library are skipped.")]
	public bool DeleteFiles { get; set; }

	[Option("dry-run", HelpText = "Show which books would be removed and which files --delete-files would delete, without changing anything.")]
	public bool DryRun { get; set; }

	[Value(0, MetaName = "asins", Required = true, HelpText = "Product IDs (ASINs) of the books to remove from your library (moved to Trash Bin). A podcast series ASIN removes its episodes.")]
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

		// Check the Books folder before anything is touched. AudibleFileStorage.BooksDirectory would create a
		// missing folder, which makes an unmounted drive look like an empty library and reports success.
		LongPath? booksDirectory = null;
		if (DeleteFiles && !TryGetBooksDirectory(out booksDirectory, out var booksError))
		{
			Console.Error.WriteLine(booksError);
			Serilog.Log.Logger.Error("Refusing remove --delete-files: {Reason}", booksError);
			Environment.ExitCode = (int)ExitCode.RunTimeError;
			return;
		}

		var activeLibrary = DbContexts.GetLibrary_Flat_NoTracking(includeParents: true);
		List<LibraryBook>? trashedLibrary = null;
		List<LibraryBook> TrashedLibrary() => trashedLibrary ??= DbContexts.GetDeletedLibraryBooks().Where(lb => lb.IsDeleted).ToList();

		var booksToRemove = new List<LibraryBook>();
		var booksToRetry = new List<LibraryBook>();
		var seenBooks = new HashSet<LibraryBook>();
		var errors = new List<string>();

		foreach (var asin in asins)
		{
			var activeMatches = activeLibrary
				.Where(lb => lb.Book.AudibleProductId.Equals(asin, StringComparison.OrdinalIgnoreCase))
				.ToList();

			if (activeMatches.Any(lb => lb.Book.IsEpisodeParent()))
			{
				// The GUI removes the episodes shown under a series row, and leaves the parent row itself.
				// Removing only the folder's parent ASIN used to delete the episodes' files while the
				// episodes stayed in the library as Downloaded.
				var parents = activeMatches.Where(lb => lb.Book.IsEpisodeParent()).ToList();
				var activeEpisodes = parents.SelectMany(parent => activeLibrary.FindChildren(parent)).ToList();
				var trashedEpisodes = DeleteFiles
					? parents.SelectMany(parent => TrashedLibrary().FindChildren(parent)).ToList()
					: [];

				if (activeEpisodes.Count == 0 && trashedEpisodes.Count == 0)
				{
					errors.Add($"Podcast series with ASIN '{asin}' has no episodes in your library to remove.");
					continue;
				}

				AddBooks(activeEpisodes, booksToRemove, seenBooks);
				AddBooks(trashedEpisodes, booksToRetry, seenBooks);
				continue;
			}

			if (activeMatches.Count > 0)
			{
				AddBooks(activeMatches, booksToRemove, seenBooks);
				continue;
			}

			var trashedMatches = TrashedLibrary()
				.Where(lb => lb.Book.AudibleProductId.Equals(asin, StringComparison.OrdinalIgnoreCase))
				.ToList();

			if (trashedMatches.Count == 0)
			{
				errors.Add($"Book with ASIN '{asin}' not found in library.");
				continue;
			}

			if (!DeleteFiles)
			{
				errors.Add($"Book with ASIN '{asin}' is already in the Trash Bin. Use --delete-files to delete its local files.");
				continue;
			}

			// A failed --delete-files run leaves the book in the Trash Bin with its files still on disk.
			// Accepting books that are already there is what makes a retry possible.
			if (trashedMatches.Any(lb => lb.Book.IsEpisodeParent()))
			{
				var parents = trashedMatches.Where(lb => lb.Book.IsEpisodeParent()).ToList();
				var trashedEpisodes = parents.SelectMany(parent => TrashedLibrary().FindChildren(parent)).ToList();
				if (trashedEpisodes.Count > 0)
					trashedMatches = trashedEpisodes;
			}
			AddBooks(trashedMatches, booksToRetry, seenBooks);
		}

		if (errors.Count > 0)
		{
			foreach (var error in errors)
				Console.Error.WriteLine(error);
			Environment.ExitCode = (int)ExitCode.RunTimeError;
		}

		// The Books folder is read into a snapshot before anything changes, so the same run can be repeated
		// if it fails partway through.
		BooksFileSnapshot? fileSnapshot = null;
		if (DeleteFiles && (booksToRemove.Count > 0 || booksToRetry.Count > 0))
		{
			fileSnapshot = TakeBooksFileSnapshot(booksDirectory!, out var snapshotError);
			if (fileSnapshot is null)
			{
				Console.Error.WriteLine(snapshotError);
				Serilog.Log.Logger.Error("Could not read the Books folder while removing books: {Reason}", snapshotError);
				Environment.ExitCode = (int)ExitCode.RunTimeError;
				return;
			}
		}

		BooksFileState? fileState = fileSnapshot is null
			? null
			: BuildFileState(activeLibrary, booksToRemove, booksToRetry, fileSnapshot);

		var bookFiles = new List<(LibraryBook Book, BookFileMatches Matches)>();
		if (fileState is not null)
		{
			var handledPaths = new HashSet<string>(PathComparer);
			var reportedSkipped = new HashSet<string>(PathComparer);
			foreach (var book in booksToRemove.Concat(booksToRetry))
			{
				var matches = FindBookFiles(book.Book.AudibleProductId, fileState, handledPaths, reportedSkipped);
				bookFiles.Add((book, matches));
			}

			// A book marked Downloaded must have at least one file in the Books folder. An empty mount point,
			// an unmounted drive or an unreadable book folder all enumerate without an error; without this
			// check the book would still be moved to the Trash Bin and marked Download Pending.
			var missingFileErrors = new List<string>();
			var alreadyTrashed = new HashSet<LibraryBook>(booksToRetry);
			foreach (var (book, matches) in bookFiles)
			{
				if (IsMarkedDownloaded(book) && !matches.MatchedAnyCandidate)
					missingFileErrors.Add(DescribeMissingDownloadedFiles(book, alreadyTrashed.Contains(book)));
			}

			if (missingFileErrors.Count > 0)
			{
				foreach (var error in missingFileErrors)
				{
					Console.Error.WriteLine(error);
					Serilog.Log.Logger.Error("Refusing remove --delete-files: {Reason}", error);
				}
				Environment.ExitCode = (int)ExitCode.RunTimeError;
				return;
			}
		}

		if (DryRun)
		{
			foreach (var book in booksToRemove)
				Console.WriteLine($"Would remove \"{book.Book.TitleWithSubtitle}\" ({book.Book.AudibleProductId}) from your library (move to Trash Bin).");
			foreach (var book in booksToRetry)
				Console.WriteLine($"\"{book.Book.TitleWithSubtitle}\" ({book.Book.AudibleProductId}) is already in the Trash Bin; checking its local files.");

			foreach (var (book, matches) in bookFiles)
			{
				foreach (var skipped in matches.NewlySkipped)
					Console.WriteLine($"Skipped file (also belongs to a book still in your library): {skipped}");
				if (matches.Files.Count == 0 && !matches.HadSkipped && !matches.MatchedAnyCandidate)
					Console.WriteLine($"No local files found for {book.Book.AudibleProductId}.");
				foreach (var file in matches.Files)
					Console.WriteLine($"Would delete file: {file.PathWithoutPrefix}");
			}
			return;
		}

		if (booksToRemove.Count > 0)
		{
			await booksToRemove.RemoveBooksAsync();
			foreach (var book in booksToRemove)
				Console.WriteLine($"Removed \"{book.Book.TitleWithSubtitle}\" ({book.Book.AudibleProductId}) from your library (moved to Trash Bin).");
		}

		if (fileState is not null)
		{
			foreach (var book in booksToRetry)
				Console.WriteLine($"\"{book.Book.TitleWithSubtitle}\" ({book.Book.AudibleProductId}) is already in the Trash Bin; checking its local files.");

			var booksToReset = new List<LibraryBook>();

			foreach (var (book, matches) in bookFiles)
			{
				var asin = book.Book.AudibleProductId;
				foreach (var skipped in matches.NewlySkipped)
					Console.WriteLine($"Skipped file (also belongs to a book still in your library): {skipped}");

				if (matches.Files.Count == 0 && !matches.HadSkipped && !matches.MatchedAnyCandidate)
					Console.WriteLine($"No local files found for {asin}.");

				var deleteFailed = false;
				foreach (var file in matches.Files)
				{
					if (FileUtility.TrySaferDelete(file))
						Console.WriteLine($"Deleted file: {file.PathWithoutPrefix}");
					else
					{
						Console.Error.WriteLine($"Could not delete file: {file.PathWithoutPrefix}");
						deleteFailed = true;
						Environment.ExitCode = (int)ExitCode.RunTimeError;
					}
				}

				// Only when everything this book owns is gone (or there was nothing on disk to begin with)
				// is it safe to mark it as not downloaded. A book whose restore found only skipped files
				// keeps its status because its shared file was left alone.
				if (!deleteFailed && (matches.Files.Count > 0 || !matches.HadSkipped))
					booksToReset.Add(book);
			}

			if (booksToReset.Count > 0)
				await booksToReset.UpdateUserDefinedItemAsync(bookStatus: LiberatedStatus.NotLiberated, pdfStatus: LiberatedStatus.NotLiberated);
		}
	}

	private static bool IsMarkedDownloaded(LibraryBook book)
		=> book.Book.UserDefinedItem.BookStatus == LiberatedStatus.Liberated
		|| book.Book.UserDefinedItem.PdfStatus == LiberatedStatus.Liberated;

	private static string DescribeMissingDownloadedFiles(LibraryBook book, bool alreadyInTrash)
	{
		var message = $"Book \"{book.Book.TitleWithSubtitle}\" ({book.Book.AudibleProductId}) is marked Downloaded, but none of its files were found in the Books folder. The files may have been moved or deleted, or the drive or folder may not be mounted, so nothing was changed.";
		return alreadyInTrash
			? message
			: message + " Check that the Books folder is mounted and correct, or run remove without --delete-files to only move the book to the Trash Bin.";
	}

	private static void AddBooks(IEnumerable<LibraryBook> books, List<LibraryBook> target, HashSet<LibraryBook> seen)
	{
		foreach (var book in books)
		{
			if (seen.Add(book))
				target.Add(book);
		}
	}

	private static bool TryGetBooksDirectory(out LongPath? booksDirectory, out string error)
	{
		booksDirectory = Configuration.Instance.Books;
		if (booksDirectory is null || string.IsNullOrWhiteSpace(booksDirectory.Path))
		{
			error = "--delete-files needs a Books folder, but no Books folder is set. Set the Books folder in Settings, or run remove without --delete-files.";
			return false;
		}

		var display = booksDirectory.PathWithoutPrefix;
		if (!Directory.Exists(booksDirectory.Path))
		{
			error = $"Books folder not found: {display}. Nothing was removed. Mount the drive or fix the Books folder setting, or run remove without --delete-files.";
			return false;
		}

		if (!FileUtility.CanEnumerate(booksDirectory))
		{
			error = $"Books folder cannot be read: {display}. Nothing was removed.";
			return false;
		}

		error = string.Empty;
		return true;
	}

	private static BooksFileSnapshot? TakeBooksFileSnapshot(LongPath booksDirectory, out string error)
	{
		var entries = new List<BookFileEntry>();
		Exception? incomplete = null;

		var booksRoot = booksDirectory.PathWithoutPrefix;
		foreach (var file in FileUtility.SaferEnumerateFiles(booksDirectory, "*", SearchOption.AllDirectories, ex => incomplete ??= ex))
		{
			var relative = GetRelativePath(booksRoot, file.PathWithoutPrefix);
			if (relative is null)
				continue;
			entries.Add(new BookFileEntry(file, GetPathTokens(relative)));
		}

		if (incomplete is not null)
		{
			error = $"Could not read every file in the Books folder, so nothing was removed: {incomplete.Message}";
			return null;
		}

		error = string.Empty;
		return new BooksFileSnapshot(booksRoot, entries);
	}

	private static BooksFileState BuildFileState(
		IReadOnlyList<LibraryBook> activeLibrary,
		IReadOnlyList<LibraryBook> booksToRemove,
		IReadOnlyList<LibraryBook> booksToRetry,
		BooksFileSnapshot snapshot)
	{
		// Files that also belong to a book staying in the library must survive. Podcast parent rows are
		// not books of their own: the parent ASIN is the name of the folder the episodes live in.
		var leaving = new HashSet<LibraryBook>(booksToRemove);
		leaving.UnionWith(booksToRetry);
		var remaining = activeLibrary
			.Where(lb => !leaving.Contains(lb) && !lb.Book.IsEpisodeParent())
			.ToList();

		var activeAsins = new HashSet<string>(
			remaining.Select(lb => lb.Book.AudibleProductId),
			StringComparer.OrdinalIgnoreCase);

		var activeCachePaths = new HashSet<string>(PathComparer);
		foreach (var book in remaining)
			foreach (var (_, path) in FilePathCache.GetFiles(book.Book.AudibleProductId))
				activeCachePaths.Add(path.PathWithoutPrefix);

		return new BooksFileState(snapshot.BooksRoot, snapshot.Entries, activeAsins, activeCachePaths);
	}

	private static BookFileMatches FindBookFiles(
		string asin,
		BooksFileState state,
		HashSet<string> handledPaths,
		HashSet<string> reportedSkipped)
	{
		var files = new List<LongPath>();
		var newlySkipped = new List<string>();
		var matchedAnyCandidate = false;
		var hadSkipped = false;

		void Consider(LongPath path, HashSet<string>? relativeTokens)
		{
			matchedAnyCandidate = true;

			var key = path.PathWithoutPrefix;
			var sharedWithRemainingBook = state.ActiveCachePaths.Contains(key)
				|| (relativeTokens is not null && relativeTokens.Overlaps(state.ActiveAsins));

			if (sharedWithRemainingBook)
			{
				hadSkipped = true;
				if (reportedSkipped.Add(key))
					newlySkipped.Add(key);
				return;
			}

			if (handledPaths.Add(key))
				files.Add(path);
		}

		foreach (var entry in state.BooksFiles)
		{
			// Only the path below the Books folder counts, and only as a whole ASIN. Matching the full path
			// let the Books folder's own name ("Books-1524779261") or a neighbouring book's ASIN
			// ("Box [B0AAAAAAA1] [B0AAAAAAA2]") select files that belong to another book.
			if (entry.Tokens.Contains(asin))
				Consider(entry.File, entry.Tokens);
		}

		foreach (var (_, cached) in FilePathCache.GetFiles(asin))
		{
			var relative = GetRelativePath(state.BooksRoot, cached.PathWithoutPrefix);
			var relativeTokens = relative is null ? null : GetPathTokens(relative);
			Consider(cached, relativeTokens);
		}

		return new BookFileMatches(
			files.OrderBy(path => path.PathWithoutPrefix, StringComparer.OrdinalIgnoreCase).ToList(),
			newlySkipped,
			matchedAnyCandidate,
			hadSkipped);
	}

	private static string? GetRelativePath(string rootPath, string filePath)
	{
		var root = rootPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
		if (!filePath.StartsWith(root, PathComparison) || filePath.Length <= root.Length)
			return null;

		var separator = filePath[root.Length];
		if (separator != Path.DirectorySeparatorChar && separator != Path.AltDirectorySeparatorChar)
			return null;

		return filePath[(root.Length + 1)..];
	}

	/// <summary>
	/// Alphanumeric runs of a relative path. An ASIN is matched only when it is one whole token:
	/// B0DELETED1 must not match B0DELETED2 or xB0DELETED1x.
	/// </summary>
	private static HashSet<string> GetPathTokens(string relativePath)
	{
		var tokens = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		var start = -1;
		for (var i = 0; i <= relativePath.Length; i++)
		{
			var isAlphanumeric = i < relativePath.Length && char.IsLetterOrDigit(relativePath[i]);
			if (isAlphanumeric && start < 0)
				start = i;
			else if (!isAlphanumeric && start >= 0)
			{
				tokens.Add(relativePath[start..i]);
				start = -1;
			}
		}
		return tokens;
	}

	private sealed record BookFileEntry(LongPath File, HashSet<string> Tokens);

	private sealed record BooksFileSnapshot(string BooksRoot, IReadOnlyList<BookFileEntry> Entries);

	private sealed record BooksFileState(
		string BooksRoot,
		IReadOnlyList<BookFileEntry> BooksFiles,
		HashSet<string> ActiveAsins,
		HashSet<string> ActiveCachePaths);

	private sealed record BookFileMatches(
		List<LongPath> Files,
		List<string> NewlySkipped,
		bool MatchedAnyCandidate,
		bool HadSkipped);
}