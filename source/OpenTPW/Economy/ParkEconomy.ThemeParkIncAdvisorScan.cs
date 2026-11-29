namespace OpenTPW;

/// <summary>What a level gives the condition scan's callbacks that the economy does not hold: the object list's things and types, and the stranded-person scan over the thing list.</summary>
internal interface IThemeParkIncScanLevel
{
	/// <summary>The object list (<see cref="ParkEconomy.ThemeParkIncObjectList"/>) as the price finders read it, newest first.</summary>
	IEnumerable<ThemeParkIncPriceObject> PriceObjects( ParkEconomy economy );
	/// <summary>The ride whose exit a stranded person blocks (<c>0x5B7860</c> with 1), raising the stamp counter once per person examined; 0 for none.</summary>
	ushort StrandedRideExit();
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

		public IEnumerable<ThemeParkIncPriceObject> PriceObjects => economy.TpiScanLevel?.PriceObjects( economy ) ?? economy.ThemeParkIncPriceObjects();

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
	}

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
	// amount (+0x20 + 32·i) above value - owed (signed jg) writes 0 to its test word, else 1, and copies the record out. The stored test word is read again only by the loan window, which runs the test first
	internal bool ThemeParkIncLoanAvailable()
	{
		var slots = LoanSlots();
		for ( var index = 0; index < AdvisorLoanSlot.Count; index++ )
		{
			var owed = 0;
			foreach ( var slot in slots )
				owed = unchecked( owed + slot.Owed );
			var worth = ThemeParkIncX87.Ftol( ThemeParkIncX87.Product( NetWorth( 20 ), 1f ) );
			var amount = Settings.Loans.FirstOrDefault( offer => offer.Index == index )?.Amount ?? 0;
			var covered = !(unchecked( (int)amount ) > unchecked( worth - owed ));
			if ( !slots[index].Bought && covered )
				return true;
		}
		return false;
	}

	private void AttachThemeParkIncConditions()
	{
		if ( TpiAdvisor != null )
			TpiAdvisor.Conditions = new ThemeParkIncConditionWorld( this );
	}
}
