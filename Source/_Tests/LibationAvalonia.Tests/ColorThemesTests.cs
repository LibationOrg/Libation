using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;
using LibationAvalonia.Themes;
using LibationFileManager;
using System.Xml.Linq;

namespace LibationAvalonia.Tests;

[TestClass]
public class ColorThemesTests
{
	private static readonly ThemeVariant[] Variants = [ThemeVariant.Light, ThemeVariant.Dark];
	private static readonly XNamespace X = "http://schemas.microsoft.com/winfx/2006/xaml";

	public static IEnumerable<object[]> ColorSchemes => Enum.GetValues<Configuration.ColorScheme>().Except([Configuration.ColorScheme.Default]).Select(c => new object[] { c });

	/// <summary>The brushes declared in App.axaml, which are the only ones a theme can color.</summary>
	private static Dictionary<string, Color> DeclaredBrushes(ThemeVariant variant)
		=> XDocument.Load(Path.Combine(AppContext.BaseDirectory, "App.axaml.xml"))
			.Descendants().Single(e => e.Name.LocalName == "ResourceDictionary" && (string?)e.Attribute(X + "Key") == variant.ToString())
			.Elements().ToDictionary(e => (string)e.Attribute(X + "Key")!, e => Color.Parse((string)e.Attribute("Color")!));

	private static string[] PaletteColors()
		=> [.. typeof(ColorPaletteResources).GetProperties().Where(p => p.PropertyType == typeof(Color)).Select(p => p.Name)];

	[TestMethod]
	[DynamicData(nameof(ColorSchemes))]
	public void Every_color_has_an_item_and_every_brush_has_a_color(Configuration.ColorScheme colorScheme)
	{
		var theme = ColorThemes.Create(colorScheme)!;
		foreach (var variant in Variants)
		{
			var colors = theme.GetThemeColors(variant);
			var brushes = DeclaredBrushes(variant).Keys;

			CollectionAssert.AreEquivalent(Array.Empty<string>(), colors.Keys.Except(brushes).Except(PaletteColors()).ToArray(), "names that color nothing");
			CollectionAssert.AreEquivalent(Array.Empty<string>(), brushes.Except(colors.Keys).ToArray(), "brushes without a color");
			Assert.IsFalse(colors.Values.Contains(default), "empty color");
		}
	}

	[TestMethod]
	public void Existing_users_keep_the_colors_they_had()
	{
		Assert.AreEqual(Configuration.ColorScheme.Default, Configuration.CreateMockInstance().ColorTheme);
		Assert.IsNull(ColorThemes.Create(Configuration.ColorScheme.Default), "the default colors must stay those of App.axaml");
	}

	[TestMethod]
	public void Copy_replaces_the_colors_of_both_variants_but_empties_none()
	{
		var target = ColorThemes.Create(Configuration.ColorScheme.Green)!;
		var source = ColorThemes.Create(Configuration.ColorScheme.Red)!
			.SetColor(ThemeVariant.Dark, "Accent", default);
		ColorThemes.Copy(source, target);

		var expected = ColorThemes.Create(Configuration.ColorScheme.Red)!
			.SetColor(ThemeVariant.Dark, "Accent", ColorThemes.Create(Configuration.ColorScheme.Green)!.GetColor(ThemeVariant.Dark, "Accent"));
		AssertSameColors(expected, target);
	}

	[TestMethod]
	[DataRow("#0078D7", "#FFFFFF")] // the usual Windows accent
	[DataRow("#FFB900", "#000000")]
	public void The_default_theme_keeps_the_old_colors_and_newer_items_follow_the_accent(string accent, string onAccent)
	{
		var live = new ChardonnayThemeBuilder()
			.Set("Accent", accent).Set("RegionColor", "#FFFFFF").Set("BaseHigh", "#000000").Set("HyperlinkNew", "Blue")
			.Set("AccentFillBrush", "#123456").Set("OnAccentFillBrush", "#123456").Theme;
		var theme = ColorThemes.CreateDefault(live);

		foreach (var variant in Variants)
		{
			foreach (var name in new[] { "Accent", "RegionColor", "BaseHigh", "HyperlinkNew" })
				Assert.AreEqual(live.GetColor(variant, name), theme.GetColor(variant, name), name);
			Assert.AreEqual(Color.Parse(accent), theme.GetColor(variant, "AccentFillBrush"));
			Assert.AreEqual(Color.Parse(onAccent), theme.GetColor(variant, "OnAccentFillBrush"));
			Assert.IsGreaterThanOrEqualTo(4.2, Contrast(theme.GetColor(variant, "OnAccentFillBrush"), Color.Parse(accent)));
		}
	}

	[TestMethod]
	public void Warnings_are_readable_in_the_default_theme()
	{
		Assert.IsGreaterThanOrEqualTo(4.5, Contrast(DeclaredBrushes(ThemeVariant.Light)["WarningTextBrush"], Colors.White));
		Assert.IsGreaterThanOrEqualTo(4.5, Contrast(DeclaredBrushes(ThemeVariant.Dark)["WarningTextBrush"], Colors.Black));
	}

	[TestMethod]
	public void Each_color_scheme_looks_different()
		=> Assert.AreEqual(ColorSchemes.Count(), ColorSchemes.Select(c => ColorThemes.Create((Configuration.ColorScheme)c[0])!.GetColor(ThemeVariant.Dark, "Accent")).Distinct().Count());

	[TestMethod]
	[DynamicData(nameof(ColorSchemes))]
	public void Text_and_buttons_are_readable(Configuration.ColorScheme colorScheme)
	{
		var theme = ColorThemes.Create(colorScheme)!;
		foreach (var variant in Variants)
		{
			Color color(string name) => theme.GetColor(variant, name);
			void readable(string text, string background)
				=> Assert.IsGreaterThanOrEqualTo(4.5, Contrast(color(text), color(background)), $"{variant} {text} on {background}");

			readable("BaseHigh", "RegionColor");
			readable("BaseMedium", "RegionColor");
			readable("HyperlinkNew", "RegionColor");
			readable("WarningTextBrush", "RegionColor");
			readable("OnAccentFillBrush", "AccentFillBrush");
			readable("BaseHigh", "DataGridRowSelectedBackgroundBrush");
			Assert.IsGreaterThanOrEqualTo(1.15, Contrast(color("RowRuleBrush"), color("RegionColor")), $"{variant} row rule");
		}
	}

	[TestMethod]
	public void FillMissing_keeps_the_colors_a_theme_has()
	{
		var theme = ColorThemes.Create(Configuration.ColorScheme.Green)!;
		ColorThemes.FillMissing(theme, ColorThemes.Create(Configuration.ColorScheme.Red)!);

		AssertSameColors(ColorThemes.Create(Configuration.ColorScheme.Green)!, theme);
	}

	[TestMethod]
	public void FillMissing_makes_new_items_follow_an_older_themes_own_colors()
	{
		var theme = new ChardonnayThemeBuilder().Set("Accent", "#FFFF00").Set("RegionColor", "#102030").Set("BaseHigh", "#F0F0F0").Theme;
		ColorThemes.FillMissing(theme, ColorThemes.Create(Configuration.ColorScheme.Blue)!);

		foreach (var variant in Variants)
		{
			Assert.AreEqual(Color.Parse("#FFFF00"), theme.GetColor(variant, "AccentFillBrush"));
			Assert.AreEqual(Colors.Black, theme.GetColor(variant, "OnAccentFillBrush"), "text on yellow");
			Assert.AreEqual(Color.Parse("#1F2E3D"), theme.GetColor(variant, "QueuePaneBrush"), "background with a little of the text color");
			Assert.IsEmpty(ColorThemes.Create(Configuration.ColorScheme.Blue)!.GetThemeColors(variant).Keys.Where(n => theme.GetColor(variant, n) == default));
		}
	}

	[TestMethod]
	public void A_saved_theme_reads_back_the_same()
	{
		var path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid()}.json");
		try
		{
			using (var saved = new ChardonnayThemePersister(ColorThemes.Create(Configuration.ColorScheme.Charcoal)!, path))
				saved.Target.Save();
			using var read = new ChardonnayThemePersister(path);

			AssertSameColors(ColorThemes.Create(Configuration.ColorScheme.Charcoal)!, read.Target);
		}
		finally
		{
			File.Delete(path);
		}
	}

	internal static void AssertSameColors(ChardonnayTheme expected, ChardonnayTheme actual)
	{
		foreach (var variant in Variants)
			AssertSameColors(expected, actual, variant);
	}

	internal static void AssertSameColors(ChardonnayTheme expected, ChardonnayTheme actual, ThemeVariant variant)
		=> CollectionAssert.AreEquivalent(expected.GetThemeColors(variant).ToArray(), actual.GetThemeColors(variant).ToArray(), variant.ToString());

	private static double Contrast(Color a, Color b)
	{
		static double channel(byte value) => value / 255d is var v && v <= 0.03928 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4);
		static double luminance(Color c) => 0.2126 * channel(c.R) + 0.7152 * channel(c.G) + 0.0722 * channel(c.B);
		var (x, y) = (luminance(a), luminance(b));
		return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05);
	}
}
