// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Globalization;

namespace SprayerMkII;

/// <summary>
/// Two-zone paint swatches for furniture structures: Primary (cushions, tabletop, or bedding)
/// and Secondary (outer frame, shell, legs, or pedestal base).
/// </summary>
public struct FurniturePaintState : IEquatable<FurniturePaintState> {
	/// <summary>Sentinel colour meaning "inherit vanilla behaviour".</summary>
	public const int FollowVanilla = -2;

	/// <summary>Sentinel colour meaning "unpainted default material".</summary>
	public const int Unpainted = -1;

	/// <summary>Upper bound for valid paint swatch indices.</summary>
	public const int MaxColorIndex = 64;

	/// <summary>Primary zone swatch index (cushions, tabletop, or bedding), or a sentinel value.</summary>
	public int PrimaryColor { get; set; }

	/// <summary>Secondary zone swatch index (frame, shell, or base), or a sentinel value.</summary>
	public int SecondaryColor { get; set; }

	/// <summary>Default state where furniture follows vanilla single-tone appearance.</summary>
	public static FurniturePaintState Default => new() {
		PrimaryColor = FollowVanilla,
		SecondaryColor = FollowVanilla
	};

	/// <summary>Returns <c>true</c> when no custom two-tone paint override is active.</summary>
	public readonly bool IsDefault =>
		PrimaryColor == FollowVanilla && SecondaryColor == FollowVanilla;

	/// <summary>Returns <c>true</c> when the secondary frame/base zone has an explicit swatch colour.</summary>
	public readonly bool HasCustomSecondary => SecondaryColor >= 0;

	/// <summary>Returns a copy with both channels clamped to valid sentinel/swatch bounds.</summary>
	public readonly FurniturePaintState Sanitise() => new() {
		PrimaryColor = SanitiseChannel(PrimaryColor),
		SecondaryColor = SanitiseChannel(SecondaryColor)
	};

	/// <summary>
	/// Resolves effective Primary and Secondary swatch indices given the furniture's vanilla colour index.
	/// Secondary never inherits <paramref name="vanillaColor"/> so unpainted frames remain neutral.
	/// </summary>
	public readonly void Resolve(int vanillaColor, out int primary, out int secondary) {
		primary = PrimaryColor != FollowVanilla ? PrimaryColor : vanillaColor;
		secondary = SecondaryColor >= 0 ? SecondaryColor : Unpainted;
	}

	/// <summary>
	/// Returns the state after a dual-can paint operation, or <see cref="Default"/> when
	/// <paramref name="secondarySwatch"/> is not a valid paint swatch.
	/// </summary>
	public static FurniturePaintState FromDualPaint(int primarySwatch, int secondarySwatch) {
		if (secondarySwatch < 0) {
			return Default;
		}

		return new FurniturePaintState {
			PrimaryColor = SanitiseChannel(primarySwatch),
			SecondaryColor = SanitiseChannel(secondarySwatch)
		};
	}

	/// <summary>Serialises both swatch indices into a compact CSV string.</summary>
	public readonly string Encode() =>
		string.Format(CultureInfo.InvariantCulture, "{0},{1}", PrimaryColor, SecondaryColor);

	/// <summary>Parses a compact CSV string produced by <see cref="Encode"/>.</summary>
	public static bool TryDecode(string encoded, out FurniturePaintState state) {
		state = Default;
		if (string.IsNullOrWhiteSpace(encoded)) {
			return false;
		}

		string[] parts = encoded.Split(',');
		if (parts.Length != 2
			|| !TryParseChannel(parts[0], out int primary)
			|| !TryParseChannel(parts[1], out int secondary)) {
			return false;
		}

		state = new FurniturePaintState {
			PrimaryColor = primary,
			SecondaryColor = secondary
		};
		return true;
	}

	/// <summary>Returns <c>true</c> when <paramref name="value"/> is a valid sentinel or swatch index.</summary>
	public static bool IsValidChannel(int value) => value >= FollowVanilla && value <= MaxColorIndex;

	/// <summary>Returns <paramref name="value"/> if valid, otherwise <see cref="FollowVanilla"/>.</summary>
	public static int SanitiseChannel(int value) => IsValidChannel(value) ? value : FollowVanilla;

	private static bool TryParseChannel(string raw, out int value) =>
		int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out value) && IsValidChannel(value);

	/// <inheritdoc />
	public readonly bool Equals(FurniturePaintState other) =>
		PrimaryColor == other.PrimaryColor && SecondaryColor == other.SecondaryColor;

	/// <inheritdoc />
	public override readonly bool Equals(object obj) => obj is FurniturePaintState other && Equals(other);

	/// <inheritdoc />
	public override readonly int GetHashCode() {
		unchecked {
			return (PrimaryColor * 397) ^ SecondaryColor;
		}
	}

	/// <summary>Returns <c>true</c> when both states have identical channel values.</summary>
	public static bool operator ==(FurniturePaintState left, FurniturePaintState right) => left.Equals(right);

	/// <summary>Returns <c>true</c> when any channel value differs.</summary>
	public static bool operator !=(FurniturePaintState left, FurniturePaintState right) => !left.Equals(right);
}
