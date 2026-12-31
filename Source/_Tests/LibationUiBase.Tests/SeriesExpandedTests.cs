using DataLayer;
using LibationUiBase.GridView;

namespace LibationUiBase.Tests;

[TestClass]
public class SeriesExpandedTests
{
	[TestInitialize]
	public void SetSynchronizationContext()
		=> SynchronizationContext.SetSynchronizationContext(new SynchronizationContext());

	private static LibraryBook libraryBook(string asin, ContentType contentType)
	{
		var contributor = Contributor.GetEmpty();
		var book = new Book(new AudibleProductId(asin), asin, null, null, 1, contentType, [contributor], [contributor], "us");
		return new LibraryBook(book, new DateTime(2026, 8, 10), "account");
	}

	/// <summary>Chardonnay's arrow is bound to Expanded, and turns only when it is told of a change.</summary>
	[TestMethod]
	public void Expanding_a_series_raises_Expanded_once()
	{
		var status = new SeriesEntry(libraryBook("PARENT", ContentType.Parent), libraryBook("CHILD", ContentType.Episode)).Liberate!;
		var raised = new List<string?>();
		status.PropertyChanged += (_, e) => raised.Add(e.PropertyName);

		status.Expanded = !status.Expanded;
		status.Expanded = status.Expanded;

		Assert.AreEqual(1, raised.Count(p => p == nameof(status.Expanded)));
	}
}
