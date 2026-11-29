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
}
