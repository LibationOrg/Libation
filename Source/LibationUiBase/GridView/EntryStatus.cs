using ApplicationServices;
using DataLayer;
using Dinah.Core;
using LibationFileManager;
using LibationUiBase.StatusIcons;
using System;
using System.Collections.Generic;
using LibationUiBase.Resources;

namespace LibationUiBase.GridView;

//This Class holds all book entry status info to help the grid properly render entries.
//The reason this info is in here instead of GridEntry is because all of this info is needed
//for the "Liberate" column's display and sorting functions.
public class EntryStatus : ReactiveObject, IComparable
{
	public LiberatedStatus? PdfStatus => LibraryCommands.Pdf_Status(Book);
	public LiberatedStatus? BookmarksStatus => IsSeries ? null : LibraryCommands.Bookmarks_Status(Book);
	public LiberatedStatus BookStatus
	{
		get
		{
			if (IsSeries) return default;

			if ((DateTime.Now - lastBookUpdate).TotalSeconds > 2)
			{
				//Cache the BookStatus so AudibleFileStorage.AaxcExists isn't
				//called multiple times per book while sorting the solumn.
				bookStatus = LibraryCommands.Liberated_Status(Book);
				lastBookUpdate = DateTime.Now;
			}

			return bookStatus;
		}
	}

	public bool Expanded
	{
		get => field;
		set
		{
			if (value != field)
			{
				field = value;
				Invalidate(nameof(Expanded), nameof(ButtonImage));
			}
		}
	}
	public bool IsSeries { get; }
	public bool IsEpisode { get; }
	public bool IsBook => !IsSeries && !IsEpisode;
	public bool IsUnavailable
		=> !IsSeries
		&& isAbsent
		&& (
			BookStatus is not LiberatedStatus.Liberated
			|| PdfStatus is not null and not LiberatedStatus.Liberated
			|| BookmarksStatus is LiberatedStatus.NotLiberated
		);
	/// <summary>
	/// Whether clicking the liberate button can do anything for this title. Error means "do not try again".
	/// A title missing from the last scan cannot fetch its audio, but its PDF or bookmarks can still be fetched
	/// when its audio is downloaded, so its button stays usable. Both UIs ask here so they agree.
	/// </summary>
	public bool IsLiberateEnabled => IsLiberateButtonEnabled(BookStatus, PdfStatus, IsUnavailable);

	public static bool IsLiberateButtonEnabled(LiberatedStatus bookStatus, LiberatedStatus? pdfStatus, bool isUnavailable)
		=> bookStatus is not LiberatedStatus.Error
		&& (!isUnavailable || (bookStatus is LiberatedStatus.Liberated && pdfStatus is null or LiberatedStatus.Liberated));

	public double Opacity => !IsSeries && Book.UserDefinedItem.Tags.ContainsInsensitive("hidden") ? 0.4 : 1;
	public object? ButtonImage => GetAndCacheIcon(GetLiberateIconDescriptor());
	public string ToolTip => GetTooltip();
	private Book Book { get; }

	private DateTime lastBookUpdate;
	private LiberatedStatus bookStatus;
	private readonly bool isAbsent;
	private readonly bool isAudiblePlus;
	private static readonly Dictionary<LiberateIconDescriptor, object?> iconCache = [];

	internal EntryStatus(LibraryBook libraryBook)
	{
		Book = ArgumentValidator.EnsureNotNull(libraryBook, nameof(libraryBook)).Book;
		isAbsent = libraryBook.AbsentFromLastScan is true;
		isAudiblePlus = libraryBook.IsAudiblePlus;
		IsEpisode = Book.ContentType is ContentType.Episode;
		IsSeries = Book.ContentType is ContentType.Parent;
	}

	/// <summary>Refresh BookStatus (so partial download files are checked again in the filesystem) and raise PropertyChanged for property names.</summary>
	public void Invalidate(params string[] properties)
	{
		lastBookUpdate = default;
		foreach (var property in properties)
			RaisePropertyChanged(property);
	}

	/// <summary> Defines the Liberate column's sorting behavior </summary>
	public int CompareTo(object? obj)
	{
		if (obj is not EntryStatus second) return -1;

		if (IsSeries && !second.IsSeries) return -1;
		else if (!IsSeries && second.IsSeries) return 1;
		else if (IsSeries && second.IsSeries) return 0;
		else if (IsUnavailable && !second.IsUnavailable) return 1;
		else if (!IsUnavailable && second.IsUnavailable) return -1;
		else if (BookStatus == LiberatedStatus.Liberated && second.BookStatus != LiberatedStatus.Liberated) return -1;
		else if (BookStatus != LiberatedStatus.Liberated && second.BookStatus == LiberatedStatus.Liberated) return 1;

		var statusCompare = BookStatus.CompareTo(second.BookStatus);
		if (statusCompare != 0) return statusCompare;

		var pdfCompare = compareStatus(PdfStatus, second.PdfStatus);
		if (pdfCompare != 0) return pdfCompare;

		return compareStatus(BookmarksStatus, second.BookmarksStatus);

		static int compareStatus(LiberatedStatus? first, LiberatedStatus? second)
		{
			if (first is null && second is null) return 0;
			else if (first is null) return 1;
			else if (second is null) return -1;
			else return first.Value.CompareTo(second.Value);
		}
	}

	private LiberateIconDescriptor GetLiberateIconDescriptor()
	{
		var isDark = BaseUtil.IsDarkMode();

		if (IsSeries)
			return LiberateIconDescriptor.ForSeries(Expanded, isDark);

		if (BookStatus == LiberatedStatus.Error)
			return LiberateIconDescriptor.ForError(isDark);

		var lamp = BookStatus switch
		{
			LiberatedStatus.Liberated => StoplightLamp.Green,
			LiberatedStatus.PartialDownload => StoplightLamp.Yellow,
			LiberatedStatus.NotLiberated => StoplightLamp.Red,
			_ => throw new Exception("Unexpected liberation state")
		};

		var pdf = PdfStatus switch
		{
			LiberatedStatus.Liberated => PdfOverlay.Downloaded,
			LiberatedStatus.NotLiberated => PdfOverlay.NotDownloaded,
			LiberatedStatus.Error => PdfOverlay.NotDownloaded,
			null => PdfOverlay.None,
			_ => throw new Exception("Unexpected PDF state")
		};

		return LiberateIconDescriptor.ForBook(lamp, pdf, isAudiblePlus, isDark);
	}

	private string GetTooltip()
	{
		if (IsSeries)
			return Expanded ? Strings.EntryStatus_ClickToCollapse : Strings.EntryStatus_ClickToExpand;

		if (IsUnavailable)
			return Strings.EntryStatus_ThisBookCannotBeDownloadedBecause;

		if (BookStatus == LiberatedStatus.Error)
			return Strings.EntryStatus_BookDownloadedERROR;

		string libState = BookStatus switch
		{
			LiberatedStatus.Liberated => Strings.EntryStatus_Liberated,
			LiberatedStatus.PartialDownload => Strings.EntryStatus_FileHasBeenAtLeastPartially,
			LiberatedStatus.NotLiberated => Strings.EntryStatus_BookDownloadPending,
			_ => throw new Exception("Unexpected liberation state")
		};

		string pdfState = PdfStatus switch
		{
			LiberatedStatus.Liberated => Strings.EntryStatus_PDFDownloaded,
			LiberatedStatus.NotLiberated => Strings.EntryStatus_PDFDownloadPending,
			// Set when Audible granted a license carrying no PDF link, which is by far the likeliest way a
			// title arrives here, and says more than "ERROR" about why Libation has stopped asking.
			LiberatedStatus.Error => Strings.EntryStatus_PDFCouldNotBeDownloadedAnd,
			null => "",
			_ => throw new Exception("Unexpected PDF state")
		};

var bookmarksState = BookmarksStatus switch
		{
			LiberatedStatus.Liberated => Strings.EntryStatus_BookmarksDownloaded,
			LiberatedStatus.NotLiberated => Strings.EntryStatus_BookmarksDownloadPending,
			null => "",
			_ => throw new Exception("Unexpected bookmarks state")
		};

		var plusState = isAudiblePlus ? Strings.EntryStatus_AudiblePlusTitle : "";

		var mouseoverText = libState + pdfState + bookmarksState + plusState;

		if (BookStatus == LiberatedStatus.NotLiberated ||
			BookStatus == LiberatedStatus.PartialDownload ||
PdfStatus == LiberatedStatus.NotLiberated ||
			BookmarksStatus == LiberatedStatus.NotLiberated)
			mouseoverText += Strings.EntryStatus_ClickToDownload;

		return mouseoverText;
	}

	/// <summary>
	/// Load the shared rendering of an icon into this UI framework's image format. There are only a
	/// couple dozen icons, and grid entries are created on several threads, so cache them all.
	/// </summary>
	private static object? GetAndCacheIcon(LiberateIconDescriptor descriptor)
	{
		lock (iconCache)
		{
			if (!iconCache.TryGetValue(descriptor, out var icon))
				iconCache[descriptor] = icon = BaseUtil.LoadImage(StatusImageGenerator.GetPng(descriptor), PictureSize.Native);
			return icon;
		}
	}
}
