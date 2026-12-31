using SkiaSharp;

namespace LibationUiBase.StatusIcons;

/// <summary>
/// The Liberate icon colors for one theme variant. These mirror the brushes both UIs' themes
/// declare, so the generated icons match the surrounding chrome.
/// </summary>
internal readonly struct LiberateIconPalette
{
	public LiberateIconPalette() { }

	public required SKColor IconFill { get; init; }

	/// <summary>The stoplight is dark in both variants, so that a lit lamp stands out. The edge separates it from a dark row.</summary>
	public SKColor Housing { get; } = new(0x23, 0x1F, 0x20);
	public required SKColor HousingEdge { get; init; }

	/// <summary>A lamp that is off. It is painted, so that the color of a selected row does not look like a lit lamp.</summary>
	public SKColor UnlitLamp { get; } = new(0x4A, 0x45, 0x44);
	public SKColor Red { get; } = new(0xF2, 0x5C, 0x54);
	public SKColor Yellow { get; } = new(0xFF, 0xD2, 0x3F);
	public SKColor Green { get; } = new(0x4F, 0xE0, 0x6A);

	public required SKColor Error { get; init; }

	/// <summary>The Audible Plus badge's circle, and the plus drawn on top of it.</summary>
	public required SKColor PlusBadge { get; init; }
	public required SKColor PlusBadgeGlyph { get; init; }

	public SKColor Lamp(StoplightLamp lamp) => lamp switch
	{
		StoplightLamp.Red => Red,
		StoplightLamp.Yellow => Yellow,
		StoplightLamp.Green => Green,
		_ => IconFill
	};

	public static LiberateIconPalette For(bool isDark) => isDark ? Dark : Light;

	private static readonly LiberateIconPalette Light = new()
	{
		IconFill = new SKColor(0x23, 0x1F, 0x20),
		HousingEdge = new SKColor(0x23, 0x1F, 0x20),
		//FireBrick
		Error = new SKColor(0xB2, 0x22, 0x22),
		PlusBadge = new SKColor(0xE8, 0x72, 0x0C),
		PlusBadgeGlyph = SKColors.White
	};

	private static readonly LiberateIconPalette Dark = new()
	{
		IconFill = new SKColor(0xDC, 0xE0, 0xDF),
		HousingEdge = new SKColor(0xDC, 0xE0, 0xDF),
		Error = new SKColor(0x80, 0x27, 0x27),
		//The plus drawn on it is black, so the circle has to stay bright enough to read against.
		PlusBadge = new SKColor(0xF0, 0x91, 0x3C),
		PlusBadgeGlyph = SKColors.Black
	};
}
