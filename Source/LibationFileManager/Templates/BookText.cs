using System;
using FileManager.NamingTemplate;

namespace LibationFileManager.Templates;

/// <summary>
/// A book's text together with the book's language, so text formatters like the leading article
/// modifier <c>A</c> can use the language of the book.
/// </summary>
public record BookText(string? Value, string? LanguageCode) : IFormattable
{
	public override string ToString() => Value ?? string.Empty;

	public string ToString(string? format, IFormatProvider? provider)
		=> string.IsNullOrWhiteSpace(format)
			? ToString()
			: CommonFormatters._StringFormatter(Value, format, provider, LanguageCode);
}
