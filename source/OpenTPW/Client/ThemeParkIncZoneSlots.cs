namespace OpenTPW;

/// <summary>
/// The Theme Park Inc zone files (docs/PARK-SAVES.md, "Theme Park Inc zone files"): one OpenTPW park save per zone in the player's folder, <c>users\1New Player\&lt;zone&gt;\autosave.json</c>
/// beside the player file, as the original keeps one park file per zone (<c>&lt;user dir&gt;\&lt;zone&gt;\autosave.TPWS</c>). The files are OpenTPW's own park save format until the native
/// <c>.TPWS</c> writer lands (docs/reverse/TPI-CAREER.md §3.4). A Science file from before the zone files, <c>opentpw-tpi-science-world.json</c> in the save folder, is read as the Science zone's.
/// </summary>
// [BIN:TPI-EXE:0x777900 zone folder] the zone folder is the user folder (0x7763E0) + "\" + the viewed zone's name; [BIN:TPI-EXE:0x6A4876 autosave name] the leave saves under 0xB8AB60, L"autosave"
// (static-initialised from 0x9A7D00 at 0x69EDA0); OpenTPW has one save name, so the save's walk over the other zones' files (0x7458D4..0x745BEE) copies nothing and is not ported
internal static class ThemeParkIncZoneSlots
{
	/// <summary>The leave's save name, <c>L"autosave"</c>.</summary>
	public const string SaveName = "autosave";

	/// <summary>The zone file's extension: OpenTPW's park save (JSON) until the native writer.</summary>
	public const string Extension = ".json";

	/// <summary>The Science continuation slot from before the zone files, in the save folder's root.</summary>
	public const string LegacyScienceFileName = "opentpw-tpi-science-world.json";

	/// <summary>The zones with a park file (the original saves arabian, science and water; the lobby wIntro is never saved).</summary>
	public static readonly IReadOnlyList<string> Zones = new[] { "arabian", "science", "water" };

	/// <summary>
	/// Whether the leave and the pause menu write <paramref name="zone"/>'s file. Only Science's until the fresh Water and Arabian build is ported (phase P3 of the zone switching plan): a file
	/// of today's empty Water or Arabian slice would be continued as that zone's park instead of the build the original makes.
	/// </summary>
	// Zone switching plan P1: a constant gate, lifted when the fresh build is ported (P3)
	public static bool WritesZone( string zone ) => zone == "science";

	/// <summary>The zone's file in the player folder <paramref name="playerDirectory"/>.</summary>
	public static string PathIn( string playerDirectory, string zone )
	{
		if ( !Zones.Contains( zone ) )
			throw new ArgumentException( $"'{zone}' is not a Theme Park Inc zone with a park file.", nameof( zone ) );
		return Path.Combine( playerDirectory, zone, SaveName + Extension );
	}

	/// <summary>
	/// Moves a zone file OpenTPW refused (a file that does not parse, or one its save policy refuses) aside, to <c>&lt;name&gt;.refused-&lt;UTC time&gt;.json</c> in the same folder, so the zone's
	/// fresh build and the next leave never write over it. A name already taken gets a counter; nothing is deleted. Returns the new path.
	/// </summary>
	// Lead decision (zone switching plan P1, 2026-11-29): the original builds fresh when its park file does not load, and OpenTPW keeps that; a refused file is kept, not overwritten
	public static string SetAside( string path, DateTimeOffset now )
	{
		var folder = Path.GetDirectoryName( path ) ?? throw new ArgumentException( "The zone file has no folder.", nameof( path ) );
		var stem = $"{Path.GetFileNameWithoutExtension( path )}.refused-{now.UtcDateTime:yyyyMMdd-HHmmss}";
		var target = Path.Combine( folder, stem + Extension );
		for ( var copy = 2; File.Exists( target ); copy++ )
			target = Path.Combine( folder, $"{stem}-{copy}{Extension}" );
		File.Move( path, target, overwrite: false );
		return target;
	}

	/// <summary>
	/// The file a load of <paramref name="zone"/> reads: its zone file when it exists, else (Science only) the slot from before the zone files when that exists, else null.
	/// </summary>
	public static string? ReadPathIn( string playerDirectory, string zone, string? legacySciencePath )
	{
		var path = PathIn( playerDirectory, zone );
		if ( File.Exists( path ) )
			return path;
		return zone == "science" && legacySciencePath != null && File.Exists( legacySciencePath ) ? legacySciencePath : null;
	}
}
