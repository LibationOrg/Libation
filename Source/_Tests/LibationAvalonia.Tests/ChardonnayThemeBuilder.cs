using Avalonia.Media;
using Avalonia.Styling;
using LibationAvalonia.Themes;
using LibationFileManager;

namespace LibationAvalonia.Tests;

/// <summary>Builds themes as an earlier version saved them, without the items that are new since.</summary>
internal class ChardonnayThemeBuilder
{
	public ChardonnayTheme Theme { get; }

	public ChardonnayThemeBuilder()
	{
		//an empty theme can only be made inside LibationAvalonia, so empty a full one
		Theme = ColorThemes.Create(Configuration.ColorScheme.Blue)!;
		foreach (var variant in new[] { ThemeVariant.Light, ThemeVariant.Dark })
			foreach (var name in Theme.GetThemeColors(variant).Keys)
				Theme.SetColor(variant, name, default);
	}

	public ChardonnayThemeBuilder Set(string name, string color, ThemeVariant? onlyVariant = null)
	{
		foreach (var variant in new[] { ThemeVariant.Light, ThemeVariant.Dark })
			if (onlyVariant is null || onlyVariant == variant)
				Theme.SetColor(variant, name, Color.Parse(color));
		return this;
	}
}
