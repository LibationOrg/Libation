using System;
using System.Collections.Generic;

namespace FileManager.NamingTemplate;

/// <summary>
/// Removes a leading article ("The", "A", "An", ...) from a title or series name so the rest of the
/// name can be used for sorting. Articles are matched case-insensitively, per language, and only
/// as whole words (or as an elided article ending in an apostrophe, like French "L'Étranger" or "L’Étranger").
/// </summary>
public static class LeadingArticles
{
	/// <summary>The language used when a book's language is unknown.</summary>
	public const string DefaultLanguageCode = "en";

	private static readonly Dictionary<string, string[]> ArticlesByLanguage = new(StringComparer.OrdinalIgnoreCase)
	{
		["en"] = ["the", "a", "an"],
		["fr"] = ["le", "la", "les", "l'", "un", "une", "des"],
		["es"] = ["el", "la", "los", "las", "un", "una", "unos", "unas"],
		["it"] = ["il", "lo", "la", "i", "gli", "le", "l'", "un'", "un", "uno", "una"],
		["de"] = ["der", "die", "das", "den", "dem", "des", "ein", "eine", "einen", "einem", "einer", "eines"],
		["pt"] = ["o", "a", "os", "as", "um", "uma", "uns", "umas"],
		["nl"] = ["de", "het", "een"],
		["sv"] = ["en", "ett"],
		["da"] = ["en", "et", "den", "det", "de"],
		["no"] = ["en", "et", "ei", "den", "det", "de"],
	};

	/// <summary>
	/// Returns <paramref name="value"/> without a leading article of <paramref name="languageCode"/>
	/// (a two-letter ISO 639-1 code, eg "en"). A missing or blank code falls back to English.
	/// Languages without an article list are returned unchanged (apart from leading whitespace).
	/// If nothing would be left after removing the article, <paramref name="value"/> is returned unchanged.
	/// </summary>
	public static string StripLeadingArticle(string? value, string? languageCode = null)
	{
		if (string.IsNullOrEmpty(value)) return string.Empty;

		var trimmed = value.TrimStart();

		var code = string.IsNullOrWhiteSpace(languageCode) ? DefaultLanguageCode : languageCode.Trim();
		if (code.IndexOf('-') is var separator and > 0)
			code = code[..separator];

		if (!ArticlesByLanguage.TryGetValue(code, out var articles))
			return trimmed;

		// typographic apostrophe (U+2019) is used like the ASCII apostrophe in French and Italian titles
		var normalized = trimmed.Replace('’', '\'');

		foreach (var article in articles)
		{
			var prefix = article.EndsWith('\'') ? article : article + " ";
			if (normalized.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
			{
				// don't return an empty text if the article was the only thing in it
				var rest = trimmed[prefix.Length..].TrimStart();
				return rest.Length == 0 ? trimmed : rest;
			}
		}

		return trimmed;
	}
}