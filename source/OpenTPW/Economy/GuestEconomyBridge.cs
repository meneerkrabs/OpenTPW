namespace OpenTPW;

/// <summary>
/// Connects <see cref="GuestSimulation"/> to <see cref="ParkEconomy"/>: admission goes through
/// <see cref="ParkEconomy.TryAdmitVisitor"/> (the economy's entrance fee, <c>BankAccountInfo.InitialAdmissionFee</c>
/// until changed; the guests' walk to the booth reads the open/closed state through <see cref="ParkClosed"/>), shop and sideshow visits through <see cref="ParkEconomy.TryBuy"/>
/// and <see cref="ParkEconomy.PlaySideshow"/>, ride visits through <see cref="ParkEconomy.RecordRideUse"/>.
/// Attractions are matched to economy objects with <see cref="Link"/>; unlinked attractions are free.
/// It also supplies <see cref="IParkGuestStatistics"/> from the guests for rating, tickets and challenges, and
/// <see cref="IRideOperations"/> from the linked rides' scripts for the wear step.
/// </summary>
public sealed class GuestEconomyBridge : IGuestPayments, IParkGuestStatistics, IRideOperations
{
	private readonly Dictionary<int, int> instances = new();

	public GuestEconomyBridge( Func<ParkEconomy> economy, GuestSimulation guests )
	{
		Economy = economy ?? throw new ArgumentNullException( nameof( economy ) );
		Guests = guests ?? throw new ArgumentNullException( nameof( guests ) );
	}

	/// <summary>Resolves the current economy (a park load replaces the instance).</summary>
	public Func<ParkEconomy> Economy { get; }
	public GuestSimulation Guests { get; }

	public void Link( int attractionId, int economyInstanceId ) => instances[attractionId] = economyInstanceId;

	public void Unlink( int attractionId ) => instances.Remove( attractionId );

	public bool TryGetInstance( int attractionId, out int instanceId ) => instances.TryGetValue( attractionId, out instanceId );

	/// <summary>The running state, riders and speed of the ride linked to an economy object, read from its script.</summary>
	// [BIN:STP-PPC:0x100B5BE0 ride script variable] the wear step reads script variables 9 (VAR_RUNNING), 5 (VAR_ONRIDE), 2 and 3 and the script's speed (+0xC0, 0x100B5B40); 0x100B57D4 writes 4 (VAR_BREAKSTAT) and 8 (VAR_WORN)
	public bool TryGet( int instanceId, out RideOperation operation )
	{
		foreach ( var (attractionId, linked) in instances )
		{
			if ( linked != instanceId )
				continue;
			var attraction = Guests.Attractions.FirstOrDefault( candidate => candidate.AttractionId == attractionId );
			if ( attraction == null )
				break;
			// [BIN:TPI-EXE:0x5E2602 wear tick running] Theme Park Inc's wear tick takes the ride as running while VAR_RUNNING is above 0 (testl, jg); Theme Park World's wear step keeps its nonzero test
			var running = Economy().TpiStaff != null ? attraction.RunningVariable > 0 : attraction.IsRunning;
			operation = new RideOperation( running, attraction.RidersOnBoard, attraction.Speed );
			return true;
		}
		operation = default;
		return false;
	}

	public int AdmissionFee => Economy().EntranceFee;

	public bool ParkClosed => !Economy().IsParkOpen;

	public ParkLitter? Litter => Economy().Litter;

	public bool TryPayAdmission( out int feePaid ) => Economy().TryAdmitVisitor( out feePaid );

	public int PayThemeParkIncAdmission() => Economy().AdmitThemeParkIncVisitor();

	public bool TryPayVisit( IRideVisitorBridge attraction, long guestMoney, out int pricePaid ) => TryPayVisit( attraction, guestMoney, out pricePaid, out _ );

	public bool TryPayVisit( IRideVisitorBridge attraction, long guestMoney, out int pricePaid, out bool? won )
	{
		pricePaid = 0;
		won = null;
		if ( !instances.TryGetValue( attraction.AttractionId, out var instance ) )
			return true;
		var economy = Economy();
		if ( economy.Rules.ThemeParkInc )
		{
			// [BIN:TPI-EXE:0x619670 fee recorded] Theme Park Inc's boarding records the price and moves no money (SettlesAtExit)
			if ( attraction.Kind == RideVisitorKind.Ride )
				economy.RecordRideUse( instance );
			var admitted = economy.TryAdmitVisit( instance, guestMoney, out pricePaid, out won );
			// [EXT:tpi-twp-guest-rules] Theme Park Inc's boarding of a Theme Park World guest stands in for the native guest's admission (state 20, 0x61A77E), which follows the price test (0x61243A
			// refuses before it): only an admitted guest posts its challenge events; a native guest posts them from its own state 20 (ThemeParkIncRideAdmitted) and never boards through here
			if ( admitted && attraction.Kind == RideVisitorKind.Ride )
				economy.ThemeParkIncRideAdmitted( instance );
			return admitted;
		}
		switch ( attraction.Kind )
		{
			case RideVisitorKind.Shop:
				return economy.TryBuy( instance, guestMoney, out pricePaid );
			case RideVisitorKind.Sideshow:
				var played = economy.PlaySideshow( instance, guestMoney, out pricePaid, out var result );
				won = played ? result : null;
				return played;
			default:
				economy.RecordRideUse( instance );
				return economy.TryPayRideFare( instance, guestMoney, out pricePaid );
		}
	}

	public ThemeParkIncThingWords? ThemeParkIncThing( IRideVisitorBridge attraction ) =>
		instances.TryGetValue( attraction.AttractionId, out var instance ) ? Economy().ThemeParkIncThingWordsOf( instance ) : null;

	public void ThemeParkIncTakings( IRideVisitorBridge attraction, int fee )
	{
		if ( instances.TryGetValue( attraction.AttractionId, out var instance ) )
			Economy().ThemeParkIncTakings( instance, fee );
	}

	public void ThemeParkIncCustomer( IRideVisitorBridge attraction )
	{
		if ( instances.TryGetValue( attraction.AttractionId, out var instance ) )
			Economy().RecordCustomer( instance );
	}

	public void ThemeParkIncCostBooked( IRideVisitorBridge attraction, int amount )
	{
		if ( instances.TryGetValue( attraction.AttractionId, out var instance ) )
			Economy().ThemeParkIncCostBooked( instance, amount );
	}

	public void ThemeParkIncWinner( IRideVisitorBridge attraction )
	{
		if ( instances.TryGetValue( attraction.AttractionId, out var instance ) )
			Economy().ThemeParkIncWinner( instance );
	}

	public int ThemeParkIncPrimedBy( IRideVisitorBridge attraction ) =>
		instances.TryGetValue( attraction.AttractionId, out var instance ) ? Economy().ThemeParkIncPrimedBy( instance ) : 0;

	public void PrimeThemeParkIncToilet( IRideVisitorBridge attraction, int guestId )
	{
		if ( instances.TryGetValue( attraction.AttractionId, out var instance ) )
			Economy().PrimeThemeParkIncToilet( instance, guestId );
	}

	public void ThemeParkIncPranksterLeaves( ushort guestId ) => Economy().TpiTagTube?.DeleteKeyed( guestId );

	public int ThemeParkIncGoodsCost( IRideVisitorBridge attraction ) =>
		instances.TryGetValue( attraction.AttractionId, out var instance ) ? Economy().ThemeParkIncGoodsCostOf( instance ) : 0;

	public void ThemeParkIncRideAdmitted( IRideVisitorBridge attraction )
	{
		if ( instances.TryGetValue( attraction.AttractionId, out var instance ) )
			Economy().ThemeParkIncRideAdmitted( instance );
	}

	public bool SettlesAtExit => Economy().Rules.ThemeParkInc;

	public bool AwaitsActivation( IRideVisitorBridge attraction ) =>
		instances.TryGetValue( attraction.AttractionId, out var instance ) && Economy().IsThemeParkIncSpecialRidePending( instance );

	public void SettleVisit( IRideVisitorBridge attraction, int fee, bool? won )
	{
		if ( instances.TryGetValue( attraction.AttractionId, out var instance ) )
			Economy().SettleVisit( instance, fee, won );
	}

	public void ReliefUsed( IRideVisitorBridge attraction, int toiletByte )
	{
		if ( instances.TryGetValue( attraction.AttractionId, out var instance ) )
			Economy().UseRelief( instance, toiletByte );
	}

	public void VisitFinished( IRideVisitorBridge attraction )
	{
		if ( instances.TryGetValue( attraction.AttractionId, out var instance ) )
			Economy().RecordUseFinished( instance );
	}

	public void UseSatisfaction( IRideVisitorBridge attraction, int change )
	{
		if ( instances.TryGetValue( attraction.AttractionId, out var instance ) )
			Economy().RecordUseSatisfaction( instance, change );
	}

	public void WalkedAway( IRideVisitorBridge attraction )
	{
		if ( instances.TryGetValue( attraction.AttractionId, out var instance ) )
			Economy().RecordWalkAway( instance );
	}

	public void PriceTested( int category, int value ) => Economy().PriceStatistics.Record( category, value );

	public void PriceVerdict( IRideVisitorBridge attraction, bool cheap, bool expensive, bool declined )
	{
		if ( instances.TryGetValue( attraction.AttractionId, out var instance ) )
			Economy().RecordPriceVerdict( instance, cheap, expensive, declined );
	}

	public void ArrivalCreated() => Economy().StatisticsHistory.RecordArrival();

	public void StayEnded( int days ) => Economy().StatisticsHistory.RecordStay( days );

	public int PeopleInPark => Guests.GetStatistics().InPark;

	public int GuestCensus => ParkGate.CountCensus( Guests );

	// [BIN:STP-PPC:0x100C19E4 average happiness] 0.0 while the park is closed (0x100C3524), otherwise the single mean of each in-park guest's (u8)trunc(happiness), not the mean of the raw values (PPC-scenarios, golden tickets)
	public float AverageHappiness
	{
		get
		{
			if ( !Economy().IsParkOpen )
				return 0f;
			int count = 0, sum = 0;
			foreach ( var guest in Guests.Guests )
			{
				if ( !Guests.IsInPark( guest ) )
					continue;
				count++;
				sum += (byte)(int)guest.Happiness;
			}
			return count == 0 ? 0f : (float)sum / count;
		}
	}

	public int CountHappierThan( int happiness ) => Guests.Guests.Count( guest => Guests.IsInPark( guest ) && guest.Happiness >= happiness );

	private IEnumerable<Guest> CensusGuests => Guests.Guests.Where( guest => ParkGate.CountedInCensus( Guests, guest ) );

	// [BIN:TPW-EXE:0x004C93F0 guests needing] every guest thing on a census cell whose meter (thirst +0x1A4, hunger +0x1A8, toilet +0x1AC), truncated to its low byte (0x67A830), is above the byte argument as an unsigned compare
	public int CountGuestsNeeding( GuestNeedMeter meter, int threshold )
	{
		var limit = threshold & 0xFF;
		return CensusGuests.Count( guest => MeterMath.Byte( meter switch { GuestNeedMeter.Thirst => guest.Thirst, GuestNeedMeter.Hunger => guest.Hunger, _ => guest.Toilet } ) > limit );
	}

	// [BIN:TPW-EXE:0x004C91C0 guests at the gate] the guests waiting at the booth (state 3) on the two ticket booth cells
	public int GuestsAtGate => Guests.GuestsWaitingAtBooths();

	// [BIN:TPW-EXE:0x004C9530 balloons] the census guests with +0x210 nonzero
	public int GuestsWithBalloons => CensusGuests.Count( guest => guest.HasBalloon );

	// [BIN:TPW-EXE:0x004C95D0 costumes] the census guests with +0x24 equal to 2
	public int GuestsInCostume => CensusGuests.Count( guest => guest.InCostume );

	// [BIN:TPW-EXE:0x004C7BB0 average happiness] 0 while the park is closed (0x51A280); else each census guest's happiness (+0x19C) truncated to its low byte is added in an integer sum (0x67A830), and the sum is divided by the count in the x87 (24-bit) as a single; 0 without a guest
	public float CensusHappiness
	{
		get
		{
			if ( !Economy().IsParkOpen )
				return 0f;
			int count = 0, sum = 0;
			foreach ( var guest in CensusGuests )
			{
				count++;
				sum += MeterMath.Byte( guest.Happiness );
			}
			return count == 0 ? 0f : (float)sum / count;
		}
	}

	// [BIN:TPW-EXE:0x004C9750 unhappy percent] every guest thing (type 1) on a census cell (0x004FA990) counts; the happiness (+0x19C) truncated to a byte is compared strictly below the argument (a signed compare), and the result is that count x 100 divided by the census guests (signed), 0 without guests
	public int CensusPercentBelowHappiness( int happiness )
	{
		var total = 0;
		var below = 0;
		foreach ( var guest in CensusGuests )
		{
			total++;
			if ( MeterMath.Byte( guest.Happiness ) < happiness )
				below++;
		}
		return total == 0 ? 0 : unchecked( below * 100 ) / total;
	}

	/// <summary>The percentage of the in-park guests holding a balloon (challenge type 9).</summary>
	// [BIN:STP-PPC:0x100CE7B4 challenge types 9 and 10] percent = trunc(100 × in-park guests holding a balloon (guest +0x210, 0x100C3BEC) or wearing a costume (+0x24 == 2, 0x100C3CD0) / in-park guests), 0 without guests
	// [BIN:TPW-EXE:0x004D1746 challenge types 9 and 10] the same on the PC: the counts 0x004C9530 (+0x210 set) and 0x004C95D0 (+0x24 == 2) of the guests on a park cell (0x004FA990) times 100, divided (signed) by the in-park count 0x004C9130
	public int KidsWithBalloonsPercent => Percent( guest => guest.HasBalloon );

	/// <summary>The percentage of the in-park guests wearing a costume (challenge type 10).</summary>
	public int KidsWithCostumesPercent => Percent( guest => guest.InCostume );

	private int Percent( Func<Guest, bool> holds )
	{
		int inPark = 0, count = 0;
		foreach ( var guest in Guests.Guests )
		{
			if ( !Guests.IsCountedInPark( guest ) )
				continue;
			inPark++;
			if ( holds( guest ) )
				count++;
		}
		return inPark == 0 ? 0 : count * 100 / inPark;
	}
}
