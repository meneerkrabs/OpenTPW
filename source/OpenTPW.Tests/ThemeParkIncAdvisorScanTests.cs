using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace OpenTPW.Tests;

/// <summary>
/// Theme Park Inc's advisor condition scan, phase P3 (Game.exe 0x71C0B0, the gates 0x73D290/0x73D310/0x73D3F0, the pricing rows over 0x725090 and the price finders 0x5B9B70/0x5B9F10, the money
/// rows, the ride-exit rows 0x722A90/0x7264D0 over the stranded scan 0x5B7860; docs/reverse/TPI-ADVISOR.md §10). Every DataRow is checked against the executable by
/// tools/ppc-analysis/oracle_x86/tpi_advisor_scan_oracle.py.
/// </summary>
[TestClass]
public sealed class ThemeParkIncAdvisorScanTests : ThemeParkIncScienceTestBase
{
	private static readonly ThemeParkIncAdviceContext Default = new( 0, false, false, 0, 0 );

	private static ThemeParkIncAdvisorSettings Settings( params string[] lines ) => ThemeParkIncAdvisorSettings.Bind( Encoding.ASCII.GetBytes( string.Join( "\n", lines ) + "\n" ) );

	/// <summary>The gates allowed from the start: every group's first minutes 30, as the oracle writes them.</summary>
	private static IEnumerable<string> OpenGates() => Enumerable.Range( 0, ThemeParkIncAdvisorGates.Count ).Select( gate => $"GroupTimes[{gate}].MinTimeUntilFirstMessage 30" );

	private static ThemeParkIncCareer Career() => new( new TestCareerFiles(), TestCareerFiles.ShippedFiringLines );

	/// <summary>An advisor with the scan on and its cursor at <paramref name="cursor"/>.</summary>
	private static ThemeParkIncAdvisor ScanAdvisor( ThemeParkIncAdvisorSettings settings, int cursor = 0 )
	{
		var advisor = new ThemeParkIncAdvisor( settings, ThemeParkIncAdvisorTable.Shipped, conditionScan: true );
		advisor.Restore( advisor.Capture() with { Scan = new ThemeParkIncAdvisorScanSnapshot( cursor, new uint[ThemeParkIncAdvisorGates.Count] ) } );
		return advisor;
	}

	private sealed class World : IThemeParkIncConditionWorld
	{
		public bool ParkOpen { get; set; } = true;
		public uint Draw { get; set; }
		public int Draws { get; private set; }
		public int ParkAgeMonths { get; set; } = 100;
		public uint Prices { get; set; }
		public List<(int Category, bool Cheap, float Threshold)> Finds { get; } = new();
		public int Balance { get; set; }
		public AdvisorLoanSlot[] Slots { get; set; } = new AdvisorLoanSlot[AdvisorLoanSlot.Count];
		public long[] Amounts { get; set; } = new long[AdvisorLoanSlot.Count];
		public int Worth { get; set; }
		public int MonthsInRed { get; set; }
		public Func<ushort>? Stranded { get; set; }
		public uint FirstHourCounter { get; set; }
		public uint WorldDraw()
		{
			Draws++;
			return Draw;
		}
		public uint FindPrices( int category, bool cheap, float threshold )
		{
			Finds.Add( (category, cheap, threshold) );
			return Prices;
		}
		public ushort ThingType( ushort thing ) => thing == 0x2A ? (ushort)1234 : thing == 0x30 ? (ushort)4321 : (ushort)0;
		public IReadOnlyList<AdvisorLoanSlot> LoanSlots => Slots;
		public bool LoanAvailable() => ThemeParkIncConditions.LoanAvailable( Slots, index => Amounts[index], () => Worth );
		public ushort StrandedRideExit() => Stranded?.Invoke() ?? 0;
		public IThemeParkIncStatistics Statistics => throw new NotSupportedException( "The P3 scan tests give no statistics." );
		public int MaxInPark( int kind ) => throw new NotSupportedException();
		public int StaffRoomCapacity => throw new NotSupportedException();
		public int LifetimeVisitors => throw new NotSupportedException();
		public bool PoolHasCandidate( ThemeParkIncStaffRole role ) => throw new NotSupportedException();
		public int LitterPercent => throw new NotSupportedException();
	}

	// ---------------------------------------------------------------- the gates

	[DataTestMethod]
	[DataRow( 0, 1799, 4000, 0, 60, 30, false )]
	[DataRow( 0, 1800, 4000, 0, 60, 30, true )]
	[DataRow( 0, 1800, 4000, 3760, 60, 30, false )]
	[DataRow( 0, 1800, 4000, 3756, 60, 30, true )]
	[DataRow( 5, 1800, 4003, 3763, 60, 30, false )]
	[DataRow( -1, 1800, 4000, 0, 60, 30, false )]
	[DataRow( 2, 1800, 100, 400, 60, 30, true )]
	[DataRow( 3, 2700, 4000, 0, 1000, 30, false )]
	[DataRow( 3, 2700, 4004, 0, 1000, 30, true )]
	[DataRow( 4, 0, 4000, 0, 60, 0, true )]
	[DataRow( 1, 0, 4000, 0, 60, 1, false )]
	public void TheGateCheckAllowsUntilTheFirstMinutesThenSkipsAnOldTimer( int gate, int counter, int word, int timer, int minimumFor, int minimumFirst, bool skips )
	{
		var lines = gate < 0 ? Array.Empty<string>() : new[] { $"GroupTimes[{gate}].MinTimeForMessage {minimumFor}", $"GroupTimes[{gate}].MinTimeUntilFirstMessage {minimumFirst}" };
		Assert.AreEqual( skips, ThemeParkIncAdvisorGates.Skips( gate, (uint)counter, (uint)word, (uint)timer, Settings( lines ) ) );
	}

	[TestMethod]
	public void EveryRowTakesTheGateOfTheFirstListHoldingItsMessage()
	{
		Assert.AreEqual( 5, ThemeParkIncAdvisorGates.GateOf( 0x15E ) );
		Assert.AreEqual( 4, ThemeParkIncAdvisorGates.GateOf( 0x15F ) );
		Assert.AreEqual( 0, ThemeParkIncAdvisorGates.GateOf( 0x12 ) );
		Assert.AreEqual( -1, ThemeParkIncAdvisorGates.GateOf( 0xE1 ) );
		Assert.AreEqual( -1, ThemeParkIncAdvisorGates.GateOf( 0x60 ) );
		var all = ThemeParkIncAdvisorGates.Messages.SelectMany( ids => ids ).ToArray();
		Assert.AreEqual( all.Length, all.Distinct().Count(), "no message is in two lists" );
	}

	// ---------------------------------------------------------------- the scan's walk

	/// <summary>The callbacks' stand-in score the oracle gives each row: a fixed hash of its index, -100 to 299.</summary>
	private static int SyntheticScore( int row ) => (int)(unchecked( (uint)row * 2654435761u ) % 400) - 100;

	[DataTestMethod]
	[DataRow( 0, 1, 0, false, 0, 2, 0x177 )]
	[DataRow( 0, 5, 0, false, 0, 6, 0x2 )]
	[DataRow( 0, 5, 0, true, 0, 6, 0x2 )]
	[DataRow( 0, 5, 0, false, 5, 6, 0x2 )]
	[DataRow( 655, 10, 0, false, 0, 9, 0x280 )]
	[DataRow( 660, 3, 0, false, 0, 3, 0x280 )]
	[DataRow( 663, 1, 0, false, 0, 2, 0x177 )]
	[DataRow( 30, 40, 0, false, 7, 100, 0x1B )]
	[DataRow( 30, 40, 2, false, 7, 100, 0x9 )]
	[DataRow( 30, 40, 3, false, 0, 100, 0x285 )]
	[DataRow( 100, 290, 0, true, 3, 100, 0x271 )]
	[DataRow( 250, 300, 0, false, 0, 268, 0xD4 )]
	[DataRow( 0, 0, 0, false, 0, 0, 0x285 )]
	public void TheScanEvaluatesOneScanRowPerCall( int start, int count, int mode, bool panel, int refuse, int end, int best )
	{
		var advisor = ScanAdvisor( Settings( OpenGates().ToArray() ), start );
		advisor.PanelUpFlag = panel;
		var evaluated = new List<int>();
		var result = advisor.Scan( 400, Career(), new ThemeParkIncAdviceContext( mode, false, false, 0, 0 ), count, row =>
		{
			evaluated.Add( row.Row );
			return SyntheticScore( row.Row );
		}, message => refuse == 0 || message % refuse != 0 );
		Assert.AreEqual( end, advisor.ScanCursor, "cursor" );
		Assert.AreEqual( best, result, "best message" );
		Assert.IsTrue( evaluated.Count <= count && evaluated.All( row => ThemeParkIncAdvisorTable.Shipped.Descriptors[row].Scan ), "only scan rows, at most one per counted row" );
	}

	[DataTestMethod]
	[DataRow( 21, 120, 300, false, 0x272 )]
	[DataRow( 21, 120, 300, true, 0x271 )]
	[DataRow( 1, 300, 200, true, 0x177 )]
	[DataRow( 1, 200, 300, true, 0x1 )]
	[DataRow( 1, 2, 5, true, 0x1 )]
	[DataRow( 1, -3, 2, true, 0x285 )]
	public void TheDivisionByThreeSparesGroupOne( int start, int scoreA, int scoreB, bool panel, int best )
	{
		var advisor = ScanAdvisor( Settings( OpenGates().ToArray() ), start );
		advisor.PanelUpFlag = panel;
		var rows = ThemeParkIncAdvisorTable.Shipped.Descriptors.Where( row => row.Row >= start && row.Scan ).Take( 2 ).Select( row => row.Row ).ToArray();
		Assert.AreEqual( best, advisor.Scan( 400, Career(), Default, 2, row => row.Row == rows[0] ? scoreA : scoreB, _ => true ) );
	}

	// ---------------------------------------------------------------- the pricing rows

	[DataTestMethod]
	[DataRow( 0, false, 5, 20, 90, 12, false, 0 )]
	[DataRow( 0, true, 190, 20, 90, 12, true, 1 )]
	[DataRow( 0, true, 191, 20, 90, 12, false, 1 )]
	[DataRow( 1, true, 0, 12, 85, 12, true, 1 )]
	[DataRow( 1, true, 0, 11, 85, 12, false, 1 )]
	[DataRow( -1, true, -1, 0, 95, 0, true, 1 )]
	[DataRow( 5, true, 3, 0, -1, 0, false, 1 )]
	public void ThePricingChanceDrawsOnlyWhileTheParkIsOpen( int index, bool open, int draw, int months, int chance, int minimum, bool expected, int draws )
	{
		var settings = Settings( index >= 0
			? new[] { $"Pricing[{index}].PercentageChanceToHappen {chance}", $"Pricing[{index}].MonthsTilFirst {minimum}" }
			: new[] { $"Breakdown.PercentageChanceToHappen {chance}", $"Breakdown.MonthsTilFirst {minimum}" } );
		var world = new World { ParkOpen = open, Draw = unchecked( (uint)draw ), ParkAgeMonths = months };
		Assert.AreEqual( expected, ThemeParkIncConditions.PricingChance( world, settings, index ) );
		Assert.AreEqual( draws, world.Draws );
	}

	/// <summary>The scorer words the oracle writes for the pricing rows: every chance 100 and first month 0, the score words 1000 + 24i + their offset, the filter and Lots.Score.</summary>
	private static ThemeParkIncAdvisorSettings PricingSettings( bool filter, int lots ) => Settings( Enumerable.Range( 0, 6 ).SelectMany( index => new[]
	{
		$"Pricing[{index}].PercentageChanceToHappen 100", $"Pricing[{index}].MonthsTilFirst 0",
		$"Pricing[{index}].TooExpensiveScore {1000 + 24 * index + 0x15C}", $"Pricing[{index}].TooCheapScore {1000 + 24 * index + 0x160}",
	} ).Append( $"GeneralAdvisor.UISelectionModeMessageFilter {(filter ? 1 : 0)}" ).Append( $"Lots.Score {lots}" ).ToArray() );

	[DataTestMethod]
	[DataRow( 0x403517u, true, 0, 0x00C0402Au, 40, 1348, 0x2A, 1234, 1 )]
	[DataRow( 0x403517u, true, 3, 0x00C0402Au, 40, 0, 0, 0, 0 )]
	[DataRow( 0x403517u, false, 0, 0x00C0402Au, 40, 0, 0, 0, 0 )]
	[DataRow( 0x403517u, true, 0, 0x00C0802Au, 40, 0, 0, 0, 1 )]
	[DataRow( 0x405DADu, true, 0, 0x00C0402Au, 40, 1352, 0x2A, 1234, 1 )]
	[DataRow( 0x40CF2Cu, true, 0, 0x00C0402Au, 40, 1444, 0x2A, 1234, 1 )]
	[DataRow( 0x40580Du, false, 3, 0x01408000u, 40, 1348, 0, 0, 1 )]
	[DataRow( 0x40580Du, false, 3, 0x01408000u, 41, 0, 0, 0, 1 )]
	[DataRow( 0x40580Du, false, 0, 0x01404000u, 1, 0, 0, 0, 1 )]
	[DataRow( 0x40580Du, false, 0, 0x00008000u, 40, 1348, 0, 0, 1 )]
	[DataRow( 0x40A286u, true, 0, 0x0180C000u, 40, 1420, 0, 0, 1 )]
	[DataRow( 0x40A286u, true, 2, 0x0180C000u, 40, 0, 0, 0, 0 )]
	[DataRow( 0x408BA2u, true, 0, 0x01408000u, 40, 1472, 0, 0, 1 )]
	[DataRow( 0x405614u, false, 0, 0x01408000u, 40, 1468, 0, 0, 1 )]
	[DataRow( 0x401EC4u, true, 0, 0x00C0402Au, 40, 1372, 0x2A, 1234, 1 )]
	[DataRow( 0x40830Au, true, 0, 0x00C0402Au, 40, 1376, 0x2A, 1234, 1 )]
	[DataRow( 0x4070D6u, true, 0, 0x00C0402Au, 40, 1396, 0x2A, 1234, 1 )]
	[DataRow( 0x406771u, true, 0, 0x00C0402Au, 40, 1400, 0x2A, 1234, 1 )]
	[DataRow( 0x409EADu, true, 0, 0x00C0402Au, 40, 1420, 0x2A, 1234, 1 )]
	[DataRow( 0x40CAFEu, true, 0, 0x00C0402Au, 40, 1424, 0x2A, 1234, 1 )]
	[DataRow( 0x40AA42u, true, 0, 0x01408000u, 40, 1352, 0, 0, 1 )]
	[DataRow( 0x4042E1u, false, 0, 0x01408000u, 40, 1372, 0, 0, 1 )]
	[DataRow( 0x4035DAu, true, 0, 0x01408000u, 40, 1376, 0, 0, 1 )]
	[DataRow( 0x4024A0u, false, 0, 0x01408000u, 40, 1396, 0, 0, 1 )]
	[DataRow( 0x40BF7Du, true, 0, 0x01408000u, 40, 1400, 0, 0, 1 )]
	[DataRow( 0x40201Du, false, 0, 0x01408000u, 40, 1420, 0, 0, 1 )]
	[DataRow( 0x40B87Fu, false, 0, 0x01408000u, 40, 1444, 0, 0, 1 )]
	public void ThePricingRowsScoreTheFindersResult( uint callback, bool filter, int tool, uint result, int lots, int expected, int locate, int locateData, int draws )
	{
		var world = new World { Prices = result };
		ushort word = 0;
		var data = 0;
		Assert.AreEqual( expected, ThemeParkIncConditions.PricingScore( ThemeParkIncConditions.Pricing[callback], world, PricingSettings( filter, lots ), tool, ref word, ref data ) );
		Assert.AreEqual( (locate, locateData, draws), (word, data, world.Draws) );
		if ( draws > 0 )
			Assert.AreEqual( ThemeParkIncConditions.Pricing[callback].Index, world.Finds.Single().Category, "the finder takes the row's Pricing index" );
	}

	[TestMethod]
	public void EveryPricingRowOfTheTableIsPorted()
	{
		var pricing = ThemeParkIncAdvisorTable.Shipped.Descriptors.Where( row => row.Scan && row.Message is >= 0x15E and <= 0x171 ).Select( row => row.Callback ).Distinct().ToArray();
		Assert.AreEqual( 20, pricing.Length );
		CollectionAssert.AreEquivalent( pricing, ThemeParkIncConditions.Pricing.Keys.ToArray() );
	}

	// ---------------------------------------------------------------- the price finders

	private static ThemeParkIncPriceObject[] Objects( string text ) => text.Split( ';', StringSplitOptions.RemoveEmptyEntries ).Select( ( part, number ) =>
	{
		var v = part.Split( ',' ).Select( item => int.Parse( item, CultureInfo.InvariantCulture ) ).ToArray();
		IReadOnlyList<uint>? Ring( int perDay ) => v[5] != 0 ? Enumerable.Repeat( (uint)perDay, Math.Min( v[6], DailyRing.Size ) ).ToArray() : null;
		return new ThemeParkIncPriceObject( (ushort)(10 + number), v[0], v[1] != 0, v[2] != 0, v[3] != 0, v[4] != 0, Ring( v[7] ), Ring( v[8] ), Ring( v[9] ), Ring( v[9] ) );
	} ).ToArray();

	[DataTestMethod]
	[DataRow( 0, false, 80f, "0,0,0,0,0,1,10,10,0,9;0,0,0,0,0,1,10,10,0,8", 0x0080400Au )]
	[DataRow( 0, false, 80f, "0,0,0,1,0,1,10,10,0,9;0,0,0,1,1,1,10,10,0,9", 0x0040400Bu )]
	[DataRow( 1, true, 30f, "1,0,0,0,0,1,5,10,10,7;1,1,0,0,0,1,5,10,10,7", 0x0040400Au )]
	[DataRow( 3, true, 30f, "1,0,0,0,0,1,5,10,10,7;1,1,0,0,0,1,5,10,10,7", 0x0040400Bu )]
	[DataRow( 4, false, 80f, "5,0,1,0,0,1,30,7,3,9;0,0,0,0,0,0,10,10,0,10", 0x0040400Au )]
	[DataRow( 5, false, 80f, "5,0,0,0,0,0,10,10,0,10;2,0,0,0,0,1,10,0,0,0;3,0,0,0,0,1,10,10,0,10", 0x00800000u )]
	[DataRow( 2, false, 33f, "2,0,0,0,0,1,3,1,2,1", 0x0040400Au )]
	[DataRow( 2, false, 33.333332f, "2,0,0,0,0,1,3,1,2,1", 0x00400000u )]
	public void TheFindersCountTheShareOfComplainingVisitors( int category, bool cheap, float threshold, string objects, uint expected ) =>
		Assert.AreEqual( expected, ThemeParkIncPriceFinder.Find( Objects( objects ), category, cheap, threshold ) );

	// ---------------------------------------------------------------- the money rows

	private static ThemeParkIncAdvisorSettings MoneySettings() => Settings( "GeneralAdvisor.UISelectionModeMessageFilter 1", "WealthHigh.MoreMoneyThan 200000", "WealthHigh.Score 40",
		"WealthHighRepayLoan.Margin 1.2", "WealthHighRepayLoan.Score 90", "TakeLoan.Score 70", "InTheRedSixMonths.Score 75", "InTheRedThreeMonths.Score 50", "InTheRedMonthLeft.Score 110" );

	[DataTestMethod]
	[DataRow( 0x4088D2u, 200001, "", 0, 0, 0, 40 )]
	[DataRow( 0x4088D2u, 200000, "", 0, 0, 0, 0 )]
	[DataRow( 0x4088D2u, 300000, "1000:10:100:1:0", 0, 0, 0, 0 )]
	[DataRow( 0x4088D2u, 300000, "", 0, 0, 1, 0 )]
	[DataRow( 0x404AE8u, 5000, "1000:10:100:1:0", 0, 0, 0, 90 )]
	[DataRow( 0x404AE8u, 2200, "1000:10:100:1:0", 0, 0, 0, 0 )]
	[DataRow( 0x404AE8u, 2201, "1000:10:100:1:0", 0, 0, 0, 90 )]
	[DataRow( 0x404AE8u, 9000, "", 0, 0, 0, 0 )]
	[DataRow( 0x404CE1u, -1, "5000:10:600:0:0", 6000, 0, 0, 70 )]
	[DataRow( 0x404CE1u, -1, "5000:10:600:1:0", 5999, 0, 0, 0 )]
	[DataRow( 0x404CE1u, -1, "5000:10:600:1:0", 6000, 0, 0, 70 )]
	[DataRow( 0x404CE1u, 0, "5000:10:600:0:0", 6000, 0, 0, 0 )]
	[DataRow( 0x404CE1u, -1, "16777217:1:0:0:0;16777217:1:0:0:0;16777217:1:0:0:0;16777217:1:0:0:0;16777217:1:0:0:0;16777217:1:0:0:0;16777217:1:0:0:0;16777217:1:0:0:0", 16777217, 0, 0, 0 )]
	[DataRow( 0x404CE1u, -1, "16777217:1:0:0:0;16777217:1:0:0:0;16777217:1:0:0:0;16777217:1:0:0:0;16777217:1:0:0:0;16777217:1:0:0:0;16777217:1:0:0:0;16777217:1:0:0:0", 16777218, 0, 0, 70 )]
	[DataRow( 0x40C38Du, -1, "5000:10:600:1:0", 5999, 2, 0, 75 )]
	[DataRow( 0x40C38Du, -1, "5000:10:600:1:0", 5999, 3, 0, 0 )]
	[DataRow( 0x40C38Du, -1, "5000:10:600:1:0", 6000, 2, 0, 0 )]
	[DataRow( 0x407D60u, -1, "5000:10:600:1:0", 5999, 3, 0, 50 )]
	[DataRow( 0x407D60u, -1, "5000:10:600:1:0", 5999, 4, 0, 50 )]
	[DataRow( 0x407D60u, -1, "5000:10:600:1:0", 5999, 5, 0, 0 )]
	[DataRow( 0x40686Bu, -1, "5000:10:600:1:0", 5999, 5, 0, 110 )]
	[DataRow( 0x40686Bu, -1, "5000:10:600:1:0", 5999, 6, 0, 0 )]
	public void TheMoneyRowsReadTheBank( uint callback, int balance, string loans, int worth, int months, int tool, int expected )
	{
		var world = new World { Balance = balance, Worth = worth, MonthsInRed = months };
		foreach ( var (record, index) in loans.Split( ';', StringSplitOptions.RemoveEmptyEntries ).Select( ( record, index ) => (record, index) ) )
		{
			var v = record.Split( ':' ).Select( item => int.Parse( item, CultureInfo.InvariantCulture ) ).ToArray();
			world.Amounts[index] = v[0];
			world.Slots[index] = new AdvisorLoanSlot( v[3] != 0, v[1], v[4], v[2] );
		}
		Assert.AreEqual( expected, ThemeParkIncConditions.MoneyScore( callback, world, MoneySettings(), tool ) );
	}

	// ---------------------------------------------------------------- the ride-exit rows

	/// <summary>The oracle's map: the path cells around the exit (6, 5) with the link byte, the exit owned by (9, 9), whose chain holds the ride thing 0x30 of the given type.</summary>
	private sealed class StrandedMap( byte link, int kind, int counter ) : IThemeParkIncStrandedMap
	{
		public int Counter { get; private set; } = counter;
		public int NextStamp() => unchecked( ++Counter );
		public bool InBounds( int x, int y ) => x is >= 0 and < 128 && y is >= 0 and < 128;
		/// <summary>The path cells, each one step from the exit in another of the eight directions, all with the row's link byte.</summary>
		private static readonly (int X, int Y)[] Paths = { (5, 5), (6, 6), (5, 6), (5, 4), (6, 4), (7, 4), (7, 5), (7, 6) };
		public byte Type( int x, int y ) => Array.IndexOf( Paths, (x, y) ) >= 0 ? (byte)1 : (x, y) == (6, 5) ? ParkCellTypes.Exit : (byte)0;
		public byte Link( int x, int y ) => Array.IndexOf( Paths, (x, y) ) >= 0 ? link : (byte)0;
		public ushort Owner( int x, int y ) => (x, y) == (6, 5) ? (ushort)(9 * 128 + 9 + 1) : (ushort)0;
		public (ushort Thing, int Kind)? Attraction( int x, int y ) => (x, y) == (9, 9) ? ((ushort)0x30, kind) : null;
	}

	[DataTestMethod]
	[DataRow( "1:5:5:5", 4, 0, 10, 0, 0x40B23Au, 87, 1, 0 )]
	[DataRow( "1:500:5:5", 4, 0, 10, 0, 0x40B23Au, 0, 1, 1 )]
	[DataRow( "4:0:5:5;1:5:5:5", 4, 0, 10, 0, 0x40B23Au, 87, 2, 0 )]
	[DataRow( "3:5:5:5;1:5:5:5", 4, 0, 10, 0, 0x40B23Au, 87, 1, 0 )]
	[DataRow( "1:5:5:5;1:5:5:5", 4, 1, 10, 0, 0x40B23Au, 0, 2, 0 )]
	[DataRow( "1:5:5:5", 16, 0, 10, 0, 0x40B23Au, 0, 1, 0 )]
	[DataRow( "1:5:5:5", 3, 0, 10, 0, 0x40B23Au, 0, 1, 0 )]
	[DataRow( "1:5:4:4", 4, 0, 10, 0, 0x40B23Au, 0, 1, 0 )]
	[DataRow( "18:5:5:5", 4, 0, 10, 0, 0x40B23Au, 87, 1, 0 )]
	[DataRow( "20:0:0:0;8:0:0:0;7:0:0:0;6:0:0:0;5:0:0:0", 4, 0, 10, 0, 0x40B23Au, 0, 5, 0 )]
	[DataRow( "1:5:5:5", 4, 0, -16, 0, 0x40B23Au, 87, 1, 0 )]
	[DataRow( "1:5:6:6", 1, 0, 10, 0, 0x40B23Au, 87, 1, 0 )]
	[DataRow( "1:5:5:6", 2, 0, 10, 0, 0x40B23Au, 87, 1, 0 )]
	[DataRow( "1:5:5:4", 8, 0, 10, 0, 0x40B23Au, 87, 1, 0 )]
	[DataRow( "1:5:6:4", 16, 0, 10, 0, 0x40B23Au, 87, 1, 0 )]
	[DataRow( "1:5:7:4", 32, 0, 10, 0, 0x40B23Au, 87, 1, 0 )]
	[DataRow( "1:5:7:5", 64, 0, 10, 0, 0x40B23Au, 87, 1, 0 )]
	[DataRow( "1:5:7:6", 128, 0, 10, 0, 0x40B23Au, 87, 1, 0 )]
	[DataRow( "1:5:5:5", 4, 0, 10, 1, 0x408A9Eu, 174, 1, 0 )]
	[DataRow( "1:5:5:5", 4, 0, 10, 2, 0x408A9Eu, 0, 0, 0 )]
	public void TheStrandedScanRaisesTheCounterOncePerPersonExamined( string things, int link, int kind, int counter, int plays, uint callback, int expected, int raised, int cleared )
	{
		var list = things.Split( ';', StringSplitOptions.RemoveEmptyEntries ).Select( ( part, number ) =>
		{
			var v = part.Split( ':' ).Select( item => int.Parse( item, CultureInfo.InvariantCulture ) ).ToArray();
			return new ThemeParkIncStrandedThing( (ushort)(0x40 + number), v[0], v[1], v[2], v[3] );
		} ).ToArray();
		var map = new StrandedMap( (byte)link, kind, counter );
		var clears = 0;
		var world = new World { Stranded = () => ThemeParkIncStrandedScan.Find( list, map, ride: true, _ => clears++ ) };
		var advisor = new ThemeParkIncAdvisor( Settings( "RideExitBlocked.Score 87" ), ThemeParkIncAdvisorTable.Shipped ) { Conditions = world };
		var career = Career();
		career.SetAdviceHistory( 0x18E, career.AdviceHistory( 0x18E ) with { Plays = plays } );
		var message = callback == ThemeParkIncConditions.RideExitBlocked ? 0xE1 : 0x18E;
		Assert.AreEqual( callback, ThemeParkIncAdvisorTable.Shipped.Find( message )!.Value.Callback );
		Assert.AreEqual( expected, advisor.LocateScore( message, Default, career, out var locate, out var locateData ) );
		Assert.AreEqual( (expected != 0 ? 0x30 : 0, expected != 0 ? 4321 : 0), ((int)locate, locateData) );
		Assert.AreEqual( (raised, cleared), (unchecked( map.Counter - counter ), clears ) );
	}

	// ---------------------------------------------------------------- the update

	/// <summary>
	/// One winning pricing row draws from the world generator at each of its four evaluations within one update: the scan, the intake's second score, the record's score and the playback's score
	/// (docs/reverse/TPI-ADVISOR.md §10); the playback resets its gate's timer and carries the locate words the playback's score leaves.
	/// </summary>
	[TestMethod]
	public void AWinningPricingRowDrawsAtEachOfItsFourEvaluations()
	{
		var settings = Settings( OpenGates().Concat( new[] { "GeneralAdvisor.MinScoreForConsideration 10", "GeneralAdvisor.UISelectionModeMessageFilter 1", "Pricing[0].PercentageChanceToHappen 100",
			"Pricing[0].MonthsTilFirst 0", "Pricing[0].TooExpensiveScore 150" } ).ToArray() );
		var row = ThemeParkIncAdvisorTable.Shipped.Descriptors.First( descriptor => descriptor.Scan && descriptor.Message == 0x15E );
		var advisor = ScanAdvisor( settings, row.Row );
		var world = new World { Prices = 0x00C0402A };
		advisor.Conditions = world;
		var career = Career();
		advisor.Update( 400, career, Default, _ => 2750 );
		Assert.AreEqual( 4, world.Draws, "the scan, the intake's score, the record's score and the playback's score" );
		Assert.AreEqual( new ThemeParkIncAdvicePlay( 0x15E, row.Response, 0x2A, 1234 ), advisor.TakePlayed().Single() );
		Assert.AreEqual( 400u, advisor.GateTimers[5], "gate 5 (PricesHigh) took the world word" );
		Assert.AreEqual( row.Row + 1, advisor.ScanCursor );
		Assert.IsTrue( career.AdviceHistory( 0x15E ).Played );
		// with nothing found the scan's draw is the only one: its score 0 wins nothing, and 0x285 scores -1 without a callback
		var quiet = ScanAdvisor( settings, row.Row );
		var none = new World { Prices = 0x00C00000 };
		quiet.Conditions = none;
		quiet.Update( 400, Career(), Default, _ => 2750 );
		Assert.AreEqual( 1, none.Draws );
		Assert.AreEqual( 0, quiet.TakePlayed().Count );
	}

	[TestMethod]
	public void TheScanIsOffWithoutTheSwitchAndItsStateGoesOnlyIntoASaveThatRunsIt()
	{
		var plain = new ThemeParkIncAdvisor( Settings(), ThemeParkIncAdvisorTable.Shipped );
		Assert.IsFalse( plain.ConditionScan );
		Assert.IsNull( plain.Capture().Scan, "a park without the scan keeps its save's bytes" );
		var scanning = ScanAdvisor( Settings(), 7 );
		var state = scanning.Capture();
		Assert.AreEqual( 7, state.Scan!.Cursor );
		Assert.ThrowsException<System.IO.InvalidDataException>( () => plain.Restore( state ), "a save with the scan's state in a park without the scan" );
		Assert.ThrowsException<System.IO.InvalidDataException>( () => scanning.Restore( plain.Capture() ), "a save without it in a park with the scan" );
		Assert.IsFalse( ThemeParkIncAdvisor.IsValid( state with { Scan = new ThemeParkIncAdvisorScanSnapshot( 7, new uint[5] ) }, ThemeParkIncAdvisorTable.Shipped ) );
		Assert.IsFalse( ThemeParkIncAdvisor.IsValid( state with { Scan = new ThemeParkIncAdvisorScanSnapshot( -1, new uint[6] ) }, ThemeParkIncAdvisorTable.Shipped ) );
		var json = System.Text.Json.JsonSerializer.Serialize( plain.Capture() );
		Assert.IsFalse( json.Contains( "\"Scan\"" ) || json.Contains( "ToolMode" ) || json.Contains( "PanelUpFlag" ), json );
	}

	/// <summary>A park save carries the scan's state only from a park that runs it; loading it on the other side of the switch is refused with the refusal that names the side.</summary>
	[TestMethod]
	public void ASaveFromTheOtherSideOfTheSwitchIsRefused()
	{
		var plain = ScienceEconomy();
		var withoutScan = ParkSaveFile.Serialize( plain );
		string withScan;
		ThemeParkIncAdvisor.ConditionScanRequested = true;
		try
		{
			var scanning = ScienceEconomy();
			withScan = ParkSaveFile.Serialize( scanning );
			StringAssert.Contains( withScan, "\"Scan\"" );
			Assert.AreEqual( ParkSaveFile.AdvisorScanOff, Assert.ThrowsException<System.IO.InvalidDataException>( () => ParkSaveFile.Deserialize( Encoding.UTF8.GetBytes( withoutScan ) ) ).Message );
			var restored = ParkSaveFile.Restore( ParkSaveFile.Deserialize( Encoding.UTF8.GetBytes( withScan ) ), scanning.Settings, scanning.Catalog );
			Assert.AreEqual( withScan, ParkSaveFile.Serialize( restored ), "the scan's save round-trips exactly" );
		}
		finally
		{
			ThemeParkIncAdvisor.ConditionScanRequested = false;
		}
		Assert.IsFalse( withoutScan.Contains( "\"Scan\"" ), "a park without the scan writes none of its state" );
		Assert.AreEqual( ParkSaveFile.AdvisorScanOn, Assert.ThrowsException<System.IO.InvalidDataException>( () => ParkSaveFile.Deserialize( Encoding.UTF8.GetBytes( withScan ) ) ).Message );
	}

	[TestMethod]
	public void EveryCaptionOfThePortedRowsHasItsTagRecord()
	{
		foreach ( var row in ThemeParkIncAdvisorTable.Shipped.Descriptors.Where( row => row.Scan && ThemeParkIncConditions.Ported( row.Callback ) ) )
			for ( var variant = 0; variant < row.Count; variant++ )
				if ( ThemeParkIncAdviceResponse.For( row.Response + variant ) is { Tag: not ThemeParkIncAdviceResponse.NoTag } response )
					Assert.IsNotNull( ThemeParkIncAdviceTag.For( response.Tag ), $"message 0x{row.Message:X} response {row.Response + variant} tag {response.Tag}" );
	}

	/// <summary>
	/// A level's part of the scan for the pin: the economy's own object list for the price finders, and the stranded-person scan over three synthetic people that strand nobody, so each evaluation
	/// of a ride-exit row raises the stamp counter three times (<see cref="ThemeParkIncStrandedScan"/>).
	/// </summary>
	private sealed class PinScanLevel : IThemeParkIncScanLevel
	{
		private static readonly ThemeParkIncStrandedThing[] People = { new( 0x41, 1, 0, 3, 3 ), new( 0x42, 1, 0, 4, 4 ), new( 0x43, 4, 0, 5, 5 ) };
		private readonly StrandedMap map = new( 4, 0, 0 );
		public int Evaluations { get; private set; }
		public int Stamps => map.Counter;
		public IEnumerable<ThemeParkIncPriceObject> PriceObjects( ParkEconomy economy ) => economy.ThemeParkIncPriceObjects();
		public ushort StrandedRideExit()
		{
			Evaluations++;
			return ThemeParkIncStrandedScan.Find( People, map, ride: true, _ => { } );
		}
	}

	/// <summary>The open Science park over one full pass of the scan (290 world ticks), with or without the hidden switch.</summary>
	private (ParkEconomy Economy, PinScanLevel Level) SciencePass( bool scan )
	{
		ThemeParkIncAdvisor.ConditionScanRequested = scan;
		try
		{
			var economy = ScienceEconomy();
			Assert.AreEqual( scan, economy.TpiAdvisor!.ConditionScan );
			var level = new PinScanLevel();
			economy.TpiScanLevel = level;
			economy.OpenPark();
			Assert.IsTrue( economy.IsParkOpen );
			var start = economy.Turn;
			economy.Advance( ParkCalendar.TickOfTurn( start + 290 ) - economy.Tick );
			Assert.AreEqual( start + 290, economy.Turn );
			return (economy, level);
		}
		finally
		{
			ThemeParkIncAdvisor.ConditionScanRequested = false;
		}
	}

	/// <summary>
	/// The open Science park with the hidden switch on over one full pass of the scan (290 world ticks), against the same pass without it. With the park open the pricing rows draw from the world
	/// generator, so the world stream ends elsewhere; the ride-exit rows run the stranded-person scan, which raises the stamp counter once per person at each evaluation; every row not ported
	/// scores 0 (<c>[EXT:tpi-capability-gates]</c>). The run is headless: the price finders read the economy's objects and the stranded scan the pin's synthetic people (<see cref="PinScanLevel"/>), so
	/// the pin covers the ported rows' draws and stamps over the economy's state, not a level's thing list. It moves whenever a ported row, the gates or the scan's order change.
	/// </summary>
	[TestMethod]
	public void TheSciencePassWithTheScanOnIsPinned()
	{
		var (off, offLevel) = SciencePass( scan: false );
		var (on, onLevel) = SciencePass( scan: true );
		Assert.AreEqual( 0, offLevel.Evaluations, "without the switch nothing is scanned" );
		Assert.AreEqual( 661, on.TpiAdvisor!.ScanCursor, "290 scan rows: one pass ends after row 660" );
		Assert.AreNotEqual( off.World.State, on.World.State, "the pricing rows drew from the world generator" );
		Assert.AreEqual( (4, 12), (onLevel.Evaluations, onLevel.Stamps), "the four ride-exit scan rows (27, 35, 295, 303) each raise the counter once per person" );
		Assert.AreEqual( 0x7BD14C99u, on.World.State, $"world state 0x{on.World.State:X8}, off 0x{off.World.State:X8}" );
		var hash = WorldStateHash.Compute( new WorldStateSources { Economy = on } );
		Assert.AreEqual( 0xA6C674AE5B5E8844UL, hash, $"world hash 0x{hash:X16}" );
	}
}
