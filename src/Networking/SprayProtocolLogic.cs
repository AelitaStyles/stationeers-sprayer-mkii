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
	/// <summary>Wire flag bit indicating that stripe length and bitmask bytes follow.</summary>
	internal const byte FlagHasSprayOptions = 1 << 0;
	/// <summary>Wire flag bit indicating that the attacker held the single-segment modifier key.</summary>
	internal const byte FlagSingleSegment = 1 << 1;
	/// <summary>Maximum number of steps encoded in a 16-bit stripe pattern mask.</summary>
	internal const int MaxStripePatternLength = 16;

	/// <summary>Default dual-can stripe pattern (primary, primary, secondary).</summary>
	internal static readonly bool[] DefaultStripePattern = { false, false, true };

	/// <summary>
	/// Parses a stripe pattern string (<c>P</c>/<c>1</c> = primary, <c>S</c>/<c>2</c> = secondary, max 16 steps),
	/// falling back to <see cref="DefaultStripePattern"/> when no valid tokens are found.
	/// </summary>
	internal static bool[] ParseStripePattern(string raw) {
		if (string.IsNullOrEmpty(raw)) {
			return DefaultStripePattern;
		}

		var parsed = new List<bool>(Math.Min(raw.Length, MaxStripePatternLength));
		foreach (var ch in raw) {
			if (parsed.Count >= MaxStripePatternLength) {
				break;
			}
			if (TryParseStripeToken(ch, out var isSecondary)) {
				parsed.Add(isSecondary);
			}
		}

		return parsed.Count > 0 ? parsed.ToArray() : DefaultStripePattern;
	}

	/// <summary>Parses a single stripe pattern character into primary (<c>false</c>) or secondary (<c>true</c>).</summary>
	private static bool TryParseStripeToken(char ch, out bool isSecondary) {
		switch (ch) {
			case 'P':
			case 'p':
			case '1':
				isSecondary = false;
				return true;
			case 'S':
			case 's':
			case '2':
				isSecondary = true;
				return true;
			default:
				isSecondary = false;
				return false;
		}
	}

	/// <summary>
	/// Returns <c>true</c> if <paramref name="stepIndex"/> uses the secondary can in <paramref name="pattern"/>.
	/// </summary>
	internal static bool IsSecondaryAtStep(bool[] pattern, int stepIndex) {
		var effective = pattern != null && pattern.Length > 0 ? pattern : DefaultStripePattern;
		var len = effective.Length;
		var index = ((stepIndex % len) + len) % len;
		return effective[index];
	}

	/// <summary>
	/// Returns <c>true</c> when the trailing wire flags byte indicates spray options follow.
	/// </summary>
	internal static bool HasSprayOptions(byte flags) => (flags & FlagHasSprayOptions) != 0;

	/// <summary>
	/// Packs single-segment modifier state and up to 16 stripe steps into wire-format fields.
	/// </summary>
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

	/// <summary>
	/// Unpacks wire-format spray options back into single-segment state and a stripe pattern array.
	/// </summary>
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
