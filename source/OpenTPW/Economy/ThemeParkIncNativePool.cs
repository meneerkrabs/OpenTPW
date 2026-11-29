namespace OpenTPW;

/// <summary>
/// What an empty slot of the hiring pool still holds (<see cref="ThemeParkIncStaff.VacatedAt"/>): the candidate that left it, or the stale record a native park file brought. A native save
/// writes it with its valid byte cleared.
/// </summary>
public sealed record ThemeParkIncVacatedSlot( ThemeParkIncHireCandidate? Candidate, ThemeParkIncStaffCandidateRecord? Record );

/// <summary>
/// Theme Park Inc's staff hiring pool in a native park file (<c>0x6308A0</c>; docs/reverse/TPI-PARK-WRITER.md, N2): the 32 candidate records of <c>0x62F980</c>, the six people-in-category
/// words and stop-producing bytes, the pool's stamp and the opening-pool flag, mapped to and from <see cref="ThemeParkIncStaff"/>.
/// </summary>
/// <remarks>
/// The candidate record in memory (<c>0x20</c> bytes, docs/reverse/TPI-STAFF.md §3): <c>+0</c> role, <c>+4</c> name index, <c>+8</c> wage, <c>+0xC</c> agency, <c>+0x10</c> sprite byte,
/// <c>+0x11</c> valid, <c>+0x12</c> being placed, <c>+0x14</c> stamp (a turn), <c>+0x18</c> timeout, <c>+0x1C</c> experience; the serializer writes them in that order.
/// </remarks>
// [BIN:TPI-EXE:0x62F980 candidate serializer] mType, mName, mSalary, mAgency (4 each), mSubType, mValid, mOnPointer (1 each), mTimeSig (through 0x448C80, 4), mTimeoutTime, mExperience (4 each)
// [BIN:TPI-EXE:0x6308A0 pool serializer] 32 candidates, then 6 x (mPeopleInCat[i] 4, mStopProducing[i] 1), mTimeSig 4, mOpeningStaffPoolGenerated 1; the load half reads the same fields back
// into the same members and nothing else
public static class ThemeParkIncNativePool
{
	/// <summary>A pool as a native park file gives it, ready for <see cref="ThemeParkIncStaff.ImportNative"/>.</summary>
	public sealed record Loaded( ThemeParkIncHireCandidate?[] Slots, bool[] Placing, ThemeParkIncVacatedSlot?[] Vacated, int[] PeopleInCategory, bool[] StopProducing, long Stamp,
		bool OpeningPoolMade, int NextId );

	/// <summary>
	/// The draw a loaded candidate keeps for its sprite byte: the byte shifted left by two, which <c>0x6902F0</c>'s reduction <c>(draw &gt;&gt; 2) mod count</c> gives back for any bank count
	/// above the byte (the byte came from that reduction, so the count was above it).
	/// </summary>
	public static uint DrawOf( byte spriteByte ) => (uint)spriteByte << 2;

	/// <summary>
	/// The sprite byte a candidate's draw gives (<c>+0x10</c>): <c>(draw &gt;&gt; 2) mod count</c> of the role's loaded bank count, as the level reduces it (ThemeParkIncStaffWorld). Without a
	/// count (a headless economy) only a draw in the loaded form (<see cref="DrawOf"/>) has a byte; any other draw is refused.
	/// </summary>
	// [BIN:TPI-EXE:0x6902F0 sprite variant] (draw >> 2) divided (unsigned) by the category's loaded count, the remainder; the candidate keeps its low byte (+0x10)
	public static byte SpriteByteOf( ThemeParkIncHireCandidate candidate, Func<ThemeParkIncStaffRole, int>? bankCount )
	{
		if ( bankCount?.Invoke( candidate.Role ) is > 0 and var count )
			return (byte)((candidate.SpriteDraw >> 2) % (uint)count);
		if ( (candidate.SpriteDraw & 3) == 0 && candidate.SpriteDraw >> 2 <= byte.MaxValue )
			return (byte)(candidate.SpriteDraw >> 2);
		throw new InvalidOperationException( $"Candidate {candidate.Id}'s sprite draw 0x{candidate.SpriteDraw:X8} needs the {candidate.Role} sprite bank count to give its byte." );
	}

	/// <summary>
	/// Reads a native file's pool. Refused when a flag byte is not 0 or 1, a valid candidate's role is not one of the six, or a word does not fit the live field (a candidate's name, wage,
	/// agency, timeout or experience above <see cref="int.MaxValue"/>): the original's writers write none of these.
	/// </summary>
	public static Loaded Load( ThemeParkIncStaffPoolData pool )
	{
		ArgumentNullException.ThrowIfNull( pool );
		if ( pool.Candidates.Count != ThemeParkIncStaff.PoolSlots || pool.PeopleInCategory.Length != 6 || pool.StopProducing.Length != 6 )
			throw new InvalidDataException( "The staff pool does not hold 32 candidates and six role counters." );
		var slots = new ThemeParkIncHireCandidate?[ThemeParkIncStaff.PoolSlots];
		var placing = new bool[ThemeParkIncStaff.PoolSlots];
		var vacated = new ThemeParkIncVacatedSlot?[ThemeParkIncStaff.PoolSlots];
		for ( var slot = 0; slot < ThemeParkIncStaff.PoolSlots; slot++ )
		{
			var record = pool.Candidates[slot];
			if ( record.Valid > 1 || record.OnPointer > 1 )
				throw new InvalidDataException( $"Staff pool slot {slot} has valid byte {record.Valid} and being-placed byte {record.OnPointer}, not 0/1 flags." );
			if ( record.Valid == 0 )
			{
				// an empty slot: the original keeps its stale record and tests only the valid byte (0x631B4E), so its being-placed byte is kept with it
				vacated[slot] = new ThemeParkIncVacatedSlot( null, record );
				continue;
			}
			if ( record.Type >= 6 || record.Name > int.MaxValue || record.Salary > int.MaxValue || record.Agency > int.MaxValue || record.Timeout > int.MaxValue || record.Experience > int.MaxValue )
				throw new InvalidDataException( $"Staff pool slot {slot} holds role {record.Type} or a word OpenTPW's candidate cannot keep." );
			slots[slot] = new ThemeParkIncHireCandidate( 0, (ThemeParkIncStaffRole)record.Type, (int)record.Name, (int)record.Salary, (int)record.Agency, DrawOf( record.SubType ),
				(int)record.Experience, record.TimeSig, (int)record.Timeout );
			placing[slot] = record.OnPointer != 0;
		}
		var stop = new bool[6];
		for ( var role = 0; role < 6; role++ )
		{
			if ( pool.StopProducing[role] > 1 )
				throw new InvalidDataException( $"Staff pool role {role} has stop-producing byte {pool.StopProducing[role]}, not a 0/1 flag." );
			stop[role] = pool.StopProducing[role] != 0;
		}
		if ( pool.OpeningPoolGenerated > 1 )
			throw new InvalidDataException( $"The staff pool's opening flag is {pool.OpeningPoolGenerated}, not a 0/1 flag." );
		// the people counts are kept as the words they are: the prebuilt's were never written (0xCDCDCDCD, its park maximum check never ran), and the check rewrites them before any read
		var people = pool.PeopleInCategory.Select( word => unchecked( (int)word ) ).ToArray();
		var numbered = ThemeParkIncNativeLoadSemantics.NumberCandidates( slots );
		return new Loaded( numbered, placing, vacated, people, stop, pool.TimeSig, pool.OpeningPoolGenerated != 0, numbered.Count( candidate => candidate != null ) + 1 );
	}

	/// <summary>
	/// The pool a native save writes from <paramref name="staff"/>: each candidate with its being-placed byte, each empty slot as the record it still holds with its valid byte 0 (the
	/// candidate that left it, the record a load brought, or, when this session does not know it, <paramref name="template"/>'s record of the slot), the last check's counters, the stamp
	/// and the opening flag.
	/// </summary>
	/// <param name="bankCount">The loaded sprite bank count of a role (the level's); null in a headless economy (<see cref="SpriteByteOf"/>).</param>
	public static ThemeParkIncStaffPoolData Write( ThemeParkIncStaff staff, ThemeParkIncStaffPoolData template, Func<ThemeParkIncStaffRole, int>? bankCount )
	{
		ArgumentNullException.ThrowIfNull( staff );
		ArgumentNullException.ThrowIfNull( template );
		if ( template.Candidates.Count != ThemeParkIncStaff.PoolSlots )
			throw new InvalidDataException( "The template's staff pool does not hold 32 candidates." );
		uint Word( long value, string field ) => value is >= 0 and <= uint.MaxValue ? (uint)value : throw new InvalidDataException( $"The staff pool's {field} {value} does not fit the original's word." );
		ThemeParkIncStaffCandidateRecord RecordOf( ThemeParkIncHireCandidate candidate, byte valid, byte onPointer ) => new( (uint)candidate.Role, Word( candidate.NameIndex, "name" ),
			Word( candidate.Wage, "wage" ), Word( candidate.Agency, "agency" ), SpriteByteOf( candidate, bankCount ), valid, onPointer, Word( candidate.Stamp, "stamp" ),
			Word( candidate.Timeout, "timeout" ), Word( candidate.Experience, "experience" ) );
		var candidates = new List<ThemeParkIncStaffCandidateRecord>( ThemeParkIncStaff.PoolSlots );
		for ( var slot = 0; slot < ThemeParkIncStaff.PoolSlots; slot++ )
		{
			if ( staff.Slots[slot] is { } candidate )
				candidates.Add( RecordOf( candidate, 1, staff.IsPlacing( slot ) ? (byte)1 : (byte)0 ) );
			else if ( staff.VacatedAt( slot ) is { Candidate: { } left } )
				// a candidate that left: expiry and eviction need it not being placed, and a completed placement clears that byte before the valid byte (0x6319E0)
				candidates.Add( RecordOf( left, 0, 0 ) );
			else if ( staff.VacatedAt( slot ) is { Record: { } stale } )
				candidates.Add( stale );
			else
				candidates.Add( template.Candidates[slot] with { Valid = 0 } );
		}
		var (people, stop, opening) = staff.NativeCounters();
		return new ThemeParkIncStaffPoolData
		{
			Candidates = candidates,
			PeopleInCategory = people.Select( count => unchecked( (uint)count ) ).ToArray(),
			StopProducing = stop.Select( flag => flag ? (byte)1 : (byte)0 ).ToArray(),
			TimeSig = Word( staff.PoolStamp, "stamp" ),
			OpeningPoolGenerated = opening ? (byte)1 : (byte)0
		};
	}
}
