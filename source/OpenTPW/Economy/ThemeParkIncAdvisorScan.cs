namespace OpenTPW;

/// <summary>
/// The condition scan's own state (docs/reverse/TPI-ADVISOR.md §10): the round-robin cursor of the scorer (<c>0xC65220+0</c>) and the six message-group gate timers (<c>0xBF8CEC + 8·g</c>), both
/// statics of the executable. A continuation keeps them (an optional member of <see cref="ThemeParkIncAdvisorSnapshot"/>); a fresh process, and so an import of a native save, starts them at 0 (D-5).
/// </summary>
public sealed record ThemeParkIncAdvisorScanSnapshot( int Cursor, uint[] GateTimers );

/// <summary>
/// The message-group gates of the condition scan (<c>0x73D290</c>, <c>0x73D310</c>, <c>0x73D3F0</c>): six lists of message ids, each with a timer that the playback of one of its messages resets. The
/// <c>Advisor.sam</c> comments name the groups 0 Patrol, 1 Handy, 2 VisitorsHappy, 3 VisitorsUnHappy, 4 PricesLow and 5 PricesHigh.
/// </summary>
public static class ThemeParkIncAdvisorGates
{
	public const int Count = 6;

	// [BIN:TPI-EXE:0x73D290 gate lists] a static initialiser (its pointer is in the CRT table at 0x97807C) stores the six zero-terminated id lists 0x9E8EB4, 0x9E8EE8, 0x9E8F0C, 0x9E8F58, 0x9E8F6C and
	// 0x9E8F98 at 0xBF8CE8 + 8·g and zeroes each timer 0xBF8CEC + 8·g; nothing else writes the lists, and only the playback's reset 0x73D3F0 writes a timer
	private static readonly int[][] Lists =
	{
		new[] { 0x12, 0x13, 0x15, 0x14, 0x17, 0x18, 0x1A, 0x1B, 0x8D, 0x115, 0x116, 0x18D },
		new[] { 0x19D, 0x19E, 0x19F, 0x151, 0x1A5, 0x1EF, 0x87, 0x18A },
		new[] { 0x86, 0x85, 0x88, 0x8A, 0xD1, 0xD2, 0xD3, 0xD4, 0xD5, 0xD6, 0xD7, 0xD8, 0xD9, 0xDA, 0x126, 0x127, 0x125, 0x89 },
		new[] { 0x128, 0x129, 0x12A, 0x12B },
		new[] { 0x15F, 0x161, 0x163, 0x165, 0x168, 0x16A, 0x16C, 0x16E, 0x171, 0x19A },
		new[] { 0xC7, 0xC8, 0xC9, 0xCA, 0xCB, 0xCC, 0xCD, 0xCE, 0xCF, 0xD0, 0x15E, 0x160, 0x162, 0x164, 0x166, 0x169, 0x167, 0x16B, 0x16D, 0x16F, 0x170, 0x199 },
	};

	/// <summary>The id lists in gate order, as the static initialiser installs them.</summary>
	public static IReadOnlyList<IReadOnlyList<int>> Messages => Lists;

	/// <summary>The gate of <paramref name="message"/>: the first list that holds it, or -1 (<c>0x73D480</c>, which writes it to every row's <c>+0x34</c> when the scorer loads).</summary>
	// [BIN:TPI-EXE:0x73D480 row gates] for each row up to the kind-2 terminator: the first of the six lists whose zero-terminated ids hold the row's +4, else -1, into the row's +0x34; the scorer's
	// constructor 0x71B6B0 calls it (0x71B711), and the scan and the playback build the scorer before their first use, so every gate they read is set
	public static int GateOf( int message )
	{
		for ( var gate = 0; gate < Count; gate++ )
			if ( Array.IndexOf( Lists[gate], message ) >= 0 )
				return gate;
		return -1;
	}

	/// <summary>The scorer word of <c>GroupTimes[g].MinTimeForMessage</c> (<c>0x720E20</c>: <c>+0x120 + 8·g</c>).</summary>
	public static int MinTimeForMessageOffset( int gate ) => 0x120 + 8 * gate;

	/// <summary>The scorer word of <c>GroupTimes[g].MinTimeUntilFirstMessage</c> (<c>0x720E40</c>: <c>+0x124 + 8·g</c>).</summary>
	public static int MinTimeUntilFirstMessageOffset( int gate ) => 0x124 + 8 * gate;

	/// <summary>The first-hour counter's minutes (<c>0x6508C0</c>: the counter <c>0xBFCC4C</c> divided by 60, unsigned).</summary>
	// [BIN:TPI-EXE:0x6508C0 minutes] mul 0x88888889 of [0xBFCC4C], the high dword >> 5: floor(counter / 60) as an unsigned division
	public static int Minutes( uint firstHourCounter ) => (int)(firstHourCounter / 60);

	/// <summary>
	/// Whether the gate check skips a row (<c>0x73D310</c> answering 1): a row with a gate is allowed while the minutes are below the group's <c>MinTimeUntilFirstMessage</c>; after that it is skipped
	/// once the age of the gate's timer in world ticks shifted right by two exceeds <c>MinTimeForMessage</c>. A row without a gate is never skipped.
	/// </summary>
	// [BIN:TPI-EXE:0x73D310 gate check] g = row +0x34; -1 answers 0; minutes (0x6508C0) < [scorer +0x124 + 8g] (signed jl) answers 0; age = 0x448EA0 on the timer: (world word >> 2) - (timer >> 2)
	// (unsigned); age above [scorer +0x120 + 8g] (unsigned ja) answers 1, else 0. This reads inverted against the Advisor.sam comment ("can't say any messages in this group until x minutes"):
	// the code is what is ported
	public static bool Skips( int gate, uint firstHourCounter, uint worldWord, uint timer, ThemeParkIncAdvisorSettings settings )
	{
		if ( gate < 0 )
			return false;
		if ( Minutes( firstHourCounter ) < settings.Word( MinTimeUntilFirstMessageOffset( gate ) ) )
			return false;
		var age = unchecked( (worldWord >> 2) - (timer >> 2) );
		return age > unchecked( (uint)settings.Word( MinTimeForMessageOffset( gate ) ) );
	}
}

/// <summary>
/// One object of Theme Park Inc's object list as the analyser's price finders read it (<c>0x5B9B70</c>, <c>0x5B9F10</c>): its thing, its type record's <c>Info.WhichUIType</c> (<c>+0x600</c>),
/// <c>UsageInfo.IsPhotoBooth</c> (<c>+0xCC</c>), its relief flag (thing <c>+0x42</c> bit 1, from <c>UsageInfo.ProvidesRelief</c>), whether its type is special (<c>Info.IsSpecial</c> == 1) and
/// activated (<c>+0x12C</c>), and its daily rings, newest first, as the history object (<c>+0x130</c>) holds them: null when the object has none.
/// </summary>
public sealed record ThemeParkIncPriceObject( ushort Thing, int Kind, bool PhotoBooth, bool Relief, bool Special, bool Activated, IReadOnlyList<uint>? Customers, IReadOnlyList<uint>? WalkAways,
	IReadOnlyList<uint>? CheapPrices, IReadOnlyList<uint>? ExpensivePrices );

/// <summary>
/// The analyser's price finders (<c>0x5B9B70</c> too expensive, <c>0x5B9F10</c> too cheap) over the object list. Each object of the category counts in the total; one whose share of complaining
/// guests over the last 30 days (the cheap or expensive ring against the customers and walk-aways) exceeds the threshold counts as found, and the last one found is named.
/// </summary>
public static class ThemeParkIncPriceFinder
{
	/// <summary>The days a finder looks back (<c>push 0x1E</c>).</summary>
	public const int Days = 30;

	/// <summary>Whether an object belongs to price category <paramref name="category"/> (<c>Pricing[i]</c>: 0 rides, 1 shops, 2 sideshows, 3 photo booths, 4 toilets, 5 all of the first three and facilities).</summary>
	// [BIN:TPI-EXE:0x5B9BEB price category] the type record's +0x600 and the jump table 0x5B9E2C (0x5BA1D8 in the cheap finder, the same cases): 0 a ride (+0x600 0) that is not special
	// (0x5E81D0: +0x5C == 1) or is activated (0x5E8210: +0x12C); 1 a shop (+0x600 1) whose +0xCC is 0; 2 a sideshow (+0x600 2); 3 any type whose +0xCC is set; 4 a thing whose +0x42 has bit 1; 5 +0x600 0, 1,
	// 2 or 5; any other category (above 5) none
	public static bool InCategory( ThemeParkIncPriceObject item, int category ) => category switch
	{
		0 => item.Kind == 0 && (!item.Special || item.Activated),
		1 => item.Kind == 1 && !item.PhotoBooth,
		2 => item.Kind == 2,
		3 => item.PhotoBooth,
		4 => item.Relief,
		5 => item.Kind is 0 or 1 or 2 or 5,
		_ => false,
	};

	/// <summary>
	/// The finder's packed result: the last object found in the low 14 bits, the number found (a byte) from bit 14 and the objects of the category from bit 22.
	/// </summary>
	// [BIN:TPI-EXE:0x5B9B70 too expensive] for each object of the list (world +0x1EAB88, next +0x14) of the category: n = __ftol(0x5E9A40(30) + 0x5E9C00(30)), the customers (+0x110) and walk-aways
	// (+0x198) of the newest min(count, 30) days, each added as an unsigned dword into the x87 stack (fild, faddp: each sum rounded to a single at the control word 0x7F); n 0 counts the object only;
	// else s = the entries of the expensive ring (+0x660; the cheap finder 0x5B9F10 the cheap ring +0x5D8) through 0x57A230, summed the same way; s > 0.0, then s × 100.0 (fmul qword) / n (fidiv), and
	// [scorer +0x154 + 24i] (Pricing[i].TooExpensive; the cheap finder +0x158, TooCheap), a float, below it (fcomp, C0) raises the found count and keeps the object's thing; then the total; the result is
	// ((found & 0xFF) | total << 8) << 14 | (thing & 0x3FFF). The debug line logged when found > total (0x86F844) changes nothing
	// [BIN:TPI-EXE:0x5E9A40 history sum] a thing without a history object (+0x130, allocated by the attraction constructor at 0x5DB5B9 when the type's RunningCost +0x2B4, ChillsYouOut +0x1B0 or
	// HoldsLitter +0x1A8 is set) sums 0.0
	public static uint Find( IEnumerable<ThemeParkIncPriceObject> objects, int category, bool cheap, float threshold )
	{
		var found = 0u;
		var total = 0u;
		ushort last = 0;
		foreach ( var item in objects )
		{
			if ( !InCategory( item, category ) )
				continue;
			var customers = Sum( item.Customers );
			var walkAways = Sum( item.WalkAways );
			var visits = ThemeParkIncX87.Ftol( customers + walkAways );
			if ( visits != 0 )
			{
				var complaints = Sum( cheap ? item.CheapPrices : item.ExpensivePrices );
				if ( complaints > 0f )
				{
					var share = ThemeParkIncX87.Divide( (float)(complaints * 100.0), visits );
					// fcomp sets C0 also for an unordered pair: a NaN share counts
					if ( !(threshold >= share) )
					{
						found++;
						last = item.Thing;
					}
				}
			}
			total++;
		}
		return unchecked( ((found & 0xFF) | total << 8) << 14 | (uint)(last & 0x3FFF) );
	}

	// [BIN:TPI-EXE:0x57A230 ring entry] entry c of the newest min(count, 30): c below the capacity, the head - c, or once wrapped the head - c + the capacity; each fild (unsigned, a zero high
	// dword) and fadd rounds to a single
	private static float Sum( IReadOnlyList<uint>? newestFirst )
	{
		if ( newestFirst == null )
			return 0f;
		var sum = 0f;
		for ( var back = 0; back < Math.Min( newestFirst.Count, Days ); back++ )
			sum = ThemeParkIncX87.Sum( newestFirst[back], sum );
		return sum;
	}
}

/// <summary>
/// What the P3 score callbacks read of the park (docs/reverse/TPI-ADVISOR.md §10): the park's door, the world generator, the park clock, the object list, the bank, the stranded-guest scan and
/// the first-hour counter.
/// </summary>
internal interface IThemeParkIncConditionWorld
{
	/// <summary>The park is open (<c>0x5B1D30</c>: the world's <c>+0x1EAB44</c> is 0).</summary>
	bool ParkOpen { get; }
	/// <summary>One draw of the world generator (<c>0x6493E0</c>).</summary>
	uint WorldDraw();
	/// <summary>The park's age in whole 30-day months (<c>0x608C70</c> divided by <c>0x1792F8648000</c>).</summary>
	int ParkAgeMonths { get; }
	/// <summary>A price finder's packed result over the object list (<c>0x5B9B70</c> too expensive, <c>0x5B9F10</c> too cheap; <see cref="ThemeParkIncPriceFinder.Find"/>).</summary>
	uint FindPrices( int category, bool cheap, float threshold );
	/// <summary>The type word of a thing (<c>+0x16</c>), 0 for none.</summary>
	ushort ThingType( ushort thing );
	/// <summary>The bank's balance (<c>0x5C0740</c>, bank <c>+0x14</c>).</summary>
	int Balance { get; }
	/// <summary>The bank's eight loan records (<c>+0x20 + 32·i</c>).</summary>
	IReadOnlyList<AdvisorLoanSlot> LoanSlots { get; }
	/// <summary>Whether a loan can still be taken (<c>0x5C10A0</c>), which reads the park value through its cache and refreshes it when stale.</summary>
	bool LoanAvailable();
	/// <summary>Whole 30-day months in the red (<c>0x5C0870</c>, 0 while the last balance <c>+0x124</c> is not negative).</summary>
	int MonthsInRed { get; }
	/// <summary>The ride whose exit a stranded person blocks (<c>0x5B7860</c> with 1), 0 for none; each person it examines raises the stamp counter.</summary>
	ushort StrandedRideExit();
	/// <summary>The first-hour counter (<c>0xBFCC4C</c>), which the gates read in minutes.</summary>
	uint FirstHourCounter { get; }
	/// <summary>The analyser's statistics over the park's lists (<see cref="IThemeParkIncStatistics"/>), the P6 callbacks' inputs; taken afresh for each evaluation.</summary>
	IThemeParkIncStatistics Statistics { get; }
	/// <summary><c>StaffPoolInfo.Max&lt;Role&gt;InPark</c> of a staff class (<c>0xA021FC</c>..<c>0xA02210</c>).</summary>
	int MaxInPark( int kind );
	/// <summary><c>AllStaffConstants.StaffRoomCapacity</c> (<c>0xA0229C</c>).</summary>
	int StaffRoomCapacity { get; }
	/// <summary>The analyser's <c>mLifetimeVisitors</c> (<c>0x5B2560</c>: <c>+0x22830</c>), raised once per admission (<c>0x5AEF40</c> from <c>0x5C0E10</c>).</summary>
	int LifetimeVisitors { get; }
	/// <summary>Whether a valid slot of the hire pool holds a candidate of the role (<c>0x630CE0</c> over the 32 slots, the candidate's type <c>+0</c>).</summary>
	bool PoolHasCandidate( ThemeParkIncStaffRole role );
	/// <summary>The littered share (<c>0x5B80D0</c>, <see cref="ThemeParkIncParkAwards.LitterPercent"/>).</summary>
	int LitterPercent { get; }
}

/// <summary>
/// The score callbacks of the condition scan that P3 ports (docs/reverse/TPI-ADVISOR.md §10): the twenty pricing rows (<c>0x725170</c>..<c>0x725ED0</c> over <c>0x725090</c>), the money rows and the
/// ride-exit rows. A callback that names a thing writes the scorer's locate words (<c>+4</c>, <c>+8</c>) through <paramref name="locate"/>.
/// </summary>
internal static partial class ThemeParkIncConditions
{
	/// <summary>One pricing callback: its <c>Pricing[i]</c> index, the finder, whether it is a <c>Lots</c> row, whether it passes the tool-mode filter first, and the scorer word it answers.</summary>
	internal readonly record struct PricingRow( int Index, bool Cheap, bool Lots, bool Filtered, int ScoreOffset );

	// [BIN:TPI-EXE:0x725170 pricing callbacks] the twenty callbacks by thunk (the descriptor's +0x10), each read from its code: the tool-mode filter 0x71C380 first where marked, then 0x725090(i), then the
	// finder (0x5B9B70 too expensive, 0x5B9F10 too cheap) with the same i (pushed before 0x64EAC0, which takes no argument, and taken by the finder), then the scorer word; 0x725C80 (0x16E, a too-cheap
	// Lots row) answers +0x1A4, Pricing[3].TooExpensiveScore, not TooCheapScore
	internal static readonly IReadOnlyDictionary<uint, PricingRow> Pricing = new Dictionary<uint, PricingRow>
	{
		[0x403517] = new( 0, false, false, true, 0x15C ),
		[0x405DAD] = new( 0, true, false, true, 0x160 ),
		[0x401EC4] = new( 1, false, false, true, 0x174 ),
		[0x40830A] = new( 1, true, false, true, 0x178 ),
		[0x4070D6] = new( 2, false, false, true, 0x18C ),
		[0x406771] = new( 2, true, false, true, 0x190 ),
		[0x409EAD] = new( 3, false, false, true, 0x1A4 ),
		[0x40CAFE] = new( 3, true, false, true, 0x1A8 ),
		[0x40CF2C] = new( 4, false, false, true, 0x1BC ),
		[0x40580D] = new( 0, false, true, false, 0x15C ),
		[0x40AA42] = new( 0, true, true, true, 0x160 ),
		[0x4042E1] = new( 1, false, true, false, 0x174 ),
		[0x4035DA] = new( 1, true, true, true, 0x178 ),
		[0x4024A0] = new( 2, false, true, false, 0x18C ),
		[0x40BF7D] = new( 2, true, true, true, 0x190 ),
		[0x40201D] = new( 3, false, true, false, 0x1A4 ),
		[0x40A286] = new( 3, true, true, true, 0x1A4 ),
		[0x40B87F] = new( 4, false, true, false, 0x1BC ),
		[0x405614] = new( 5, false, true, false, 0x1D4 ),
		[0x408BA2] = new( 5, true, true, true, 0x1D8 ),
	};

	/// <summary>The money callbacks by thunk.</summary>
	internal const uint WealthHigh = 0x4088D2, WealthHighRepayLoan = 0x404AE8, TakeLoan = 0x404CE1, InTheRedSixMonths = 0x40C38D, InTheRedThreeMonths = 0x407D60, InTheRedMonthLeft = 0x40686B,
		WagesHigh = 0x4061B8;

	/// <summary>The ride-exit callbacks by thunk: <c>0x722A90</c> (<c>0xE1</c>) and its first-two-plays wrapper <c>0x7264D0</c> (<c>0x18E</c>).</summary>
	internal const uint RideExitBlocked = 0x40B23A, RideExitBlockedFirstPlays = 0x408A9E;

	/// <summary>The scorer word of <c>Lots.Score</c>, the percentage a Lots row needs.</summary>
	internal const int LotsScoreOffset = 0x1F0;
	/// <summary>The scorer word of <c>RideExitBlocked.Score</c>.</summary>
	internal const int RideExitScoreOffset = 0x73C;

	/// <summary>Whether P3 ports the callback (the pricing, money and ride-exit rows), the wages row <c>0x7202D0</c> excepted.</summary>
	internal static bool Ported( uint callback ) => Pricing.ContainsKey( callback ) || Rows.ContainsKey( callback )
		|| callback is WealthHigh or WealthHighRepayLoan or TakeLoan or InTheRedSixMonths or InTheRedThreeMonths or InTheRedMonthLeft or RideExitBlocked or RideExitBlockedFirstPlays;

	/// <summary>The tool-mode filter (<c>0x71C380</c>): <c>UISelectionModeMessageFilter</c> is set and the tool mode is 0.</summary>
	// [BIN:TPI-EXE:0x71C380 tool-mode filter] [scorer +0x28] != 0 (setne) and 0x674280 (the tool mode [0xB20024]) == 0 (sete): both give 1, else 0
	internal static bool Filter( ThemeParkIncAdvisorSettings settings, int toolMode ) => settings.SelectionModeFilter != 0 && toolMode == 0;

	/// <summary>The pricing chance (<c>0x725090</c>): the park open, a world draw modulo 100 at most the row's percentage, and the park old enough.</summary>
	// [BIN:TPI-EXE:0x725090 pricing chance] 0x5B1D30 (the park open) false answers 0 before any draw; i >= 0 reads PercentageChanceToHappen [scorer +0x168 + 24i] and MonthsTilFirst [+0x164 + 24i], i < 0
	// the Breakdown pair [+0x1EC] and [+0x1E8]; 0x6493E0 (the world generator) % 100 (unsigned div) above the percentage (signed jle) answers 0; else the park clock 0x608C70 / 0x1792F8648000 (__alldiv)
	// at least the months (signed setge)
	internal static bool PricingChance( IThemeParkIncConditionWorld world, ThemeParkIncAdvisorSettings settings, int index )
	{
		if ( !world.ParkOpen )
			return false;
		var chance = settings.Word( index >= 0 ? 0x168 + 24 * index : 0x1EC );
		var months = settings.Word( index >= 0 ? 0x164 + 24 * index : 0x1E8 );
		if ( (int)(world.WorldDraw() % 100) > chance )
			return false;
		return world.ParkAgeMonths >= months;
	}

	/// <summary>A pricing callback (<see cref="Pricing"/>).</summary>
	// [BIN:TPI-EXE:0x725170 single pricing row] the finder's found count (bits 14..21) exactly 1 ((r & 0x3FC000) == 0x4000): the locate word = r & 0x3FFF, the locate dword = that thing's +0x16, and the score
	// word; else 0. [BIN:TPI-EXE:0x725710 lots pricing row] a = (r >> 14) & 0xFF (fild qword) not above 1.0 (fcom 0x93A034, C0 or C3) answers 0; else a / (r >> 22) (fdivr) × 100.0f (0x93AC24), each
	// rounded to a single, and Lots.Score [+0x1F0] (fild) above it (fcompp, neither C0 nor C3) answers 0, else the score word; no locate word
	internal static int PricingScore( PricingRow row, IThemeParkIncConditionWorld world, ThemeParkIncAdvisorSettings settings, int toolMode, ref ushort locate, ref int locateData )
	{
		if ( row.Filtered && !Filter( settings, toolMode ) )
			return 0;
		if ( !PricingChance( world, settings, row.Index ) )
			return 0;
		var at = 0x154 + 24 * row.Index + (row.Cheap ? 4 : 0);
		var result = world.FindPrices( row.Index, row.Cheap, BitConverter.Int32BitsToSingle( settings.Word( at ) ) );
		if ( row.Lots )
		{
			var found = (result >> 14) & 0xFF;
			if ( !(found > 1f) )
				return 0;
			var share = ThemeParkIncX87.Quotient( found, result >> 22 ) * 100f;
			return (double)settings.Word( LotsScoreOffset ) > share ? 0 : settings.Word( row.ScoreOffset );
		}
		if ( (result & 0x3FC000) != 0x4000 )
			return 0;
		locate = (ushort)(result & 0x3FFF);
		locateData = world.ThingType( locate );
		return settings.Word( row.ScoreOffset );
	}

	/// <summary>A money callback (0x60 to 0x65).</summary>
	internal static int MoneyScore( uint callback, IThemeParkIncConditionWorld world, ThemeParkIncAdvisorSettings settings, int toolMode )
	{
		switch ( callback )
		{
			// [BIN:TPI-EXE:0x71FEF0 WealthHigh] the tool-mode filter inline ([+0x28] != 0 and 0x674280 == 0); the balance (0x5C0740) above WealthHigh.MoreMoneyThan [+0x4A4] (signed); no loan taken
			// (0x5C0EB0: the records whose +0x30 is set): WealthHigh.Score [+0x4A8]
			case WealthHigh:
				return Filter( settings, toolMode ) && world.Balance > settings.Word( 0x4A4 ) && world.LoanSlots.All( slot => !slot.Bought ) ? settings.Word( 0x4A8 ) : 0;
			// [BIN:TPI-EXE:0x71FF70 WealthHighRepayLoan] the filter; diff = the balance - what the loans owe (0x5C1300, 32 bits); the loan owing least (0x5C1270: a nonzero amount, an unsigned strictly smaller
			// one replaces) none (jl) answers 0; its amount (0x5C1230, fild qword with a zero high dword) × WealthHighRepayLoan.Margin [+0x4AC] (fmul dword, rounded to a single) below diff stored as a single
			// (fcomp, C0, also unordered): WealthHighRepayLoan.Score [+0x4B0]
			case WealthHighRepayLoan:
			{
				if ( !Filter( settings, toolMode ) )
					return 0;
				var difference = (float)unchecked( world.Balance - AdvisorScanCallbacks.TotalDebt( new LoanState( world.LoanSlots ) ) );
				var cheapest = AdvisorScanCallbacks.CheapestLoan( new LoanState( world.LoanSlots ) );
				if ( cheapest < 0 )
					return 0;
				var owed = ThemeParkIncX87.Product( unchecked( (uint)world.LoanSlots[cheapest].Owed ), BitConverter.Int32BitsToSingle( settings.Word( 0x4AC ) ) );
				return owed >= difference ? 0 : settings.Word( 0x4B0 );
			}
			// [BIN:TPI-EXE:0x720080 TakeLoan] the balance below 0 and a loan available (0x5C10A0): TakeLoan.Score [+0x4B4]
			case TakeLoan:
				return world.Balance < 0 && world.LoanAvailable() ? settings.Word( 0x4B4 ) : 0;
			// [BIN:TPI-EXE:0x7200D0 InTheRed] 0x63, 0x64 and 0x65 share the shape: the balance below 0 and no loan available (0x5C10A0), then the months in the red (0x5C0870 / 0x1792F8648000):
			// below 3 InTheRedSixMonths.Score [+0x4B8]; [BIN:TPI-EXE:0x720170 InTheRedThreeMonths] 3 or 4 [+0x4BC]; [BIN:TPI-EXE:0x720210 InTheRedMonthLeft] exactly 5 [+0x4C0]
			case InTheRedSixMonths:
				return world.Balance < 0 && !world.LoanAvailable() && world.MonthsInRed < 3 ? settings.Word( 0x4B8 ) : 0;
			case InTheRedThreeMonths:
				return world.Balance < 0 && !world.LoanAvailable() && world.MonthsInRed is >= 3 and < 5 ? settings.Word( 0x4BC ) : 0;
			case InTheRedMonthLeft:
				return world.Balance < 0 && !world.LoanAvailable() && world.MonthsInRed == 5 ? settings.Word( 0x4C0 ) : 0;
			default:
				throw new ArgumentOutOfRangeException( nameof( callback ) );
		}
	}

	/// <summary>
	/// Whether a loan can still be taken (<c>0x5C10A0</c> over <c>0x5C0EE0</c>): the first of the eight records that is not bought and whose <paramref name="amount"/> is at most the park value
	/// (<paramref name="worth"/>, read once per record through its cache) less what the bought records owe.
	/// </summary>
	internal static bool LoanAvailable( IReadOnlyList<AdvisorLoanSlot> slots, Func<int, long> amount, Func<int> worth )
	{
		for ( var index = 0; index < AdvisorLoanSlot.Count; index++ )
		{
			var owed = 0;
			foreach ( var slot in slots )
				owed = unchecked( owed + slot.Owed );
			// fild, fmul 1.0f (rounded to a single at the control word 0x7F), __ftol
			var value = ThemeParkIncX87.Ftol( ThemeParkIncX87.Product( worth(), 1f ) );
			if ( !slots[index].Bought && !(unchecked( (int)amount( index ) ) > unchecked( value - owed )) )
				return true;
		}
		return false;
	}

	/// <summary>The ride-exit callback (<c>0x722A90</c>): the ride whose exit a stranded person blocks, as the locate word with its type, and <c>RideExitBlocked.Score</c>; 0 without one.</summary>
	// [BIN:TPI-EXE:0x722A90 ride exit blocked] 0x5B7860(&ride, 1) on the analyser; 0 answers 0; else the locate word = the ride, the locate dword = its +0x16, and [scorer +0x73C]
	internal static int RideExitScore( IThemeParkIncConditionWorld world, ThemeParkIncAdvisorSettings settings, ref ushort locate, ref int locateData )
	{
		var ride = world.StrandedRideExit();
		if ( ride == 0 )
			return 0;
		locate = ride;
		locateData = world.ThingType( ride );
		return settings.Word( RideExitScoreOffset );
	}

	private sealed class LoanState( IReadOnlyList<AdvisorLoanSlot> slots ) : IAdvisorMoneyState
	{
		public int Balance => 0;
		public IReadOnlyList<AdvisorLoanSlot> LoanSlots => slots;
		public bool LoanAvailable => false;
		public int MonthsInRed => 0;
		public int ParkMonths => 0;
		public IReadOnlyList<int> WageMonths => Array.Empty<int>();
		public IReadOnlyList<int> IncomeMonths => Array.Empty<int>();
	}
}

/// <summary>One thing of the thing list as the stranded-person scan reads it: its id, its class byte (<c>+2</c>), its stranded mark (<c>+0x1B0</c>, 0 for a thing without one) and its cell (bytes <c>+5</c>, <c>+7</c>).</summary>
public readonly record struct ThemeParkIncStrandedThing( ushort Id, int Class, int Mark, int CellX, int CellY );

/// <summary>The map and the counter the stranded-person scan reads (<see cref="ThemeParkIncStrandedScan"/>).</summary>
public interface IThemeParkIncStrandedMap
{
	/// <summary>The stamp counter raised and returned (<c>0x5D81F0</c>).</summary>
	int NextStamp();
	/// <summary>Whether the cell is on the map.</summary>
	bool InBounds( int x, int y );
	/// <summary>The cell's type (<c>+8</c>).</summary>
	byte Type( int x, int y );
	/// <summary>The cell's link byte (<c>+0xD</c>).</summary>
	byte Link( int x, int y );
	/// <summary>The cell's owner word (<c>+0x10</c>).</summary>
	ushort Owner( int x, int y );
	/// <summary>The first class-3 thing of the cell's chain (<c>0x5D9560</c>) with its type's <c>Info.WhichUIType</c>, null for none.</summary>
	(ushort Thing, int Kind)? Attraction( int x, int y );
}

/// <summary>
/// The stranded-person scan (<c>0x5B7860</c>): over the thing list, newest first, each guest or staff thing has its stranded mark tested (<c>0x60BA30</c>, which raises the stamp counter and clears a mark
/// above it); the first stranded one standing on a path cell whose link byte points at a ride exit names the ride (or itself).
/// </summary>
public static class ThemeParkIncStrandedScan
{
	/// <summary>The classes the scan tests: a guest (1), the staff classes of <c>0x4F93E0</c> (4, 5, 6, 8, 7, 0x14) and 0x12.</summary>
	public static bool Tested( int klass ) => klass is 1 or 4 or 5 or 6 or 7 or 8 or 0x14 or 0x12;

	/// <summary>The neighbour along one of the eight direction bits (<c>0x5D92E0</c>), null for any other byte.</summary>
	// [BIN:TPI-EXE:0x5D92E0 neighbour by direction] the byte - 1 (0..0x7F) through the byte table 0x5D9430 picks one of eight offsets, which 0x5D95D0..0x5D9878 store: 1 (0, -1), 2 (1, -1), 4 (1, 0),
	// 8 (1, 1), 0x10 (0, 1), 0x20 (-1, 1), 0x40 (-1, 0), 0x80 (-1, -1); any other byte answers 0; 0x5D91B0 gives the cell at the offset, none off the map
	public static (int DX, int DY)? Offset( byte direction ) => direction switch
	{
		0x01 => (0, -1), 0x02 => (1, -1), 0x04 => (1, 0), 0x08 => (1, 1), 0x10 => (0, 1), 0x20 => (-1, 1), 0x40 => (-1, 0), 0x80 => (-1, -1), _ => null,
	};

	/// <summary>The scan: the ride (<paramref name="ride"/> true) or the person (false) it stops at, 0 at the list's end. <paramref name="clearMark"/> is told the index of each thing whose mark the query clears.</summary>
	// [BIN:TPI-EXE:0x5B7860 stranded scan] the thing list from 0xAA116C (0x649060) along the older link (0x6490A0, the slot's +8): a thing of class 1, a staff class (0x4F93E0) or class 0x12 runs 0x60BA30;
	// a stranded one: the cell of its bytes +5, +7 (world +0x418 + 72 × (y × 128 + x + 1)) of type 1 (0x67F5B0), its byte +0xD (0x65CC40) through 0x5D92E0, a neighbour of type 0xA (0x67F620), its
	// owner word +0x10 to the owner cell, whose chain (+0x28, next +0xA, 0x5D9560) gives the first class-3 thing, and that thing's type record's +0x600 (0x5DF6D0) 0 stops the walk with the ride (the
	// argument 1) or the person (0); the end of the list answers 0
	// [BIN:TPI-EXE:0x60BA30 stranded query] the stamp counter raised (0x5D81F0); a raised value below the mark +0x1B0 (unsigned jae) clears the mark; it answers mark != 0
	public static ushort Find( IReadOnlyList<ThemeParkIncStrandedThing> things, IThemeParkIncStrandedMap map, bool ride, Action<int>? clearMark = null )
	{
		for ( var index = 0; index < things.Count; index++ )
		{
			var thing = things[index];
			if ( !Tested( thing.Class ) )
				continue;
			var mark = thing.Mark;
			if ( unchecked( (uint)map.NextStamp() ) < unchecked( (uint)mark ) )
			{
				mark = 0;
				clearMark?.Invoke( index );
			}
			if ( mark == 0 )
				continue;
			var (x, y) = (thing.CellX, thing.CellY);
			if ( map.Type( x, y ) != (byte)ParkCellType.Path || Offset( map.Link( x, y ) ) is not { } step || !map.InBounds( x + step.DX, y + step.DY ) )
				continue;
			var (ex, ey) = (x + step.DX, y + step.DY);
			if ( map.Type( ex, ey ) != ParkCellTypes.Exit )
				continue;
			var owner = map.Owner( ex, ey );
			// an owner word of 0 names the record before the first cell, whose chain is empty
			if ( owner == 0 || map.Attraction( (owner - 1) & 0x7F, (owner - 1) >> 7 ) is not { } found || found.Kind != 0 )
				continue;
			return ride ? found.Thing : thing.Id;
		}
		return 0;
	}
}
