using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace OpenTPW.Tests;

/// <summary>
/// Theme Park Inc's zone switch (docs/THEME-PARK-INC.md, "Zone switching"): the request <c>0x6A26B0</c> and state <c>0xB8C040</c>, the frame tail <c>0x6A4FD0</c>, the leave's save conditions
/// <c>0x6A47B0</c> and screen 9's decision <c>0x6A3150</c>, without game data.
/// </summary>
[TestClass]
public class ThemeParkIncZoneSwitchTests
{
	[TestMethod]
	public void ARequestSetsTheTargetAndStateFourUnlessTheZoneIsAlreadyViewedWithoutForce()
	{
		var zones = new ThemeParkIncZoneSwitch();
		Assert.IsFalse( zones.Request( 1, force: false, viewedZone: 1 ), "the viewed zone without force returns at once" );
		Assert.AreEqual( (0, 0, false), (zones.State, zones.Target, zones.LoadingBoxOpen) );
		Assert.IsTrue( zones.Request( 2, force: false, viewedZone: 1 ) );
		Assert.AreEqual( (4, 2, true), (zones.State, zones.Target, zones.LoadingBoxOpen), "0xB8BA64 = zone, 0xB8C040 = 4, the loading box" );
		Assert.AreEqual( 2, zones.ChangeZone() );
		zones.Built();
		Assert.AreEqual( (0, false), (zones.State, zones.LoadingBoxOpen), "screen 9 stores 0 and closes the box" );
		Assert.IsTrue( zones.Request( 1, force: true, viewedZone: 1 ), "force changes to the viewed zone too (Enter Game, Load A Game)" );
		Assert.AreEqual( (4, 1), (zones.State, zones.Target) );
		zones.SetState( 0 );
		Assert.IsFalse( zones.LoadingBoxOpen );
		Assert.ThrowsException<InvalidOperationException>( () => zones.ChangeZone(), "only state 4 changes the zone" );
		zones.SetState( 3 );
		Assert.IsTrue( zones.LoadingBoxOpen, "0x6A2620 with a state other than 0 shows the box" );
	}

	[TestMethod]
	public void TheFrameTailLeavesTheParkInStatesThreeToFive()
	{
		for ( var state = -1; state <= 7; state++ )
			Assert.AreEqual( state is 3 or 4 or 5, ThemeParkIncZoneSwitch.LeavesPark( state ), $"state {state}" );
	}

	[TestMethod]
	public void TheLeaveSavesOutsideOnlineAndEditorModesUnlessLostOrTheLobbyOneShotIsSet()
	{
		Assert.IsTrue( ThemeParkIncZoneSwitch.SavesOnLeave( 0, lost: false, lobbyOneShot: false ) );
		Assert.IsTrue( ThemeParkIncZoneSwitch.SavesOnLeave( 2, lost: false, lobbyOneShot: false ), "only modes 1 and 3 skip the save" );
		Assert.IsFalse( ThemeParkIncZoneSwitch.SavesOnLeave( 1, lost: false, lobbyOneShot: false ), "online" );
		Assert.IsFalse( ThemeParkIncZoneSwitch.SavesOnLeave( 3, lost: false, lobbyOneShot: false ), "the coaster editor" );
		Assert.IsFalse( ThemeParkIncZoneSwitch.SavesOnLeave( 0, lost: true, lobbyOneShot: false ), "a lost park (world state 4)" );
		Assert.IsFalse( ThemeParkIncZoneSwitch.SavesOnLeave( 0, lost: false, lobbyOneShot: true ), "a load replacing the park" );
	}

	private readonly record struct Run( ThemeParkIncZoneBuild Build, string Calls );

	private static Run Decide( int mode, int zone, bool newCareer, bool fileLoads, bool prebuiltLoads = true )
	{
		var calls = new List<string>();
		var build = ThemeParkIncZoneSwitch.Decide( mode, zone, newCareer,
			loadParkFile: () => { calls.Add( "file" ); return fileLoads; },
			loadPrebuilt: () => { calls.Add( "prebuilt" ); return prebuiltLoads; },
			clearNewCareer: () => calls.Add( "clear" ) );
		return new Run( build, string.Join( " ", calls ) );
	}

	[TestMethod]
	public void TheDecisionTableFollowsScreenNinesOrder()
	{
		foreach ( var mode in new[] { 0, 1, 2, 3 } )
		foreach ( var zone in new[] { 0, 1, 2 } )
		foreach ( var newCareer in new[] { false, true } )
		foreach ( var fileLoads in new[] { false, true } )
		{
			var (build, calls) = Decide( mode, zone, newCareer, fileLoads );
			var label = $"mode {mode}, zone {zone}, new career {newCareer}, file {fileLoads}";
			var tryFile = mode is not (1 or 3);
			var clear = mode != 1 && newCareer;
			var prebuilt = clear && zone == 1 && mode != 3;
			var expected = string.Join( " ", new[] { tryFile ? "file" : null, clear ? "clear" : null, prebuilt ? "prebuilt" : null }.Where( call => call != null ) );
			Assert.AreEqual( expected, calls, $"{label}: a (0x746660), then b's clear (0x74FBE0) and prebuilt (0x7468B0)" );
			Assert.AreEqual( (tryFile, tryFile && fileLoads, mode == 1, clear, prebuilt, prebuilt, clear && mode == 2), (build.ParkFileTried, build.ParkFileLoaded, build.OnlineParkLoad,
				build.NewCareerCleared, build.PrebuiltTried, build.PrebuiltLoaded, build.Mode2Broadcasts), label );
			var fresh = !(tryFile && fileLoads) && !prebuilt;
			Assert.AreEqual( fresh, build.Fresh, $"{label}: the fresh flag at 0x6A3E36" );
			var source = prebuilt ? ThemeParkIncZoneSource.Prebuilt : tryFile && fileLoads ? ThemeParkIncZoneSource.ParkFile : ThemeParkIncZoneSource.Fresh;
			Assert.AreEqual( source, build.Source, label );
		}
	}

	[TestMethod]
	public void APrebuiltThatDoesNotLoadLeavesTheFileOrTheFreshBuild()
	{
		Assert.AreEqual( ThemeParkIncZoneSource.Fresh, Decide( 0, 1, newCareer: true, fileLoads: false, prebuiltLoads: false ).Build.Source );
		var run = Decide( 0, 1, newCareer: true, fileLoads: true, prebuiltLoads: false );
		Assert.AreEqual( (ThemeParkIncZoneSource.ParkFile, false), (run.Build.Source, run.Build.Fresh), "the park file's load already cleared the flag" );
	}

	[TestMethod]
	public void ANewCareersFirstBuildOutsideScienceClearsTheFlagWithoutThePrebuilt()
	{
		var career = new ThemeParkIncCareer( new TestCareerFiles().With( "/missions/Miss00.sam", "Info.Number 0\n" ), TestCareerFiles.ShippedFiringLines );
		Assert.IsTrue( career.NewCareer, "the reset sets the new-career flag" );
		var prebuiltTried = false;
		var build = ThemeParkIncZoneSwitch.Decide( ThemeParkIncZoneSwitch.ModeNormal, 2, career.NewCareer, () => false, () => prebuiltTried = true, career.ClearNewCareer );
		Assert.IsFalse( career.NewCareer, "0x74FBE0 clears +0x50 whatever the zone" );
		Assert.AreEqual( (false, ThemeParkIncZoneSource.Fresh), (prebuiltTried, build.Source), "Water has no prebuilt: the fresh build" );
		// the career's later Science entry has no prebuilt: the flag is spent
		build = ThemeParkIncZoneSwitch.Decide( ThemeParkIncZoneSwitch.ModeNormal, 1, career.NewCareer, () => false, () => prebuiltTried = true, career.ClearNewCareer );
		Assert.AreEqual( (false, false, ThemeParkIncZoneSource.Fresh), (prebuiltTried, build.NewCareerCleared, build.Source) );
	}

	[TestMethod]
	public void TheZoneFilesLieInThePlayersZoneFolders()
	{
		var player = System.IO.Path.Combine( "root", "users", "1New Player" );
		Assert.AreEqual( System.IO.Path.Combine( player, "water", "autosave.json" ), ThemeParkIncZoneSlots.PathIn( player, "water" ) );
		Assert.ThrowsException<ArgumentException>( () => ThemeParkIncZoneSlots.PathIn( player, "wIntro" ), "the lobby is never saved" );
		Assert.IsTrue( ThemeParkIncZoneSlots.WritesZone( "science" ) );
		Assert.IsFalse( ThemeParkIncZoneSlots.WritesZone( "water" ) || ThemeParkIncZoneSlots.WritesZone( "arabian" ), "Water and Arabian files wait for their fresh build (P3)" );
	}
}
