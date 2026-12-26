using LibationFileManager;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Newtonsoft.Json.Linq;
using System;
using System.Reflection;

namespace LibationFileManager.Tests;

[TestClass]
[DoNotParallelize]
public class ReplaceAccentedCharactersTests
{
	[TestCleanup]
	public void Cleanup() => Configuration.RestoreSingletonInstance();

	[TestMethod]
	public void DefaultsToFalse()
	{
		var config = Configuration.CreateMockInstance();

		Assert.IsFalse(config.Exists(nameof(Configuration.ReplaceAccentedCharacters)));
		Assert.IsFalse(config.ReplaceAccentedCharacters);
		Assert.AreEqual("Mädchen Straße", config.ReplacementCharacters.ReplaceFilenameChars("Mädchen Straße"));
	}

	[TestMethod]
	public void SettingRoundTrips()
	{
		var config = Configuration.CreateMockInstance();

		config.ReplaceAccentedCharacters = true;

		Assert.IsTrue(config.ReplaceAccentedCharacters);
		Assert.IsTrue(config.Exists(nameof(Configuration.ReplaceAccentedCharacters)));
	}

	[TestMethod]
	public void ReplacementCharacters_uses_the_setting_without_changing_the_table()
	{
		var config = Configuration.CreateMockInstance();
		var tableCount = config.ReplacementCharacters.Replacements.Count;

		config.ReplaceAccentedCharacters = true;
		var replacements = config.ReplacementCharacters;
		Assert.IsTrue(replacements.ReplaceAccentedCharacters);
		Assert.AreEqual(tableCount, replacements.Replacements.Count);
		Assert.AreEqual("Maedchen Strasse", replacements.ReplaceFilenameChars("Mädchen Straße"));

		config.ReplaceAccentedCharacters = false;
		Assert.IsFalse(config.ReplacementCharacters.ReplaceAccentedCharacters);
		Assert.AreEqual("Mädchen Straße", config.ReplacementCharacters.ReplaceFilenameChars("Mädchen Straße"));
	}

	[TestMethod]
	public void HasDescriptionAndHelpTextForSettingsUi()
	{
		var property = typeof(Configuration).GetProperty(nameof(Configuration.ReplaceAccentedCharacters))!;

		Assert.IsNotNull(property.GetCustomAttribute<System.ComponentModel.DescriptionAttribute>());
		Assert.IsFalse(string.IsNullOrWhiteSpace(Configuration.GetDescription(nameof(Configuration.ReplaceAccentedCharacters))));
		Assert.IsFalse(string.IsNullOrWhiteSpace(Configuration.GetHelpText(nameof(Configuration.ReplaceAccentedCharacters))));
	}

	[TestMethod]
	public void Conversion_settings_export_and_import_include_the_setting()
	{
		var source = Configuration.CreateMockInstance();
		source.ReplaceAccentedCharacters = true;
		var root = JObject.Parse(ConversionSettingsTransfer.ExportToJson(source));

		Assert.AreEqual(true, (bool?)root["settings"]?[nameof(Configuration.ReplaceAccentedCharacters)]);

		var target = Configuration.CreateMockInstance();
		ConversionSettingsTransfer.ImportFromJson(target, root.ToString());

		Assert.IsTrue(target.ReplaceAccentedCharacters);
		Assert.AreEqual("Maedchen", target.ReplacementCharacters.ReplaceFilenameChars("Mädchen"));
	}
}