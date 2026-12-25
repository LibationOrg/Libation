using ApplicationServices;
using DataLayer;
using LibationFileManager;
using Microsoft.EntityFrameworkCore;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace LibationCli.Tests;

/// <summary>
/// <c>remove</c> is how a Docker or headless user removes a book from the library (issue #1597), which the GUI
/// does with Remove from library. It moves the book to the Trash Bin and only deletes local files with --delete-files.
/// Drives the verb against a real SQLite database.
/// </summary>
[TestClass]
[DoNotParallelize]
public class RemoveOptionsTests
{
	private const string Account = "reader@example.com";

	private string tempLibationFiles = string.Empty;
	private string tempBooks = string.Empty;
	private TextWriter originalOut = Console.Out;
	private TextWriter originalError = Console.Error;
	private StringWriter capturedOut = new();
	private StringWriter capturedError = new();

	[TestInitialize]
	public void Initialize()
	{
		tempLibationFiles = Path.Combine(Path.GetTempPath(), $"libation-cli-remove-tests-{Guid.NewGuid():N}");
		tempBooks = Path.Combine(tempLibationFiles, "Books");
		Directory.CreateDirectory(tempBooks);

		Environment.SetEnvironmentVariable(LibationFiles.LIBATION_FILES_DIR, tempLibationFiles);
		Configuration.CreateMockInstance();
		Configuration.Instance.Books = tempBooks;
		Environment.ExitCode = 0;

		originalOut = Console.Out;
		originalError = Console.Error;
		capturedOut = new StringWriter();
		capturedError = new StringWriter();
		Console.SetOut(capturedOut);
		Console.SetError(capturedError);
	}

	[TestCleanup]
	public void Cleanup()
	{
		Console.SetOut(originalOut);
		Console.SetError(originalError);
		Environment.ExitCode = 0;
		Configuration.RestoreSingletonInstance();
		Environment.SetEnvironmentVariable(LibationFiles.LIBATION_FILES_DIR, null);

		try
		{
			Directory.Delete(tempLibationFiles, recursive: true);
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
		{
			// A leftover temp directory is not worth failing a test over.
		}
	}

	private string Output => capturedOut.ToString();
	private string ErrorOutput => capturedError.ToString();

	private static LibraryBook Seed(string productId, string title)
	{
		var book = new Book(
			new AudibleProductId(productId),
			title,
			"",
			"",
			600,
			DataLayer.ContentType.Product,
			[new Contributor("Test Author")],
			[new Contributor("Test Narrator")],
			"us");
		book.UserDefinedItem.BookStatus = LiberatedStatus.NotLiberated;

		using (var context = DbContexts.GetContext())
		{
			context.LibraryBooks.Add(new LibraryBook(book, new DateTime(2026, 1, 1), Account));
			context.SaveChanges();
		}

		return DbContexts.GetLibraryBook_Flat_NoTracking(productId, account: Account)!;
	}

	private static bool IsInTrash(string productId)
	{
		using var context = DbContexts.GetContext();
		return context.LibraryBooks.Include(lb => lb.Book).Single(lb => lb.Book.AudibleProductId == productId).IsDeleted;
	}

	private static string Touch(string path)
	{
		Directory.CreateDirectory(Path.GetDirectoryName(path)!);
		File.WriteAllText(path, "test");
		return path;
	}

	[TestMethod]
	public async Task Removing_a_book_moves_it_to_the_trash_and_leaves_its_files_alone()
	{
		Seed("B0REMOVE01", "Removable Title");
		var audio = Touch(Path.Combine(tempBooks, "Test Author", "Removable Title [B0REMOVE01]", "Removable Title [B0REMOVE01].m4b"));

		await new TestableRemoveOptions { Asins = ["B0REMOVE01"] }.RunAsync();

		Assert.AreEqual(0, Environment.ExitCode);
		Assert.IsTrue(IsInTrash("B0REMOVE01"));
		Assert.IsFalse(DbContexts.GetLibrary_Flat_NoTracking().Any(lb => lb.Book.AudibleProductId == "B0REMOVE01"));
		Assert.IsTrue(File.Exists(audio), "Removing without --delete-files must not touch local files");
		StringAssert.Contains(Output, "Removable Title");
		StringAssert.Contains(Output, "B0REMOVE01");
		StringAssert.Contains(Output, "Trash Bin");
		Assert.AreEqual(string.Empty, ErrorOutput);
	}

	[TestMethod]
	public async Task Several_asins_are_removed_in_one_run_ignoring_case_brackets_and_duplicates()
	{
		Seed("B0FIRST001", "First Title");
		Seed("B0SECOND01", "Second Title");

		await new TestableRemoveOptions { Asins = ["[b0first001]", "B0SECOND01", "B0FIRST001"] }.RunAsync();

		Assert.AreEqual(0, Environment.ExitCode);
		Assert.IsTrue(IsInTrash("B0FIRST001"));
		Assert.IsTrue(IsInTrash("B0SECOND01"));
		StringAssert.Contains(Output, "First Title");
		StringAssert.Contains(Output, "Second Title");
		Assert.AreEqual(2, Output.Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries).Length);
		Assert.AreEqual(string.Empty, ErrorOutput);
	}

	[TestMethod]
	public async Task An_unknown_asin_is_reported_and_exits_3_while_known_books_are_still_removed()
	{
		Seed("B0KNOWN001", "Known Title");

		await new TestableRemoveOptions { Asins = ["B0KNOWN001", "B0MISSING1"] }.RunAsync();

		Assert.AreEqual((int)ExitCode.RunTimeError, Environment.ExitCode);
		Assert.IsTrue(IsInTrash("B0KNOWN001"));
		StringAssert.Contains(ErrorOutput, "Book with ASIN 'B0MISSING1' not found in library.");
		StringAssert.Contains(Output, "Known Title");
	}

	[TestMethod]
	public async Task A_book_already_in_the_trash_is_reported_as_such()
	{
		var book = Seed("B0INTRASH1", "Trashed Title");
		await new[] { book }.RemoveBooksAsync();

		await new TestableRemoveOptions { Asins = ["B0INTRASH1"] }.RunAsync();

		Assert.AreEqual((int)ExitCode.RunTimeError, Environment.ExitCode);
		Assert.IsTrue(IsInTrash("B0INTRASH1"));
		StringAssert.Contains(ErrorOutput, "Book with ASIN 'B0INTRASH1' is already in the Trash Bin.");
		Assert.AreEqual(string.Empty, Output);
	}

	[TestMethod]
	public async Task Delete_files_removes_the_files_of_the_removed_book_and_no_others()
	{
		Seed("B0DELETED1", "Delete Me");
		Seed("B0KEEPME01", "Keep Me");
		var folder = Path.Combine(tempBooks, "Test Author", "Delete Me [B0DELETED1]");
		var audio = Touch(Path.Combine(folder, "Delete Me [B0DELETED1].m4b"));
		var pdf = Touch(Path.Combine(folder, "Delete Me [B0DELETED1].pdf"));
		var cover = Touch(Path.Combine(folder, "Delete Me [B0DELETED1].jpg"));
		var otherBook = Touch(Path.Combine(tempBooks, "Test Author", "Keep Me [B0KEEPME01]", "Keep Me [B0KEEPME01].m4b"));

		await new TestableRemoveOptions { Asins = ["B0DELETED1"], DeleteFiles = true }.RunAsync();

		Assert.AreEqual(0, Environment.ExitCode);
		Assert.IsFalse(File.Exists(audio));
		Assert.IsFalse(File.Exists(pdf));
		Assert.IsFalse(File.Exists(cover));
		Assert.IsTrue(File.Exists(otherBook), "Another book's files must not be deleted");
		Assert.IsTrue(IsInTrash("B0DELETED1"));
		Assert.IsFalse(IsInTrash("B0KEEPME01"));
		StringAssert.Contains(Output, "Deleted file:");
		StringAssert.Contains(Output, "Delete Me [B0DELETED1].m4b");
		Assert.IsFalse(Output.Contains("B0KEEPME01", StringComparison.Ordinal));
		Assert.AreEqual(string.Empty, ErrorOutput);
	}

	[TestMethod]
	public async Task Delete_files_says_so_when_the_removed_book_has_no_files_on_disk()
	{
		Seed("B0NOFILES1", "No Files");

		await new TestableRemoveOptions { Asins = ["B0NOFILES1"], DeleteFiles = true }.RunAsync();

		Assert.AreEqual(0, Environment.ExitCode);
		Assert.IsTrue(IsInTrash("B0NOFILES1"));
		StringAssert.Contains(Output, "No local files found for B0NOFILES1.");
		Assert.AreEqual(string.Empty, ErrorOutput);
	}

	[TestMethod]
	public async Task Running_with_no_asins_is_an_error_and_removes_nothing()
	{
		Seed("B0STAYS001", "Stays");

		await new TestableRemoveOptions { Asins = [] }.RunAsync();

		Assert.AreEqual((int)ExitCode.RunTimeError, Environment.ExitCode);
		Assert.IsFalse(IsInTrash("B0STAYS001"));
		StringAssert.Contains(ErrorOutput, "No ASINs given");
	}

	[TestMethod]
	public void Remove_verb_parses_asins_and_the_delete_files_flag()
	{
		using var error = new StringWriter();

		var outcome = Program.ParseInvocation(["remove", "B017V4IM1G", "B0SECOND01", "--delete-files"], error);

		Assert.IsNull(outcome.ExitCode);
		var options = outcome.Result?.Value as RemoveOptions;
		Assert.IsNotNull(options);
		Assert.IsTrue(options.DeleteFiles);
		CollectionAssert.AreEqual(new[] { "B017V4IM1G", "B0SECOND01" }, options.Asins?.ToArray());
		Assert.AreEqual(string.Empty, error.ToString());
	}

	[TestMethod]
	public void Remove_without_an_asin_is_a_parse_error()
	{
		using var error = new StringWriter();

		var outcome = Program.ParseInvocation(["remove"], error);

		Assert.AreEqual(ExitCode.ParseError, outcome.ExitCode);
		StringAssert.Contains(error.ToString(), "asins");
	}

	[TestMethod]
	public void Remove_help_describes_the_trash_bin_default_and_delete_files()
	{
		using var error = new StringWriter();

		var outcome = Program.ParseInvocation(["remove", "--help"], error);

		Assert.AreEqual(ExitCode.ProcessCompletedSuccessfully, outcome.ExitCode);
		StringAssert.Contains(error.ToString(), "--delete-files");
		StringAssert.Contains(error.ToString(), "Trash Bin");
		StringAssert.Contains(error.ToString(), "no files are touched");
	}

	private sealed class TestableRemoveOptions : RemoveOptions
	{
		public Task RunAsync() => ProcessAsync();
	}
}