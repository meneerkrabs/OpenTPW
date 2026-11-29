using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using OpenTPW.UI.Original;

namespace OpenTPW.Tests;

/// <summary>
/// The experimental Theme Park Inc slice (docs/THEME-PARK-INC.md): the edition capability policy on synthetic data,
/// and the supported gameplay route over the original retail corpus when <c>OPENTPW_TPI_PATH</c> names it. The route is
/// the headless composition the slice drives — the build rules of <see cref="ParkObjects.Check"/>, an
/// <see cref="OriginalObjectRuntime"/> with its original script, a <see cref="ParkPathBuilder"/> (free without an economy, charging the
/// Theme Park Inc money economy with one) and <see cref="GuestSimulation"/> — composed like the M3 gate and the determinism tests, because placed
/// <see cref="OriginalObject"/>s build GPU models. None of this compares with the original game; it checks that the
/// slice's own systems keep working on Theme Park Inc data.
/// </summary>
[TestClass]
[DoNotParallelize]
public class ThemeParkIncPlayTests
{
	private BaseFileSystem? previous;
	private Logger? previousLog;

	[TestInitialize]
	public void Initialize() => previous = FileSystem;

	[TestCleanup]
	public void Cleanup()
	{
		FileSystem = previous!;
		if ( previousLog != null )
			Log = previousLog;
		previousLog = null;
		GameEditions.Select( GameEdition.ThemeParkWorld );
	}

	// ---- Capability policy (synthetic; no corpus needed) ---------------------------------

	[TestMethod]
	public void ThemeParkWorldRunsTheFullGame()
	{
		GameEditions.Select( GameEdition.ThemeParkWorld );
		var capabilities = GameEditions.Capabilities;
		Assert.IsTrue( capabilities.Economy && capabilities.Money && capabilities.Research && capabilities.Challenges && capabilities.OriginalHud && capabilities.Building && capabilities.Guests
			&& capabilities.Staff && capabilities.Advisor && capabilities.FrontEnd && capabilities.ParkSaves && capabilities.Sharing,
			"every implemented system runs for Theme Park World" );
		Assert.IsFalse( capabilities.ExperimentalHud, "the experimental HUD is the Theme Park Inc slice's" );
		Assert.IsFalse( capabilities.PersonnelFileFrontEnd, "the Personnel File is the Theme Park Inc slice's start screen" );
		Assert.IsNull( capabilities.ExperimentalNote, "the full game needs no experimental caveat" );
	}

	[TestMethod]
	public void TheSliceGivesBuildingGuestsAndMoneyAndRefusesTheUntracedSystems()
	{
		GameEditions.Select( GameEdition.ThemeParkInc );
		var capabilities = GameEditions.Capabilities;
		Assert.IsTrue( capabilities.ExperimentalHud && capabilities.Building && capabilities.Guests, "the slice builds and routes guests" );
		Assert.IsTrue( capabilities.PersonnelFileFrontEnd, "the slice starts at its own Personnel File screen" );
		Assert.IsTrue( capabilities.Money, "the money runs on Theme Park Inc's own balance keys" );
		Assert.IsFalse( capabilities.Economy, "the whole Theme Park World economy needs keys Theme Park Inc's Standard.sam lacks" );
		Assert.IsFalse( capabilities.Staff || capabilities.Research, "staff and research stay refused" );
		Assert.IsTrue( capabilities.Challenges, "Theme Park Inc's own challenge system runs (its unmeasurable types are never offered)" );
		Assert.IsFalse( capabilities.OriginalHud || capabilities.Advisor || capabilities.FrontEnd
			|| capabilities.ParkSaves || capabilities.Sharing, "the untraced systems stay refused" );
		var note = capabilities.ExperimentalNote;
		Assert.IsNotNull( note );
		StringAssert.Contains( note, "experimental" );
		StringAssert.Contains( note, "money only", "the note names what runs" );
		foreach ( var refused in new[] { "staff", "research", "challenges", "advisor", "missions", "Global Master Save", "COS", "saves", "sharing" } )
			StringAssert.Contains( note, refused, $"the note names the refused '{refused}'" );
		// the slice HUD's limits line shows the note in the selected language; its English column is the note itself (the --tpi-smoke-test compares them on screen)
		Assert.AreEqual( note, SupplementaryStrings.Get( OpenTpwText.TpiLimits, "English" ) );
		foreach ( var language in SupplementaryStrings.SupportedLanguages )
			StringAssert.Contains( SupplementaryStrings.Get( OpenTpwText.TpiLimits, language ), "Personnel", $"the {language} limits line names the Personnel File start screen" );
		StringAssert.Contains( GameEditions.SliceNotice, "not verified" );
		StringAssert.Contains( GameEditions.SliceNotice, "money" );
	}

	[TestMethod]
	public void StartupRefusesSaveAndSharingCommandsOnThemeParkIncData()
	{
		GameEditions.Select( GameEdition.ThemeParkInc );
		Assert.IsNull( GameEditions.ViewerRefusal( new[] { "--load-original-level", "science", "--capture-world", "a.png" } ),
			"the slice itself starts (captures included)" );
		foreach ( var refused in new[] { "--park-resume-smoke", "--export-park", "--import-park", "--visit-park", "--sandbox", "--smoke-test", "--front-end", "--setup" } )
		{
			var args = new[] { "--load-original-level", "science", refused, "value" };
			var message = GameEditions.ViewerRefusal( args );
			Assert.IsNotNull( message, $"{refused} is refused on Theme Park Inc data" );
			StringAssert.Contains( message, refused, $"the refusal names {refused}" );
			StringAssert.Contains( message, "experimental slice" );
		}
	}

	// ---- Supported gameplay route over the corpus ----------------------------------------

	private string UseTpiData()
	{
		var path = Environment.GetEnvironmentVariable( "OPENTPW_TPI_PATH" );
		if ( string.IsNullOrWhiteSpace( path ) || !Directory.Exists( path ) )
			Assert.Inconclusive( "Set OPENTPW_TPI_PATH to a Theme Park Inc installation or its Data folder." );
		var data = Directory.EnumerateDirectories( path! ).FirstOrDefault( directory => string.Equals( Path.GetFileName( directory ), "data", StringComparison.OrdinalIgnoreCase ) ) ?? path!;
		previousLog = Log;
		Log = new();
		FileSystem = new BaseFileSystem( data );
		FileSystem.RegisterArchiveHandler<WadArchive>( ".wad" );
		GameEditions.Select( GameEdition.ThemeParkInc );
		ObjectCatalog.BonusDataRoot = null;
		return data;
	}

	/// <summary>
	/// The composition the slice drives, without the economy and without GPU models: the world's paths (its prebuilt
	/// save in science, its MAP initial path elsewhere), its catalog under the build rules, a free path builder and the
	/// guest simulation over one shared script world. The prebuilt save's own objects run as headless runtimes, exactly
	/// as <see cref="ParkObjects.ImportOriginal"/> selects and places them.
	/// </summary>
	private sealed class SlicePark
	{
		public readonly OriginalPark Park;
		public readonly ObjectCatalog Catalog;
		public readonly OriginalParkGrid BuildGrid;
		public readonly GuestPathGrid Grid;
		public readonly GuestSimulation Guests;
		public readonly ParkPathBuilder Paths;
		public readonly RideScriptWorld Scripts = new();
		public readonly List<OriginalObjectRuntime> Runtimes = new();
		/// <summary>The save record each runtime was built from, in <see cref="Runtimes"/>' order.</summary>
		public readonly List<SaveObject> Records = new();
		/// <summary>Cells the world's own records hold (placed objects and fixed items of a prebuilt save).</summary>
		public readonly HashSet<(int X, int Y)> Occupied = new();

		/// <summary>The Theme Park Inc money economy, when <c>withMoney</c> is set (the path builder then charges it).</summary>
		public readonly ParkEconomyRuntime? Money;

		public SlicePark( string world, int? arrivalTimeBetween = null, bool withMoney = false, bool nativeGuests = false )
		{
			Park = OriginalPark.Load( world );
			if ( withMoney )
				Money = ParkEconomyRuntime.ForThemeParkIncLevel( Park );
			Catalog = ObjectCatalog.Load( world );
			BuildGrid = new OriginalParkGrid( Park );
			Grid = GuestPathGrid.FromOriginal( Park.Map, Park.Save );
			var settings = GuestSettings.Load( world, nativeGuests );
			if ( arrivalTimeBetween is int interval )
				settings.ArrivalTimeBetween = interval;
			Guests = new GuestSimulation( Grid, settings, Level.GuestSeed );
			Paths = new ParkPathBuilder( Grid.Cells, Grid, () => Money?.Economy, BuildGrid, ( x, y ) => Occupied.Contains( (x, y) ) );
			if ( Park.Save == null )
				return;
			foreach ( var record in Park.Save.PlacedObjects.Select( item => item.Record ).Concat( Park.Save.UnresolvedObjects ).Concat( Park.Save.FixedItems ) )
			{
				var entry = Catalog.Find( record.InfoId );
				if ( entry == null || entry.IsTool )
					continue;
				foreach ( var cell in ObjectFootprint.GetCells( entry.Shape, record.X, record.Y, record.Rotation ) )
					Occupied.Add( (cell.X, cell.Y) );
				var runtime = new OriginalObjectRuntime( entry, Scripts, open: true );
				Runtimes.Add( runtime );
				Records.Add( record );
				Level.RegisterWithGuests( runtime, ObjectFootprint.GetAccessPoints( entry.Shape, record.X, record.Y, record.Rotation ), Guests, record.Rotation );
			}
		}

		public bool IsBlocked( int x, int y ) => Occupied.Contains( (x, y) ) || Grid.IsWalkable( x, y ) || Grid.IsQueue( x, y );

		/// <summary>One simulation step of the slice's frame (Level.AdvanceSimulation without the economy systems).</summary>
		public void Step( double deltaSeconds )
		{
			Guests.Tick( (float)deltaSeconds );
			foreach ( var runtime in Runtimes )
				runtime.Simulate( deltaSeconds );
		}
	}

	[TestMethod]
	public void ScienceBuildsPlacesAndRemovesACatalogObjectWithoutAnEconomy()
	{
		UseTpiData();
		var park = new SlicePark( "science" );
		Assert.IsTrue( park.Grid.WalkableCount > 0, "the prebuilt save's paths are walkable" );
		Assert.IsTrue( park.Runtimes.Count > 0, "the prebuilt save's objects run as headless runtimes" );
		// A buildable ride with a queue, placed through the HUD build flow's rules beside an existing path.
		var entry = park.Catalog.Buildable.First( candidate => candidate.HasQueue && candidate.ScriptPath != null );
		var placed = PlaceBesidePath( park, entry, out var anchor, out var rotation );
		Assert.IsNotNull( placed, $"{entry} has no buildable site beside the imported paths" );
		Assert.AreNotEqual( 0, placed!.Visitors.AttractionId );
		Assert.IsTrue( park.Guests.Attractions.Contains( placed.Visitors ), "the placed ride registers with the guests" );
		// The placed object and the guests advance together for ten simulated seconds; the script must not fault.
		for ( var step = 0; step < 10 * FixedStepClock.TicksPerSecond; step++ )
			park.Step( FixedStepClock.TickDuration );
		Assert.AreNotEqual( RideVMState.Faulted, placed.Script?.State, placed.Script?.FaultMessage );
		// The remove flow's guest side (Level wires this to Objects.ObjectRemoved): the attraction unregisters.
		park.Guests.Unregister( placed.Visitors );
		park.Runtimes.Remove( placed );
		Assert.IsFalse( park.Guests.Attractions.Contains( placed.Visitors ), "a removed object unregisters with the guests" );
		// Its cells are buildable again once the footprint is freed.
		park.Occupied.ExceptWith( ObjectFootprint.GetCells( entry.Shape, anchor.X, anchor.Y, rotation ).Select( cell => (cell.X, cell.Y) ) );
		Assert.AreEqual( OriginalPlacementResult.Allowed, ParkObjects.Check( park.BuildGrid, park.IsBlocked, entry, anchor.X, anchor.Y, rotation ),
			"the freed site builds again" );
	}

	[TestMethod]
	public void AnArabianRoadSignAndAQueueRideTypeTheirFootprintsLikeTheTwinCommit()
	{
		// [BIN:TPI-EXE:0x668552 footprint commit] the twin of tp.exe's commit (RIDES-031): the road sign's '@' cell is a type-1 NoModify path cell linked to its path neighbour, the queue ride's entrance is a typed entrance cell with the placement's owner word
		UseTpiData();
		var park = new SlicePark( "arabian" );
		var cells = new ParkCellMap( 40, 40 );
		var sign = park.Catalog.Entries.First( entry => entry.Shape.Cells.Any( cell => cell.Symbol == '@' ) );
		var signCells = ObjectFootprint.GetCells( sign.Shape, 10, 10, 0 ).ToList();
		var at = signCells.First( cell => cell.Cell.Symbol == '@' );
		cells.SetType( at.X, at.Y - 1, ParkCellType.Path );
		cells.WriteFootprint( signCells, ParkCellMap.CellWord( 10, 10 ), 0 );
		Assert.AreEqual( (byte)ParkCellType.Path, cells.RawTypeAt( at.X, at.Y ), "the '@' cell is a type-1 path cell" );
		Assert.AreEqual( ParkCellFlags.NoModify, cells.FlagsAt( at.X, at.Y ) );
		Assert.AreNotEqual( 0, cells.LinksAt( at.X, at.Y ) & 0x01, "linked to the path cell above it" );
		Assert.AreNotEqual( 0, cells.LinksAt( at.X, at.Y - 1 ) & 0x10, "and the neighbour links back" );
		var ride = park.Catalog.Buildable.First( entry => entry.HasQueue && entry.ScriptPath != null );
		var rideCells = ObjectFootprint.GetCells( ride.Shape, 20, 20, 0 ).ToList();
		var owner = ParkCellMap.CellWord( 20, 20 );
		cells.WriteFootprint( rideCells, owner, 0 );
		var entrance = ObjectFootprint.GetAccessPoints( ride.Shape, 20, 20, 0 ).First( point => point.Kind == ObjectCellKind.Entrance );
		Assert.AreEqual( (byte)ParkCellTypes.Entrance, cells.RawTypeAt( entrance.X, entrance.Y ), "the entrance cell is typed" );
		Assert.AreEqual( owner, cells.OwnerAt( entrance.X, entrance.Y ) );
		Assert.IsTrue( rideCells.All( cell => cells.OwnerAt( cell.X, cell.Y ) == owner ), "every footprint cell carries the owner word" );
	}

	[TestMethod]
	public void EveryWorldHasPlantsThatRequireWateringAndNoRideDoes()
	{
		// [BIN:TPI-EXE:0x5DB654 thing flag +0x43 bit 0x10] the flag comes from the type's UsageInfo.RequiresWatering (the plants' bushes, trees and flower beds), which selects the scrap percentage's script branch (ECON-061)
		UseTpiData();
		foreach ( var world in new[] { "arabian", "science", "water" } )
		{
			var flagged = EconomyObjectCatalog.Load( world, easy: false ).Objects.Where( info => info.RequiresWatering ).ToList();
			Assert.IsTrue( flagged.Count >= 5, $"{world}: {flagged.Count} flagged objects" );
			Assert.IsTrue( flagged.All( info => info.Kind == ParkObjectKind.Feature ), $"{world}: only features require watering" );
		}
	}

	[TestMethod]
	public void EveryWorldHasABuildableQueueRideBesideItsPaths()
	{
		UseTpiData();
		foreach ( var world in new[] { "arabian", "science", "water" } )
		{
			var park = new SlicePark( world );
			var entry = park.Catalog.Buildable.FirstOrDefault( candidate => candidate.ScriptPath != null && candidate.HasQueue );
			Assert.IsNotNull( entry, $"{world}: the catalog offers a buildable ride with a queue" );
			var placed = PlaceBesidePath( park, entry!, out _, out _ );
			Assert.IsNotNull( placed, $"{world}: {entry} builds beside a path under the world's own terrain rules" );
		}
	}

	[TestMethod]
	public void PathsLayFreeWithoutAnEconomy()
	{
		UseTpiData();
		var park = new SlicePark( "science" );
		// Extend the imported paths by a straight line somewhere: without an economy nothing is charged.
		var line = StraightExtension( park );
		Assert.IsNotNull( line, "a buildable line exists beside the imported paths" );
		var (start, end) = line!.Value;
		var before = park.Grid.WalkableCount;
		var result = park.Paths.BuildSegment( start, end );
		Assert.IsTrue( result.Completed, $"the free builder lays from ({start.X},{start.Y}) to ({end.X},{end.Y}): {result.StoppedBy}" );
		Assert.AreEqual( 0, result.Charged, "without an economy nothing is charged" );
		Assert.AreEqual( before + result.Built.Count, park.Grid.WalkableCount, "the built cells are walkable" );
		// Removal through the remove tool's route clears a built cell again.
		var built = result.Built[0];
		Assert.AreEqual( CellBuildResult.Ok, park.Paths.Remove( built.X, built.Y ) );
		Assert.AreNotEqual( ParkCellType.Path, park.Grid.Cells.TypeAt( built.X, built.Y ) );
	}

	/// <summary>A straight path extension of at least two cells off an imported path cell, in any direction.</summary>
	private static ((int X, int Y) Start, (int X, int Y) End)? StraightExtension( SlicePark park )
	{
		for ( var y = 0; y < park.Grid.CountY; y++ )
		{
			for ( var x = 0; x < park.Grid.CountX; x++ )
			{
				if ( park.Grid.Cells.TypeAt( x, y ) != ParkCellType.Path )
					continue;
				foreach ( var (dx, dy) in new[] { (0, 1), (1, 0), (0, -1), (-1, 0) } )
				{
					var end = (X: x + dx, Y: y + dy);
					var length = 0;
					while ( park.Grid.Cells.InBounds( end.X, end.Y ) && park.Grid.Cells.TypeAt( end.X, end.Y ) == ParkCellType.Empty
						&& park.Paths.CheckCell( end.X, end.Y ) == CellBuildResult.Ok )
					{
						length++;
						end = (end.X + dx, end.Y + dy);
					}
					if ( length >= 2 )
						return ((x, y), (end.X - dx, end.Y - dy));
				}
			}
		}
		return null;
	}

	[TestMethod]
	public void GuestsArriveWalkAndQueueAtThePrebuiltRidesInTheSciencePark()
	{
		UseTpiData();
		// Arrivals sped up as in the M3 gate's ArrivalTimeBetween option; the slice runs the same guest systems.
		var park = new SlicePark( "science", arrivalTimeBetween: 2 );
		Assert.IsTrue( park.Grid.WalkableCount > 0, "the prebuilt save's paths are walkable" );
		Assert.IsTrue( park.Guests.Attractions.Any(), "the prebuilt save's attractions register with the guests" );
		for ( var step = 0; step < 90 * FixedStepClock.TicksPerSecond && park.Guests.GetStatistics().InPark == 0; step++ )
			park.Step( FixedStepClock.TickDuration );
		var statistics = park.Guests.GetStatistics();
		Assert.IsTrue( statistics.InPark > 0, "guests arrive from the bus stop through the ticket booth" );
		// Arrived guests choose attractions and queue: what the live slice shows by about forty seconds.
		var queueing = 0;
		for ( var step = 0; step < 120 * FixedStepClock.TicksPerSecond; step++ )
		{
			park.Step( FixedStepClock.TickDuration );
			if ( step % FixedStepClock.TicksPerSecond == 0 )
				queueing = Math.Max( queueing, park.Guests.GetStatistics().Queueing );
		}
		Assert.IsTrue( queueing > 0, "an arrived guest queues at a prebuilt attraction within two minutes" );
	}

	/// <summary>
	/// The prebuilt park's objects as the level's object list walk hands them to <see cref="Level.ThemeParkIncAttractionViews"/>, newest first, with the save's attraction thing ids (0 for a record without
	/// one) and the type's thing cell.
	/// </summary>
	private static IEnumerable<(int ThingId, (int X, int Y) Cell, ObjectSettings Settings, RideVisitorBridge Visitors)> SliceObjectList( SlicePark park ) =>
		park.Runtimes.Select( ( runtime, index ) => (runtime, record: park.Records[index]) ).Reverse().Select( item =>
		{
			var settings = item.runtime.Entry.Settings;
			var thing = park.Park.Save!.FindThemeParkIncAttraction( item.record )?.Id ?? 0;
			return ((int)thing, OriginalObject.ThingCellOf( settings.GetInt( "Info.MapOffsetX" ), settings.GetInt( "Info.MapOffsetY" ), item.record.X, item.record.Y, item.record.Rotation ),
				settings, item.runtime.Visitors);
		} );

	/// <summary>The prebuilt park's choosable attractions as the native guests read them: the level's own view (<see cref="Level.ThemeParkIncAttractionViews"/>) over the slice's object list.</summary>
	private sealed class SliceAttractions( SlicePark park ) : IThemeParkIncGuestWorld
	{
		private readonly ThemeParkIncAttractionView[] views = Level.ThemeParkIncAttractionViews( SliceObjectList( park ), park.Guests );
		public IReadOnlyList<ThemeParkIncThingView> Bins() => [];
		public IReadOnlyList<ThemeParkIncThingView> Shows() => [];
		public IReadOnlyList<ThemeParkIncEntertainerView> Entertainers() => [];
		public ThemeParkIncThingView? Thing( ushort thingId ) => null;
		public void RecordCustomer( ushort thingId ) { }
		public IReadOnlyList<ThemeParkIncAttractionView> Attractions() => views;
	}

	/// <summary>
	/// The level's attraction view (phase P3a) over the prebuilt Science park: only the choosable types (<c>Info.IsChoosable</c>, the flag <c>+0x42</c> bit 4) whose ride bridge the guests host, in the
	/// object list's order, with the save's thing ids and the types' score words.
	/// </summary>
	[TestMethod]
	public void TheLevelsAttractionViewReadsTheChoosableHostedRides()
	{
		UseTpiData();
		var park = new SlicePark( "science" );
		var listed = SliceObjectList( park ).ToList();
		var views = Level.ThemeParkIncAttractionViews( listed, park.Guests );
		var expected = listed.Where( item => item.ThingId > 0 && item.Settings.GetInt( "Info.IsChoosable" ) != 0 && park.Guests.Attractions.Contains( item.Visitors ) ).ToList();
		Assert.IsTrue( expected.Count > 0, "the prebuilt park has choosable hosted attractions" );
		Assert.IsTrue( listed.Any( item => item.ThingId > 0 && item.Settings.GetInt( "Info.IsChoosable" ) == 0 ), "the object list also holds things the choice skips" );
		CollectionAssert.AreEqual( expected.Select( item => item.ThingId ).ToArray(), views.Select( view => (int)view.ThingId ).ToArray(), "the choosable hosted things, newest first" );
		foreach ( var view in views )
			Assert.AreEqual( Level.ThemeParkIncScoreTermsOf( expected.First( item => item.ThingId == view.ThingId ).Settings ), view.Terms, $"thing {view.ThingId}: its type's score words" );
		// a ride the guests no longer host (unregistered, as the removal does) leaves the view
		var gone = views[0].Ride;
		park.Guests.Unregister( gone );
		Assert.IsFalse( Level.ThemeParkIncAttractionViews( listed, park.Guests ).Any( view => ReferenceEquals( view.Ride, gone ) ),
			"an attraction the guests do not host is not offered" );
	}

	/// <summary>
	/// Phases P3a and P3b of the native guest states (docs/reverse/TPI-GUESTS.md): native guests in the prebuilt Science park choose its rides by Theme Park Inc's score, walk to them, queue, are loaded
	/// (16), wait for the script (17), ride under its control (20) and are released (19) back to idle.
	/// </summary>
	[TestMethod]
	public void NativeGuestsChooseQueueAndBoardTheScienceRides()
	{
		UseTpiData();
		var park = new SlicePark( "science", nativeGuests: true );
		park.Guests.ArrivalsEnabled = false;
		park.Guests.ThemeParkIncNativeGuests = true;
		var world = new SliceAttractions( park );
		park.Guests.ThemeParkIncWorld = world;
		Assert.IsTrue( world.Attractions().Count > 0, "the prebuilt park has choosable attractions" );
		Assert.IsTrue( world.Attractions().Any( view => view.Terms.KidPercentage != 0 ), "the Science types carry their GenerationModifier words" );
		var cells = Enumerable.Range( 0, 128 ).SelectMany( x => Enumerable.Range( 0, 128 ).Select( y => (x, y) ) ).Where( cell => park.Grid.IsWalkable( cell.x, cell.y ) ).ToList();
		var guests = Enumerable.Range( 0, 30 ).Select( index => park.Guests.SpawnInPark( cells[index * 7 % cells.Count].x, cells[index * 7 % cells.Count].y ) ).ToList();
		Assert.IsTrue( guests.All( guest => guest.Tpi != null ), "the switch makes native guests" );
		foreach ( var guest in guests )
			(guest.Happiness, guest.ExitLevel) = (60, 100000);
		var seen = new HashSet<int>();
		var rode = new HashSet<int>();
		var released = false;
		for ( var step = 0; step < 600 * FixedStepClock.TicksPerSecond && !released; step++ )
		{
			park.Step( FixedStepClock.TickDuration );
			foreach ( var guest in guests )
			{
				if ( guest.Tpi is not { } tpi )
					continue;
				seen.Add( tpi.State );
				if ( tpi.State == ThemeParkIncGuestStates.UnderObjectControl && guest.State == GuestState.Using )
					rode.Add( guest.Id );
				// a guest that rode, was let off (19) and is idle again
				released |= rode.Contains( guest.Id ) && tpi.State is ThemeParkIncGuestStates.Idle or ThemeParkIncGuestStates.SpotAnimation && seen.Contains( ThemeParkIncGuestStates.BeingUnloaded );
			}
		}
		CollectionAssert.IsSubsetOf( new[] { ThemeParkIncGuestStates.WalkingToMajor, ThemeParkIncGuestStates.TakingQueueStep, ThemeParkIncGuestStates.StandingInQueue,
			ThemeParkIncGuestStates.BeingLoaded, ThemeParkIncGuestStates.WaitingToBeAdmitted, ThemeParkIncGuestStates.UnderObjectControl, ThemeParkIncGuestStates.BeingUnloaded }, seen.ToArray(),
			$"the guests walk to the rides, queue, board, ride and are let off (states seen: {string.Join( ", ", seen.OrderBy( state => state ) )})" );
		Assert.IsTrue( released, "a native guest boards a Science ride and is released" );
	}

	// ---- The money over the corpus (docs/THEME-PARK-INC.md, "Economy") --------------------

	[TestMethod]
	public void TheMoneySettingsLoadFromTheCorpusForEveryWorld()
	{
		UseTpiData();
		foreach ( var world in new[] { "arabian", "science", "water" } )
		{
			var settings = BalanceSettings.LoadThemeParkInc( world );
			Assert.AreEqual( GameEdition.ThemeParkInc, settings.Edition, world );
			Assert.AreEqual( 50000L, settings.InitialCash, $"{world}: BankAccountInfo.InitialCash" );
			Assert.AreEqual( 25, settings.InitialAdmissionFee, $"{world}: BankAccountInfo.InitialAdmissionFee" );
			Assert.AreEqual( new CellCosts( 25, 10, 40, 50, 75 ), settings.Costs, $"{world}: Costs.*" );
			Assert.AreEqual( 8, settings.Loans.Count, $"{world}: eight of LoanInfo's ten slots are used" );
			Assert.AreEqual( new LoanOffer( 0, 100000, 20, 36, 0 ), settings.Loans[0], world );
			Assert.AreEqual( new LoanOffer( 7, 65000, 21, 30, 7 ), settings.Loans[7], world );
			Assert.AreEqual( 0, settings.Roles.Count, $"{world}: no staff keys are invented" );
			Assert.IsFalse( settings.Standard.Contains( "PerGradeStaffConsts[0].BaseWage" ), $"{world}: Theme Park Inc's file lacks the staff wages" );
			Assert.IsFalse( settings.CanSpendTickets || settings.CanEarnTickets, world );
		}
		Assert.AreEqual( 8, BalanceSettings.LoadThemeParkInc( "arabian" ).Loans[1].LenderNameIndex, "the theme layer renames lenders over the global file" );
	}

	[TestMethod]
	public void TheRetailScienceEconomyResumesAcrossAMonthBoundary()
	{
		UseTpiData();
		var economy = new SlicePark( "science", withMoney: true ).Money!.Economy;
		var ride = economy.Catalog.Objects.First( info => info.Kind == ParkObjectKind.Ride && info.Upgrades[0].RunningCost > 0 );
		economy.RegisterExisting( ride.InfoId );
		economy.OpenPark();
		economy.TakeLoan( 0 );
		economy.AdvanceMonths( 3 );
		economy.AdvanceDays( 20 );
		var json = ParkSaveFile.Serialize( economy );
		var directory = Directory.CreateTempSubdirectory( "opentpw-tpi-economy-" );
		ParkEconomy restored;
		try
		{
			var path = Path.Combine( directory.FullName, "science.json" );
			ParkSaveFile.Save( path, economy );
			restored = ParkSaveFile.Load( path );
		}
		finally
		{
			directory.Delete( recursive: true );
		}
		Assert.AreEqual( json, ParkSaveFile.Serialize( restored ) );

		economy.AdvanceMonths( 1 );
		restored.AdvanceMonths( 1 );

		Assert.AreEqual( ParkSaveFile.Serialize( economy ), ParkSaveFile.Serialize( restored ) );
	}

	[TestMethod]
	public void EveryRetailWorldLoadsTheNativeGuestProfileTable()
	{
		UseTpiData();
		foreach ( var world in new[] { "science", "water", "arabian" } )
		{
			var settings = GuestSettings.Load( world );
			var start = settings.TpiGuestStart;
			Assert.IsNotNull( start, world );
			Assert.AreEqual( (70, 20, 10), (start.Kids, start.Parents, start.Grandparents), world );
			Assert.AreEqual( (400, 60, 15, 10), (start.ExitLevel, start.ExitVariation, start.CashVariation, start.PrankLikelihood), world );
			Assert.AreEqual( 24, start.Types.Count, world );
			CollectionAssert.AreEqual( settings.TpiPreferredExcitement.ToArray(), start.Types.Select( type => type.PreferredExcitement ).ToArray(), world );
			Assert.AreEqual( new ThemeParkIncGuestType( 90, 300, 40, 0, 1f ), start.Types[0], world );
			Assert.AreEqual( 0.95f, start.Types[8].SpeedMultiplier, world );
		}
	}

	/// <summary>
	/// The native guests' sex comes from the banks' ESP header byte 0x10D read without loading a bank (GuestSpriteAtlas.ReadThemeParkIncGenders, at the level's load whether or not sprites are drawn): the
	/// same answer as the loaded banks' header, in the same order, for every generation and every theme's costumes.
	/// </summary>
	[TestMethod]
	public void TheGuestBanksGendersAreReadFromTheEspHeadersAlone()
	{
		UseTpiData();
		var (generations, _) = GuestSpriteAtlas.ReadThemeParkIncGenders( "science" );
		// [DATA:esprites.wad/Generic/{Kids,Parents,Grandparents}/SPR_xx.ESP] byte 0x10D: BD 0, GB 1, GK 1, KB 0; FA 0, MO 1; GM 1, GR 0
		CollectionAssert.AreEqual( new[] { false, true, true, false }, generations[0] );
		CollectionAssert.AreEqual( new[] { false, true }, generations[1] );
		CollectionAssert.AreEqual( new[] { true, false }, generations[2] );
		for ( var generation = 0; generation < 3; generation++ )
			CollectionAssert.AreEqual( GuestSpriteAtlas.LoadThemeParkIncGeneration( generation ).Select( pair => pair.Body.Animations.FlagB != 0 ).ToArray(), generations[generation], $"generation {generation}" );
		foreach ( var theme in new[] { "science", "water", "arabian" } )
		{
			var (_, costumes) = GuestSpriteAtlas.ReadThemeParkIncGenders( theme );
			Assert.IsTrue( costumes.Length > 0, theme );
			CollectionAssert.AreEqual( GuestSpriteAtlas.LoadCostumes( theme ).Select( atlas => atlas.Animations.FlagB != 0 ).ToArray(), costumes, theme );
		}
	}

	[TestMethod]
	public void RetailGuestBodiesAndHeadsPairWithinEachGeneration()
	{
		UseTpiData();
		string[][] expected = [["SPR_BD", "SPR_GB", "SPR_GK", "SPR_KB"], ["SPR_FA", "SPR_MO"], ["SPR_GM", "SPR_GR"]];
		for ( var generation = 0; generation < expected.Length; generation++ )
		{
			var banks = GuestSpriteAtlas.LoadThemeParkIncGeneration( generation );
			CollectionAssert.AreEqual( expected[generation], banks.Select( pair => pair.Body.Name.ToUpperInvariant() ).ToArray() );
			CollectionAssert.AreEqual( expected[generation], banks.Select( pair => pair.Head.Name.ToUpperInvariant() ).ToArray() );
			Assert.IsTrue( banks.All( pair => pair.Body.Frames.Length > 0 && pair.Head.Frames.Length > 0 ) );
		}
	}

	[TestMethod]
	public void RetailRainEventUsesTheGlobalAmbientCategoryAndLevelParameter()
	{
		UseTpiData();
		var category = SoundCategory.TryLoad( FileSystem, "/global/sound", "cat_ambient" );
		Assert.IsNotNull( category );
		var rain = category.Catalog.Find( GameAudio.RainEvent );
		Assert.IsNotNull( rain );
		Assert.AreEqual( GameAudio.RainParameterCode, rain.Extra );
		Assert.AreNotEqual( SoundEventPlayer.OneShot, rain.Player );
		Assert.IsTrue( rain.Sounds.SelectMany( sound => sound.Samples ).Any( sample => category.GetBank( sample.BankNumber ) != null ) );
	}

	[TestMethod]
	public void TheEntryFeeJudgementUsesTheDataDivisor()
	{
		UseTpiData();
		// levels/Standard.sam holds 6 where Theme Park World's holds 4; arabian's own layer sets 4 again. The booth reads the same words as the balance.
		foreach ( var (world, divisor) in new[] { ("science", 6), ("water", 6), ("arabian", 4) } )
		{
			Assert.AreEqual( divisor, BalanceSettings.LoadThemeParkInc( world ).EntryFee.ExcitementToCostDivisor, $"{world}: balance" );
			var guests = GuestSettings.Load( world );
			Assert.AreEqual( divisor, guests.ExcitementToCostDivisor, $"{world}: guest settings" );
			Assert.AreEqual( 20u + 600 / (uint)divisor, BoothVerdict.ParkValue( 600, 0, guests ), $"{world}: park value = points / (divisor + draw % (divisor / 2 + 1)) + minimum fee" );
		}
	}

	[TestMethod]
	public void TheCatalogueHoldsTheThemeParkIncObjectKeysAndEveryBuildableObject()
	{
		UseTpiData();
		var park = new SlicePark( "science", withMoney: true );
		var economy = park.Money!.Economy;
		var ride = economy.Catalog.Objects.First( info => info.Kind == ParkObjectKind.Ride && info.Upgrades[0].RunningCost > 0 );
		Assert.IsTrue( ride.ExpectedPrice > 0, "Info.ExpectedPrice is read (rides carry 25)" );
		Assert.IsTrue( ride.Upgrades[0].CostOfUpgrade > 0 );
		var unpriced = park.Catalog.Buildable.Where( entry => !economy.Catalog.TryGet( entry.InfoId, out _ ) ).Select( entry => entry.DisplayName ).ToList();
		Assert.AreEqual( 0, unpriced.Count, $"every object of the build list has a price: {string.Join( ", ", unpriced )}" );
	}

	[TestMethod]
	public void ASciencePark_ChargesBuildsAndPaths_PaysRunningCostsMonthlyAndAdvancesItsCalendar()
	{
		UseTpiData();
		var park = new SlicePark( "science", withMoney: true );
		var economy = park.Money!.Economy;
		var events = new List<ParkEvent>();
		economy.EventRaised += events.Add;
		Assert.AreEqual( 50000L, economy.Balance, "starting cash" );
		Assert.AreEqual( 25, economy.EntranceFee, "starting admission fee" );
		Assert.AreEqual( new DateTime( 2000, 1, 1 ), ParkCalendar.DateTimeAt( economy.Tick ), "the calendar starts on January 1, 2000" );
		Assert.AreEqual( 0, economy.Staff.Members.Count + economy.Staff.Candidates.Count, "no staff pool is drawn" );

		// a path line charges Costs.PathCell per cell through the park's path builder
		var line = StraightExtension( park );
		Assert.IsNotNull( line, "a buildable line exists beside the imported paths" );
		var segment = park.Paths.BuildSegment( line!.Value.Start, line.Value.End );
		Assert.IsTrue( segment.Completed, segment.StoppedBy.ToString() );
		Assert.AreEqual( segment.Built.Count * 10L, segment.Charged, "Costs.PathCell 10 per cell" );
		Assert.AreEqual( 50000L - segment.Charged, economy.Balance );

		// an object charges Upgrades[0].CostOfUpgrade, after the placement rules
		var entry = park.Catalog.Buildable
			.Where( candidate => candidate.HasQueue && candidate.ScriptPath != null && economy.Catalog.TryGet( candidate.InfoId, out var priced )
				&& priced.PurchaseCost is > 0 and <= 20000 && priced.Upgrades[0].RunningCost > 0 )
			.OrderBy( candidate => candidate.InfoId ).FirstOrDefault();
		Assert.IsNotNull( entry, "a priced ride with a running cost exists" );
		economy.Catalog.TryGet( entry!.InfoId, out var info );
		var before = economy.Balance;
		var placed = PlaceBesidePath( park, entry, out _, out _ );
		Assert.IsNotNull( placed, $"{entry} builds beside a path" );
		Assert.AreEqual( ParkEconomy.PurchaseResult.Ok, economy.TryBuild( entry.InfoId, out var state ) );
		Assert.AreEqual( before - info.PurchaseCost, economy.Balance, "the purchase price is debited" );
		Assert.AreEqual( info.PurchaseCost, state!.TotalSpent );
		Assert.AreEqual( info.Upgrades[0].RunningCost, economy.RunningCost( state ), "the running cost of level 0" );

		// the first month end debits the running cost and moves the calendar on
		var runningBefore = economy.Balance;
		economy.AdvanceMonths( 1 );
		Assert.AreEqual( new DateTime( 2000, 2, 1 ), ParkCalendar.DateTimeAt( economy.Tick ).Date, "the calendar advanced a month (to the first park turn of the day)" );
		Assert.AreEqual( runningBefore - info.Upgrades[0].RunningCost, economy.Balance, "one month of running costs" );
		Assert.IsTrue( events.Any( item => item.Kind == ParkEventKind.RunningCostsPaid && item.Amount == info.Upgrades[0].RunningCost ), "the debit is announced" );
		Assert.AreEqual( info.Upgrades[0].RunningCost, state.CostsLastMonth, "and enters the object's cost statistic" );
		economy.AdvanceMonths( 1 );
		Assert.AreEqual( runningBefore - 2 * info.Upgrades[0].RunningCost, economy.Balance, "every month pays again" );
	}

	[TestMethod]
	public void ThePlacementFlowDebitsThePriceExactlyOnceAndALongRunDropsLitterForTheHandymen()
	{
		UseTpiData();
		var park = new SlicePark( "science", arrivalTimeBetween: 2, withMoney: true );
		var runtime = park.Money!;
		var economy = runtime.Economy;
		runtime.AttachGuests( park.Guests );
		Assert.IsTrue( economy.IsParkOpen, "the Theme Park Inc park opens when its guests attach" );
		// the sequence of Level.PlaceObject: the placement rules, one TryBuild, the placement, then the link to the bought record (the link charges nothing)
		var entry = park.Catalog.Buildable
			.Where( candidate => candidate.HasQueue && candidate.ScriptPath != null && economy.Catalog.TryGet( candidate.InfoId, out var priced ) && priced.PurchaseCost is > 0 and <= 20000 )
			.OrderBy( candidate => candidate.InfoId ).First();
		economy.Catalog.TryGet( entry.InfoId, out var info );
		var placed = PlaceBesidePath( park, entry, out _, out _ );
		Assert.IsNotNull( placed );
		var before = economy.Balance;
		Assert.AreEqual( ParkEconomy.PurchaseResult.Ok, economy.TryBuild( entry.InfoId, out var bought ) );
		runtime.LinkAttraction( placed!.Visitors, entry.InfoId );
		Assert.AreEqual( before - info.PurchaseCost, economy.Balance, "exactly one debit of the purchase price, linking included" );
		Assert.AreEqual( info.PurchaseCost, bought!.TotalSpent );
		// a long run of guests: the litter is on, as the park's handymen sweep it (ThemeParkIncHandymanTests), and no toilet wears (the toilets are facilities the player may build, none is built here;
		// the toilet wear is a synthetic test, and Theme Park Inc's own toilet wear is unported: [EXT:tpi-no-maintenance-wear])
		Assert.IsFalse( economy.Litter.Disabled, "the guests drop litter in a park with Theme Park Inc staff" );
		var cashAfterBuilds = economy.Balance;
		for ( var step = 0; step < 15 * 60 * FixedStepClock.TicksPerSecond; step++ )
		{
			park.Step( FixedStepClock.TickDuration );
			runtime.FixedTick();
		}
		Assert.IsTrue( park.Guests.GetStatistics().InPark > 0, "guests came" );
		Assert.IsFalse( economy.Objects.Any( item => ParkEconomy.IsDirtyToilet( item ) && economy.Catalog.TryGet( item.InfoId, out var relief ) && relief.ProvidesRelief ), "no toilet is dirty" );
		Assert.IsFalse( economy.IsBankrupt );
		Assert.IsTrue( economy.Balance > cashAfterBuilds - 100000, "the run only earned and paid running costs" );
	}

	[TestMethod]
	public void TheMoneyRulesRefuseStaffResearchAndLand()
	{
		UseTpiData();
		var park = new SlicePark( "science", withMoney: true );
		var economy = park.Money!.Economy;
		Assert.IsFalse( economy.Rules.Staff || economy.Rules.Research );
		Assert.IsTrue( economy.Rules.Challenges && economy.TpiChallenges != null, "Theme Park Inc's own challenge system runs" );
		CollectionAssert.AreEqual( new[] { 2, 35, 25, 46, 36, 41, 56, 17, 48, 17 }, economy.TpiChallenges!.Slots.Select( slot => slot.Type ).ToArray(), "the Science level's ten rows" );
		Assert.IsFalse( economy.Features.GoldenTickets || economy.Features.Challenges || economy.Features.ResearchPanel || economy.Features.Upgrades );
		Assert.ThrowsException<InvalidOperationException>( () => economy.Hire( 1 ) );
		Assert.AreEqual( ParkEconomy.PurchaseResult.NoLandForSale, economy.TryBuyCells( CellPurchase.Land, 1 ), "Theme Park Inc has no Buy Land" );
		Assert.ThrowsException<InvalidOperationException>( () => economy.ChargeLand( 100, 1 ) );
		Assert.AreEqual( 50000L, economy.Balance, "neither charged anything" );
	}

	/// <summary>Places <paramref name="entry"/> through the HUD build flow's rules (Level.PlaceObject without the purchase) beside a walkable path cell.</summary>
	private static OriginalObjectRuntime? PlaceBesidePath( SlicePark park, ObjectCatalogEntry entry, out (int X, int Y) anchor, out int rotation )
	{
		// The HUD centres the footprint on the clicked cell, so the click sits on free ground beside a path (the
		// object's own entrance cell must still open onto one, which RegisterWithGuests enforces).
		var clicks = CellsNearPaths( park );
		foreach ( var (x, y) in clicks )
		{
			foreach ( var turn in new[] { 0, 90, 180, 270 } )
			{
				(anchor, rotation) = (Level.GetCentredAnchor( entry, x, y, turn ), turn);
				if ( ParkObjects.Check( park.BuildGrid, park.IsBlocked, entry, anchor.X, anchor.Y, rotation ) != OriginalPlacementResult.Allowed )
					continue;
				var runtime = new OriginalObjectRuntime( entry, park.Scripts, open: true );
				var points = ObjectFootprint.GetAccessPoints( entry.Shape, anchor.X, anchor.Y, rotation );
				if ( Level.RegisterWithGuests( runtime, points, park.Guests, rotation ) || !runtime.IsAttraction )
				{
					foreach ( var cell in ObjectFootprint.GetCells( entry.Shape, anchor.X, anchor.Y, rotation ) )
						park.Occupied.Add( (cell.X, cell.Y) );
					park.Runtimes.Add( runtime );
					return runtime;
				}
				runtime.Stop();
			}
		}
		anchor = default;
		rotation = 0;
		return null;
	}

	/// <summary>Free cells whose Chebyshev distance to a walkable path cell is 1 to 4 (a click beside the paths).</summary>
	private static IEnumerable<(int X, int Y)> CellsNearPaths( SlicePark park )
	{
		var paths = new List<(int X, int Y)>();
		for ( var y = 0; y < park.Grid.CountY; y++ )
			for ( var x = 0; x < park.Grid.CountX; x++ )
				if ( park.Grid.IsWalkable( x, y ) )
					paths.Add( (x, y) );
		for ( var y = 0; y < park.Grid.CountY; y++ )
			for ( var x = 0; x < park.Grid.CountX; x++ )
		{
			if ( park.Grid.IsWalkable( x, y ) || park.Grid.IsQueue( x, y ) || park.Occupied.Contains( (x, y) ) )
				continue;
			if ( paths.Any( path => Math.Max( Math.Abs( path.X - x ), Math.Abs( path.Y - y ) ) is >= 1 and <= 4 ) )
				yield return (x, y);
		}
	}
}
