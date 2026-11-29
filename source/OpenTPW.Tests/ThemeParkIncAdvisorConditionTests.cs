using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace OpenTPW.Tests;

/// <summary>
/// Theme Park Inc's advisor condition scan, phase P6 (docs/reverse/TPI-ADVISOR.md §10.7): the analyser's statistics over synthetic thing lists (the helper oracle) and the score callbacks over given
/// statistics (the callback oracle). Every DataRow is checked against the executable by tools/ppc-analysis/oracle_x86/tpi_advisor_conditions_oracle.py.
/// </summary>
[TestClass]
public sealed class ThemeParkIncAdvisorConditionTests
{
	// ---------------------------------------------------------------- the synthetic lists

	/// <summary>The staff things of a DataRow, newest first: "kind:destroyed:category:state:energy:x0,y0,x1,y1" each, thing ids from 0x40.</summary>
	internal static ThemeParkIncScanStaff[] StaffOf( string text ) => Parts( text ).Select( ( part, index ) =>
	{
		var fields = part.Split( ':' );
		var area = fields[5].Split( ',' ).Select( Int ).ToArray();
		return new ThemeParkIncScanStaff( (ushort)(0x40 + index), Int( fields[0] ), Int( fields[1] ) != 0, Int( fields[2] ), Int( fields[3] ), Float( fields[4] ),
			(area[0], area[1], area[2], area[3]) );
	} ).ToArray();

	/// <summary>The attraction things of a DataRow, newest first: "kind:free:level:open:flags:gauge:condition:dead:infodesk:photo:gender" each, thing ids from 0x60, types from 3000.</summary>
	internal static ThemeParkIncScanAttraction[] AttractionsOf( string text ) => Parts( text ).Select( ( part, index ) =>
	{
		var f = part.Split( ':' );
		return new ThemeParkIncScanAttraction( (ushort)(0x60 + index), (ushort)(3000 + index), Int( f[0] ), Int( f[1] ) != 0, Int( f[2] ), Int( f[3] ) != 0, Int( f[4] ), Float( f[5] ), Int( f[6] ),
			Int( f[7] ), Int( f[8] ), Int( f[9] ), Int( f[10] ) );
	} ).ToArray();

	private static IEnumerable<string> Parts( string text ) => text.Split( ';', StringSplitOptions.RemoveEmptyEntries );

	private static int Int( string text ) => text.StartsWith( "0x", StringComparison.Ordinal ) ? Convert.ToInt32( text[2..], 16 ) : int.Parse( text, CultureInfo.InvariantCulture );

	private static float Float( string text ) => float.Parse( text, CultureInfo.InvariantCulture );

	// ---------------------------------------------------------------- the staff statistics

	[DataTestMethod]
	[DataRow( "StaffOfKind", 5, "5:0:2:0:100:0,0,127,127;5:1:2:0:100:0,0,127,127;4:0:2:0:100:0,0,127,127;5:0:0:0:50:0,0,127,127", 0, 2 )]
	[DataRow( "StaffOfKind", 20, "20:0:2:0:100:0,0,127,127;5:0:2:0:100:0,0,127,127;20:0:0:0:100:0,0,127,127", 0, 2 )]
	[DataRow( "StaffOfKind", 4, "", 0, 0 )]
	[DataRow( "StaffNotWorking", 20, "20:0:2:0:100:0,0,127,127;20:0:0:0:100:0,0,127,127;20:1:3:0:100:0,0,127,127;20:0:8:0:100:0,0,127,127", 0, 2 )]
	[DataRow( "StaffNotWorking", 20, "20:0:2:0:100:0,0,127,127;5:0:0:0:100:0,0,127,127", 0, 0 )]
	[DataRow( "StaffTotal", 0, "5:0:2:0:100:0,0,127,127;5:1:2:0:100:0,0,127,127;4:0:2:0:100:0,0,127,127;20:0:0:0:50:0,0,127,127;8:0:7:0:1:0,0,127,127", 0, 5 )]
	[DataRow( "TiredStaff", 0, "5:0:2:0:100:0,0,127,127;5:0:2:0:29.9:0,0,127,127;4:0:2:0:30:0,0,127,127;6:1:0:0:285:0,0,127,127;7:0:0:0:300:0,0,127,127", 30, 2 )]
	[DataRow( "TiredStaff", 0, "5:0:2:0:0:0,0,127,127", 0, 0 )]
	[DataRow( "PatrollingStaff", 0, "5:0:2:0:100:0,0,127,127;5:0:2:0:100:0,0,10,10;4:0:2:0:100:1,0,127,127;7:1:0:0:100:0,0,127,126", 0, 3 )]
	[DataRow( "PatrollingStaff", 7, "5:0:2:0:100:0,0,10,10;7:0:2:0:100:3,4,5,6;7:0:2:0:100:0,0,127,127", 0, 1 )]
	[DataRow( "TrainingStaff", 0, "5:0:2:7:100:0,0,127,127;4:0:2:8:100:0,0,127,127;6:0:2:0x25:100:0,0,127,127;8:0:2:0x26:100:0,0,127,127;7:1:2:7:100:0,0,127,127", 0, 3 )]
	public void TheStaffStatisticsMatchTheExecutable( string helper, int argument, string staff, int restLevel, int expected )
	{
		var list = StaffOf( staff );
		var actual = helper switch
		{
			"StaffOfKind" => ThemeParkIncStatistics.StaffOfKind( list, argument ),
			"StaffNotWorking" => ThemeParkIncStatistics.StaffNotWorking( list, argument ),
			"StaffTotal" => ThemeParkIncStatistics.StaffTotal( list ),
			"TiredStaff" => ThemeParkIncStatistics.TiredStaff( list, restLevel ),
			"PatrollingStaff" => ThemeParkIncStatistics.PatrollingStaff( list, argument ),
			"TrainingStaff" => ThemeParkIncStatistics.TrainingStaff( list ),
			_ => throw new ArgumentOutOfRangeException( nameof( helper ) )
		};
		Assert.AreEqual( expected, actual );
	}

	// ---------------------------------------------------------------- the attraction statistics

	private const string Mixed = "0:1:0:1:0:100:0:0:0:0:0;0:0:0:0:0:100:0:0:0:0:0;0:1:2:0:0:100:0:0:0:0:0;1:1:0:0:0:100:0:0:0:0:0;1:1:0:1:0:100:0:0:0:0:0;2:1:0:0:0:100:0:0:0:0:0;"
		+ "5:1:0:0:1:40.7:0:0:0:0:1;5:1:0:1:1:70:0:0:0:0:2;5:1:0:0:1:100:0:0:0:0:2;5:1:0:0:2:100:0:0:0:0:0;5:1:0:1:2:100:0:0:0:0:0;5:1:0:0:0x400:100:0:0:0:0:0;"
		+ "5:1:0:1:0x200:100:0:0:1:0:0;5:1:0:0:0:100:0:0:1:0:0;1:1:0:0:0:100:0:0:0:1:0;1:1:0:1:0:100:0:0:2:1:0;3:1:0:1:0x1000:66:0:0:0:0:0";

	private const string Plants = "3:1:0:1:0x1000:33:2:0:0:0:0;3:1:0:1:0x1000:33:2:1:0:0:0;3:1:0:1:0x1000:12.9:2:0:0:0:0;3:1:0:1:0:0:2:1:0:0:0;3:1:0:1:0x1000:100:2:0:0:0:0;"
		+ "3:1:0:1:0x1000:12:2:5:0:0:0;3:1:0:1:0x1000:99:1:0:0:0:0";

	[DataTestMethod]
	[DataRow( "AttractionsOfKind", 0, 0, Mixed, 2 )]
	[DataRow( "AttractionsOfKind", 0, 2, Mixed, 1 )]
	[DataRow( "AttractionsOfKind", 0, 3, Mixed, 0 )]
	[DataRow( "AttractionsOfKind", 1, 9, Mixed, 4 )]
	[DataRow( "AttractionsOfKind", 5, 0, Mixed, 8 )]
	[DataRow( "ClosedRides", 0, 0, Mixed, 1 )]
	[DataRow( "ClosedOfKind", 0, 0, Mixed, 2 )]
	[DataRow( "ClosedOfKind", 1, 0, Mixed, 2 )]
	[DataRow( "ClosedOfKind", 2, 0, Mixed, 1 )]
	[DataRow( "Relief", 0, 0, Mixed, 3 )]
	[DataRow( "ClosedRelief", 0, 0, Mixed, 2 )]
	[DataRow( "StaffRooms", 0, 0, Mixed, 2 )]
	[DataRow( "ClosedStaffRooms", 0, 0, Mixed, 1 )]
	[DataRow( "TrainingRooms", 0, 0, Mixed, 1 )]
	[DataRow( "ClosedTrainingRooms", 0, 0, Mixed, 1 )]
	[DataRow( "ResearchRooms", 0, 0, Mixed, 1 )]
	[DataRow( "Plants", 0, 0, Mixed, 1 )]
	[DataRow( "MaleRelief", 0, 0, Mixed, 1 )]
	[DataRow( "FemaleRelief", 0, 0, Mixed, 2 )]
	[DataRow( "ClosedMaleRelief", 0, 0, Mixed, 1 )]
	[DataRow( "ClosedFemaleRelief", 0, 0, Mixed, 1 )]
	[DataRow( "InfoDesks", 0, 0, Mixed, 2 )]
	[DataRow( "ClosedInfoDesks", 0, 0, Mixed, 1 )]
	[DataRow( "PhotoBooths", 0, 0, Mixed, 2 )]
	[DataRow( "ClosedPhotoBooths", 0, 0, Mixed, 1 )]
	[DataRow( "AverageToiletFilth", 0, 0, Mixed, 30 )]
	[DataRow( "AverageToiletFilth", 0, 0, "", 0 )]
	[DataRow( "FilthiestToilet", 0, 0, Mixed, 0x66 )]
	[DataRow( "FilthiestToilet", 0, 0, "5:1:0:0:1:100:0:0:0:0:0;5:1:0:0:1:100:0:0:0:0:0", 0x60 )]
	[DataRow( "FilthiestToilet", 0, 0, "", 0 )]
	[DataRow( "DyingPlants", 0, 0, Plants, 5 )]
	[DataRow( "MostWitheredDyingPlant", 0, 0, Plants, 0x62 )]
	[DataRow( "MostWitheredDyingPlant", 0, 0, "3:1:0:1:0x1000:100:2:0:0:0:0;3:1:0:1:0x1000:256:2:0:0:0:0", 0x61 )]
	[DataRow( "MostWitheredDyingPlant", 0, 0, "3:1:0:1:0x1000:100:2:0:0:0:0", 0 )]
	[DataRow( "DeadPlants", 0, 0, Plants, 2 )]
	[DataRow( "FirstDeadPlant", 0, 0, Plants, 0x61 )]
	[DataRow( "FirstDeadPlant", 0, 0, Mixed, 0 )]
	public void TheAttractionStatisticsMatchTheExecutable( string helper, int argument, int second, string attractions, int expected )
	{
		var list = AttractionsOf( attractions );
		var actual = helper switch
		{
			"AttractionsOfKind" => ThemeParkIncStatistics.AttractionsOfKind( list, argument, second ),
			"ClosedRides" => ThemeParkIncStatistics.ClosedRides( list ),
			"ClosedOfKind" => ThemeParkIncStatistics.ClosedOfKind( list, argument ),
			"Relief" => ThemeParkIncStatistics.WithFlags( list, ThemeParkIncStatistics.Relief, false ),
			"ClosedRelief" => ThemeParkIncStatistics.WithFlags( list, ThemeParkIncStatistics.Relief, true ),
			"StaffRooms" => ThemeParkIncStatistics.WithFlags( list, ThemeParkIncStatistics.StaffRoom, false ),
			"ClosedStaffRooms" => ThemeParkIncStatistics.WithFlags( list, ThemeParkIncStatistics.StaffRoom, true ),
			"TrainingRooms" => ThemeParkIncStatistics.WithFlags( list, ThemeParkIncStatistics.TrainingRoom, false ),
			"ClosedTrainingRooms" => ThemeParkIncStatistics.WithFlags( list, ThemeParkIncStatistics.TrainingRoom, true ),
			"ResearchRooms" => ThemeParkIncStatistics.WithFlags( list, ThemeParkIncStatistics.ResearchRoom, false ),
			"Plants" => ThemeParkIncStatistics.WithFlags( list, ThemeParkIncStatistics.Plant, false ),
			"MaleRelief" => ThemeParkIncStatistics.ReliefOfGender( list, 1, false ),
			"FemaleRelief" => ThemeParkIncStatistics.ReliefOfGender( list, 2, false ),
			"ClosedMaleRelief" => ThemeParkIncStatistics.ReliefOfGender( list, 1, true ),
			"ClosedFemaleRelief" => ThemeParkIncStatistics.ReliefOfGender( list, 2, true ),
			"InfoDesks" => ThemeParkIncStatistics.InfoDesks( list, false ),
			"ClosedInfoDesks" => ThemeParkIncStatistics.InfoDesks( list, true ),
			"PhotoBooths" => ThemeParkIncStatistics.PhotoBooths( list, false ),
			"ClosedPhotoBooths" => ThemeParkIncStatistics.PhotoBooths( list, true ),
			"AverageToiletFilth" => ThemeParkIncStatistics.AverageToiletFilth( list ),
			"FilthiestToilet" => ThemeParkIncStatistics.FilthiestToilet( list ),
			"DyingPlants" => ThemeParkIncStatistics.DyingPlants( list ),
			"MostWitheredDyingPlant" => ThemeParkIncStatistics.MostWitheredDyingPlant( list ),
			"DeadPlants" => ThemeParkIncStatistics.DeadPlants( list ),
			"FirstDeadPlant" => ThemeParkIncStatistics.FirstDeadPlant( list ),
			_ => throw new ArgumentOutOfRangeException( nameof( helper ) )
		};
		Assert.AreEqual( expected, actual );
	}

	// ---------------------------------------------------------------- the callbacks over given statistics

	/// <summary>
	/// The statistics and park values of a DataRow: "Name(arguments)=value" each (the helper's name as in <see cref="IThemeParkIncStatistics"/>, the arguments its native ones), plus "Max(kind)",
	/// "StaffRoomCapacity", "LifetimeVisitors", "Pool(role)" and "Litter". A routine the callback calls that the row does not give throws, as the oracle's stub does.
	/// </summary>
	internal sealed class Given( string text ) : IThemeParkIncStatistics
	{
		private readonly Dictionary<string, int> values = Parts( text ).Select( part => part.Split( '=' ) ).ToDictionary( pair => pair[0], pair => Int( pair[1] ) );

		public int this[string key] => values.TryGetValue( key, out var value ) ? value : throw new KeyNotFoundException( $"The row gives no {key}." );

		/// <summary>A given value, 0 when the row does not give it.</summary>
		public int Optional( string key ) => values.GetValueOrDefault( key );

		public int StaffOfKind( int kind ) => this[$"StaffOfKind({kind})"];
		public int StaffNotWorking( int kind ) => this[$"StaffNotWorking({kind})"];
		public int StaffTotal() => this["StaffTotal()"];
		public int TiredStaff() => this["TiredStaff()"];
		public int PatrollingStaff( int kind ) => this[$"PatrollingStaff({kind})"];
		public int TrainingStaff() => this["TrainingStaff()"];
		public int AttractionsOfKind( int kind, int minimumLevel ) => this[$"AttractionsOfKind({kind},{minimumLevel})"];
		public int ClosedRides() => this["ClosedRides()"];
		public int ClosedOfKind( int kind ) => this[$"ClosedOfKind({kind})"];
		public int WithFlags( int flags, bool closed ) => this[(flags, closed) switch
		{
			(ThemeParkIncStatistics.Relief, false) => "Relief()",
			(ThemeParkIncStatistics.Relief, true) => "ClosedRelief()",
			(ThemeParkIncStatistics.StaffRoom, false) => "StaffRooms()",
			(ThemeParkIncStatistics.StaffRoom, true) => "ClosedStaffRooms()",
			(ThemeParkIncStatistics.TrainingRoom, false) => "TrainingRooms()",
			(ThemeParkIncStatistics.TrainingRoom, true) => "ClosedTrainingRooms()",
			(ThemeParkIncStatistics.ResearchRoom, false) => "ResearchRooms()",
			(ThemeParkIncStatistics.Plant, false) => "Plants()",
			_ => throw new ArgumentOutOfRangeException( nameof( flags ) )
		}];
		public int ReliefOfGender( int gender, bool closed ) => this[(closed ? "Closed" : "") + (gender == 1 ? "MaleRelief()" : "FemaleRelief()")];
		public int InfoDesks( bool closed ) => this[closed ? "ClosedInfoDesks()" : "InfoDesks()"];
		public int PhotoBooths( bool closed ) => this[closed ? "ClosedPhotoBooths()" : "PhotoBooths()"];
		public int DyingPlants() => this["DyingPlants()"];
		public ushort MostWitheredDyingPlant() => (ushort)this["MostWitheredDyingPlant()"];
		public int DeadPlants() => this["DeadPlants()"];
		public ushort FirstDeadPlant() => (ushort)this["FirstDeadPlant()"];
		public int AverageToiletFilth() => this["AverageToiletFilth()"];
		public ushort FilthiestToilet() => (ushort)this["FilthiestToilet()"];
	}

	/// <summary>The park of a callback DataRow: the given statistics, the park door, the park's months, and a thing's type word (the thing table's <c>+0x16</c>) of 7 × thing + 3.</summary>
	internal sealed class GivenWorld( Given given, bool open, int months ) : IThemeParkIncConditionWorld
	{
		public bool ParkOpen => open;
		public uint WorldDraw() => throw new NotSupportedException();
		public int ParkAgeMonths => months;
		public uint FindPrices( int category, bool cheap, float threshold ) => throw new NotSupportedException();
		public ushort ThingType( ushort thing ) => unchecked( (ushort)(thing * 7 + 3) );
		public int Balance => throw new NotSupportedException();
		public IReadOnlyList<AdvisorLoanSlot> LoanSlots => throw new NotSupportedException();
		public bool LoanAvailable() => throw new NotSupportedException();
		public int MonthsInRed => throw new NotSupportedException();
		public ushort StrandedRideExit() => throw new NotSupportedException();
		public uint FirstHourCounter => 0;
		public IThemeParkIncStatistics Statistics => given;
		public int MaxInPark( int kind ) => given[$"Max({kind})"];
		public int StaffRoomCapacity => given["StaffRoomCapacity"];
		public int LifetimeVisitors => given["LifetimeVisitors"];
		public bool PoolHasCandidate( ThemeParkIncStaffRole role ) => given.Optional( $"Pool({(int)role})" ) != 0;
		public int LitterPercent => given["Litter"];
	}

	/// <summary>The scorer of a DataRow: "Key value" lines of Advisor.sam, ';' between them.</summary>
	internal static ThemeParkIncAdvisorSettings Words( string text ) => ThemeParkIncAdvisorSettings.Bind( Encoding.ASCII.GetBytes( string.Join( "\n", Parts( text ) ) + "\n" ) );

	/// <summary>Runs one P6 callback the way <see cref="ThemeParkIncAdvisor"/> does, the locate words starting at 0.</summary>
	internal static (int Score, int Locate, int LocateData) Run( uint callback, string statistics, string words, int tool, bool open, int months )
	{
		var call = new ThemeParkIncConditionCall( new GivenWorld( new Given( statistics ), open, months ), Words( words ), tool, 0, 0 );
		return (ThemeParkIncConditions.Rows[callback]( call ), call.Locate, call.LocateData);
	}

	private const string Filter = "GeneralAdvisor.UISelectionModeMessageFilter 1;";

	[DataTestMethod]
	// Lots: staff above the rides plus the fudge
	[DataRow( 0x40B73Fu, "AttractionsOfKind(0,0)=3;StaffOfKind(5)=5", Filter + "LotsHandyman.FudgeFactor 1;LotsHandyman.Score 25", 0, true, 0, 25, 0, 0 )]
	[DataRow( 0x40B73Fu, "AttractionsOfKind(0,0)=3;StaffOfKind(5)=4", Filter + "LotsHandyman.FudgeFactor 1;LotsHandyman.Score 25", 0, true, 0, 0, 0, 0 )]
	[DataRow( 0x40B73Fu, "AttractionsOfKind(0,0)=3;StaffOfKind(5)=9", Filter + "LotsHandyman.FudgeFactor 1;LotsHandyman.Score 25", 2, true, 0, 0, 0, 0 )]
	[DataRow( 0x40B73Fu, "AttractionsOfKind(0,0)=3;StaffOfKind(5)=9", "LotsHandyman.FudgeFactor 1;LotsHandyman.Score 25", 0, true, 0, 0, 0, 0 )]
	[DataRow( 0x40638Eu, "AttractionsOfKind(0,0)=0;StaffOfKind(8)=1", Filter + "LotsResearchers.FudgeFactor 0;LotsResearchers.Score 31", 0, false, 0, 31, 0, 0 )]
	[DataRow( 0x4016AEu, "AttractionsOfKind(0,0)=2;StaffOfKind(4)=1", Filter + "LotsMechanics.FudgeFactor -2;LotsMechanics.Score 33", 0, true, 0, 33, 0, 0 )]
	// Max: the count equal to the park maximum, unless the maximum is MoreThan
	[DataRow( 0x40B410u, "Max(5)=30;StaffOfKind(5)=30", Filter + "MaxHandymen.MoreThan 10;MaxHandymenV2.Score 80;MaxHandymen.Score 7", 0, true, 0, 80, 0, 0 )]
	[DataRow( 0x40B410u, "Max(5)=30;StaffOfKind(5)=31", Filter + "MaxHandymen.MoreThan 10;MaxHandymenV2.Score 80", 0, true, 0, 0, 0, 0 )]
	[DataRow( 0x40B843u, "Max(8)=10;StaffOfKind(8)=10", Filter + "MaxResearchers.MoreThan 10;MaxResearchersV2.Score 80", 0, true, 0, 0, 0, 0 )]
	[DataRow( 0x408729u, "Max(7)=15;StaffOfKind(7)=15", Filter + "MaxGuards.MoreThan 10;MaxGuardsV2.Score 81", 0, true, 0, 81, 0, 0 )]
	[DataRow( 0x40864Du, "Max(20)=30;StaffOfKind(20)=30", Filter + "MaxGardenersV2.Score 82", 0, true, 0, 82, 0, 0 )]
	[DataRow( 0x40864Du, "Max(20)=30;StaffOfKind(20)=29", Filter + "MaxGardenersV2.Score 82", 0, true, 0, 0, 0, 0 )]
	// LotsGardeners: gardeners per plant at least the ratio, an infinity for no plant
	[DataRow( 0x4027FCu, "Plants()=2;StaffOfKind(20)=10", Filter + "LotsGardeners.MinimumNumberOfGardeners 5;LotsGardeners.Ratio 5;LotsGardeners.Score 150", 0, true, 0, 150, 0, 0 )]
	[DataRow( 0x4027FCu, "Plants()=3;StaffOfKind(20)=14", Filter + "LotsGardeners.MinimumNumberOfGardeners 5;LotsGardeners.Ratio 5;LotsGardeners.Score 150", 0, true, 0, 0, 0, 0 )]
	[DataRow( 0x4027FCu, "Plants()=0;StaffOfKind(20)=5", Filter + "LotsGardeners.MinimumNumberOfGardeners 5;LotsGardeners.Ratio 5;LotsGardeners.Score 150", 0, true, 0, 150, 0, 0 )]
	[DataRow( 0x4027FCu, "Plants()=0;StaffOfKind(20)=4", Filter + "LotsGardeners.MinimumNumberOfGardeners 5;LotsGardeners.Ratio 5;LotsGardeners.Score 150", 0, true, 0, 0, 0, 0 )]
	[DataRow( 0x4027FCu, "Plants()=0;StaffOfKind(20)=0", Filter + "LotsGardeners.MinimumNumberOfGardeners 0;LotsGardeners.Ratio 5;LotsGardeners.Score 150", 0, true, 0, 150, 0, 0 )]
	// the plant rows
	[DataRow( 0x405786u, "StaffOfKind(20)=0;DyingPlants()=1;MostWitheredDyingPlant()=0x61", "PlantsDyingNoGardeners.Score 150", 0, true, 0, 150, 0x61, 0x2AA )]
	[DataRow( 0x405786u, "StaffOfKind(20)=0;DyingPlants()=1;MostWitheredDyingPlant()=0", "PlantsDyingNoGardeners.Score 150", 0, true, 0, 0, 0, 0 )]
	[DataRow( 0x405786u, "StaffOfKind(20)=1", "PlantsDyingNoGardeners.Score 150", 0, true, 0, 0, 0, 0 )]
	[DataRow( 0x405786u, "StaffOfKind(20)=0;DyingPlants()=2", "PlantsDyingNoGardeners.Score 150", 0, true, 0, 0, 0, 0 )]
	[DataRow( 0x40CC93u, "StaffOfKind(20)=2;StaffNotWorking(20)=0;DyingPlants()=1;MostWitheredDyingPlant()=0x70", "PlantsDyingBusyGardeners.Score 151", 0, true, 0, 151, 0x70, 0x313 )]
	[DataRow( 0x40CC93u, "StaffOfKind(20)=2;StaffNotWorking(20)=1", "PlantsDyingBusyGardeners.Score 151", 0, true, 0, 0, 0, 0 )]
	[DataRow( 0x40CC93u, "StaffOfKind(20)=0", "PlantsDyingBusyGardeners.Score 151", 0, true, 0, 0, 0, 0 )]
	[DataRow( 0x40A20Eu, "StaffOfKind(20)=0;DyingPlants()=3;MostWitheredDyingPlant()=0x62", "PlantsLotsdyingNoGardeners.Score 152;PlantsLotsdyingNoGardeners.HigherPctThanThis 99", 0, true, 0, 152,
		0x62, 0x2B1 )]
	[DataRow( 0x40A20Eu, "StaffOfKind(20)=0;DyingPlants()=1", "PlantsLotsdyingNoGardeners.Score 152", 0, true, 0, 0, 0, 0 )]
	[DataRow( 0x40A3D0u, "StaffOfKind(20)=1;StaffNotWorking(20)=0;DyingPlants()=2;MostWitheredDyingPlant()=0x63", "PlantsLotsdyingBusyGardeners.Score 153", 0, true, 0, 153, 0x63, 0x2B8 )]
	[DataRow( 0x401271u, "DeadPlants()=2;FirstDeadPlant()=0x64", "PlantDie.Score 77", 0, true, 0, 77, 0x64, 0x2BF )]
	[DataRow( 0x401271u, "DeadPlants()=0", "PlantDie.Score 77", 0, true, 0, 0, 0, 0 )]
	[DataRow( 0x401271u, "DeadPlants()=1;FirstDeadPlant()=0", "PlantDie.Score 77", 0, true, 0, 0, 0, 0 )]
	// the dirty toilets: the locate word is written before the filth tests
	[DataRow( 0x40AFBFu, "StaffOfKind(5)=0;FilthiestToilet()=0x66;AverageToiletFilth()=40", Filter
		+ "FeaturesDirtyToilets1.FilthierThan 30;FeaturesDirtyToilets3.FilthierThan 60;FeaturesDirtyToilets1.PointsPerFilthPct 3", 0, true, 0, 120, 0x66, 0 )]
	[DataRow( 0x40AFBFu, "StaffOfKind(5)=0;FilthiestToilet()=0x66;AverageToiletFilth()=61", Filter
		+ "FeaturesDirtyToilets1.FilthierThan 30;FeaturesDirtyToilets3.FilthierThan 60;FeaturesDirtyToilets1.PointsPerFilthPct 3", 0, true, 0, 0, 0x66, 0 )]
	[DataRow( 0x40AFBFu, "StaffOfKind(5)=0;FilthiestToilet()=0x66;AverageToiletFilth()=29", Filter
		+ "FeaturesDirtyToilets1.FilthierThan 30;FeaturesDirtyToilets3.FilthierThan 60;FeaturesDirtyToilets1.PointsPerFilthPct 3", 0, true, 0, 0, 0x66, 0 )]
	[DataRow( 0x40AFBFu, "StaffOfKind(5)=0;FilthiestToilet()=0", Filter + "FeaturesDirtyToilets1.FilthierThan 30", 0, true, 0, 0, 0, 0 )]
	[DataRow( 0x40AFBFu, "StaffOfKind(5)=1", Filter + "FeaturesDirtyToilets1.FilthierThan 30", 0, true, 0, 0, 0, 0 )]
	[DataRow( 0x40AFBFu, "StaffOfKind(5)=0", Filter + "FeaturesDirtyToilets1.FilthierThan 30", 0, false, 0, 0, 0, 0 )]
	[DataRow( 0x40C716u, "StaffOfKind(5)=2;FilthiestToilet()=0x67;AverageToiletFilth()=50", Filter
		+ "FeaturesDirtyToilets2.FilthierThan 40;FeaturesDirtyToilets4.FilthierThan 70;FeaturesDirtyToilets1.PointsPerFilthPct 3;FeaturesDirtyToilets2.PointsPerFilthPct 9", 0, true, 0, 150, 0x67, 0 )]
	[DataRow( 0x40B4C9u, "StaffOfKind(5)=0;FilthiestToilet()=0x68;AverageToiletFilth()=95", "FeaturesDirtyToilets3.FilthierThan 60;FeaturesDirtyToilets3.PointsPerFilthPct 4", 2, true, 0, 380,
		0x68, 0 )]
	[DataRow( 0x405AF6u, "StaffOfKind(5)=1;FilthiestToilet()=0x69;AverageToiletFilth()=70", "FeaturesDirtyToilets4.FilthierThan 70;FeaturesDirtyToilets4.PointsPerFilthPct 5", 0, true, 0, 350,
		0x69, 0 )]
	[DataRow( 0x405AF6u, "StaffOfKind(5)=0", "FeaturesDirtyToilets4.FilthierThan 70", 0, true, 0, 0, 0, 0 )]
	[DataRow( 0x40BF69u, "", Filter + "FeaturesNotEnoughToilets.AverageQueueLongerThan 0;FeaturesNotEnoughToilets.Score 99", 0, true, 0, 0, 0, 0 )]
	// the closures
	[DataRow( 0x40AE70u, "AttractionsOfKind(0,0)=10;ClosedRides()=3", Filter + "RidesClosed.AtLeastThisManyRides 4;RidesClosed.MoreThanThisPercentClosed 25;RidesClosed.Score 60", 0, true, 0, 60, 0, 0 )]
	[DataRow( 0x40AE70u, "AttractionsOfKind(0,0)=8;ClosedRides()=2", Filter + "RidesClosed.AtLeastThisManyRides 4;RidesClosed.MoreThanThisPercentClosed 25;RidesClosed.Score 60", 0, true, 0, 0, 0, 0 )]
	[DataRow( 0x40AE70u, "AttractionsOfKind(0,0)=3", Filter + "RidesClosed.AtLeastThisManyRides 4;RidesClosed.MoreThanThisPercentClosed 25;RidesClosed.Score 60", 0, true, 0, 0, 0, 0 )]
	[DataRow( 0x40AE70u, "AttractionsOfKind(0,0)=0", Filter + "RidesClosed.AtLeastThisManyRides -1;RidesClosed.Score 60", 0, true, 0, 0, 0, 0 )]
	[DataRow( 0x40653Cu, "AttractionsOfKind(1,0)=3;ClosedOfKind(1)=1", Filter + "ShopsClosed.MoreThanThisPercentClosed 32;ShopsClosed.Score 61", 0, true, 0, 61, 0, 0 )]
	[DataRow( 0x40653Cu, "AttractionsOfKind(1,0)=0", Filter + "ShopsClosed.MoreThanThisPercentClosed -5;ShopsClosed.Score 61", 0, true, 0, 0, 0, 0 )]
	[DataRow( 0x4090CFu, "AttractionsOfKind(2,0)=4;ClosedOfKind(2)=1", Filter + "SideshowsClosed.MoreThanThisPercentClosed 25;SideshowsClosed.Score 62", 0, true, 0, 0, 0, 0 )]
	[DataRow( 0x404FD9u, "Relief()=2;ClosedRelief()=2", Filter + "ToiletsClosed.MoreThanThisPercentClosed 50;ToiletsClosed.Score 63", 0, true, 0, 63, 0, 0 )]
	[DataRow( 0x40529Fu, "ClosedOfKind(0)=0;AttractionsOfKind(0,0)=0", "RidesClosed.AllScore 64", 2, true, 0, 64, 0, 0 )]
	[DataRow( 0x40529Fu, "ClosedOfKind(0)=3;AttractionsOfKind(0,0)=2", "RidesClosed.AllScore 64", 0, true, 0, 0, 0, 0 )]
	[DataRow( 0x40529Fu, "ClosedOfKind(0)=0;AttractionsOfKind(0,0)=0", "RidesClosed.AllScore 64", 0, false, 0, 0, 0, 0 )]
	[DataRow( 0x4027D9u, "ClosedOfKind(1)=2;AttractionsOfKind(1,0)=2", "ShopsClosed.AllScore 65", 0, true, 0, 65, 0, 0 )]
	[DataRow( 0x40762Bu, "ClosedOfKind(2)=1;AttractionsOfKind(2,0)=2", "SideshowsClosed.AllScore 66", 0, true, 0, 0, 0, 0 )]
	[DataRow( 0x40CC20u, "Relief()=1;ClosedRelief()=1", "ToiletsClosed.AllScore 67", 0, true, 0, 67, 0, 0 )]
	[DataRow( 0x40AE7Fu, "MaleRelief()=2;ClosedMaleRelief()=2", "ToiletsClosed.AllMScore 68;ToiletsClosed.AllFScore 69", 0, true, 0, 68, 0, 0 )]
	[DataRow( 0x40A6AFu, "FemaleRelief()=2;ClosedFemaleRelief()=2", "ToiletsClosed.AllMScore 68;ToiletsClosed.AllFScore 69", 0, true, 0, 69, 0, 0 )]
	[DataRow( 0x40A493u, "InfoDesks()=3;ClosedInfoDesks()=3", "InfoKiosks.MinimumNumber 2;InfoKiosks.PercentageClosed 98;InfoKiosks.Score 70", 0, true, 0, 70, 0, 0 )]
	[DataRow( 0x40A493u, "InfoDesks()=3;ClosedInfoDesks()=3", "InfoKiosks.MinimumNumber 2;InfoKiosks.PercentageClosed 99;InfoKiosks.Score 70", 0, true, 0, 0, 0, 0 )]
	[DataRow( 0x40A493u, "InfoDesks()=2;ClosedInfoDesks()=2", "InfoKiosks.MinimumNumber 2;InfoKiosks.PercentageClosed 0;InfoKiosks.Score 70", 0, true, 0, 0, 0, 0 )]
	[DataRow( 0x406064u, "InfoDesks()=2;ClosedInfoDesks()=2", "InfoKiosksAllClosed.Score 71", 0, true, 0, 71, 0, 0 )]
	[DataRow( 0x406064u, "InfoDesks()=0;ClosedInfoDesks()=0", "InfoKiosksAllClosed.Score 71", 0, true, 0, 0, 0, 0 )]
	[DataRow( 0x40C333u, "PhotoBooths()=7;ClosedPhotoBooths()=2", "PhotoBooths.MinimumNumber 1;PhotoBooths.PercentageClosed 27;PhotoBooths.Score 72", 0, true, 0, 72, 0, 0 )]
	// the staff and training rooms
	[DataRow( 0x4075AEu, "StaffRooms()=4;ClosedStaffRooms()=1;StaffTotal()=10;StaffRoomCapacity=4", "StaffroomsClosed.MoreThanThisNumber 3;StaffroomsClosed.MoreThanThisPercentClosed 10;StaffroomsClosed.Score 150",
		0, true, 0, 150, 0, 0 )]
	[DataRow( 0x4075AEu, "StaffRooms()=4;ClosedStaffRooms()=1;StaffTotal()=12;StaffRoomCapacity=4", "StaffroomsClosed.MoreThanThisNumber 3;StaffroomsClosed.MoreThanThisPercentClosed 10;StaffroomsClosed.Score 150",
		0, true, 0, 0, 0, 0 )]
	[DataRow( 0x4075AEu, "StaffRooms()=2;ClosedStaffRooms()=1;StaffTotal()=0;StaffRoomCapacity=4", "StaffroomsClosed.MoreThanThisNumber 3;StaffroomsClosed.Score 150", 0, true, 0, 0, 0, 0 )]
	[DataRow( 0x40376Fu, "StaffRooms()=3;ClosedStaffRooms()=3", "StaffroomsAllClosed.Score 200", 0, true, 0, 200, 0, 0 )]
	[DataRow( 0x40376Fu, "StaffRooms()=0;ClosedStaffRooms()=0", "StaffroomsAllClosed.Score 200", 0, true, 0, 0, 0, 0 )]
	[DataRow( 0x40293Cu, "TrainingRooms()=0;ClosedTrainingRooms()=0;TrainingStaff()=1", "", 0, true, 0, 10_000, 0, 0 )]
	[DataRow( 0x40293Cu, "TrainingRooms()=2;ClosedTrainingRooms()=1", "", 0, true, 0, 0, 0, 0 )]
	[DataRow( 0x40293Cu, "TrainingRooms()=1;ClosedTrainingRooms()=1;TrainingStaff()=0", "", 0, true, 0, 0, 0, 0 )]
	[DataRow( 0x403CECu, "TiredStaff()=4;StaffTotal()=10", "NeedStaffRoom.PctOfStaffTired 30;NeedStaffRoom.Score 140", 0, true, 3, 140, 0, 0 )]
	[DataRow( 0x403CECu, "TiredStaff()=3;StaffTotal()=10", "NeedStaffRoom.PctOfStaffTired 30;NeedStaffRoom.Score 140", 0, true, 3, 0, 0, 0 )]
	[DataRow( 0x403CECu, "TiredStaff()=9;StaffTotal()=10", "NeedStaffRoom.PctOfStaffTired 30;NeedStaffRoom.Score 140", 0, true, 2, 0, 0, 0 )]
	[DataRow( 0x403CECu, "TiredStaff()=0;StaffTotal()=0", "NeedStaffRoom.PctOfStaffTired -1;NeedStaffRoom.Score 140", 0, true, 9, 0, 0, 0 )]
	[DataRow( 0x4019F1u, "LifetimeVisitors=40;StaffTotal()=0", Filter + "HireStaffGeneral.MinVisitorsEver 40;HireStaffGeneral.Score 120", 0, true, 0, 120, 0, 0 )]
	[DataRow( 0x4019F1u, "LifetimeVisitors=39;StaffTotal()=0", Filter + "HireStaffGeneral.MinVisitorsEver 40;HireStaffGeneral.Score 120", 0, true, 0, 0, 0, 0 )]
	[DataRow( 0x4019F1u, "LifetimeVisitors=40;StaffTotal()=1", Filter + "HireStaffGeneral.MinVisitorsEver 40;HireStaffGeneral.Score 120", 0, true, 0, 0, 0, 0 )]
	[DataRow( 0x4019F1u, "LifetimeVisitors=40;StaffTotal()=0", Filter + "HireStaffGeneral.MinVisitorsEver 40;HireStaffGeneral.Score 120", 0, false, 0, 0, 0, 0 )]
	[DataRow( 0x402EF0u, "StaffTotal()=9;PatrollingStaff(0)=0", Filter + "SetPatrolsGeneral.MinStaffForMessage 8;SetPatrolsGeneral.Score 50", 0, true, 0, 50, 0, 0 )]
	[DataRow( 0x402EF0u, "StaffTotal()=9;PatrollingStaff(0)=1", Filter + "SetPatrolsGeneral.MinStaffForMessage 8;SetPatrolsGeneral.Score 50", 0, true, 0, 0, 0, 0 )]
	[DataRow( 0x402EF0u, "StaffTotal()=8", Filter + "SetPatrolsGeneral.MinStaffForMessage 8;SetPatrolsGeneral.Score 50", 0, true, 0, 0, 0, 0 )]
	[DataRow( 0x40BE6Au, "", Filter + "StaffroomsTooFar.StaffroomRadius 10;StaffroomsTooFar.MoreThanThisPercentNotCovered 30;StaffroomsTooFar.Score 150", 0, true, 0, 0, 0, 0 )]
	[DataRow( 0x40BE6Au, "", Filter + "StaffroomsTooFar.StaffroomRadius 10;StaffroomsTooFar.MoreThanThisPercentNotCovered -1;StaffroomsTooFar.Score 150", 0, true, 0, 150, 0, 0 )]
	// the park door and the hire pool
	[DataRow( 0x40AACEu, "AttractionsOfKind(0,0)=0;AttractionsOfKind(2,0)=0", Filter + "ClosePark.Score 90", 0, true, 0, 90, 0, 0 )]
	[DataRow( 0x40AACEu, "AttractionsOfKind(0,0)=0;AttractionsOfKind(2,0)=1", Filter + "ClosePark.Score 90", 0, true, 0, 0, 0, 0 )]
	[DataRow( 0x40AACEu, "AttractionsOfKind(0,0)=0;AttractionsOfKind(2,0)=0", Filter + "ClosePark.Score 90", 0, false, 0, 0, 0, 0 )]
	[DataRow( 0x40153Cu, "StaffOfKind(5)=0;Pool(0)=1;Litter=12", Filter + "StaffHireHandymen1.ScorePerLitterPoint 5;StaffHireHandymen1.LitterPointCutoffLow 10;StaffHireHandymen1.LitterPointCutoffHigh 20",
		0, true, 0, 50, 0, 0 )]
	[DataRow( 0x40153Cu, "StaffOfKind(5)=0;Pool(0)=1;Litter=21", Filter + "StaffHireHandymen1.ScorePerLitterPoint 5;StaffHireHandymen1.LitterPointCutoffLow 10;StaffHireHandymen1.LitterPointCutoffHigh 20",
		0, true, 0, 0, 0, 0 )]
	[DataRow( 0x40153Cu, "StaffOfKind(5)=0;Pool(0)=1;Litter=1", Filter + "StaffHireHandymen1.ScorePerLitterPoint 5;StaffHireHandymen1.LitterPointCutoffLow 10;StaffHireHandymen1.LitterPointCutoffHigh 20",
		0, true, 0, -5, 0, 0 )]
	[DataRow( 0x40153Cu, "StaffOfKind(5)=0;Pool(1)=1", Filter + "StaffHireHandymen1.ScorePerLitterPoint 5", 0, true, 0, 0, 0, 0 )]
	[DataRow( 0x4061A9u, "StaffOfKind(5)=0;Pool(0)=1;Litter=30", "StaffHireHandymen2.ScorePerLitterPoint 6;StaffHireHandymen2.LitterPointCutoffLow 20", 2, true, 0, 160, 0, 0 )]
	[DataRow( 0x4061A9u, "StaffOfKind(5)=0;Pool(0)=1;Litter=19", "StaffHireHandymen2.ScorePerLitterPoint 6;StaffHireHandymen2.LitterPointCutoffLow 20", 0, true, 0, 0, 0, 0 )]
	[DataRow( 0x4061A9u, "StaffOfKind(5)=1", "StaffHireHandymen2.ScorePerLitterPoint 6", 0, true, 0, 0, 0, 0 )]
	public void TheFacilityRowsScoreTheirStatistics( uint callback, string statistics, string words, int tool, bool open, int months, int expected, int locate, int locateData ) =>
		Assert.AreEqual( (expected, locate, locateData), Run( callback, statistics, words, tool, open, months ) );

	[TestMethod]
	public void EveryPortedCallbackIsAScanRowsCallback()
	{
		var scan = ThemeParkIncAdvisorTable.Shipped.Descriptors.Where( row => row.Scan ).Select( row => row.Callback ).ToHashSet();
		foreach ( var callback in ThemeParkIncConditions.Rows.Keys )
			Assert.IsTrue( scan.Contains( callback ), $"{callback:X} is no scan row's callback" );
	}
}
