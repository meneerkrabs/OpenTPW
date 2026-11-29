using OpenTPW.FrontEnd;

namespace OpenTPW;

/// <summary>
/// Theme Park Inc's zone switching in the game flow (docs/THEME-PARK-INC.md, "Zone switching"): a zone change the park asks for (<see cref="ThemeParkIncCutscene.ZoneSwitchRequests"/>) leaves the
/// park with its save and tear-down, makes the target the zone, and builds the target's world from what screen 9's decision chose (<see cref="ThemeParkIncZoneSwitch.Decide"/>): the zone's file,
/// the prebuilt Science park or the fresh build. Enter Game builds the chosen zone the same way, and Load A Game goes to the player file's zone.
/// </summary>
internal sealed partial class GameFlow
{
	private ThemeParkIncZoneSwitch? incZoneSwitch;

	/// <summary>The request and state of the zone change (<c>0x6A26B0</c>, <c>0xB8C040</c>).</summary>
	internal ThemeParkIncZoneSwitch IncZoneSwitch => incZoneSwitch ??= new ThemeParkIncZoneSwitch();

	/// <summary>The zone index of <paramref name="zone"/> in the name table (arabian 0, science 1, water 2, wIntro 3), or -1.</summary>
	internal static int ThemeParkIncZoneIndex( string zone ) => ThemeParkIncCareer.ZoneNames.ToList().IndexOf( zone );

	/// <summary>
	/// The in-park frame's tail (<c>0x6A4FD0</c>): the zone changes the update asked for are requested, and a state that leaves the park queues the switch, which the next frame performs before
	/// the park runs again. Not in the browser, a co-op session or a visit, where the park has no zone files (the request is noted and dropped).
	/// </summary>
	private void TakeThemeParkIncZoneSwitches( Level level )
	{
		if ( level.Park?.Economy is not { TpiCutscene: { } cutscene, TpiCareer: { } career } || cutscene.ZoneSwitchRequests.Count == 0 )
			return;
		var requests = cutscene.ZoneSwitchRequests.ToArray();
		cutscene.ZoneSwitchRequests.Clear();
		// zone switching plan P1: the browser has no Theme Park Inc continuation yet, and a co-op or visited park is not the player's own world
		if ( OperatingSystem.IsBrowser() || level.IsReadOnlyVisit || level.CoopRole != CoopRole.None || !ReferenceEquals( Level, level ) )
		{
			Log.Trace( $"Theme Park Inc zone change to {string.Join( ", ", requests )} is not performed here: zone switching runs in a solo desktop park only." );
			return;
		}
		var viewed = ThemeParkIncZoneIndex( level.LevelName );
		foreach ( var zone in requests )
			IncZoneSwitch.Request( zone, force: false, viewed );
		if ( !ThemeParkIncZoneSwitch.LeavesPark( IncZoneSwitch.State ) )
			return;
		var target = IncZoneSwitch.ChangeZone();
		if ( target < 0 || target >= ThemeParkIncZoneSlots.Zones.Count )
		{
			// the lobby (3) and its user flush are not ported: the 3D lobby is its own package
			Log.Trace( $"Theme Park Inc zone change to {target} is not performed: only the three park zones are built." );
			IncZoneSwitch.Built();
			return;
		}
		var name = ThemeParkIncCareer.ZoneNames[target];
		Log.Trace( $"Theme Park Inc zone change: {level.LevelName} to {name}." );
		QueueLevel( name, () => SwitchThemeParkIncZone( name, career ) );
	}

	/// <summary>Performs a queued zone change: the leave (its save and tear-down) and the target's build, with the career the departing park had (the original's career is one global).</summary>
	private void SwitchThemeParkIncZone( string zone, ThemeParkIncCareer career )
	{
		try
		{
			BuildThemeParkIncZone( zone, career );
		}
		finally
		{
			IncZoneSwitch.Built();
		}
	}

	/// <summary>Enter Game: the zone's park is built with the player's career (the player file's, or a new one), as a zone change builds it.</summary>
	// [BIN:TPI-EXE:0x56AB40 enter game] the panel selects the player, which loads the player's global save, and changes to the zone (0x56AC03: 0x6A26B0(zone, 1))
	private void EnterThemeParkIncZone( string zone )
	{
		var frontEnd = IncFrontEnd;
		ThemeParkIncCareer? career;
		try { career = LoadThemeParkIncPlayerCareer( zone ); }
		catch ( Exception error ) when ( error is IOException or InvalidDataException or UnauthorizedAccessException or NotSupportedException )
		{
			if ( frontEnd == null )
				throw;
			frontEnd.ShowLoadFailure( error.Message );
			return;
		}
		BuildThemeParkIncZone( zone, career ?? NewThemeParkIncCareer( zone ) );
	}

	/// <summary>
	/// The command line's Theme Park Inc zone (<c>--load-original-level</c>): built as Enter Game builds it, with a new career (the command line does not read the player file).
	/// </summary>
	internal Level StartThemeParkIncLevel( string zone )
	{
		BuildThemeParkIncZone( zone, NewThemeParkIncCareer( zone ) );
		return Level ?? throw new InvalidOperationException( $"The Theme Park Inc {zone} zone was not built." );
	}

	/// <summary>A new player's career (the career constructor <c>0x74B490</c>, its reset setting the new-career flag).</summary>
	private static ThemeParkIncCareer NewThemeParkIncCareer( string zone ) =>
		new( ParkEconomy.GameCareerFiles.Instance, BalanceSettings.LoadThemeParkInc( zone ).ThemeParkIncFiringLineLimit );

	/// <summary>
	/// The leave and screen 9 for <paramref name="zone"/>: the running park is saved and torn down (nothing from the Personnel File), then the decision chooses the world: the zone's file when it
	/// loads (the park continues as saved, with <paramref name="career"/>), the prebuilt Science park for a new career, or the fresh build (today's level without the prebuilt park). The
	/// career's new-career flag is cleared at every build in between. The level becomes the zone (<c>0x42A360</c>, the career's <c>ChangeTheme 0x74F330</c>) as it is built.
	/// </summary>
	private void BuildThemeParkIncZone( string zone, ThemeParkIncCareer career )
	{
		var index = ThemeParkIncZoneIndex( zone );
		if ( index < 0 || index >= ThemeParkIncZoneSlots.Zones.Count )
			throw new ArgumentException( $"'{zone}' is not a Theme Park Inc park zone.", nameof( zone ) );
		// screen 11 (0x6A47B0): the leave's save (SaveThemeParkIncOnLeave, inside the tear-down), then the tear-down
		TearDown();
		// [EXT:extensions-apply-at-load] extension choices made in the park just left apply to the zone this builds, as StartLevel applies them
		ApplyPendingExtensions();
		ThemeParkIncZoneCandidate? candidate = null;
		ParkResumeSnapshot? snapshot = null;
		string? refusal = null;
		// OpenTPW runs only the normal mode 0 (0x6A49BF sets it for a zone change): online, mode 2 and the coaster editor are not ported
		var build = ThemeParkIncZoneSwitch.Decide( ThemeParkIncZoneSwitch.ModeNormal, index, career.NewCareer,
			loadParkFile: () => (candidate = TryPrepareThemeParkIncZoneFile( zone, career, out snapshot, out refusal )) != null,
			loadPrebuilt: OriginalPark.HasThemeParkIncPrebuilt,
			clearNewCareer: career.ClearNewCareer );
		Log.Trace( $"Theme Park Inc {zone} world: {build.Source} (park file {(build.ParkFileLoaded ? "loaded" : "not loaded")}, new career {(build.NewCareerCleared ? "cleared" : "no")})." );
		if ( build.Source == ThemeParkIncZoneSource.ParkFile )
		{
			EnterThemeParkIncZoneFile( candidate!, snapshot!, replacing: false );
			return;
		}
		if ( candidate != null )
			DiscardThemeParkIncZoneCandidate( candidate );
		using ( ParkEconomy.EnterThemeParkIncCareer( career ) )
		using ( Level.EnterThemeParkIncBuild( prebuilt: build.Source == ThemeParkIncZoneSource.Prebuilt ) )
			StartLevel( zone, original: true, developerPanels: false );
		// the refused file was moved aside before the build: the player is told, as for any refused save
		if ( refusal != null )
			IncHud?.ShowZoneFileRefused( refusal );
	}

	/// <summary>
	/// Step a of the decision: the zone's file built into a park with <paramref name="career"/>, or null when there is none or its load fails (the original goes on to the fresh build then).
	/// A file that cannot be read is passed over, as the original passes over a park file that does not load. A file OpenTPW refuses (it does not parse, or its save policy refuses it) is moved
	/// aside first (<see cref="ThemeParkIncZoneSlots.SetAside"/>), so neither the fresh build nor the next leave writes over it; <paramref name="refusal"/> then tells the player.
	/// </summary>
	internal ThemeParkIncZoneCandidate? TryPrepareThemeParkIncZoneFile( string zone, ThemeParkIncCareer career, out ParkResumeSnapshot? snapshot, out string? refusal )
	{
		snapshot = null;
		refusal = null;
		if ( OperatingSystem.IsBrowser() || SaveFileSystem == null || ThemeParkIncZoneReadPath( zone ) is not { } path )
			return null;
		try
		{
			var read = ReadThemeParkIncZoneFile( path, zone );
			// Pending user decision (zone switching plan P1): this load keeps the continuation main runs for Load A Game; whether it runs the original's load steps plugs in here too
			var candidate = PrepareThemeParkIncZoneFile( read, economy => economy.AttachThemeParkIncCareer( career ) );
			snapshot = read;
			return candidate;
		}
		catch ( Exception error ) when ( error is IOException or UnauthorizedAccessException )
		{
			Log.Warning( $"The Theme Park Inc {zone} park file could not be read, so the zone is built without it: {error.Message}" );
			return null;
		}
		catch ( Exception error ) when ( error is InvalidDataException or ArgumentException or InvalidOperationException or NotSupportedException )
		{
			refusal = RefuseThemeParkIncZoneFile( zone, path, error.Message, DateTimeOffset.UtcNow );
			return null;
		}
	}

	/// <summary>Moves a refused zone file aside and returns the message the player is shown; the zone is then built without it.</summary>
	internal static string RefuseThemeParkIncZoneFile( string zone, string path, string reason, DateTimeOffset now )
	{
		string kept;
		try
		{
			kept = $"It was kept as {Path.GetFileName( ThemeParkIncZoneSlots.SetAside( path, now ) )}.";
		}
		catch ( Exception error ) when ( error is IOException or UnauthorizedAccessException )
		{
			Log.Warning( $"The refused Theme Park Inc {zone} park file could not be moved aside: {error.Message}" );
			kept = $"It could not be moved aside ({error.Message}), so the next leave will write over it.";
		}
		var message = $"The saved {ZoneTitle( zone )} park could not be continued: {reason} {kept} The zone starts without it.";
		Log.Warning( message );
		return message;
	}

	/// <summary>Drops a zone file's park that the decision did not use (the prebuilt park loaded after it).</summary>
	private static void DiscardThemeParkIncZoneCandidate( ThemeParkIncZoneCandidate candidate )
	{
		try { candidate.Level.Dispose(); }
		finally { candidate.Scene.Dispose(); }
	}

	/// <summary>
	/// The zone Load A Game goes to: the player file's zone (its header's theme), or null when there is no player file or it names no park zone.
	/// </summary>
	// [BIN:TPI-EXE:0x547C3C load a game] the front end's load reads the chosen global save (0x74D110) and changes to the career's current zone, 0x547C78..0x547C81: 0x6A26B0(career +0x4C ->+0x64, 1);
	// [BIN:TPI-EXE:0x74D443 load zone] in the lobby (0x42A340() == 3) the header's theme word ([esp+0x20], the file's first dword) other than -1 and 3 becomes the zone (0x42A360 at 0x74D465), whose
	// record ChangeTheme makes the current one; a theme of -1 or 3 leaves the lobby's record current, so the game returns to the lobby, which is not ported
	internal static string? ThemeParkIncLoadGameZone()
	{
		if ( SaveFileSystem == null )
			return null;
		var path = ThemeParkIncPlayerFilePath();
		if ( !File.Exists( path ) || new FileInfo( path ).Length > MaxThemeParkIncPlayerFileBytes )
			return null;
		return LoadGameZone( ThemeParkIncGlobalSave.Read( File.ReadAllBytes( path ) ) );
	}

	/// <summary>The park zone a global save's header names, or null (the lobby, -1, or a theme outside the name table).</summary>
	internal static string? LoadGameZone( ThemeParkIncGlobalSave save ) =>
		save.Theme >= 0 && save.Theme < ThemeParkIncZoneSlots.Zones.Count ? ThemeParkIncCareer.ZoneNames[save.Theme] : null;

	/// <summary>Whether the Personnel File offers Load A Game: on the desktop, with a player file whose zone has a file to load.</summary>
	internal static bool ThemeParkIncLoadGameAvailable()
	{
		if ( OperatingSystem.IsBrowser() )
			return false;
		try
		{
			return ThemeParkIncLoadGameZone() is { } zone && ThemeParkIncZoneReadPath( zone ) != null;
		}
		catch ( Exception error ) when ( error is IOException or InvalidDataException or UnauthorizedAccessException )
		{
			Log.Warning( $"Load A Game is not offered: the Theme Park Inc player file could not be read ({error.Message})." );
			return false;
		}
	}

	/// <summary>Load A Game: the player file's zone is loaded from its file, once the zone's files are there.</summary>
	// [EXT:tpi-front-end-phase1] Load A Game loads the one player's save instead of opening the original save picker (0x548570)
	private void QueueThemeParkIncLoadGame()
	{
		var frontEnd = IncFrontEnd;
		if ( frontEnd == null )
			return;
		string zone;
		try
		{
			zone = ThemeParkIncLoadGameZone() ?? throw new InvalidDataException( "The Theme Park Inc player file names no park zone to load." );
		}
		catch ( Exception error ) when ( error is IOException or InvalidDataException or UnauthorizedAccessException )
		{
			frontEnd.ShowLoadFailure( error.Message );
			return;
		}
		QueueLevel( zone, () =>
		{
			if ( !ReferenceEquals( IncFrontEnd, frontEnd ) )
				return;
			try { LoadThemeParkIncZoneFile( zone ); }
			catch ( Exception error ) when ( error is IOException or InvalidDataException or UnauthorizedAccessException
				or ArgumentException or InvalidOperationException or NotSupportedException )
			{
				if ( ReferenceEquals( IncFrontEnd, frontEnd ) )
					frontEnd.ShowLoadFailure( error.Message );
				else
					throw;
			}
		} );
	}
}
