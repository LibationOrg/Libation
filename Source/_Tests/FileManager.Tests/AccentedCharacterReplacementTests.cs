using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace FileManager.Tests;

[TestClass]
public class AccentedCharacterReplacementTests
{
	private static ReplacementCharacters Create(bool replaceAccents, params Replacement[] extra)
	{
		var replacements = ReplacementCharacters.Default(ntfs: false).Replacements.ToList();
		replacements.AddRange(extra);
		return new ReplacementCharacters { Replacements = replacements, ReplaceAccentedCharacters = replaceAccents };
	}

	[TestMethod]
	public void Off_by_default_leaves_accented_characters_unchanged()
	{
		var replacements = Create(replaceAccents: false);

		Assert.IsFalse(replacements.ReplaceAccentedCharacters);
		Assert.AreEqual("Mädchen über Straße café señor ç", replacements.ReplaceFilenameChars("Mädchen über Straße café señor ç"));
	}

	[TestMethod]
	[DataRow("Mädchen", "Maedchen")]
	[DataRow("Über", "Ueber")]
	[DataRow("Straße", "Strasse")]
	[DataRow("ÄÖÜ ẞ", "AeOeUe SS")]
	[DataRow("café", "cafe")]
	[DataRow("naïve", "naive")]
	[DataRow("façade", "facade")]
	[DataRow("señor", "senor")]
	[DataRow("Øresund Æsir Œuvre", "Oresund Aesir Oeuvre")]
	[DataRow("中文", "中文")]
	public void Accented_characters_are_transliterated(string input, string expected)
		=> Assert.AreEqual(expected, Create(replaceAccents: true).ReplaceFilenameChars(input));

	[TestMethod]
	public void Includes_the_common_accented_latin_characters()
	{
		foreach (var character in "äöüßéèêëáàâíìîóòôúùûñç")
			Assert.IsTrue(ReplacementCharacters.TryGetAccentedReplacement(character, out _), $"Missing transliteration for '{character}'");
	}

	[TestMethod]
	public void Accented_replacement_table_maps_only_to_ascii()
	{
		foreach (var (character, replacement) in ReplacementCharacters.AccentedCharacterReplacements)
		{
			Assert.IsFalse(char.IsWhiteSpace(character));
			Assert.IsTrue(replacement.Length > 0, $"Empty replacement for '{character}'");
			Assert.IsTrue(replacement.All(c => c < 128), $"Replacement '{replacement}' for '{character}' is not ASCII");
		}
	}

	[TestMethod]
	public void User_replacements_take_precedence_over_accent_defaults()
	{
		var replacements = Create(
			replaceAccents: true,
			new Replacement('ä', "a", "Custom umlaut"),
			new Replacement('#', "num", "Hash"));

		Assert.AreEqual("Marchen Oel anum", replacements.ReplaceFilenameChars("Märchen Öl a#"));
	}

	[TestMethod]
	public void Paths_replace_accents_without_changing_directory_separators()
	{
		var sep = Path.DirectorySeparatorChar;
		var input = string.Join(sep, "Musik", "Über", "Straße");
		var expected = string.Join(sep, "Musik", "Ueber", "Strasse");

		Assert.AreEqual(expected, Create(replaceAccents: true).ReplacePathChars(input));
	}

	[TestMethod]
	public void Invalid_characters_still_use_the_default_replacement()
	{
		Assert.AreEqual("Maedchen_def", Create(replaceAccents: true).ReplaceFilenameChars("Mädchen\0def"));
	}
}