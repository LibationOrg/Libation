using Avalonia;
using Avalonia.Media;
using LibationUiBase;
using SkiaSharp;
using System;
using Tmds.DBus.Protocol;

namespace LibationAvalonia.Themes;

internal static class LinuxDesktopFont
{
	private const string KdeGeneral = "org.kde.kdeglobals.General";
	private const string GnomeInterface = "org.gnome.desktop.interface";

	public static AppBuilder UseDesktopFont(this AppBuilder builder)
	{
		if (!OperatingSystem.IsLinux())
			return builder;

		try
		{
			var connection = DBusConnection.Session;
			using var writer = connection.GetMessageWriter();
			writer.WriteMethodCallHeader(
				"org.freedesktop.portal.Desktop", "/org/freedesktop/portal/desktop",
				"org.freedesktop.portal.Settings", "ReadAll", "as");
			writer.WriteArray(new string[] { KdeGeneral, GnomeInterface });

			var request = connection.CallMethodAsync(writer.CreateMessage(), ReadFont);
			var (kde, gnome) = request.WaitAsync(TimeSpan.FromMilliseconds(300)).GetAwaiter().GetResult();
			foreach (var name in DesktopFont.GetFamilyNames(kde, gnome))
			{
				// Resolve fontconfig aliases such as "Monospace" to the installed family.
				using var face = SKFontManager.Default.MatchFamily(name);
				if (face is null)
					continue;

				// Fluent requests Inter even when the platform default is different.
				builder.With(new FontManagerOptions { DefaultFamilyName = face.FamilyName })
					.AfterSetup(app => app.Instance!.Resources["ContentControlThemeFontFamily"] = FontFamily.Default);
				break;
			}
		}
		catch (Exception ex) when (ex is DBusExceptionBase or TimeoutException or InvalidOperationException)
		{
			// The settings portal is optional. Keep Avalonia's defaults if it is unavailable.
		}
		return builder;
	}

	private static (string? Kde, string? Gnome) ReadFont(Message message, object? state)
	{
		string? kde = null, gnome = null;
		var reader = message.GetBodyReader();
		var groups = reader.ReadDictionaryStart();
		while (reader.HasNext(groups))
		{
			var group = reader.ReadString();
			var settings = reader.ReadDictionaryOfStringToVariantValue();
			if (group == KdeGeneral && settings.TryGetValue("font", out var font) && font.Type == VariantValueType.String)
				kde = font.GetString();
			if (group == GnomeInterface && settings.TryGetValue("font-name", out var name) && name.Type == VariantValueType.String)
				gnome = name.GetString();
		}
		return (kde, gnome);
	}
}
