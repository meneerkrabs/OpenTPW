using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace OpenTPW.Tests;

/// <summary>
/// Theme Park Inc's native guest pranks, phase P4a (docs/reverse/TPI-GUESTS.md): the bin prank's walk (state 10, 0x617140), the plant prank's search (0x618EF0 with its loop body 0x618F30) and walk
/// (state 11, 0x617440), and the prank switch's cases that enter them. The rig is phase P2's: a path along y = 17 (x 5..25), the walkway x = 10, 11 (y 5..16), the guest at (12, 17); the cases
/// that read the oracle (tools/ppc-analysis/oracle_x86/tpi_guest_states_oracle.py) hold its reading of the routines for these inputs.
/// </summary>
[TestClass]
public sealed class ThemeParkIncNativePrankTests
{
	private const float Tick = 1f / FixedStepClock.TicksPerSecond;

	/// <summary>The park as the native guests read it: litter bins and plants.</summary>
	private sealed class World : IThemeParkIncGuestWorld
	{
		public readonly List<ThemeParkIncThingView> BinList = new();
		public readonly List<ThemeParkIncThingView> PlantList = new();
		public IReadOnlyList<ThemeParkIncThingView> Bins() => BinList;
		public IReadOnlyList<ThemeParkIncThingView> Shows() => [];
		public IReadOnlyList<ThemeParkIncThingView> Plants() => PlantList;
		public IReadOnlyList<ThemeParkIncEntertainerView> Entertainers() => [];
		public ThemeParkIncThingView? Thing( ushort thingId ) =>
			BinList.Concat( PlantList ).Where( item => item.ThingId == thingId ).Cast<ThemeParkIncThingView?>().FirstOrDefault();
		public void RecordCustomer( ushort thingId ) { }
	}

	private static (GuestSimulation Simulation, Guest Guest, ThemeParkIncGuestRecord Tpi, World World, List<int> Posted) Rig()
	{
		var grid = new GuestPathGrid( 30, 24 );
		if ( ThemeParkIncNativeGuestTests.NativeWalkByDefault )
			grid.Cells.EdgeRules = WalkEdgeRules.ThemeParkInc;
		foreach ( var x in new[] { 10, 11 } )
			for ( var y = 5; y <= 16; y++ )
				grid.Cells.SetType( x, y, ParkCellTypes.FixedWalkway );
		for ( var x = 5; x <= 25; x++ )
			grid.SetPath( x, 17, true );
		var settings = new GuestSettings
		{
			TpiGuestStart = new( Enumerable.Range( 0, 24 ).Select( i => new ThemeParkIncGuestType( 90 - i, 300 + 20 * i, 40 + i, i / 8 ) ).ToArray(), 400, 30, 15, 70, 20, 10, 10 ),
			TpiNative = ThemeParkIncNativeGuestTests.NativeSettings(),
			ArrivalTimeBetween = 5
		};
		var world = new World();
		var simulation = new GuestSimulation( grid, settings, 7 ) { ThemeParkIncNativeGuests = true, ArrivalsEnabled = false, ThemeParkIncWorld = world, Litter = new ParkLitter() };
		var posted = new List<int>();
		simulation.ThemeParkIncPrankPosted += ( _, kind ) => posted.Add( kind );
		var guest = simulation.SpawnInPark( 12, 17 );
		guest.ExitLevel = 10000;
		guest.Happiness = 10;
		guest.TpiPrankCode = 0;
		return (simulation, guest, guest.Tpi!, world, posted);
	}

	/// <summary>A bin whose thing stands at (14, 16) with its entrance on the path at (14, 17), as phase P2's rig; VAR_CAPACITY 20, VAR_FIRERISK 5.</summary>
	private static ThemeParkIncThingView Bin( ushort id = 40, int contents = 0 )
	{
		var variables = new int[14];
		variables[GuestSimulation.ThemeParkIncBinCapacity] = 20;
		variables[GuestSimulation.ThemeParkIncBinContents] = contents;
		variables[GuestSimulation.ThemeParkIncBinFireRisk] = 5;
		return new ThemeParkIncThingView( id, (14, 16), ThemeParkIncGuestSettings.CellWord( 14, 17 ), 0, 0.5f, 0f, variables );
	}

	/// <summary>A 1 × 1 plant (Info.WhichUIType 3) at <paramref name="cell"/>, angle 0, with vegetation.rse's fifteen variables.</summary>
	private static ThemeParkIncThingView Plant( ushort id, (int X, int Y) cell, int pranked = 0, int onFire = 0 )
	{
		var variables = new int[15];
		variables[GuestSimulation.ThemeParkIncPlantPranked] = pranked;
		variables[GuestSimulation.ThemeParkIncPlantOnFire] = onFire;
		return new ThemeParkIncThingView( id, cell, 0, 0, 0.5f, 0.5f, variables ) { Drop = new ThemeParkIncStaffWorld.DropObject( 3, cell, 0, ObjectShape.Single, 0, 0 ) };
	}

	private static uint SeedWhere( Func<WorldRng, bool> predicate )
	{
		for ( uint seed = 1; ; seed++ )
			if ( predicate( new WorldRng( seed ) ) )
				return seed;
	}

	private static uint After( uint seed, int draws )
	{
		var replica = new WorldRng( seed );
		for ( var draw = 0; draw < draws; draw++ )
			replica.NextWord();
		return replica.State;
	}

	/// <summary>A draw A that passes the prank gate (A % 100 below PrankLikelihood 10) and takes the decision's CRT branch (A &amp; 3 == 3) with a first draw that passes, which draws once more.</summary>
	private static readonly uint PrankSeed = SeedWhere( rng => { var a = rng.NextWord(); return a % 100 < 10 && (a & 3) == 3 && rng.Next( 0x8000 ) < 0x3FFF; } );

	/// <summary>Runs the next park turn that is off the guest's phase (no pre-update draw), with the generator at <paramref name="seed"/> when it starts.</summary>
	private static void OffPhaseTurn( GuestSimulation simulation, Guest guest, uint seed, Action before )
	{
		while ( !simulation.NextTickStartsTurn || ((simulation.ParkTurn + 1) & 3) == (guest.Id & 3) )
			simulation.Tick( Tick );
		before();
		simulation.World.Reseed( seed );
		simulation.Tick( Tick );
	}

	private static void Idle( GuestSimulation simulation, Guest guest, uint seed )
	{
		simulation.World.Reseed( seed );
		simulation.UpdateTpiIdle( guest, guest.Tpi! );
	}

	/// <summary>Ticks until the guest leaves <paramref name="state"/> or the turns run out; the meters stay quiet.</summary>
	private static void RunWhile( GuestSimulation simulation, Guest guest, int state, int ticks = 4000 )
	{
		for ( var tick = 0; tick < ticks && guest.Tpi!.State == state; tick++ )
		{
			simulation.Tick( Tick );
			(guest.Hunger, guest.Thirst, guest.Toilet, guest.Nausea, guest.Litter) = (0, 0, 0, 0, 0);
		}
	}

	// ---- The prank switch's cases ---------------------------------------------------------------------------------------------------

	[TestMethod]
	public void StatesTenAndElevenRunInThisBuildAndStandInThePark()
	{
		Assert.IsTrue( ThemeParkIncGuestStates.RunsInThisBuild( ThemeParkIncGuestStates.WalkingToBinForPrank ) );
		Assert.IsTrue( ThemeParkIncGuestStates.RunsInThisBuild( ThemeParkIncGuestStates.WalkingToPlantForPrank ) );
		Assert.IsFalse( ThemeParkIncGuestStates.RunsInThisBuild( ThemeParkIncGuestStates.WalkingToInfodesk ), "phase P5" );
		Assert.AreEqual( (GuestState.WalkingAround, GuestState.WalkingAround),
			(ThemeParkIncGuestStates.Projection( ThemeParkIncGuestStates.WalkingToBinForPrank ), ThemeParkIncGuestStates.Projection( ThemeParkIncGuestStates.WalkingToPlantForPrank )) );
		Assert.AreEqual( (null, null), (ThemeParkIncGuestStates.EntryMode( 10 ), ThemeParkIncGuestStates.EntryMode( 11 )), "0x61AA49: neither entry writes a mode" );
		Assert.AreEqual( (true, true), (ThemeParkIncGuestStates.IsCatchable( 10 ), ThemeParkIncGuestStates.IsCatchable( 11 )), "the guard's catch test 0x614720 catches both" );
	}

	[TestMethod]
	public void APlantPrankTargetsTheNearestPlantWhosePathCellTheRouteReaches()
	{
		var (simulation, guest, tpi, world, _) = Rig();
		guest.TpiPrankCode = 4;
		// the list is newest first: the far plant comes first and the near one wins on its smaller distance
		world.PlantList.Add( Plant( 51, (8, 16) ) );
		world.PlantList.Add( Plant( 52, (14, 16) ) );
		var mode = tpi.Mode;
		Idle( simulation, guest, PrankSeed );
		Assert.AreEqual( (ThemeParkIncGuestStates.WalkingToPlantForPrank, 52, mode), (tpi.State, tpi.Target, tpi.Mode), "+0x204 = the plant, setter(11) with no mode (0x61AA49)" );
		Assert.AreEqual( (14, 17), (guest.Navigation.TargetX >> 16, guest.Navigation.TargetY >> 16), "0x60B7F0 to the path cell 0x5E9320 found beside the plant" );
		Assert.AreEqual( 1, simulation.Grid.Cells.QueueLinkAt( 14, 17 ), "0x5E9320 links the path cell from the plant's cell: (0, +1) is 1" );
		Assert.AreEqual( 1, simulation.Grid.Cells.QueueLinkAt( 8, 17 ), "the far plant was found first (d 17 below 36): every closer plant links its cell and asks for its route" );
		Assert.AreEqual( After( PrankSeed, 1 ), simulation.World.State, "the update ends at 0x615148" );
	}

	[TestMethod]
	public void APrankedBurningOrDistantPlantIsNotChosen()
	{
		foreach ( var (name, plant) in new[] { ("pranked", Plant( 52, (14, 16), pranked: 1 )), ("burning", Plant( 52, (14, 16), onFire: 1 )), ("six cells away", Plant( 52, (18, 16) )),
			("no path beside it", Plant( 52, (14, 14) )) } )
		{
			var (simulation, guest, tpi, world, posted) = Rig();
			guest.TpiPrankCode = 4;
			world.PlantList.Add( plant );
			Idle( simulation, guest, PrankSeed );
			Assert.AreEqual( (ThemeParkIncGuestStates.Idle, 0, 10f), (tpi.State, tpi.Target, guest.Happiness), name );
			Assert.AreEqual( After( PrankSeed, 3 ), simulation.World.State, $"{name}: no plant, so the decision runs" );
			Assert.AreEqual( 0, posted.Count, name );
		}
	}

	[TestMethod]
	public void ANearerPlantReplacesTheOneFoundBeforeItAndATieKeepsTheFirst()
	{
		var (simulation, guest, tpi, world, _) = Rig();
		guest.TpiPrankCode = 4;
		world.PlantList.Add( Plant( 51, (16, 16) ) );
		world.PlantList.Add( Plant( 52, (12, 16) ) );
		world.PlantList.Add( Plant( 53, (13, 16) ) );
		world.PlantList.Add( Plant( 54, (11, 16) ) );
		Idle( simulation, guest, PrankSeed );
		Assert.AreEqual( 52, tpi.Target, "(12, 16), d 1, replaces (16, 16), d 17; (13, 16) and (11, 16), d 2, are not below it (unsigned jae)" );
	}

	// ---- State 10 ---------------------------------------------------------------------------------------------------------------------------

	[TestMethod]
	public void TheBinPrankWalksToTheBinSetsItsBombAndCheersThePrankster()
	{
		var (simulation, guest, tpi, world, posted) = Rig();
		var bin = Bin( contents: 7 );
		world.BinList.Add( bin );
		guest.TpiPrankCode = 3;
		Idle( simulation, guest, PrankSeed );
		Assert.AreEqual( (ThemeParkIncGuestStates.WalkingToBinForPrank, 40), (tpi.State, tpi.Target) );
		var happiness = guest.Happiness;
		RunWhile( simulation, guest, ThemeParkIncGuestStates.WalkingToBinForPrank );
		Assert.AreEqual( ThemeParkIncGuestStates.Idle, tpi.State, "setter(6)" );
		Assert.AreEqual( 1, bin.Variable( GuestSimulation.ThemeParkIncBinBomb ), "0x6B0780(VAR_BOMB, 1)" );
		Assert.AreEqual( 0, bin.Variable( GuestSimulation.ThemeParkIncBinUse ), "the prank does not use the bin" );
		CollectionAssert.AreEqual( new[] { GuestSimulation.ThemeParkIncBinPrank }, posted, "the message with kind 3 (0x617270)" );
		Assert.IsTrue( guest.Happiness >= happiness, "the tail's +1" );
	}

	[TestMethod]
	public void AnAlreadyPrankedBinOrAStuckWalkSendsTheGuestIdleWithoutAPrank()
	{
		var (simulation, guest, tpi, world, posted) = Rig();
		var bin = Bin();
		world.BinList.Add( bin );
		guest.TpiPrankCode = 3;
		Idle( simulation, guest, PrankSeed );
		bin.SetVariable( GuestSimulation.ThemeParkIncBinPranked, 1 );
		RunWhile( simulation, guest, ThemeParkIncGuestStates.WalkingToBinForPrank );
		Assert.AreEqual( (ThemeParkIncGuestStates.Idle, 0, 0), (tpi.State, bin.Variable( GuestSimulation.ThemeParkIncBinBomb ), posted.Count), "VAR_PRANKED set at the arrival: setter(6) (0x617357)" );

		var (stuck, stuckGuest, stuckTpi, stuckWorld, stuckPosted) = Rig();
		stuckWorld.BinList.Add( Bin() );
		OffPhaseTurn( stuck, stuckGuest, 99, () =>
		{
			stuckTpi.Target = 40;
			stuck.SetThemeParkIncState( stuckGuest, stuckTpi, ThemeParkIncGuestStates.WalkingToBinForPrank );
			stuckGuest.Navigation.Navigate( stuck.Grid.Cells, (40 << 16) + 0x8000, (40 << 16) + 0x8000 );
			stuckGuest.HasWaypoint = true;
		} );
		Assert.AreEqual( (ThemeParkIncGuestStates.Idle, 0), (stuckTpi.State, stuckPosted.Count), "status 2: setter(6) (0x61737B)" );
		Assert.AreEqual( 99u, stuck.World.State, "an off-phase turn draws nothing before the dispatch, and state 10 draws nothing" );
	}

	// ---- State 11 ---------------------------------------------------------------------------------------------------------------------------

	[TestMethod]
	public void ThePlantPrankWalksToThePlantAndSetsItOnFire()
	{
		var (simulation, guest, tpi, world, posted) = Rig();
		var plant = Plant( 52, (14, 16) );
		world.PlantList.Add( plant );
		guest.TpiPrankCode = 4;
		Idle( simulation, guest, PrankSeed );
		RunWhile( simulation, guest, ThemeParkIncGuestStates.WalkingToPlantForPrank );
		Assert.AreEqual( ThemeParkIncGuestStates.Idle, tpi.State );
		Assert.AreEqual( 1, plant.Variable( GuestSimulation.ThemeParkIncPlantSetFire ), "0x6B0780(VAR_SETFIRE, 1): vegetation.rse lights its fire objects" );
		CollectionAssert.AreEqual( new[] { GuestSimulation.ThemeParkIncPlantPrank }, posted, "the message with kind 4 (0x6174E6)" );
	}

	[TestMethod]
	public void StateElevenAtAPrankedPlantOrWithoutATargetGoesIdleWhereStateTenWaits()
	{
		var (simulation, guest, tpi, world, posted) = Rig();
		var plant = Plant( 52, (14, 16) );
		world.PlantList.Add( plant );
		guest.TpiPrankCode = 4;
		Idle( simulation, guest, PrankSeed );
		plant.SetVariable( GuestSimulation.ThemeParkIncPlantPranked, 1 );
		RunWhile( simulation, guest, ThemeParkIncGuestStates.WalkingToPlantForPrank );
		Assert.AreEqual( (ThemeParkIncGuestStates.Idle, 0, 0), (tpi.State, plant.Variable( GuestSimulation.ThemeParkIncPlantSetFire ), posted.Count), "VAR_PRANKED at the arrival: setter(6)" );

		var (empty, emptyGuest, emptyTpi, emptyWorld, _) = Rig();
		emptyWorld.PlantList.Add( Plant( 52, (14, 16) ) );
		emptyGuest.TpiPrankCode = 4;
		Idle( empty, emptyGuest, PrankSeed );
		emptyTpi.Target = 0;
		RunWhile( empty, emptyGuest, ThemeParkIncGuestStates.WalkingToPlantForPrank );
		Assert.AreEqual( ThemeParkIncGuestStates.Idle, emptyTpi.State, "+0x204 zero at the arrival: setter(6) (0x6175D4)" );

		var (waits, waitsGuest, waitsTpi, waitsWorld, _) = Rig();
		waitsWorld.BinList.Add( Bin() );
		waitsGuest.TpiPrankCode = 3;
		Idle( waits, waitsGuest, PrankSeed );
		waitsTpi.Target = 0;
		RunWhile( waits, waitsGuest, ThemeParkIncGuestStates.WalkingToBinForPrank, ticks: 2000 );
		Assert.AreEqual( ThemeParkIncGuestStates.WalkingToBinForPrank, waitsTpi.State, "state 10 with +0x204 zero returns with the state kept (0x617380)" );
	}

	// ---- The save ---------------------------------------------------------------------------------------------------------------------------

	[TestMethod]
	public void AGuestWalkingToAPrankRestores()
	{
		var (simulation, guest, tpi, world, _) = Rig();
		world.PlantList.Add( Plant( 52, (14, 16) ) );
		guest.TpiPrankCode = 4;
		Idle( simulation, guest, PrankSeed );
		Assert.AreEqual( ThemeParkIncGuestStates.WalkingToPlantForPrank, tpi.State );
		var save = simulation.CaptureSnapshot();
		Assert.IsFalse( save.Guests.Single().Tpi!.Problems( guest.Id ).Any(), "state 11 runs in this build" );
		var (restored, _, _, restoredWorld, _) = Rig();
		restoredWorld.PlantList.Add( Plant( 52, (14, 16) ) );
		restored.RestoreSnapshot( save );
		Assert.AreEqual( simulation.ComputeStateHash(), restored.ComputeStateHash() );
		Assert.IsTrue( (save.Guests.Single().Tpi! with { State = ThemeParkIncGuestStates.WalkingToInfodesk }).Problems( guest.Id ).Any(), "state 12 is phase P5's" );
	}
}
