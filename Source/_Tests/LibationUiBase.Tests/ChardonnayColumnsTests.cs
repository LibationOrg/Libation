using LibationFileManager;
using LibationUiBase.GridView;

namespace LibationUiBase.Tests;

[TestClass]
[DoNotParallelize]
public class ChardonnayColumnsTests
{
	private Configuration config = null!;

	[TestInitialize]
	public void CreateConfig() => config = Configuration.CreateMockInstance();

	[TestCleanup]
	public void RestoreConfig() => Configuration.RestoreSingletonInstance();

	[TestMethod]
	[DataRow("Title", true)]
	[DataRow("Series", false)]
	[DataRow("Description", false)]
	[DataRow("Category", false)]
	[DataRow("Misc", false)]
	[DataRow("Account", false)] // hidden in both apps
	public void Default_columns(string column, bool expected)
		=> Assert.AreEqual(expected, ChardonnayColumns.IsVisible(config, column));

	[TestMethod]
	public void A_saved_choice_wins_over_the_default()
	{
		config.GridColumnsVisibilities = new() { ["Series"] = true, ["Title"] = false };

		Assert.IsTrue(ChardonnayColumns.IsVisible(config, "Series"));
		Assert.IsFalse(ChardonnayColumns.IsVisible(config, "Title"));
	}

	[TestMethod]
	public void Closing_the_menu_without_a_change_hides_nothing_in_Classic()
	{
		string[] columns = ["Title", "Series", "Description", "Category", "Misc", "Account"];
		ChardonnayColumns.Save(config, columns.ToDictionary(c => c, c => ChardonnayColumns.IsVisible(config, c)));

		foreach (var column in new[] { "Series", "Description", "Category", "Misc" })
			Assert.IsTrue(config.GetColumnVisibility(column), column);
	}

	[TestMethod]
	public void A_change_is_saved()
	{
		ChardonnayColumns.Save(config, new Dictionary<string, bool> { ["Series"] = true, ["Title"] = false });

		Assert.IsTrue(ChardonnayColumns.IsVisible(config, "Series"));
		Assert.IsFalse(ChardonnayColumns.IsVisible(config, "Title"));
	}
}
