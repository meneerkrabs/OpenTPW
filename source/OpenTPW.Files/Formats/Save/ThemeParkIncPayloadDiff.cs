using System.Buffers.Binary;

namespace OpenTPW;

/// <summary>One named field of a Theme Park Inc payload: its path (<c>World/Variables/mGameTick</c>), its payload offset and its width.</summary>
public readonly record struct ThemeParkIncPayloadField( string Path, int Offset, int Size );

/// <summary>
/// One difference between two Theme Park Inc payloads, by field path. <see cref="LeftOffset"/> or <see cref="RightOffset"/> is -1 when the field exists on one side only (a thing, a ring
/// entry, a message subscription or a cell record that the other payload does not have). <see cref="FirstDifferingByte"/> is the index of the first differing byte inside the field
/// (-1 for a field on one side only); for a raw run (a map cell record, an engine table) it says where inside the run the payloads part.
/// </summary>
public readonly record struct ThemeParkIncFieldDifference( string Path, int LeftOffset, int LeftSize, int RightOffset, int RightSize, int FirstDifferingByte )
{
	public bool OnBothSides => LeftOffset >= 0 && RightOffset >= 0;
}

/// <summary>
/// The field-level diff of two Theme Park Inc payloads for the import-then-export oracle (T1 of the native park writer plan): both payloads are split by OpenTPW's strict readers, every
/// field is named from the layouts the readers use (the World variables, the control records, the staff candidates, the calendar, the arrivals, the map cells' records, the thing headers,
/// each body by its model's traced layout (<see cref="ThemeParkIncBodyLayout"/>) or the attraction's serializer order, the special-ride slots, and each other block's fields), and fields
/// with the same path are compared byte for byte.
/// <para>
/// Paths are keyed by identity, not position: a thing by its id and model, a message subscription by its list and thing id, a map cell by its index. A thing that moved in the list
/// therefore shows as differing <c>next</c> words, not as a shifted body. Fields the layouts do not split further stay one run (the RideSystem, the track-ride chunk, the engine
/// tables, the RSSE records, the 56-byte map cell); <see cref="ThemeParkIncFieldDifference.FirstDifferingByte"/> locates a difference inside such a run.
/// </para>
/// </summary>
public static class ThemeParkIncPayloadDiff
{
	/// <summary>The World variables in the writer's order (<c>0x64A230</c>): log label and width.</summary>
	// [BIN:TPI-EXE:0x64A230 World writer] the labels 0x9A8FC4 (version) and 0x9D58BC..0x9D56B8 and the widths of the stream writes (0x7CC960) that follow each
	private static readonly (string Name, int Size)[] Variables =
	{
		("version", 4), ("mArrivalVehicle_Size1", 2), ("mArrivalVehicle_Size2", 2), ("mArrivalVehicle_Size3", 2), ("mBankAccount", 2), ("mCurrentArrivalVehicle", 2),
		("mGameTick", 4), ("mMechanicHQ", 2), ("mParkAnalyser", 2), ("mParkClosed", 4), ("mNumberOfVisitorsToDate", 4), ("mParkGates", 2), ("mLobby", 2), ("mTrafficLights", 2),
		("mCurrentObstacle", 2), ("mRandomSeed", 4), ("mResearchLab", 2), ("mStaffHQ", 2), ("mTagSystem", 2), ("mUIMsgReceiver", 2), ("mWeather", 2), ("mWorldState", 4),
		("mFirstHandyman", 2), ("mFirstMechanic", 2), ("mFirstEntertainer", 2), ("mFirstGuard", 2), ("mFirstResearcher", 2), ("mFirstObject", 2), ("mFirstGardener", 2),
	};

	/// <summary>One 36-byte object control record (<see cref="ThemeParkIncObjectControl"/>).</summary>
	private static readonly (string Name, int Size)[] Control =
	{
		("Id", 2), ("IdPadding", 2), ("Price", 4), ("InfoWord8", 4), ("InfoWordC", 4), ("Researched", 4), ("ResearchLevel", 4), ("BuiltCount", 4), ("FirstBuiltTick", 4), ("PlacementCount", 4),
	};

	/// <summary>One 31-byte staff candidate (<c>0x62F980</c>).</summary>
	private static readonly (string Name, int Size)[] Candidate =
	{
		("mType", 4), ("mName", 4), ("mSalary", 4), ("mAgency", 4), ("mSubType", 1), ("mValid", 1), ("mOnPointer", 1), ("mTimeSig", 4), ("mTimeoutTime", 4), ("mExperience", 4),
	};

	private static readonly (string Name, int Size)[] Calendar =
	{
		("mFunnyTimeStart", 8), ("mSessionStart", 8), ("mYearAtLastUpdate", 4), ("mMonthAtLastUpdate", 4), ("mDayAtLastUpdate", 4), ("mFunnySecsPerRealSec", 4),
	};

	private static readonly (string Name, int Size)[] Arrivals =
	{
		("mArrivalRate", 4), ("mTimeSig", 4), ("mTargetVehicleCapacity", 4), ("mPeopleOnBus", 4), ("mOffloading", 1), ("mGatesOpen", 1),
	};

	private static readonly (string Name, int Size)[] ThingBase = { ("mX", 2), ("mY", 2), ("mMapChild", 2), ("mMapParent", 2) };

	/// <summary>The attraction body before its history (<c>0x5DC430</c>, 312 bytes; <see cref="ThemeParkIncAttraction"/>).</summary>
	// [BIN:TPI-EXE:0x5DC430 attraction serializer] the member order of ThemeParkIncAttraction.Read: the thing base, mAngle, mId, tv[0..7], MeshInstanceID, mFlags, 33 x (mNameA, mNameB), ..., three gauges as floats, ..., HasHistory
	private static readonly (string Name, int Size)[] AttractionHead = BuildAttraction();

	private static (string Name, int Size)[] BuildAttraction()
	{
		var fields = new List<(string, int)>( ThingBase ) { ("mAngle", 4), ("mId", 2) };
		for ( var index = 0; index < SaveTimestamp.Words; index++ )
			fields.Add( ($"tv[{index}]", 4) );
		fields.Add( ("MeshInstanceID", 4) );
		fields.Add( ("mFlags", 2) );
		for ( var index = 0; index < ThemeParkIncAttraction.NameCharacters; index++ )
		{
			fields.Add( ($"mNameA[{index}]", 2) );
			fields.Add( ($"mNameB[{index}]", 2) );
		}
		fields.AddRange( new (string, int)[]
		{
			("mRideScriptHandle", 4), ("mTrackRideHandle", 4), ("mState", 4), ("mTopLeft", 2), ("mEntryPos", 2), ("mNext", 2), ("mAssignedStaffMember", 2), ("mBackOfQueue", 2),
			("mCanLoad", 4), ("mExitPos", 2), ("mFirstInQ", 2), ("mIsTrackRideValid", 4), ("mUpgradeParent", 2), ("m_runningCost", 4), ("mNumWalkAways", 4), ("mOperatingCapacity", 1),
			("mOperatingDuration", 1), ("mOperatingSpeed", 4), ("mPersonBeingLoaded", 2), ("mCostOfGoods", 4), ("mQualityOfGoods", 4), ("mChanceOfWinning", 4), ("mPricePerUse", 4),
			("mAmountOfSpecialIngredient", 4), ("mPortionSize", 4), ("mGoneFirstPersonFlg", 1), ("mQueueSizeInCells", 4), ("pv(+0x60)", 4), ("pv(+0x58)", 4), ("pv(+0x54)", 4),
			("mRequestedService", 4), ("mTimeMarkedForMaintenance", 4), ("mUpgradeBalloonSprite", 4), ("mUpgradeLevel", 1), ("mPhotoBooth", 2), ("mBooby", 2), ("mPrebuiltTrackOpen", 1),
			("mBeenAroundAtLeastAMonth", 1), ("mPrebuiltTrackEdited", 1), ("mPromotedAttraction", 2), ("mTimeOfLastSurveyReset", 8), ("mBeenActivated", 1), ("mHasBeenOpenedAtSomePoint", 1),
			("m_bFlashUnconnectedExit", 1), ("mClosedDueToWeather", 1), ("HasHistory", 1),
		} );
		var result = fields.ToArray();
		if ( result.Sum( field => field.Item2 ) != ThemeParkIncAttraction.BodyBytes )
			throw new InvalidOperationException( "The attraction field table does not add up to the attraction body." );
		return result;
	}

	/// <summary>Every named field of <paramref name="payload"/>, in payload order. Throws <see cref="InvalidDataException"/> when the payload does not read as a Theme Park Inc payload.</summary>
	public static IReadOnlyList<ThemeParkIncPayloadField> Fields( ReadOnlyMemory<byte> payload )
	{
		var span = payload.Span;
		var layout = SavePayloadLayout.ParseThemeParkInc( span );
		var world = ThemeParkIncSaveWorld.Parse( payload, layout, 128, 128 );
		var map = new FieldMap( payload );
		foreach ( var block in layout.Blocks )
		{
			map.Seek( block.Offset );
			var end = block.End;
			var name = block.Block.ToString();
			switch ( block.Block )
			{
				case SaveBlock.ActionRecording:
					map.Add( $"{name}/mLoadedPublishedPark", 4 );
					map.Run( $"{name}/recording", (int)map.Word( $"{name}/size" ) );
					break;
				case SaveBlock.World:
					WorldFields( map, world );
					break;
				case SaveBlock.Scripts:
				{
					map.Add( $"{name}/magic", 4 );
					map.Add( $"{name}/record size", 4 );
					var slots = (int)map.Word( $"{name}/slot count" );
					var words = new uint[slots];
					for ( var slot = 0; slot < slots; slot++ )
						words[slot] = map.Word( $"{name}/slot[{slot}]" );
					for ( var slot = 1; slot < slots; slot++ )
						if ( words[slot] != 0 )
							map.Run( $"{name}/record[{slot}]", SaveBlockWidths.ScriptRecordBytes );
					break;
				}
				case SaveBlock.Particles:
					map.Add( $"{name}/magic", 4 );
					if ( map.Word( $"{name}/on" ) != 0 )
						foreach ( var table in new[] { "globals", "pool", "tail" } )
							map.Run( $"{name}/{table}", (int)map.Word( $"{name}/{table} size" ) );
					break;
				case SaveBlock.MessageCentre:
					map.Add( $"{name}/list count", 4 );
					for ( var list = 0; list < ThemeParkIncSavePayload.MessageListCount; list++ )
					{
						var count = map.Word( $"{name}/list[{list}]/count" );
						for ( var entry = 0; entry < count; entry++ )
							map.Add( $"{name}/list[{list}]/thing {map.U16Here()}", 2 );
					}
					break;
				case SaveBlock.Clock:
					Words( map, name, ThemeParkIncSavePayload.ClockWords );
					break;
				case SaveBlock.VanillaTime:
					map.Add( $"{name}/word", 4 );
					break;
				case SaveBlock.GameSystem:
					Words( map, name, ThemeParkIncSavePayload.GameSystemWords );
					break;
				case SaveBlock.RideSystem:
					map.Run( $"{name}/records", (int)map.Word( $"{name}/length" ) );
					break;
				case SaveBlock.TrackRides:
					map.Add( $"{name}/type", 4 );
					map.Add( $"{name}/word", 4 );
					map.Run( $"{name}/chunks", (int)map.Word( $"{name}/size" ) - SaveBlockWidths.TrackChunkHeaderBytes );
					break;
				case SaveBlock.FlyingRides:
				{
					map.Add( $"{name}/magic", 4 );
					if ( map.Word( $"{name}/on" ) == 0 )
						break;
					var arrayBytes = (int)map.Word( $"{name}/array size" );
					var array = map.Position;
					map.Run( $"{name}/array", arrayBytes );
					uint last = 0;
					for ( var word = 0; word < 10; word++ )
						last = map.Word( $"{name}/word[{word}]" );
					for ( var slot = 1; slot <= SaveBlockWidths.FlyingSlots && slot * 4L + 4 <= arrayBytes; slot++ )
						if ( BinaryPrimitives.ReadUInt32LittleEndian( span[(array + slot * 4)..] ) != 0 )
							map.Run( $"{name}/body[{slot}]", (int)last );
					break;
				}
				case SaveBlock.Rsse:
					map.Add( $"{name}/magic", 4 );
					map.Add( $"{name}/header length", 4 );
					map.Run( $"{name}/header", SaveRsseBlock.HeaderBytes );
					Words( map, $"{name}/pad", SaveRsseBlock.PadWords );
					map.Add( $"{name}/record count", 4 );
					map.Add( $"{name}/record size", 4 );
					map.Run( $"{name}/records", end - map.Position );
					break;
				case SaveBlock.Camera:
					Words( map, name, 3 );
					map.Run( $"{name}/point[0]", 12 );
					map.Run( $"{name}/point[1]", 12 );
					map.Add( $"{name}/word[3]", 4 );
					map.Add( $"{name}/gf_SavedRideXRotation", 4 );
					map.Add( $"{name}/gf_SavedRideYRotation", 4 );
					break;
				case SaveBlock.Coasters:
					map.Add( $"{name}/count", 4 );
					Words( map, $"{name}/global", 3 );
					map.Run( $"{name}/coasters", end - map.Position );
					break;
				case SaveBlock.Advisor:
					map.Add( $"{name}/magic", 4 );
					map.Run( $"{name}/first", (int)map.Word( $"{name}/first size" ) );
					map.Run( $"{name}/second", (int)map.Word( $"{name}/second size" ) );
					break;
				case SaveBlock.Sound:
				{
					var on = map.Word( $"{name}/on" );
					map.Add( $"{name}/word", 4 );
					map.Run( $"{name}/settings", (int)map.Word( $"{name}/settings size" ) );
					if ( on != 0 )
					{
						map.Run( $"{name}/chunk words", 12 );
						map.Run( $"{name}/chunk", (int)map.Word( $"{name}/chunk length" ) - 4 );
					}
					break;
				}
				case SaveBlock.Cheat:
					map.Add( $"{name}/byte[0]", 1 );
					map.Add( $"{name}/byte[1]", 1 );
					break;
				case SaveBlock.AdvisorScoring:
					map.Add( $"{name}/word", 4 );
					break;
				case SaveBlock.UI:
					break;
			}
			if ( map.Position != end )
				throw new InvalidDataException( $"The field map of the {block.Block} block ends at {map.Position}, not at the block's end {end}." );
			if ( block.DelimiterOffset >= 0 )
			{
				map.Seek( block.DelimiterOffset );
				map.Add( $"Delimiters/{block.Tag}", SavePayloadLayout.DelimiterBytes );
			}
		}
		return map.Fields;
	}

	/// <summary>
	/// The differences between <paramref name="left"/> and <paramref name="right"/> by field path, in left payload order followed by the fields only <paramref name="right"/> has.
	/// <paramref name="ignore"/> masks fields by path (the T1 masks: <c>0xCD</c> runs, wall-clock words).
	/// </summary>
	public static IReadOnlyList<ThemeParkIncFieldDifference> Compare( ReadOnlyMemory<byte> left, ReadOnlyMemory<byte> right, Func<string, bool>? ignore = null )
	{
		var leftFields = Fields( left );
		var rightFields = Fields( right );
		var rightByPath = new Dictionary<string, ThemeParkIncPayloadField>( rightFields.Count, StringComparer.Ordinal );
		foreach ( var field in rightFields )
			rightByPath[field.Path] = field;
		var differences = new List<ThemeParkIncFieldDifference>();
		var seen = new HashSet<string>( StringComparer.Ordinal );
		foreach ( var field in leftFields )
		{
			seen.Add( field.Path );
			if ( ignore?.Invoke( field.Path ) == true )
				continue;
			if ( !rightByPath.TryGetValue( field.Path, out var other ) )
			{
				differences.Add( new ThemeParkIncFieldDifference( field.Path, field.Offset, field.Size, -1, 0, -1 ) );
				continue;
			}
			var a = left.Span.Slice( field.Offset, field.Size );
			var b = right.Span.Slice( other.Offset, other.Size );
			var common = a.CommonPrefixLength( b );
			if ( common != a.Length || a.Length != b.Length )
				differences.Add( new ThemeParkIncFieldDifference( field.Path, field.Offset, field.Size, other.Offset, other.Size, common ) );
		}
		foreach ( var field in rightFields )
			if ( !seen.Contains( field.Path ) && ignore?.Invoke( field.Path ) != true )
				differences.Add( new ThemeParkIncFieldDifference( field.Path, -1, 0, field.Offset, field.Size, -1 ) );
		return differences.AsReadOnly();
	}

	private static void Words( FieldMap map, string prefix, int count )
	{
		for ( var index = 0; index < count; index++ )
			map.Add( $"{prefix}/word[{index}]", 4 );
	}

	private static void Record( FieldMap map, string prefix, (string Name, int Size)[] fields )
	{
		foreach ( var (name, size) in fields )
			map.Add( $"{prefix}.{name}", size );
	}

	private static void WorldFields( FieldMap map, ThemeParkIncSaveWorld world )
	{
		const string prefix = "World";
		foreach ( var (name, size) in Variables )
			map.Add( $"{prefix}/Variables/{name}", size );
		for ( var index = 0; index < ThemeParkIncObjectControls.Slots; index++ )
			Record( map, $"{prefix}/Controls[{index}]", Control );
		map.Add( $"{prefix}/Controls/mNumObjectControls", 4 );
		map.Add( $"{prefix}/Controls/mPreviousSearchKey", 2 );
		for ( var index = 0; index < ThemeParkIncStaffPool.Slots; index++ )
			Record( map, $"{prefix}/StaffPool/Candidates[{index}]", Candidate );
		for ( var role = 0; role < ThemeParkIncStaffPool.Roles; role++ )
		{
			map.Add( $"{prefix}/StaffPool/mPeopleInCat[{role}]", 4 );
			map.Add( $"{prefix}/StaffPool/mStopProducing[{role}]", 1 );
		}
		map.Add( $"{prefix}/StaffPool/mTimeSig", 4 );
		map.Add( $"{prefix}/StaffPool/mOpeningStaffPoolGenerated", 1 );
		Record( map, $"{prefix}/Calendar", Calendar );
		Record( map, $"{prefix}/Arrivals", Arrivals );
		for ( var cell = 0; cell < ThemeParkIncSaveWorld.MapCells; cell++ )
		{
			var status = map.Byte( $"{prefix}/Map/cell {cell}.status" );
			if ( (status & 1) != 0 )
				map.Run( $"{prefix}/Map/cell {cell}.map", ThemeParkIncSaveWorld.MapCellBytes );
			if ( (status & 2) != 0 )
				map.Run( $"{prefix}/Map/cell {cell}.track", ThemeParkIncSaveWorld.TrackCellBytes );
			if ( (status & 4) != 0 )
				map.Run( $"{prefix}/Map/cell {cell}.effects", ThemeParkIncSaveWorld.EffectsCellBytes );
		}
		map.Add( $"{prefix}/Things/Used Thing Head", 4 );
		map.Add( $"{prefix}/Things/EATC", 4 );
		foreach ( var thing in world.Things )
		{
			var key = $"{prefix}/Things/{thing.Id} {thing.Model}";
			map.Add( $"{key}/Used Thing Next", 4 );
			map.Add( $"{key}/thingmodel", 4 );
			map.Add( $"{key}/LDMT", 4 );
			map.Add( $"{key}/tag", 4 );
			BodyFields( map, key, thing, world.BodyOf( thing ).Span );
		}
		map.Add( $"{prefix}/Things/ENOD", 4 );
		map.Add( $"{prefix}/SpecialRides/mNumSpecialRides", 4 );
		for ( var ride = 0; ride < world.SpecialRides.Count; ride++ )
		{
			map.Add( $"{prefix}/SpecialRides[{ride}].SpecialRideThingId", 2 );
			for ( var slot = 0; slot < ThemeParkIncSpecialRide.SlotCount; slot++ )
			{
				map.Add( $"{prefix}/SpecialRides[{ride}].Slots[{slot}].AllSpecialRidesThingId", 2 );
				map.Add( $"{prefix}/SpecialRides[{ride}].Slots[{slot}].AllSpecialRidesAbility", 4 );
				map.Add( $"{prefix}/SpecialRides[{ride}].Slots[{slot}].AllSpecialRidesType", 4 );
			}
		}
	}

	private static void BodyFields( FieldMap map, string key, ThemeParkIncThing thing, ReadOnlySpan<byte> body )
	{
		var start = map.Position;
		if ( thing.Model == ThemeParkIncThingModel.Attraction )
		{
			foreach ( var (name, size) in AttractionHead )
				map.Add( $"{key}/{name}", size );
			if ( body[ThemeParkIncAttraction.BodyBytes - 1] != 0 )
			{
				for ( var ring = 0; ring < ThemeParkIncAttraction.ShortRings + ThemeParkIncAttraction.LongRings; ring++ )
				{
					var entries = ring < ThemeParkIncAttraction.ShortRings ? ThemeParkIncAttraction.ShortRingEntries : ThemeParkIncAttraction.LongRingEntries;
					var head = $"{key}/History[{ring}]";
					map.Add( $"{head}.mCurrentEntry", 4 );
					map.Add( $"{head}.mNumEntries", 4 );
					map.Add( $"{head}.mWrappedAround", 1 );
					map.Add( $"{head}.mTemp", 4 );
					for ( var entry = 0; entry < entries; entry++ )
						map.Add( $"{head}.mData[{entry}]", 4 );
				}
			}
		}
		else if ( ThemeParkIncSaveWorld.BodyLayoutOf( thing.Model ) is { } layout )
		{
			foreach ( var field in layout.Fields( body ) )
			{
				map.Seek( start + field.Offset );
				map.Add( $"{key}/{field.Path}", field.Size );
			}
		}
		else
		{
			foreach ( var (name, size) in ThingBase )
				map.Add( $"{key}/{name}", size );
			switch ( thing.Model )
			{
				case ThemeParkIncThingModel.MechanicHq:
					map.Add( $"{key}/mNextObject", 2 );
					break;
				case ThemeParkIncThingModel.Cuts:
					map.Add( $"{key}/animThing", 2 );
					break;
				default:
					if ( thing.BodyLength > SaveThingBase.Bytes )
						map.Run( $"{key}/body", thing.BodyLength - SaveThingBase.Bytes );
					break;
			}
		}
		map.Seek( start + thing.BodyLength );
	}

	/// <summary>Collects named fields while walking the payload; a path that repeats gets a <c>#n</c> suffix so every field stays addressable.</summary>
	private sealed class FieldMap
	{
		private readonly ReadOnlyMemory<byte> payload;
		private readonly List<ThemeParkIncPayloadField> fields = new();
		private readonly Dictionary<string, int> repeats = new( StringComparer.Ordinal );

		public FieldMap( ReadOnlyMemory<byte> payload ) => this.payload = payload;

		public int Position { get; private set; }
		public IReadOnlyList<ThemeParkIncPayloadField> Fields => fields.AsReadOnly();

		public void Seek( int position ) => Position = position;

		public void Add( string path, int size )
		{
			if ( size < 0 || Position + (long)size > payload.Length )
				throw new InvalidDataException( $"Field {path} ({size} bytes at {Position}) crosses the end of the payload." );
			if ( repeats.TryGetValue( path, out var count ) )
			{
				repeats[path] = count + 1;
				path = $"{path} #{count + 1}";
			}
			else
				repeats[path] = 1;
			fields.Add( new ThemeParkIncPayloadField( path, Position, size ) );
			Position += size;
		}

		/// <summary>A raw run of bytes the layouts do not split; an empty run is no field.</summary>
		public void Run( string path, int size )
		{
			if ( size != 0 )
				Add( path, size );
		}

		public uint Word( string path )
		{
			var value = BinaryPrimitives.ReadUInt32LittleEndian( payload.Span.Slice( Position, 4 ) );
			Add( path, 4 );
			return value;
		}

		public byte Byte( string path )
		{
			var value = payload.Span[Position];
			Add( path, 1 );
			return value;
		}

		public ushort U16Here() => BinaryPrimitives.ReadUInt16LittleEndian( payload.Span.Slice( Position, 2 ) );
	}
}
