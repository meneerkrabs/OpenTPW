namespace OpenTPW;

/// <summary>
/// A frame's place in a <see cref="GuestSpriteAtlas"/> plus its hotspot offsets in source pixels and the frame's two pixels-per-unit fields
/// (<see cref="SpriteFrame.PixelsPerUnitX"/>, <see cref="SpriteFrame.PixelsPerUnitY"/>; 128 in every shipped frame).
/// </summary>
public readonly record struct GuestAtlasFrame( int X, int Y, int Width, int Height, int OriginX, int OriginY, ushort PixelsPerUnitX = GuestAtlasFrame.ReferencePixelsPerUnit, ushort PixelsPerUnitY = GuestAtlasFrame.ReferencePixelsPerUnit )
{
	/// <summary>The pixels per unit the world scale <see cref="GuestRenderer.UnitsPerPixel"/> is calibrated for: every shipped frame has it.</summary>
	public const ushort ReferencePixelsPerUnit = 128;

	/// <summary>Horizontal factor on the world size of a pixel: 128 / A (1 when the field is 0, which no shipped frame has; [EXT:zero-pixels-per-unit] the original would divide by it).</summary>
	public float ScaleX => PixelsPerUnitX == 0 ? 1f : ReferencePixelsPerUnit / (float)PixelsPerUnitX;
	/// <summary>Vertical factor on the world size of a pixel: 128 / B (1 when the field is 0).</summary>
	public float ScaleY => PixelsPerUnitY == 0 ? 1f : ReferencePixelsPerUnit / (float)PixelsPerUnitY;

	/// <summary>
	/// The quad's extents in world units across and up the camera plane from the hotspot. [BIN:TPW-EXE:0x005890E0 sprite placement] the original spans
	/// <c>originX / A · scale</c> to <c>(width + originX) / A · scale</c> (Y likewise with B), so a pixel is <paramref name="unitsPerPixel"/> · 128 / A wide
	/// and · 128 / B tall; with A = B = 128 the factors are exactly 1 and the result is the fixed-scale quad bit for bit.
	/// </summary>
	/// <param name="mirror">The frame is drawn mirrored: its horizontal span is reflected about the hotspot.</param>
	/// <param name="unitsPerPixel">World size of a pixel at 128 pixels per unit (times the sprite's own scale where it has one).</param>
	public (float X0, float X1, float Top, float Bottom) Extents( bool mirror, float unitsPerPixel )
	{
		var left = mirror ? -(OriginX + Width) : OriginX;
		var unitX = unitsPerPixel * ScaleX;
		var unitY = unitsPerPixel * ScaleY;
		return (left * unitX, (left + Width) * unitX, -OriginY * unitY, -(OriginY + Height) * unitY);
	}
}

/// <summary>
/// One original kid sprite set (<c>esprites.wad/Generic/Kids/SPR_xx.TPC</c> + <c>.ESP</c>) packed into an
/// RGBA atlas on the CPU. Animation slots used by OpenTPW (identified visually, not traced): 0 standing
/// (1 frame), 1 walking (8 frames), 2 running (8 frames), 14 idle/waiting (2 frames); every slot has 5
/// directions from "away from the camera" (0) through "facing right" (2) to "towards the camera" (4).
/// The other three directions are drawn mirrored.
/// </summary>
public sealed class GuestSpriteAtlas
{
	public const int StandSlot = 0;
	public const int WalkSlot = 1;
	public const int RunSlot = 2;
	public const int WaitSlot = 14;
	/// <summary>The width every shipped set is packed into.</summary>
	public const int AtlasWidth = 1024;
	/// <summary>The height up to which a set stays in a narrower atlas; a taller one doubles the width (to <see cref="MaximumWidth"/>) first. 2048 is also the size WebGL2 guarantees.</summary>
	public const int MaximumHeight = 2048;
	/// <summary>The widest and tallest atlas: a set that does not fit 4096 by 4096 is refused (<see cref="InvalidDataException"/>). A frame is at most <see cref="SpriteBankFile.MaximumDimension"/> wide, so the width always grows to fit it.</summary>
	public const int MaximumWidth = 4096;
	/// <summary>Pixels between frames (and the atlas edge): 2, or 4 for frames drawn at more than 128 pixels per unit, whose mip levels would otherwise bleed one frame into the next.</summary>
	private const int Padding = 2;
	private const int HighResolutionPadding = 4;

	public string Name { get; }
	public SpriteAnimationFile Animations { get; }
	public GuestAtlasFrame[] Frames { get; }
	public int Width { get; }
	public int Height { get; }
	private readonly SpriteBankFile bank;
	private readonly object pixelsGate = new();
	private byte[]? pixels;
	/// <summary>
	/// RGBA8, row-major. Decoded from the bank on first use and kept until <see cref="ReleasePixels"/>: a renderer drops it after the GPU upload (the bank keeps one byte per
	/// pixel instead of four), and a texture-pack reload decodes it again.
	/// </summary>
	public byte[] Pixels
	{
		get
		{
			lock ( pixelsGate )
			{
				if ( pixels == null )
				{
					var decoded = new byte[Width * Height * 4];
					for ( var index = 0; index < bank.Frames.Count; index++ )
						bank.DecodeRgba( bank.Frames[index], decoded, Width * 4, Frames[index].X, Frames[index].Y );
					pixels = decoded;
				}
				return pixels;
			}
		}
	}
	/// <summary>Key of this atlas in the optional texture pack (docs/TEXTURE-PACKS.md); not a file in the game data.</summary>
	public string PackKey { get; }

	/// <summary>Forgets the decoded <see cref="Pixels"/> (they are decoded again on the next use).</summary>
	public void ReleasePixels()
	{
		lock ( pixelsGate )
			pixels = null;
	}

	/// <param name="packFolder">Folder of the set under <c>esprites/&lt;packRoot&gt;</c> for the texture pack key (<c>kids</c>, <c>kidsheads</c>, <c>costumes</c>, ...).</param>
	/// <param name="packRoot">The <c>esprites</c> folder the set lives in: <c>generic</c>, or a theme for the costumes.</param>
	public GuestSpriteAtlas( string name, SpriteBankFile bank, SpriteAnimationFile animations, string packFolder = "kids", string packRoot = "generic" )
	{
		Name = name;
		Animations = animations;
		this.bank = bank;
		// [EXT:texture-pack] a set with ESP byte 0x10C (it ships an FPC) was drawn from that bank before October 18, 2026; its key names the TPC, so a pack built from the FPC frames is not laid over the TPC's
		PackKey = $"esprites/{packRoot.ToLowerInvariant()}/{packFolder}/{name.ToLowerInvariant()}{(animations.FlagA != 0 ? ".tpc" : "")}.atlas";
		Frames = new GuestAtlasFrame[bank.Frames.Count];
		var padding = bank.Frames.Any( frame => frame.PixelsPerUnitX > GuestAtlasFrame.ReferencePixelsPerUnit || frame.PixelsPerUnitY > GuestAtlasFrame.ReferencePixelsPerUnit ) ? HighResolutionPadding : Padding;
		// Every shipped set fits 1024 pixels across and at most 2048 down; a set drawn at twice the size or more is packed into a wider atlas rather than a very tall one,
		// and a frame wider than the atlas row makes the atlas wider too.
		var width = AtlasWidth;
		var widest = bank.Frames.Count == 0 ? 0 : bank.Frames.Max( frame => frame.Width );
		while ( width < widest + 2 * padding && width < MaximumWidth )
			width *= 2;
		int needed;
		while ( (needed = Pack( bank, Frames, width, padding )) > MaximumHeight && width < MaximumWidth )
			width *= 2;
		if ( needed > MaximumWidth || width < widest + 2 * padding )
			throw new InvalidDataException( $"Sprite set {name} does not fit a {MaximumWidth} x {MaximumWidth} atlas ({widest} px wide frames, {needed} rows at {width} across)." );
		Width = width;
		Height = 1;
		while ( Height < needed )
			Height *= 2;
	}

	/// <summary>Places the frames in rows of <paramref name="width"/> pixels and returns the height the rows need; fills <paramref name="frames"/>.</summary>
	private static int Pack( SpriteBankFile bank, GuestAtlasFrame[] frames, int width, int padding )
	{
		var x = padding;
		var y = padding;
		var rowHeight = 0;
		for ( var index = 0; index < bank.Frames.Count; index++ )
		{
			var frame = bank.Frames[index];
			if ( x + frame.Width + padding > width )
			{
				x = padding;
				y += rowHeight + padding;
				rowHeight = 0;
			}
			frames[index] = new GuestAtlasFrame( x, y, frame.Width, frame.Height, frame.OriginX, frame.OriginY, frame.PixelsPerUnitX, frame.PixelsPerUnitY );
			x += frame.Width + padding;
			rowHeight = Math.Max( rowHeight, frame.Height );
		}
		return y + rowHeight + padding;
	}

	/// <summary>The animation a slot is drawn with: the slot itself, else the standing slot, else the first slot that has art (the empty animation when the set has none).</summary>
	private SpriteAnimation AnimationFor( int slot )
	{
		var animation = Animations.Animations[slot];
		if ( animation.IsEmpty )
			animation = Animations.Animations[StandSlot];
		// [EXT:pools-activities] a swim set has art for some slots only (the strokes): a slot without art falls back to the first slot that has some
		if ( animation.IsEmpty )
			animation = Animations.Animations.FirstOrDefault( candidate => !candidate.IsEmpty );
		return animation;
	}

	/// <summary>How many directions the art a slot is drawn with stores (5 in every walking set; 0 for a slot without directions).</summary>
	public int DirectionsOf( int slot ) => AnimationFor( slot ).Directions;

	/// <summary>Atlas frame for an animation slot, a sprite direction (0–4) and a step; falls back to slot 0.</summary>
	public int GetFrame( int slot, int direction, int step )
	{
		var animation = AnimationFor( slot );
		if ( animation.IsEmpty )
			return 0;
		var frame = animation.GetFrame( direction, step );
		return Math.Clamp( frame, 0, Frames.Length - 1 );
	}

	/// <summary>[EXT:pools-render] Whether the set has any art for the animation slot (a swim set has it for the strokes, slots 8 to 10, until the swimwear slots are drawn).</summary>
	public bool HasArt( int slot ) => !Animations.Animations[slot].IsEmpty;

	/// <summary>
	/// [EXT:pools-render] The slot a set can draw for a wished slot: the slot itself when it has art, else treading water (10), the breaststroke (9) or the crawl (8), the swim slots every swim set has.
	/// A swimwear slot whose art a set does not have yet is drawn as the swimmer in the water rather than not at all.
	/// </summary>
	public int UsableSlot( int slot )
	{
		if ( HasArt( slot ) )
			return slot;
		foreach ( var fallback in new[] { 10, 9, 8 } )
			if ( HasArt( fallback ) )
				return fallback;
		return slot;
	}

	public int FramesPerDirection( int slot )
	{
		var animation = Animations.Animations[slot];
		return animation.IsEmpty ? 1 : animation.FramesPerDirection;
	}

	/// <summary>
	/// Sprite direction for a heading relative to the camera: angle 0 = walking away from the camera,
	/// +90° = towards screen right. Returns the stored direction (0–4) and whether to mirror it.
	/// </summary>
	public static (int Direction, bool Mirror) SelectDirection( float headingRight, float headingAway )
	{
		var angle = MathF.Atan2( headingRight, headingAway );
		var direction = (int)MathF.Round( MathF.Abs( angle ) / (MathF.PI / 4) );
		return (Math.Clamp( direction, 0, 4 ), angle < 0 && direction is > 0 and < 4);
	}

	/// <summary>
	/// The 45 degree sector of a heading as the original keeps it: the thing's angle is the arc tangent of the last step (<c>0x004FA2A0</c>, 2048 to the turn, 0 when the step runs towards +Y), the draw takes
	/// <c>(angle - 0x380) &amp; 0x7FF &gt;&gt; 8</c> (<c>0x004FA030</c>), so sector 0 runs 22.5 degrees either side of +Y and the sectors turn towards +X. The heading is in map coordinates.
	/// </summary>
	// [BIN:TPW-EXE:0x004FA2A0 heading] FUN_006e7074(oldX - newX, newY - oldY) is 180 degrees plus the angle of the step measured from +Y towards +X; [BIN:TPW-EXE:0x004FA030 sector] minus 0x380 (157.5 degrees) and the shift by 8 leave floor((angle + 22.5 degrees) / 45 degrees)
	public static int HeadingSector( float headingX, float headingY ) =>
		(int)MathF.Floor( (MathF.Atan2( headingX, headingY ) + MathF.PI / 8) / (MathF.PI / 4) ) & 7;

	/// <summary>
	/// The camera's yaw as the sprite pass reads it, in radians from +Y towards +X: the park camera's own yaw wrapped to 0 to 2 pi (<c>0x00540AB0</c>), any other camera (a ride or the walk) the arc tangent of
	/// its forward vector, or of its right vector when it looks steeply up or down (<c>0x0046F1C0</c>). <paramref name="right"/> and <paramref name="forward"/> are in engine space, whose horizontal axes are the map's.
	/// </summary>
	// [BIN:TPW-EXE:0x0046F1C0 camera yaw] atan2(forward x, forward z) while the forward vector's height is within +-0.9 (0x006FEB78, 0x006FEB7C), else atan2(-right z, right x); [BIN:TPW-EXE:0x00540AB0 sprite yaw] the park camera's yaw 0x00790A38 modulo 2 pi (0x00700E68), plus 2 pi when below 0
	public static float CameraYaw( System.Numerics.Vector3 right, System.Numerics.Vector3 forward, bool parkCamera )
	{
		var yaw = MathF.Abs( forward.Z ) > 0.9f ? MathF.Atan2( -right.Y, right.X ) : MathF.Atan2( forward.X, forward.Y );
		if ( !parkCamera )
			return yaw;
		yaw %= 2 * MathF.PI;
		return yaw < 0 ? yaw + 2 * MathF.PI : yaw;
	}

	/// <summary>
	/// How many sectors the camera's yaw turns the sprites: the original takes <c>trunc((yaw + pi / 8) / 2 pi * 8)</c> (<c>0x00542010</c>: the yaw minus the constant <c>0x00700E74</c>, which is -pi / 8; then the factors <c>0x00700E78</c>,
	/// <c>0x00700E7C</c>) and keeps <c>8 - (n &amp; 7)</c>. The park camera's yaw is wrapped to 0 to 2 pi first, so the term is never negative and the truncation is a floor: the sectors are centred on the 45 degree steps of the yaw.
	/// Only another camera's yaw (negative, from the arc tangent) is truncated towards zero, which makes -67.5 to -22.5 degrees sector 0.
	/// </summary>
	// [BIN:TPW-EXE:0x00542010 camera sector] ftol((yaw - (-0.3926991)) * 0.1591549 * 8.0) & 7 subtracted from 8 (FSUB m32 at 0x0054219E, bytes D8 25 74 0E 70 00); the draw adds the heading sector and keeps the low three bits
	public static int CameraSector( float yaw ) => 8 - ((int)((yaw + 0.3926991f) * 0.1591549f * 8f) & 7);

	/// <summary>
	/// The direction and mirroring of a sprite the way the original's sprite pass picks them: the heading sector plus the camera sector, modulo 8, and for a slot with fewer directions than 8 the sectors beyond the
	/// last stored direction are the mirrored ones (8 minus the sector). No pitch or elevation enters: the art of every direction is pre-rendered from the one angle, and a slot without directions shows direction 0.
	/// </summary>
	// [BIN:TPW-EXE:0x00542010 direction] (camera sector + the sprite's heading byte) & 7; when the slot's direction count (ESP byte 3 of the slot) minus 1 is below it, the draw is mirrored (flag 0x10) and the direction is 8 minus it; frame = first frame of the slot + frames per direction x direction + step
	public static (int Direction, bool Mirror) SelectOriginalDirection( float headingX, float headingY, float cameraYaw, int directions ) =>
		SelectOriginalDirection( HeadingSector( headingX, headingY ), cameraYaw, directions );

	/// <summary>The same for a sprite whose heading byte (+0xC0) is set directly, as the staff tools' dangling person's is (4, tp.exe 0x0046C480).</summary>
	public static (int Direction, bool Mirror) SelectOriginalDirection( int headingSector, float cameraYaw, int directions )
	{
		if ( directions <= 0 )
			return (0, false);
		var sector = (CameraSector( cameraYaw ) + headingSector) & 7;
		return sector > directions - 1 ? (8 - sector, true) : (sector, false);
	}

	/// <summary>Loads every kid set under <c>esprites/Generic/Kids</c> (sorted by name), or none when absent.</summary>
	public static List<GuestSpriteAtlas> LoadKids() => LoadSets( "/esprites/Generic/Kids", "kids" );

	/// <summary>
	/// Loads every head set under <c>esprites/Generic/Kidsheads</c>: each <c>SPR_xx.ESP</c> with its <c>SPR_xx.TPC</c> bank
	/// (the heads ship no <c>.FPC</c>), or none when absent. A rider's head is drawn from the set of its kid type.
	/// </summary>
	// [DATA:esprites.wad/Generic/Kidsheads/SPR_xx.ESP+TPC] heads are 8 frames × 7 directions (docs/GUESTS.md); the 5-direction selection of kid sets is reused
	public static List<GuestSpriteAtlas> LoadKidHeads() => LoadSets( "/esprites/Generic/Kidsheads", "kidsheads" );

	/// <summary>Loads TPI's body/head pairs for one generation, in body-bank order. Heads are paired by name, not by WAD entry position.</summary>
	internal static IReadOnlyList<(GuestSpriteAtlas Body, GuestSpriteAtlas Head)> LoadThemeParkIncGeneration( int generation )
	{
		var folder = generation switch
		{
			0 => "Kids",
			1 => "Parents",
			2 => "Grandparents",
			_ => throw new ArgumentOutOfRangeException( nameof( generation ) )
		};
		var bodies = LoadSets( $"/esprites/Generic/{folder}", folder.ToLowerInvariant() );
		var heads = LoadSets( $"/esprites/Generic/{folder}heads", folder.ToLowerInvariant() + "heads" );
		if ( bodies.Count == 0 || heads.Count != bodies.Count )
			throw new InvalidDataException( $"Theme Park Inc's {folder} sprite bodies and heads do not form complete pairs." );
		var headByName = new Dictionary<string, GuestSpriteAtlas>( StringComparer.OrdinalIgnoreCase );
		foreach ( var head in heads )
			if ( !headByName.TryAdd( head.Name, head ) )
				throw new InvalidDataException( $"Theme Park Inc's {folder} has duplicate head bank '{head.Name}'." );
		return bodies.Select( body => headByName.Remove( body.Name, out var head )
			? (body, head)
			: throw new InvalidDataException( $"Theme Park Inc's {folder} has no head bank for '{body.Name}'." ) ).ToArray();
	}

	/// <summary>
	/// Loads the theme's costume sets (<c>esprites/&lt;theme&gt;/Costumes</c>, one per theme), drawn for guests in costume (sprite category 2, tp.exe
	/// <c>0x00541F70</c>), or none when absent. They share the kids' animation layout.
	/// </summary>
	// [DATA:esprites.wad/<theme>/Costumes/SPR_xx.ESP+TPC] Jungle SPR_TI, Fantasy SPR_BK, Hallow SPR_HK (175 frames like the kids), Space SPR_SK (135 frames, its own slot table)
	public static List<GuestSpriteAtlas> LoadCostumes( string theme ) => LoadSets( $"/esprites/{theme}/Costumes", "costumes", theme );

	/// <summary>Loads the theme's costume heads (<c>esprites/&lt;theme&gt;/Costumeheads</c>: Jungle and Space only), or none.</summary>
	// [DATA:esprites.wad/<theme>/Costumeheads/SPR_xx.ESP+TPC] 8 frames × 7 directions like the kid heads; Fantasy and Hallow ship none
	public static List<GuestSpriteAtlas> LoadCostumeHeads( string theme ) => LoadSets( $"/esprites/{theme}/Costumeheads", "costumeheads", theme );

	/// <summary>Loads the balloon set (<c>esprites/Generic/Balloons/SPR_BL</c>, sprite category 10), or none.</summary>
	// [DATA:esprites.wad/Generic/Balloons/SPR_BL.ESP+TPC] 8 frames: four colours (slots 0 red, 1 green, 2 blue, 3 yellow), each the whole balloon then its burst; no directions
	public static List<GuestSpriteAtlas> LoadBalloons() => LoadSets( "/esprites/Generic/Balloons", "balloons" );

	/// <summary>Loads the thought bubbles (<c>esprites/Generic/Thoughts</c>: <c>SPR_TB</c> then <c>SPR_TC</c>, sprite category 9), or none.</summary>
	// [DATA:esprites.wad/Generic/Thoughts/SPR_TB.ESP+TPC,SPR_TC.ESP+TPC] TB: 16 bubbles, slot n is frame n; TC: 10 frames, its slots 0-9 show frames 0, 1, 8, 9, 7, 2, 3, 4, 5, 6 (the staff's bubbles, a thumb up and four arrows)
	public static List<GuestSpriteAtlas> LoadThoughts() => LoadSets( "/esprites/Generic/Thoughts", "thoughts" );

	/// <summary>Loads the litter set (<c>esprites/Generic/Litter/SPR_LI</c>, sprite category 11), or none.</summary>
	// [DATA:esprites.wad/Generic/Litter/SPR_LI.ESP+TPC] 8 frames, no directions: slots 0-4 the ordinary kinds (frames 0-4), slot 5 frame 5 the fallback, slot 6 frame 7 and slot 7 frame 6 (the 34 x 21 puddle) the two special kinds
	public static List<GuestSpriteAtlas> LoadLitter() => LoadSets( "/esprites/Generic/Litter", "litter" );

	/// <summary>Loads the special-effect set (<c>esprites/Generic/SpecialFX/SPR_SF</c>, sprite category 12: the upgrade balloon), or none.</summary>
	// [DATA:esprites.wad/Generic/SpecialFX/SPR_SF.ESP+TPC] one 32 x 39 frame (slot 0) whose hotspot lies 85 pixels below its top edge: a blue balloon with a yellow up arrow
	public static List<GuestSpriteAtlas> LoadSpecialEffects() => LoadSets( "/esprites/Generic/SpecialFX", "specialfx" );

	/// <summary>
	/// Theme Park Inc's sprite banks' gender bytes (the ESP header byte <c>0x10D</c>, <see cref="SpriteAnimationFile.FlagB"/>: nonzero for a female bank), by generation (the Kids, Parents and
	/// Grandparents folders) and for the theme's costumes, in the order <see cref="LoadSets"/> loads the banks. Only the ESP headers are read, so a simulation without loaded sprites (headless) reads
	/// the same answer as one that draws them; a missing folder gives no bank.
	/// </summary>
	// [BIN:TPI-EXE:0x68EA60 bank loader] reads the ESP header's byte 0x10D into the bank object's +0x206, which 0x68E7B0 answers (the mood animation 0x60CDD0, the score's GenderSpecific gate and the
	// mood bands of 0x61356E read it through the guest's sprite words +0x34 and +0x30)
	internal static (bool[][] Generations, bool[] Costumes) ReadThemeParkIncGenders( string theme ) =>
		(new[] { "Kids", "Parents", "Grandparents" }.Select( folder => ReadSetGenders( $"/esprites/Generic/{folder}" ) ).ToArray(), ReadSetGenders( $"/esprites/{theme}/Costumes" ));

	/// <summary>The gender byte of each set <see cref="LoadSets"/> would load from <paramref name="directory"/> (an ESP with its TPC), read from the ESP header alone.</summary>
	internal static bool[] ReadSetGenders( string directory )
	{
		string[] files;
		try
		{
			files = FileSystem.GetFiles( directory ).Select( file => Path.GetFileName( file ) ).ToArray();
		}
		catch ( Exception exception ) when ( exception is IOException or UnauthorizedAccessException or NullReferenceException )
		{
			return [];
		}
		var genders = new List<bool>();
		foreach ( var esp in files.Where( file => file.EndsWith( ".ESP", StringComparison.OrdinalIgnoreCase ) ).OrderBy( file => file, StringComparer.OrdinalIgnoreCase ) )
		{
			SpriteAnimationFile animations;
			using ( var espStream = FileSystem.OpenRead( $"{directory}/{esp}" ) )
				animations = new SpriteAnimationFile( espStream );
			var stem = Path.GetFileNameWithoutExtension( esp );
			if ( files.Any( file => string.Equals( file, stem + animations.BankExtension, StringComparison.OrdinalIgnoreCase ) ) )
				genders.Add( animations.FlagB != 0 );
		}
		return genders.ToArray();
	}

	/// <summary>Each set is drawn from its TPC (<see cref="SpriteAnimationFile.BankExtension"/>), the bank tp.exe opens; a set without one is skipped.</summary>
	internal static List<GuestSpriteAtlas> LoadSets( string directory, string packFolder, string packRoot = "generic" )
	{
		var sets = new List<GuestSpriteAtlas>();
		string[] files;
		try
		{
			files = FileSystem.GetFiles( directory ).Select( file => Path.GetFileName( file ) ).ToArray();
		}
		catch ( Exception exception ) when ( exception is IOException or UnauthorizedAccessException or NullReferenceException )
		{
			return sets;
		}
		foreach ( var esp in files.Where( file => file.EndsWith( ".ESP", StringComparison.OrdinalIgnoreCase ) ).OrderBy( file => file, StringComparer.OrdinalIgnoreCase ) )
		{
			var stem = Path.GetFileNameWithoutExtension( esp );
			SpriteAnimationFile animations;
			using ( var espStream = FileSystem.OpenRead( $"{directory}/{esp}" ) )
				animations = new SpriteAnimationFile( espStream );
			var bank = files.FirstOrDefault( file => string.Equals( file, stem + animations.BankExtension, StringComparison.OrdinalIgnoreCase ) );
			if ( bank == null )
			{
				// a set authored before OpenTPW drew the TPC may ship its FPC alone, which the game never opens
				if ( files.Any( file => string.Equals( file, stem + animations.FullDetailBankExtension, StringComparison.OrdinalIgnoreCase ) ) )
					Log?.Warning( $"The sprite set {stem} in {directory} is skipped: it has a {animations.FullDetailBankExtension} but no {animations.BankExtension}, the bank the game draws." );
				continue;
			}
			using var bankStream = FileSystem.OpenRead( $"{directory}/{bank}" );
			try
			{
				sets.Add( new GuestSpriteAtlas( stem, new SpriteBankFile( bankStream ), animations, packFolder, packRoot ) );
			}
			catch ( InvalidDataException exception ) when ( exception.Message.StartsWith( "Sprite set ", StringComparison.Ordinal ) )
			{
				Log?.Warning( $"The sprite set {stem} in {directory} is skipped: {exception.Message}" );
			}
		}
		return sets;
	}
}
