namespace OpenTPW;

internal sealed partial class GameFlow
{
	private string IncLayoutPath(string theme) => SaveFileSystem.GetAbsolutePath($"opentpw-{theme}.tpilayout");
	/// <summary>The Science zone file the pause menu and the leave write (<see cref="ThemeParkIncZoneSlots"/>).</summary>
	internal static string IncScienceSavePath() => ThemeParkIncZonePath( "science" );

	/// <summary><paramref name="zone"/>'s file in the player's folder.</summary>
	internal static string ThemeParkIncZonePath( string zone ) => ThemeParkIncZoneSlots.PathIn( ThemeParkIncPlayerDirectory(), zone );

	/// <summary>The file a load of <paramref name="zone"/> reads (its zone file, or Science's slot from before the zone files), or null when there is none.</summary>
	internal static string? ThemeParkIncZoneReadPath( string zone ) =>
		ThemeParkIncZoneSlots.ReadPathIn( ThemeParkIncPlayerDirectory(), zone, SaveFileSystem.GetAbsolutePath( ThemeParkIncZoneSlots.LegacyScienceFileName ) );

	/// <summary>The pause menu's Save: the player file, then the Science zone file.</summary>
	internal void SaveThemeParkIncScience() => SaveThemeParkIncZone( RequireThemeParkIncScience() );

	/// <summary>
	/// Saves <paramref name="level"/>'s park as the leave's full save does: the player file first, then the park into its zone file (only the zones <see cref="ThemeParkIncZoneSlots.WritesZone"/>
	/// allows).
	/// </summary>
	// [BIN:TPI-EXE:0x745720 park save] the global save is written first (0x777AF0) and the current zone's park file last (0x43EE20 with <zone dir>\<name>.TPWS)
	private void SaveThemeParkIncZone( Level level )
	{
		var zone = level.LevelName;
		if ( !ThemeParkIncZoneSlots.WritesZone( zone ) )
			throw new NotSupportedException( $"The Theme Park Inc {zone} zone has no park file yet." );
		WriteThemeParkIncPlayerFile( level.Park!.Economy, zone );
		var snapshot = level.CaptureResumeSnapshot( null, ZoneTitle( zone ), savedUtc: DateTimeOffset.UtcNow ) with
		{
			TpiHudSpeed = IncHud?.Speed ?? GameSpeed.Normal
		};
		var path = ThemeParkIncZonePath( zone );
		Directory.CreateDirectory( Path.GetDirectoryName( path )! );
		ParkResumeSaveFile.Save( path, snapshot );
	}

	private static string ZoneTitle( string zone ) => char.ToUpperInvariant( zone[0] ) + zone[1..];

	/// <summary>The pause menu's Continue: the running Science park is replaced by its zone file, as Load A Game would load it (nothing is saved).</summary>
	internal void LoadThemeParkIncScience()
	{
		RequireThemeParkIncScience();
		LoadThemeParkIncZoneFile( "science" );
	}

	/// <summary>
	/// Load A Game's load of <paramref name="zone"/>'s file: the park continues as its save holds it, with the player file's career. The candidate is built before the running park (or the
	/// Personnel File) is retired, which a load replaces without the leave's save; a refused file leaves it running.
	/// </summary>
	// Pending user decision (zone switching plan P1): whether this load runs the original's load steps (the post-load step 0x43F900 with the status refresh, the re-route after a load and the
	// advisor scan reset, and Load A Game's pass through screen 9's decision after 0x547C81) or stays a verbatim continuation under its own label. The answer plugs in here; until then this keeps
	// the continuation main has always run.
	private void LoadThemeParkIncZoneFile( string zone )
	{
		var path = ThemeParkIncZoneReadPath( zone ) ?? throw new FileNotFoundException( $"There is no saved Theme Park Inc {zone} park.", ThemeParkIncZonePath( zone ) );
		var file = ReadThemeParkIncZoneFile( path, zone );
		var candidate = PrepareThemeParkIncZoneFile( file, economy => AttachThemeParkIncPlayerCareer( economy, file.Snapshot.Theme ) );
		EnterThemeParkIncZoneFile( candidate, file.Snapshot, replacing: true );
	}

	/// <summary>A zone file read and checked against the zone's catalogue, settings and assets, ready to be built into a park.</summary>
	internal sealed record ThemeParkIncZoneFile( ParkResumeSnapshot Snapshot, BalanceSettings Settings, EconomyObjectCatalog EconomyCatalog );

	/// <summary>
	/// Reads a zone file and checks it as a load does: a Theme Park Inc park of <paramref name="zone"/>, valid against the zone's catalogue, settings and assets. A refusal (a file that does not
	/// parse, or one the save policy refuses) is an <see cref="InvalidDataException"/> or <see cref="NotSupportedException"/>; a file that cannot be read is an I/O error.
	/// </summary>
	private static ThemeParkIncZoneFile ReadThemeParkIncZoneFile( string path, string zone )
	{
		var snapshot = ParkResumeSaveFile.Load( path );
		if ( snapshot.Economy.Edition != GameEdition.ThemeParkInc || snapshot.Theme != zone )
			throw new InvalidDataException( $"The save is not for a Theme Park Inc {ZoneTitle( zone )} park." );
		var settings = BalanceSettings.LoadThemeParkInc( snapshot.Theme );
		var catalog = ObjectCatalog.Load( snapshot.Theme );
		var economyCatalog = EconomyObjectCatalog.Load( snapshot.Theme, easy: false );
		var assets = ParkResumeAssetManifest.Capture( catalog, settings );
		ParkResumeSaveFile.ValidateSnapshot( snapshot, catalog, settings, economyCatalog, assets );
		return new ThemeParkIncZoneFile( snapshot, settings, economyCatalog );
	}

	/// <summary>A zone file's park, built in a scene of its own and not yet entered.</summary>
	internal sealed record ThemeParkIncZoneCandidate( Level Level, ThemeParkIncHud Hud, EntityConstructionScope Scene );

	/// <summary>Builds the park of a checked zone file: its economy is restored, and <paramref name="attachCareer"/> gives it its career.</summary>
	private ThemeParkIncZoneCandidate PrepareThemeParkIncZoneFile( ThemeParkIncZoneFile file, Action<ParkEconomy> attachCareer )
	{
		var (snapshot, settings, economyCatalog) = file;
		var economy = ParkSaveFile.Restore( snapshot.Economy, settings, economyCatalog );
		attachCareer( economy );
		var scene = new EntityConstructionScope();
		try
		{
			var candidate = new Level( snapshot, economy, OnlineFolders ) { ShowDeveloperPanels = false };
			var candidateHud = CreateThemeParkIncHud( candidate, snapshot.TpiHudSpeed!.Value );
			candidate.SimulationTimeScale = candidateHud.TimeScale;
			scene.Detach();
			return new ThemeParkIncZoneCandidate( candidate, candidateHud, scene );
		}
		catch
		{
			scene.Dispose();
			throw;
		}
	}

	/// <summary>Enters a zone file's park: the running park is retired first (without the leave's save) when <paramref name="replacing"/> is set.</summary>
	private void EnterThemeParkIncZoneFile( ThemeParkIncZoneCandidate candidate, ParkResumeSnapshot snapshot, bool replacing )
	{
		using var scene = candidate.Scene;
		if ( replacing )
			TearDownReplacingThemeParkIncPark();
		scene.Activate();
		var level = candidate.Level;
		Level = ViewerLevel = level;
		IncHud = candidate.Hud;
		StartKind = snapshot.StartKind;
		AttachGuestSounds( level );
		try
		{
			GameAudio.EnterPark( snapshot.Theme, snapshot.SoundSeed );
			GameAudio.Events?.Reseed( snapshot.SoundSeed );
			level.ResumeHeldScreams();
		}
		catch ( Exception error ) when ( error is IOException or InvalidDataException or InvalidOperationException or NotSupportedException )
		{
			Log.Warning( $"{ZoneTitle( snapshot.Theme )} park resumed; audio could not start: {error.Message}" );
		}
	}

	private Level RequireThemeParkIncScience() => Level is { IsThemeParkIncSlice: true, LevelName: "science", IsReadOnlyVisit: false, CoopRole: CoopRole.None } level
		? level : throw new NotSupportedException( "Only a solo Theme Park Inc Science park can be continued." );

	/// <summary>Retires the park a load replaces without the leave's save: a load replacing the park discards it (docs/reverse/TPI-CAREER.md §3.4).</summary>
	private void TearDownReplacingThemeParkIncPark() => ReplacingThemeParkIncPark( () => TearDown( applyPendingLanguage: false ) );

	/// <summary>Runs <paramref name="tearDown"/> with <see cref="incReplacingPark"/> held, so the leave's save (<c>SaveThemeParkIncOnLeave</c>) does nothing; released even when it throws.</summary>
	internal void ReplacingThemeParkIncPark( Action tearDown )
	{
		incReplacingPark = true;
		try { tearDown(); }
		finally { incReplacingPark = false; }
	}

	internal void SaveThemeParkIncLayout()
	{
		var level = Level ?? throw new InvalidOperationException("There is no experimental TPI world to checkpoint.");
		var checkpoint = level.CaptureThemeParkIncLayout(DateTimeOffset.UtcNow);
		ThemeParkIncLayoutCheckpoint.Save(IncLayoutPath(level.LevelName), checkpoint);
	}

	internal void LoadThemeParkIncLayout()
	{
		var live = Level ?? throw new InvalidOperationException("There is no experimental TPI world to replace.");
		if (!live.IsThemeParkIncSlice || live.IsReadOnlyVisit)
			throw new NotSupportedException("Only the writable experimental TPI slice can load a layout checkpoint.");
		var checkpoint = ThemeParkIncLayoutCheckpoint.Load(IncLayoutPath(live.LevelName));
		if (checkpoint.Theme != live.LevelName)
			throw new InvalidDataException("The layout checkpoint belongs to another theme.");
		// Catalog, manifest and terrain checks occur during candidate construction, before the old world is retired.
		// [EXT:online-coop-snapshot-join] the player goes elsewhere: a join's build holds the one construction scene
		LeaveJoinBuild();
		using var scene = new EntityConstructionScope();
		var candidate = new Level(checkpoint, OnlineFolders) { ShowDeveloperPanels = false };
		var candidateHud = CreateThemeParkIncHud(candidate);
		scene.Detach();
		TearDownReplacingThemeParkIncPark();
		scene.Activate();
		Level = candidate;
		ViewerLevel = candidate;
		IncHud = candidateHud;
		StartKind = ParkStartKind.FullSimulation;
		try { GameAudio.EnterPark(checkpoint.Theme, candidate.Seed.SoundStream); }
		catch (Exception error) when (error is IOException or InvalidDataException or InvalidOperationException or NotSupportedException)
		{
			Log.Warning($"Layout loaded as a new experimental session; audio could not start: {error.Message}");
		}
		// The HUD that asked is retired: the new world's HUD tells the player.
		candidateHud.PostMessage("Layout loaded as a new experimental session.");
	}
}
