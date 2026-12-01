// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Xunit;

namespace SprayerMkII.Tests;

public sealed class SprayProtocolLogicTests {
	[Theory]
	[InlineData("PPS", new[] { false, false, true })]
	[InlineData("ps", new[] { false, true })]
	[InlineData("12", new[] { false, true })]
	[InlineData("1p2S", new[] { false, false, true, true })]
	[InlineData("P-S / 1,2", new[] { false, true, false, true })]
	[InlineData("S", new[] { true })]
	[InlineData("P", new[] { false })]
	public void ParseStripePattern_ParsesValidTokensAndIgnoresSeparators(string raw, bool[] expected) {
		var parsed = SprayProtocolLogic.ParseStripePattern(raw);

		Assert.Equal(expected, parsed);
	}

	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("   ")]
	[InlineData("XYZ09!?")]
	public void ParseStripePattern_FallsBackToDefaultWhenNoValidTokens(string raw) {
		var parsed = SprayProtocolLogic.ParseStripePattern(raw);

		Assert.Equal(SprayProtocolLogic.DefaultStripePattern, parsed);
	}

	[Fact]
	public void ParseStripePattern_TruncatesAtMaxLength16() {
		var raw = "PSPSPSPSPSPSPSPSPPPP"; // 20 valid tokens
		var parsed = SprayProtocolLogic.ParseStripePattern(raw);

		Assert.Equal(SprayProtocolLogic.MaxStripePatternLength, parsed.Length);
		for (var i = 0; i < parsed.Length; i++) {
			Assert.Equal(i % 2 == 1, parsed[i]);
		}
	}

	[Fact]
	public void IsSecondaryAtStep_WrapsAroundPattern() {
		var pattern = new[] { false, false, true };

		Assert.False(SprayProtocolLogic.IsSecondaryAtStep(pattern, 0));
		Assert.False(SprayProtocolLogic.IsSecondaryAtStep(pattern, 1));
		Assert.True(SprayProtocolLogic.IsSecondaryAtStep(pattern, 2));
		Assert.False(SprayProtocolLogic.IsSecondaryAtStep(pattern, 3));
		Assert.False(SprayProtocolLogic.IsSecondaryAtStep(pattern, 4));
		Assert.True(SprayProtocolLogic.IsSecondaryAtStep(pattern, 5));
		Assert.True(SprayProtocolLogic.IsSecondaryAtStep(pattern, 8));
	}

	[Fact]
	public void IsSecondaryAtStep_HandlesNullEmptyAndNegativeIndices() {
		Assert.True(SprayProtocolLogic.IsSecondaryAtStep(null, 2));
		Assert.False(SprayProtocolLogic.IsSecondaryAtStep(System.Array.Empty<bool>(), 0));
		Assert.True(SprayProtocolLogic.IsSecondaryAtStep(new[] { false, true }, -1));
		Assert.False(SprayProtocolLogic.IsSecondaryAtStep(new[] { false, true }, -2));
	}

	[Theory]
	[InlineData(false, new[] { false, false, true }, (byte)0x01, (byte)3, (ushort)0b100)]
	[InlineData(true, new[] { false, false, true }, (byte)0x03, (byte)3, (ushort)0b100)]
	[InlineData(false, new[] { true, false, true, true }, (byte)0x01, (byte)4, (ushort)0b1101)]
	[InlineData(true, new[] { true }, (byte)0x03, (byte)1, (ushort)0b1)]
	public void PackAndUnpackSprayOptions_RoundTripsExactWireFormat(
		bool singleSegment,
		bool[] pattern,
		byte expectedFlags,
		byte expectedLength,
		ushort expectedBitmask
	) {
		SprayProtocolLogic.PackSprayOptions(singleSegment, pattern, out var flags, out var length, out var bitmask);

		Assert.Equal(expectedFlags, flags);
		Assert.Equal(expectedLength, length);
		Assert.Equal(expectedBitmask, bitmask);

		var ok = SprayProtocolLogic.TryUnpackSprayOptions(
			flags,
			length,
			bitmask,
			out var unpackedSingle,
			out var unpackedPattern
		);

		Assert.True(ok);
		Assert.Equal(singleSegment, unpackedSingle);
		Assert.Equal(pattern, unpackedPattern);
	}

	[Fact]
	public void PackAndUnpackSprayOptions_SupportsMax16StepPatternIncludingBit15() {
		var pattern = new bool[16];
		pattern[0] = true;
		pattern[7] = true;
		pattern[15] = true;

		SprayProtocolLogic.PackSprayOptions(true, pattern, out var flags, out var length, out var bitmask);

		Assert.Equal((byte)(SprayProtocolLogic.FlagHasSprayOptions | SprayProtocolLogic.FlagSingleSegment), flags);
		Assert.Equal((byte)16, length);
		Assert.Equal((ushort)((1 << 0) | (1 << 7) | (1 << 15)), bitmask);

		var ok = SprayProtocolLogic.TryUnpackSprayOptions(flags, length, bitmask, out var single, out var unpacked);

		Assert.True(ok);
		Assert.True(single);
		Assert.Equal(pattern, unpacked);
	}

	[Fact]
	public void PackSprayOptions_ClampsOverlongPatternAndFallsBackOnEmpty() {
		var overlong = new bool[24];
		overlong[15] = true;
		overlong[16] = true;

		SprayProtocolLogic.PackSprayOptions(false, overlong, out _, out var overlongLen, out var overlongBits);
		Assert.Equal((byte)16, overlongLen);
		Assert.Equal((ushort)(1 << 15), overlongBits);

		SprayProtocolLogic.PackSprayOptions(false, System.Array.Empty<bool>(), out _, out var emptyLen, out var emptyBits);
		Assert.Equal((byte)SprayProtocolLogic.DefaultStripePattern.Length, emptyLen);
		Assert.Equal((ushort)0b100, emptyBits);
	}

	[Fact]
	public void TryUnpackSprayOptions_ReturnsFalseWhenHasSprayOptionsFlagIsUnset() {
		Assert.False(SprayProtocolLogic.HasSprayOptions(0));
		Assert.False(SprayProtocolLogic.HasSprayOptions(SprayProtocolLogic.FlagSingleSegment));

		var ok = SprayProtocolLogic.TryUnpackSprayOptions(
			SprayProtocolLogic.FlagSingleSegment,
			3,
			0b100,
			out var single,
			out var pattern
		);

		Assert.False(ok);
		Assert.False(single);
		Assert.Null(pattern);
	}

	[Fact]
	public void TryUnpackSprayOptions_ZeroLengthFallsBackToDefaultPattern() {
		var ok = SprayProtocolLogic.TryUnpackSprayOptions(
			SprayProtocolLogic.FlagHasSprayOptions,
			0,
			0xFFFF,
			out var single,
			out var pattern
		);

		Assert.True(ok);
		Assert.False(single);
		Assert.Equal(SprayProtocolLogic.DefaultStripePattern, pattern);
	}

	[Fact]
	public void TryUnpackSprayOptions_ClampsExcessiveRawLengthTo16() {
		var ok = SprayProtocolLogic.TryUnpackSprayOptions(
			SprayProtocolLogic.FlagHasSprayOptions,
			255,
			0b1010_0000_0000_0001,
			out _,
			out var pattern
		);

		Assert.True(ok);
		Assert.Equal(16, pattern.Length);
		Assert.True(pattern[0]);
		Assert.False(pattern[1]);
		Assert.True(pattern[13]);
		Assert.True(pattern[15]);
	}
}
