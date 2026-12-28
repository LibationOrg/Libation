using Microsoft.VisualStudio.TestTools.UnitTesting;
using System.Linq;

namespace LibationUiBase.Tests;

[TestClass]
public class DesktopFontTests
{
	[TestMethod]
	public void plasma_family_precedes_gtk_fallback()
	{
		var families = DesktopFont.GetFamilyNames("Monospace,10,-1,5,400,0,0,0,0,0", "Noto Sans  10");
		CollectionAssert.AreEqual(new[] { "Monospace", "Noto Sans" }, families.ToArray());
	}

	[TestMethod]
	[DataRow("Source Sans 3 10.5", "Source Sans 3")]
	[DataRow("  DejaVu Sans  ", "DejaVu Sans")]
	[DataRow("Cantarell 11", "Cantarell")]
	public void gtk_family_preserves_words_and_embedded_numbers(string description, string expected)
	{
		Assert.AreEqual(expected, DesktopFont.GetFamilyNames(null, description).Single());
	}

	[TestMethod]
	[DataRow(null, null)]
	[DataRow("invalid", " ")]
	[DataRow(" ,10", null)]
	public void missing_or_empty_families_leave_the_default_alone(string? kde, string? gtk)
	{
		Assert.IsFalse(DesktopFont.GetFamilyNames(kde, gtk).Any());
	}
}
