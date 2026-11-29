using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace OpenTPW.Tests;

/// <summary>
/// The Theme Park Inc native park writer, phase N1 (container and pass-through): the block order and delimiters of the payload writer 0x441060, the World framing of 0x64A230 (variables,
/// EATC, LDMT, tags, ENOD, special rides), the container with its version block (0x43EE20, 0x43EA60, 0x440A20, 0x7F9170), the writer's strictness and the field-level diff. The synthetic
/// tests need no original data; the prebuilt tests read prebuilt.TPWS through OPENTPW_TPI_PATH and never commit its bytes.
/// </summary>
[TestClass]
[DoNotParallelize]
public class ThemeParkIncSaveWriterTests
{
	private static readonly byte[] Bitmap = new byte[32];

	/// <summary>A minimal World the readers accept: a UI receiver (id 2) and a mechanic HQ (id 1), every cell empty, a fresh calendar.</summary>
	internal static ThemeParkIncSavePayload Blank()
	{
		var world = new ThemeParkIncSaveWorldData
		{
			Variables = new ThemeParkIncWorldVariables( 3, 0, 0, 0, 0, 0, 74, 1, 0, 0, 0, 0, 0, 0, 0, 0xAF76u, 0, 0, 0, 2, 0, 0, 0, 0, 0, 0, 0, 0, 0 ),
			Calendar = new ThemeParkIncCalendar( 0, 126229911969900000, 126229911969900000, 2000, 0, 4, 15000 ),
			Cells = Enumerable.Range( 0, ThemeParkIncSaveWorld.MapCells ).Select( _ => new byte[1] ).ToArray(),
		};
		world.StaffPool.Candidates.AddRange( Enumerable.Range( 0, ThemeParkIncStaffPool.Slots ).Select( _ => new ThemeParkIncStaffCandidateRecord( 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 ) ) );
		world.Things.Add( new ThemeParkIncThingEntry { Id = 2, Next = 1, Model = ThemeParkIncThingModel.UIMsgReceiver, Body = new byte[8] } );
		world.Things.Add( new ThemeParkIncThingEntry { Id = 1, Next = 0, Model = ThemeParkIncThingModel.MechanicHq, Body = new byte[10] } );
		var payload = new ThemeParkIncSavePayload
		{
			World = world,
			Scripts = new SaveScriptsData { SlotWords = new uint[] { 0 } },
			MessageLists = Enumerable.Range( 0, (int)ThemeParkIncSavePayload.MessageListCount ).Select( _ => Array.Empty<ushort>() ).ToList(),
			Rsse = new SaveRsseData(),
			Coasters = new SaveCoastersData(),
			Sound = new SaveSoundData(),
		};
		payload.MessageLists[7] = new ushort[] { 1, 2 };
		return payload;
	}

	private static SaveContainerFields Fields( string? version = "Version: Beta_21\r\n" ) =>
		new( SaveContainerFields.WriterMagic, 0, "A banner of the writer's own", Bitmap ) { ThemeParkIncVersion = new ThemeParkIncVersionBlock( version ) };

	private static string? PrebuiltPath()
	{
		var path = Environment.GetEnvironmentVariable( "OPENTPW_TPI_PATH" );
		if ( string.IsNullOrWhiteSpace( path ) || !Directory.Exists( path ) )
			return null;
		var dataPath = Directory.Exists( Path.Combine( path, "Data" ) ) ? Path.Combine( path, "Data" ) : path;
		var file = Path.Combine( dataPath, "PreBuilt", "prebuilt.TPWS" );
		return File.Exists( file ) ? file : null;
	}

	private static byte[] PrebuiltFile() =>
		File.ReadAllBytes( PrebuiltPath() ?? throw new AssertInconclusiveException( "Set OPENTPW_TPI_PATH for the Theme Park Inc prebuilt-save fixture." ) );

	private static int FirstDifference( byte[] left, byte[] right ) =>
		Enumerable.Range( 0, Math.Min( left.Length, right.Length ) ).FirstOrDefault( index => left[index] != right[index], left.Length == right.Length ? -1 : Math.Min( left.Length, right.Length ) );

	private static byte[] StoredTag( string tag ) => Encoding.ASCII.GetBytes( tag ).Reverse().ToArray();

	[TestMethod]
	public void ABlankPayloadWritesTheNineteenBlocksInWriterOrderWithTheirDelimiters()
	{
		var bytes = Blank().Write();
		var layout = SavePayloadLayout.ParseThemeParkInc( bytes );
		CollectionAssert.AreEqual( Enum.GetValues<SaveBlock>(), layout.Blocks.Select( block => block.Block ).ToArray() );
		foreach ( var (block, tag) in SavePayloadLayout.Delimiters )
			CollectionAssert.AreEqual( StoredTag( tag ), bytes.AsSpan( layout[block].DelimiterOffset, 4 ).ToArray(), $"{tag} is stored byte-reversed after the {block} block" );
		Assert.AreEqual( -1, layout[SaveBlock.ActionRecording].DelimiterOffset );
		Assert.AreEqual( 0, layout[SaveBlock.UI].Length, "the UI writer 0x4F8630 is a bare ret" );
		Assert.AreEqual( bytes.Length, layout[SaveBlock.AdvisorScoring].DelimiterOffset + 4, "CSDA is the last four bytes" );
		Assert.AreEqual( 48, layout[SaveBlock.Camera].Length );
		CollectionAssert.AreEqual( bytes, ThemeParkIncSavePayload.Read( bytes ).Write(), "read, then written again" );
	}

	[TestMethod]
	public void TheWorldFramingIsTheWritersVariablesListMarkersTagsAndTail()
	{
		var bytes = Blank().Write();
		var layout = SavePayloadLayout.ParseThemeParkInc( bytes );
		var world = ThemeParkIncSaveWorld.Parse( bytes, layout, 128, 128 );
		Assert.AreEqual( 3u, BinaryPrimitives.ReadUInt32LittleEndian( bytes.AsSpan( layout[SaveBlock.World].Offset ) ) );
		Assert.AreEqual( 74u, world.Variables.GameTick );
		Assert.AreEqual( layout[SaveBlock.World].Offset + ThemeParkIncWorldVariables.Bytes, world.ObjectControls.Offset );
		var expected = new List<byte>();
		void Word( uint value ) => expected.AddRange( BitConverter.GetBytes( value ) );
		Word( 2 );
		expected.AddRange( "EATC"u8.ToArray() );
		Word( 1 );
		Word( 17 );
		expected.AddRange( "LDMTSMIU"u8.ToArray() );
		expected.AddRange( new byte[8] );
		Word( 0 );
		Word( 10 );
		expected.AddRange( "LDMTQHEM"u8.ToArray() );
		expected.AddRange( new byte[10] );
		expected.AddRange( "ENOD"u8.ToArray() );
		Word( 0 );
		CollectionAssert.AreEqual( expected.ToArray(), bytes.AsSpan( world.ThingListOffset, layout[SaveBlock.World].End - world.ThingListOffset ).ToArray() );
	}

	[TestMethod]
	public void TheMessageCentreWritesItsConstantCountAndAscendingLists()
	{
		var bytes = Blank().Write();
		var layout = SavePayloadLayout.ParseThemeParkInc( bytes );
		var block = bytes.AsSpan( layout[SaveBlock.MessageCentre].Offset, layout[SaveBlock.MessageCentre].Length );
		Assert.AreEqual( 45u, BinaryPrimitives.ReadUInt32LittleEndian( block ) );
		Assert.AreEqual( 4 + 45 * 4 + 2 * 2, block.Length );
		var unordered = Blank();
		unordered.MessageLists[7] = new ushort[] { 2, 1 };
		Assert.ThrowsException<InvalidOperationException>( () => unordered.Write() );
		var repeated = Blank();
		repeated.MessageLists[7] = new ushort[] { 1, 1 };
		Assert.ThrowsException<InvalidOperationException>( () => repeated.Write() );
		var short44 = Blank();
		short44.MessageLists.RemoveAt( 44 );
		Assert.ThrowsException<InvalidOperationException>( () => short44.Write() );
		// list 7 holds 1, 2 at the end of the 4 + 8 * 4 bytes before it. The loader 0x437140 inserts each id into a std::set: a repeat fails the load, any order loads and is
		// written back ascending, and the count word is not checked
		var entries = layout[SaveBlock.MessageCentre].Offset + 4 + 8 * 4;
		var duplicate = (byte[])bytes.Clone();
		BinaryPrimitives.WriteUInt16LittleEndian( duplicate.AsSpan( entries + 2 ), 1 );
		Assert.ThrowsException<InvalidDataException>( () => ThemeParkIncSavePayload.Read( duplicate ) );
		var descending = (byte[])bytes.Clone();
		BinaryPrimitives.WriteUInt16LittleEndian( descending.AsSpan( entries ), 2 );
		BinaryPrimitives.WriteUInt16LittleEndian( descending.AsSpan( entries + 2 ), 1 );
		var sorted = ThemeParkIncSavePayload.Read( descending );
		CollectionAssert.AreEqual( new ushort[] { 1, 2 }, sorted.MessageLists[7] );
		CollectionAssert.AreEqual( bytes, sorted.Write(), "a load, then a save, writes the list ascending" );
		var count = (byte[])bytes.Clone();
		BinaryPrimitives.WriteUInt32LittleEndian( count.AsSpan( layout[SaveBlock.MessageCentre].Offset ), 29 );
		CollectionAssert.AreEqual( bytes, ThemeParkIncSavePayload.Read( count ).Write(), "the count word is ignored on load and written as 45" );
	}

	[TestMethod]
	public void AModelTwoThingIsRefusedLikeEveryModelWithoutASerializer()
	{
		foreach ( var model in new uint[] { 0, 2, 24 } )
		{
			var payload = Blank();
			payload.World.Things[1].Model = (ThemeParkIncThingModel)model;
			var exception = Assert.ThrowsException<InvalidOperationException>( () => payload.Write(), $"model {model}" );
			StringAssert.Contains( exception.Message, "model", $"model {model}" );
		}
	}

	[TestMethod]
	public void AModelEighteenThingIsFramedAsTheChallengeSystemAndRoundTrips()
	{
		var challengeBytes = ThemeParkIncBodyLayout.For( ThemeParkIncThingModel.ChallengeSystem )!.MinimumBytes;
		var payload = Blank();
		payload.World.Things[1].Next = 3;
		payload.World.Things.Add( new ThemeParkIncThingEntry { Id = 3, Next = 0, Model = ThemeParkIncThingModel.ChallengeSystem18, Body = new byte[challengeBytes] } );
		var bytes = payload.Write();
		var world = ThemeParkIncSaveWorld.Parse( bytes, SavePayloadLayout.ParseThemeParkInc( bytes ), 128, 128 );
		var thing = world.Find( 3 )!.Value;
		Assert.AreEqual( ThemeParkIncThingModel.ChallengeSystem18, thing.Model );
		Assert.AreEqual( challengeBytes, thing.BodyLength );
		Assert.AreEqual( 18u, BinaryPrimitives.ReadUInt32LittleEndian( bytes.AsSpan( thing.Offset + 4 ) ) );
		CollectionAssert.AreEqual( "LDMTQHHC"u8.ToArray(), bytes.AsSpan( thing.Offset + 8, 8 ).ToArray(), "the writer's case 0x64B298 is the challenge system's" );
		Assert.IsNull( world.ChallengeSystem, "the body is carried; the park's challenge system is the class-19 thing" );
		CollectionAssert.AreEqual( bytes, ThemeParkIncSavePayload.Read( bytes ).Write() );
		Assert.IsTrue( ThemeParkIncPayloadDiff.Fields( bytes ).Any( field => field.Path.StartsWith( "World/Things/3 ChallengeSystem18/", StringComparison.Ordinal ) && field.Offset >= thing.BodyOffset + SaveThingBase.Bytes ) );
		var shortBody = Blank();
		shortBody.World.Things[1].Next = 3;
		shortBody.World.Things.Add( new ThemeParkIncThingEntry { Id = 3, Next = 0, Model = ThemeParkIncThingModel.ChallengeSystem18, Body = new byte[challengeBytes - 1] } );
		Assert.ThrowsException<InvalidOperationException>( () => shortBody.Write() );
	}

	[TestMethod]
	public void ABrokenThingListIsRefused()
	{
		var wrongNext = Blank();
		wrongNext.World.Things[0].Next = 3;
		Assert.ThrowsException<InvalidOperationException>( () => wrongNext.Write() );
		var openEnd = Blank();
		openEnd.World.Things[1].Next = 2;
		Assert.ThrowsException<InvalidOperationException>( () => openEnd.Write() );
		var repeated = Blank();
		repeated.World.Things[0].Id = 1;
		repeated.World.Things[0].Next = 1;
		Assert.ThrowsException<InvalidOperationException>( () => repeated.Write() );
		var zero = Blank();
		zero.World.Things[1].Id = 0;
		zero.World.Things[0].Next = 0;
		zero.World.Things.RemoveAt( 0 );
		Assert.ThrowsException<InvalidOperationException>( () => zero.Write() );
		var empty = Blank();
		empty.World.Things.Clear();
		Assert.ThrowsException<InvalidOperationException>( () => empty.Write() );
	}

	[TestMethod]
	public void MoreThanFourSpecialRidesAreRefused()
	{
		var slots = new byte[ThemeParkIncSpecialRide.SlotCount * ThemeParkIncSpecialRideSlot.Bytes];
		for ( var slot = 0; slot < ThemeParkIncSpecialRide.SlotCount; slot++ )
			BinaryPrimitives.WriteUInt32LittleEndian( slots.AsSpan( slot * ThemeParkIncSpecialRideSlot.Bytes + 6 ), ThemeParkIncSpecialRideSlot.UnusedType );
		var four = Blank();
		four.World.SpecialRides.AddRange( Enumerable.Range( 0, 4 ).Select( _ => new ThemeParkIncSpecialRide( 0, 0, slots ) ) );
		var bytes = four.Write();
		var world = ThemeParkIncSaveWorld.Parse( bytes, SavePayloadLayout.ParseThemeParkInc( bytes ), 128, 128 );
		Assert.AreEqual( 4, world.SpecialRides.Count );
		Assert.AreEqual( 4u, BinaryPrimitives.ReadUInt32LittleEndian( bytes.AsSpan( world.SpecialRidesOffset ) ) );
		var five = Blank();
		five.World.SpecialRides.AddRange( Enumerable.Range( 0, 5 ).Select( _ => new ThemeParkIncSpecialRide( 0, 0, slots ) ) );
		Assert.ThrowsException<InvalidOperationException>( () => five.Write() );
	}

	[TestMethod]
	public void BytesAfterTheLastDelimiterAreRefused()
	{
		var bytes = Blank().Write();
		var longer = bytes.Concat( new byte[] { 0, 0, 0, 0 } ).ToArray();
		Assert.ThrowsException<InvalidDataException>( () => ThemeParkIncSavePayload.Read( longer ) );
		Assert.ThrowsException<InvalidDataException>( () => ThemeParkIncPayloadDiff.Fields( longer ) );
	}

	[TestMethod]
	public void BodiesCellsAndCountsThatTheReadersWouldNotReadAreRefused()
	{
		var body = Blank();
		body.World.Things[0].Body = new byte[9];
		Assert.ThrowsException<InvalidOperationException>( () => body.Write() );
		var cell = Blank();
		cell.World.Cells[5] = new byte[] { 1 };
		Assert.ThrowsException<InvalidOperationException>( () => cell.Write() );
		var cells = Blank();
		cells.World.Cells = cells.World.Cells.Take( 100 ).ToArray();
		Assert.ThrowsException<InvalidOperationException>( () => cells.Write() );
		var clock = Blank();
		clock.Clock = new uint[3];
		Assert.ThrowsException<InvalidOperationException>( () => clock.Write() );
		var camera = Blank();
		camera.Camera = new uint[10];
		Assert.ThrowsException<InvalidOperationException>( () => camera.Write() );
		var pool = Blank();
		pool.World.StaffPool.Candidates.RemoveAt( 0 );
		Assert.ThrowsException<InvalidOperationException>( () => pool.Write() );
		var controls = Blank();
		controls.World.Controls.Count = 151;
		Assert.ThrowsException<InvalidOperationException>( () => controls.Write() );
		var version = Blank();
		version.World.Variables = version.World.Variables with { Version = 2 };
		Assert.ThrowsException<InvalidOperationException>( () => version.Write() );
		// the written payload is read back: a variable naming a thing of the wrong model fails there
		var reference = Blank();
		reference.World.Variables = reference.World.Variables with { StaffHq = 2 };
		Assert.ThrowsException<InvalidOperationException>( () => reference.Write() );
	}

	[TestMethod]
	public void TheContainerCarriesTheVersionBlockAndReadsBack()
	{
		var payload = Blank().Write();
		var file = SaveContainerWriter.WriteThemeParkInc( Fields(), payload );
		using var reader = new SaveReader( new MemoryStream( file ) );
		var info = reader.Inspect();
		Assert.IsTrue( info.IsThemeParkInc );
		Assert.AreEqual( "Version: Beta_21\r\n", info.VersionText );
		Assert.AreEqual( 24, info.VersionBlockBytes );
		Assert.AreEqual( 500u, info.Magic );
		Assert.AreEqual( 0x01221985u, info.Stamp );
		CollectionAssert.AreEqual( new byte[] { 0xF4, 1, 0, 0, 1, 19, 0, 0, 0 }, file.Take( 9 ).ToArray() );
		Assert.AreEqual( 0, file[4 + 24 - 1], "the line's NUL ends the version block" );
		Assert.AreEqual( "A banner of the writer's own", reader.InspectHeader().Banner );
		CollectionAssert.AreEqual( payload, reader.ReadFile() );
		var chunk = file.Length - (info.CompressedChunkLength);
		CollectionAssert.AreEqual( "BILZ"u8.ToArray(), file.Skip( chunk ).Take( 4 ).ToArray() );
		CollectionAssert.AreEqual( new uint[] { (uint)payload.Length, (uint)info.CompressedChunkLength, 15, 9, 0, 0 },
			Enumerable.Range( 1, 6 ).Select( word => BinaryPrimitives.ReadUInt32LittleEndian( file.AsSpan( chunk + word * 4 ) ) ).ToArray() );
		var again = SaveContainerFields.Of( reader );
		CollectionAssert.AreEqual( file, SaveContainerWriter.WriteThemeParkInc( again, payload ) );
		// the one-byte form: Ver.txt did not open
		var noVersion = SaveContainerWriter.WriteThemeParkInc( Fields( null ), payload );
		using var plain = new SaveReader( new MemoryStream( noVersion ) );
		Assert.AreEqual( 1, plain.Inspect().VersionBlockBytes );
		Assert.IsNull( SaveContainerFields.Of( plain ).ThemeParkIncVersion?.Text );
		CollectionAssert.AreEqual( payload, plain.ReadFile() );
	}

	[TestMethod]
	public void TheContainerWritersKeepTheTwoGamesApartAndRefuseWhatTheOriginalCannotWrite()
	{
		var payload = Blank().Write();
		var plain = new SaveContainerFields( SaveContainerFields.WriterMagic, 0, "", Bitmap );
		Assert.ThrowsException<ArgumentException>( () => SaveContainerWriter.Write( Fields(), payload ) );
		Assert.ThrowsException<ArgumentException>( () => SaveContainerWriter.WriteThemeParkInc( plain, payload ) );
		Assert.ThrowsException<ArgumentException>( () => SaveContainerWriter.WriteThemeParkInc( Fields( "" ), payload ) );
		Assert.ThrowsException<ArgumentException>( () => SaveContainerWriter.WriteThemeParkInc( Fields( new string( 'x', 0x80 ) ), payload ) );
		Assert.ThrowsException<ArgumentException>( () => SaveContainerWriter.WriteThemeParkInc( Fields( "Version: é" ), payload ) );
		Assert.ThrowsException<ArgumentException>( () => SaveContainerWriter.WriteThemeParkInc( Fields() with { Magic = 400 }, payload ) );
		SaveContainerWriter.WriteThemeParkInc( Fields( new string( 'x', 0x7F ) ), payload );
		// 0x7F9170 deflates into a buffer of the payload's own length: a payload that does not shrink by the chunk header fails the original's save
		var random = new byte[64];
		new Random( 1 ).NextBytes( random );
		Assert.ThrowsException<ArgumentException>( () => SaveContainerWriter.WriteThemeParkInc( Fields(), random ) );
		Assert.IsTrue( SaveContainerWriter.Write( plain, random ).Length > 0, "the Theme Park World writer keeps its rules" );
	}

	[TestMethod]
	public void TheVersionLineIsReadAsFgetsReadsIt()
	{
		var folder = Path.Combine( Path.GetTempPath(), $"opentpw-tpi-version-{Guid.NewGuid():N}" );
		Directory.CreateDirectory( folder );
		try
		{
			var path = Path.Combine( folder, "Ver.txt" );
			Assert.IsNull( ThemeParkIncVersionBlock.FromVersionFile( path ).Text, "no file: the one-byte form" );
			File.WriteAllBytes( path, Encoding.ASCII.GetBytes( "Version: Beta_21\r\nSecond line\r\n" ) );
			Assert.AreEqual( "Version: Beta_21\r\n", ThemeParkIncVersionBlock.FromVersionFile( path ).Text );
			File.WriteAllBytes( path, Encoding.ASCII.GetBytes( new string( 'v', 200 ) ) );
			Assert.AreEqual( new string( 'v', 0x7F ), ThemeParkIncVersionBlock.FromVersionFile( path ).Text );
			File.WriteAllBytes( path, Encoding.ASCII.GetBytes( "No line end" ) );
			Assert.AreEqual( "No line end", ThemeParkIncVersionBlock.FromVersionFile( path ).Text );
			File.WriteAllBytes( path, Array.Empty<byte>() );
			Assert.ThrowsException<InvalidDataException>( () => ThemeParkIncVersionBlock.FromVersionFile( path ) );
			File.WriteAllBytes( path, new byte[] { (byte)'V', 0, (byte)'\n' } );
			Assert.ThrowsException<InvalidDataException>( () => ThemeParkIncVersionBlock.FromVersionFile( path ) );
		}
		finally
		{
			Directory.Delete( folder, true );
		}
	}

	[TestMethod]
	public void TheFieldMapCoversEveryByteAndTheDiffNamesTheChangedFields()
	{
		var original = Blank();
		var bytes = original.Write();
		var fields = ThemeParkIncPayloadDiff.Fields( bytes );
		var position = 0;
		foreach ( var field in fields )
		{
			Assert.AreEqual( position, field.Offset, field.Path );
			position += field.Size;
		}
		Assert.AreEqual( bytes.Length, position, "the fields cover the payload" );
		Assert.AreEqual( fields.Count, fields.Select( field => field.Path ).Distinct().Count(), "every path is unique" );
		Assert.AreEqual( 0, ThemeParkIncPayloadDiff.Compare( bytes, bytes ).Count );
		var changed = Blank();
		changed.World.Variables = changed.World.Variables with { GameTick = 75 };
		changed.MessageLists[7] = new ushort[] { 1, 2, 3 };
		changed.World.Things[1].Next = 3;
		changed.World.Things.Add( new ThemeParkIncThingEntry { Id = 3, Next = 0, Model = ThemeParkIncThingModel.Trnr, Body = new byte[8] } );
		changed.Camera[11] = 0x3F800000;
		var differences = ThemeParkIncPayloadDiff.Compare( bytes, changed.Write() );
		CollectionAssert.AreEquivalent( new[]
		{
			"World/Variables/mGameTick", "World/Things/1 MechanicHq/Used Thing Next", "World/Things/3 Trnr/Used Thing Next", "World/Things/3 Trnr/thingmodel",
			"World/Things/3 Trnr/LDMT", "World/Things/3 Trnr/tag", "World/Things/3 Trnr/mX", "World/Things/3 Trnr/mY", "World/Things/3 Trnr/mMapChild", "World/Things/3 Trnr/mMapParent",
			"MessageCentre/list[7]/count", "MessageCentre/list[7]/thing 3", "Camera/gf_SavedRideYRotation",
		}, differences.Select( difference => difference.Path ).ToArray() );
		var tick = differences.Single( difference => difference.Path == "World/Variables/mGameTick" );
		Assert.IsTrue( tick.OnBothSides );
		Assert.AreEqual( 0, tick.FirstDifferingByte );
		Assert.IsTrue( differences.Where( difference => difference.Path.StartsWith( "World/Things/3 " ) ).All( difference => difference.LeftOffset == -1 ) );
		var masked = ThemeParkIncPayloadDiff.Compare( bytes, changed.Write(), path => path.StartsWith( "World/Things/" ) || path.StartsWith( "MessageCentre/" ) || path.StartsWith( "Camera/" ) );
		CollectionAssert.AreEqual( new[] { "World/Variables/mGameTick" }, masked.Select( difference => difference.Path ).ToArray() );
	}

	// T0: the prebuilt, read into block models and written again, is the same file
	[TestMethod]
	public void ThePrebuiltWritesBackToItsBytes()
	{
		var original = PrebuiltFile();
		using var reader = new SaveReader( new MemoryStream( original ) );
		var payload = reader.ReadFile();
		var model = ThemeParkIncSavePayload.Read( payload );
		var written = model.Write();
		Assert.AreEqual( -1, FirstDifference( payload, written ), "the payload written again differs" );
		var fields = SaveContainerFields.Of( reader );
		Assert.AreEqual( "Version: Beta_21\r\n", fields.ThemeParkIncVersion?.Text );
		var container = SaveContainerWriter.WriteThemeParkInc( fields, written );
		Assert.AreEqual( -1, FirstDifference( original, container ), "the container written again differs" );
	}

	[TestMethod]
	public void TheOpenTpwReaderImportsTheWrittenPrebuilt()
	{
		var original = PrebuiltFile();
		using var source = new SaveReader( new MemoryStream( original ) );
		var payload = ThemeParkIncSavePayload.Read( source.ReadFile() ).Write();
		var folder = Path.Combine( Path.GetTempPath(), $"opentpw-tpi-writer-{Guid.NewGuid():N}" );
		Directory.CreateDirectory( folder );
		try
		{
			var path = Path.Combine( folder, "autosave.TPWS" );
			SaveContainerWriter.WriteFile( path, SaveContainerFields.Of( source ), payload );
			Assert.ThrowsException<IOException>( () => SaveContainerWriter.WriteFile( path, SaveContainerFields.Of( source ), payload ), "an existing file is not replaced" );
			using var reader = new SaveReader( path );
			Assert.IsTrue( reader.Inspect().IsThemeParkInc );
			var read = reader.ReadFile();
			var layout = SavePayloadLayout.ParseThemeParkInc( read );
			var world = ThemeParkIncSaveWorld.Parse( read, layout, 128, 128 );
			Assert.AreEqual( 37, world.Things.Count );
			var dataPath = Path.GetDirectoryName( Path.GetDirectoryName( PrebuiltPath() )! )!;
			using var archive = new WadArchive( Path.Combine( dataPath, "levels/science/terrain.wad" ) );
			var map = new MapFile( new MemoryStream( archive.GetFile( "base.map" )!.GetData() ) );
			var park = OriginalParkImport.ImportThemeParkInc( read, map );
			Assert.AreEqual( 23, park.ThemeParkIncObjects.Count );
		}
		finally
		{
			Directory.Delete( folder, true );
		}
	}

	[TestMethod]
	public void APrebuiltWhoseChallengeSystemIsSavedAsModelEighteenReadsAndImports()
	{
		using var source = new SaveReader( new MemoryStream( PrebuiltFile() ) );
		var model = ThemeParkIncSavePayload.Read( source.ReadFile() );
		var challenge = model.World.Things.Single( thing => thing.Model == ThemeParkIncThingModel.ChallengeSystem );
		challenge.Model = ThemeParkIncThingModel.ChallengeSystem18;
		var payload = model.Write();
		var world = ThemeParkIncSaveWorld.Parse( payload, SavePayloadLayout.ParseThemeParkInc( payload ), 128, 128 );
		Assert.AreEqual( ThemeParkIncThingModel.ChallengeSystem18, world.Find( (int)challenge.Id )!.Value.Model );
		Assert.IsNull( world.ChallengeSystem );
		CollectionAssert.AreEqual( payload, ThemeParkIncSavePayload.Read( payload ).Write() );
		var dataPath = Path.GetDirectoryName( Path.GetDirectoryName( PrebuiltPath() )! )!;
		using var archive = new WadArchive( Path.Combine( dataPath, "levels/science/terrain.wad" ) );
		var map = new MapFile( new MemoryStream( archive.GetFile( "base.map" )!.GetData() ) );
		Assert.AreEqual( 23, OriginalParkImport.ImportThemeParkInc( payload, map ).ThemeParkIncObjects.Count );
	}

	[TestMethod]
	public void TheVersionLineOfTheInstallationIsThePrebuiltsLine()
	{
		var dataPath = Path.GetDirectoryName( Path.GetDirectoryName( PrebuiltPath() ?? throw new AssertInconclusiveException( "Set OPENTPW_TPI_PATH for the Theme Park Inc prebuilt-save fixture." ) ) )!;
		using var reader = new SaveReader( new MemoryStream( PrebuiltFile() ) );
		var versionFile = Directory.EnumerateFiles( dataPath ).FirstOrDefault( file => string.Equals( Path.GetFileName( file ), "Ver.txt", StringComparison.OrdinalIgnoreCase ) );
		if ( versionFile == null )
			Assert.Inconclusive( "The Theme Park Inc data folder has no Ver.txt." );
		Assert.AreEqual( reader.Inspect().VersionText, ThemeParkIncVersionBlock.FromVersionFile( versionFile ).Text );
	}

	[TestMethod]
	public void ThePrebuiltsFieldMapCoversEveryByteAndDiffsOnlyWhatChanged()
	{
		using var reader = new SaveReader( new MemoryStream( PrebuiltFile() ) );
		var payload = reader.ReadFile();
		var fields = ThemeParkIncPayloadDiff.Fields( payload );
		var position = 0;
		foreach ( var field in fields )
		{
			Assert.AreEqual( position, field.Offset, field.Path );
			position += field.Size;
		}
		Assert.AreEqual( payload.Length, position );
		Assert.AreEqual( fields.Count, fields.Select( field => field.Path ).Distinct().Count(), "every path is unique" );
		Assert.AreEqual( 0, ThemeParkIncPayloadDiff.Compare( payload, ThemeParkIncSavePayload.Read( payload ).Write() ).Count, "T1 of the pass-through: no field differs" );
		var model = ThemeParkIncSavePayload.Read( payload );
		model.World.Variables = model.World.Variables with { GameTick = model.World.Variables.GameTick + 1 };
		var lab = model.World.Things.Single( thing => thing.Model == ThemeParkIncThingModel.ResearchLab );
		var labField = ThemeParkIncBodyLayout.For( ThemeParkIncThingModel.ResearchLab )!.Fields( lab.Body ).First( field => field.Offset >= SaveThingBase.Bytes && field.Size == 4 );
		lab.Body[labField.Offset] ^= 1;
		var differences = ThemeParkIncPayloadDiff.Compare( payload, model.Write() ).Select( difference => difference.Path ).ToList();
		CollectionAssert.Contains( differences, "World/Variables/mGameTick" );
		CollectionAssert.Contains( differences, $"World/Things/{lab.Id} ResearchLab/{labField.Path}" );
		Assert.AreEqual( 2, differences.Count, string.Join( ", ", differences ) );
		// an attraction field, named by the serializer order 0x5DC430
		var price = fields.First( field => field.Path.EndsWith( " Attraction/mPricePerUse", StringComparison.Ordinal ) );
		var cheaper = (byte[])payload.Clone();
		cheaper[price.Offset] ^= 1;
		CollectionAssert.AreEqual( new[] { price.Path }, ThemeParkIncPayloadDiff.Compare( payload, cheaper ).Select( difference => difference.Path ).ToArray() );
	}
}
