using System;
using System.Collections.Generic;
using FileManager.NamingTemplate;

namespace LibationFileManager.Templates;

public record SeriesDto(string? Name, string? Number, string AudibleSeriesId) : IFormattable
{
	public SeriesOrder Order { get; } = SeriesOrder.Parse(Number);

	/// <summary>Two-letter ISO 639-1 code of the book's language, used by language-aware text formatters (eg the leading article modifier <c>{N:A}</c>).</summary>
	public string? LanguageCode { get; init; }

	public static readonly Dictionary<string, Func<SeriesDto, object?>> FormatReplacements = new(StringComparer.OrdinalIgnoreCase)
	{
		{ "#", dto => dto.Order },
		{ "N", dto => dto.Name },
		{ "ID", dto => dto.AudibleSeriesId }
	};

	public override string? ToString() => Name?.Trim();

	public string ToString(string? format, IFormatProvider? provider)
		=> string.IsNullOrWhiteSpace(format)
			? ToString() ?? string.Empty
			: CommonFormatters.TemplateStringFormatter(this, format, provider, FormatReplacements, LanguageCode);
}
