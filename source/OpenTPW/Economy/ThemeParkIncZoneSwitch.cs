namespace OpenTPW;

/// <summary>Where a zone's world came from at the screen-9 decision of <c>0x6A3150</c>.</summary>
public enum ThemeParkIncZoneSource
{
	/// <summary>The zone's park file (<c>0x746660</c>, step a).</summary>
	ParkFile,
	/// <summary>The prebuilt Science park (<c>0x7468B0</c>, step b).</summary>
	Prebuilt,
	/// <summary>The fresh build (<c>0x6A3E42</c>, step c): no park file and no prebuilt loaded.</summary>
	Fresh,
}

/// <summary>
/// What the screen-9 decision did, in the original's order: the park file's load (a), the new career's clear and the prebuilt's load (b), and whether the fresh-build flag was still set at
/// <c>0x6A3E36</c> (c).
/// </summary>
/// <param name="ParkFileTried">Step a ran: the mode is neither 1 (online) nor 3 (coaster editor).</param>
/// <param name="ParkFileLoaded">Step a's load succeeded (<c>0xB8C030</c> set), which cleared the fresh-build flag.</param>
/// <param name="OnlineParkLoad">Mode 1's online park load ran instead of step a (gated in OpenTPW).</param>
/// <param name="NewCareerCleared">Step b found a new career and cleared it (<c>0x74FBE0</c>), in every zone.</param>
/// <param name="PrebuiltTried">Step b tried the prebuilt park: a new career, zone 1 and a mode other than 3.</param>
/// <param name="PrebuiltLoaded">The prebuilt park loaded (<c>0x7468B0</c> returned 1), which cleared the fresh-build flag.</param>
/// <param name="Mode2Broadcasts">Mode 2's two broadcasts (messages 0xA and 0) after the prebuilt step (gated in OpenTPW).</param>
/// <param name="Fresh">The fresh-build flag was still set at <c>0x6A3E36</c>: the fresh build runs.</param>
public readonly record struct ThemeParkIncZoneBuild( bool ParkFileTried, bool ParkFileLoaded, bool OnlineParkLoad, bool NewCareerCleared, bool PrebuiltTried, bool PrebuiltLoaded,
	bool Mode2Broadcasts, bool Fresh )
{
	/// <summary>
	/// The world the zone is entered with. A prebuilt park that loaded after a park file is the later load, so it is the source; the original loads the two into one world, and which of the park
	/// file's parts survive the prebuilt's load is not read, so OpenTPW builds the prebuilt park alone in that case.
	/// </summary>
	public ThemeParkIncZoneSource Source => PrebuiltLoaded ? ThemeParkIncZoneSource.Prebuilt : ParkFileLoaded ? ThemeParkIncZoneSource.ParkFile : ThemeParkIncZoneSource.Fresh;
}

/// <summary>
/// Theme Park Inc's zone switch (docs/THEME-PARK-INC.md, "Zone switching"): the request <c>0x6A26B0</c> with the target <c>0xB8BA64</c> and the state word <c>0xB8C040</c>, the in-park frame's
/// tail that leaves the park for screen 11 (<c>0x6A4FD0</c>), the leave's save conditions (<c>0x6A47B0</c>), and the screen-9 decision of what a zone's world is built from (<c>0x6A3150</c>).
/// The game flow performs the switch: the leave's save and tear-down, the zone change, and the build or load.
/// </summary>
public sealed class ThemeParkIncZoneSwitch
{
	/// <summary>The state word's idle value (screen 9 stores 0 at <c>0x6A37BF</c>).</summary>
	public const int StateIdle = 0;
	/// <summary>State 3: leave the park without a zone change.</summary>
	public const int StateLeave = 3;
	/// <summary>State 4: a zone change, set by <c>0x6A26B0</c>.</summary>
	public const int StateChangeWorld = 4;
	/// <summary>State 5: a zone change into the coaster editor, set by <c>0x6A2730</c> (gated in OpenTPW).</summary>
	public const int StateCoasterEditor = 5;

	/// <summary>The game mode word <c>0xC65B80</c> of a normal game (0x6A49BF sets it to 0 for a zone change). OpenTPW runs no other mode.</summary>
	public const int ModeNormal = 0;
	/// <summary>Mode 1: online.</summary>
	public const int ModeOnline = 1;
	/// <summary>Mode 2: the mode whose new career broadcasts messages 0xA and 0 at the build.</summary>
	public const int ModeTwo = 2;
	/// <summary>Mode 3: the coaster editor.</summary>
	public const int ModeCoasterEditor = 3;

	/// <summary>The zone index of the Science world, the only one with a prebuilt park.</summary>
	public const int Science = 1;
	/// <summary>The zone index of the lobby (<c>wIntro</c>).</summary>
	public const int Lobby = 3;

	/// <summary>The state word <c>0xB8C040</c>.</summary>
	public int State { get; private set; }

	/// <summary>The zone a change goes to, <c>0xB8BA64</c>.</summary>
	public int Target { get; private set; }

	/// <summary>Whether the loading message box (UITEXT 0x1F0) is up: opened by a request, closed when the state returns to 0.</summary>
	public bool LoadingBoxOpen { get; private set; }

	/// <summary>
	/// A zone change: nothing when <paramref name="force"/> is clear and <paramref name="zone"/> is already the viewed zone, else the target and state 4, with the loading box. Nothing is saved or
	/// torn down yet. True when the request was taken.
	/// </summary>
	// [BIN:TPI-EXE:0x6A26B0 change world] 0x6A26BB: force (the second argument's low byte) set skips the test; 0x6A26C2..0x6A26C9: 0x42A340() (the viewed zone, 0xA06558 +0x14) equal to the zone
	// returns at 0x6A2709; else 0x6A26E0 0xB8BA64 = zone, 0x6A26E6 0xB8C040 = 4, and 0x8934A0 loads string 0x1F0 into 0xA4E56C, which 0x53EE30 shows (0x6A2704)
	public bool Request( int zone, bool force, int viewedZone )
	{
		if ( !force && viewedZone == zone )
			return false;
		Target = zone;
		State = StateChangeWorld;
		LoadingBoxOpen = true;
		return true;
	}

	/// <summary>Sets the state word; 0 closes the loading box, any other value opens it.</summary>
	// [BIN:TPI-EXE:0x6A2620 set world state] 0x6A2626 0xB8C040 = state; 0 jumps to 0x53EDB0 (the box closed, 0x6A265C), any other value shows string 0x1F0 through 0x53EE30
	public void SetState( int state )
	{
		State = state;
		LoadingBoxOpen = state != StateIdle;
	}

	/// <summary>Whether the in-park frame's tail leaves the park for screen 11 (the leave) in <paramref name="state"/>.</summary>
	// [BIN:TPI-EXE:0x6A5759 frame tail] 0x6A5763 state 3 jumps to 0x6A5785 (screen 11 from 0xB8BC5C); 0x6A5768 below 3 and 0x6A576D above 5 skip to 0x6A579E; 4 and 5 call 0xA49038->0x4F7EC0 and
	// set screen 11 (0x6A577E); both store 0xB8B91C = 11 (esi, 0x6A5791)
	public static bool LeavesPark( int state ) => state is StateLeave or StateChangeWorld or StateCoasterEditor;

	/// <summary>Whether the leave (screen 11) saves the park: not online, not in the coaster editor, not a lost park, and not with the lobby's one-shot set.</summary>
	// [BIN:TPI-EXE:0x6A47B0 leave park] 0x6A4811 mode 1 jumps past the save to 0x6A4885; 0x6A4844 mode 3 does too; 0x6A4851 the world state +0x1EAB78 equal to 4 (lost) does too; the log 0x9D8934 at
	// 0x6A4860, then 0x6A486D the lobby panel's one-shot (0xA65008 ->0x56AB10, byte +0x22) set skips it (0x6A4874); else 0x6A4880 0xBFAE08->0x744E10(0xB8AB60, L"autosave")
	public static bool SavesOnLeave( int mode, bool lost, bool lobbyOneShot ) => mode != ModeOnline && mode != ModeCoasterEditor && !lost && !lobbyOneShot;

	/// <summary>
	/// Screen 11's zone change after the tear-down: the target, which <c>0x42A360</c> makes the viewed zone (the career's <c>ChangeTheme 0x74F330</c>), and screen 9 next. Only state 4 changes the
	/// zone this way; the state stays until screen 9 stores 0 (<see cref="Built"/>).
	/// </summary>
	// [BIN:TPI-EXE:0x6A498C zone change] state 4: 0x6A49C6 0xC65B80->0x6A5FF0(0) (the normal mode), 0x6A49D6 0x42A360(0xB8BA64), 0x6A49E8 screen 9 (0xB8BC54 into 0xB8AC34, 0xB8B91C = 9); a target of 3
	// (0x6A49E6, the lobby) first flushes the user (0x777120), selects user 4 and sets 0xB8C02C (0x6A4A05..0x6A4A44), which OpenTPW does not port (the lobby is a later package)
	public int ChangeZone()
	{
		if ( State != StateChangeWorld )
			throw new InvalidOperationException( $"Only state {StateChangeWorld} changes the zone (the state is {State})." );
		return Target;
	}

	/// <summary>Screen 9 has built the world: the state is 0 again and the loading box closes.</summary>
	// [BIN:TPI-EXE:0x6A37BF world built] screen 9 stores edi (0, 0x6A3174) into 0xB8C040 and closes the box (0x53EDB0, 0x6A37C5) once the level and terrain loaded
	public void Built() => SetState( StateIdle );

	/// <summary>
	/// Screen 9's decision of what the zone's world is built from (<c>0x6A3A7C</c>..<c>0x6A3E3C</c>), in the original's order. <paramref name="loadParkFile"/> loads the zone's park file and
	/// says whether it loaded; <paramref name="loadPrebuilt"/> loads the prebuilt Science park and says whether it loaded; <paramref name="clearNewCareer"/> clears the career's new-career flag.
	/// </summary>
	// [BIN:TPI-EXE:0x6A380A fresh flag] the flag [esp+0x17] is set to 1 after the level load; [BIN:TPI-EXE:0x6A3A7C park file skip] 0xA08688 (written only 0, 0x435017) not 0 would skip step a: it is
	// always 0 offline
	public static ThemeParkIncZoneBuild Decide( int mode, int zone, bool newCareer, Func<bool> loadParkFile, Func<bool> loadPrebuilt, Action clearNewCareer )
	{
		ArgumentNullException.ThrowIfNull( loadParkFile );
		ArgumentNullException.ThrowIfNull( loadPrebuilt );
		ArgumentNullException.ThrowIfNull( clearNewCareer );
		var fresh = true;
		bool parkFileTried = false, parkFileLoaded = false, online = false;
		// [BIN:TPI-EXE:0x6A3AB4 step a] mode 1 runs the online load (0x5F5970/0x5F6DE0, 0x43F370 at 0x6A3B7D) and jumps to 0x6A3BDF with the flag still set; 0x6A3BBB mode 3 skips to 0x6A3BDC;
		// else 0x6A3BC9 0xBFAE08->0x746660 (<user>\<zone>\<career +0x14D8> with .TPWS or .TPWI) and 0x6A3BCE..0x6A3BD7: 0xB8C030 (set by the load's 0x43F945) not 0 clears the flag
		if ( mode == ModeOnline )
			online = true;
		else if ( mode != ModeCoasterEditor )
		{
			parkFileTried = true;
			parkFileLoaded = loadParkFile();
			if ( parkFileLoaded )
				fresh = false;
		}
		bool cleared = false, prebuiltTried = false, prebuiltLoaded = false, broadcasts = false;
		// [BIN:TPI-EXE:0x6A3C0A step b] mode 1 jumps to 0x6A3E36; 0x6A3C5B 0x74FBC0 (the career's +0x50) clear jumps to 0x6A3E36 too; else 0x6A3CAC 0x74FBE0 clears +0x50 whatever the zone,
		// 0x6A3CB6..0x6A3CBE: 0x42A340() not 1 skips to 0x6A3D12; 0x6A3CEB mode 3 skips too; else 0x6A3CF9 0x7468B0 (PreBuilt\prebuilt.TPWS, then 0x64B940) and 0x6A3CFE: a result of 1
		// stores it into 0xB8C004 and 0xB8C02C and clears the flag (0x6A3D03..0x6A3D0D)
		if ( mode != ModeOnline && newCareer )
		{
			clearNewCareer();
			cleared = true;
			if ( zone == Science && mode != ModeCoasterEditor )
			{
				prebuiltTried = true;
				prebuiltLoaded = loadPrebuilt();
				if ( prebuiltLoaded )
					fresh = false;
			}
			// [BIN:TPI-EXE:0x6A3D3D mode 2 broadcasts] mode 2 broadcasts message 0xA, then message 0 (0x435AF0, 0x436DD0 at 0x6A3DB4 and 0x6A3E2A)
			broadcasts = mode == ModeTwo;
		}
		// [BIN:TPI-EXE:0x6A3E36 step c] the flag still set runs the fresh build at 0x6A3E42 (0x656FC0, 0x647BF0, 0x6476F0, 0x673230(0, 0) twice, 0xB13704 = 0, Scape.omp through 0x6A6110)
		return new ThemeParkIncZoneBuild( parkFileTried, parkFileLoaded, online, cleared, prebuiltTried, prebuiltLoaded, broadcasts, fresh );
	}
}
