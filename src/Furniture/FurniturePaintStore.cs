// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts.Networking;
using Assets.Scripts.Objects;
using Stationeers.ModKit;

namespace SprayerMkII;

/// <summary>
/// Per-world registry of custom <see cref="FurniturePaintState"/> entries backed by <see cref="ThingStateStore{T}"/>.
/// </summary>
internal static class FurniturePaintStore {
	private const string SaveStatePrefix = "SprayerMkII.FurniturePaint:";

	private static readonly ThingStateStore<FurniturePaintState> Store = new(
		SaveStatePrefix,
		FurniturePaintState.Default,
		static s => s.IsDefault,
		static s => s.Encode(),
		FurniturePaintState.TryDecode
	);

	/// <summary>Returns the furniture's custom paint state, or <see cref="FurniturePaintState.Default"/>.</summary>
	internal static FurniturePaintState Get(long referenceId) => Store.Get(referenceId);

	/// <summary>Returns <c>true</c> when <paramref name="referenceId"/> has a non-default two-tone paint state.</summary>
	internal static bool HasCustomPaint(long referenceId) => Store.HasCustomState(referenceId);

	/// <summary>Stores or clears a furniture piece's paint state and refreshes its live visuals.</summary>
	internal static void Set(Structure furniture, FurniturePaintState state, bool broadcast) {
		if (furniture == null || furniture.ReferenceId <= 0) {
			return;
		}

		FurniturePaintState sanitised = state.Sanitise();
		Store.SetLocal(furniture.ReferenceId, sanitised);
		FurniturePaintVisuals.Refresh(furniture);

		if (broadcast) {
			FurniturePaintSync.BroadcastFurniturePaint(furniture.ReferenceId, sanitised);
		}
	}

	/// <summary>Writes a non-default furniture paint state into <paramref name="saveData"/>.</summary>
	internal static void WriteToSaveData(Structure furniture, ThingSaveData saveData) {
		if (furniture != null && !furniture.IsCursor) {
			Store.WriteToSaveData(furniture.ReferenceId, saveData);
		}
	}

	/// <summary>Restores a furniture paint state from <paramref name="saveData"/> and refreshes visuals.</summary>
	internal static void ReadFromSaveData(Structure furniture, ThingSaveData saveData) {
		if (furniture == null) {
			return;
		}
		Store.ReadFromSaveData(furniture.ReferenceId, saveData, (_, state) => Set(furniture, state, broadcast: false));
	}

	/// <summary>Serialises all non-default furniture paint states into a join-sync stream.</summary>
	internal static void SerializeJoinSnapshot(RocketBinaryWriter writer) => Store.SerializeJoinSnapshot(writer);

	/// <summary>Deserialises furniture paint states from a join-sync stream and applies them to live furniture.</summary>
	internal static void DeserializeJoinSnapshot(RocketBinaryReader reader) {
		Store.DeserializeJoinSnapshot(reader, static (id, state) => {
			if (ThingLifetime.TryFindAlive(id, out Structure furniture) && FurniturePaintCatalog.IsSupportedFurniture(furniture)) {
				Set(furniture, state, broadcast: false);
			}
		});
	}

	/// <summary>Removes a destroyed furniture piece's entry from the registry.</summary>
	internal static void Remove(long referenceId) => Store.Remove(referenceId);

	/// <summary>Clears all per-session furniture paint states on world unload.</summary>
	internal static void Clear() => Store.Clear();
}
