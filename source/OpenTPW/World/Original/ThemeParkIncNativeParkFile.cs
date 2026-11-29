namespace OpenTPW;

/// <summary>
/// The developer path that loads Theme Park Inc's Science park from a native park file through the native loader (<c>--load-native-tpi-park &lt;file&gt;</c>, docs/reverse/TPI-PARK-WRITER.md "N2"):
/// a silent, offscreen smoke only, never the default start (user decision D-W3: the new-career start loads the prebuilt faithfully only after phase N5).
/// </summary>
public static class ThemeParkIncNativeParkFile
{
	/// <summary>The native park file the next Science park loads from; null for the default start. Set once from the command line.</summary>
	public static string? RequestedPath { get; internal set; }

	/// <summary>The decoded payload of a native park file on the host's file system (the container, the version block and the BILZ chunk, as <see cref="SaveReader"/> reads them).</summary>
	public static ReadOnlyMemory<byte> ReadPayload( string path )
	{
		ArgumentException.ThrowIfNullOrEmpty( path );
		using var stream = File.OpenRead( path );
		using var reader = new SaveReader( stream );
		return reader.ReadFile();
	}
}
