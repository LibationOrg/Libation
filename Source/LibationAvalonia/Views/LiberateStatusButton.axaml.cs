using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using DataLayer;
using LibationUiBase.GridView;
using System;

namespace LibationAvalonia.Views;

public partial class LiberateStatusButton : UserControl
{
	public event EventHandler? Click;

	public static readonly StyledProperty<LiberatedStatus> BookStatusProperty =
	AvaloniaProperty.Register<LiberateStatusButton, LiberatedStatus>(nameof(BookStatus));

	public static readonly StyledProperty<LiberatedStatus?> PdfStatusProperty =
	AvaloniaProperty.Register<LiberateStatusButton, LiberatedStatus?>(nameof(PdfStatus));

	public static readonly StyledProperty<bool> IsUnavailableProperty =
	AvaloniaProperty.Register<LiberateStatusButton, bool>(nameof(IsUnavailable));

	public static readonly StyledProperty<bool> IsSeriesProperty =
	AvaloniaProperty.Register<LiberateStatusButton, bool>(nameof(IsSeries));

	public static readonly StyledProperty<bool> ExpandedProperty =
	AvaloniaProperty.Register<LiberateStatusButton, bool>(nameof(Expanded));

	public static readonly StyledProperty<bool> IsPlusProperty =
	AvaloniaProperty.Register<LiberateStatusButton, bool>(nameof(IsPlus));

	public LiberatedStatus BookStatus { get => GetValue(BookStatusProperty); set => SetValue(BookStatusProperty, value); }
	public LiberatedStatus? PdfStatus { get => GetValue(PdfStatusProperty); set => SetValue(PdfStatusProperty, value); }
	public bool IsUnavailable { get => GetValue(IsUnavailableProperty); set => SetValue(IsUnavailableProperty, value); }

	public bool IsSeries { get => GetValue(IsSeriesProperty); set => SetValue(IsSeriesProperty, value); }
	public bool Expanded { get => GetValue(ExpandedProperty); set => SetValue(ExpandedProperty, value); }
	public bool IsPlus { get => GetValue(IsPlusProperty); set => SetValue(IsPlusProperty, value); }

	public LiberateStatusButton()
	{
		InitializeComponent();

		DataContextChanged += LiberateStatusButton_DataContextChanged;
		UpdateGlass();
	}

	private void LiberateStatusButton_DataContextChanged(object? sender, EventArgs e)
	{
		//Force book status recheck when an entry is scrolled into view.
		//This will force a recheck for a partially downloaded file.
		var status = DataContext as LibraryBookEntry;
		status?.Liberate?.Invalidate(nameof(status.Liberate.BookStatus));
	}

	private void Button_Click(object sender, RoutedEventArgs e) => Click?.Invoke(this, EventArgs.Empty);

	protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
	{
		base.OnPropertyChanged(change);

		if (change.Property == BookStatusProperty || change.Property == PdfStatusProperty || change.Property == IsUnavailableProperty
			|| change.Property == IsSeriesProperty || change.Property == ExpandedProperty || change.Property == IsPlusProperty)
			UpdateGlass();
	}

	private void UpdateGlass()
	{
		//Styled properties can change while the XAML is still loading
		if (pdfMark is null)
			return;

		seriesMark.IsVisible = IsSeries;
		bookMark.IsVisible = !IsSeries;
		chevron.Data = Geometry.Parse(Expanded ? "M2,5 L8,11 L14,5" : "M5,2 L11,8 L5,14");

		var shown = StatusGlass.Of(BookStatus, PdfStatus, IsUnavailable, IsPlus);
		button.IsEnabled = shown.CanClick;

		glass.Classes.Set("full", shown.Fill is GlassFill.Full);
		glass.Classes.Set("half", shown.Fill is GlassFill.Half);
		glass.Classes.Set("error", shown.IsError);
		glass.Classes.Set("unavailable", IsUnavailable);
		errorMark.IsVisible = shown.IsError;

		pdfMark.IsVisible = shown.PdfDownloaded is not null;
		pdfMark.Classes.Set("have", shown.PdfDownloaded is true);
		plusMark.IsVisible = shown.ShowPlus;
		marks.IsVisible = pdfMark.IsVisible || plusMark.IsVisible;
	}
}
