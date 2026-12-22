using System;
using System.IO;

namespace LibationFileManager;

public partial class Configuration
{
	/// <summary>Environment variable Flatpak sets for every app it launches.</summary>
	public const string FLATPAK_ID_ENV = "FLATPAK_ID";

	/// <summary>Marker file Flatpak mounts at the root of every sandbox.</summary>
	public const string FLATPAK_INFO_FILE = "/.flatpak-info";

	/// <summary>
	/// Flatpak runs every app inside a sandbox with its own <c>$HOME</c> (<c>~/.var/app/&lt;app-id&gt;</c>) and its own private
	/// <c>/tmp</c> and <c>/var/tmp</c>. It announces this with the <c>FLATPAK_ID</c> environment variable and the
	/// <c>/.flatpak-info</c> file; check both so the detection also works when the app is started through a wrapper.
	/// </summary>
	internal static bool IsFlatpakSandbox(Func<string, string?>? getEnv = null, Func<string, bool>? fileExists = null)
	{
		getEnv ??= Environment.GetEnvironmentVariable;
		if (!string.IsNullOrEmpty(getEnv(FLATPAK_ID_ENV)))
			return true;

		fileExists ??= File.Exists;
		try
		{
			return fileExists(FLATPAK_INFO_FILE);
		}
		catch
		{
			return false;
		}
	}

	/// <summary>
	/// XDG cache directory: <c>$XDG_CACHE_HOME</c>, or <c>~/.cache</c> when that is unset. Under Flatpak both point
	/// inside <c>~/.var/app/&lt;app-id&gt;/cache</c>, which is writable, on disk and survives updates.
	/// </summary>
	internal static string GetXdgCacheHome(Func<string, string?>? getEnv = null, string? userHome = null)
	{
		getEnv ??= Environment.GetEnvironmentVariable;
		var cacheHome = getEnv("XDG_CACHE_HOME");
		if (!string.IsNullOrWhiteSpace(cacheHome) && Path.IsPathRooted(cacheHome))
			return cacheHome;

		userHome ??= Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
		return Path.Combine(userHome, ".cache");
	}

	/// <summary>Libation's per-user cache directory on Linux.</summary>
	public static string LocalCacheAppData => Path.GetFullPath(Path.Combine(GetXdgCacheHome(), "Libation"));
}
