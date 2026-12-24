// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts.Networking;
using Assets.Scripts.Objects.Structures;
using LaunchPadBooster;
using LaunchPadBooster.Networking;
using Stationeers.ModKit;
using Stationeers.ModKit.Networking;

namespace SprayerMkII.Doors;

/// <summary>
/// Network message synchronising independent front/back and wall/door-leaf paint state for a <see cref="Door"/>.
/// </summary>
public sealed class DoorPaintSyncMessage : INetworkMessage {
	/// <summary>Reference ID of the target door.</summary>
	public long DoorId { get; set; }

	/// <summary>Front wall/frame swatch index, or a sentinel value.</summary>
	public int FrontWallColor { get; set; } = DoorPaintState.FollowVanilla;

	/// <summary>Front door-leaf swatch index, or a sentinel value.</summary>
	public int FrontDoorColor { get; set; } = DoorPaintState.FollowVanilla;

	/// <summary>Back wall/frame swatch index, or a sentinel value.</summary>
	public int BackWallColor { get; set; } = DoorPaintState.FollowVanilla;

	/// <summary>Back door-leaf swatch index, or a sentinel value.</summary>
	public int BackDoorColor { get; set; } = DoorPaintState.FollowVanilla;

	/// <inheritdoc />
	public void Serialize(RocketBinaryWriter writer) {
		writer.WriteInt64(DoorId);
		writer.WriteInt32(FrontWallColor);
		writer.WriteInt32(FrontDoorColor);
		writer.WriteInt32(BackWallColor);
		writer.WriteInt32(BackDoorColor);
	}

	/// <inheritdoc />
	public void Deserialize(RocketBinaryReader reader) {
		DoorId = reader.ReadInt64();
		FrontWallColor = reader.ReadInt32();
		FrontDoorColor = reader.ReadInt32();
		BackWallColor = reader.ReadInt32();
		BackDoorColor = reader.ReadInt32();
	}

	/// <inheritdoc />
	public void Process(long clientId) {
		if (NetworkManager.IsServer) {
			return;
		}
		if (!ThingLifetime.TryFindAlive(DoorId, out Door door)) {
			return;
		}

		var state = new DoorPaintState {
			FrontWallColor = FrontWallColor,
			FrontDoorColor = FrontDoorColor,
			BackWallColor = BackWallColor,
			BackDoorColor = BackDoorColor
		}.Sanitise();

		DoorPaintStore.Set(door, state, broadcast: false);
	}
}

/// <summary>
/// Registers door paint network messages and late-join state syncing on <see cref="Mod"/>.
/// </summary>
internal static class DoorPaintSync {
	private const byte JoinWireVersion = 1;

	/// <summary>Registers <see cref="DoorPaintSyncMessage"/> and the join-suffix serialiser.</summary>
	internal static void Register(Mod mod) {
		mod.Networking.RegisterMessage<DoorPaintSyncMessage>();
		mod.Networking.JoinSuffixSerializer = new DoorPaintJoinSuffixSerializer();
	}

	/// <summary>Broadcasts a door's updated paint state from server to all clients.</summary>
	internal static void BroadcastDoorPaint(long doorId, DoorPaintState state) {
		if (!NetworkManager.IsServer) {
			return;
		}

		new DoorPaintSyncMessage {
			DoorId = doorId,
			FrontWallColor = state.FrontWallColor,
			FrontDoorColor = state.FrontDoorColor,
			BackWallColor = state.BackWallColor,
			BackDoorColor = state.BackDoorColor
		}.SendToPeers();
	}

	/// <summary>Serialises and restores all custom door paint states in the LaunchPadBooster join suffix.</summary>
	private sealed class DoorPaintJoinSuffixSerializer : IJoinSuffixSerializer {
		/// <inheritdoc />
		public void SerializeJoinSuffix(RocketBinaryWriter writer) {
			writer.WriteByte(JoinWireVersion);
			DoorPaintStore.SerializeJoinSnapshot(writer);
		}

		/// <inheritdoc />
		public void DeserializeJoinSuffix(RocketBinaryReader reader) {
			byte version = reader.ReadByte();
			if (version != JoinWireVersion) {
				SprayerMkIIPlugin.Log?.LogWarning($"Unsupported door paint join wire version {version}.");
				return;
			}

			DoorPaintStore.DeserializeJoinSnapshot(reader);
		}
	}
}
