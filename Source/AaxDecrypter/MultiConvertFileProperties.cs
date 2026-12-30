using System;

namespace AaxDecrypter;

public record MultiConvertFileProperties
{
	public required string OutputFileName { get; set; }
	public int PartsPosition { get; set; }
	public int PartsTotal { get; set; }
	public string? Title { get; set; }
	public DateTime FileDate { get; init; } = DateTime.Now;

	/// <summary>Two-letter ISO 639-1 code of the book's language, used by language-aware text formatters (eg the leading article modifier <c>A</c>).</summary>
	public string? LanguageCode { get; init; }
}
