using System.Buffers.Binary;

namespace OpenTPW;

/// <summary>What the native park writer takes from outside the economy (the level's live state; a headless economy has none and carries the file's).</summary>
/// <param name="Headless">An economy without a level (the continuation oracle's economy-only park): the families a level restores (the special rides by their objects, the arrival block,
/// the visitors to date, the current obstacle) are carried from the template, and an economy holding special-ride records is refused, as it could not have loaded them.</param>
/// <param name="BankCount">A staff role's loaded sprite bank count (the level's), for the candidates' sprite bytes; null in a headless economy (<see cref="ThemeParkIncNativePool.SpriteByteOf"/>).</param>
/// <param name="VisitorsToDate">The guest simulation's count of visitors (<c>mNumberOfVisitorsToDate</c>); null keeps the template's.</param>
/// <param name="CurrentObstacle">The level's current obstacle thing (<c>mCurrentObstacle</c>); null keeps the template's.</param>
public sealed record ThemeParkIncNativeExportOptions( bool Headless = false, Func<ThemeParkIncStaffRole, int>? BankCount = null, uint? VisitorsToDate = null, ushort? CurrentObstacle = null );

/// <summary>
/// Theme Park Inc's native park file as phase N2 reads it into a live park and writes it back (docs/reverse/TPI-PARK-WRITER.md, "N2"): the world scalars and the families the economy keeps.
/// <list type="bullet">
/// <item>the World variables <c>mGameTick</c>, <c>mRandomSeed</c>, <c>mParkClosed</c> and <c>mWorldState</c>, and the calendar the turn implies;</item>
/// <item>the bank (<c>KNAB</c>), the staff hiring pool (<c>0x6308A0</c>), the mission controller (<c>OBJH</c>), the cutscene thing (<c>CUTS</c>) and the mechanic HQ's cursor (<c>QHEM</c>);</item>
/// <item>the thing pool from the thing list, with the original's free-list rebuild (<see cref="ThemeParkIncNativeLoadSemantics.RestorePool"/>).</item>
/// </list>
/// A level adds what it owns from the same file through the import it already runs for a Theme Park Inc park file: the objects with their thing ids, the object list, the special rides, the
/// research and the current obstacle. Everything else is carried: the writer copies the template's bytes (the file that was loaded). A park whose things differ from the template's is refused,
/// as its new things have no writer yet (objects N4, staff N6, guests N7).
/// </summary>
public static class ThemeParkIncNativePark
{
	/// <summary>The models of persons: their records need the person serializer (phases N6 and N7), so a park holding one is not loaded natively yet.</summary>
	private static readonly HashSet<ThemeParkIncThingModel> PersonModels = new()
	{
		ThemeParkIncThingModel.Guest, ThemeParkIncThingModel.Mechanic, ThemeParkIncThingModel.Handyman, ThemeParkIncThingModel.Entertainer, ThemeParkIncThingModel.Guard,
		ThemeParkIncThingModel.Researcher, ThemeParkIncThingModel.Gardener
	};

	/// <summary>The calendar's rate (<c>mFunnySecsPerRealSec</c>) and the constructor's start (<c>mFunnyTimeStart</c>, 2000-01-01 as 100 ns since 1601), which nothing else writes.</summary>
	// [BIN:TPI-EXE:0x607E90 calendar constructor] +0 = 0x7D9140(2000, 1, 1, 0, 0, 0, 0) (2000-01-01), +8 (mSessionStart) = the local time of GetLocalTime (0x607ED7), +0x10 month = 0, +0x14 day = -1,
	// +0x18 year = 0, +0x1C = 0x3A98 (15000); within the calendar's code (0x607D00..0x608E00) only the constructor writes +0 and +8, and the step 0x6083D0 computes the date from world +0x1EAB40 x +0x1C / 4
	// seconds after +0, so the date is the turn's
	public const int CalendarRate = 15000;
	public static long CalendarStart => (ParkCalendar.Epoch - new DateTime( 1601, 1, 1 )).Ticks;

	/// <summary>The things of a payload's World in the file's order (the used list from its head).</summary>
	public static IReadOnlyList<(int Id, ThemeParkIncThingModel Model)> ThingOrder( ThemeParkIncSaveWorldData world ) =>
		world.Things.Select( thing => ((int)thing.Id, thing.Model) ).ToList();

	/// <summary>
	/// Reads a native park file's economy families into <paramref name="economy"/>, a Theme Park Inc economy that has not run (built as <see cref="ParkEconomyRuntime.ForThemeParkIncLevel"/>
	/// builds it). Returns the evidence lines. Refused, before anything changes, when the file holds a person (the person serializer is phase N6/N7), a world state other than 0, a gate word
	/// other than 0 or 1, or a calendar that is not the turn's (or the constructor's at turn 0).
	/// </summary>
	/// <param name="steps">The load path's steps other ports own (<see cref="IThemeParkIncNativeLoadSteps"/>); null runs none.</param>
	public static IReadOnlyList<string> Import( ParkEconomy economy, ThemeParkIncSavePayload file, IThemeParkIncNativeLoadSteps? steps = null )
	{
		ArgumentNullException.ThrowIfNull( economy );
		ArgumentNullException.ThrowIfNull( file );
		if ( !economy.Rules.ThemeParkInc || economy.TpiStaff is not { } staff )
			throw new InvalidOperationException( "A native Theme Park Inc park file loads into a Theme Park Inc economy with its staff." );
		var world = file.World;
		var variables = world.Variables;
		var evidence = new List<string>();
		if ( world.Things.FirstOrDefault( thing => PersonModels.Contains( thing.Model ) ) is { Model: var person, Id: var personId } && personId != 0 )
			throw new InvalidDataException( $"The park file holds thing {personId} of model {person}; persons load natively from phase N6 (staff) and N7 (guests) on." );
		if ( variables.WorldState != 0 )
			throw new InvalidDataException( $"The park file's world state is {variables.WorldState}; only a running park (0) loads natively in phase N2." );
		if ( variables.ParkClosed > 1 )
			throw new InvalidDataException( $"The park file's mParkClosed word is {variables.ParkClosed}, not 0 or 1." );
		var pendingDay = CheckCalendar( world.Calendar, variables.GameTick );
		var bank = BankOf( world );
		var pool = ThemeParkIncNativePool.Load( world.StaffPool );
		var objh = SmallTail( world, variables, ThemeParkIncThingModel.Objh, 6 );
		var cuts = SmallTail( world, variables, ThemeParkIncThingModel.Cuts, 2 );
		var mechanicHq = SmallTail( world, variables, ThemeParkIncThingModel.MechanicHq, 2, variables.MechanicHq );
		var missionState = objh is { } controller ? new ThemeParkIncMissionControllerSnapshot( BinaryPrimitives.ReadUInt32LittleEndian( controller.AsSpan( 2 ) ),
			BinaryPrimitives.ReadUInt16LittleEndian( controller ) ) : null;
		if ( missionState != null && !ThemeParkIncMissionController.IsValid( missionState ) )
			throw new InvalidDataException( $"The park file's mission controller state is {missionState.State}, which the controller does not have." );

		// [BIN:TPI-EXE:0x43F6BF payload load] the load path 0x43F370 tears the old world down and resets its systems (0x648EB0, the pool init 0x648DF0, 0x4657F0 .. 0x4F8530), then reads the payload 0x43FAD0
		steps?.BeforePayload( economy );
		// [BIN:TPI-EXE:0x64A4D3 game tick] mGameTick is world +0x1EAB40, the turn the calendar step and every stamp count from
		economy.StartAtOriginalTurn( variables.GameTick );
		economy.PendingInitialDay = pendingDay;
		evidence.Add( $"Park turn {variables.GameTick} loaded ({ParkCalendar.ToDate( economy.Tick )}); the calendar's caches {(pendingDay ? "are the constructor's: the first update posts a day message" : "are the turn's date")}." );
		// [BIN:TPI-EXE:0x64A793 random seed] mRandomSeed is the whole state of the world generator 0x6493E0, read back raw
		economy.World.Restore( variables.RandomSeed );
		evidence.Add( $"World generator state mRandomSeed 0x{variables.RandomSeed:X8} loaded." );
		economy.RestoreNativeParkGate( variables.ParkClosed == 0 );
		evidence.Add( $"Park {(variables.ParkClosed == 0 ? "open" : "closed")} (mParkClosed {variables.ParkClosed})." );
		// [BIN:TPI-EXE:0x5BFD50 bank serializer] the bank thing's body is the Theme Park World layout: the base, mAdmissionFee, mBalance, mBatchBalance, mWithdrawalsEnabled, mLastBalance, the
		// turn entered red, mProfitThisYear and eight loan records
		OriginalEconomyImport.ImportBank( economy, bank, evidence );
		staff.ImportNative( pool );
		evidence.Add( $"Staff pool loaded: {pool.Slots.Count( slot => slot != null )} candidates (numbered 1 to {pool.NextId - 1} in slot order), stamp turn {pool.Stamp}, opening pool {(pool.OpeningPoolMade ? "made" : "not made")}." );
		if ( missionState != null && economy.TpiMissions is { } missions )
		{
			missions.Restore( missionState );
			evidence.Add( $"Mission controller loaded: state {missionState.State}, cutscene object {missionState.CutsceneObject}." );
		}
		if ( cuts is { } flight && economy.TpiCutscene is { } cutscene )
		{
			cutscene.Restore( new ThemeParkIncCutsceneSnapshot( BinaryPrimitives.ReadUInt16LittleEndian( flight ) ) );
			evidence.Add( $"Cutscene thing loaded: playing thing {cutscene.Capture().AnimThing}." );
		}
		if ( mechanicHq is { } hq )
		{
			// the HQ word is a thing id; the economy names a thing without an object by its negated id until the level links the object (ParkEconomy.LinkThemeParkIncThing)
			var thing = BinaryPrimitives.ReadUInt16LittleEndian( hq );
			economy.MechanicCursor = thing == 0 ? 0 : -thing;
			evidence.Add( $"Mechanic HQ cursor loaded: thing {thing}." );
		}
		evidence.Add( "Carried until their phases: the object controls, the arrival block, the map, the other things' bodies and every engine block (a level imports the objects, special rides, research and current obstacle from the same file)." );
		// [BIN:TPI-EXE:0x43F6DF post-load] after the payload the load path runs the fix-ups 0x43F900
		steps?.AfterPayload( economy );
		return evidence;
	}

	/// <summary>
	/// The payload a native save writes for <paramref name="economy"/>: <paramref name="template"/> (the file the park was loaded from) with the families of <see cref="Import"/> written from
	/// live state, everything else carried. Refused when <paramref name="pool"/> holds a thing list other than the template's (new things have no writer yet) or a destruction still waits
	/// (the save's flush, <see cref="ThemeParkIncNativeLoadSemantics.FlushBeforeSave"/>, runs first), or when a value does not fit its word.
	/// </summary>
	public static ThemeParkIncSavePayload Export( ThemeParkIncSavePayload template, ParkEconomy economy, ThingPool? pool, ThemeParkIncNativeExportOptions options, out IReadOnlyList<string> evidence )
	{
		ArgumentNullException.ThrowIfNull( template );
		ArgumentNullException.ThrowIfNull( economy );
		ArgumentNullException.ThrowIfNull( options );
		if ( !economy.Rules.ThemeParkInc || economy.TpiStaff is not { } staff )
			throw new InvalidOperationException( "Only a Theme Park Inc economy with its staff writes a native park file." );
		var lines = new List<string>();
		var result = ThemeParkIncSavePayload.Read( template.Write() );
		var world = result.World;
		if ( pool != null )
		{
			if ( pool.QueuedCount != 0 )
				throw new InvalidOperationException( "Thing destructions are pending; the save's flush (ThemeParkIncNativeLoadSemantics.FlushBeforeSave) runs before the payload is written." );
			var live = pool.UsedNewestFirst().Select( slot => ((int)slot.Id, (int)slot.Model) ).ToList();
			var saved = ThingOrder( world ).Select( thing => (thing.Id, (int)thing.Model) ).ToList();
			if ( !live.SequenceEqual( saved ) )
				throw new InvalidDataException( "The park's things differ from the loaded file's; a new or removed thing has no native writer yet (objects N4, staff N6, guests N7)." );
		}
		if ( economy.IsBankrupt )
			throw new InvalidDataException( "A lost park writes no native file in phase N2 (its world state is not traced)." );
		var turn = ParkCalendar.Turn( economy.Tick );
		if ( turn > uint.MaxValue )
			throw new InvalidDataException( $"The park turn {turn} does not fit mGameTick." );
		world.Variables = world.Variables with
		{
			GameTick = (uint)turn,
			RandomSeed = economy.World.State,
			ParkClosed = economy.IsParkOpen ? 0u : 1u,
			WorldState = 0,
			NumberOfVisitorsToDate = options.VisitorsToDate ?? world.Variables.NumberOfVisitorsToDate,
			CurrentObstacle = options.CurrentObstacle ?? world.Variables.CurrentObstacle
		};
		lines.Add( $"World variables: turn {turn}, generator 0x{economy.World.State:X8}, park {(economy.IsParkOpen ? "open" : "closed")}, {world.Variables.NumberOfVisitorsToDate} visitors, current obstacle {world.Variables.CurrentObstacle}." );
		world.Calendar = CalendarOf( world.Calendar, turn, economy.PendingInitialDay );
		lines.Add( $"Calendar: {world.Calendar.YearAtLastUpdate}-{world.Calendar.MonthAtLastUpdate + 1:00}-{world.Calendar.DayAtLastUpdate:00} caches; the session start is the template's." );
		var bankThing = world.Things.FirstOrDefault( thing => thing.Id == world.Variables.BankAccount && thing.Model == ThemeParkIncThingModel.Bank )
			?? throw new InvalidDataException( "The template names no bank thing." );
		var bank = OriginalParkExport.WriteBank( BankOf( world ), ParkSaveFile.Capture( economy ) );
		bankThing.Body = bank.ToBody();
		lines.Add( $"Bank: balance {bank.Account.Balance}, admission fee {bank.Account.AdmissionFee}, profit this year {bank.Account.ProfitThisYear}, {bank.Loans.Count( loan => loan.Bought )} bought loans." );
		world.StaffPool = ThemeParkIncNativePool.Write( staff, world.StaffPool, options.BankCount );
		lines.Add( $"Staff pool: {staff.Candidates.Count()} candidates, stamp turn {staff.PoolStamp}." );
		if ( economy.TpiMissions is { } missions )
		{
			var state = missions.Capture();
			WriteSmallTail( world, ThemeParkIncThingModel.Objh, null, tail =>
			{
				BinaryPrimitives.WriteUInt16LittleEndian( tail, state.CutsceneObject );
				BinaryPrimitives.WriteUInt32LittleEndian( tail[2..], state.State );
			}, 6 );
		}
		if ( economy.TpiCutscene is { } cutscene )
			WriteSmallTail( world, ThemeParkIncThingModel.Cuts, null, tail => BinaryPrimitives.WriteUInt16LittleEndian( tail, cutscene.Capture().AnimThing ), 2 );
		var cursor = economy.ThemeParkIncMechanicCursorThing() is { } thing and >= 0 and <= ushort.MaxValue ? (ushort)thing
			: throw new InvalidDataException( $"The mechanic cursor {economy.MechanicCursor} names no thing id." );
		WriteSmallTail( world, ThemeParkIncThingModel.MechanicHq, world.Variables.MechanicHq, tail => BinaryPrimitives.WriteUInt16LittleEndian( tail, cursor ), 2 );
		lines.Add( $"Mission controller, cutscene thing and mechanic HQ cursor (thing {cursor}) written." );
		if ( options.Headless )
		{
			if ( economy.TpiSpecialRides is { Records.Count: > 0 } )
				throw new InvalidDataException( "A headless economy holds special-ride records it could not have loaded; the special rides are written by a level." );
			lines.Add( "Special rides carried (headless: a level imports and writes them)." );
		}
		else if ( economy.TpiSpecialRides is { } rides )
		{
			world.SpecialRides = rides.Records.Select( ( record, index ) => new ThemeParkIncSpecialRide( 0, SpecialRideThing( economy, record.Instance ), SpecialRideSlots( record ) ) ).ToList();
			lines.Add( $"Special rides: {world.SpecialRides.Count} records." );
		}
		lines.Add( "Carried from the template: the object controls, the arrival block, the map, every other thing's body, the message centre and the engine blocks." );
		evidence = lines.AsReadOnly();
		return result;
	}

	/// <summary>Whether the calendar is the constructor's (a pending first day, turn 0 only) or the turn's date; refused otherwise.</summary>
	private static bool CheckCalendar( ThemeParkIncCalendar calendar, uint turn )
	{
		if ( calendar.FunnyTimeStart != CalendarStart || calendar.FunnySecsPerRealSec != CalendarRate )
			throw new InvalidDataException( $"The park file's calendar starts at {calendar.FunnyTimeStart} at rate {calendar.FunnySecsPerRealSec}; the constructor's are {CalendarStart} and {CalendarRate}, and nothing else writes them." );
		if ( calendar is { YearAtLastUpdate: 0, MonthAtLastUpdate: 0, DayAtLastUpdate: -1 } && turn == 0 )
			return true;
		var date = ParkCalendar.DateAtTurn( turn );
		if ( calendar.YearAtLastUpdate != date.Year || calendar.MonthAtLastUpdate != date.Month - 1 || calendar.DayAtLastUpdate != date.Day )
			throw new InvalidDataException( $"The park file's calendar caches {calendar.YearAtLastUpdate}/{calendar.MonthAtLastUpdate}/{calendar.DayAtLastUpdate} are not the date of turn {turn} ({date:yyyy-MM-dd})." );
		return false;
	}

	/// <summary>The calendar a native save writes at <paramref name="turn"/>: the constructor's start and rate, the template's session start, and the caches of the turn's date (the step at the turn wrote them).</summary>
	// [BIN:TPI-EXE:0x6083D0 calendar step] the date of the turn is compared with the caches +0x14 (day), +0x10 (month, zero-based), +0x18 (year) and all three are stored back (0x6086ED)
	private static ThemeParkIncCalendar CalendarOf( ThemeParkIncCalendar template, long turn, bool pendingDay )
	{
		if ( pendingDay )
			return turn == 0 ? template with { FunnyTimeStart = CalendarStart, YearAtLastUpdate = 0, MonthAtLastUpdate = 0, DayAtLastUpdate = -1, FunnySecsPerRealSec = CalendarRate }
				: throw new InvalidDataException( $"The park waits for its first day at turn {turn}; only a park at turn 0 has the constructor's calendar." );
		var date = ParkCalendar.DateAtTurn( turn );
		return template with { FunnyTimeStart = CalendarStart, YearAtLastUpdate = date.Year, MonthAtLastUpdate = date.Month - 1, DayAtLastUpdate = date.Day, FunnySecsPerRealSec = CalendarRate };
	}

	private static SaveBank BankOf( ThemeParkIncSaveWorldData world )
	{
		var thing = world.Things.FirstOrDefault( thing => thing.Id == world.Variables.BankAccount && thing.Model == ThemeParkIncThingModel.Bank )
			?? throw new InvalidDataException( $"The park file's mBankAccount {world.Variables.BankAccount} names no bank thing." );
		return SaveBank.Read( thing.Body, new SaveThing( (int)thing.Id, SaveThingModel.Bank, (int)thing.Next, 0, 0, thing.Body.Length ) );
	}

	/// <summary>The bytes after the thing base of the one thing of <paramref name="model"/> (the variable <paramref name="id"/>'s when given); null when the file has none.</summary>
	private static byte[]? SmallTail( ThemeParkIncSaveWorldData world, ThemeParkIncWorldVariables variables, ThemeParkIncThingModel model, int tail, ushort? id = null )
	{
		var things = world.Things.Where( thing => thing.Model == model && (id == null || thing.Id == id) ).ToList();
		if ( things.Count > 1 )
			throw new InvalidDataException( $"The park file holds {things.Count} things of model {model}; the game builds one." );
		if ( things.Count == 0 )
			return null;
		var body = things[0].Body;
		if ( body.Length != SaveThingBase.Bytes + tail )
			throw new InvalidDataException( $"Thing {things[0].Id} of model {model} has a {body.Length}-byte body, not {SaveThingBase.Bytes + tail}." );
		return body[SaveThingBase.Bytes..];
	}

	private static void WriteSmallTail( ThemeParkIncSaveWorldData world, ThemeParkIncThingModel model, ushort? id, SpanAction write, int tail )
	{
		var things = world.Things.Where( thing => thing.Model == model && (id == null || thing.Id == id) ).ToList();
		if ( things.Count != 1 )
		{
			if ( things.Count == 0 )
				return;
			throw new InvalidDataException( $"The template holds {things.Count} things of model {model}." );
		}
		var body = (byte[])things[0].Body.Clone();
		if ( body.Length != SaveThingBase.Bytes + tail )
			throw new InvalidDataException( $"Thing {things[0].Id} of model {model} has a {body.Length}-byte body, not {SaveThingBase.Bytes + tail}." );
		write( body.AsSpan( SaveThingBase.Bytes ) );
		things[0].Body = body;
	}

	private delegate void SpanAction( Span<byte> tail );

	private static ushort SpecialRideThing( ParkEconomy economy, int instance )
	{
		if ( instance == 0 )
			return 0;
		return economy.ThemeParkIncThingOf( instance ) is { } thing and >= 1 and <= ushort.MaxValue ? (ushort)thing
			: throw new InvalidDataException( $"Special ride object {instance} has no thing id; the special rides are written by a level that linked its objects." );
	}

	/// <summary>The 20 slots of a record as the loader reads them (<c>0x6244B0</c>): per slot the thing (u16), the ability (u32) and the staff type (u32).</summary>
	private static byte[] SpecialRideSlots( ThemeParkIncSpecialRideRecord record )
	{
		var bytes = new byte[ThemeParkIncSpecialRide.SlotCount * ThemeParkIncSpecialRideSlot.Bytes];
		for ( var index = 0; index < record.Slots.Length; index++ )
		{
			var slot = record.Slots[index];
			var at = bytes.AsSpan( index * ThemeParkIncSpecialRideSlot.Bytes );
			BinaryPrimitives.WriteUInt16LittleEndian( at, slot.Thing );
			BinaryPrimitives.WriteUInt32LittleEndian( at[2..], unchecked( (uint)slot.Ability ) );
			BinaryPrimitives.WriteUInt32LittleEndian( at[6..], unchecked( (uint)slot.StaffType ) );
		}
		return bytes;
	}
}
