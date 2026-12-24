// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using SprayerMkII.Doors;
using Xunit;

namespace SprayerMkII.Tests;

/// <summary>
/// Unit tests for <see cref="DoorPaintState"/> inheritance resolution, snapshotting, and serialisation.
/// </summary>
public sealed class DoorPaintStateTests {
	[Fact]
	public void Default_HasAllChannelsFollowingVanilla() {
		DoorPaintState state = DoorPaintState.Default;

		Assert.True(state.IsDefault);
		state.Resolve(vanillaColor: 4, out int fw, out int fd, out int bw, out int bd);
		Assert.Equal((4, 4, 4, 4), (fw, fd, bw, bd));
	}

	[Fact]
	public void Resolve_InheritsDownstreamFromFrontWallAndBackWall() {
		var state = new DoorPaintState {
			FrontWallColor = 2,
			FrontDoorColor = DoorPaintState.FollowVanilla,
			BackWallColor = 5,
			BackDoorColor = DoorPaintState.FollowVanilla
		};

		state.Resolve(vanillaColor: 9, out int fw, out int fd, out int bw, out int bd);
		Assert.Equal((2, 2, 5, 5), (fw, fd, bw, bd));
	}

	[Fact]
	public void WithSidePainted_SnapshotsOppositeSideFromVanilla() {
		DoorPaintState paintedFront = DoorPaintState.Default.WithSidePainted(
			isBack: false,
			wallSwatch: 4,
			doorSwatch: 0,
			vanillaColor: DoorPaintState.Unpainted
		);

		Assert.False(paintedFront.IsDefault);
		Assert.Equal(4, paintedFront.FrontWallColor);
		Assert.Equal(0, paintedFront.FrontDoorColor);
		Assert.Equal(DoorPaintState.Unpainted, paintedFront.BackWallColor);
		Assert.Equal(DoorPaintState.Unpainted, paintedFront.BackDoorColor);

		DoorPaintState paintedBoth = paintedFront.WithSidePainted(
			isBack: true,
			wallSwatch: 2,
			doorSwatch: 6,
			vanillaColor: 9
		);

		Assert.Equal((4, 0, 2, 6), (
			paintedBoth.FrontWallColor,
			paintedBoth.FrontDoorColor,
			paintedBoth.BackWallColor,
			paintedBoth.BackDoorColor
		));
	}

	[Fact]
	public void EncodeAndTryDecode_RoundTripsValidState() {
		var original = new DoorPaintState {
			FrontWallColor = 4,
			FrontDoorColor = DoorPaintState.Unpainted,
			BackWallColor = 11,
			BackDoorColor = DoorPaintState.FollowVanilla
		};

		string encoded = original.Encode();
		Assert.Equal("4,-1,11,-2", encoded);
		Assert.True(DoorPaintState.TryDecode(encoded, out DoorPaintState decoded));
		Assert.Equal(original, decoded);
		Assert.True(original == decoded);
		Assert.False(original != decoded);
		Assert.Equal(original.GetHashCode(), decoded.GetHashCode());
	}

	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("   ")]
	[InlineData("1,2,3")]
	[InlineData("1,2,3,4,5")]
	[InlineData("1,2,abc,4")]
	[InlineData("-3,0,0,0")]
	[InlineData("0,65,0,0")]
	public void TryDecode_RejectsMalformedOrOutOfRangeStrings(string raw) {
		Assert.False(DoorPaintState.TryDecode(raw, out DoorPaintState decoded));
		Assert.Equal(DoorPaintState.Default, decoded);
	}

	[Fact]
	public void Sanitise_ClampsInvalidChannelsToFollowVanilla() {
		var dirty = new DoorPaintState {
			FrontWallColor = -99,
			FrontDoorColor = 4,
			BackWallColor = 999,
			BackDoorColor = DoorPaintState.Unpainted
		};

		DoorPaintState clean = dirty.Sanitise();
		Assert.Equal(DoorPaintState.FollowVanilla, clean.FrontWallColor);
		Assert.Equal(4, clean.FrontDoorColor);
		Assert.Equal(DoorPaintState.FollowVanilla, clean.BackWallColor);
		Assert.Equal(DoorPaintState.Unpainted, clean.BackDoorColor);
	}

	[Fact]
	public void WithSidePainted_MatchingVanillaOnBothSidesRemainsNonDefaultSoDoorLeavesStayPainted() {
		DoorPaintState frontPainted = DoorPaintState.Default.WithSidePainted(
			isBack: false,
			wallSwatch: 4,
			doorSwatch: 4,
			vanillaColor: 4
		);
		DoorPaintState bothPainted = frontPainted.WithSidePainted(
			isBack: true,
			wallSwatch: 4,
			doorSwatch: 4,
			vanillaColor: 4
		);

		Assert.False(bothPainted.IsDefault);
		bothPainted.Resolve(vanillaColor: 4, out int fw, out int fd, out int bw, out int bd);
		Assert.Equal((4, 4, 4, 4), (fw, fd, bw, bd));
	}
}
