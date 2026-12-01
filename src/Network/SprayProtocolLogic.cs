// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;

namespace SprayerMkII;

/// <summary>
/// Pure-C# stripe pattern parsing, stepping, and AttackWithMessage wire-format
/// packing/unpacking helpers shared between runtime code and unit tests.
/// </summary>
internal static class SprayProtocolLogic {
	internal const byte FlagHasSprayOptions = 1 << 0;
	internal const byte FlagSingleSegment = 1 << 1;
	internal const int MaxStripePatternLength = 16;

	internal static readonly bool[] DefaultStripePattern = { false, false, true };

	internal static bool[] ParseStripePattern(string raw) {
		if (string.IsNullOrEmpty(raw)) {
			return DefaultStripePattern;
		}

		var parsed = new List<bool>(Math.Min(raw.Length, MaxStripePatternLength));
		foreach (var ch in raw) {
			if (parsed.Count >= MaxStripePatternLength) {
				break;
			}
			switch (ch) {
				case 'P':
				case 'p':
				case '1':
					parsed.Add(false);
					break;
				case 'S':
				case 's':
				case '2':
					parsed.Add(true);
					break;
			}
		}

		return parsed.Count > 0 ? parsed.ToArray() : DefaultStripePattern;
	}

	internal static bool IsSecondaryAtStep(bool[] pattern, int stepIndex) {
		var effective = pattern != null && pattern.Length > 0 ? pattern : DefaultStripePattern;
		var len = effective.Length;
		var index = ((stepIndex % len) + len) % len;
		return effective[index];
	}

	internal static bool HasSprayOptions(byte flags) => (flags & FlagHasSprayOptions) != 0;

	internal static void PackSprayOptions(
		bool singleSegment,
		bool[] pattern,
		out byte flags,
		out byte length,
		out ushort bitmask
	) {
		var effective = pattern != null && pattern.Length > 0 ? pattern : DefaultStripePattern;

		flags = FlagHasSprayOptions;
		if (singleSegment) {
			flags |= FlagSingleSegment;
		}

		var len = Math.Min(effective.Length, MaxStripePatternLength);
		ushort bits = 0;
		for (var i = 0; i < len; i++) {
			if (effective[i]) {
				bits |= (ushort)(1 << i);
			}
		}

		length = (byte)len;
		bitmask = bits;
	}

	internal static bool TryUnpackSprayOptions(
		byte flags,
		byte rawLength,
		ushort bitmask,
		out bool singleSegment,
		out bool[] pattern
	) {
		if (!HasSprayOptions(flags)) {
			singleSegment = false;
			pattern = null;
			return false;
		}

		singleSegment = (flags & FlagSingleSegment) != 0;
		var len = Math.Min((int)rawLength, MaxStripePatternLength);
		if (len > 0) {
			pattern = new bool[len];
			for (var i = 0; i < len; i++) {
				pattern[i] = (bitmask & (1 << i)) != 0;
			}
		} else {
			pattern = DefaultStripePattern;
		}

		return true;
	}
}
