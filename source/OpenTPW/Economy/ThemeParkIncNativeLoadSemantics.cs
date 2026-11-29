namespace OpenTPW;

/// <summary>
/// The steps of the original's load path that other ports own, called by the native loader at the points the original runs them (<see cref="ThemeParkIncNativePark.Import"/>). Phase N2
/// defines the call sites only; the ports that implement them are on their own branches:
/// <list type="bullet">
/// <item><see cref="BeforePayload"/>: what the load path resets before the payload loader <c>0x43FAD0</c> (the advisor's scan statics, advisor P3, start at 0 in a native load);</item>
/// <item><see cref="AfterPayload"/>: the post-load fix-ups <c>0x43F900</c> after the payload (the advisor's status refresh, advisor P5).</item>
/// </list>
/// The navigator's save and load re-route (<c>0x609B55</c>, NV5's <c>ThemeParkIncNativeWalk.LoadAll</c>, decision N-1) runs per person in file order after the map load; it has no call site
/// here because a park file with a person is refused until phases N6 and N7 (<see cref="ThemeParkIncNativePark.Import"/>).
/// </summary>
public interface IThemeParkIncNativeLoadSteps
{
	/// <summary>Before the payload is read (the load path <c>0x43F370</c> before <c>0x43FAD0</c>).</summary>
	void BeforePayload( ParkEconomy economy );
	/// <summary>After the payload is read (<c>0x43F900</c>, called at <c>0x43F6DF</c>).</summary>
	void AfterPayload( ParkEconomy economy );
}

/// <summary>
/// What Theme Park Inc's own save and load do to a park beyond the bytes they move (docs/reverse/TPI-PARK-WRITER.md, N2): the save's two hooks, the thing pool a load rebuilds, and the live
/// state a native load leaves different from the park that was saved. The native loader (<see cref="ThemeParkIncNativePark"/>) and the continuation oracle's reference (T2) both use this
/// class, so the two cannot drift apart.
/// </summary>
/// <remarks>
/// The original's World loader does not run the thing classes' constructors: each case of its table <c>0x64D7E0</c> allocates the body from the game's pool allocator (<c>0x638120</c> →
/// <c>0x7CA490</c>, which does not clear the memory), sets the class byte and the id (<c>0x637210</c>), runs only the sub-object constructors the class needs (the person's thought object
/// <c>0x638410</c> and navigator <c>0x63ED10</c>, the staff's <c>0x64DF80</c>, the staff HQ's <c>0x6394A0</c>, the analyser's <c>0x5AC9B0</c>, the weather's <c>0x6430E0</c>, the challenge
/// system's <c>0x5C21A0</c>) and a few stores (the cutscene thing's <c>+0x28 = 0</c> and <c>0xA9D230 = 0</c>, the <c>TRNR</c> thing's <c>+0x14 = 3</c>), then the class's serializer. A member
/// neither saved nor set there keeps whatever the allocator's block held, so it has no defined load value; the families of phase N2 have none that the simulation reads (the cutscene's and
/// the mission controller's own restores, <see cref="ThemeParkIncCutscene"/> and <see cref="ThemeParkIncMissionController"/>, already follow the stores above). None of these steps draws a
/// random number: neither the loader's direct calls nor the allocator, the sub-object constructors and the N2 serializers reach the world generator <c>0x6493E0</c> or the C runtime's
/// <c>rand</c> <c>0x870D38</c>.
/// </remarks>
// [BIN:TPI-EXE:0x64BC00 World loader] the loader starts with the pool init 0x648DF0 (0x64BC21); per thing it links the slot of the saved id into the used list in file order (head at 0x64C623, each
// node's older link +8 from the saved next at 0x64C6CE, its newer link +0xC the previous node at 0x64C6E2) and, after ENOD, rebuilds the free list (0x64D759..0x64D790)
// [BIN:TPI-EXE:0x648DF0 pool init] every slot's thing pointer, links and free link cleared and the free list chained ascending from slot 1; the load path 0x43F370 also runs it before the payload (0x43F68A)
// [BIN:TPI-EXE:0x64D759 free-list rebuild] each slot from 0xAA18C4 to 0xAD3978 (ids 1 to 10249) gets its free link +0x10 cleared; a slot without a thing pointer is appended to the free list
// (the head 0xAD39A4 when it is the first), so the free list is ascending; a header of model 2 (or 0, or above 23) links its slot into the used list with no thing, so that slot is in both lists
public static class ThemeParkIncNativeLoadSemantics
{
	/// <summary>
	/// The save's first hook (<c>0x64E160</c>, before the payload): every pending thing destruction is carried out, the request made last first, so no saved thing waits for one. Returns the
	/// ids in the order they were freed.
	/// </summary>
	// [BIN:TPI-EXE:0x64E160 save flush] while the queue's count 0xAD3DD4 is above 0: the head node 0xAD3DCC is taken (its id at +0), "Removing thing %d from thing list" is logged, the slot leaves the
	// used list and becomes the head of the free list (0x64E1C8..0x64E20C) and the thing is deleted (0x638160); the requests are pushed at the head (0x650990), so the last request goes first, as the turn
	// end's flush 0x649F2F does; the save entry 0x43EE20 runs it through 0x441F50, then the clock snapshot 0x41B8D0
	public static IReadOnlyList<int> FlushBeforeSave( ThingPool? pool ) => pool?.DestroyQueued() ?? Array.Empty<int>();

	/// <summary>
	/// The save's second hook (<c>0x41B8D0</c>): the clock stores its current values into the words its block writes. OpenTPW keeps no counterpart of the clock's two real-time counters (the
	/// Clock block stays carried until phase N8, R-W5 in the notes), so there is nothing to store yet; the hook exists so that the save path names it in the original's order.
	/// </summary>
	// [BIN:TPI-EXE:0x41B8D0 clock snapshot] +0x4C = 0x41BDE0() (the scaled counter 0x41B9D0 plus the offset +0x48) and +0x74 = 0x41BD10() (the second counter at +0x50: 0x41BB50 plus its offset +0x70);
	// the block writer 0x41B850 writes +0x4C and +0x74, the loader 0x41B890 reads them back, and 0x41B900 turns them into offsets from the current counters again
	public static void SnapshotClock()
	{
	}

	/// <summary>
	/// The thing pool of a native load (<c>0x648DF0</c>, then the World loader): emptied, the saved things linked in the file's order (the head first) in their own slots, and the free list
	/// rebuilt ascending from the slots no saved thing holds. <see cref="ThingPool.Restore"/> is exactly that; the pool must be a Theme Park Inc pool (10249 slots, the models up to 23).
	/// </summary>
	public static void RestorePool( ThingPool pool, IEnumerable<(int Id, ThemeParkIncThingModel Model)> fileOrder )
	{
		ArgumentNullException.ThrowIfNull( pool );
		ArgumentNullException.ThrowIfNull( fileOrder );
		if ( !pool.ThemeParkInc )
			throw new InvalidOperationException( "A native Theme Park Inc park needs a Theme Park Inc thing pool." );
		pool.Restore( fileOrder.Select( thing => new ThingSlot( thing.Id, (SaveThingModel)(int)thing.Model ) ) );
	}

	/// <summary>
	/// OpenTPW numbers its hiring candidates (<see cref="ThemeParkIncHireCandidate.Id"/>); the original's pool keeps no number. A native load numbers the candidates it reads 1 upwards in slot
	/// order (the next id is the one after them), and the reference of the continuation oracle renumbers its live pool the same way (<see cref="ApplyToEconomy"/>).
	/// </summary>
	public static ThemeParkIncHireCandidate?[] NumberCandidates( IReadOnlyList<ThemeParkIncHireCandidate?> slots )
	{
		var numbered = new ThemeParkIncHireCandidate?[slots.Count];
		var next = 1;
		for ( var slot = 0; slot < slots.Count; slot++ )
			numbered[slot] = slots[slot] is { } candidate ? candidate with { Id = next++ } : null;
		return numbered;
	}

	/// <summary>
	/// The economy state a native save and load leave different from the park that was saved, for the families phase N2 restores, applied in memory to <paramref name="economy"/>:
	/// <list type="bullet">
	/// <item>the hiring pool's candidates renumbered (<see cref="NumberCandidates"/>) and each sprite draw reduced to the byte the file keeps (<see cref="ThemeParkIncNativePool"/>);</item>
	/// <item>the mission controller and the cutscene thing restored from their own saved fields (their loads reset the members they do not save);</item>
	/// <item>the ledger restarted at the bank's words as the bank import does (the bank keeps no month history: the analyser's finance rings are phase N5);</item>
	/// <item>the clock at the start of the saved turn (the file keeps whole turns).</item>
	/// </list>
	/// The native loader reaches the same state by reading the file; the continuation oracle (T2) applies this to its reference park.
	/// </summary>
	/// <param name="bankCount">The role's loaded sprite bank count; null for a headless economy, whose draws must already be in the loaded form.</param>
	public static void ApplyToEconomy( ParkEconomy economy, Func<ThemeParkIncStaffRole, int>? bankCount )
	{
		ArgumentNullException.ThrowIfNull( economy );
		if ( economy.TpiStaff is { } staff )
		{
			staff.ReduceSpriteDraws( candidate => ThemeParkIncNativePool.DrawOf( ThemeParkIncNativePool.SpriteByteOf( candidate, bankCount ) ) );
			staff.Renumber();
		}
		if ( economy.TpiMissions is { } missions )
			missions.Restore( missions.Capture() );
		if ( economy.TpiCutscene is { } cutscene )
			cutscene.Restore( cutscene.Capture() );
		economy.RestartAtNativeTurn( ParkCalendar.Turn( economy.Tick ) );
	}
}
