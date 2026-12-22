using LibationFileManager;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.Collections.Generic;
using System.IO;

namespace LibationFileManager.Tests;

[TestClass]
public class FlatpakConfigurationTests
{
	private const string AppId = "com.getlibation.Libation";

	[TestMethod]
	public void flatpak_is_detected_from_the_flatpak_id_environment_variable()
		=> Assert.IsTrue(Configuration.IsFlatpakSandbox(
			varName => varName == Configuration.FLATPAK_ID_ENV ? AppId : null,
			_ => false));

	[TestMethod]
	public void flatpak_is_detected_from_the_sandbox_marker_file()
		=> Assert.IsTrue(Configuration.IsFlatpakSandbox(
			_ => null,
			path => path == Configuration.FLATPAK_INFO_FILE));

	[TestMethod]
	public void flatpak_is_not_detected_outside_a_sandbox()
		=> Assert.IsFalse(Configuration.IsFlatpakSandbox(_ => null, _ => false));

	[TestMethod]
	public void empty_flatpak_id_does_not_count_as_flatpak()
		=> Assert.IsFalse(Configuration.IsFlatpakSandbox(
			varName => varName == Configuration.FLATPAK_ID_ENV ? "" : null,
			_ => false));

	[TestMethod]
	public void unreadable_marker_file_does_not_throw()
		=> Assert.IsFalse(Configuration.IsFlatpakSandbox(
			_ => null,
			_ => throw new IOException("Permission denied")));

	[TestMethod]
	public void all_known_directories_are_offered_outside_flatpak()
	{
		var all = Enum.GetValues<Configuration.KnownDirectories>();
		var expected = new List<Configuration.KnownDirectories>(all);
		expected.Remove(Configuration.KnownDirectories.None);

		var selectable = Configuration.SelectableKnownDirectories(all, isFlatpak: false);

		CollectionAssert.AreEqual(expected, selectable);
	}

	[TestMethod]
	public void app_dir_is_the_only_directory_hidden_under_flatpak()
	{
		// The application directory lives in the read-only Flatpak image (/app), so it can't hold
		// Libation Files or Books. Everything else is backed by a directory the Flatpak manifest
		// exposes to the host (~/Libation, xdg-music, xdg-documents) or by the app's own data dir.
		var selectable = Configuration.SelectableKnownDirectories(
		[
			Configuration.KnownDirectories.LibationFiles,
			Configuration.KnownDirectories.MyMusic,
			Configuration.KnownDirectories.MyDocs,
			Configuration.KnownDirectories.AppDir,
			Configuration.KnownDirectories.UserProfile
		], isFlatpak: true);

		CollectionAssert.AreEqual(new[]
		{
			Configuration.KnownDirectories.LibationFiles,
			Configuration.KnownDirectories.MyMusic,
			Configuration.KnownDirectories.MyDocs,
			Configuration.KnownDirectories.UserProfile
		}, selectable);
	}

	[TestMethod]
	public void selectable_directories_drops_none()
		=> CollectionAssert.AreEqual(
			new[] { Configuration.KnownDirectories.UserProfile },
			Configuration.SelectableKnownDirectories([Configuration.KnownDirectories.None, Configuration.KnownDirectories.UserProfile], isFlatpak: false));

	[TestMethod]
	public void xdg_cache_home_is_used_when_absolute()
		=> Assert.AreEqual("/var/cache/user",
			Configuration.GetXdgCacheHome(varName => varName == "XDG_CACHE_HOME" ? "/var/cache/user" : null, "/home/user"));

	[TestMethod]
	[DataRow(null)]
	[DataRow("")]
	[DataRow("relative/cache")]
	public void xdg_cache_home_falls_back_to_dot_cache(string? configuredCacheHome)
		=> Assert.AreEqual(Path.Combine("/home/user", ".cache"),
			Configuration.GetXdgCacheHome(varName => varName == "XDG_CACHE_HOME" ? configuredCacheHome : null, "/home/user"));
}
