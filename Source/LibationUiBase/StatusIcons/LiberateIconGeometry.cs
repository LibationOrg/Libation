namespace LibationUiBase.StatusIcons;

/// <summary>
/// The vector artwork and palette for the Liberate column's icons. These are the single source of
/// truth for both UIs; <see cref="StatusImageGenerator"/> rasterizes them.
/// </summary>
/// <remarks>
/// Path data is SVG path mini-language, and is filled using the even-odd rule so that nested
/// subpaths (the letters on the PDF, the error ring, the series square's border) cut holes.
/// </remarks>
internal static class LiberateIconGeometry
{
	/// <summary>A page with a folded corner, open where <see cref="PdfBand"/> crosses it. Natural size 29 x 32, band included.</summary>
	public const string PdfPage = """
		M5,0 H19.4 L26,6.8 V12 H3 V2 A2,2 0 0 1 5,0 Z
		M5,2 V12 H24 V8.6 H19.5 A2,2 0 0 1 17.5,6.6 V2 Z
		M19.5,3 V6.6 H23 Z
		M3,26 H26 V30 A2,2 0 0 1 24,32 H5 A2,2 0 0 1 3,30 Z
		M5,26 V30 H24 V26 Z
		""";

	/// <summary>The band across the page, with the letters "PDF" cut out of it.</summary>
	public const string PdfBand = """
		M2,12 H27 A2,2 0 0 1 29,14 V24 A2,2 0 0 1 27,26 H2 A2,2 0 0 1 0,24 V14 A2,2 0 0 1 2,12 Z
		M3.6,14.8 H7.6 A2.9,2.9 0 0 1 7.6,20.6 H5.6 V23.2 H3.6 Z M5.6,16.6 V18.8 H7.5 A1.1,1.1 0 0 0 7.5,16.6 Z
		M12,14.8 H14.4 A4.2,4.2 0 0 1 14.4,23.2 H12 Z M14,16.6 V21.4 H14.4 A2.4,2.4 0 0 0 14.4,16.6 Z
		M20.6,14.8 H26 V16.6 H22.6 V18.2 H25.4 V20 H22.6 V23.2 H20.6 Z
		""";

	/// <summary>A download arrow hanging from the page, to mean "PDF not downloaded".</summary>
	public const string PdfDownArrow = """
		M12.5,28 H16.5 A1,1 0 0 1 17.5,29 V36 H21.6 A1.2,1.2 0 0 1 22.45,38.05 L15.35,45.15 A1.2,1.2 0 0 1 13.65,45.15 L6.55,38.05 A1.2,1.2 0 0 1 7.4,36 H11.5 V29 A1,1 0 0 1 12.5,28 Z
		""";

	/// <summary>The gap cut out of the page around <see cref="PdfDownArrow"/>, which keeps the two apart.</summary>
	public const string PdfArrowGap = "M9.3,26 H19.7 V34 H9.3 Z";

	/// <summary>A rounded square containing a minus bar. Natural size 64 x 64.</summary>
	public const string SeriesMinus = """
		M0,2 A 2,2 0 0 1 2,0 H62 A2,2 0 0 1 64,2 V62 A 2,2 0 0 1 62,64 H 2 A 2,2 0 0 1 0,62 V2
		M 2,2 H62 V62 H2 V2
		M11,28 h42 a 1,1 0 0 1 1,1 v6 a 1,1 0 0 1 -1,1 h-42 a 1,1 0 0 1 -1,-1 v-6 a 1,1 0 0 1 1,-1
		""";

	/// <summary>A vertical bar, unioned with <see cref="SeriesMinus"/> to turn the minus into a plus.</summary>
	public const string SeriesPlusBar
		= "M28,53 v-42 a 1,1 0 0 1 1,-1 h6 a 1,1 0 0 1 1,1 v42 a 1,1 0 0 1 -1,1 h-6 a 1,1 0 0 1 -1,-1";

	/// <summary>A "no entry" sign. Natural size 64 x 64.</summary>
	public const string BookError
		= "M32,0 a 32,32 0 0 1 0,64 a 32,32 0 0 1 0,-64 m 0,4 a 28,28 0 0 1 0,56 a 28,28 0 0 1 0,-56 m-21,24 h42 a 1,1 0 0 1 1,1 v6 a 1,1 0 0 1 -1,1 h-42 a 1,1 0 0 1 -1,-1 v-6 a 1,1 0 0 1 1,-1";

	#region Layout, in the same units as the artwork above

	/// <summary>The stoplight's housing, and how wide its edge is.</summary>
	public const float StoplightWidth = 30;
	public const float StoplightHeight = 64;
	public const float StoplightCorner = 8;
	public const float StoplightEdge = 2;

	/// <summary>The lamps are capsules with the same gap to the housing on every side.</summary>
	public const float LampWidth = 20;
	public const float LampHeight = 16;
	public const float LampLeft = 5;
	public const float RedLampTop = 5;
	public const float YellowLampTop = 24;
	public const float GreenLampTop = 43;

	/// <summary>The gap between the stoplight and the PDF glyph.</summary>
	public const float PdfLeftMargin = 4;

	/// <summary>
	/// The Audible Plus badge's diameter, and how far right of the stoplight body's edge its center
	/// sits. The badge's top is flush with the icon's, so it costs no height and the stoplight is
	/// drawn at the same size whether or not a book is a Plus title.
	/// </summary>
	public const float PlusBadgeDiameter = 18;
	public const float PlusBadgeCornerOffset = 6.5f;

	/// <summary>
	/// How wide a rim of nothing is cut out of whatever the badge overlaps. Without it the circle
	/// runs straight into the stoplight and the PDF, and they read as one blobby shape.
	/// </summary>
	public const float PlusBadgeRimWidth = 2.5f;

	/// <summary>
	/// The badge's plus, as a fraction of the badge's diameter, and its bars' thickness as a
	/// fraction of that. The bars are far chunkier than the series plus's because the badge is a
	/// third of the icon's height, and a proportionally scaled plus would disappear in the grid.
	/// </summary>
	public const float PlusBadgeGlyphExtent = 0.55f;
	public const float PlusBadgeGlyphThickness = 0.3f;

	#endregion
}
