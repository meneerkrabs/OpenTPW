namespace OpenTPW;

/// <summary>
/// One staff thing of the thing list (classes 4 mechanic, 5 handyman, 6 entertainer, 7 guard, 8 researcher, 0x14 gardener) as the analyser's statistics read it (docs/reverse/TPI-ADVISOR.md §10.7): its thing
/// id, its class (<c>+2</c>), its destroyed byte (<c>+3</c>), its display category (<c>0x62B010</c>), its state word (<c>+0x1B4</c>), its energy (<c>+0x238</c>) and its patrol rectangle
/// (<c>+0x24C</c>, <c>+0x250</c>, <c>+0x254</c>, <c>+0x258</c>).
/// </summary>
public readonly record struct ThemeParkIncScanStaff( ushort Thing, int Kind, bool Destroyed, int DisplayCategory, int State, float Energy, (int X0, int Y0, int X1, int Y1) PatrolArea );

/// <summary>
/// One attraction thing (class 3) of the thing list as the analyser's statistics read it: its thing id, its type word (<c>+0x16</c>), its type's <c>Info.WhichUIType</c> (<c>+0x600</c>), whether no
/// special-ride record holds it (<c>0x6242F0</c>), its upgrade level byte (<c>+0x64</c>), its open word (<c>+0x7C</c>, read by the closed test <c>0x5E3C20</c>), its usage flags (the word <c>+0x42</c>:
/// <see cref="ThemeParkIncStatistics.Relief"/> and the others), its gauge (<c>+0x54</c>), its script's <c>VAR_CONDITION</c> and <c>VAR_DEAD</c> (a plant's, <c>0x6B0C90</c> with 0 and 4), and its type's
/// <c>UsageInfo.IsInfoDesk</c> (<c>+0x244</c>), <c>UsageInfo.IsPhotoBooth</c> (<c>+0xCC</c>) and <c>Info.GenderSpecific</c> (<c>+0x78</c>).
/// </summary>
public readonly record struct ThemeParkIncScanAttraction( ushort Thing, ushort Type, int Kind, bool Free, int Level, bool Open, int Flags, float Gauge, int Condition, int Dead, int InfoDesk,
	int PhotoBooth, int Gender );

/// <summary>
/// One type record of the zone's type list (<c>0xA09AC8</c>, in load order) as the statistics read it: its id, <c>Info.WhichUIType</c> (<c>+0x600</c>), <c>UsageInfo.GoldenTicketCost</c>
/// (<c>+0x174</c>), <c>UsageInfo.IsInfoDesk</c> (<c>+0x244</c>), and its object control's researched byte (<c>+0x10</c>), researched upgrade level (<c>+0x14</c>) and built count (<c>+0x18</c>).
/// </summary>
public readonly record struct ThemeParkIncScanType( ushort Id, int Kind, int GoldenTicketCost, int InfoDesk, bool Researched, int UpgradeLevel, int Built );

/// <summary>
/// The analyser's statistics the condition scan's callbacks call (<c>0x5AF940</c>..<c>0x5BA000</c> and the few outside it), one member per routine. <see cref="ThemeParkIncStatisticsView"/> computes
/// them over the park's lists; a test answers them as the oracle's stubs do.
/// </summary>
internal interface IThemeParkIncStatistics
{
	/// <summary><c>0x5B2DB0(kind)</c>: the live staff things of the class.</summary>
	int StaffOfKind( int kind );
	/// <summary><c>0x5B2E70(kind)</c>: the live staff things of the class whose display category is not 2 (working).</summary>
	int StaffNotWorking( int kind );
	/// <summary><c>0x5B2F40</c>: every staff thing.</summary>
	int StaffTotal();
	/// <summary><c>0x5B2FE0</c>: the staff things that are tired (<c>0x62B3B0</c>).</summary>
	int TiredStaff();
	/// <summary><c>0x5B3160(kind)</c>: the staff things of the class (any class for 0) with a patrol area (<c>0x62C5C0</c>).</summary>
	int PatrollingStaff( int kind );
	/// <summary><c>0x5B30A0</c>: the staff things in state 7 or 8 (going to or in a training room).</summary>
	int TrainingStaff();
	/// <summary><c>0x5B5590(kind, minimumLevel)</c>: the attractions of the kind no special-ride record holds.</summary>
	int AttractionsOfKind( int kind, int minimumLevel );
	/// <summary><c>0x5B58C0</c>: the closed rides no special-ride record holds.</summary>
	int ClosedRides();
	/// <summary><c>0x5B57F0(kind)</c>: the closed attractions of the kind.</summary>
	int ClosedOfKind( int kind );
	/// <summary>The attractions with every bit of <paramref name="flags"/> (and, with <paramref name="closed"/>, closed): <c>0x5B3840</c>, <c>0x5B3A20</c>, <c>0x5B3EC0</c>, <c>0x5B3F50</c>, <c>0x5B3FF0</c>,
	/// <c>0x5B4080</c>, <c>0x5B37B0</c>, <c>0x5B4450</c>.</summary>
	int WithFlags( int flags, bool closed );
	/// <summary><c>0x5B38E0</c>, <c>0x5B3980</c> (and closed <c>0x5B3AC0</c>, <c>0x5B3B80</c>): the relief objects of one <c>Info.GenderSpecific</c>.</summary>
	int ReliefOfGender( int gender, bool closed );
	/// <summary><c>0x5B3C40</c> (and closed <c>0x5B3CE0</c>): the information kiosks.</summary>
	int InfoDesks( bool closed );
	/// <summary><c>0x5B3D80</c> (and closed <c>0x5B3E20</c>): the photo booths.</summary>
	int PhotoBooths( bool closed );
	/// <summary><c>0x5B44E0</c>: the dying plants (condition 2).</summary>
	int DyingPlants();
	/// <summary><c>0x5B4570</c>: the dying plant with the lowest gauge byte below 100, 0 for none.</summary>
	ushort MostWitheredDyingPlant();
	/// <summary><c>0x5B4640</c>: the dead plants.</summary>
	int DeadPlants();
	/// <summary><c>0x5B46D0</c>: the first dead plant, 0 for none.</summary>
	ushort FirstDeadPlant();
	/// <summary><c>0x5B4120</c>: the relief objects' average filth.</summary>
	int AverageToiletFilth();
	/// <summary><c>0x5B41E0</c>: the filthiest relief object, 0 for none.</summary>
	ushort FilthiestToilet();
}

/// <summary>
/// The analyser's statistics over the thing list (docs/reverse/TPI-ADVISOR.md §10.7). Every routine walks the thing list (<c>0x649060</c>, <c>0x6490A0</c>: newest first) or the object list (world
/// <c>+0x1EAB88</c>, through each object's <c>+0x14</c>: newest first) and counts or picks; the lists here hold only the things a routine can count, in that order.
/// </summary>
public static class ThemeParkIncStatistics
{
	/// <summary>The usage flags of an attraction thing (the word <c>+0x42</c>), set by the attraction constructor from its type.</summary>
	// [BIN:TPI-EXE:0x5DB61E usage flags] the constructor 0x5DB1B0 ors into +0x42: 1 for UsageInfo.ProvidesRelief (+0x1A4, 0x5DB61E, the open word's 1), 2 for UsageInfo.ChillsYouOut (+0x1B0, 0x5DB6EA),
	// 0x200 for UsageInfo.ThinkingSpace (+0x1B4, 0x5DB78E), 0x400 for UsageInfo.TrainingRoom (+0x1B8, 0x5DB79A) and 0x1000 for UsageInfo.RequiresWatering (+0x1AC, 0x5DB658)
	public const int Relief = 0x1, StaffRoom = 0x2, ResearchRoom = 0x200, TrainingRoom = 0x400, Plant = 0x1000;

	/// <summary>The staff classes of <c>0x4F93E0</c>: 4, 5, 6, 8, 7 and 0x14.</summary>
	public static bool IsStaffClass( int kind ) => kind is 4 or 5 or 6 or 7 or 8 or 0x14;

	/// <summary>The thing class of a staff role (the role's thing model): 4 mechanic, 5 handyman, 6 entertainer, 7 guard, 8 researcher, 0x14 gardener.</summary>
	public static int KindOf( ThemeParkIncStaffRole role ) => role switch
	{
		ThemeParkIncStaffRole.Mechanic => 4,
		ThemeParkIncStaffRole.Handyman => 5,
		ThemeParkIncStaffRole.Entertainer => 6,
		ThemeParkIncStaffRole.Guard => 7,
		ThemeParkIncStaffRole.Researcher => 8,
		ThemeParkIncStaffRole.Gardener => 0x14,
		_ => throw new ArgumentOutOfRangeException( nameof( role ) )
	};

	// [BIN:TPI-EXE:0x5B2DB0 staff of kind] the thing list: a staff class (0x4F93E0's six bytes) equal to the argument whose byte +3 (the destroy's flag, 0x637E43) is 0 counts
	public static int StaffOfKind( IEnumerable<ThemeParkIncScanStaff> staff, int kind ) =>
		staff.Count( member => IsStaffClass( member.Kind ) && member.Kind == kind && !member.Destroyed );

	// [BIN:TPI-EXE:0x5B2E70 staff not working] the same three tests and 0x62B010 (the display category) not 2 (cmp eax, 2; je at 0x5B2ED6)
	public static int StaffNotWorking( IEnumerable<ThemeParkIncScanStaff> staff, int kind ) =>
		staff.Count( member => IsStaffClass( member.Kind ) && member.Kind == kind && !member.Destroyed && member.DisplayCategory != 2 );

	// [BIN:TPI-EXE:0x5B2F40 staff count] every thing of a staff class, whatever its byte +3
	public static int StaffTotal( IEnumerable<ThemeParkIncScanStaff> staff ) => staff.Count( member => IsStaffClass( member.Kind ) );

	// [BIN:TPI-EXE:0x5B2FE0 tired staff] every thing of a staff class whose 0x62B3B0 answers nonzero: [BIN:TPI-EXE:0x62B3B0 tired] the byte of __ftol(+0x238, the energy) below
	// AllStaffConstants.RestLevel (0xA02254, signed setl)
	public static int TiredStaff( IEnumerable<ThemeParkIncScanStaff> staff, int restLevel ) =>
		staff.Count( member => IsStaffClass( member.Kind ) && (ThemeParkIncX87.Ftol( member.Energy ) & 0xFF) < restLevel );

	/// <summary>Whether a staff member has a patrol area (<c>0x62C5C0</c>): its corners' cell words are not 1 and 0x4000, the whole map.</summary>
	// [BIN:TPI-EXE:0x62C5C0 patrol area] a = (u16)((+0x250 << 7) + +0x24C + 1), b = (u16)((+0x258 << 7) + +0x254 + 1); a == 1 and b == 0x4000 answer 0, else 1
	public static bool HasPatrolArea( (int X0, int Y0, int X1, int Y1) area )
	{
		var a = unchecked( (ushort)((area.Y0 << 7) + area.X0 + 1) );
		var b = unchecked( (ushort)((area.Y1 << 7) + area.X1 + 1) );
		return !(a == 1 && b == 0x4000);
	}

	// [BIN:TPI-EXE:0x5B3160 patrolling staff] every thing of a staff class equal to the argument, or any with the argument 0 (0x5B31B4..0x5B31BA), whose 0x62C5C0 answers nonzero; no +3 test
	public static int PatrollingStaff( IEnumerable<ThemeParkIncScanStaff> staff, int kind ) =>
		staff.Count( member => IsStaffClass( member.Kind ) && (member.Kind == kind || kind == 0) && HasPatrolArea( member.PatrolArea ) );

	// [BIN:TPI-EXE:0x5B30A0 training staff] every thing of a staff class whose state +0x1B4 is 7 or 8 (going to a training room, training); the suspended 0x25 and 0x26 are not counted
	public static int TrainingStaff( IEnumerable<ThemeParkIncScanStaff> staff ) => staff.Count( member => IsStaffClass( member.Kind ) && member.State is 7 or 8 );

	// [BIN:TPI-EXE:0x5B5590 attractions of a kind] the thing list: class 3, the type's +0x600 equal to the first argument, 0x6242F0 (no special-ride record names the thing) and, for kind 0 only, the
	// byte +0x64 at least the second argument (signed jl at 0x5B5614)
	public static int AttractionsOfKind( IEnumerable<ThemeParkIncScanAttraction> attractions, int kind, int minimumLevel ) =>
		attractions.Count( item => item.Kind == kind && item.Free && (kind != 0 || (item.Level & 0xFF) >= minimumLevel) );

	// [BIN:TPI-EXE:0x5B58C0 closed rides] class 3, +0x600 0, closed (0x5E3C20: +0x7C == 0) and 0x6242F0
	public static int ClosedRides( IEnumerable<ThemeParkIncScanAttraction> attractions ) => attractions.Count( item => item.Kind == 0 && !item.Open && item.Free );

	// [BIN:TPI-EXE:0x5B57F0 closed of a kind] class 3, +0x600 equal to the argument, closed; no special-ride test
	public static int ClosedOfKind( IEnumerable<ThemeParkIncScanAttraction> attractions, int kind ) => attractions.Count( item => item.Kind == kind && !item.Open );

	// [BIN:TPI-EXE:0x5B3840 relief objects] class 3 with +0x42 & 1 (the count is also written to the analyser's cache record +0x1F0F4, which nothing here reads); [BIN:TPI-EXE:0x5B3A20 closed relief]
	// and closed; [BIN:TPI-EXE:0x5B3EC0 staff rooms] +0x42 & 2; [BIN:TPI-EXE:0x5B3F50 closed staff rooms] and closed; [BIN:TPI-EXE:0x5B3FF0 training rooms] +0x43 & 4; [BIN:TPI-EXE:0x5B4080 closed
	// training rooms] and closed; [BIN:TPI-EXE:0x5B37B0 research rooms] +0x43 & 2; [BIN:TPI-EXE:0x5B4450 plants] +0x43 & 0x10
	public static int WithFlags( IEnumerable<ThemeParkIncScanAttraction> attractions, int flags, bool closed ) =>
		attractions.Count( item => (item.Flags & flags) == flags && (!closed || !item.Open) );

	// [BIN:TPI-EXE:0x5B38E0 gender relief] class 3, +0x42 & 1 and the type's +0x78 (Info.GenderSpecific) 1 (0x5B3980: 2); 0x5B3AC0 and 0x5B3B80 also closed
	public static int ReliefOfGender( IEnumerable<ThemeParkIncScanAttraction> attractions, int gender, bool closed ) =>
		attractions.Count( item => (item.Flags & Relief) != 0 && item.Gender == gender && (!closed || !item.Open) );

	// [BIN:TPI-EXE:0x5B3C40 info desks] class 3 whose type's +0x244 (UsageInfo.IsInfoDesk) is 1; 0x5B3CE0 also closed
	public static int InfoDesks( IEnumerable<ThemeParkIncScanAttraction> attractions, bool closed ) => attractions.Count( item => item.InfoDesk == 1 && (!closed || !item.Open) );

	// [BIN:TPI-EXE:0x5B3D80 photo booths] class 3 whose type's +0xCC (UsageInfo.IsPhotoBooth) is 1; 0x5B3E20 also closed
	public static int PhotoBooths( IEnumerable<ThemeParkIncScanAttraction> attractions, bool closed ) => attractions.Count( item => item.PhotoBooth == 1 && (!closed || !item.Open) );

	// [BIN:TPI-EXE:0x5B44E0 dying plants] the object list: +0x43 & 0x10 and the script's variable 0 (VAR_CONDITION, 0x6B0740 then 0x6B0C90) 2
	public static int DyingPlants( IEnumerable<ThemeParkIncScanAttraction> attractions ) => attractions.Count( item => (item.Flags & Plant) != 0 && item.Condition == 2 );

	// [BIN:TPI-EXE:0x5B4570 most withered plant] the same walk and tests; from 100 the byte of __ftol(+0x54) strictly below the best so far (signed jge skips) takes the thing; 0 for none
	public static ushort MostWitheredDyingPlant( IEnumerable<ThemeParkIncScanAttraction> attractions )
	{
		var best = 100;
		ushort found = 0;
		foreach ( var item in attractions )
		{
			if ( (item.Flags & Plant) == 0 || item.Condition != 2 )
				continue;
			var gauge = ThemeParkIncX87.Ftol( item.Gauge ) & 0xFF;
			if ( gauge < best )
				(found, best) = (item.Thing, gauge);
		}
		return found;
	}

	// [BIN:TPI-EXE:0x5B4640 dead plants] the object list: +0x43 & 0x10 and the script's variable 4 (VAR_DEAD) nonzero
	public static int DeadPlants( IEnumerable<ThemeParkIncScanAttraction> attractions ) => attractions.Count( item => (item.Flags & Plant) != 0 && item.Dead != 0 );

	// [BIN:TPI-EXE:0x5B46D0 first dead plant] the same walk; the first one found, 0 for none
	public static ushort FirstDeadPlant( IEnumerable<ThemeParkIncScanAttraction> attractions ) =>
		attractions.FirstOrDefault( item => (item.Flags & Plant) != 0 && item.Dead != 0 ).Thing;

	/// <summary>A relief object's filth: 100 less the byte of its gauge truncated.</summary>
	private static int Filth( ThemeParkIncScanAttraction item ) => 100 - (ThemeParkIncX87.Ftol( item.Gauge ) & 0xFF);

	// [BIN:TPI-EXE:0x5B4120 average filth] the thing list: class 3 with +0x42 & 1: n += 1, the sum += 100 - (__ftol(+0x54) & 0xFF); none answers 0, else sum / n (cdq, idiv)
	public static int AverageToiletFilth( IEnumerable<ThemeParkIncScanAttraction> attractions )
	{
		int count = 0, sum = 0;
		foreach ( var item in attractions )
		{
			if ( (item.Flags & Relief) == 0 )
				continue;
			count++;
			sum = unchecked( sum + Filth( item ) );
		}
		return count == 0 ? 0 : sum / count;
	}

	// [BIN:TPI-EXE:0x5B41E0 filthiest toilet] the same walk: the first relief object takes the thing whatever its filth, a later one only with a filth above the best (signed jle skips ties); 0 for none
	public static ushort FilthiestToilet( IEnumerable<ThemeParkIncScanAttraction> attractions )
	{
		ushort found = 0;
		var best = 0;
		var first = true;
		foreach ( var item in attractions )
		{
			if ( (item.Flags & Relief) == 0 )
				continue;
			var filth = Filth( item );
			if ( first || filth > best )
				(found, best, first) = (item.Thing, filth, false);
		}
		return found;
	}
}

/// <summary>The statistics over the park's lists, each list taken once when a routine first reads it (a callback can run several routines over one list).</summary>
internal sealed class ThemeParkIncStatisticsView( Func<IReadOnlyList<ThemeParkIncScanStaff>> staffSource, Func<IReadOnlyList<ThemeParkIncScanAttraction>> attractionSource, int restLevel )
	: IThemeParkIncStatistics
{
	private IReadOnlyList<ThemeParkIncScanStaff>? staff;
	private IReadOnlyList<ThemeParkIncScanAttraction>? attractions;

	private IReadOnlyList<ThemeParkIncScanStaff> Staff => staff ??= staffSource();
	private IReadOnlyList<ThemeParkIncScanAttraction> Attractions => attractions ??= attractionSource();

	public int StaffOfKind( int kind ) => ThemeParkIncStatistics.StaffOfKind( Staff, kind );
	public int StaffNotWorking( int kind ) => ThemeParkIncStatistics.StaffNotWorking( Staff, kind );
	public int StaffTotal() => ThemeParkIncStatistics.StaffTotal( Staff );
	public int TiredStaff() => ThemeParkIncStatistics.TiredStaff( Staff, restLevel );
	public int PatrollingStaff( int kind ) => ThemeParkIncStatistics.PatrollingStaff( Staff, kind );
	public int TrainingStaff() => ThemeParkIncStatistics.TrainingStaff( Staff );
	public int AttractionsOfKind( int kind, int minimumLevel ) => ThemeParkIncStatistics.AttractionsOfKind( Attractions, kind, minimumLevel );
	public int ClosedRides() => ThemeParkIncStatistics.ClosedRides( Attractions );
	public int ClosedOfKind( int kind ) => ThemeParkIncStatistics.ClosedOfKind( Attractions, kind );
	public int WithFlags( int flags, bool closed ) => ThemeParkIncStatistics.WithFlags( Attractions, flags, closed );
	public int ReliefOfGender( int gender, bool closed ) => ThemeParkIncStatistics.ReliefOfGender( Attractions, gender, closed );
	public int InfoDesks( bool closed ) => ThemeParkIncStatistics.InfoDesks( Attractions, closed );
	public int PhotoBooths( bool closed ) => ThemeParkIncStatistics.PhotoBooths( Attractions, closed );
	public int DyingPlants() => ThemeParkIncStatistics.DyingPlants( Attractions );
	public ushort MostWitheredDyingPlant() => ThemeParkIncStatistics.MostWitheredDyingPlant( Attractions );
	public int DeadPlants() => ThemeParkIncStatistics.DeadPlants( Attractions );
	public ushort FirstDeadPlant() => ThemeParkIncStatistics.FirstDeadPlant( Attractions );
	public int AverageToiletFilth() => ThemeParkIncStatistics.AverageToiletFilth( Attractions );
	public ushort FilthiestToilet() => ThemeParkIncStatistics.FilthiestToilet( Attractions );
}
