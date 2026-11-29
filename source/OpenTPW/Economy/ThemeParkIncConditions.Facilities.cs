namespace OpenTPW;

/// <summary>
/// One evaluation of a P6 score callback (docs/reverse/TPI-ADVISOR.md §10.7): the park, the scorer and the tool mode it reads, and the scorer's locate words (<c>+4</c>, <c>+8</c>) as the callback leaves
/// them (they start as the scorer holds them: a callback that writes neither leaves them as they are).
/// </summary>
internal sealed class ThemeParkIncConditionCall( IThemeParkIncConditionWorld world, ThemeParkIncAdvisorSettings settings, int toolMode, ushort locate, int locateData )
{
	public IThemeParkIncConditionWorld World { get; } = world;
	private IThemeParkIncStatistics? statistics;

	/// <summary>The statistics, taken once for the evaluation (the lists stand still while a callback runs).</summary>
	public IThemeParkIncStatistics Statistics => statistics ??= World.Statistics;
	public ThemeParkIncAdvisorSettings Settings { get; } = settings;
	public int ToolMode { get; } = toolMode;
	public ushort Locate { get; set; } = locate;
	public int LocateData { get; set; } = locateData;

	/// <summary>The scorer word at <paramref name="offset"/>.</summary>
	public int Word( int offset ) => Settings.Word( offset );

	/// <summary>The tool-mode filter (<c>0x71C380</c>, or its inline copy).</summary>
	public bool Filter => ThemeParkIncConditions.Filter( Settings, ToolMode );

	/// <summary>Names a thing in the locate words: the thing (<c>+4</c>) and its type word (<c>+8</c>, the thing table's <c>+0x16</c> zero-extended).</summary>
	public void Name( ushort thing )
	{
		Locate = thing;
		LocateData = World.ThingType( thing );
	}
}

/// <summary>The P6 score callbacks over the park's attractions and staff (docs/reverse/TPI-ADVISOR.md §10.7).</summary>
internal static partial class ThemeParkIncConditions
{
	/// <summary>The P6 callbacks by thunk (the descriptor's <c>+0x10</c>).</summary>
	internal static readonly IReadOnlyDictionary<uint, Func<ThemeParkIncConditionCall, int>> Rows = BuildRows();

	private static Dictionary<uint, Func<ThemeParkIncConditionCall, int>> BuildRows()
	{
		var rows = new Dictionary<uint, Func<ThemeParkIncConditionCall, int>>();
		AddFacilityRows( rows );
		return rows;
	}

	private static void AddFacilityRows( Dictionary<uint, Func<ThemeParkIncConditionCall, int>> rows )
	{
		// the Lots rows 0x68..0x6C (thunks 0x40B73F, 0x406BAE, 0x4016AE, 0x4025BD, 0x40638E: bodies 0x720530, 0x7205C0, 0x720650, 0x7206E0, 0x720770), one shape over the kind and two scorer words
		foreach ( var (thunk, kind, fudge) in new[] { (0x40B73Fu, 5, 0x4D4), (0x406BAEu, 6, 0x4DC), (0x4016AEu, 4, 0x4E4), (0x4025BDu, 7, 0x4EC), (0x40638Eu, 8, 0x4F4) } )
			rows[thunk] = call => LotsOfStaff( call, kind, fudge );
		// the Max rows 0x6E..0x72 (thunks 0x40B410, 0x40A5BF, 0x405858, 0x408729, 0x40B843: bodies 0x7208E0, 0x7209B0, 0x720A80, 0x720B50, 0x720C20)
		foreach ( var (thunk, kind, moreThan) in new[] { (0x40B410u, 5, 0x500), (0x40A5BFu, 6, 0x50C), (0x405858u, 4, 0x518), (0x408729u, 7, 0x524), (0x40B843u, 8, 0x530) } )
			rows[thunk] = call => MaxOfStaff( call, kind, moreThan );
		rows[0x40864D] = MaxGardeners;
		rows[0x4027FC] = LotsGardeners;
		// the plant rows 0x117..0x11A (thunks 0x405786, 0x40CC93, 0x40A20E, 0x40A3D0: bodies 0x723470, 0x723540, 0x723630, 0x723700)
		rows[0x405786] = call => PlantsDying( call, busy: false, lots: false, 0x83C );
		rows[0x40CC93] = call => PlantsDying( call, busy: true, lots: false, 0x840 );
		rows[0x40A20E] = call => PlantsDying( call, busy: false, lots: true, 0x848 );
		rows[0x40A3D0] = call => PlantsDying( call, busy: true, lots: true, 0x850 );
		rows[0x401271] = PlantDie;
		// the dirty toilet rows 0x52..0x55 (thunks 0x40AFBF, 0x40C716, 0x40B4C9, 0x405AF6: bodies 0x71F780, 0x71F8A0, 0x71F9C0, 0x71FAA0)
		rows[0x40AFBF] = call => DirtyToilets( call, filtered: true, handymen: false, 0x438, 0x448, 0x43C );
		rows[0x40C716] = call => DirtyToilets( call, filtered: true, handymen: true, 0x440, 0x450, 0x43C );
		rows[0x40B4C9] = call => DirtyToilets( call, filtered: false, handymen: false, 0x448, null, 0x44C );
		rows[0x405AF6] = call => DirtyToilets( call, filtered: false, handymen: true, 0x450, null, 0x454 );
		rows[0x40BF69] = FeaturesNotEnoughToilets;
		// the closure rows
		rows[0x40AE70] = RidesClosed;
		rows[0x40653C] = call => ClosedShare( call, call.Statistics.AttractionsOfKind( 1, 0 ), () => call.Statistics.ClosedOfKind( 1 ), 0x700, 0x704 );
		rows[0x4090CF] = call => ClosedShare( call, call.Statistics.AttractionsOfKind( 2, 0 ), () => call.Statistics.ClosedOfKind( 2 ), 0x70C, 0x710 );
		rows[0x404FD9] = call => ClosedShare( call, call.Statistics.WithFlags( ThemeParkIncStatistics.Relief, false ), () => call.Statistics.WithFlags( ThemeParkIncStatistics.Relief, true ), 0x718,
			0x71C );
		rows[0x40529F] = call => AllClosed( call, call.Statistics.ClosedOfKind( 0 ), () => call.Statistics.AttractionsOfKind( 0, 0 ), 0x6FC );
		rows[0x4027D9] = call => AllClosed( call, call.Statistics.ClosedOfKind( 1 ), () => call.Statistics.AttractionsOfKind( 1, 0 ), 0x708 );
		rows[0x40762B] = call => AllClosed( call, call.Statistics.ClosedOfKind( 2 ), () => call.Statistics.AttractionsOfKind( 2, 0 ), 0x714 );
		rows[0x40CC20] = call => AllClosed( call, call.Statistics.WithFlags( ThemeParkIncStatistics.Relief, false ), () => call.Statistics.WithFlags( ThemeParkIncStatistics.Relief, true ), 0x720 );
		rows[0x40AE7F] = call => AllClosed( call, call.Statistics.ReliefOfGender( 1, false ), () => call.Statistics.ReliefOfGender( 1, true ), 0x728 );
		rows[0x40A6AF] = call => AllClosed( call, call.Statistics.ReliefOfGender( 2, false ), () => call.Statistics.ReliefOfGender( 2, true ), 0x724 );
		rows[0x40A493] = call => ClosedKiosks( call, call.Statistics.InfoDesks( false ), call.Statistics.InfoDesks( true ), 0x7D4 );
		rows[0x406064] = InfoKiosksAllClosed;
		rows[0x40C333] = call => ClosedKiosks( call, call.Statistics.PhotoBooths( false ), call.Statistics.PhotoBooths( true ), 0x7C8 );
		// the staff room and training rows
		rows[0x4075AE] = StaffroomsClosed;
		rows[0x40376F] = StaffroomsAllClosed;
		rows[0x40293C] = TrainingRoomsClosed;
		rows[0x403CEC] = NeedStaffRoom;
		rows[0x4019F1] = HireStaffGeneral;
		rows[0x402EF0] = SetPatrolsGeneral;
		rows[0x40BE6A] = StaffroomsTooFar;
		rows[0x40AACE] = ClosePark;
		rows[0x40153C] = call => HireHandymenForLitter( call, filtered: true );
		rows[0x4061A9] = call => HireHandymenForLitter( call, filtered: false );
	}

	// [BIN:TPI-EXE:0x720530 Lots staff] the inline tool-mode filter; n = 0x5B5590(0, 0) (the rides) + FudgeFactor (32 bits); 0x5B2DB0(kind) above n (signed jle to the 0 exit) answers the Score after it,
	// else 0. Lots<Role>.FudgeFactor at +0x4D4, +0x4DC, +0x4E4, +0x4EC, +0x4F4 and Score 4 bytes after each
	private static int LotsOfStaff( ThemeParkIncConditionCall call, int kind, int fudge )
	{
		if ( !call.Filter )
			return 0;
		var rides = unchecked( call.Statistics.AttractionsOfKind( 0, 0 ) + call.Word( fudge ) );
		return call.Statistics.StaffOfKind( kind ) > rides ? call.Word( fudge + 4 ) : 0;
	}

	// [BIN:TPI-EXE:0x7208E0 Max staff] the inline filter; StaffPoolInfo.Max<Role>InPark (0xA021FC handymen, 0xA02204 entertainers, 0xA02200 mechanics, 0xA02208 guards, 0xA0220C researchers) equal to
	// Max<Role>.MoreThan answers 0 (0x72090B je); else 0x5B2DB0(kind) equal to the cap answers Max<Role>V2.Score (MoreThan + 8), else 0; Max<Role>.Score is not read
	private static int MaxOfStaff( ThemeParkIncConditionCall call, int kind, int moreThan )
	{
		if ( !call.Filter )
			return 0;
		var cap = call.World.MaxInPark( kind );
		if ( cap == call.Word( moreThan ) )
			return 0;
		return call.Statistics.StaffOfKind( kind ) == cap ? call.Word( moreThan + 8 ) : 0;
	}

	// [BIN:TPI-EXE:0x724E20 MaxGardenersV2] 0x71C380; 0x5B2DB0(0x14) equal to StaffPoolInfo.MaxGardenersInPark (0xA02210) answers MaxGardenersV2.Score (+0x7E4), else 0
	private static int MaxGardeners( ThemeParkIncConditionCall call ) =>
		call.Filter && call.Statistics.StaffOfKind( 0x14 ) == call.World.MaxInPark( 0x14 ) ? call.Word( 0x7E4 ) : 0;

	// [BIN:TPI-EXE:0x723810 LotsGardeners] 0x71C380; p = 0x5B4450 (the plants), g = 0x5B2DB0(0x14); g below MinimumNumberOfGardeners (+0x858, signed jl) answers 0; fild g, fidiv p (one rounding to a single;
	// p 0 gives an infinity, the exception masked); fild Ratio (+0x85C), fcompp, test ah, 0x41: Ratio below or equal to the quotient, or unordered, answers LotsGardeners.Score (+0x860), else 0
	private static int LotsGardeners( ThemeParkIncConditionCall call )
	{
		if ( !call.Filter )
			return 0;
		var plants = call.Statistics.WithFlags( ThemeParkIncStatistics.Plant, false );
		var gardeners = call.Statistics.StaffOfKind( 0x14 );
		if ( gardeners < call.Word( 0x858 ) )
			return 0;
		var share = ThemeParkIncX87.Quotient( gardeners, plants );
		return !((double)call.Word( 0x85C ) > share) ? call.Word( 0x860 ) : 0;
	}

	// [BIN:TPI-EXE:0x723470 PlantsDyingNoGardeners] 0x5B2DB0(0x14) above 0 (signed jle) answers 0; 0x5B44E0 not 1 answers 0; h = 0x5B4570; h 0 answers 0; +4 = h, +8 = the thing's +0x16; the Score
	// (+0x83C). [BIN:TPI-EXE:0x723540 PlantsDyingBusyGardeners] no gardener answers 0, one not working (0x5B2E70 above 0) answers 0, then the same (+0x840). [BIN:TPI-EXE:0x723630 PlantsLotsdying]
	// 0x7236xx and 0x723700: the dying plants above 1 (signed jg) instead (+0x848, +0x850); their HigherPctThanThis words are not read
	private static int PlantsDying( ThemeParkIncConditionCall call, bool busy, bool lots, int score )
	{
		var gardeners = call.Statistics.StaffOfKind( 0x14 );
		if ( busy ? gardeners == 0 || call.Statistics.StaffNotWorking( 0x14 ) > 0 : gardeners > 0 )
			return 0;
		var dying = call.Statistics.DyingPlants();
		if ( lots ? dying <= 1 : dying != 1 )
			return 0;
		var plant = call.Statistics.MostWitheredDyingPlant();
		if ( plant == 0 )
			return 0;
		call.Name( plant );
		return call.Word( score );
	}

	// [BIN:TPI-EXE:0x723F20 PlantDie] 0x5B4640 not above 0 (signed jg) answers 0; h = 0x5B46D0; h 0 answers 0; +4 = h, +8 = its +0x16; PlantDie.Score (+0x7C4)
	private static int PlantDie( ThemeParkIncConditionCall call )
	{
		if ( call.Statistics.DeadPlants() <= 0 )
			return 0;
		var plant = call.Statistics.FirstDeadPlant();
		if ( plant == 0 )
			return 0;
		call.Name( plant );
		return call.Word( 0x7C4 );
	}

	// [BIN:TPI-EXE:0x71F780 FeaturesDirtyToilets1] the inline filter; the park closed answers 0; 0x5B2DB0(5) above 0 answers 0; h = 0x5B41E0, +4 = h whatever it is (+8 untouched); h 0 answers 0;
	// a = 0x5B4120; a below FeaturesDirtyToilets1.FilthierThan (+0x438, signed jge) or above FeaturesDirtyToilets3.FilthierThan (+0x448, signed jle) answers 0; else
	// FeaturesDirtyToilets1.PointsPerFilthPct (+0x43C) × a. [BIN:TPI-EXE:0x71F8A0 FeaturesDirtyToilets2] the same with handymen (0x5B2DB0(5) 0 answers 0), the bounds FeaturesDirtyToilets2.FilthierThan
	// (+0x440) and FeaturesDirtyToilets4.FilthierThan (+0x450), and again FeaturesDirtyToilets1.PointsPerFilthPct (+0x43C, not +0x444). [BIN:TPI-EXE:0x71F9C0 FeaturesDirtyToilets3] no filter, no
	// handymen, the lower bound FeaturesDirtyToilets3.FilthierThan (+0x448) only, its PointsPerFilthPct (+0x44C). [BIN:TPI-EXE:0x71FAA0 FeaturesDirtyToilets4] no filter, handymen, its FilthierThan
	// (+0x450) and PointsPerFilthPct (+0x454)
	private static int DirtyToilets( ThemeParkIncConditionCall call, bool filtered, bool handymen, int lower, int? upper, int points )
	{
		if ( filtered && !call.Filter || !call.World.ParkOpen )
			return 0;
		var count = call.Statistics.StaffOfKind( 5 );
		if ( handymen ? count == 0 : count > 0 )
			return 0;
		var toilet = call.Statistics.FilthiestToilet();
		call.Locate = toilet;
		if ( toilet == 0 )
			return 0;
		var filth = call.Statistics.AverageToiletFilth();
		if ( filth < call.Word( lower ) || upper is { } bound && filth > call.Word( bound ) )
			return 0;
		return unchecked( call.Word( points ) * filth );
	}

	// [BIN:TPI-EXE:0x71F710 FeaturesNotEnoughToilets] the inline filter and the park closed answer 0; else 0x5B74F0 (the toilets' average queue, side-effect free) is popped (fstp st(0) at 0x71F750) and
	// every path answers 0 (xor eax, eax at 0x71F752): AverageQueueLongerThan (+0x430) and Score (+0x434) are never read
	private static int FeaturesNotEnoughToilets( ThemeParkIncConditionCall call ) => 0;

	// [BIN:TPI-EXE:0x7227C0 RidesClosed] 0x71C380; the park closed answers 0; t = 0x5B5590(0, 0); t 0 or below AtLeastThisManyRides (+0x6F0, signed jl) answers 0; 0x5B58C0 × 100 / t (cdq, idiv) not above
	// MoreThanThisPercentClosed (+0x6F4, signed jle) answers 0, else RidesClosed.Score (+0x6F8)
	private static int RidesClosed( ThemeParkIncConditionCall call )
	{
		if ( !call.Filter || !call.World.ParkOpen )
			return 0;
		var total = call.Statistics.AttractionsOfKind( 0, 0 );
		if ( total == 0 || total < call.Word( 0x6F0 ) )
			return 0;
		return unchecked( call.Statistics.ClosedRides() * 100 ) / total <= call.Word( 0x6F4 ) ? 0 : call.Word( 0x6F8 );
	}

	// [BIN:TPI-EXE:0x722860 ShopsClosed] 0x71C380; the park closed answers 0; t (0x5B5590(1, 0)) 0 answers 0; c (0x5B57F0(1)) × 100 / t above MoreThanThisPercentClosed (+0x700, signed) answers the Score
	// (+0x704). [BIN:TPI-EXE:0x722900 SideshowsClosed] kind 2, +0x70C and +0x710. [BIN:TPI-EXE:0x7229A0 ToiletsClosed] t = 0x5B3840, c = 0x5B3A20, +0x718 and +0x71C
	private static int ClosedShare( ThemeParkIncConditionCall call, int total, Func<int> closed, int percent, int score )
	{
		if ( !call.Filter || !call.World.ParkOpen || total == 0 )
			return 0;
		return unchecked( closed() * 100 ) / total > call.Word( percent ) ? call.Word( score ) : 0;
	}

	// [BIN:TPI-EXE:0x723FC0 RidesClosed.All] no filter; the park closed answers 0; 0x5B57F0(0) equal to 0x5B5590(0, 0) (so none of either too) answers RidesClosed.AllScore (+0x6FC), else 0; the closed count
	// takes a ride a special-ride record holds, the total does not. [BIN:TPI-EXE:0x724030 ShopsClosed.All] kind 1 (+0x708); [BIN:TPI-EXE:0x7240A0 SideshowsClosed.All] kind 2 (+0x714);
	// [BIN:TPI-EXE:0x724110 ToiletsClosed.All] 0x5B3840 and 0x5B3A20 (+0x720); [BIN:TPI-EXE:0x724180 ToiletsClosed.AllM] 0x5B38E0 and 0x5B3AC0 (+0x728); [BIN:TPI-EXE:0x7241F0 ToiletsClosed.AllF] 0x5B3980
	// and 0x5B3B80 (+0x724)
	private static int AllClosed( ThemeParkIncConditionCall call, int first, Func<int> second, int score ) =>
		!call.World.ParkOpen ? 0 : first == second() ? call.Word( score ) : 0;

	// [BIN:TPI-EXE:0x724260 InfoKiosks] no filter; the park closed answers 0; t = 0x5B3C40, c = 0x5B3CE0; t not above MinimumNumber (+0x7D4, signed jle) answers 0; 100 / t (cdq, idiv: truncated first),
	// times c, not above PercentageClosed (+0x7D8) answers 0, else InfoKiosks.Score (+0x7DC). [BIN:TPI-EXE:0x724380 PhotoBooths] 0x5B3D80 and 0x5B3E20, +0x7C8, +0x7CC and +0x7D0
	private static int ClosedKiosks( ThemeParkIncConditionCall call, int total, int closed, int minimum )
	{
		if ( !call.World.ParkOpen || total <= call.Word( minimum ) )
			return 0;
		if ( total == 0 )
			throw new InvalidOperationException( "Theme Park Inc advisor: a negative minimum kiosk count lets the original's share divide by zero kiosks and fault (0x724260, 0x724380)." );
		return unchecked( 100 / total * closed ) <= call.Word( minimum + 4 ) ? 0 : call.Word( minimum + 8 );
	}

	// [BIN:TPI-EXE:0x7242F0 InfoKiosksAllClosed] no filter; the park closed answers 0; 0x5B3C40 not above 0 (signed jle) answers 0; 0x5B3C40 equal to 0x5B3CE0 answers InfoKiosksAllClosed.Score (+0x7E0)
	private static int InfoKiosksAllClosed( ThemeParkIncConditionCall call )
	{
		if ( !call.World.ParkOpen || call.Statistics.InfoDesks( false ) <= 0 )
			return 0;
		return call.Statistics.InfoDesks( false ) == call.Statistics.InfoDesks( true ) ? call.Word( 0x7E0 ) : 0;
	}

	// [BIN:TPI-EXE:0x724410 StaffroomsClosed] r = 0x5B3EC0, c = 0x5B3F50, cap = AllStaffConstants.StaffRoomCapacity (0xA0229C) × (r - c) (imul), s = 0x5B2F40; r below MoreThanThisNumber (+0x7E8,
	// signed jl) answers 0; c × 100 / r (cdq, idiv) not above MoreThanThisPercentClosed (+0x7EC) answers 0; s at least cap (signed jge) answers 0, else StaffroomsClosed.Score (+0x7F0): it fires with fewer
	// staff than the open rooms hold, against the file's comment
	private static int StaffroomsClosed( ThemeParkIncConditionCall call )
	{
		var rooms = call.Statistics.WithFlags( ThemeParkIncStatistics.StaffRoom, false );
		var closed = call.Statistics.WithFlags( ThemeParkIncStatistics.StaffRoom, true );
		var capacity = unchecked( call.World.StaffRoomCapacity * (rooms - closed) );
		var staff = call.Statistics.StaffTotal();
		if ( rooms < call.Word( 0x7E8 ) )
			return 0;
		if ( rooms == 0 )
			throw new InvalidOperationException( "Theme Park Inc advisor: a non-positive StaffroomsClosed.MoreThanThisNumber lets the original's share divide by zero rooms and fault (0x724410)." );
		if ( unchecked( closed * 100 ) / rooms <= call.Word( 0x7EC ) )
			return 0;
		return staff >= capacity ? 0 : call.Word( 0x7F0 );
	}

	// [BIN:TPI-EXE:0x7244F0 StaffroomsAllClosed] 0x5B3EC0 not above 0 (signed jle) answers 0; 0x5B3EC0 equal to 0x5B3F50 answers StaffroomsAllClosed.Score (+0x7F4), else 0
	private static int StaffroomsAllClosed( ThemeParkIncConditionCall call )
	{
		if ( call.Statistics.WithFlags( ThemeParkIncStatistics.StaffRoom, false ) <= 0 )
			return 0;
		return call.Statistics.WithFlags( ThemeParkIncStatistics.StaffRoom, false ) == call.Statistics.WithFlags( ThemeParkIncStatistics.StaffRoom, true ) ? call.Word( 0x7F4 ) : 0;
	}

	// [BIN:TPI-EXE:0x7245E0 training rooms closed] 0x5B3FF0 unequal to 0x5B4080 (jne) answers 0; 0x5B30A0 not above 0 (signed jle) answers 0; else 10000 (mov eax, 0x2710): no scorer word, and no training
	// room at all (0 == 0) passes the first test
	private static int TrainingRoomsClosed( ThemeParkIncConditionCall call )
	{
		if ( call.Statistics.WithFlags( ThemeParkIncStatistics.TrainingRoom, false ) != call.Statistics.WithFlags( ThemeParkIncStatistics.TrainingRoom, true ) )
			return 0;
		return call.Statistics.TrainingStaff() <= 0 ? 0 : 10_000;
	}

	// [BIN:TPI-EXE:0x7219F0 NeedStaffRoom] the park's months (0x608C70 / 0x1792F8648000, the low dword) below 3 (signed jl, a constant) answer 0; t = 0x5B2FE0, n = 0x5B2F40; n 0 answers 0; t × 100 / n
	// (cdq, idiv) not above PctOfStaffTired (+0x62C, signed jle) answers 0, else NeedStaffRoom.Score (+0x630); no staff room is looked for
	private static int NeedStaffRoom( ThemeParkIncConditionCall call )
	{
		if ( call.World.ParkAgeMonths < 3 )
			return 0;
		var tired = call.Statistics.TiredStaff();
		var total = call.Statistics.StaffTotal();
		if ( total == 0 )
			return 0;
		return unchecked( tired * 100 ) / total <= call.Word( 0x62C ) ? 0 : call.Word( 0x630 );
	}

	// [BIN:TPI-EXE:0x721AC0 HireStaffGeneral] 0x71C380; the park-closed word (0x64FA30) nonzero answers 0; 0x5B2560 (the analyser's mLifetimeVisitors, +0x22830) below MinVisitorsEver (+0x638, signed jl)
	// answers 0; 0x5B2F40 nonzero answers 0, else HireStaffGeneral.Score (+0x634)
	private static int HireStaffGeneral( ThemeParkIncConditionCall call )
	{
		if ( !call.Filter || !call.World.ParkOpen || call.World.LifetimeVisitors < call.Word( 0x638 ) )
			return 0;
		return call.Statistics.StaffTotal() != 0 ? 0 : call.Word( 0x634 );
	}

	// [BIN:TPI-EXE:0x721B40 SetPatrolsGeneral] 0x71C380; 0x5B2F40 not above MinStaffForMessage (+0x63C, signed jle) answers 0; 0x5B3160(0) (any staff with a patrol area) nonzero answers 0, else
	// SetPatrolsGeneral.Score (+0x640)
	private static int SetPatrolsGeneral( ThemeParkIncConditionCall call )
	{
		if ( !call.Filter || call.Statistics.StaffTotal() <= call.Word( 0x63C ) )
			return 0;
		return call.Statistics.PatrollingStaff( 0 ) != 0 ? 0 : call.Word( 0x640 );
	}

	// [BIN:TPI-EXE:0x724850 StaffroomsTooFar] 0x71C380; v = 0x5B7E40(StaffroomRadius, +0x804); v not above MoreThanThisPercentNotCovered (+0x808, signed jle) answers 0, else StaffroomsTooFar.Score (+0x80C).
	// [BIN:TPI-EXE:0x5B7E40 staff room coverage] the routine marks every staff room's square plus the radius in the cells' scratch word +0x40 (cleared first) and then counts the cells of type 0x1E whose
	// +0x24 is 0, but its "not covered" test reads a function address (mov ecx, 0x40BF41; test ecx, ecx; jne at 0x5B7FF2..0x5B7FFA) instead of calling it, so the uncovered count stays 0 and the routine
	// answers 0 (0 × 100 / n, or 0 for no such cell) in every park; the scratch marks are rewritten in full by each routine that uses them (0x5B86C0 clears them first), so nothing reads these
	private static int StaffroomsTooFar( ThemeParkIncConditionCall call ) => call.Filter && 0 > call.Word( 0x808 ) ? call.Word( 0x80C ) : 0;

	// [BIN:TPI-EXE:0x71C4D0 ClosePark] the inline filter; the park closed answers 0; 0x5B5590(0, 0) above 0 or 0x5B5590(2, 0) above 0 (signed) answers 0, else ClosePark.Score (+0x1FC)
	private static int ClosePark( ThemeParkIncConditionCall call )
	{
		if ( !call.Filter || !call.World.ParkOpen )
			return 0;
		return call.Statistics.AttractionsOfKind( 0, 0 ) > 0 || call.Statistics.AttractionsOfKind( 2, 0 ) > 0 ? 0 : call.Word( 0x1FC );
	}

	// [BIN:TPI-EXE:0x71C930 StaffHireHandymen1] the park closed answers 0; 0x5B2DB0(5) above 0 (signed jle) answers 0; the inline filter; no hire pool slot i < 32 (0x630CE0: valid +0x11) whose type
	// +0 is 0 (a handyman) answers 0; l = 0x5B80D0 (the littered share); l above LitterPointCutoffHigh (+0x22C, signed jle) answers 0; else ScorePerLitterPoint (+0x224) × l - LitterPointCutoffLow (+0x228),
	// 32 bits. [BIN:TPI-EXE:0x71CA20 StaffHireHandymen2] no filter; l below LitterPointCutoffLow (+0x234, signed jge) answers 0; else ScorePerLitterPoint (+0x230) × l - LitterPointCutoffLow (+0x234)
	private static int HireHandymenForLitter( ThemeParkIncConditionCall call, bool filtered )
	{
		if ( !call.World.ParkOpen || call.Statistics.StaffOfKind( 5 ) > 0 || filtered && !call.Filter || !call.World.PoolHasCandidate( ThemeParkIncStaffRole.Handyman ) )
			return 0;
		var litter = call.World.LitterPercent;
		if ( filtered )
			return litter > call.Word( 0x22C ) ? 0 : unchecked( call.Word( 0x224 ) * litter - call.Word( 0x228 ) );
		return litter < call.Word( 0x234 ) ? 0 : unchecked( call.Word( 0x230 ) * litter - call.Word( 0x234 ) );
	}
}
