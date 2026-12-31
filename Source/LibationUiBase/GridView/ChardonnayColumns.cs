using LibationFileManager;
using System.Collections.Generic;

namespace LibationUiBase.GridView;

/// <summary>
/// Which grid columns Chardonnay shows. It hides more than Classic by default, because its title column already
/// shows the series, but both save the user's choices to the same setting.
/// </summary>
public static class ChardonnayColumns
{
	private static readonly HashSet<string> HiddenByDefault = ["Series", "Description", "Category", "Misc"];

	public static bool IsVisible(Configuration config, string column)
		=> config.GridColumnsVisibilities.TryGetValue(column, out var isVisible) ? isVisible
		: !HiddenByDefault.Contains(column) && config.GetColumnVisibility(column);

	/// <summary>Saves only what the user changed, so that Chardonnay's defaults don't hide columns in Classic.</summary>
	public static void Save(Configuration config, IEnumerable<KeyValuePair<string, bool>> visibilities)
	{
		var saved = config.GridColumnsVisibilities;
		foreach (var (column, isVisible) in visibilities)
		{
			if (IsVisible(config, column) != isVisible)
				saved[column] = isVisible;
		}
		config.GridColumnsVisibilities = saved;
	}
}
