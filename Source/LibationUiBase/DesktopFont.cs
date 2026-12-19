using System.Collections.Generic;
using System.Globalization;

namespace LibationUiBase;

public static class DesktopFont
{
	/// <summary>Prefer Plasma's native setting over its GTK compatibility setting.</summary>
	public static IEnumerable<string> GetFamilyNames(string? kdeFont, string? gtkFont)
	{
		// QFont serializes the family before the first comma.
		if (kdeFont is not null)
		{
			var comma = kdeFont.IndexOf(',');
			if (comma > 0 && kdeFont[..comma].Trim() is { Length: > 0 } family)
				yield return family;
		}

		// GTK's font-name is a Pango description, e.g. "Noto Sans 10.5".
		if (string.IsNullOrWhiteSpace(gtkFont))
			yield break;

		var name = gtkFont.Trim();
		var space = name.LastIndexOf(' ');
		if (space > 0 && double.TryParse(name.AsSpan(space + 1), CultureInfo.InvariantCulture, out _))
			name = name[..space].TrimEnd();

		yield return name;
	}
}
