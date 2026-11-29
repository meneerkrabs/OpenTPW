namespace OpenTPW;

/// <summary>
/// Where guests pay. When set on <see cref="GuestSimulation.Payments"/> it is the single source of
/// the entrance fee and of every charge (the park economy, <see cref="GuestEconomyBridge"/>); the
/// simulation keeps no money totals of its own, only the guests' purses and the
/// <see cref="GuestSimulation.MoneySpent"/> event.
/// </summary>
public interface IGuestPayments
{
	/// <summary>Current entrance fee shown at the ticket booth.</summary>
	int AdmissionFee { get; }
	/// <summary>Books admission at the booth. False only when the park refuses it (bankrupt); the guest's purse is not read, and a closed park stops guests on their walk to the booth (<see cref="ParkClosed"/>).</summary>
	bool TryPayAdmission( out int feePaid );
	/// <summary>
	/// Books the admission of a Theme Park Inc native guest, which no state of the park refuses (<c>0x5C0E10</c>), and returns the fee booked. The park economy books it unconditionally
	/// (<see cref="ParkEconomy.AdmitThemeParkIncVisitor"/>); by default a payer books it through <see cref="TryPayAdmission"/>, and one that refuses books nothing and returns its fee (0 for none).
	/// </summary>
	int PayThemeParkIncAdmission()
	{
		TryPayAdmission( out var fee );
		return fee;
	}
	/// <summary>True while the park is closed (the world variable <c>mParkClosed</c>): every guest that gets to decide heads home (<see cref="GuestLifecycle"/>).</summary>
	bool ParkClosed => false;
	/// <summary>Charges a shop or sideshow visit (0 for rides, which only count the use).</summary>
	bool TryPayVisit( IRideVisitorBridge attraction, long guestMoney, out int pricePaid );
	/// <summary>The same, with a sideshow's result (<paramref name="won"/>, null when the payer does not play sideshows out).</summary>
	bool TryPayVisit( IRideVisitorBridge attraction, long guestMoney, out int pricePaid, out bool? won )
	{
		won = null;
		return TryPayVisit( attraction, guestMoney, out pricePaid );
	}
	/// <summary>
	/// True when the money of a use moves when the guest leaves, not when it boards (Theme Park Inc: the payment step 0x6126D0 and the cost booking 0x612740 run in the exit). <see cref="TryPayVisit(IRideVisitorBridge, long, out int)"/>
	/// then only checks and prices the visit, and <see cref="SettleVisit"/> books it.
	/// </summary>
	bool SettlesAtExit => false;
	/// <summary>Books a finished use (<see cref="SettlesAtExit"/>): the fee the guest recorded at boarding and, for a sideshow, whether it won.</summary>
	void SettleVisit( IRideVisitorBridge attraction, int fee, bool? won ) { }
	/// <summary>A guest has left the attraction (the original's use counter, +412, rises on release).</summary>
	void VisitFinished( IRideVisitorBridge attraction ) { }
	/// <summary>A guest finished a use with this happiness change (three times the difference of the guest's happiness bytes after and at joining the queue): the attraction's satisfaction average (tp.exe <c>0x004E1E00</c>).</summary>
	void UseSatisfaction( IRideVisitorBridge attraction, int change ) { }
	/// <summary>A guest used a relief object with this toilet meter (as a byte): the toilet's gauge wears (tp.exe 0x004E2440).</summary>
	void ReliefUsed( IRideVisitorBridge attraction, int toiletByte ) { }
	/// <summary>A guest refused the attraction's price at its stand point and walked away (the ride's walk-away count, tp.exe <c>0x004E1670</c>).</summary>
	void WalkedAway( IRideVisitorBridge attraction ) { }
	/// <summary>The price test recorded a perception value in a park statistic category (tp.exe <c>0x004C74B0</c>).</summary>
	void PriceTested( int category, int value ) { }
	/// <summary>Theme Park Inc's price test (Game.exe <c>0x6120C0</c>) raised the attraction's cheap-price, expensive-price and (sideshows) declined rings.</summary>
	void PriceVerdict( IRideVisitorBridge attraction, bool cheap, bool expensive, bool declined ) { }
	/// <summary>The park's litter by cell, where guests drop theirs (null: litter is not kept).</summary>
	ParkLitter? Litter => null;
	/// <summary>The vehicle's group dropped one more guest off: the analyser's running arrivals rise by one (tp.exe <c>0x004CF3E0</c>, <c>+0x20CC0</c>).</summary>
	void ArrivalCreated() { }
	/// <summary>A guest that paid its admission reached the stop to leave after <paramref name="days"/> days in the park: the analyser's stay ring takes it (tp.exe <c>0x004C7600</c>).</summary>
	void StayEnded( int days ) { }
	/// <summary>
	/// Theme Park Inc: the attraction is a special ride that awaits its activation (<c>0x6242F0</c> does not free it), which a guest's attraction score refuses (<c>0x6101FD</c>). False in Theme Park World
	/// and for an attraction without an economy record.
	/// </summary>
	bool AwaitsActivation( IRideVisitorBridge attraction ) => false;

	// ---- Theme Park Inc's native guests' use of an attraction (phase P3b, docs/reverse/TPI-GUESTS.md) ----

	/// <summary>The thing words a native guest's use reads (price, cost of goods, quality, win byte, amount); null without an economy record, which reads the bridge's own words.</summary>
	ThemeParkIncThingWords? ThemeParkIncThing( IRideVisitorBridge attraction ) => null;
	/// <summary>The use's income booking (<c>0x5E5DE0</c>): the bank takes the fee, the object's takings rise.</summary>
	void ThemeParkIncTakings( IRideVisitorBridge attraction, int fee ) { }
	/// <summary>A customer of the attraction (<c>0x5E5DA0</c>): its daily and monthly customers rise.</summary>
	void ThemeParkIncCustomer( IRideVisitorBridge attraction ) { }
	/// <summary>The cost booking <c>0x5E60E0</c> of a sale's goods or a won play's prize.</summary>
	void ThemeParkIncCostBooked( IRideVisitorBridge attraction, int amount ) { }
	/// <summary>A successful use of the attraction (<c>0x5E61D0</c>): its daily winners ring rises (phase P4a).</summary>
	void ThemeParkIncWinner( IRideVisitorBridge attraction ) { }
	/// <summary>The thing word <c>+0x3C</c> (<c>mBooby</c>): the id of the prankster that primed the toilet, 0 for none or without an economy record (phase P4a).</summary>
	int ThemeParkIncPrimedBy( IRideVisitorBridge attraction ) => 0;
	/// <summary>Writes the thing word <c>+0x3C</c>: a prankster primes the toilet with its id, a victim's visit clears it (0); dropped without an economy record (phase P4a).</summary>
	void PrimeThemeParkIncToilet( IRideVisitorBridge attraction, int guestId ) { }
	/// <summary>A guest with a prank code leaves on the vehicle (state 30, <c>0x6187A6</c>): the tag tube's rows keyed by its id are flagged (<c>0x636B10</c>; phase P4a).</summary>
	void ThemeParkIncPranksterLeaves( ushort guestId ) { }
	/// <summary>A shop's cost of goods for one sale (<c>0x5E63E0</c>); 0 without an economy record.</summary>
	int ThemeParkIncGoodsCost( IRideVisitorBridge attraction ) => 0;
	/// <summary>The challenge events of a guest the attraction took (state 20's entry <c>0x61A77E</c>).</summary>
	void ThemeParkIncRideAdmitted( IRideVisitorBridge attraction ) { }
}
