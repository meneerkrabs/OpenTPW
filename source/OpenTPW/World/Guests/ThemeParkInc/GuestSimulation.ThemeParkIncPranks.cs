namespace OpenTPW;

// Theme Park Inc's native guest pranks, phase P4a (docs/reverse/TPI-GUESTS.md): the walk to a litter bin for the prank (state 10, 0x617140), the walk to a plant for the prank (state 11, 0x617440), the
// plant search (0x618EF0, whose loop body from 0x618F30 tests the plant's flag and its VAR_PRANKED and VAR_ONFIRE), the prank tail the states share (0x614F14) and the toilet prank's priming and victim
// in a relief visit (0x612FD7). The walk step and the route search stay Theme Park World's ([EXT:tpi-twp-guest-rules]) unless --tpi-native-walk runs Theme Park Inc's navigator.
public sealed partial class GuestSimulation
{
	/// <summary>
	/// The litter bin scripts' variables the guests read and write (the bin's <c>.var</c> list): <c>VAR_USE</c> (0), <c>VAR_BOMB</c> (2), <c>VAR_CAPACITY</c> (3), <c>VAR_CONTENTS</c> (4),
	/// <c>VAR_ONFIRE</c> (5), <c>VAR_PRANKED</c> (10) and <c>VAR_FIRERISK</c> (12).
	/// </summary>
	// [DATA:levels/science/Facilities/litbin.wad:litbin.RSE] the .var list; the water and arabian bins declare the same indices (ThemeParkIncConstructionVariableTests)
	internal const int ThemeParkIncBinUse = 0, ThemeParkIncBinBomb = 2, ThemeParkIncBinCapacity = 3, ThemeParkIncBinContents = 4, ThemeParkIncBinOnFire = 5, ThemeParkIncBinPranked = 10,
		ThemeParkIncBinFireRisk = 12;

	/// <summary>The plant script's variables the guests read and write (data\levels\vegetation.rse's <c>.var</c> list): <c>VAR_SETFIRE</c> (11), <c>VAR_ONFIRE</c> (12) and <c>VAR_PRANKED</c> (13).</summary>
	// [DATA:levels/vegetation.rse] VAR_CONDITION 0, VAR_WATER 1, VAR_TIMEOUT 2, VAR_TIMER 3, VAR_DEAD 4, VAR_TEST 5, VAR_RIDECLOSED 6, VAR_BROKEN 7, VAR_WORN 8, VAR_RUNNING 9, VAR_OLDSTATE 10,
	// VAR_SETFIRE 11, VAR_ONFIRE 12, VAR_PRANKED 13, VAR_SCALE 14
	internal const int ThemeParkIncPlantSetFire = 11, ThemeParkIncPlantOnFire = ParkEconomy.PlantOnFire, ThemeParkIncPlantPranked = 13;

	/// <summary>
	/// The prank tail (<c>0x614F14</c>, which states 10 and 11 repeat inline at <c>0x617248</c> and <c>0x6174C3</c>): thought 0x15, the prank message with its kind and the guest's id, and happiness + 1.
	/// </summary>
	// [BIN:TPI-EXE:0x614F14 prank tail] the thought object takes thought 0x15 (0x638960(0x15, 0)), the message 0x436DD0 with the template 0x93E6B0 (the kind, the guest's id; the buffer 0xA09728
	// is allocated on first use), happiness += 1.0f clamped to 0..100 (0x6151F3..0x615239)
	// [EXT:tpi-capability-gates] thought 0x15 ("I pranked") is not shown: Theme Park Inc's thought object has it (0x638960's table 0x638BD8 entry 20: the descriptor 0x9B0D60, priority 3, held 120
	// turns past its stamp at 0x638980), but OpenTPW draws a native guest's bubbles through Theme Park World's thought object (Think, [EXT:tpi-twp-guest-rules]), whose id 21 is the staff's strike
	// bubble; it draws nothing
	private void ThemeParkIncPrankTail( Guest guest, int kind )
	{
		ThemeParkIncPrankPosted?.Invoke( guest, kind );
		guest.Happiness = MeterMath.Add( guest.Happiness, 1f );
	}

	// ---- State 10 ------------------------------------------------------------------------------------------------------------------

	/// <summary>
	/// State 10 (<c>0x617140</c>): the walk to the bin the prank chose. Stuck: idle. Arrived: a target of 0 leaves the guest in state 10; a bin already pranked (<c>VAR_PRANKED</c>) makes it idle;
	/// otherwise the bin's <c>VAR_BOMB</c> is set (the bin script marks the bin pranked; a bin whose contents are above its fire risk catches fire, any other smokes), a bin whose contents reach
	/// its fire risk turns dirty, and the prank tail with kind 3 and idle follow.
	/// </summary>
	// [BIN:TPI-EXE:0x617140 state 10] 0x60B440 nonzero: 2 setter(6) (0x61737B), else return; arrived: +0x204 zero returns with the state kept (0x617380); the thing 0xAA18B0[+0x204]: VAR 10 nonzero
	// setter(6) (0x617357); else 0x6B0780(VAR 2, 1) (0x6171BC); VAR 4 below VAR 12 (signed jl) skips 0x5D74D0(8) and 0x5D74A0(9) on the bin's thing cell (0x617219, 0x617243); then thought 0x15,
	// the message with kind 3 (0x617270), happiness += 1.0f clamped (0x6172D4..0x617351) and setter(6). No draw
	internal void UpdateTpiWalkingToBinForPrank( Guest guest, ThemeParkIncGuestRecord tpi )
	{
		var walk = TpiWalk( guest );
		if ( walk != WalkResult.Arrived )
		{
			if ( walk == WalkResult.Stuck )
				SetThemeParkIncState( guest, tpi, ThemeParkIncGuestStates.Idle );
			return;
		}
		// the removal message 0x60D120 clears a target only together with setter(6), and state 22's entry with setter(0x16), so a guest in state 10 always has one; the original then stays in state 10
		if ( tpi.Target == 0 )
			return;
		// a bin's destroy sends message 0xA first and its handler 0x60D120 (ThemeParkIncObjectRemoved) makes every walker to it idle, so the bin is there; as in state 9:
		// [EXT:original-undefined-reads] a target that no litter bin or plant holds is read as a thing without a script: its variables read 0 and its writes are dropped
		var bin = ThemeParkIncWorld?.Thing( unchecked( (ushort)tpi.Target ) );
		if ( (bin?.Variable( ThemeParkIncBinPranked ) ?? 0) != 0 )
		{
			SetThemeParkIncState( guest, tpi, ThemeParkIncGuestStates.Idle );
			return;
		}
		bin?.SetVariable( ThemeParkIncBinBomb, 1 );
		// [BIN:TPI-EXE:0x6171F4 dirty bin] VAR_CONTENTS at least VAR_FIRERISK: RegionFX row 8 off and row 9 on at the bin's thing cell (0x5D74D0, 0x5D74A0)
		// [EXT:tpi-no-maintenance-wear] the bins' fill and their RegionFX rows 8 (clean) and 9 (dirty) are unported, as in state 9: the row change is not made; it draws nothing
		ThemeParkIncPrankTail( guest, ThemeParkIncBinPrank );
		SetThemeParkIncState( guest, tpi, ThemeParkIncGuestStates.Idle );
	}

	// ---- State 11 ------------------------------------------------------------------------------------------------------------------

	/// <summary>
	/// State 11 (<c>0x617440</c>): the walk to the plant the prank chose. Stuck: idle. Arrived: no target, or a plant already pranked (<c>VAR_PRANKED</c>), makes the guest idle; otherwise the plant's
	/// <c>VAR_SETFIRE</c> is set (vegetation.rse marks the plant pranked; a plant in condition 2 or 3 catches fire (and is dead), a healthier one smokes and withers a step), and the prank tail with kind 4
	/// and idle follow.
	/// </summary>
	// [BIN:TPI-EXE:0x617440 state 11] 0x60B440 nonzero: 2 setter(6) (0x6175F4), else return; arrived: +0x204 zero setter(6) (0x6175D4); the thing 0xAA18B0[+0x204]: VAR 13 nonzero setter(6); else
	// 0x6B0780(VAR 11, 1) (0x6174BB); thought 0x15, the message with kind 4 (0x6174E6), happiness += 1.0f clamped (0x61754E..0x6175CE) and setter(6). No draw
	internal void UpdateTpiWalkingToPlantForPrank( Guest guest, ThemeParkIncGuestRecord tpi )
	{
		var walk = TpiWalk( guest );
		if ( walk != WalkResult.Arrived )
		{
			if ( walk == WalkResult.Stuck )
				SetThemeParkIncState( guest, tpi, ThemeParkIncGuestStates.Idle );
			return;
		}
		if ( tpi.Target == 0 )
		{
			SetThemeParkIncState( guest, tpi, ThemeParkIncGuestStates.Idle );
			return;
		}
		// [EXT:original-undefined-reads] as in state 10: a target that no litter bin or plant holds reads its variables as 0 and drops its writes
		var plant = ThemeParkIncWorld?.Thing( unchecked( (ushort)tpi.Target ) );
		if ( (plant?.Variable( ThemeParkIncPlantPranked ) ?? 0) != 0 )
		{
			SetThemeParkIncState( guest, tpi, ThemeParkIncGuestStates.Idle );
			return;
		}
		plant?.SetVariable( ThemeParkIncPlantSetFire, 1 );
		ThemeParkIncPrankTail( guest, ThemeParkIncPlantPrank );
		SetThemeParkIncState( guest, tpi, ThemeParkIncGuestStates.Idle );
	}

	// ---- The plant search ----------------------------------------------------------------------------------------------------------

	/// <summary>
	/// The plant search <c>0x618EF0</c>: over the object list's plants, the nearest (squared cells below the radius squared and below the best so far) whose <c>VAR_PRANKED</c> and <c>VAR_ONFIRE</c>
	/// are 0, whose drop fallback (<c>0x5E9320</c>: the path cell beside its footprint nearest the guest, which takes the queue link) gives a cell and that the route request to that cell reaches. Every
	/// closer plant writes its queue link and makes its own route request, so a failed request after a found plant leaves the walk on the failed one. The plant's thing id, 0 for none.
	/// </summary>
	// [BIN:TPI-EXE:0x618EF0 plant search] the list (world +0x1EAB88, next +0x14), best = 0xFFFFFFFF, found = 0, limit = radius² (imul); [BIN:TPI-EXE:0x618F30 plant test] the loop body: +0x43 bit 0x10
	// (the flag 0x1000, UsageInfo.RequiresWatering), VAR 13 nonzero skips, VAR 12 nonzero skips (0x618F55..0x618F8D); |dx|² + |dy|² of the cell words' (word − 1) & 0x7F and (word − 1) >> 7 at least
	// the limit or the best (unsigned jae) skips; 0x5E9320(the plant, the guest's cell word) 0 skips; 0x60B7F0(that word) zero skips; else best = the distance and found = the plant (0x61904D)
	private ushort ThemeParkIncPlantSearch( Guest guest, int radius )
	{
		if ( ThemeParkIncWorld?.Plants() is not { Count: > 0 } plants )
			return 0;
		var (gx, gy) = TpiCell( guest );
		var cursor = ThemeParkIncStaffWorld.CellWord( gx, gy );
		var limit = unchecked( (uint)(radius * radius) );
		var best = uint.MaxValue;
		ushort found = 0;
		for ( var index = 0; index < plants.Count; index++ )
		{
			var plant = plants[index];
			if ( plant.Variable( ThemeParkIncPlantPranked ) != 0 || plant.Variable( ThemeParkIncPlantOnFire ) != 0 )
				continue;
			var dx = Math.Abs( plant.Cell.X - gx );
			var dy = Math.Abs( plant.Cell.Y - gy );
			var distance = unchecked( (uint)(dx * dx + dy * dy) );
			if ( distance >= limit || distance >= best )
				continue;
			var word = plant.Drop is { } drop ? ThemeParkIncStaffWorld.FallbackDropWord( Grid.Cells, drop, cursor ) : (ushort)0;
			if ( word == 0 || !RouteToTpiCellWord( guest, word ) )
				continue;
			best = distance;
			found = plant.ThingId;
		}
		return found;
	}

	// ---- The toilet prank ------------------------------------------------------------------------------------------------------------

	/// <summary>
	/// The toilet prank in a relief visit (<c>0x612FD7</c>): a toilet a prankster primed (the thing's word <c>+0x3C</c>, <c>mBooby</c>) makes this guest its victim, and a guest whose toilet prank is pending
	/// (<c>+0x29C</c>, state 6's case 1) primes the toilet with its own id. The toilet's wear, which the original takes by 2000 for a victim and by the toilet byte otherwise, is not made in either case
	/// (<c>[EXT:tpi-no-maintenance-wear]</c>, ThemeParkIncRelief).
	/// </summary>
	// [BIN:TPI-EXE:0x612FE1 primed toilet] the thing's word +0x3C nonzero: 0x5E78E0(2000) (the wear), the message 0x436DD0 with kind 2 and the word as the prankster's id (0x613004), 0x613AF0(0) (the
	// word cleared), 0x60D0D0(−byte [0xA01A80], BigHappinessChange) on happiness only, illness +0x1D4 = 95.0f (0x613246), the particle 0x60B700(0x26, 0, 0); then 0x61326F
	// [BIN:TPI-EXE:0x61326F priming] +0x29C nonzero: the thing's word +0x3C = the guest's id (0x613286), +0x29C = 0, happiness += 1.0f clamped (0x613290..0x6132CE), thought 0x15 (0x6132DA)
	// [EXT:tpi-capability-gates] the particle 0x26 (0x60B700, presentation) and thought 0x15 are not shown: OpenTPW draws no Theme Park Inc particle for a guest, and thought 0x15 is the prank tail's
	// (ThemeParkIncPrankTail); neither draws
	private void ThemeParkIncToiletPrankVisit( Guest guest, ThemeParkIncGuestRecord tpi, RideVisitorBridge ride, ThemeParkIncGuestSettings settings )
	{
		if ( Payments?.ThemeParkIncPrimedBy( ride ) is > 0 and var prankster )
		{
			ThemeParkIncToiletPrankPosted?.Invoke( guest, prankster );
			Payments.PrimeThemeParkIncToilet( ride, 0 );
			guest.Happiness = MeterMath.Add( guest.Happiness, -HappinessChange( settings, 2 ) );
			guest.Nausea = 95f;
		}
		if ( tpi.Word29C != 0 )
		{
			Payments?.PrimeThemeParkIncToilet( ride, (ushort)guest.Id );
			tpi.Word29C = 0;
			guest.Happiness = MeterMath.Add( guest.Happiness, 1f );
		}
	}

	/// <summary>
	/// A primed toilet's victim (the message <c>0x436DD0</c> with kind 2 at <c>0x613004</c>): the victim and the id of the prankster that primed the toilet. The staff HQ's prank handler receives it in the
	/// original; nothing listens here until phase P6 ports the guard's chase.
	/// </summary>
	public event Action<Guest, int>? ThemeParkIncToiletPrankPosted;
}
