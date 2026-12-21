// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts.Networking;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Structures;
using Stationeers.ModKit;

namespace SprayerMkII.Doors;

/// <summary>
/// Per-world registry of custom <see cref="DoorPaintState"/> entries backed by <see cref="ThingStateStore{T}"/>.
/// </summary>
internal static class DoorPaintStore {
	private const string SaveStatePrefix = "SprayerMkII.DoorPaint:";

	private static readonly ThingStateStore<DoorPaintState> Store = new(
		SaveStatePrefix,
		DoorPaintState.Default,
		static s => s.IsDefault,
		static s => s.Encode(),
		DoorPaintState.TryDecode
	);

	/// <summary>Returns the door's custom paint state, or <see cref="DoorPaintState.Default"/>.</summary>
	internal static DoorPaintState Get(long referenceId) => Store.Get(referenceId);

	/// <summary>Returns <c>true</c> when <paramref name="referenceId"/> has a non-default paint state.</summary>
	internal static bool HasCustomPaint(long referenceId) => Store.HasCustomState(referenceId);

	/// <summary>Stores or removes a door's paint state and refreshes its live visuals.</summary>
	internal static void Set(Door door, DoorPaintState state, bool broadcast) {
		if (door == null || door.ReferenceId <= 0) {
			return;
		}

		DoorPaintState sanitised = state.Sanitise();
		Store.SetLocal(door.ReferenceId, sanitised);
		if (sanitised.IsDefault) {
			DoorPaintVisuals.RestoreIfSplit(door);
		} else {
			DoorPaintVisuals.ApplyIfPainted(door);
		}

		if (broadcast) {
			DoorPaintNetwork.BroadcastDoorPaint(door.ReferenceId, sanitised);
		}
	}

	/// <summary>Writes a non-default door paint state into <paramref name="saveData"/>.</summary>
	internal static void WriteToSaveData(Door door, ThingSaveData saveData) {
		if (door != null && !door.IsCursor) {
			Store.WriteToSaveData(door.ReferenceId, saveData);
		}
	}

	/// <summary>Restores a door paint state from <paramref name="saveData"/> and refreshes visuals.</summary>
	internal static void ReadFromSaveData(Door door, ThingSaveData saveData) {
		if (door == null) {
			return;
		}
		Store.ReadFromSaveData(door.ReferenceId, saveData, (_, state) => Set(door, state, broadcast: false));
	}

	/// <summary>Serialises all non-default door paint states into a join-sync stream.</summary>
	internal static void SerializeJoinSnapshot(RocketBinaryWriter writer) => Store.SerializeJoinSnapshot(writer);

	/// <summary>Deserialises door paint states from a join-sync stream and applies them to live doors.</summary>
	internal static void DeserializeJoinSnapshot(RocketBinaryReader reader) {
		Store.DeserializeJoinSnapshot(reader, static (id, state) => {
			if (ThingLifetime.TryFindAlive(id, out Door door)) {
				Set(door, state, broadcast: false);
			}
		});
	}

	/// <summary>Removes a destroyed door's entry from the registry.</summary>
	internal static void Remove(long referenceId) => Store.Remove(referenceId);

	/// <summary>Clears all per-session door paint states on world unload.</summary>
	internal static void Clear() => Store.Clear();
}
