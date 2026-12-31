using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Platform.Storage;
using AudibleUtilities;
using LibationAvalonia.Dialogs;
using LibationAvalonia.ViewModels.Settings;
using LibationFileManager;
using LibationUiBase;
using System;
using System.Linq;
using LibationUiBase.Resources;

namespace LibationAvalonia.Controls.Settings;

public partial class Important : UserControl
{
	private ImportantSettingsVM? ViewModel => DataContext as ImportantSettingsVM;
	public Important()
	{
		InitializeComponent();
		if (Design.IsDesignMode)
		{
			DataContext = new ImportantSettingsVM(Configuration.CreateMockInstance());
		}

		ThemeComboBox.SelectionChanged += ThemeComboBox_SelectionChanged;
		ColorThemeComboBox.SelectionChanged += ColorThemeComboBox_SelectionChanged;

		//the app applies the saved theme when the system switches between light and dark
		ActualThemeVariantChanged += (_, _) => PreviewUnsavedColorTheme();

		if (FindThemePicker() is { } openThemePicker)
			LockColorThemeWhileOpen(openThemePicker);
	}

	private async void ExportMasterKey_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
	{
		var owner = this.GetParentWindow();
		if (!await TokenStorageSettingsUi.ConfirmExportMasterKeyAsync(owner))
			return;

		var options = new FilePickerSaveOptions
		{
			Title = TokenStorageSettingsUi.ExportConfirmCaption,
			SuggestedFileName = IdentityTokenStorageWiring.DefaultMasterKeyFileName,
			DefaultExtension = "key",
			ShowOverwritePrompt = true,
			FileTypeChoices =
			[
				new(Strings.Important_MasterKeyKey) { Patterns = ["*.key"] },
				new(Strings.Important_AllFiles) { Patterns = ["*"] }
			]
		};

		var selectedFile = (await owner.StorageProvider.SaveFilePickerAsync(options))?.TryGetLocalPath();
		if (selectedFile is null)
			return;

		await TokenStorageSettingsUi.ExportMasterKeyToFileAsync(owner, selectedFile);
	}

	private async void ExportConversionSettings_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
	{
		var owner = this.GetParentWindow();
		var options = new FilePickerSaveOptions
		{
			Title = ConversionSettingsUi.ExportCaption,
			SuggestedFileName = ConversionSettingsTransfer.DefaultFileName,
			DefaultExtension = "json",
			ShowOverwritePrompt = true,
			FileTypeChoices =
			[
				new(Strings.Important_JSON) { Patterns = ["*.json"] },
				new(Strings.Important_AllFiles) { Patterns = ["*"] }
			]
		};

		var selectedFile = (await owner.StorageProvider.SaveFilePickerAsync(options))?.TryGetLocalPath();
		if (selectedFile is null)
			return;

		await ConversionSettingsUi.ExportToFileAsync(owner, Configuration.Instance, selectedFile);
	}

	private async void ImportConversionSettings_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
	{
		var owner = this.GetParentWindow();
		var options = new FilePickerOpenOptions
		{
			Title = ConversionSettingsUi.ImportCaption,
			AllowMultiple = false,
			FileTypeFilter =
			[
				new(Strings.Important_JSON) { Patterns = ["*.json"] },
				new(Strings.Important_AllFiles) { Patterns = ["*"] }
			]
		};

		var selectedFile = (await owner.StorageProvider.OpenFilePickerAsync(options)).FirstOrDefault()?.TryGetLocalPath();
		if (selectedFile is null)
			return;

		if (!await ConversionSettingsUi.ConfirmImportAsync(owner))
			return;

		if (await ConversionSettingsUi.ImportFromFileAsync(owner, Configuration.Instance, selectedFile))
			(owner as SettingsDialog)?.ReloadConversionSettings();
	}

	private void EditThemeColors_Click(object sender, Avalonia.Interactivity.RoutedEventArgs e)
	{
		if (App.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime)
		{
			//Only allow a single instance of the theme picker
			//Show it as a window, not a dialog, so users can preview
			//their changes throughout the entire app.
			if (FindThemePicker() is ThemePickerDialog dialog)
			{
				dialog.BringIntoView();
			}
			else
			{
				var themePicker = new ThemePickerDialog();
				LockColorThemeWhileOpen(themePicker);
				themePicker.Show();
			}
		}
	}

	private static ThemePickerDialog? FindThemePicker()
		=> (App.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.Windows.OfType<ThemePickerDialog>().FirstOrDefault();

	/// <summary>The theme editor works on the colors it opened with, so they must not be replaced underneath it.</summary>
	private void LockColorThemeWhileOpen(ThemePickerDialog themePicker)
	{
		ColorThemeComboBox.IsEnabled = false;
		themePicker.Closed += (_, _) => ColorThemeComboBox.IsEnabled = true;
	}

	private void ThemeComboBox_SelectionChanged(object? sender, SelectionChangedEventArgs e)
		=> ChangeTheme(ThemeComboBox, ThemeComboBox_SelectionChanged,
			() =>
			{
				Configuration.Instance.ThemeVariant = ViewModel?.ThemeVariant.Value ?? Configuration.Theme.System;
				PreviewUnsavedColorTheme();
			});

	private void ColorThemeComboBox_SelectionChanged(object? sender, SelectionChangedEventArgs e)
	{
		//the box also raises this event when Settings opens, and an open theme editor shows its own unsaved colors
		if (FindThemePicker() is not null)
			return;

		ChangeTheme(ColorThemeComboBox, ColorThemeComboBox_SelectionChanged,
			() =>
			{
				//Saving replaces colors the user edited, so only show it until the settings are saved
				if (!PreviewUnsavedColorTheme())
					App.ApplySavedTheme();
			});
	}

	private bool PreviewUnsavedColorTheme()
	{
		if (ViewModel?.HasUnsavedColorTheme is not true)
			return false;
		App.PreviewColorTheme(ViewModel.ColorTheme.Value);
		return true;
	}

	private static void ChangeTheme(ComboBox comboBox, EventHandler<SelectionChangedEventArgs> handler, Action apply)
	{
		//Remove the combo box before changing the theme, then re-add it.
		//This is a workaround to a crash that will happen if the theme
		//is changed while the combo box is open
		comboBox.SelectionChanged -= handler;
		var parent = comboBox.Parent as Panel;
		var index = parent?.Children.IndexOf(comboBox) ?? -1;
		if (parent?.Children.Remove(comboBox) ?? false)
		{
			apply();
			parent.Children.Insert(index, comboBox);
		}
		comboBox.SelectionChanged += handler;
	}
}
