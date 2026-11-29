using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace OpenTPW.Tests;

/// <summary>
/// <c>OPENTPW_TPI_PATH</c>: the Theme Park Inc zone files in the game flow (docs/PARK-SAVES.md, "Theme Park Inc zone files"): where the leave writes them, which world screen 9's decision
/// builds from them and the player file, and the zone Load A Game goes to. The game files are the retail data; the save folder is a temporary one.
/// </summary>
[TestClass]
public class ThemeParkIncZoneFileTests
{
	private BaseFileSystem? previousFiles, previousSaves;
	private Logger? previousLog;
	private string root = "";

	[TestInitialize]
	public void Initialize()
	{
		var shipped = Environment.GetEnvironmentVariable( "OPENTPW_TPI_PATH" );
		if ( string.IsNullOrWhiteSpace( shipped ) || !Directory.Exists( shipped ) )
			Assert.Inconclusive( "Set OPENTPW_TPI_PATH to a Theme Park Inc installation or its Data folder." );
		var data = Directory.EnumerateDirectories( shipped! ).FirstOrDefault( entry => Path.GetFileName( entry ).Equals( "Data", StringComparison.OrdinalIgnoreCase ) ) ?? shipped!;
		(previousFiles, previousSaves, previousLog) = (FileSystem, SaveFileSystem, Log);
		root = Directory.CreateTempSubdirectory( "opentpw-tpi-zones-" ).FullName;
		FileSystem = new BaseFileSystem( data );
		SaveFileSystem = new BaseFileSystem( root );
		Log = new Logger();
	}

	[TestCleanup]
	public void Cleanup()
	{
		if ( root.Length == 0 )
			return;
		(FileSystem, SaveFileSystem, Log) = (previousFiles!, previousSaves!, previousLog!);
		Directory.Delete( root, recursive: true );
	}

	private static ParkEconomy Zone( string zone ) => new( BalanceSettings.LoadThemeParkInc( zone ), new EconomyObjectCatalog( Array.Empty<EconomyObjectInfo>() ), ParkGameMode.FullSimulation, 7,
		EconomyRules.ThemeParkIncMoney );

	private static GameFlow Flow()
	{
		var flow = (GameFlow)RuntimeHelpers.GetUninitializedObject( typeof( GameFlow ) );
		flow.IncNewSession = () => ThemeParkIncSession.New( ParkEconomy.GameCareerFiles.Instance.Read, "Theme Park Inc." );
		return flow;
	}

	/// <summary>Screen 9's decision for <paramref name="zone"/> as the game flow runs it: the zone's file loads when there is one to read.</summary>
	private static ThemeParkIncZoneBuild Decide( string zone, ThemeParkIncCareer career ) =>
		ThemeParkIncZoneSwitch.Decide( ThemeParkIncZoneSwitch.ModeNormal, GameFlow.ThemeParkIncZoneIndex( zone ), career.NewCareer, () => GameFlow.ThemeParkIncZoneReadPath( zone ) != null,
			OriginalPark.HasThemeParkIncPrebuilt, career.ClearNewCareer );

	[TestMethod]
	public void TheZoneFilesLieBesideThePlayerFile()
	{
		var player = Path.GetDirectoryName( GameFlow.ThemeParkIncPlayerFilePath() )!;
		Assert.AreEqual( Path.Combine( root, "opentpw-tpi", "users", "1New Player" ), player );
		Assert.AreEqual( Path.Combine( player, "science", "autosave.json" ), GameFlow.ThemeParkIncZonePath( "science" ) );
		Assert.AreEqual( GameFlow.ThemeParkIncZonePath( "science" ), GameFlow.IncScienceSavePath(), "the pause menu's Science save writes the zone file" );
		Assert.IsNull( GameFlow.ThemeParkIncZoneReadPath( "science" ) );
		var legacy = Path.Combine( root, "opentpw-tpi-science-world.json" );
		File.WriteAllText( legacy, "{}" );
		Assert.AreEqual( legacy, GameFlow.ThemeParkIncZoneReadPath( "science" ), "the Science slot from before the zone files is read as the Science zone's" );
		Assert.IsNull( GameFlow.ThemeParkIncZoneReadPath( "water" ), "only Science had a slot" );
		Directory.CreateDirectory( Path.GetDirectoryName( GameFlow.ThemeParkIncZonePath( "science" ) )! );
		File.WriteAllText( GameFlow.ThemeParkIncZonePath( "science" ), "{}" );
		Assert.AreEqual( GameFlow.ThemeParkIncZonePath( "science" ), GameFlow.ThemeParkIncZoneReadPath( "science" ), "the zone file wins over the old slot" );
	}

	[TestMethod]
	public void TheLeaveWritesThePlayerFileBeforeTheZoneFileAndNothingWhenLostOrReplaced()
	{
		var flow = Flow();
		var economy = Zone( "science" );
		var order = new List<string>();
		void SaveZone()
		{
			// SaveThemeParkIncZone's order: the player file, then the zone file
			flow.WriteThemeParkIncPlayerFile( economy, "science" );
			order.Add( File.Exists( GameFlow.ThemeParkIncPlayerFilePath() ) ? "player file" : "no player file" );
			Directory.CreateDirectory( Path.GetDirectoryName( GameFlow.ThemeParkIncZonePath( "science" ) )! );
			File.WriteAllText( GameFlow.ThemeParkIncZonePath( "science" ), "{}" );
			order.Add( "zone file" );
		}
		flow.SaveThemeParkIncOnLeave( economy, "science", SaveZone );
		CollectionAssert.AreEqual( new[] { "player file", "zone file" }, order, "the global save first, then the zone's park file (0x745720)" );
		foreach ( var path in new[] { GameFlow.ThemeParkIncPlayerFilePath(), GameFlow.ThemeParkIncZonePath( "science" ) } )
			File.Delete( path );
		flow.incReplacingPark = true;
		flow.SaveThemeParkIncOnLeave( economy, "science", () => Assert.Fail( "a load replacing the park (the lobby one-shot) saves nothing" ) );
		flow.incReplacingPark = false;
		economy.LoseThemeParkIncPark( 0 );
		flow.SaveThemeParkIncOnLeave( economy, "science", () => Assert.Fail( "a lost park is not saved" ) );
		flow.SaveThemeParkIncOnLeave( economy, "water", null );
		Assert.IsFalse( File.Exists( GameFlow.ThemeParkIncPlayerFilePath() ) || File.Exists( GameFlow.ThemeParkIncZonePath( "science" ) ), "nothing is written" );
		flow.SaveThemeParkIncOnLeave( Zone( "water" ), "water", null );
		Assert.IsTrue( File.Exists( GameFlow.ThemeParkIncPlayerFilePath() ), "Water writes the player file alone" );
		Assert.IsFalse( File.Exists( GameFlow.ThemeParkIncZonePath( "water" ) ), "no Water zone file before its fresh build" );
	}

	[TestMethod]
	public void AScienceSaveLeaveAndReEnterLoadsTheZoneFileInsteadOfThePrebuilt()
	{
		var flow = Flow();
		var economy = Zone( "science" );
		var career = economy.TpiCareer!;
		Assert.IsTrue( career.NewCareer );
		var first = Decide( "science", career );
		Assert.AreEqual( (ThemeParkIncZoneSource.Prebuilt, true, false), (first.Source, first.NewCareerCleared, career.NewCareer), "a new career's Science world is the prebuilt park" );
		// the leave: the player file, then the zone file
		flow.SaveThemeParkIncOnLeave( economy, "science", () =>
		{
			flow.WriteThemeParkIncPlayerFile( economy, "science" );
			Directory.CreateDirectory( Path.GetDirectoryName( GameFlow.ThemeParkIncZonePath( "science" ) )! );
			File.WriteAllText( GameFlow.ThemeParkIncZonePath( "science" ), "{}" );
		} );
		Assert.AreEqual( 0, ThemeParkIncGlobalSave.Read( File.ReadAllBytes( GameFlow.ThemeParkIncPlayerFilePath() ) ).NewCareer, "the player file keeps the cleared flag" );
		var returning = flow.LoadThemeParkIncPlayerCareer( "science" )!;
		Assert.IsFalse( returning.NewCareer );
		var again = Decide( "science", returning );
		Assert.AreEqual( (ThemeParkIncZoneSource.ParkFile, false, false), (again.Source, again.NewCareerCleared, again.PrebuiltTried), "the re-entry loads the zone file" );
		File.Delete( GameFlow.ThemeParkIncZonePath( "science" ) );
		Assert.AreEqual( ThemeParkIncZoneSource.Fresh, Decide( "science", returning ).Source, "a spent career without a Science file builds Science fresh" );
	}

	[TestMethod]
	public void LoadAGamePicksThePlayerFilesZone()
	{
		var flow = Flow();
		Assert.IsNull( GameFlow.ThemeParkIncLoadGameZone(), "no player file, nothing to load" );
		Assert.IsFalse( GameFlow.ThemeParkIncLoadGameAvailable() );
		flow.WriteThemeParkIncPlayerFile( Zone( "water" ), "water" );
		Assert.AreEqual( "water", GameFlow.ThemeParkIncLoadGameZone(), "the header's theme is the career's zone (0x74D443)" );
		Assert.IsFalse( GameFlow.ThemeParkIncLoadGameAvailable(), "Water has no file to load" );
		File.WriteAllText( Path.Combine( root, "opentpw-tpi-science-world.json" ), "{}" );
		Assert.IsFalse( GameFlow.ThemeParkIncLoadGameAvailable(), "a Science file does not load a Water career" );
		flow.WriteThemeParkIncPlayerFile( Zone( "science" ), "science" );
		Assert.AreEqual( "science", GameFlow.ThemeParkIncLoadGameZone() );
		Assert.IsTrue( GameFlow.ThemeParkIncLoadGameAvailable(), "the Science career loads the Science slot" );
		var lobby = Zone( "science" );
		flow.WriteThemeParkIncPlayerFile( lobby, "wIntro" );
		Assert.AreEqual( 3, ThemeParkIncGlobalSave.Read( File.ReadAllBytes( GameFlow.ThemeParkIncPlayerFilePath() ) ).Theme );
		Assert.IsNull( GameFlow.ThemeParkIncLoadGameZone(), "a lobby career returns to the lobby, which is not ported" );
		Assert.IsFalse( GameFlow.ThemeParkIncLoadGameAvailable() );
	}

	[TestMethod]
	public void APlayerFileFromBeforeZoneSwitchingWithAScienceFileResumesItInsteadOfThePrebuilt()
	{
		var flow = Flow();
		var old = Zone( "science" );
		Assert.IsTrue( old.TpiCareer!.NewCareer, "OpenTPW never cleared the flag before zone switching" );
		flow.WriteThemeParkIncPlayerFile( old, "science" );
		Assert.AreEqual( 1, ThemeParkIncGlobalSave.Read( File.ReadAllBytes( GameFlow.ThemeParkIncPlayerFilePath() ) ).NewCareer );
		var unmigrated = flow.LoadThemeParkIncPlayerCareer( "science" )!;
		Assert.IsTrue( unmigrated.NewCareer, "without a Science file the career is still a new one" );
		Assert.AreEqual( ThemeParkIncZoneSource.Prebuilt, Decide( "science", unmigrated ).Source );
		foreach ( var science in new[] { Path.Combine( root, "opentpw-tpi-science-world.json" ), GameFlow.ThemeParkIncZonePath( "science" ) } )
		{
			Directory.CreateDirectory( Path.GetDirectoryName( science )! );
			File.WriteAllText( science, "{}" );
			var career = flow.LoadThemeParkIncPlayerCareer( "science" )!;
			Assert.IsFalse( career.NewCareer, $"the old player file's flag is cleared once beside {Path.GetFileName( science )}" );
			var prebuiltTried = false;
			var build = ThemeParkIncZoneSwitch.Decide( ThemeParkIncZoneSwitch.ModeNormal, 1, career.NewCareer, () => GameFlow.ThemeParkIncZoneReadPath( "science" ) != null,
				() => prebuiltTried = true, career.ClearNewCareer );
			Assert.AreEqual( (ThemeParkIncZoneSource.ParkFile, false), (build.Source, prebuiltTried), "Enter Game resumes the Science file and builds no prebuilt park" );
			File.Delete( science );
		}
	}

	[TestMethod]
	public void ARefusedZoneFileIsMovedAsideBeforeTheFreshBuildAndAMissingOneIsNot()
	{
		Assert.IsNull( GameFlow.ReadThemeParkIncZoneFileForBuild( "science", out var none ) );
		Assert.IsNull( none, "a missing file builds fresh without a refusal" );
		var path = GameFlow.ThemeParkIncZonePath( "science" );
		Directory.CreateDirectory( Path.GetDirectoryName( path )! );
		File.WriteAllText( path, "{}" );
		Assert.IsNull( GameFlow.ReadThemeParkIncZoneFileForBuild( "science", out var refusal ), "a file that does not parse twice does not load" );
		Assert.IsNotNull( refusal, "the player is told" );
		Assert.IsFalse( File.Exists( path ), "the refused file is moved, so the fresh build's leave cannot write over it" );
		var kept = Directory.GetFiles( Path.GetDirectoryName( path )!, "autosave.refused-*.json" ).Single();
		Assert.AreEqual( "{}", File.ReadAllText( kept ), "nothing is deleted" );
		StringAssert.Contains( refusal, Path.GetFileName( kept ) );
		Assert.IsNull( GameFlow.ThemeParkIncZoneReadPath( "science" ), "the zone builds fresh" );
		// a second refusal in the same second keeps both files
		var now = DateTimeOffset.UtcNow;
		File.WriteAllText( path, "second" );
		var first = ThemeParkIncZoneSlots.SetAside( path, now );
		File.WriteAllText( path, "third" );
		var second = ThemeParkIncZoneSlots.SetAside( path, now );
		Assert.AreNotEqual( first, second );
		Assert.AreEqual( ("second", "third"), (File.ReadAllText( first ), File.ReadAllText( second )) );
		// the old Science slot is moved aside in its own folder
		var legacy = Path.Combine( root, "opentpw-tpi-science-world.json" );
		File.WriteAllText( legacy, "{}" );
		Assert.IsNull( GameFlow.ReadThemeParkIncZoneFileForBuild( "science", out refusal ) );
		Assert.IsNotNull( refusal );
		Assert.AreEqual( 1, Directory.GetFiles( root, "opentpw-tpi-science-world.refused-*.json" ).Length );
	}

	[TestMethod]
	public void AZoneFileThatCannotBeReadRefusesTheBuildAndIsLeftAlone()
	{
		var path = GameFlow.ThemeParkIncZonePath( "science" );
		Directory.CreateDirectory( Path.GetDirectoryName( path )! );
		File.WriteAllText( path, "{}" );
		// a sharing violation (an antivirus or sync client holding the file): the read fails with an I/O error
		using ( new FileStream( path, FileMode.Open, FileAccess.ReadWrite, FileShare.None ) )
		{
			var refused = Assert.ThrowsException<GameFlow.ThemeParkIncZoneRefusedException>( () => GameFlow.ReadThemeParkIncZoneFileForBuild( "science", out _ ) );
			StringAssert.Contains( refused.Message, "try again" );
		}
		Assert.AreEqual( "{}", File.ReadAllText( path ), "the file is untouched" );
		Assert.AreEqual( 0, Directory.GetFiles( Path.GetDirectoryName( path )!, "*.refused-*" ).Length, "an unreadable file is never moved aside" );
	}

	[TestMethod]
	public void AScienceSaveWithoutAPlayerFileIsAResumedCareer()
	{
		var flow = Flow();
		Assert.IsNull( GameFlow.ThemeParkIncLoadGameZone() );
		var legacy = Path.Combine( root, "opentpw-tpi-science-world.json" );
		File.WriteAllText( legacy, "{}" );
		Assert.IsFalse( File.Exists( GameFlow.ThemeParkIncPlayerFilePath() ), "a save from before the player file" );
		Assert.AreEqual( "science", GameFlow.ThemeParkIncLoadGameZone(), "Load A Game goes to the Science save" );
		Assert.IsTrue( GameFlow.ThemeParkIncLoadGameAvailable() );
		var (career, keepFileCareer) = flow.ThemeParkIncEnterGameCareer( "science" );
		Assert.IsTrue( keepFileCareer, "the Science file's park keeps the career its save holds" );
		Assert.IsFalse( career.NewCareer, "the career is a resumed one" );
		var prebuiltTried = false;
		var build = ThemeParkIncZoneSwitch.Decide( ThemeParkIncZoneSwitch.ModeNormal, 1, career.NewCareer, () => GameFlow.ThemeParkIncZoneReadPath( "science" ) != null,
			() => prebuiltTried = true, career.ClearNewCareer );
		Assert.AreEqual( (ThemeParkIncZoneSource.ParkFile, false), (build.Source, prebuiltTried), "Enter Game takes branch a, never the prebuilt" );
		File.Delete( legacy );
		var (newCareer, keep) = flow.ThemeParkIncEnterGameCareer( "science" );
		Assert.AreEqual( (true, false), (newCareer.NewCareer, keep), "without any file the player is new" );
	}
}
