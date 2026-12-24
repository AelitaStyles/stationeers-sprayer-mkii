// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Globalization;

namespace SprayerMkII.Doors;

/// <summary>
/// Independent front/back and wall/door-leaf paint swatches for a door structure.
/// </summary>
public struct DoorPaintState : IEquatable<DoorPaintState> {
	/// <summary>Sentinel colour meaning "inherit from vanilla or adjacent channel".</summary>
	public const int FollowVanilla = -2;

	/// <summary>Sentinel colour meaning "unpainted default material".</summary>
	public const int Unpainted = -1;

	/// <summary>Upper bound for valid paint swatch indices.</summary>
	public const int MaxColorIndex = 64;

	/// <summary>Front wall/frame swatch index, or a sentinel value.</summary>
	public int FrontWallColor { get; set; }

	/// <summary>Front door-leaf swatch index, or a sentinel value.</summary>
	public int FrontDoorColor { get; set; }

	/// <summary>Back wall/frame swatch index, or a sentinel value.</summary>
	public int BackWallColor { get; set; }

	/// <summary>Back door-leaf swatch index, or a sentinel value.</summary>
	public int BackDoorColor { get; set; }

	/// <summary>Default state where all channels follow the door's vanilla <c>CustomColor</c>.</summary>
	public static DoorPaintState Default => new() {
		FrontWallColor = FollowVanilla,
		FrontDoorColor = FollowVanilla,
		BackWallColor = FollowVanilla,
		BackDoorColor = FollowVanilla
	};

	/// <summary>Returns <c>true</c> when no custom per-side or per-leaf paint is applied.</summary>
	public readonly bool IsDefault =>
		FrontWallColor == FollowVanilla
		&& FrontDoorColor == FollowVanilla
		&& BackWallColor == FollowVanilla
		&& BackDoorColor == FollowVanilla;

	/// <summary>Returns a copy with every channel clamped to valid sentinel/swatch bounds.</summary>
	public readonly DoorPaintState Sanitise() => new() {
		FrontWallColor = SanitiseChannel(FrontWallColor),
		FrontDoorColor = SanitiseChannel(FrontDoorColor),
		BackWallColor = SanitiseChannel(BackWallColor),
		BackDoorColor = SanitiseChannel(BackDoorColor)
	};

	/// <summary>Resolves all four effective swatch indices given the door's vanilla colour index.</summary>
	public readonly void Resolve(int vanillaColor, out int frontWall, out int frontDoor, out int backWall, out int backDoor) {
		frontWall = FrontWallColor != FollowVanilla ? FrontWallColor : vanillaColor;
		frontDoor = FrontDoorColor != FollowVanilla ? FrontDoorColor : frontWall;
		backWall = BackWallColor != FollowVanilla ? BackWallColor : frontWall;
		backDoor = BackDoorColor != FollowVanilla ? BackDoorColor : backWall;
	}

	/// <summary>
	/// Returns a new state with the specified side painted, snapshotting the opposite side
	/// from <paramref name="vanillaColor"/> if it was previously inheriting.
	/// </summary>
	public readonly DoorPaintState WithSidePainted(bool isBack, int wallSwatch, int doorSwatch, int vanillaColor) {
		Resolve(vanillaColor, out int fw, out int fd, out int bw, out int bd);
		if (isBack) {
			return new DoorPaintState {
				FrontWallColor = fw,
				FrontDoorColor = fd,
				BackWallColor = wallSwatch,
				BackDoorColor = doorSwatch
			};
		}

		return new DoorPaintState {
			FrontWallColor = wallSwatch,
			FrontDoorColor = doorSwatch,
			BackWallColor = bw,
			BackDoorColor = bd
		};
	}

	/// <summary>Serialises the four swatch indices into a compact CSV string.</summary>
	public readonly string Encode() =>
		string.Format(
			CultureInfo.InvariantCulture,
			"{0},{1},{2},{3}",
			FrontWallColor,
			FrontDoorColor,
			BackWallColor,
			BackDoorColor
		);

	/// <summary>Parses a compact CSV string produced by <see cref="Encode"/>.</summary>
	public static bool TryDecode(string encoded, out DoorPaintState state) {
		state = Default;
		if (string.IsNullOrWhiteSpace(encoded)) {
			return false;
		}

		string[] parts = encoded.Split(',');
		if (parts.Length != 4
			|| !TryParseChannel(parts[0], out int fw)
			|| !TryParseChannel(parts[1], out int fd)
			|| !TryParseChannel(parts[2], out int bw)
			|| !TryParseChannel(parts[3], out int bd)) {
			return false;
		}

		state = new DoorPaintState {
			FrontWallColor = fw,
			FrontDoorColor = fd,
			BackWallColor = bw,
			BackDoorColor = bd
		};
		return true;
	}

	/// <summary>Returns <c>true</c> when <paramref name="value"/> is a valid sentinel or swatch index.</summary>
	public static bool IsValidChannel(int value) => value >= FollowVanilla && value <= MaxColorIndex;

	/// <summary>Returns <paramref name="value"/> if valid, otherwise <see cref="FollowVanilla"/>.</summary>
	public static int SanitiseChannel(int value) => IsValidChannel(value) ? value : FollowVanilla;

	/// <summary>Parses and range-validates a single comma-separated channel token.</summary>
	private static bool TryParseChannel(string raw, out int value) =>
		int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out value) && IsValidChannel(value);

	/// <inheritdoc />
	public readonly bool Equals(DoorPaintState other) =>
		FrontWallColor == other.FrontWallColor
		&& FrontDoorColor == other.FrontDoorColor
		&& BackWallColor == other.BackWallColor
		&& BackDoorColor == other.BackDoorColor;

	/// <inheritdoc />
	public override readonly bool Equals(object obj) => obj is DoorPaintState other && Equals(other);

	/// <inheritdoc />
	public override readonly int GetHashCode() {
		unchecked {
			int hash = FrontWallColor;
			hash = (hash * 397) ^ FrontDoorColor;
			hash = (hash * 397) ^ BackWallColor;
			return (hash * 397) ^ BackDoorColor;
		}
	}

	/// <summary>Returns <c>true</c> when both states have identical channel values.</summary>
	public static bool operator ==(DoorPaintState left, DoorPaintState right) => left.Equals(right);

	/// <summary>Returns <c>true</c> when any channel value differs.</summary>
	public static bool operator !=(DoorPaintState left, DoorPaintState right) => !left.Equals(right);
}
