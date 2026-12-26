using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace FileManager;

public record Replacement
{
	public const int FIXED_COUNT = 6;

	internal const char QUOTE_MARK = '"';
	[JsonIgnore] public bool Mandatory { get; set; }
	[JsonProperty] public char CharacterToReplace { get; private set; }
	[JsonProperty] public string ReplacementString { get; private set; }
	[JsonProperty] public string Description { get; set; }
	public override string ToString() => $"{CharacterToReplace} → {ReplacementString} ({Description})";

	public Replacement(char charToReplace, string replacementString, string description)
	{
		CharacterToReplace = charToReplace;
		ReplacementString = replacementString;
		Description = description;
	}
	private Replacement(char charToReplace, string replacementString, string description, bool mandatory)
		: this(charToReplace, replacementString, description)
	{
		Mandatory = mandatory;
	}

	public void Update(char charToReplace, string replacementString, string description)
	{
		ReplacementString = replacementString;

		if (!Mandatory)
		{
			CharacterToReplace = charToReplace;
			Description = description;
		}
	}

	public static Replacement OtherInvalid(string replacement) => new(default, replacement, "All other invalid characters", true);
	public static Replacement FilenameForwardSlash(string replacement) => new('/', replacement, "Forward Slash (Filename Only)", true);
	public static Replacement FilenameBackSlash(string replacement) => new('\\', replacement, "Back Slash (Filename Only)", true);
	public static Replacement OpenQuote(string replacement) => new('"', replacement, "Open Quote", true);
	public static Replacement CloseQuote(string replacement) => new('"', replacement, "Close Quote", true);
	public static Replacement OtherQuote(string replacement) => new('"', replacement, "Other Quote", true);
	public static Replacement Colon(string replacement) => new(':', replacement, "Colon");
	public static Replacement Asterisk(string replacement) => new('*', replacement, "Asterisk");
	public static Replacement QuestionMark(string replacement) => new('?', replacement, "Question Mark");
	public static Replacement OpenAngleBracket(string replacement) => new('<', replacement, "Open Angle Bracket");
	public static Replacement CloseAngleBracket(string replacement) => new('>', replacement, "Close Angle Bracket");
	public static Replacement Pipe(string replacement) => new('|', replacement, "Vertical Line");

}

[JsonConverter(typeof(ReplacementCharactersConverter))]
public class ReplacementCharacters
{
	public override bool Equals(object? obj)
	{
		if (obj is ReplacementCharacters second && Replacements.Count == second.Replacements.Count)
		{
			for (int i = 0; i < Replacements.Count; i++)
				if (Replacements[i] != second.Replacements[i])
					return false;

			return true;
		}
		return false;
	}
	public override int GetHashCode() => Replacements.GetHashCode();

	public static ReplacementCharacters Default(bool ntfs) => ntfs ? HiFi_NTFS : HiFi_Other;
	public static ReplacementCharacters LoFiDefault(bool ntfs) => ntfs ? LoFi_NTFS : LoFi_Other;
	public static ReplacementCharacters Barebones(bool ntfs) => ntfs ? BareBones_NTFS : BareBones_Other;

	#region Defaults
	private static readonly ReplacementCharacters HiFi_NTFS = new()
	{
		Replacements = [
				Replacement.OtherInvalid("_"),
				Replacement.FilenameForwardSlash("∕"),
				Replacement.FilenameBackSlash(""),
				Replacement.OpenQuote("“"),
				Replacement.CloseQuote("”"),
				Replacement.OtherQuote("＂"),
				Replacement.OpenAngleBracket("＜"),
				Replacement.CloseAngleBracket("＞"),
				Replacement.Colon("_"),
				Replacement.Asterisk("✱"),
				Replacement.QuestionMark("？"),
				Replacement.Pipe("⏐")]
	};

	private static readonly ReplacementCharacters HiFi_Other = new()
	{
		Replacements = [
				Replacement.OtherInvalid("_"),
				Replacement.FilenameForwardSlash("∕"),
				Replacement.FilenameBackSlash("\\"),
				Replacement.OpenQuote("“"),
				Replacement.CloseQuote("”"),
				Replacement.OtherQuote("\"")]
	};

	private static readonly ReplacementCharacters LoFi_NTFS = new()
	{
		Replacements = [
				Replacement.OtherInvalid("_"),
				Replacement.FilenameForwardSlash("_"),
				Replacement.FilenameBackSlash("_"),
				Replacement.OpenQuote("'"),
				Replacement.CloseQuote("'"),
				Replacement.OtherQuote("'"),
				Replacement.OpenAngleBracket("{"),
				Replacement.CloseAngleBracket("}"),
				Replacement.Colon("-")]
	};

	private static readonly ReplacementCharacters LoFi_Other = new()
	{
		Replacements = [
				Replacement.OtherInvalid("_"),
				Replacement.FilenameForwardSlash("_"),
				Replacement.FilenameBackSlash("\\"),
				Replacement.OpenQuote("\""),
				Replacement.CloseQuote("\""),
				Replacement.OtherQuote("\"")]
	};

	private static readonly ReplacementCharacters BareBones_NTFS = new()
	{
		Replacements = [
				Replacement.OtherInvalid("_"),
				Replacement.FilenameForwardSlash("_"),
				Replacement.FilenameBackSlash("_"),
				Replacement.OpenQuote("_"),
				Replacement.CloseQuote("_"),
				Replacement.OtherQuote("_")]
	};

	private static readonly ReplacementCharacters BareBones_Other = new()
	{
		Replacements = [
				Replacement.OtherInvalid("_"),
				Replacement.FilenameForwardSlash("_"),
				Replacement.FilenameBackSlash("\\"),
				Replacement.OpenQuote("\""),
				Replacement.CloseQuote("\""),
				Replacement.OtherQuote("\"")]
	};
	#endregion
	/// <summary>
	/// Characters to consider invalid in filenames in addition to those returned by <see cref="Path.GetInvalidFileNameChars()"/>
	/// </summary>
	public static char[] AdditionalInvalidFilenameCharacters { get; set; } = [];

	internal static bool IsWindows => Environment.OSVersion.Platform is PlatformID.Win32NT;

	private static char[] invalidPathChars { get; } = Path.GetInvalidFileNameChars().Except(new[] {
			Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar
		}).ToArray();

	private static char[] invalidSlashes { get; } = Path.GetInvalidFileNameChars().Intersect(new[] {
			Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar
		}).ToArray();

	public required IReadOnlyList<Replacement> Replacements { get; init; }

	/// <summary>
	/// When enabled, common accented Latin characters in file and folder names are transliterated
	/// to plain ASCII letters (e.g. ä → ae, ö → oe, ü → ue, ß → ss, é → e). Off by default so
	/// existing libraries keep their file names.
	/// </summary>
	public bool ReplaceAccentedCharacters { get; init; }

	/// <summary>
	/// Transliterations used when <see cref="ReplaceAccentedCharacters"/> is enabled. German umlauts
	/// and ß use their common two-letter transliteration; other Latin letters with diacritics are
	/// replaced with their unaccented base letter.
	/// </summary>
	public static IReadOnlyDictionary<char, string> AccentedCharacterReplacements { get; } = new Dictionary<char, string>
	{
		// German umlauts and sharp s
		['ä'] = "ae", ['ö'] = "oe", ['ü'] = "ue", ['ß'] = "ss",
		['Ä'] = "Ae", ['Ö'] = "Oe", ['Ü'] = "Ue", ['ẞ'] = "SS",
		// Ligatures
		['æ'] = "ae", ['Æ'] = "Ae",
		['œ'] = "oe", ['Œ'] = "Oe",
		// Other accented Latin letters, grouped by base letter
		['á'] = "a", ['à'] = "a", ['â'] = "a", ['ã'] = "a", ['å'] = "a", ['ā'] = "a", ['ă'] = "a", ['ą'] = "a",
		['Á'] = "A", ['À'] = "A", ['Â'] = "A", ['Ã'] = "A", ['Å'] = "A", ['Ā'] = "A", ['Ă'] = "A", ['Ą'] = "A",
		['ç'] = "c", ['ć'] = "c", ['ĉ'] = "c", ['ċ'] = "c", ['č'] = "c",
		['Ç'] = "C", ['Ć'] = "C", ['Ĉ'] = "C", ['Ċ'] = "C", ['Č'] = "C",
		['ď'] = "d", ['đ'] = "d", ['ð'] = "d",
		['Ď'] = "D", ['Đ'] = "D", ['Ð'] = "D",
		['é'] = "e", ['è'] = "e", ['ê'] = "e", ['ë'] = "e", ['ē'] = "e", ['ĕ'] = "e", ['ė'] = "e", ['ę'] = "e", ['ě'] = "e",
		['É'] = "E", ['È'] = "E", ['Ê'] = "E", ['Ë'] = "E", ['Ē'] = "E", ['Ĕ'] = "E", ['Ė'] = "E", ['Ę'] = "E", ['Ě'] = "E",
		['ĝ'] = "g", ['ğ'] = "g", ['ġ'] = "g", ['ģ'] = "g",
		['Ĝ'] = "G", ['Ğ'] = "G", ['Ġ'] = "G", ['Ģ'] = "G",
		['ĥ'] = "h", ['ħ'] = "h",
		['Ĥ'] = "H", ['Ħ'] = "H",
		['í'] = "i", ['ì'] = "i", ['î'] = "i", ['ï'] = "i", ['ĩ'] = "i", ['ī'] = "i", ['ĭ'] = "i", ['į'] = "i", ['ı'] = "i",
		['Í'] = "I", ['Ì'] = "I", ['Î'] = "I", ['Ï'] = "I", ['Ĩ'] = "I", ['Ī'] = "I", ['Ĭ'] = "I", ['Į'] = "I", ['İ'] = "I",
		['ĵ'] = "j", ['Ĵ'] = "J",
		['ķ'] = "k", ['Ķ'] = "K",
		['ĺ'] = "l", ['ļ'] = "l", ['ľ'] = "l", ['ŀ'] = "l", ['ł'] = "l",
		['Ĺ'] = "L", ['Ļ'] = "L", ['Ľ'] = "L", ['Ŀ'] = "L", ['Ł'] = "L",
		['ñ'] = "n", ['ń'] = "n", ['ņ'] = "n", ['ň'] = "n", ['ŉ'] = "n", ['ŋ'] = "n",
		['Ñ'] = "N", ['Ń'] = "N", ['Ņ'] = "N", ['Ň'] = "N", ['Ŋ'] = "N",
		['ó'] = "o", ['ò'] = "o", ['ô'] = "o", ['õ'] = "o", ['ø'] = "o", ['ō'] = "o", ['ŏ'] = "o", ['ő'] = "o",
		['Ó'] = "O", ['Ò'] = "O", ['Ô'] = "O", ['Õ'] = "O", ['Ø'] = "O", ['Ō'] = "O", ['Ŏ'] = "O", ['Ő'] = "O",
		['ŕ'] = "r", ['ŗ'] = "r", ['ř'] = "r",
		['Ŕ'] = "R", ['Ŗ'] = "R", ['Ř'] = "R",
		['ś'] = "s", ['ŝ'] = "s", ['ş'] = "s", ['š'] = "s",
		['Ś'] = "S", ['Ŝ'] = "S", ['Ş'] = "S", ['Š'] = "S",
		['ţ'] = "t", ['ť'] = "t", ['ŧ'] = "t",
		['Ţ'] = "T", ['Ť'] = "T", ['Ŧ'] = "T",
		['þ'] = "th", ['Þ'] = "Th",
		['ú'] = "u", ['ù'] = "u", ['û'] = "u", ['ũ'] = "u", ['ū'] = "u", ['ŭ'] = "u", ['ů'] = "u", ['ű'] = "u", ['ų'] = "u",
		['Ú'] = "U", ['Ù'] = "U", ['Û'] = "U", ['Ũ'] = "U", ['Ū'] = "U", ['Ŭ'] = "U", ['Ů'] = "U", ['Ű'] = "U", ['Ų'] = "U",
		['ý'] = "y", ['ÿ'] = "y", ['ŷ'] = "y",
		['Ý'] = "Y", ['Ÿ'] = "Y", ['Ŷ'] = "Y",
		['ź'] = "z", ['ż'] = "z", ['ž'] = "z",
		['Ź'] = "Z", ['Ż'] = "Z", ['Ž'] = "Z"
	};

	public static bool TryGetAccentedReplacement(char character, out string replacement)
		=> AccentedCharacterReplacements.TryGetValue(character, out replacement!);

	private string DefaultReplacement => Replacements[0].ReplacementString;
	private Replacement ForwardSlash => Replacements[1];
	private Replacement BackSlash => Replacements[2];
	private string OpenQuote => Replacements[3].ReplacementString;
	private string CloseQuote => Replacements[4].ReplacementString;
	private string OtherQuote => Replacements[5].ReplacementString;

	private string GetFilenameCharReplacement(char toReplace, char preceding, char succeding)
	{
		if (toReplace == ForwardSlash.CharacterToReplace)
			return ForwardSlash.ReplacementString;
		else if (toReplace == BackSlash.CharacterToReplace)
			return BackSlash.ReplacementString;
		else return GetPathCharReplacement(toReplace, preceding, succeding);
	}
	private string GetPathCharReplacement(char toReplace, char preceding, char succeding)
	{
		if (toReplace == Replacement.QUOTE_MARK)
		{
			if (
				preceding == default ||
					(
						!char.IsLetter(preceding) &&
						!char.IsNumber(preceding) &&
						(char.IsLetter(succeding) || char.IsNumber(succeding))
					)
				)
				return OpenQuote;
			else if (
					succeding == default ||
						(
							!char.IsLetter(succeding) &&
							!char.IsNumber(succeding) &&
							(char.IsLetter(preceding) || char.IsNumber(preceding))
						)
					)
				return CloseQuote;
			else
				return OtherQuote;
		}

		if (!IsWindows && toReplace == BackSlash.CharacterToReplace)
			return BackSlash.ReplacementString;

		//Replace any other non-mandatory characters
		for (int i = Replacement.FIXED_COUNT; i < Replacements.Count; i++)
		{
			var r = Replacements[i];
			if (r.CharacterToReplace == toReplace)
				return r.ReplacementString;
		}

		//User-defined replacements take precedence over the optional accented-character transliterations.
		if (ReplaceAccentedCharacters && TryGetAccentedReplacement(toReplace, out var accentedReplacement))
			return accentedReplacement;

		return DefaultReplacement;
	}

	private static bool CharIsPathInvalid(char c)
		=> invalidPathChars.Contains(c) || AdditionalInvalidFilenameCharacters.Contains(c);

	public static bool ContainsInvalidPathChar(string path)
		=> path.Any(CharIsPathInvalid);
	public static bool ContainsInvalidFilenameChar(string path)
		=> ContainsInvalidPathChar(path) || path.Any(c => invalidSlashes.Contains(c));

	public string ReplaceFilenameChars(string fileName)
	{
		if (string.IsNullOrEmpty(fileName)) return string.Empty;
		var builder = new System.Text.StringBuilder();
		for (var i = 0; i < fileName.Length; i++)
		{
			var c = fileName[i];

			if (CharIsPathInvalid(c)
				|| invalidSlashes.Contains(c)
				|| Replacements.Any(r => r.CharacterToReplace == c) /* Replace any other legal characters that the user wants. */
				|| (ReplaceAccentedCharacters && TryGetAccentedReplacement(c, out _)))
			{
				char preceding = i > 0 ? fileName[i - 1] : default;
				char succeeding = i < fileName.Length - 1 ? fileName[i + 1] : default;
				builder.Append(GetFilenameCharReplacement(c, preceding, succeeding));
			}
			else
				builder.Append(c);
		}
		return builder.ToString();
	}

	public string ReplacePathChars(string pathStr)
	{
		if (string.IsNullOrEmpty(pathStr)) return string.Empty;

		var builder = new System.Text.StringBuilder();
		for (var i = 0; i < pathStr.Length; i++)
		{
			var c = pathStr[i];

			if (
				(
					CharIsPathInvalid(c)
					|| (    // Replace any other legal characters that the user wants.
							c != Path.DirectorySeparatorChar
							&& c != Path.AltDirectorySeparatorChar
							&& (Replacements.Any(r => r.CharacterToReplace == c)
								|| (ReplaceAccentedCharacters && TryGetAccentedReplacement(c, out _)))
						)
				)
				&& !(   // replace all colons except drive letter designator on Windows
						c == ':'
						&& i == 1
						&& Path.IsPathRooted(pathStr)
						&& IsWindows
				)
			)
			{
				char preceding = i > 0 ? pathStr[i - 1] : default;
				char succeeding = i < pathStr.Length - 1 ? pathStr[i + 1] : default;
				builder.Append(GetPathCharReplacement(c, preceding, succeeding));
			}
			else
				builder.Append(c);
		}
		return builder.ToString();
	}
}

#region JSON Converter
internal class ReplacementCharactersConverter : JsonConverter
{
	public override bool CanConvert(Type objectType)
		=> objectType == typeof(ReplacementCharacters);

	public override object ReadJson(JsonReader reader, Type objectType, object? existingValue, JsonSerializer serializer)
	{
		var defaults = ReplacementCharacters.Default(ReplacementCharacters.IsWindows).Replacements;

		var jObj = JObject.Load(reader);
		var replaceArr = jObj[nameof(Replacement)];
		var dict = replaceArr?.ToObject<Replacement[]>()?.ToList() ?? defaults;

		//Ensure that the first 6 replacements are for the expected chars and that all replacement strings are valid.
		//If not, reset to default.
		for (int i = 0; i < Replacement.FIXED_COUNT; i++)
		{
			if (dict.Count < Replacement.FIXED_COUNT
				|| dict[i].CharacterToReplace != defaults[i].CharacterToReplace
				|| dict[i].Description != defaults[i].Description)
			{
				dict = defaults;
				break;
			}

			//First FIXED_COUNT are mandatory
			dict[i].Mandatory = true;
		}

		return new ReplacementCharacters { Replacements = dict };
	}

	public override void WriteJson(JsonWriter writer, object? value, JsonSerializer serializer)
	{
		if (value is not ReplacementCharacters replacements)
			return;

		var propertyNames = replacements.Replacements
			.Select(JObject.FromObject).ToList();

		var prop = new JProperty(nameof(Replacement), new JArray(propertyNames));

		var obj = new JObject();
		obj.AddFirst(prop);
		obj.WriteTo(writer);
	}
}
#endregion
