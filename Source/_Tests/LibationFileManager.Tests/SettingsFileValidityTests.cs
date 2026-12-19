using LibationFileManager;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.IO;
using System.Linq;
using System.Runtime.Versioning;

namespace LibationFileManager.Tests;

[TestClass]
public class SettingsFileValidityTests
{
	private string tempRoot = string.Empty;
	private string SettingsFile => Path.Combine(tempRoot, LibationFiles.SETTINGS_JSON);

	[TestInitialize]
	public void Initialize()
		=> tempRoot = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), $"libation-settings-tests-{Guid.NewGuid():N}")).FullName;

	[TestCleanup]
	public void Cleanup()
	{
		try { Directory.Delete(tempRoot, recursive: true); }
		catch (IOException) { }
	}

	[TestMethod]
	public void unreadable_settings_file_is_left_alone()
	{
		const string settings = """{ "Books": "/books", "SomeSetting": true }""";
		File.WriteAllText(SettingsFile, settings);

		// Another process (a sync client, an antivirus scan) holding the file open without sharing.
		using (new FileStream(SettingsFile, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
			Assert.IsFalse(LibationFiles.SettingsFileIsValid(SettingsFile));

		Assert.AreEqual(settings, File.ReadAllText(SettingsFile));
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Linux | OperatingSystems.OSX)]
	[SupportedOSPlatform("linux")]
	[SupportedOSPlatform("macos")]
	public void settings_file_without_read_permission_is_left_alone()
	{
		if (Environment.UserName == "root")
			Assert.Inconclusive("root can read the file anyway");

		const string settings = """{ "Books": "/books", "SomeSetting": true }""";
		File.WriteAllText(SettingsFile, settings);

		// For example a Docker volume owned by another user.
		File.SetUnixFileMode(SettingsFile, UnixFileMode.None);
		try
		{
			Assert.IsFalse(LibationFiles.SettingsFileIsValid(SettingsFile));
		}
		finally
		{
			File.SetUnixFileMode(SettingsFile, UnixFileMode.UserRead | UnixFileMode.UserWrite);
		}

		Assert.AreEqual(settings, File.ReadAllText(SettingsFile));
	}

	[TestMethod]
	public void corrupt_settings_file_is_backed_up_before_reset()
	{
		const string corrupt = """{ "Books": "/books", """;
		File.WriteAllText(SettingsFile, corrupt);

		Assert.IsFalse(LibationFiles.SettingsFileIsValid(SettingsFile));

		Assert.AreEqual("{}", File.ReadAllText(SettingsFile));
		var backup = Directory.GetFiles(tempRoot, "Settings.json.*.bak").Single();
		Assert.AreEqual(corrupt, File.ReadAllText(backup));
	}
}
