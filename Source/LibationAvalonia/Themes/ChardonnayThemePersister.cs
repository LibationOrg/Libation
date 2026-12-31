using Avalonia.Media;
using Avalonia.Styling;
using Dinah.Core.IO;
using FileManager;
using LibationFileManager;
using Newtonsoft.Json;
using System;

namespace LibationAvalonia.Themes;

public class ChardonnayThemePersister : JsonFilePersister<ChardonnayTheme>
{
	public static string jsonPath = System.IO.Path.Combine(Configuration.Instance.LibationFiles.Location, "ChardonnayTheme.json");

	public ChardonnayThemePersister(string path)
		: base(path, null) { }
	public ChardonnayThemePersister(ChardonnayTheme target, string path)
		: base(target, path, null) { }

	protected override JsonSerializerSettings GetSerializerSettings()
		=> new JsonSerializerSettings { Converters = { new ColorConverter() } };

	public static ChardonnayThemePersister? Create()
	{
		try
		{
			return System.IO.File.Exists(jsonPath)
				? new ChardonnayThemePersister(jsonPath)
				: new ChardonnayThemePersister(App.GetColorTheme(Configuration.Instance.ColorTheme), jsonPath);
		}
		catch (Exception ex)
		{
			try
			{
				Serilog.Log.Logger.Error(ex, $"Failed to open {jsonPath}. Overwriting with empty file.");
				FileUtility.SaferDelete(jsonPath);
				return new ChardonnayThemePersister(App.GetColorTheme(Configuration.Instance.ColorTheme), jsonPath);
			}
			catch (Exception ex2)
			{
				Serilog.Log.Logger.Error(ex2, $"Failed to open {jsonPath}.");
				return null;
			}
		}
	}

	/// <summary>The saved colors of both variants, with a color for every item, and without items that no longer exist.</summary>
	public static ChardonnayTheme GetSavedTheme()
	{
		var theme = App.GetColorTheme(Configuration.Instance.ColorTheme);
		using var persister = Create();
		if (persister is null)
			return theme;

		var saved = (ChardonnayTheme)persister.Target.Clone();
		ColorThemes.FillMissing(saved, theme);
		foreach (var variant in new[] { ThemeVariant.Light, ThemeVariant.Dark })
			foreach (var name in theme.GetThemeColors(variant).Keys)
				theme.SetColor(variant, name, saved.GetColor(variant, name));
		return theme;
	}

	/// <summary> Store colors as #ARGB values so that the json file is easier to manually edit </summary>
	private class ColorConverter : JsonConverter
	{
		public override bool CanConvert(Type objectType) => objectType == typeof(Color);

		public override object ReadJson(JsonReader reader, Type objectType, object? existingValue, JsonSerializer serializer)
			=> reader.Value is string hexColor && Color.TryParse(hexColor, out var color) ? color : default;

		public override void WriteJson(JsonWriter writer, object? value, JsonSerializer serializer)
		{
			if (value is Color color)
				writer.WriteValue(color.ToString());
		}
	}
}
