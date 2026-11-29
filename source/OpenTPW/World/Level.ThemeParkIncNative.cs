namespace OpenTPW;

public partial class Level
{
	/// <summary>
	/// The park as a native Theme Park Inc park file (phase N2, docs/reverse/TPI-PARK-WRITER.md): the save's two hooks (<see cref="ThemeParkIncNativeLoadSemantics.FlushBeforeSave"/>,
	/// <see cref="ThemeParkIncNativeLoadSemantics.SnapshotClock"/>), then the families N2 writes from live state over the file the park was loaded from, everything else carried. Only a park
	/// loaded from a native file (<see cref="OriginalPark.NativeFile"/>, the developer path) has one.
	/// </summary>
	internal ThemeParkIncSavePayload WriteNativeThemeParkIncPark( out IReadOnlyList<string> evidence )
	{
		if ( OriginalPark?.NativeFile is not { } template || Park?.Economy is not { } economy )
			throw new InvalidOperationException( "Only a park loaded from a native Theme Park Inc park file writes one in phase N2." );
		// [BIN:TPI-EXE:0x441F50 save hooks] the save entry 0x43EE20 runs the world's flush 0x64E160, then the clock snapshot 0x41B8D0, before the payload writer 0x441060
		ThemeParkIncNativeLoadSemantics.FlushBeforeSave( Things );
		ThemeParkIncNativeLoadSemantics.SnapshotClock();
		var banks = TpiStaffWorld?.SpriteBanks;
		return ThemeParkIncNativePark.Export( template, economy, Things, new ThemeParkIncNativeExportOptions(
			BankCount: banks == null ? null : role => banks.BankCount( ThemeParkIncStaffWorld.SpriteTypeOf( role ) ),
			CurrentObstacle: ThemeParkIncCurrentObstacle ), out evidence );
	}
}
