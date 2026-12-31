using DataLayer;
using LibationUiBase.GridView;

namespace LibationUiBase.Tests;

/// <summary>The states are those of Scripts/seed-demo-library.cs.</summary>
[TestClass]
public class StatusGlassTests
{
	[TestMethod]
	[DataRow(LiberatedStatus.NotLiberated, GlassFill.Empty)]
	[DataRow(LiberatedStatus.PartialDownload, GlassFill.Half)]
	[DataRow(LiberatedStatus.Liberated, GlassFill.Full)]
	public void The_fill_level_shows_the_download_status(LiberatedStatus status, GlassFill expected)
	{
		var glass = StatusGlass.Of(status, pdf: null, isUnavailable: false, isAudiblePlus: false);

		Assert.AreEqual(expected, glass.Fill);
		Assert.IsFalse(glass.IsError);
		Assert.IsNull(glass.PdfDownloaded);
		Assert.IsFalse(glass.ShowPlus);
		Assert.IsTrue(glass.CanClick);
	}

	[TestMethod]
	[DataRow(LiberatedStatus.Liberated, true)]
	[DataRow(LiberatedStatus.NotLiberated, false)]
	[DataRow(LiberatedStatus.Error, false)]
	public void A_pdf_is_marked_as_downloaded_only_when_it_is(LiberatedStatus pdf, bool downloaded)
		=> Assert.AreEqual(downloaded, StatusGlass.Of(LiberatedStatus.Liberated, pdf, false, false).PdfDownloaded);

	[TestMethod]
	public void An_audible_plus_title_is_marked()
		=> Assert.IsTrue(StatusGlass.Of(LiberatedStatus.NotLiberated, null, false, isAudiblePlus: true).ShowPlus);

	[TestMethod]
	public void An_error_replaces_every_other_mark_and_cannot_be_clicked()
	{
		var glass = StatusGlass.Of(LiberatedStatus.Error, LiberatedStatus.Liberated, false, isAudiblePlus: true);

		Assert.AreEqual(new StatusGlass(GlassFill.Empty, IsError: true, PdfDownloaded: null, ShowPlus: false, CanClick: false), glass);
	}

	[TestMethod]
	[DataRow(LiberatedStatus.NotLiberated, null, false)]
	[DataRow(LiberatedStatus.PartialDownload, null, false)]
	[DataRow(LiberatedStatus.Liberated, LiberatedStatus.NotLiberated, false)]
	[DataRow(LiberatedStatus.Liberated, null, true)]
	[DataRow(LiberatedStatus.Liberated, LiberatedStatus.Liberated, true)]
	public void An_unavailable_title_can_be_clicked_only_with_nothing_left_to_fetch(LiberatedStatus book, LiberatedStatus? pdf, bool expected)
		=> Assert.AreEqual(expected, StatusGlass.Of(book, pdf, isUnavailable: true, isAudiblePlus: false).CanClick);
}
