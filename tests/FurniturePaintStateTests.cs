// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using SprayerMkII;
using Xunit;

namespace SprayerMkII.Tests;

/// <summary>
/// Unit tests for <see cref="FurniturePaintState"/> resolution, dual-can construction,
/// sanitisation, and compact CSV serialisation.
/// </summary>
public sealed class FurniturePaintStateTests {
	[Fact]
	public void Default_InheritsPrimaryFromVanillaAndLeavesSecondaryUnpainted() {
		FurniturePaintState state = FurniturePaintState.Default;

		Assert.True(state.IsDefault);
		Assert.False(state.HasCustomSecondary);
		state.Resolve(vanillaColor: 4, out int primary, out int secondary);
		Assert.Equal((4, FurniturePaintState.Unpainted), (primary, secondary));
	}

	[Fact]
	public void FromDualPaint_SetsBothChannelsAndRejectsMissingSecondary() {
		FurniturePaintState painted = FurniturePaintState.FromDualPaint(primarySwatch: 4, secondarySwatch: 1);

		Assert.False(painted.IsDefault);
		Assert.True(painted.HasCustomSecondary);
		painted.Resolve(vanillaColor: 9, out int primary, out int secondary);
		Assert.Equal((4, 1), (primary, secondary));

		FurniturePaintState singleOnly = FurniturePaintState.FromDualPaint(primarySwatch: 4, secondarySwatch: -1);
		Assert.True(singleOnly.IsDefault);
	}

	[Fact]
	public void EncodeAndTryDecode_RoundTripsValidState() {
		var original = new FurniturePaintState {
			PrimaryColor = 4,
			SecondaryColor = 11
		};

		string encoded = original.Encode();
		Assert.Equal("4,11", encoded);
		Assert.True(FurniturePaintState.TryDecode(encoded, out FurniturePaintState decoded));
		Assert.Equal(original, decoded);
		Assert.True(original == decoded);
		Assert.False(original != decoded);
		Assert.Equal(original.GetHashCode(), decoded.GetHashCode());
	}

	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("   ")]
	[InlineData("4")]
	[InlineData("4,5,6")]
	[InlineData("4,abc")]
	[InlineData("-3,0")]
	[InlineData("0,65")]
	public void TryDecode_RejectsMalformedOrOutOfRangeStrings(string raw) {
		Assert.False(FurniturePaintState.TryDecode(raw, out FurniturePaintState decoded));
		Assert.Equal(FurniturePaintState.Default, decoded);
	}

	[Fact]
	public void Sanitise_ClampsInvalidChannelsToFollowVanilla() {
		var dirty = new FurniturePaintState {
			PrimaryColor = -99,
			SecondaryColor = 999
		};

		FurniturePaintState clean = dirty.Sanitise();
		Assert.Equal(FurniturePaintState.FollowVanilla, clean.PrimaryColor);
		Assert.Equal(FurniturePaintState.FollowVanilla, clean.SecondaryColor);
	}
}
