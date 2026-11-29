namespace OpenTPW;

/// <summary>
/// The developer path that loads Theme Park Inc's Science park from a native park file through the native loader (<c>--load-native-tpi-park &lt;file&gt;</c>, docs/reverse/TPI-PARK-WRITER.md "N2"):
/// a silent, offscreen smoke only, never the default start (user decision D-W3: the new-career start loads the prebuilt faithfully only after phase N5).
/// </summary>
public static class ThemeParkIncNativeParkFile
{
	/// <summary>The native park file the next Science park loads from; null for the default start. Set once from the command line.</summary>
	public static string? RequestedPath { get; internal set; }

	/// <summary>Where the developer path writes the loaded park back as a native file once the park is up (<c>--save-native-tpi-park &lt;file&gt;</c>); null for none.</summary>
	public static string? SavePath { get; internal set; }

	/// <summary>
	/// Writes <paramref name="level"/>'s park as a native park file at <see cref="SavePath"/> (<see cref="Level.WriteNativeThemeParkIncPark"/>), in the container of the file it was loaded from
	/// (its version block, language, banner and header block): the developer path's round trip. An existing file is not replaced.
	/// </summary>
	internal static void WriteRequested( Level level )
	{
		if ( SavePath is not { } path || RequestedPath is not { } source )
			return;
		var payload = level.WriteNativeThemeParkIncPark( out var evidence );
		foreach ( var line in evidence )
			Log.Trace( $"Native park save: {line}" );
		using var reader = new SaveReader( source );
		SaveContainerWriter.WriteFile( path, SaveContainerFields.Of( reader ), payload.Write() );
		Log.Trace( $"Native park save: {path} written." );
	}

	/// <summary>The decoded payload of a native park file on the host's file system (the container, the version block and the BILZ chunk, as <see cref="SaveReader"/> reads them).</summary>
	public static ReadOnlyMemory<byte> ReadPayload( string path )
	{
		ArgumentException.ThrowIfNullOrEmpty( path );
		using var stream = File.OpenRead( path );
		using var reader = new SaveReader( stream );
		return reader.ReadFile();
	}
}
