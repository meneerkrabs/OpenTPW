namespace OpenTPW;

/// <summary>What a level gives the condition scan's callbacks that the economy does not hold: the object list's things and types, and the stranded-person scan over the thing list.</summary>
internal interface IThemeParkIncScanLevel
{
	/// <summary>The object list (<see cref="ParkEconomy.ThemeParkIncObjectList"/>) as the price finders read it, newest first.</summary>
	IEnumerable<ThemeParkIncPriceObject> PriceObjects( ParkEconomy economy );
	/// <summary>The ride whose exit a stranded person blocks (<c>0x5B7860</c> with 1), raising the stamp counter once per person examined; 0 for none.</summary>
	ushort StrandedRideExit();
	/// <summary>The attraction things (class 3) as the analyser's statistics read them, newest first (<see cref="ThemeParkIncScanAttraction"/>); the economy's own objects unless the level knows more.</summary>
	IReadOnlyList<ThemeParkIncScanAttraction> Attractions( ParkEconomy economy ) => economy.ThemeParkIncScanAttractions();
}

public sealed partial class ParkEconomy
{
	/// <summary>The level's part of the condition scan's world (<see cref="IThemeParkIncScanLevel"/>); null in a headless economy, whose scan reads the economy's objects and finds no stranded person.</summary>
	internal IThemeParkIncScanLevel? TpiScanLevel { get; set; }

	/// <summary>The P3 callbacks' park (<see cref="IThemeParkIncConditionWorld"/>), read from the economy and the level.</summary>
	private sealed class ThemeParkIncConditionWorld( ParkEconomy economy ) : IThemeParkIncConditionWorld
	{
		// [BIN:TPI-EXE:0x5B1D30 park open] 0x64FA30 (the world's +0x1EAB44, the park closed word) == 0
		public bool ParkOpen => economy.IsParkOpen;

		// [BIN:TPI-EXE:0x6493E0 world draw] the world generator, the economy's stream
		public uint WorldDraw() => economy.World.NextWord();

		public int ParkAgeMonths => ThemeParkIncStaff.ParkAgeMonths( economy.Turn );

		public uint FindPrices( int category, bool cheap, float threshold ) =>
			ThemeParkIncPriceFinder.Find( economy.TpiScanLevel?.PriceObjects( economy ) ?? economy.ThemeParkIncPriceObjects(), category, cheap, threshold );

		// [BIN:TPI-EXE:0x7251B7 locate type] the thing table's entry (0xAA18B0 + 20 × thing) +0x16, the object's type word
		public ushort ThingType( ushort thing ) => economy.TpiThingType?.Invoke( thing ) is { } type ? unchecked( (ushort)type ) : (ushort)0;

		// [BIN:TPI-EXE:0x5C0740 bank balance] the bank's +0x14, a 32-bit word
		public int Balance => unchecked( (int)economy.Balance );

		public IReadOnlyList<AdvisorLoanSlot> LoanSlots => economy.LoanSlots();

		public bool LoanAvailable() => economy.ThemeParkIncLoanAvailable();

		// [BIN:TPI-EXE:0x5C0870 time in the red] the last balance +0x124 not negative gives 0; else 0x608D50(+0x128): (world word - the stamp) × the calendar rate / 4 × 10^7, divided by 30 days by the caller
		// (__alldiv 0x1792F8648000): the economy's months since entering the red, which the bank's debit 0x5C07B0 stamps as Theme Park World's 0x4D01F0 does (+0x128 when the new balance is below 0 and
		// +0x124 was not)
		public int MonthsInRed => economy.MonthsSinceEnteringRed();

		public ushort StrandedRideExit() => economy.TpiScanLevel?.StrandedRideExit() ?? 0;

		// [EXT:tpi-capability-gates] the first-hour counter 0xBFCC4C (raised by the world tick 0x64947F whenever the world word >> 2 changes, reset at a new career's first world 0x6A4442, saved as the
		// GMS's mFirstHourTime) is not ticked yet (P7, lead decision 2026-11-26): the gates read 0 minutes, which allows every gated row
		public uint FirstHourCounter => 0;

		public IThemeParkIncStatistics Statistics => new ThemeParkIncStatisticsView( economy.ThemeParkIncScanStaff,
			() => economy.TpiScanLevel is { } level ? level.Attractions( economy ) : economy.ThemeParkIncScanAttractions(), economy.TpiStaff?.Settings.RestLevel ?? 0 );

		// [BIN:TPI-EXE:0x7208FC park maximum] the globals 0xA021FC (handymen), 0xA02200 (mechanics), 0xA02204 (entertainers), 0xA02208 (guards), 0xA0220C (researchers) and 0xA02210 (gardeners) hold
		// StaffPoolInfo.Max<Role>InPark of the level's Standard.sam, which the park-maximum check 0x631490 reads too
		public int MaxInPark( int kind ) => economy.TpiStaff is { } staff && RoleOfKind( kind ) is { } role ? staff.Settings.Roles[role].MaxInPark : 0;

		// [BIN:TPI-EXE:0x72443F staff room capacity] the global 0xA0229C, AllStaffConstants.StaffRoomCapacity
		public int StaffRoomCapacity => economy.TpiStaff?.Settings.StaffRoomCapacity ?? 0;

		// [BIN:TPI-EXE:0x5B2560 lifetime visitors] the analyser's +0x22830, raised only by 0x5AEF40 from the admission's booking 0x5C0E10: the economy's admissions (BookAdmission, the same port)
		public int LifetimeVisitors => unchecked( (int)economy.Counters[ParkCounters.Admissions] );

		// [BIN:TPI-EXE:0x630CE0 pool slot] i below 32 (unsigned jae) and the slot's valid byte +0x11 give the 32-byte candidate at the world's +32·i, whose type +0 is the role (0 handyman, 1 mechanic, ...,
		// the hire switch 0x630D10); a candidate being placed (+0x12) is still valid
		public bool PoolHasCandidate( ThemeParkIncStaffRole role ) => economy.TpiStaff?.Slots.Any( slot => slot?.Role == role ) ?? false;

		public int LitterPercent => ThemeParkIncParkAwards.LitterPercent( economy.TpiAwardPark ?? new ThemeParkIncEconomyCells( economy ) );

		private static ThemeParkIncStaffRole? RoleOfKind( int kind ) => kind switch
		{
			4 => ThemeParkIncStaffRole.Mechanic,
			5 => ThemeParkIncStaffRole.Handyman,
			6 => ThemeParkIncStaffRole.Entertainer,
			7 => ThemeParkIncStaffRole.Guard,
			8 => ThemeParkIncStaffRole.Researcher,
			0x14 => ThemeParkIncStaffRole.Gardener,
			_ => null
		};
	}

	/// <summary>The cells of the economy's map as the park measures read them, for an economy without a level (no staff or attraction list).</summary>
	private sealed class ThemeParkIncEconomyCells( ParkEconomy economy ) : IThemeParkIncAwardPark
	{
		public byte CellType( int x, int y ) => economy.Litter.Cells?.PrimaryTypeAt( x, y ) ?? 0;
		public bool HasLitter( int x, int y ) => economy.Litter.TypeAt( x, y ) != LitterType.None;
		public bool HasTrackRecord( int x, int y ) => economy.Litter.Cells is { } cells && StaffPlacementRules.IsTrackRecordCell( cells, x, y );
		public short Security( int x, int y ) => economy.Litter.Environment.At( x, y ).Security;
		public IReadOnlyList<ThemeParkIncAwardStaff> Staff => Array.Empty<ThemeParkIncAwardStaff>();
		public IReadOnlyList<ThemeParkIncAwardAttraction> Attractions => Array.Empty<ThemeParkIncAwardAttraction>();
	}

	/// <summary>The staff things as the analyser's statistics read them (<see cref="ThemeParkIncScanStaff"/>): the placed members, newest first; a dismissed member leaves the list at once.</summary>
	// [BIN:TPI-EXE:0x637E43 destroyed flag] the destroy 0x637C40 sets a thing's byte +3 before the turn's deferred free; OpenTPW removes a dismissed member at once, so the flag is never seen set
	internal IReadOnlyList<ThemeParkIncScanStaff> ThemeParkIncScanStaff() => TpiStaff?.Members.Select( member => new ThemeParkIncScanStaff( unchecked( (ushort)member.ThingId ),
		ThemeParkIncStatistics.KindOf( member.Role ), false, ThemeParkIncStaffWorld.DisplayCategory( member ), member.State, member.Energy, member.PatrolArea ) ).ToArray()
		?? Array.Empty<ThemeParkIncScanStaff>();

	/// <summary>
	/// The attraction things as the analyser's statistics read them without a level: the objects of the object list with an economy record, their type's keys from the catalogue (which keeps no
	/// <c>UsageInfo.IsInfoDesk</c>, <c>UsageInfo.ThinkingSpace</c>, <c>UsageInfo.TrainingRoom</c> or <c>Info.GenderSpecific</c>: the level's list has them).
	/// </summary>
	internal IReadOnlyList<ThemeParkIncScanAttraction> ThemeParkIncScanAttractions()
	{
		var list = new List<ThemeParkIncScanAttraction>();
		foreach ( var entry in ThemeParkIncObjectList )
		{
			if ( entry <= 0 || !objects.TryGetValue( entry, out var item ) || !Catalog.TryGet( item.InfoId, out var info ) )
				continue;
			var flags = (info.ProvidesRelief ? ThemeParkIncStatistics.Relief : 0) | (info.ChillsYouOut ? ThemeParkIncStatistics.StaffRoom : 0)
				| (info.RequiresWatering ? ThemeParkIncStatistics.Plant : 0);
			list.Add( ThemeParkIncScanAttractionOf( item, ThemeParkIncThingOf( entry ), unchecked( (ushort)item.InfoId ), info.WhichUIType, flags, 0, info.IsPhotoBooth ? 1 : 0, 0 ) );
		}
		return list;
	}

	/// <summary>An object with an economy record as the statistics read it, its type's keys given.</summary>
	internal ThemeParkIncScanAttraction ThemeParkIncScanAttractionOf( ParkObjectState item, ushort thing, ushort type, int kind, int flags, int infoDesk, int photoBooth, int gender, bool? open = null ) =>
		new( thing, type, kind, !IsThemeParkIncSpecialRidePending( item.Id ), item.Level, open ?? item.IsOpen, flags, (float)item.Repair, ReadThemeParkIncScript( item, PlantCondition ),
			ReadThemeParkIncScript( item, PlantDead ), infoDesk, photoBooth, gender );

	/// <summary>
	/// The object list as the price finders read it without a level: the objects with an economy record, from the catalogue (an attraction thing without a record, an obstacle or a tool entry, is the
	/// level's to describe).
	/// </summary>
	internal IEnumerable<ThemeParkIncPriceObject> ThemeParkIncPriceObjects()
	{
		foreach ( var entry in ThemeParkIncObjectList )
			if ( entry > 0 && objects.TryGetValue( entry, out var item ) && Catalog.TryGet( item.InfoId, out var info ) )
				yield return ThemeParkIncPriceObjectOf( item, info.WhichUIType, info.IsPhotoBooth, info.ProvidesRelief, info.IsSpecial, ThemeParkIncHasHistory( info ), ThemeParkIncThingOf( entry ) );
	}

	/// <summary>Whether an object of the type has a history object (<c>+0x130</c>): the attraction constructor allocates it when the type has a running cost, is a rest area or holds litter.</summary>
	// [BIN:TPI-EXE:0x5DB5B9 history object] the type's +0x2B4 (Upgrades[0].RunningCost, also stored as the thing's +0x84), +0x1B0 (UsageInfo.ChillsYouOut) or +0x1A8 (UsageInfo.HoldsLitter) nonzero:
	// 0x86FED9(0x14C8) and the constructor 0x5E9DC0; else +0x130 stays 0
	internal static bool ThemeParkIncHasHistory( EconomyObjectInfo info ) =>
		info.Upgrades.Count > 0 && info.Upgrades[0].RunningCost != 0 || info.ChillsYouOut || info.HoldsLitter;

	/// <summary>An object with an economy record as the price finders read it (<see cref="ThemeParkIncPriceObject"/>).</summary>
	internal ThemeParkIncPriceObject ThemeParkIncPriceObjectOf( ParkObjectState item, int kind, bool photoBooth, bool relief, bool special, bool history, ushort thing )
	{
		IReadOnlyList<uint>? Ring( DailyRing ring )
		{
			if ( !history )
				return null;
			var entries = new uint[ring.Count];
			for ( var back = 0; back < entries.Length; back++ )
				entries[back] = ring.TryGet( back, out var value ) ? unchecked( (uint)value ) : 0;
			return entries;
		}
		// the walk-aways' ring (+0x198) is kept as the list of the last 30 days, oldest first (EndObjectDay)
		IReadOnlyList<uint>? walkAways = history ? item.WalkAwayDays.AsEnumerable().Reverse().Select( value => unchecked( (uint)value ) ).ToArray() : null;
		return new ThemeParkIncPriceObject( thing, kind, photoBooth, relief, special, TpiSpecialRides?.IsActivated( item.Id ) ?? false, Ring( item.CustomersRing ), walkAways,
			Ring( item.CheapPriceRing ), Ring( item.ExpensivePriceRing ) );
	}

	/// <summary>
	/// Whether a loan can still be taken (<c>0x5C10A0</c>): over the eight loan records in order, the first that is not bought and whose amount the park's credit covers.
	/// </summary>
	// [BIN:TPI-EXE:0x5C10A0 loan available] for i = 0..7 the credit test 0x5C0EE0(&copy, i), then the copy's bought word (+0x14 of the copy, the record's +0x30) clear and its test word (+0) set answers 1;
	// none answers 0. [BIN:TPI-EXE:0x5C0EE0 credit test] owed = the sum over the eight records of (term +0x28 - repaid +0x34) × instalment +0x2C where +0x30 is set (32 bits); the park value 0x5AFFB0(20)
	// on the analyser (the net worth, its cache refreshed when older than 20, ParkEconomy.NetWorth), fild and fmul 1.0f (0x93DDD4, rounded to a single at the control word 0x7F), __ftol; the record's
	// amount (+0x20 + 32·i) above value - owed (signed jg) writes 0 to its test word, else 1, and copies the record out. The stored test word is read again only by the loan window, which runs the test first.
	// The eight records hold the offers LoanInfo[0..7] of the level's Standard.sam: a record without an offer has the amount 0
	internal bool ThemeParkIncLoanAvailable() =>
		ThemeParkIncConditions.LoanAvailable( LoanSlots(), index => Settings.Loans.FirstOrDefault( offer => offer.Index == index )?.Amount ?? 0, () => NetWorth( 20 ) );

	private void AttachThemeParkIncConditions()
	{
		if ( TpiAdvisor != null )
			TpiAdvisor.Conditions = new ThemeParkIncConditionWorld( this );
	}
}
