using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;

namespace LibationFileManager;

public partial class Configuration
{
	public static string ProcessDirectory { get; } = Path.GetDirectoryName(Environment.ProcessPath)!;
	public static string AppDir_Relative => $@".{Path.DirectorySeparatorChar}{LibationFiles.LIBATION_FILES_KEY}";
	public static string AppDir_Absolute => Path.GetFullPath(Path.Combine(ProcessDirectory, LibationFiles.LIBATION_FILES_KEY));
	public static string MyDocs => Path.GetFullPath(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Libation"));
	public static string MyMusic => Path.GetFullPath(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyMusic), "Libation"));
	// Use a per-user subdir so we don't collide with -- or get blocked by -- another local
	// user's leftover dir on shared-/tmp systems (Linux). On Windows and macOS, GetTempPath
	// already returns a per-user location, so this is just a harmless extra path segment.
	public static string WinTemp => Path.GetFullPath(Path.Combine(LargeFileTempPath, $"Libation-{Environment.UserName}"));

	/// <summary>
	/// Temp root for files the size of an audiobook. On Linux, file-hierarchy(7) keeps /tmp for small files, because it
	/// is usually in RAM and may have a per-user quota, and says to use /var/tmp for larger ones.
	/// TMPDIR still wins, and a snap can't be assumed to have access to /var/tmp.
	/// Inside a Flatpak sandbox both /tmp and /var/tmp are private to the sandbox, so large downloads go to the
	/// app's cache directory instead: it is on disk and lives in ~/.var/app/&lt;app-id&gt;/cache.
	/// </summary>
	private static string LargeFileTempPath
		=> IsRunningUnderFlatpak ? Path.Combine(LocalCacheAppData, "tmp")
		: IsLinux && !IsRunningUnderSnap && string.IsNullOrEmpty(Environment.GetEnvironmentVariable("TMPDIR")) && Directory.Exists("/var/tmp")
		? "/var/tmp"
		: Path.GetTempPath();
	public static string UserProfile => Path.GetFullPath(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Libation"));
	public static string LocalAppData => Path.GetFullPath(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Libation"));

	public enum KnownDirectories
	{
		None = 0,

		[Description("My Users folder")]
		UserProfile = 1,

		[Description("The same folder that Libation is running from")]
		AppDir = 2,

		[Description("System temporary folder")]
		WinTemp = 3,

		[Description("My Documents")]
		MyDocs = 4,

		[Description("Your settings folder (aka: Libation Files)")]
		LibationFiles = 5,

		[Description("User Application Data Folder")]
		ApplicationData = 6,

		[Description("My Music")]
		MyMusic = 7,
	}
	// use func calls so we always get the latest value of LibationFiles
	private static List<(KnownDirectories directory, Func<string?> getPathFunc)> directoryOptionsPaths { get; } = new()
	{
		(KnownDirectories.None, () => null),
		(KnownDirectories.ApplicationData, () => LocalAppData),
		(KnownDirectories.MyMusic, () => MyMusic),
		(KnownDirectories.UserProfile, () => UserProfile),
		(KnownDirectories.AppDir, () => AppDir_Relative),
		(KnownDirectories.WinTemp, () => WinTemp),
		(KnownDirectories.MyDocs, () => MyDocs),
			// this is important to not let very early calls try to accidentally load LibationFiles too early.
			// also, keep this at bottom of this list
			(KnownDirectories.LibationFiles, () => Instance!.LibationFiles.Location)
	};
	public static string? GetKnownDirectoryPath(KnownDirectories directory)
	{
		var dirFunc = directoryOptionsPaths.SingleOrDefault(dirFunc => dirFunc.directory == directory);
		return dirFunc == default ? null : dirFunc.getPathFunc();
	}
	/// <summary>
	/// The known-directory presets that make sense in this environment, in their original order.
	/// Under Flatpak the folder Libation runs from is inside the read-only application image (/app), so
	/// "the same folder that Libation is running from" can hold neither settings nor books and is left out.
	/// </summary>
	public static List<KnownDirectories> SelectableKnownDirectories(IEnumerable<KnownDirectories> directories)
		=> SelectableKnownDirectories(directories, IsRunningUnderFlatpak);

	internal static List<KnownDirectories> SelectableKnownDirectories(IEnumerable<KnownDirectories> directories, bool isFlatpak)
	{
		var selectable = new List<KnownDirectories>();
		foreach (var directory in directories)
		{
			if (directory == KnownDirectories.None)
				continue;
			if (isFlatpak && directory == KnownDirectories.AppDir)
				continue;
			selectable.Add(directory);
		}
		return selectable;
	}

	public static KnownDirectories GetKnownDirectory(string directory)
	{
		// especially important so a very early call doesn't match null => LibationFiles
		if (string.IsNullOrWhiteSpace(directory))
			return KnownDirectories.None;

		// 'First' instead of 'Single' because LibationFiles could match other directories. eg: default value of LibationFiles == UserProfile.
		// since it's a list, order matters and non-LibationFiles will be returned first
		var dirFunc = directoryOptionsPaths.FirstOrDefault(dirFunc => dirFunc.getPathFunc() == directory);
		return dirFunc == default ? KnownDirectories.None : dirFunc.directory;
	}
}
