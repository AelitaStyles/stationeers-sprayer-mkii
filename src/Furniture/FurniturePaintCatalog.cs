// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Structures;

namespace SprayerMkII;

/// <summary>
/// High-level furniture family used for tooltip wording and zone-splitting rules.
/// </summary>
internal enum FurnitureKind : byte {
	None = 0,
	Seat = 1,
	Bed = 2,
	Table = 3
}

/// <summary>
/// Classifies supported Stationeers furniture prefabs (<see cref="Seat"/>, <see cref="Bed"/>,
/// and <see cref="Table"/>) for two-tone painting and tabletop surface overrides.
/// </summary>
internal static class FurniturePaintCatalog {
	private static readonly HashSet<string> SupportedSeatPrefabs = new(StringComparer.Ordinal) {
		"StructureChair",
		"StructureChairRectangleDouble",
		"StructureChairRectangleSingle",
		"StructureChairBoothMiddle",
		"StructureChairBoothCornerLeft",
		"StructureChairThickDouble",
		"StructureChairThickSingle",
		"StructureChairBacklessDouble",
		"StructureChairBacklessSingle",
		"StructureFlatBench",
		"StructureAngledBench",
		"StructureCrewModuleChair"
	};

	private static readonly HashSet<string> SupportedBedPrefabs = new(StringComparer.Ordinal) {
		"StructureSingleBed",
		"StructureBlockBed"
	};

	private static readonly HashSet<string> SupportedTablePrefabs = new(StringComparer.Ordinal) {
		"KitchenTableShort",
		"KitchenTableTall",
		"KitchenTableSimpleShort",
		"KitchenTableSimpleTall",
		"StructureSmallTableBacklessDouble",
		"StructureSmallTableBacklessSingle",
		"StructureSmallTableDinnerSingle",
		"StructureSmallTableRectangleDouble",
		"StructureSmallTableRectangleSingle",
		"StructureSmallTableThickDouble",
		"StructureSmallTableThickSingle"
	};

	private static readonly HashSet<string> SingleZoneTablePrefabs = new(StringComparer.Ordinal) {
		"StructureSmallTableThickDouble",
		"StructureSmallTableThickSingle"
	};

	private static readonly HashSet<string> RectangularTablePrefabs = new(StringComparer.Ordinal) {
		"StructureSmallTableRectangleDouble",
		"StructureSmallTableRectangleSingle"
	};

	/// <summary>Classifies <paramref name="thing"/> into a supported <see cref="FurnitureKind"/>.</summary>
	internal static FurnitureKind Classify(Thing thing) {
		if (thing is not Structure structure || string.IsNullOrEmpty(structure.PrefabName)) {
			return FurnitureKind.None;
		}
		if (structure is Bed && SupportedBedPrefabs.Contains(structure.PrefabName)) {
			return FurnitureKind.Bed;
		}
		if (structure is Seat && SupportedSeatPrefabs.Contains(structure.PrefabName)) {
			return FurnitureKind.Seat;
		}
		if (structure is Table && SupportedTablePrefabs.Contains(structure.PrefabName)) {
			return FurnitureKind.Table;
		}
		return FurnitureKind.None;
	}

	/// <summary>
	/// Returns <c>true</c> when <paramref name="thing"/> is a supported furniture structure with
	/// distinct Primary and Secondary paint zones.
	/// </summary>
	internal static bool SupportsTwoTonePainting(Thing thing) {
		FurnitureKind kind = Classify(thing);
		if (kind == FurnitureKind.None) {
			return false;
		}
		return kind != FurnitureKind.Table || !SingleZoneTablePrefabs.Contains(thing.PrefabName);
	}

	/// <summary>Returns <c>true</c> when <paramref name="thing"/> is a supported furniture structure (including wood-eligible single-zone tables).</summary>
	internal static bool IsSupportedFurniture(Thing thing) => Classify(thing) != FurnitureKind.None;

	/// <summary>Returns <c>true</c> when <paramref name="prefabName"/> is a rectangular coffee table whose top slab is neutral.</summary>
	internal static bool IsRectangularTable(string prefabName) =>
		!string.IsNullOrEmpty(prefabName) && RectangularTablePrefabs.Contains(prefabName);

	/// <summary>Returns <c>true</c> when <paramref name="prefabName"/> is the classic two-submesh <c>StructureChair</c>.</summary>
	internal static bool IsClassicTwoSubmeshChair(string prefabName) =>
		string.Equals(prefabName, "StructureChair", StringComparison.Ordinal);

	/// <summary>Returns the user-facing Primary and Secondary zone labels for <paramref name="kind"/>.</summary>
	internal static void GetZoneLabels(FurnitureKind kind, out string primaryLabel, out string secondaryLabel) {
		switch (kind) {
			case FurnitureKind.Bed:
				primaryLabel = "Bedding";
				secondaryLabel = "Frame";
				break;
			case FurnitureKind.Table:
				primaryLabel = "Top";
				secondaryLabel = "Frame";
				break;
			default:
				primaryLabel = "Cushions";
				secondaryLabel = "Frame";
				break;
		}
	}
}
