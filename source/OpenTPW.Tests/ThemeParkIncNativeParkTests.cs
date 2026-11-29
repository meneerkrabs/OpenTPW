using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace OpenTPW.Tests;

/// <summary>
/// The Theme Park Inc native park loader, phase N2 (docs/reverse/TPI-PARK-WRITER.md, "N2"): the World loader's thing pool and free-list rebuild, the save's flush, and the economy families the
/// native loader restores and the writer writes back. The pool tests need no original data; the others read the Science economy and prebuilt.TPWS through OPENTPW_TPI_PATH and never commit
/// their bytes. T1 is the prebuilt loaded and written again, T3 the written file read and written again, T2 the economy-only continuation against the original's load semantics.
/// </summary>
[TestClass]
[DoNotParallelize]
public class ThemeParkIncNativeParkTests : ThemeParkIncScienceTestBase
{
	// ---- the thing pool (R-W1), no original data ----

	[TestMethod]
	public void TheThemeParkIncPoolHasTenMoreSlotsAndTheLoaderClassesUpTo23()
	{
		var pool = new ThingPool { ThemeParkInc = true };
		Assert.AreEqual( 10249, pool.Slots );
		Assert.AreEqual( 10249, pool.FreeInOrder().Count() );
		Assert.AreEqual( 10249, pool.FreeInOrder().Last() );
		pool.Restore( new[] { new ThingSlot( 10249, SaveThingModel.ThemeParkIncTrnr ), new ThingSlot( 7, SaveThingModel.ThemeParkIncCuts ), new ThingSlot( 13, SaveThingModel.ThemeParkIncObjh ) } );
		Assert.AreEqual( SaveThingModel.ThemeParkIncTrnr, pool.ModelOf( 10249 ) );
		var world = new ThingPool();
		Assert.AreEqual( ThingPool.Capacity, world.Slots, "Theme Park World's pool keeps its 10239 slots" );
		Assert.AreEqual( 10239, world.FreeInOrder().Count() );
		Assert.ThrowsException<InvalidDataException>( () => world.Restore( new[] { new ThingSlot( 10240, SaveThingModel.Bank ) } ) );
		Assert.ThrowsException<InvalidDataException>( () => world.Restore( new[] { new ThingSlot( 13, SaveThingModel.ThemeParkIncObjh ) } ) );
		Assert.IsFalse( world.Occupy( 5, SaveThingModel.ThemeParkIncCuts ) );
	}

	[TestMethod]
	public void ANativeLoadKeepsTheFilesThingOrderAndRebuildsTheFreeListAscending()
	{
		var pool = new ThingPool { ThemeParkInc = true };
		// a played pool: its free list is no longer ascending
		var first = pool.Allocate( SaveThingModel.Bank );
		pool.Allocate( SaveThingModel.Weather );
		pool.Release( first );
		Assert.AreEqual( 1, pool.NextId );
		ThemeParkIncNativeLoadSemantics.RestorePool( pool, new[] { (37, ThemeParkIncThingModel.Attraction), (5, ThemeParkIncThingModel.ParkAnalyser), (2, ThemeParkIncThingModel.MechanicHq),
			(12, ThemeParkIncThingModel.Trnr) } );
		CollectionAssert.AreEqual( new[] { 37, 5, 2, 12 }, pool.UsedNewestFirst().Select( slot => slot.Id ).ToArray(), "the used list is the file's order, its head first" );
		CollectionAssert.AreEqual( new[] { 1, 3, 4, 6, 7, 8, 9, 10, 11, 13 }, pool.FreeInOrder().Take( 10 ).ToArray(), "the free list is every unused slot, ascending" );
		Assert.AreEqual( 10249 - 4, pool.FreeInOrder().Count() );
		Assert.AreEqual( 0, pool.QueuedCount );
		Assert.ThrowsException<InvalidOperationException>( () => ThemeParkIncNativeLoadSemantics.RestorePool( new ThingPool(), new[] { (1, ThemeParkIncThingModel.Bank) } ) );
	}

	[TestMethod]
	public void TheSaveFlushFreesThePendingThingsLastRequestFirst()
	{
		var pool = new ThingPool { ThemeParkInc = true };
		var ids = Enumerable.Range( 0, 4 ).Select( _ => pool.Allocate( SaveThingModel.Attraction ) ).ToArray();
		pool.QueueDestroy( ids[1] );
		pool.QueueDestroy( ids[3] );
		CollectionAssert.AreEqual( new[] { ids[3], ids[1] }, ThemeParkIncNativeLoadSemantics.FlushBeforeSave( pool ).ToArray() );
		Assert.AreEqual( 0, pool.QueuedCount );
		Assert.AreEqual( ids[1], pool.NextId, "the slot freed last is handed out first" );
		Assert.AreEqual( 0, ThemeParkIncNativeLoadSemantics.FlushBeforeSave( null ).Count );
	}

	// ---- with the Science economy and the prebuilt ----

	private static byte[] PrebuiltPayload()
	{
		var path = Environment.GetEnvironmentVariable( "OPENTPW_TPI_PATH" )!;
		var data = Directory.Exists( Path.Combine( path, "Data" ) ) ? Path.Combine( path, "Data" ) : path;
		using var reader = new SaveReader( Path.Combine( data, "PreBuilt", "prebuilt.TPWS" ) );
		return reader.ReadFile();
	}

	/// <summary>A sprite bank count for the headless economy (a level's loaded count: presentation, the same for the park and its reference).</summary>
	private static int Banks( ThemeParkIncStaffRole role ) => 3 + (int)role % 2;

	private ParkEconomy Loaded( byte[] payload, out IReadOnlyList<string> evidence )
	{
		var economy = ScienceEconomy();
		evidence = ThemeParkIncNativePark.Import( economy, ThemeParkIncSavePayload.Read( payload ) );
		return economy;
	}

	private static byte[] Written( byte[] template, ParkEconomy economy ) =>
		ThemeParkIncNativePark.Export( ThemeParkIncSavePayload.Read( template ), economy, null, new ThemeParkIncNativeExportOptions( Headless: true, BankCount: Banks ), out _ ).Write();

	private static void AdvanceTurns( ParkEconomy economy, int turns )
	{
		var target = ParkCalendar.TickOfTurn( ParkCalendar.Turn( economy.Tick ) + turns );
		economy.Advance( target - economy.Tick );
	}

	[TestMethod]
	public void TheNativeLoaderTakesThePrebuiltsWorldScalars()
	{
		var economy = Loaded( PrebuiltPayload(), out var evidence );
		Assert.AreEqual( 74, economy.Turn );
		Assert.AreEqual( 0xAF76C41Du, economy.World.State );
		Assert.IsTrue( economy.IsParkOpen );
		Assert.IsFalse( economy.PendingInitialDay );
		var staff = economy.TpiStaff!;
		Assert.AreEqual( 29, staff.Candidates.Count(), "29 valid candidates; slots 29 to 31 were never used" );
		CollectionAssert.AreEqual( Enumerable.Range( 1, 29 ).ToArray(), staff.Candidates.Select( candidate => candidate.Id ).ToArray() );
		Assert.AreEqual( 30, staff.NextId );
		Assert.AreEqual( 0, staff.PoolStamp );
		var first = staff.Slots[0]!;
		Assert.AreEqual( (ThemeParkIncStaffRole.Handyman, 30, 11, 147, 23976), (first.Role, first.NameIndex, first.Wage, first.Timeout, first.Experience) );
		Assert.IsNotNull( staff.VacatedAt( 31 )?.Record, "a never used slot keeps its record" );
		Assert.AreEqual( 0, economy.MechanicCursor );
		Assert.IsTrue( evidence.Any( line => line.StartsWith( "Bank imported" ) ) );
	}

	// T1: the prebuilt loaded into a live economy and written from it is the prebuilt. One field is equal by construction only (the mask): the control manager's search key
	// mPreviousSearchKey, a lookup cache the original's load clears (0x5CFC0A) and its post-load fix-up 0x5CFEB0 sets again; the writer carries the file's word until the controls
	// family is ported (N4), so the field is listed and masked here rather than claimed
	[TestMethod]
	public void ThePrebuiltLoadedAndWrittenFromLiveStateIsThePrebuilt()
	{
		var payload = PrebuiltPayload();
		var economy = Loaded( payload, out _ );
		var written = Written( payload, economy );
		var masked = ThemeParkIncPayloadDiff.Fields( payload ).Where( field => field.Path.Contains( "PreviousSearchKey" ) ).ToList();
		Assert.AreEqual( 1, masked.Count, "the mask names one field" );
		var differences = ThemeParkIncPayloadDiff.Compare( payload, written, path => path.Contains( "PreviousSearchKey" ) );
		Assert.AreEqual( 0, differences.Count, string.Join( "; ", differences.Take( 8 ).Select( difference => difference.Path ) ) );
		CollectionAssert.AreEqual( payload, written, "the masked field is carried, so the whole payload is equal" );
	}

	// T3: write, read, write
	[TestMethod]
	public void AWrittenParkReadAndWrittenAgainIsTheSame()
	{
		var payload = PrebuiltPayload();
		var economy = Loaded( payload, out _ );
		AdvanceTurns( economy, 120 );
		var written = Written( payload, economy );
		var again = Written( written, Loaded( written, out _ ) );
		CollectionAssert.AreEqual( written, again );
	}

	// T2: a played economy-only park, saved and loaded natively, continues as the same park with the original's load semantics applied in memory
	[TestMethod]
	public void AnEconomyOnlyParkContinuesAfterANativeSaveAndLoadAsUnderTheOriginalsLoadSemantics()
	{
		var payload = PrebuiltPayload();
		var played = Loaded( payload, out _ );
		// the pool refills and its candidates expire over these turns, drawing from the world generator
		AdvanceTurns( played, 900 );
		var before = played.TpiStaff!.Slots.ToArray();
		Assert.IsTrue( Enumerable.Range( 0, ThemeParkIncStaff.PoolSlots ).Any( slot => played.TpiStaff.VacatedAt( slot )?.Candidate != null ), "a candidate left a slot" );
		ThemeParkIncNativeLoadSemantics.FlushBeforeSave( null );
		ThemeParkIncNativeLoadSemantics.SnapshotClock();
		var file = Written( payload, played );
		var model = ThemeParkIncSavePayload.Read( file );
		// a slot a candidate left holds that candidate's record with its valid byte cleared
		var left = Enumerable.Range( 0, ThemeParkIncStaff.PoolSlots ).First( slot => played.TpiStaff.VacatedAt( slot )?.Candidate != null );
		var leaver = played.TpiStaff.VacatedAt( left )!.Candidate!;
		var record = model.World.StaffPool.Candidates[left];
		Assert.AreEqual( (0, (uint)leaver.NameIndex, (uint)leaver.Wage, (uint)leaver.Timeout, (uint)leaver.Stamp), ((int)record.Valid, record.Name, record.Salary, record.Timeout, record.TimeSig) );

		var loaded = Loaded( file, out _ );
		ThemeParkIncNativeLoadSemantics.ApplyToEconomy( played, Banks );
		var reference = ScienceEconomy();
		RestoreInMemory( reference, played );
		Assert.AreEqual( ParkSaveFile.Serialize( reference ), ParkSaveFile.Serialize( loaded ), "the loaded park is the reference at the load" );
		for ( var turn = 0; turn < 600; turn++ )
		{
			AdvanceTurns( loaded, 1 );
			AdvanceTurns( reference, 1 );
			if ( turn % 25 == 0 || turn == 599 )
				Assert.AreEqual( ParkSaveFile.Serialize( reference ), ParkSaveFile.Serialize( loaded ), $"turn {loaded.Turn}" );
		}
		Assert.AreNotEqual( before.Count( candidate => candidate != null ), 0 );
	}

	/// <summary>The reference of T2: a new Science economy given the N2 families of <paramref name="from"/> (with the load semantics applied) in memory, without the file.</summary>
	private static void RestoreInMemory( ParkEconomy target, ParkEconomy from )
	{
		target.StartAtOriginalTurn( from.Turn );
		target.PendingInitialDay = from.PendingInitialDay;
		target.World.Restore( from.World.State );
		target.RestoreNativeParkGate( from.IsParkOpen );
		var template = ThemeParkIncSavePayload.Read( PrebuiltPayload() ).World;
		var bankThing = template.Things.Single( thing => thing.Model == ThemeParkIncThingModel.Bank );
		var bank = SaveBank.Read( bankThing.Body, new SaveThing( (int)bankThing.Id, SaveThingModel.Bank, (int)bankThing.Next, 0, 0, bankThing.Body.Length ) );
		OriginalEconomyImport.ImportBank( target, OriginalParkExport.WriteBank( bank, ParkSaveFile.Capture( from ) ), new List<string>() );
		var staff = from.TpiStaff!;
		var (people, stop, opening) = staff.NativeCounters();
		target.TpiStaff!.ImportNative( new ThemeParkIncNativePool.Loaded( staff.Slots.ToArray(), Enumerable.Range( 0, ThemeParkIncStaff.PoolSlots ).Select( staff.IsPlacing ).ToArray(),
			new ThemeParkIncVacatedSlot?[ThemeParkIncStaff.PoolSlots], people, stop, staff.PoolStamp, opening, staff.NextId ) );
		target.TpiMissions?.Restore( from.TpiMissions!.Capture() );
		target.TpiCutscene?.Restore( from.TpiCutscene!.Capture() );
		target.MechanicCursor = from.MechanicCursor;
	}

	private sealed class RecordedSteps : IThemeParkIncNativeLoadSteps
	{
		public List<string> Calls { get; } = new();
		public void BeforePayload( ParkEconomy economy ) => Calls.Add( $"before {economy.Turn}" );
		public void AfterPayload( ParkEconomy economy ) => Calls.Add( $"after {economy.Turn} {economy.World.State:X8}" );
	}

	[TestMethod]
	public void TheLoadPathsOtherStepsRunBeforeAndAfterThePayload()
	{
		var steps = new RecordedSteps();
		ThemeParkIncNativePark.Import( ScienceEconomy(), ThemeParkIncSavePayload.Read( PrebuiltPayload() ), steps );
		CollectionAssert.AreEqual( new[] { "before 0", "after 74 AF76C41D" }, steps.Calls );
	}

	// ---- what N2 refuses ----

	[TestMethod]
	public void AParkFileWithAPersonAnotherWorldStateOrADifferentCalendarIsRefused()
	{
		var payload = PrebuiltPayload();
		var person = ThemeParkIncSavePayload.Read( payload );
		person.World.Things[0].Model = ThemeParkIncThingModel.Handyman;
		Assert.ThrowsException<InvalidDataException>( () => ThemeParkIncNativePark.Import( ScienceEconomy(), person ) );
		var lost = ThemeParkIncSavePayload.Read( payload );
		lost.World.Variables = lost.World.Variables with { WorldState = 4 };
		Assert.ThrowsException<InvalidDataException>( () => ThemeParkIncNativePark.Import( ScienceEconomy(), lost ) );
		var gate = ThemeParkIncSavePayload.Read( payload );
		gate.World.Variables = gate.World.Variables with { ParkClosed = 2 };
		Assert.ThrowsException<InvalidDataException>( () => ThemeParkIncNativePark.Import( ScienceEconomy(), gate ) );
		var calendar = ThemeParkIncSavePayload.Read( payload );
		calendar.World.Calendar = calendar.World.Calendar with { DayAtLastUpdate = 5 };
		Assert.ThrowsException<InvalidDataException>( () => ThemeParkIncNativePark.Import( ScienceEconomy(), calendar ) );
		var rate = ThemeParkIncSavePayload.Read( payload );
		rate.World.Calendar = rate.World.Calendar with { FunnySecsPerRealSec = 30000 };
		Assert.ThrowsException<InvalidDataException>( () => ThemeParkIncNativePark.Import( ScienceEconomy(), rate ) );
		var flag = ThemeParkIncSavePayload.Read( payload );
		flag.World.StaffPool.Candidates[0] = flag.World.StaffPool.Candidates[0] with { Valid = 2 };
		Assert.ThrowsException<InvalidDataException>( () => ThemeParkIncNativePark.Import( ScienceEconomy(), flag ) );
	}

	[TestMethod]
	public void TheWriterRefusesAParkWhoseThingsDifferOrWaitForTheirDestruction()
	{
		var payload = PrebuiltPayload();
		var economy = Loaded( payload, out _ );
		var template = ThemeParkIncSavePayload.Read( payload );
		var pool = new ThingPool { ThemeParkInc = true };
		ThemeParkIncNativeLoadSemantics.RestorePool( pool, ThemeParkIncNativePark.ThingOrder( template.World ) );
		var options = new ThemeParkIncNativeExportOptions( Headless: true, BankCount: Banks );
		CollectionAssert.AreEqual( payload, ThemeParkIncNativePark.Export( template, economy, pool, options, out _ ).Write() );
		pool.QueueDestroy( 14 );
		Assert.ThrowsException<InvalidOperationException>( () => ThemeParkIncNativePark.Export( template, economy, pool, options, out _ ) );
		ThemeParkIncNativeLoadSemantics.FlushBeforeSave( pool );
		Assert.ThrowsException<InvalidDataException>( () => ThemeParkIncNativePark.Export( template, economy, pool, options, out _ ), "a thing the file holds is gone" );
	}

	[TestMethod]
	public void AHeadlessWriterNeedsTheBankCountForAGeneratedCandidate()
	{
		var payload = PrebuiltPayload();
		var economy = Loaded( payload, out _ );
		AdvanceTurns( economy, 900 );
		Assert.ThrowsException<InvalidOperationException>( () => ThemeParkIncNativePark.Export( ThemeParkIncSavePayload.Read( payload ), economy, null,
			new ThemeParkIncNativeExportOptions( Headless: true ), out _ ) );
	}
}
