using System.Buffers.Binary;
using System.Text;

namespace OpenTPW;

/// <summary>
/// The control manager's table of a Theme Park Inc World (serializer <c>0x5CF9B0</c>): 150 records of 36 bytes, <c>u32 mNumObjectControls</c> and <c>u16 mPreviousSearchKey</c>. The records
/// stay 36-byte runs, as the Theme Park World table does (<see cref="SaveObjectControlTable"/>): the serializer writes each record as one block, the two bytes after the id are padding of
/// a record the game copies as raw memory, and the unused records are whatever the structure held. <see cref="ThemeParkIncObjectControls"/> names the fields.
/// </summary>
public sealed class ThemeParkIncObjectControlTable
{
	public byte[] Records { get; set; } = new byte[ThemeParkIncObjectControls.Slots * ThemeParkIncObjectControl.Bytes];
	public uint Count { get; set; }
	public ushort PreviousSearchKey { get; set; }
}

/// <summary>
/// One slot of the Theme Park Inc staff hiring pool as its serializer writes it (<c>0x62F980</c>, 31 bytes). The flags stay bytes: a free slot holds uninitialised memory in the
/// prebuilt (D-W5), which a write must give back unchanged.
/// </summary>
public sealed record ThemeParkIncStaffCandidateRecord( uint Type, uint Name, uint Salary, uint Agency, byte SubType, byte Valid, byte OnPointer, uint TimeSig, uint Timeout, uint Experience )
{
	public const int Bytes = ThemeParkIncStaffCandidate.Bytes;
}

/// <summary>The staff hiring pool (<c>0x6308A0</c>, 1,027 bytes): 32 candidates, six (people in category, stop producing) pairs, the pool's time stamp and the opening-pool flag.</summary>
public sealed class ThemeParkIncStaffPoolData
{
	public List<ThemeParkIncStaffCandidateRecord> Candidates { get; set; } = new();
	public uint[] PeopleInCategory { get; set; } = new uint[ThemeParkIncStaffPool.Roles];
	public byte[] StopProducing { get; set; } = new byte[ThemeParkIncStaffPool.Roles];
	public uint TimeSig { get; set; }
	public byte OpeningPoolGenerated { get; set; }
}

/// <summary>
/// One thing of the World's thing list: its id (the previous thing's <see cref="Next"/>, or <c>Used Thing Head</c>), the next used id (0 ends the list), the model and the body the
/// model's serializer writes after the thing header. Bodies stay raw in this phase (N1, pass-through); <see cref="ThemeParkIncSaveWorld"/> and <see cref="ThemeParkIncBodyLayout"/> type them.
/// </summary>
public sealed class ThemeParkIncThingEntry
{
	public uint Id { get; set; }
	public uint Next { get; set; }
	public ThemeParkIncThingModel Model { get; set; }
	public byte[] Body { get; set; } = Array.Empty<byte>();
}

/// <summary>
/// The World block of a Theme Park Inc payload in the writer's order (<c>0x64A230</c>): the 29 labelled variables (70 bytes, <see cref="ThemeParkIncWorldVariables"/>), the control
/// manager (<c>0x5CF9B0</c>), the macro AI (<c>0x5D6500</c>: the staff pool <c>0x6308A0</c>, the calendar <c>0x607F70</c>, the arrivals <c>0x5BC670</c>), the map (<c>0x5D6D40</c>:
/// 0x4000 cells, each its status byte and the 56-byte map cell, 31-byte track cell and 10-byte effects record its bits 0, 1 and 2 add), the thing list (<c>Used Thing Head</c>,
/// <c>EATC</c>, the things, <c>ENOD</c>) and the special rides (<c>0x6244B0</c>).
/// </summary>
public sealed class ThemeParkIncSaveWorldData
{
	public ThemeParkIncWorldVariables Variables { get; set; } = null!;
	public ThemeParkIncObjectControlTable Controls { get; set; } = new();
	public ThemeParkIncStaffPoolData StaffPool { get; set; } = new();
	/// <summary>The calendar (<see cref="ThemeParkIncCalendar.Offset"/> is not written).</summary>
	public ThemeParkIncCalendar Calendar { get; set; }
	/// <summary>The 18 bytes of the arrivals (<c>0x5BC670</c>; <see cref="ThemeParkIncArrivals"/> types them).</summary>
	public byte[] Arrivals { get; set; } = new byte[ThemeParkIncArrivals.Bytes];
	/// <summary>The 0x4000 map cells, each its status byte and the records the status bits add.</summary>
	public byte[][] Cells { get; set; } = Array.Empty<byte[]>();
	/// <summary>The things in list order: the used list from its head, the newest thing first.</summary>
	public List<ThemeParkIncThingEntry> Things { get; set; } = new();
	/// <summary>The special rides (at most four; <see cref="ThemeParkIncSpecialRide.Offset"/> is not written).</summary>
	public List<ThemeParkIncSpecialRide> SpecialRides { get; set; } = new();
}

/// <summary>
/// A decoded Theme Park Inc park payload (the 19 blocks of Game.exe's payload writer <c>0x441060</c>) that can be written again, byte for byte. The blocks whose layout Theme Park Inc
/// shares with Theme Park World reuse the <see cref="OriginalSavePayload"/> models and their readers and writers (Scripts, Particles, FlyingRides, RSSE, Coasters, Sound and the Advisor
/// framing); the message centre (45 lists), the 48-byte camera, the empty UI block and the World (<see cref="ThemeParkIncSaveWorldData"/>) are Theme Park Inc's own.
/// <para>
/// Phase N1 of the native park writer: everything OpenTPW does not yet model is carried (thing bodies, map cells, engine dumps). No game code writes a Theme Park Inc park yet.
/// </para>
/// </summary>
public sealed class ThemeParkIncSavePayload
{
	/// <summary>The value the message-centre writer stores before its lists: the list count, a constant.</summary>
	public const uint MessageListCount = SaveBlockWidths.ThemeParkIncMessageLists;
	public const int CameraWords = SaveBlockWidths.ThemeParkIncCameraBytes / 4;
	public const int ClockWords = 2;
	public const int GameSystemWords = SaveBlockWidths.GameSystemBytes / 4;

	public SaveActionRecordingData ActionRecording { get; set; } = new();
	public ThemeParkIncSaveWorldData World { get; set; } = new();
	public SaveScriptsData Scripts { get; set; } = new();
	public SaveParticlesData Particles { get; set; } = new();
	/// <summary>The 45 lists of the message centre: list <c>i</c> holds the ids of the things subscribed to message <c>i</c>, in ascending order (each is a <c>std::set</c> of ids).</summary>
	public List<ushort[]> MessageLists { get; set; } = new();
	/// <summary>The clock block (<c>0x41B850</c>): two words.</summary>
	public uint[] Clock { get; set; } = new uint[ClockWords];
	/// <summary>The vanilla-time word (<c>0x41BE70</c>).</summary>
	public uint VanillaTime { get; set; }
	/// <summary>The nine game-system words (<c>0x6A2160</c>).</summary>
	public uint[] GameSystem { get; set; } = new uint[GameSystemWords];
	/// <summary>The RideSystem block's bytes after its length word (<c>0x4C4F80</c>).</summary>
	public byte[] RideSystem { get; set; } = Array.Empty<byte>();
	/// <summary>The track-rides chunk (<c>0x6912E0</c>): its type, its word and the bytes after the 12-byte container header.</summary>
	public uint TrackRidesType { get; set; } = 1;
	public uint TrackRidesWord { get; set; }
	public byte[] TrackRides { get; set; } = Array.Empty<byte>();
	public SaveFlyingRidesData FlyingRides { get; set; } = new();
	public SaveRsseData Rsse { get; set; } = new();
	/// <summary>
	/// The camera block (<c>0x469FA0</c>, 48 bytes) as 12 words: three words, two 12-byte points, a word, then <c>gf_SavedRideXRotation</c> and <c>gf_SavedRideYRotation</c> (floats,
	/// kept as their bits).
	/// </summary>
	public uint[] Camera { get; set; } = new uint[CameraWords];
	public SaveCoastersData Coasters { get; set; } = new();
	/// <summary>The advisor block (<c>0x717370</c>): <c>'ADV_'</c> and two counted buffers.</summary>
	public byte[] AdvisorFirst { get; set; } = Array.Empty<byte>();
	public byte[] AdvisorSecond { get; set; } = Array.Empty<byte>();
	public SaveSoundData Sound { get; set; } = new();
	/// <summary>The two cheat bytes (<c>0x423CC0</c>).</summary>
	public byte[] Cheat { get; set; } = new byte[SaveBlockWidths.CheatBytes];
	/// <summary>The advisor-scoring word (<c>0x71C340</c>).</summary>
	public uint AdvisorScoring { get; set; }

	/// <summary>
	/// Reads a Theme Park Inc payload into block models. The payload must first read as OpenTPW's reader reads it (<see cref="SavePayloadLayout.ParseThemeParkInc"/> and
	/// <see cref="ThemeParkIncSaveWorld.Parse"/>, both strict); throws <see cref="InvalidDataException"/> otherwise, or when a block does not read as the original's writer writes it.
	/// </summary>
	public static ThemeParkIncSavePayload Read( ReadOnlyMemory<byte> payload )
	{
		var span = payload.Span;
		var layout = SavePayloadLayout.ParseThemeParkInc( span );
		var world = ThemeParkIncSaveWorld.Parse( payload, layout, 128, 128 );
		var result = new ThemeParkIncSavePayload();
		foreach ( var block in layout.Blocks )
		{
			var bytes = span.Slice( block.Offset, block.Length );
			var reader = new SaveBlockReader( bytes, block.Block.ToString() );
			switch ( block.Block )
			{
				case SaveBlock.ActionRecording:
					result.ActionRecording = new SaveActionRecordingData { Published = reader.U32() != 0, Recording = reader.Counted() };
					break;
				case SaveBlock.World:
					result.World = ReadWorld( span, world );
					reader.Skip( bytes.Length );
					break;
				case SaveBlock.Scripts:
					result.Scripts = OriginalSavePayload.ReadScripts( ref reader );
					break;
				case SaveBlock.Particles:
					result.Particles = OriginalSavePayload.ReadParticles( ref reader );
					break;
				case SaveBlock.MessageCentre:
					result.MessageLists = ReadMessageCentre( ref reader );
					break;
				case SaveBlock.Clock:
					result.Clock = reader.Words( ClockWords );
					break;
				case SaveBlock.VanillaTime:
					result.VanillaTime = reader.U32();
					break;
				case SaveBlock.GameSystem:
					result.GameSystem = reader.Words( GameSystemWords );
					break;
				case SaveBlock.RideSystem:
					result.RideSystem = reader.Counted();
					break;
				case SaveBlock.TrackRides:
					result.TrackRidesType = reader.U32();
					result.TrackRidesWord = reader.U32();
					var size = reader.U32();
					if ( size < SaveBlockWidths.TrackChunkHeaderBytes )
						throw new InvalidDataException( "Save TrackRides chunk is smaller than its header." );
					result.TrackRides = reader.Take( (int)size - SaveBlockWidths.TrackChunkHeaderBytes );
					break;
				case SaveBlock.FlyingRides:
					result.FlyingRides = OriginalSavePayload.ReadFlyingRides( ref reader );
					break;
				case SaveBlock.Rsse:
					result.Rsse = OriginalSavePayload.ReadRsse( ref reader );
					break;
				case SaveBlock.Camera:
					result.Camera = reader.Words( CameraWords );
					break;
				case SaveBlock.Coasters:
					result.Coasters = new SaveCoastersData { Count = reader.U32(), Globals = reader.Words( 3 ), Tail = reader.Take( reader.Remaining ) };
					break;
				case SaveBlock.Advisor:
					if ( reader.U32() != SaveBlockWidths.AdvisorMagic )
						throw new InvalidDataException( "Save Advisor block does not start with 'ADV_'." );
					result.AdvisorFirst = reader.Counted();
					result.AdvisorSecond = reader.Counted();
					break;
				case SaveBlock.Sound:
					result.Sound = OriginalSavePayload.ReadSound( ref reader );
					break;
				case SaveBlock.Cheat:
					result.Cheat = reader.Take( SaveBlockWidths.CheatBytes );
					break;
				case SaveBlock.AdvisorScoring:
					result.AdvisorScoring = reader.U32();
					break;
				case SaveBlock.UI:
					// [BIN:TPI-EXE:0x4F8630 UI writer] a bare ret: the block is empty, and the layout has already refused bytes after the ADSC delimiter
					break;
			}
			if ( reader.Remaining != 0 )
				throw new InvalidDataException( $"Save {block.Block} block holds {reader.Remaining} bytes its loader does not read." );
		}
		return result;
	}

	/// <summary>
	/// Writes the payload in the original writer's order (<c>0x441060</c>): each block followed by its byte-reversed delimiter, the action recording and the (empty) UI block without one.
	/// Throws <see cref="InvalidOperationException"/> for a model the original writer cannot have produced or OpenTPW's reader would refuse: a thing model without a serializer, a broken
	/// thing list, a body that its model's reader does not read to its end, more than four special rides, a message list that is not ascending, or a field of the wrong count.
	/// The written payload is read back with OpenTPW's strict readers before it is returned.
	/// </summary>
	// [BIN:TPI-EXE:0x441060 payload writer] the block routines in call order: 0x41C6D0 (action recording, this 0xA03C70), 0x64A230 (World, on 0xAA1484), 0x4E4300 (Scripts), 0x6586B0 (Particles), 0x440830 -> 0x437020 (message centre), 0x41B850 (clock 0xA03BC0), 0x41BE70 (vanilla time 0xA03C50), 0x6A2160 (game system), 0x4C4F80 (RideSystem), 0x6912E0 (track rides), 0x6B6510 (flying rides), 0x6AF820 (RSSE), 0x469FA0 (camera), 0x477870 (coasters), 0x717370 (advisor), 0x652D70 (sound), 0x423840 -> 0x423CC0 (cheats), 0x71B6B0 -> 0x71C340 (advisor scoring), 0x4F8630 (UI, a bare ret); after every block but the first and the last a 4-byte stream write (0x7CC960) of the delimiter constants at 0x93A4D4 (DLRW), 0x93A4D8 (CSPS), 0x93A4DC (TRAP), 0x93A4E0 (SSEM), 0x93A4F4 (KOLC), 0x93A4F8 (TNAV), 0x93A4FC (SYSG), 0x93A500 (SYSR), 0x93A4E4 (KART), 0x93A4E8 (RYLF), 0x93A4EC (ESSR), 0x93A4F0 (EMAK), 0x93A504 (SAOC), 0x93A50C (SVDA), 0x93A508 (NUOS), 0x93A510 (STHC), 0x93A514 (CSDA); mode 1 (online) returns after the action recording (0x441121), the offline save (mode 2) writes all
	// [BIN:TPI-EXE:0x4E4300 Scripts writer] [BIN:TPI-EXE:0x6586B0 Particles writer] [BIN:TPI-EXE:0x6B6510 flying rides writer] [BIN:TPI-EXE:0x6AF820 RSSE writer] [BIN:TPI-EXE:0x652D70 sound writer] the Theme Park World block layouts (OriginalSavePayload); the prebuilt's blocks read and write back byte for byte with them (the T0 test)
	public byte[] Write()
	{
		var writer = new SaveByteWriter();
		OriginalSavePayload.WriteActionRecording( writer, ActionRecording );
		WriteWorld( writer, World );
		writer.Tag( "WRLD" );
		OriginalSavePayload.WriteScripts( writer, Scripts );
		writer.Tag( "SPSC" );
		OriginalSavePayload.WriteParticles( writer, Particles );
		writer.Tag( "PART" );
		WriteMessageCentre( writer, MessageLists );
		writer.Tag( "MESS" );
		WriteWords( writer, Clock, ClockWords, "clock" );
		writer.Tag( "CLOK" );
		writer.U32( VanillaTime );
		writer.Tag( "VANT" );
		WriteWords( writer, GameSystem, GameSystemWords, "game-system" );
		writer.Tag( "GSYS" );
		writer.U32( (uint)RideSystem.Length );
		writer.Bytes( RideSystem );
		writer.Tag( "RSYS" );
		writer.U32( TrackRidesType );
		writer.U32( TrackRidesWord );
		writer.U32( (uint)(SaveBlockWidths.TrackChunkHeaderBytes + TrackRides.Length) );
		writer.Bytes( TrackRides );
		writer.Tag( "TRAK" );
		OriginalSavePayload.WriteFlyingRides( writer, FlyingRides );
		writer.Tag( "FLYR" );
		OriginalSavePayload.WriteRsse( writer, Rsse );
		writer.Tag( "RSSE" );
		// [BIN:TPI-EXE:0x469FA0 camera writer] stream writes of 4, 4, 4, 12, 12, 4, 4 and 4 bytes (0xA14584, 0xA145DC, 0xA1465C, 0xA14480, 0xA14690, 0xA14644, 0xA14658, 0xA145EC): Theme Park World's 40 bytes and the two saved ride rotations
		WriteWords( writer, Camera, CameraWords, "camera" );
		writer.Tag( "KAME" );
		// [BIN:TPI-EXE:0x477870 coasters writer] the controller count, three globals and each coaster's chunk (the Theme Park World framing; the chunks are carried)
		writer.U32( Coasters.Count );
		WriteWords( writer, Coasters.Globals, 3, "coaster global" );
		writer.Bytes( Coasters.Tail );
		writer.Tag( "COAS" );
		// [BIN:TPI-EXE:0x717370 advisor writer] 'ADV_' and two counted buffers
		writer.U32( SaveBlockWidths.AdvisorMagic );
		writer.U32( (uint)AdvisorFirst.Length );
		writer.Bytes( AdvisorFirst );
		writer.U32( (uint)AdvisorSecond.Length );
		writer.Bytes( AdvisorSecond );
		writer.Tag( "ADVS" );
		OriginalSavePayload.WriteSound( writer, Sound );
		writer.Tag( "SOUN" );
		if ( Cheat.Length != SaveBlockWidths.CheatBytes )
			throw new InvalidOperationException( $"The cheat block is {SaveBlockWidths.CheatBytes} bytes." );
		writer.Bytes( Cheat );
		writer.Tag( "CHTS" );
		writer.U32( AdvisorScoring );
		writer.Tag( "ADSC" );
		var payload = writer.ToArray();
		try
		{
			ThemeParkIncSaveWorld.Parse( payload, SavePayloadLayout.ParseThemeParkInc( payload ), 128, 128 );
		}
		catch ( InvalidDataException exception )
		{
			throw new InvalidOperationException( $"The written Theme Park Inc payload does not read back: {exception.Message}", exception );
		}
		return payload;
	}

	private static void WriteWords( SaveByteWriter writer, uint[] words, int count, string what )
	{
		if ( words.Length != count )
			throw new InvalidOperationException( $"The {what} block holds {count} words, not {words.Length}." );
		foreach ( var word in words )
			writer.U32( word );
	}

	// [BIN:TPI-EXE:0x437020 message centre writer] the constant 0x2D (45), then for each of the 45 std::set<u16> objects (stride 0x14 from +8) its size (+0x10) and its ids in an in-order walk of the tree (successor 0x438370, nil node 0xA055F8): ascending, without duplicates
	private static void WriteMessageCentre( SaveByteWriter writer, List<ushort[]> lists )
	{
		if ( lists.Count != MessageListCount )
			throw new InvalidOperationException( $"The message centre holds {MessageListCount} lists, not {lists.Count}." );
		writer.U32( MessageListCount );
		for ( var index = 0; index < lists.Count; index++ )
		{
			var list = lists[index] ?? throw new InvalidOperationException( $"Message list {index} is missing." );
			for ( var entry = 1; entry < list.Length; entry++ )
				if ( list[entry] <= list[entry - 1] )
					throw new InvalidOperationException( $"Message list {index} is not in ascending order without repeats (the writer walks a std::set): {list[entry - 1]} is followed by {list[entry]}." );
			writer.U32( (uint)list.Length );
			foreach ( var id in list )
				writer.U16( id );
		}
	}

	// [BIN:TPI-EXE:0x437140 message centre loader] clears the 45 sets, reads the count word without checking it, then 45 times a count (compared signed) and that many u16 ids, inserting each; a repeated id fails the insert and the whole load (0x43727B returns -1)
	private static List<ushort[]> ReadMessageCentre( ref SaveBlockReader reader )
	{
		var count = reader.U32();
		if ( count != MessageListCount )
			throw new InvalidDataException( $"Save message centre stores {count} before its lists; the writer stores the constant {MessageListCount}." );
		var lists = new List<ushort[]>( (int)MessageListCount );
		for ( var index = 0; index < MessageListCount; index++ )
		{
			var entries = reader.U32();
			var bytes = reader.Take( checked((int)(entries * 2L)) );
			var list = new ushort[entries];
			for ( var entry = 0; entry < list.Length; entry++ )
			{
				list[entry] = BinaryPrimitives.ReadUInt16LittleEndian( bytes.AsSpan( entry * 2 ) );
				if ( entry > 0 && list[entry] <= list[entry - 1] )
					throw new InvalidDataException( list[entry] == list[entry - 1]
						? $"Save message list {index} repeats thing {list[entry]}; the original loader fails on it."
						: $"Save message list {index} is not ascending ({list[entry - 1]} before {list[entry]}); the original writer walks a std::set." );
			}
			lists.Add( list );
		}
		return lists;
	}

	private static ThemeParkIncSaveWorldData ReadWorld( ReadOnlySpan<byte> payload, ThemeParkIncSaveWorld world )
	{
		var data = new ThemeParkIncSaveWorldData { Variables = world.Variables, Calendar = world.Calendar with { Offset = 0 }, Arrivals = world.Arrivals };
		var controls = new SaveBlockReader( payload[world.ObjectControls.Offset..], "World control manager" );
		data.Controls = new ThemeParkIncObjectControlTable
		{
			Records = controls.Take( ThemeParkIncObjectControls.Slots * ThemeParkIncObjectControl.Bytes ), Count = controls.U32(), PreviousSearchKey = controls.U16(),
		};
		var pool = new SaveFieldReader( payload, world.StaffPool.Offset, "World staff pool" );
		for ( var slot = 0; slot < ThemeParkIncStaffPool.Slots; slot++ )
			data.StaffPool.Candidates.Add( new ThemeParkIncStaffCandidateRecord( pool.U32(), pool.U32(), pool.U32(), pool.U32(), pool.U8(), pool.U8(), pool.U8(), pool.U32(), pool.U32(), pool.U32() ) );
		for ( var role = 0; role < ThemeParkIncStaffPool.Roles; role++ )
		{
			data.StaffPool.PeopleInCategory[role] = pool.U32();
			data.StaffPool.StopProducing[role] = pool.U8();
		}
		data.StaffPool.TimeSig = pool.U32();
		data.StaffPool.OpeningPoolGenerated = pool.U8();
		var cells = new byte[ThemeParkIncSaveWorld.MapCells][];
		var position = world.ArrivalOffset + ThemeParkIncArrivals.Bytes;
		for ( var cell = 0; cell < cells.Length; cell++ )
		{
			var length = SaveCellGrid.ThemeParkIncCellBytes( payload[position] );
			cells[cell] = payload.Slice( position, length ).ToArray();
			position += length;
		}
		if ( position != world.ThingListOffset )
			throw new InvalidDataException( $"Save Theme Park Inc map ends at {position}, not at the thing list ({world.ThingListOffset})." );
		data.Cells = cells;
		foreach ( var thing in world.Things )
			data.Things.Add( new ThemeParkIncThingEntry { Id = (uint)thing.Id, Next = (uint)thing.NextId, Model = thing.Model, Body = payload.Slice( thing.BodyOffset, thing.BodyLength ).ToArray() } );
		foreach ( var ride in world.SpecialRides )
			data.SpecialRides.Add( ride with { Offset = 0 } );
		return data;
	}

	// [BIN:TPI-EXE:0x64A230 World writer] 29 labelled writes from the log labels 0x9A8FC4 (version) and 0x9D58BC..0x9D56B8 (mArrivalVehicle_Size1 .. mFirstGardener), then 0x5CF9B0 (control manager), 0x5D6500 (macro AI: 0x6308A0, 0x607F70, 0x5BC670) and 0x5D6D40 (map); then "Used Thing Head" (0x9D5614: the id at +4 of the used list's head node 0xAA116C), the marker 0x43544145 ('EATC'), and for each node of the used list from its head: "Used Thing Next" (0x9D5600: the id of the node at +8, or 0), "thingmodel" (0x9D55F0: the thing's class byte +2), the marker 0x544D444C ('LDMT') and the case of the dispatch table 0x64B43C; after the last node the marker 0x444F4E45 ('ENOD') and the special rides 0x6244B0
	private static void WriteWorld( SaveByteWriter writer, ThemeParkIncSaveWorldData world )
	{
		ArgumentNullException.ThrowIfNull( world.Variables );
		WriteVariables( writer, world.Variables );
		if ( world.Controls.Records.Length != ThemeParkIncObjectControls.Slots * ThemeParkIncObjectControl.Bytes )
			throw new InvalidOperationException( $"The control manager holds {ThemeParkIncObjectControls.Slots} records of {ThemeParkIncObjectControl.Bytes} bytes." );
		if ( world.Controls.Count > ThemeParkIncObjectControls.Slots )
			throw new InvalidOperationException( $"The control manager counts {world.Controls.Count} records; it has {ThemeParkIncObjectControls.Slots}." );
		writer.Bytes( world.Controls.Records );
		writer.U32( world.Controls.Count );
		writer.U16( world.Controls.PreviousSearchKey );
		WriteStaffPool( writer, world.StaffPool );
		// [BIN:TPI-EXE:0x607F70 calendar serializer] mFunnyTimeStart 8, mSessionStart 8, mYearAtLastUpdate 4, mMonthAtLastUpdate 4, mDayAtLastUpdate 4, mFunnySecsPerRealSec 4
		writer.I64( world.Calendar.FunnyTimeStart );
		writer.I64( world.Calendar.SessionStart );
		writer.I32( world.Calendar.YearAtLastUpdate );
		writer.I32( world.Calendar.MonthAtLastUpdate );
		writer.I32( world.Calendar.DayAtLastUpdate );
		writer.I32( world.Calendar.FunnySecsPerRealSec );
		// [BIN:TPI-EXE:0x5BC670 arrivals serializer] mArrivalRate 4, mTimeSig 4, mTargetVehicleCapacity 4, mPeopleOnBus 4, mOffloading 1, mGatesOpen 1
		if ( world.Arrivals.Length != ThemeParkIncArrivals.Bytes )
			throw new InvalidOperationException( $"The arrivals are {ThemeParkIncArrivals.Bytes} bytes." );
		writer.Bytes( world.Arrivals );
		WriteCells( writer, world.Cells );
		WriteThings( writer, world.Things );
		WriteSpecialRides( writer, world.SpecialRides );
	}

	private static void WriteVariables( SaveByteWriter writer, ThemeParkIncWorldVariables variables )
	{
		if ( variables.Version != ThemeParkIncWorldVariables.SupportedVersion )
			throw new InvalidOperationException( $"The World variables are version {ThemeParkIncWorldVariables.SupportedVersion}; OpenTPW's reader accepts no other." );
		writer.U32( variables.Version );
		writer.U16( variables.ArrivalVehicleSize1 );
		writer.U16( variables.ArrivalVehicleSize2 );
		writer.U16( variables.ArrivalVehicleSize3 );
		writer.U16( variables.BankAccount );
		writer.U16( variables.CurrentArrivalVehicle );
		writer.U32( variables.GameTick );
		writer.U16( variables.MechanicHq );
		writer.U16( variables.ParkAnalyser );
		writer.U32( variables.ParkClosed );
		writer.U32( variables.NumberOfVisitorsToDate );
		writer.U16( variables.ParkGates );
		writer.U16( variables.Lobby );
		writer.U16( variables.TrafficLights );
		writer.U16( variables.CurrentObstacle );
		writer.U32( variables.RandomSeed );
		writer.U16( variables.ResearchLab );
		writer.U16( variables.StaffHq );
		writer.U16( variables.TagSystem );
		writer.U16( variables.UIMsgReceiver );
		writer.U16( variables.Weather );
		writer.U32( variables.WorldState );
		writer.U16( variables.FirstHandyman );
		writer.U16( variables.FirstMechanic );
		writer.U16( variables.FirstEntertainer );
		writer.U16( variables.FirstGuard );
		writer.U16( variables.FirstResearcher );
		writer.U16( variables.FirstObject );
		writer.U16( variables.FirstGardener );
	}

	// [BIN:TPI-EXE:0x6308A0 staff pool serializer] 32 candidates through 0x62F980 (mType 4, mName 4, mSalary 4, mAgency 4, mSubType 1, mValid 1, mOnPointer 1, mTimeSig 4, mTimeoutTime 4, mExperience 4), 6 x (mPeopleInCat 4, mStopProducing 1), mTimeSig 4, mOpeningStaffPoolGenerated 1
	private static void WriteStaffPool( SaveByteWriter writer, ThemeParkIncStaffPoolData pool )
	{
		if ( pool.Candidates.Count != ThemeParkIncStaffPool.Slots || pool.PeopleInCategory.Length != ThemeParkIncStaffPool.Roles || pool.StopProducing.Length != ThemeParkIncStaffPool.Roles )
			throw new InvalidOperationException( $"The staff pool holds {ThemeParkIncStaffPool.Slots} candidates and {ThemeParkIncStaffPool.Roles} role counters." );
		foreach ( var candidate in pool.Candidates )
		{
			writer.U32( candidate.Type );
			writer.U32( candidate.Name );
			writer.U32( candidate.Salary );
			writer.U32( candidate.Agency );
			writer.U8( candidate.SubType );
			writer.U8( candidate.Valid );
			writer.U8( candidate.OnPointer );
			writer.U32( candidate.TimeSig );
			writer.U32( candidate.Timeout );
			writer.U32( candidate.Experience );
		}
		for ( var role = 0; role < ThemeParkIncStaffPool.Roles; role++ )
		{
			writer.U32( pool.PeopleInCategory[role] );
			writer.U8( pool.StopProducing[role] );
		}
		writer.U32( pool.TimeSig );
		writer.U8( pool.OpeningPoolGenerated );
	}

	// [BIN:TPI-EXE:0x5D6D40 map serializer] per cell of the fixed 0x4000: the status byte, then the 56-byte map cell (bit 0), the 31-byte track cell (bit 1) and the 10-byte effects record (bit 2); the save branch rebuilds the cell view through 0x67F970(0) first (0x5D6DEE), which N1 does not model: the cells are carried
	private static void WriteCells( SaveByteWriter writer, byte[][] cells )
	{
		if ( cells.Length != ThemeParkIncSaveWorld.MapCells )
			throw new InvalidOperationException( $"The map holds {ThemeParkIncSaveWorld.MapCells} cells, not {cells.Length}." );
		for ( var index = 0; index < cells.Length; index++ )
		{
			var cell = cells[index];
			if ( cell == null || cell.Length == 0 || cell.Length != SaveCellGrid.ThemeParkIncCellBytes( cell[0] ) )
				throw new InvalidOperationException( $"Map cell {index} is not its status byte and the records its bits add." );
			writer.Bytes( cell );
		}
	}

	private static void WriteThings( SaveByteWriter writer, List<ThemeParkIncThingEntry> things )
	{
		// [BIN:TPI-EXE:0x64AC70 thing list head] the head node of 0xAA116C is read without a null check: the World always holds a thing
		if ( things.Count == 0 )
			throw new InvalidOperationException( "A Theme Park Inc World holds at least one thing (the writer reads the used list's head unchecked)." );
		if ( things.Count > ThemeParkIncSaveWorld.MaximumThings )
			throw new InvalidOperationException( $"A Theme Park Inc World holds at most {ThemeParkIncSaveWorld.MaximumThings} things." );
		writer.U32( things[0].Id );
		writer.Bytes( "EATC"u8 );
		var seen = new HashSet<uint>();
		for ( var index = 0; index < things.Count; index++ )
		{
			var thing = things[index];
			if ( thing.Id is 0 or > ushort.MaxValue || !seen.Add( thing.Id ) )
				throw new InvalidOperationException( $"Thing {index} has a {(thing.Id is 0 or > ushort.MaxValue ? "out-of-range" : "repeated")} id {thing.Id}." );
			if ( index + 1 < things.Count ? things[index + 1].Id != thing.Next : thing.Next != 0 )
				throw new InvalidOperationException( $"The thing list breaks after thing {thing.Id}: its next id {thing.Next} is not {(index + 1 < things.Count ? $"the next thing's id {things[index + 1].Id}" : "0, which ends the list")}." );
			var tag = TagOf( thing );
			var width = ReaderWidth( thing );
			if ( width != thing.Body.Length )
				throw new InvalidOperationException( $"Thing {thing.Id} ({thing.Model}) has a {thing.Body.Length}-byte body, but its reader reads {width}." );
			writer.U32( thing.Next );
			writer.U32( (uint)thing.Model );
			writer.Bytes( "LDMT"u8 );
			writer.Bytes( Encoding.ASCII.GetBytes( tag ) );
			writer.Bytes( thing.Body );
		}
		writer.Bytes( "ENOD"u8 );
	}

	// [BIN:TPI-EXE:0x64B43C thing writer dispatch] model - 1 indexes 23 cases (above 0x16 goes to 0x64B3A5): 1 SREP 0x60D260, 3 EJBO 0x5DC430, 4 HCEM 0x5D9E40, 5 DNAH 0x5D4BA0, 6 RTNE 0x5D1600, 7 RAUG 0x5D3500, 8 ESER 0x61B3C0, 9 FATS 0x6326B0, 10 QHEM 0x5DA990, 11 IVDA 0x7177F0, 12 SGAT 0x6355D0, 13 KRAP 0x5ACE30, 14 BALR 0x61BCE0, 15 TAEW 0x641510, 16 KNAB 0x5BFD50, 17 SMIU 0x63A1A0, 18 and 19 QHHC 0x5C7C70, 20 DRAG 0x5D2510, 21 HJBO 0x5F03C0, 22 STUC 0x5D0160, 23 RNRT 0x637230, each called with (stream, 1 = save, 1, id); model 2 (and 0 or above 23) jumps straight to the next node (0x64B3A5) after the header's next, model and 'LDMT' writes: a header no loader reads to its end
	private static string TagOf( ThemeParkIncThingEntry thing )
	{
		if ( ThemeParkIncSaveWorld.Tags.TryGetValue( thing.Model, out var tag ) )
			return tag;
		if ( (uint)thing.Model == 18 )
			throw new InvalidOperationException( $"Thing {thing.Id} has model 18: the writer's dispatch frames it like the challenge system (QHHC), but OpenTPW's reader refuses the model, so it is not written." );
		throw new InvalidOperationException( $"Thing {thing.Id} has model {(uint)thing.Model}, which has no serializer in the writer's dispatch (0x64B43C): the original writes its header without a tag or body, and no loader reads that file." );
	}

	/// <summary>The width the model's reader gives the body (the attraction by its history flag, the fixed records, the traced layouts).</summary>
	private static int ReaderWidth( ThemeParkIncThingEntry thing )
	{
		try
		{
			if ( thing.Model == ThemeParkIncThingModel.Attraction )
				return ThemeParkIncAttraction.MeasureBody( thing.Body, 0, (int)thing.Id );
			if ( ThemeParkIncSaveWorld.ExactBodyBytes.TryGetValue( thing.Model, out var exact ) )
				return exact;
			if ( ThemeParkIncBodyLayout.For( thing.Model ) is { } layout )
				return layout.Measure( thing.Body, 0 );
		}
		catch ( InvalidDataException exception )
		{
			throw new InvalidOperationException( $"Thing {thing.Id} ({thing.Model}) does not read as its body: {exception.Message}", exception );
		}
		throw new InvalidOperationException( $"Thing {thing.Id} has model {thing.Model}, which has no body reader." );
	}

	// [BIN:TPI-EXE:0x6244B0 special rides serializer] mNumSpecialRides (u32), then per record SpecialRideThingId (u16) and 20 x (AllSpecialRidesThingId u16, AllSpecialRidesAbility u32, AllSpecialRidesType u32); the table holds four records before its own count word, so a fifth cannot exist
	private static void WriteSpecialRides( SaveByteWriter writer, List<ThemeParkIncSpecialRide> rides )
	{
		if ( rides.Count > ThemeParkIncSaveWorld.MaximumSpecialRides )
			throw new InvalidOperationException( $"The World holds at most {ThemeParkIncSaveWorld.MaximumSpecialRides} special rides (the game's table has four records), not {rides.Count}." );
		writer.U32( (uint)rides.Count );
		foreach ( var ride in rides )
		{
			if ( ride.Slots.Length != ThemeParkIncSpecialRide.SlotCount * ThemeParkIncSpecialRideSlot.Bytes )
				throw new InvalidOperationException( $"Special ride {ride.Id} holds {ThemeParkIncSpecialRide.SlotCount} slots of {ThemeParkIncSpecialRideSlot.Bytes} bytes." );
			writer.U16( ride.Id );
			writer.Bytes( ride.Slots );
		}
	}
}
