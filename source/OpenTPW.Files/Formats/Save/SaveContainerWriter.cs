using System.Buffers.Binary;

namespace OpenTPW;

/// <summary>
/// What tp.exe's container writer puts in front of the compressed payload (docs/SAVE-CONTAINER.md): the language byte, the copyright banner and the 256-bit
/// bitmap of the content the park needs. <see cref="Magic"/> is 500 for every file tp.exe writes (the static at 0x6FD928); the shipped <c>Easymode.TPWI</c> carries 400.
/// </summary>
/// <param name="Language">0 English, 1 Spanish, 2 Italian, 3 Swedish, 4 German, 5 French, 6 Japanese (the chain of name compares at 0x415F88..0x416048; any other language name writes 0).</param>
/// <param name="Banner">The text copied into the 0x500-byte UTF-16 field (the original copies its per-language notice from the table at 0x78A464); at most 0x27F characters.</param>
/// <param name="RequiredContent">The first 32 bytes of the 0x100-byte header block (a copy of the 8 words at 0x802080); the rest of the block is zero.</param>
public sealed record SaveContainerFields( uint Magic, byte Language, string Banner, byte[] RequiredContent )
{
	public const uint WriterMagic = 500;
	public const int BannerCharacters = 0x280;
	public const int RequiredContentBytes = 32;

	/// <summary>
	/// The Theme Park Inc version block (writer <c>0x43EA60</c>) this container carries after its magic; null for a Theme Park World container, which has none. A container with it is
	/// written by <see cref="SaveContainerWriter.WriteThemeParkInc"/>, one without it by <see cref="SaveContainerWriter.Write"/>.
	/// </summary>
	public ThemeParkIncVersionBlock? ThemeParkIncVersion { get; init; }

	/// <summary>The fields of an existing container (its banner, language, bitmap, magic and, for Theme Park Inc, its version block), for writing an equivalent one.</summary>
	public static SaveContainerFields Of( SaveReader reader )
	{
		ArgumentNullException.ThrowIfNull( reader );
		var info = reader.Inspect();
		var header = reader.InspectHeader();
		return new SaveContainerFields( info.Magic, info.Language, header.Banner, header.RequiredContent )
		{
			ThemeParkIncVersion = info.IsThemeParkInc ? new ThemeParkIncVersionBlock( info.VersionText ) : null,
		};
	}
}

/// <summary>
/// The Theme Park Inc version block (writer <c>0x43EA60</c>): <c>u8 1</c>, a <c>u32</c> length and the first line of <c>data\Ver.txt</c> with its NUL, or <c>u8 0</c> alone when the
/// file does not open. <see cref="Text"/> is that line without the NUL (retail <c>"Version: Beta_21\r\n"</c>), or null for the one-byte form. The loader (<c>0x43EBA0</c>) refuses a
/// file whose line differs from its own <c>Ver.txt</c> (error 9), so a writer takes the line from the user's installation, never a constant.
/// </summary>
public sealed record ThemeParkIncVersionBlock( string? Text )
{
	/// <summary>The <c>fgets</c> buffer of the writer: at most 0x7F characters before the NUL.</summary>
	public const int MaximumCharacters = 0x80 - 1;

	/// <summary>
	/// The block the writer makes from <paramref name="path"/> (the installation's <c>Ver.txt</c>): the one-byte form when the file does not exist, otherwise its first line as
	/// <c>fgets</c> reads it in binary mode: up to and including the first line feed, at most <see cref="MaximumCharacters"/> bytes. Throws <see cref="InvalidDataException"/> for an
	/// empty file or a line with a NUL or a byte the reader would not take for version text, where the original's <c>strlen</c> would measure something else.
	/// </summary>
	// [BIN:TPI-EXE:0x43EA71 version file] fopen(0x9AAA04 "data\\Ver.txt", 0x9AAA14 "rb"), then fgets(buffer, 0x80, file) (0x43EAAD) and fclose; the length written is strlen + 1
	public static ThemeParkIncVersionBlock FromVersionFile( string path )
	{
		ArgumentNullException.ThrowIfNull( path );
		if ( !File.Exists( path ) )
			return new ThemeParkIncVersionBlock( (string?)null );
		var bytes = File.ReadAllBytes( path );
		var length = 0;
		while ( length < bytes.Length && length < MaximumCharacters )
		{
			if ( bytes[length++] == (byte)'\n' )
				break;
		}
		if ( length == 0 )
			throw new InvalidDataException( $"{path} is empty: the original's fgets reads no version line from it." );
		var characters = new char[length];
		for ( var index = 0; index < length; index++ )
		{
			var value = bytes[index];
			if ( value is not (>= 0x20 and <= 0x7E or (byte)'\r' or (byte)'\n') )
				throw new InvalidDataException( $"{path} has the byte 0x{value:X2} in its first line, which the version block does not carry as text." );
			characters[index] = (char)value;
		}
		return new ThemeParkIncVersionBlock( new string( characters ) );
	}
}

/// <summary>
/// Writes a Theme Park World save container: the byte-exact twin of tp.exe's save function <c>0x414920</c>, which writes the magic from the static 500, calls the header
/// writer <c>0x415F50</c> (language byte, 0x500-byte banner, 0x100-byte header block, <c>htonl(0x01221985)</c> stamp, online flag) and then the compressed payload as
/// one BILZ chunk (<c>0x619280</c>: <c>'BILZ'</c>, the payload length, the chunk length including its 0x1C header bytes, the words 15 (window bits), 9 (memory level), 0, 0 and a
/// zlib 1.1.3 stream, <see cref="ClassicZlibDeflater"/>).
/// </summary>
public static class SaveContainerWriter
{
	// [BIN:TPW-EXE:0x415F50 header writer] a zeroed 0x500-byte banner buffer and a zeroed 0x100-byte header buffer are filled from the language table (0x78A464) and the 8-word bitmap 0x802080 and written in full; then the stamp (htonl of 0x749870 = 0x01221985) and the online flag word
	// [BIN:TPW-EXE:0x619280 BILZ writer] deflateInit2(-1, 8, 15, 9, 0) and deflate(Z_FINISH); header words 'BILZ', source length, compressed length + 0x1C, 15, 9, 0, 0
	public const int ChunkHeaderBytes = 28;
	private const uint Stamp = 0x01221985;
	private const int BannerBytes = 0x500;
	private const int HeaderBytes = 0x100;

	public static byte[] Write( SaveContainerFields fields, ReadOnlySpan<byte> payload )
	{
		ArgumentNullException.ThrowIfNull( fields );
		if ( fields.ThemeParkIncVersion != null )
			throw new ArgumentException( "These are Theme Park Inc container fields (version block); write them with WriteThemeParkInc.", nameof( fields ) );
		Validate( fields, payload );
		return WriteContainer( fields, ReadOnlySpan<byte>.Empty, payload, ClassicZlibDeflater.Compress( payload ) );
	}

	/// <summary>
	/// Writes a Theme Park Inc save container: the twin of Game.exe's save function <c>0x43EE20</c> for an offline save. It writes the magic from the static 500 (<c>0x93A544</c>), the
	/// version block (<c>0x43EA60</c>, <see cref="ThemeParkIncVersionBlock"/>), the header (<c>0x440A20</c>: the same language byte, banner, header block, stamp and online flag as
	/// tp.exe's) and the payload compressed into one BILZ chunk by <c>0x7F9170</c>, whose header and zlib parameters are tp.exe's. <c>0x7F9170</c> deflates into a buffer of the payload's
	/// own length (the caller <c>0x43F05D</c> passes the payload size for both), so a payload whose chunk would not fit fails the original's save; it is refused here too.
	/// </summary>
	// [BIN:TPI-EXE:0x43EE20 save entry] opens the file, writes the u32 at 0x93A544 (500), calls 0x43EA60 (version block) and 0x440A20 (header), then runs the pre-save hooks 0x64E160 and 0x41B8D0, the payload writer 0x441060 into a memory file, the compressor 0x7CFF80 (singleton vtable 0x941284, method +4 = 0x7F9170) and appends the chunk (0x7CFDF0)
	// [BIN:TPI-EXE:0x43EA60 version block] fopen("data\\Ver.txt", "rb"); on failure one byte 0; otherwise fgets(buffer, 0x80), the byte 1, the u32 strlen + 1 and that many bytes (the line and its NUL)
	// [BIN:TPI-EXE:0x440A20 header writer] the language byte from the name compares 0x440A62..0x440B1B, the 0x500-byte banner copied from the table 0xA0B7FC into a zeroed buffer, the 0x100-byte block holding the eight words at 0xAD3F24, htonl of 0x9AA9FC (0x01221985), the online flag (argument != 0; 0 for an offline save)
	// [BIN:TPI-EXE:0x7F9170 BILZ writer] deflateInit2(-1, 8, 15, 9, 0) and one deflate(Z_FINISH) into dst + 0x1C with avail_out = capacity - 0x1C (fails unless Z_STREAM_END); header 'BILZ', source length, compressed length + 0x1C, 15, 9, 0, 0
	public static byte[] WriteThemeParkInc( SaveContainerFields fields, ReadOnlySpan<byte> payload )
	{
		ArgumentNullException.ThrowIfNull( fields );
		var version = fields.ThemeParkIncVersion ?? throw new ArgumentException( "Theme Park Inc container fields carry the version block.", nameof( fields ) );
		// the version block follows only the magic 500 the writer stores (the reader looks for it after no other magic)
		if ( fields.Magic != SaveContainerFields.WriterMagic )
			throw new ArgumentException( $"A Theme Park Inc container carries the writer's magic {SaveContainerFields.WriterMagic}.", nameof( fields ) );
		Validate( fields, payload );
		var versionBlock = VersionBlockBytes( version );
		var compressed = ClassicZlibDeflater.Compress( payload );
		if ( payload.Length <= ChunkHeaderBytes || compressed.Length > payload.Length - ChunkHeaderBytes )
			throw new ArgumentException( $"The compressed payload ({compressed.Length} bytes and the {ChunkHeaderBytes}-byte chunk header) does not fit the {payload.Length}-byte buffer of the original's compressor; its save fails there.", nameof( payload ) );
		return WriteContainer( fields, versionBlock, payload, compressed );
	}

	private static byte[] VersionBlockBytes( ThemeParkIncVersionBlock version )
	{
		if ( version.Text == null )
			return new byte[] { 0 };
		var text = version.Text;
		if ( text.Length == 0 || text.Length > ThemeParkIncVersionBlock.MaximumCharacters )
			throw new ArgumentException( $"The Theme Park Inc version line holds 1 to {ThemeParkIncVersionBlock.MaximumCharacters} characters (the writer's fgets buffer is 0x80 bytes).", nameof( version ) );
		foreach ( var character in text )
			if ( character is not (>= ' ' and <= '~' or '\r' or '\n') )
				throw new ArgumentException( "The Theme Park Inc version line is printable ASCII with an optional line end.", nameof( version ) );
		var bytes = new byte[1 + 4 + text.Length + 1];
		bytes[0] = 1;
		BinaryPrimitives.WriteUInt32LittleEndian( bytes.AsSpan( 1 ), (uint)(text.Length + 1) );
		for ( var index = 0; index < text.Length; index++ )
			bytes[5 + index] = (byte)text[index];
		return bytes;
	}

	private static void Validate( SaveContainerFields fields, ReadOnlySpan<byte> payload )
	{
		ArgumentNullException.ThrowIfNull( fields.Banner );
		ArgumentNullException.ThrowIfNull( fields.RequiredContent );
		if ( fields.Language > 6 )
			throw new ArgumentOutOfRangeException( nameof( fields ), "The language byte is 0 to 6." );
		if ( fields.Banner.Length >= SaveContainerFields.BannerCharacters )
			throw new ArgumentException( $"The banner holds at most {SaveContainerFields.BannerCharacters - 1} characters.", nameof( fields ) );
		if ( fields.RequiredContent.Length != SaveContainerFields.RequiredContentBytes )
			throw new ArgumentException( $"The required-content bitmap is {SaveContainerFields.RequiredContentBytes} bytes.", nameof( fields ) );
		if ( payload.Length > SaveReader.MaximumDecodedBytes )
			throw new ArgumentException( "The payload exceeds the reader's decoded limit.", nameof( payload ) );
	}

	private static byte[] WriteContainer( SaveContainerFields fields, ReadOnlySpan<byte> versionBlock, ReadOnlySpan<byte> payload, byte[] compressed )
	{
		var result = new byte[4 + versionBlock.Length + 1 + BannerBytes + HeaderBytes + 4 + 4 + ChunkHeaderBytes + compressed.Length];
		var span = result.AsSpan();
		BinaryPrimitives.WriteUInt32LittleEndian( span, fields.Magic );
		versionBlock.CopyTo( span[4..] );
		var language = 4 + versionBlock.Length;
		span[language] = fields.Language;
		for ( var index = 0; index < fields.Banner.Length; index++ )
			BinaryPrimitives.WriteUInt16LittleEndian( span[(language + 1 + index * 2)..], fields.Banner[index] );
		fields.RequiredContent.CopyTo( span[(language + 1 + BannerBytes)..] );
		var cursor = language + 1 + BannerBytes + HeaderBytes;
		BinaryPrimitives.WriteUInt32BigEndian( span[cursor..], Stamp );
		// the online flag word (0: offline)
		cursor += 8;
		"BILZ"u8.CopyTo( span[cursor..] );
		BinaryPrimitives.WriteUInt32LittleEndian( span[(cursor + 4)..], (uint)payload.Length );
		BinaryPrimitives.WriteUInt32LittleEndian( span[(cursor + 8)..], (uint)(ChunkHeaderBytes + compressed.Length) );
		BinaryPrimitives.WriteUInt32LittleEndian( span[(cursor + 12)..], 15 );
		BinaryPrimitives.WriteUInt32LittleEndian( span[(cursor + 16)..], 9 );
		compressed.CopyTo( span[(cursor + ChunkHeaderBytes)..] );
		return result;
	}

	/// <summary>Writes a container to <paramref name="path"/> (<see cref="WriteThemeParkInc"/> for fields with a version block); refuses to replace an existing file.</summary>
	public static void WriteFile( string path, SaveContainerFields fields, ReadOnlySpan<byte> payload )
	{
		ArgumentNullException.ThrowIfNull( fields );
		var bytes = fields.ThemeParkIncVersion != null ? WriteThemeParkInc( fields, payload ) : Write( fields, payload );
		using var stream = new FileStream( path, FileMode.CreateNew, FileAccess.Write );
		stream.Write( bytes );
	}
}
