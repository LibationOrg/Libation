using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;

namespace FileManager.Tests;

/// <summary>
/// On an SMB share mounted by macOS, a folder named with composed characters can stop opening by that name once the
/// folder above it has been listed. Libation lists the Books folder all the time, so downloads failed with
/// "Could not find a part of the path" for titles containing characters such as U+30C7, and only for those.
/// <para>Escapes are used throughout because the two spellings look the same in an editor.</para>
/// </summary>
[TestClass]
public class ToMacSmbForm
{
	private const string Composed = "/Volumes/BOOKS/\u30C7\u30FC\u30C8/\u00FC.m4b";
	private const string Decomposed = "/Volumes/BOOKS/\u30C6\u3099\u30FC\u30C8/u\u0308.m4b";

	[TestMethod]
	public void decomposes_folder_and_file_names_on_a_mac_smb_share()
		=> Assert.AreEqual(Decomposed, FileUtility.ToMacSmbForm(Composed, _ => true));

	[TestMethod]
	public void leaves_other_volumes_alone()
		=> Assert.AreEqual(Composed, FileUtility.ToMacSmbForm(Composed, _ => false));

	[TestMethod]
	public void leaves_a_decomposed_path_alone()
		=> Assert.AreEqual(Decomposed, FileUtility.ToMacSmbForm(Decomposed, _ => true));

	[TestMethod]
	// Compatibility ideograph, which NFD would turn into the different character U+795E
	[DataRow("/Volumes/BOOKS/\uFA19")]
	// Angstrom sign and not-equal sign
	[DataRow("/Volumes/BOOKS/\u212B\u2260")]
	public void leaves_characters_macOS_does_not_decompose(string path)
		=> Assert.AreEqual(path, FileUtility.ToMacSmbForm(path, _ => true));

	[TestMethod]
	public void does_not_query_the_volume_when_there_is_nothing_to_decompose()
		=> Assert.AreEqual("/Volumes/BOOKS/\u72FC", FileUtility.ToMacSmbForm("/Volumes/BOOKS/\u72FC", _ => throw new InvalidOperationException("queried")));

	[TestMethod]
	public void leaves_invalid_unicode_alone()
	{
		// Built at run time: half an emoji cannot be stored in test metadata.
		var path = "/Volumes/BOOKS/\u30C7" + (char)0xD83D;
		Assert.AreEqual(path, FileUtility.ToMacSmbForm(path, _ => true));
	}

	[TestMethod]
	public void leaves_a_path_that_would_become_too_long_alone()
	{
		var path = "/" + new string('\u30C7', (LongPath.MaxPathLength - 1) / 3);
		var expected = LongPath.IsWindows ? path.Replace("\u30C7", "\u30C6\u3099") : path;
		Assert.AreEqual(expected, FileUtility.ToMacSmbForm(path, _ => true));
	}
}
