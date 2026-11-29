namespace OpenTPW;

/// <summary>The level's part of Theme Park Inc's advisor condition scan (docs/reverse/TPI-ADVISOR.md §10): the object list for the price finders and the stranded-person scan.</summary>
public sealed partial class Level
{
	/// <summary>Gives the economy's condition scan this level's object list and thing list (<see cref="IThemeParkIncScanLevel"/>).</summary>
	private void AttachThemeParkIncScanLevel()
	{
		if ( IsThemeParkIncSlice && Park?.Economy is { TpiAdvisor: not null } economy )
			economy.TpiScanLevel ??= new ThemeParkIncScanLevel( this );
	}

	private sealed class ThemeParkIncScanLevel( Level level ) : IThemeParkIncScanLevel
	{
		public IEnumerable<ThemeParkIncPriceObject> PriceObjects( ParkEconomy economy ) => level.ThemeParkIncPriceObjects( economy );

		public ushort StrandedRideExit() => level.ThemeParkIncStrandedRideExit();

		public IReadOnlyList<ThemeParkIncScanAttraction> Attractions( ParkEconomy economy ) => level.ThemeParkIncScanAttractions( economy );
	}

	/// <summary>
	/// The attraction things as the analyser's statistics read them (<see cref="ThemeParkIncScanAttraction"/>): the object list's placed objects, newest first, with their type's keys; an attraction
	/// thing without an economy record (an obstacle, the lake, the gate) is open, free, at level 0 and runs no plant script; an entry no placed object holds is left out.
	/// </summary>
	// [BIN:TPI-EXE:0x5DB5FB attraction open word] the constructor stores the open word +0x7C = 1 and the usage flags +0x42 (0x5DB61E..0x5DB79A) from the type's UsageInfo keys; the open and close of a
	// Theme Park Inc attraction (0x5E1DC0, 0x5E3400) set +0x7C and the script's VAR_RIDECLOSED together, which OpenTPW keeps as the runtime's open state (Level.ThemeParkIncAwards)
	private IReadOnlyList<ThemeParkIncScanAttraction> ThemeParkIncScanAttractions( ParkEconomy economy )
	{
		var byInstance = new Dictionary<int, OriginalObject>();
		foreach ( var (item, instance) in economyInstances ?? new() )
			byInstance[instance] = item;
		Dictionary<int, OriginalObject>? byThing = null;
		var list = new List<ThemeParkIncScanAttraction>();
		foreach ( var entry in economy.ThemeParkIncObjectList )
		{
			OriginalObject? item;
			if ( entry > 0 )
				item = byInstance.GetValueOrDefault( entry );
			else
			{
				if ( byThing == null )
				{
					byThing = new Dictionary<int, OriginalObject>();
					foreach ( var candidate in Objects.Objects )
						byThing.TryAdd( candidate.ThingId, candidate );
				}
				item = byThing.GetValueOrDefault( -entry );
			}
			if ( item is not { IsDeleted: false } || item.ThingId is < 1 or > ushort.MaxValue )
				continue;
			var settings = item.Entry.Settings;
			int Flag( string key, int bit ) => settings.GetInt( key, 0 ) != 0 ? bit : 0;
			var flags = Flag( "UsageInfo.ProvidesRelief", ThemeParkIncStatistics.Relief ) | Flag( "UsageInfo.ChillsYouOut", ThemeParkIncStatistics.StaffRoom )
				| Flag( "UsageInfo.ThinkingSpace", ThemeParkIncStatistics.ResearchRoom ) | Flag( "UsageInfo.TrainingRoom", ThemeParkIncStatistics.TrainingRoom )
				| Flag( "UsageInfo.RequiresWatering", ThemeParkIncStatistics.Plant );
			var kind = settings.GetInt( "Info.WhichUIType", -1 );
			var type = unchecked( (ushort)settings.GetInt( "Info.Id", 0 ) );
			var (infoDesk, photoBooth, gender) = (settings.GetInt( "UsageInfo.IsInfoDesk", 0 ), settings.GetInt( "UsageInfo.IsPhotoBooth", 0 ), settings.GetInt( "Info.GenderSpecific", 0 ));
			var thing = (ushort)item.ThingId;
			if ( entry > 0 && economy.TryGetObject( entry, out var state ) )
				list.Add( economy.ThemeParkIncScanAttractionOf( state, thing, type, kind, flags, infoDesk, photoBooth, gender, item.Runtime.IsOpen ) );
			else
				list.Add( new ThemeParkIncScanAttraction( thing, type, kind, true, 0, item.Runtime.IsOpen, flags, 100f, 0, 0, infoDesk, photoBooth, gender ) );
		}
		return list;
	}

	/// <summary>
	/// The object list (<see cref="ParkEconomy.ThemeParkIncObjectList"/>, newest first) as the price finders read it: each placed object's type keys and, for one with an economy record, its daily
	/// rings. An attraction thing without a record (an obstacle, the lake, the gate, a camera path) is described by its type with empty rings; an entry no placed object holds (the prebuilt's tool
	/// entry 1710, which OpenTPW does not import) is left out.
	/// </summary>
	// [BIN:TPI-EXE:0x5B9B84 object list walk] the finders start at the world's +0x1EAB88 and follow each object's +0x14 to 0, reading the type record (0xA09AC8 -> 0x43C700 with the thing's +0x16): +0x600
	// (Info.WhichUIType), +0xCC (UsageInfo.IsPhotoBooth), +0x5C (Info.IsSpecial), the thing's +0x42 bit 1 (set by the builder 0x5DB61E from +0x1A4, UsageInfo.ProvidesRelief), +0x12C (activated) and the
	// history object +0x130
	// [EXT:tpi-capability-gates] the prebuilt's fixed item 1710 (a tool entry) is not imported, so its type keys are not known here and it is left out of the finders' walk
	private IEnumerable<ThemeParkIncPriceObject> ThemeParkIncPriceObjects( ParkEconomy economy )
	{
		var byInstance = new Dictionary<int, OriginalObject>();
		foreach ( var (item, instance) in economyInstances ?? new() )
			byInstance[instance] = item;
		Dictionary<int, OriginalObject>? byThing = null;
		foreach ( var entry in economy.ThemeParkIncObjectList )
		{
			OriginalObject? item;
			if ( entry > 0 )
				item = byInstance.GetValueOrDefault( entry );
			else
			{
				if ( byThing == null )
				{
					byThing = new Dictionary<int, OriginalObject>();
					foreach ( var candidate in Objects.Objects )
						byThing.TryAdd( candidate.ThingId, candidate );
				}
				item = byThing.GetValueOrDefault( -entry );
			}
			if ( item is not { IsDeleted: false } || item.ThingId is < 1 or > ushort.MaxValue )
				continue;
			var settings = item.Entry.Settings;
			var kind = settings.GetInt( "Info.WhichUIType", -1 );
			var photoBooth = settings.GetInt( "UsageInfo.IsPhotoBooth", 0 ) != 0;
			var relief = settings.GetInt( "UsageInfo.ProvidesRelief", 0 ) != 0;
			var special = settings.GetInt( "Info.IsSpecial", 0 ) == 1;
			// [BIN:TPI-EXE:0x5DB5B9 history object] the type's Upgrades[0].RunningCost (+0x2B4), UsageInfo.ChillsYouOut (+0x1B0) or UsageInfo.HoldsLitter (+0x1A8) allocates it
			var history = settings.GetInt( "Upgrades[0].RunningCost", 0 ) != 0 || settings.GetInt( "UsageInfo.ChillsYouOut", 0 ) != 0
				|| settings.GetInt( "UsageInfo.HoldsLitter", 0 ) != 0;
			var thing = (ushort)item.ThingId;
			if ( entry > 0 && economy.TryGetObject( entry, out var state ) )
				yield return economy.ThemeParkIncPriceObjectOf( state, kind, photoBooth, relief, special, history, thing );
			else
			{
				// a thing without an economy record takes no payment and no visit, so its rings (when it has the history object) hold nothing
				IReadOnlyList<uint>? empty = history ? Array.Empty<uint>() : null;
				yield return new ThemeParkIncPriceObject( thing, kind, photoBooth, relief, special, false, empty, empty, empty, empty );
			}
		}
	}

	/// <summary>
	/// The stranded-person scan (<see cref="ThemeParkIncStrandedScan"/>, <c>0x5B7860</c> with 1) over this level's thing list, newest first (<see cref="ThingPool.Capture"/>), its guests' stranded marks
	/// and its cell map, with the stamp counter of the park's cell map (<see cref="ParkCellMap.NextStamp"/>, counted with Theme Park Inc's navigator). A staff member's mark is never set
	/// (<c>ThemeParkIncStaffWorld.StaffRoute</c>), so the query raises the counter and answers 0 for each.
	/// </summary>
	private ushort ThemeParkIncStrandedRideExit()
	{
		if ( Guests is not { } guests )
			return 0;
		var things = new List<ThemeParkIncStrandedThing>();
		var people = new List<Guest?>();
		foreach ( var slot in Things.Capture() )
		{
			var guest = slot.Model == SaveThingModel.Guest ? guests.Find( slot.Id ) : null;
			things.Add( new ThemeParkIncStrandedThing( unchecked( (ushort)slot.Id ), (int)slot.Model, guest?.StrandedMark ?? 0, guest?.CellX ?? 0, guest?.CellY ?? 0 ) );
			people.Add( guest );
		}
		return ThemeParkIncStrandedScan.Find( things, new StrandedMap( this, guests.Grid.Cells ), ride: true, index =>
		{
			if ( people[index] is { } guest )
				guest.StrandedMark = 0;
		} );
	}

	private sealed class StrandedMap( Level level, ParkCellMap cells ) : IThemeParkIncStrandedMap
	{
		public int NextStamp() => cells.NextStamp();
		public bool InBounds( int x, int y ) => cells.InBounds( x, y );
		public byte Type( int x, int y ) => cells.RawTypeAt( x, y );
		public byte Link( int x, int y ) => cells.QueueLinkAt( x, y );
		public ushort Owner( int x, int y ) => cells.OwnerAt( x, y );
		public (ushort Thing, int Kind)? Attraction( int x, int y ) => level.ThemeParkIncAttractionOnCell( (x, y) ) is { } item
			? ((ushort)item.ThingId, item.Entry.Settings.GetInt( "Info.WhichUIType", -1 )) : null;
	}

	/// <summary>The newest placed object whose thing is filed under the cell (the head of the cell's chain, <c>0x5D9560</c>), null for none.</summary>
	private OriginalObject? ThemeParkIncAttractionOnCell( (int X, int Y) cell )
	{
		for ( var index = Objects.Objects.Count - 1; index >= 0; index-- )
		{
			var item = Objects.Objects[index];
			if ( !item.IsDeleted && item.ThingCell == cell && item.ThingId is > 0 and <= ushort.MaxValue )
				return item;
		}
		return null;
	}
}
