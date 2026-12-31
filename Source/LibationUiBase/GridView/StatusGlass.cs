using DataLayer;

namespace LibationUiBase.GridView;

public enum GlassFill { Empty, Half, Full }

/// <summary>What Chardonnay's wine glass shows for a title. Classic shows the same states as a stoplight.</summary>
/// <param name="PdfDownloaded">null when no PDF is shown</param>
public readonly record struct StatusGlass(GlassFill Fill, bool IsError, bool? PdfDownloaded, bool ShowPlus, bool CanClick)
{
	public static StatusGlass Of(LiberatedStatus book, LiberatedStatus? pdf, bool isUnavailable, bool isAudiblePlus)
	{
		var isError = book is LiberatedStatus.Error;
		return new(
			Fill: book switch
			{
				LiberatedStatus.Liberated => GlassFill.Full,
				LiberatedStatus.PartialDownload => GlassFill.Half,
				_ => GlassFill.Empty
			},
			IsError: isError,
			//As in the stoplight, an error replaces the other marks
			PdfDownloaded: isError || pdf is null ? null : pdf is LiberatedStatus.Liberated,
			ShowPlus: isAudiblePlus && !isError,
			CanClick: !isError && (!isUnavailable || (book is LiberatedStatus.Liberated && pdf is null or LiberatedStatus.Liberated)));
	}
}
