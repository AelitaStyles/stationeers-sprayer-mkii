// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts.Networking;
using Assets.Scripts.Objects;
using LaunchPadBooster;
using LaunchPadBooster.Networking;
using Stationeers.ModKit;
using Stationeers.ModKit.Networking;

namespace SprayerMkII;

/// <summary>
/// Network message synchronising two-tone Primary and Secondary paint state for a furniture structure.
/// </summary>
public sealed class FurniturePaintSyncMessage : INetworkMessage {
	/// <summary>Reference ID of the target furniture structure.</summary>
	public long FurnitureId { get; set; }

	/// <summary>Primary zone swatch index (cushions, tabletop, or bedding), or a sentinel value.</summary>
	public int PrimaryColor { get; set; } = FurniturePaintState.FollowVanilla;

	/// <summary>Secondary zone swatch index (frame, shell, or base), or a sentinel value.</summary>
	public int SecondaryColor { get; set; } = FurniturePaintState.FollowVanilla;

	/// <inheritdoc />
	public void Serialize(RocketBinaryWriter writer) {
		writer.WriteInt64(FurnitureId);
		writer.WriteInt32(PrimaryColor);
		writer.WriteInt32(SecondaryColor);
	}

	/// <inheritdoc />
	public void Deserialize(RocketBinaryReader reader) {
		FurnitureId = reader.ReadInt64();
		PrimaryColor = reader.ReadInt32();
		SecondaryColor = reader.ReadInt32();
	}

	/// <inheritdoc />
	public void Process(long clientId) {
		if (NetworkManager.IsServer) {
			return;
		}
		if (!ThingLifetime.TryFindAlive(FurnitureId, out Structure furniture)
			|| !FurniturePaintCatalog.IsSupportedFurniture(furniture)) {
			return;
		}

		var state = new FurniturePaintState {
			PrimaryColor = PrimaryColor,
			SecondaryColor = SecondaryColor
		}.Sanitise();

		FurniturePaintStore.Set(furniture, state, broadcast: false);
	}
}

/// <summary>
/// Registers furniture paint network messages and broadcasts live updates from server to clients.
/// </summary>
internal static class FurniturePaintSync {
	/// <summary>Registers <see cref="FurniturePaintSyncMessage"/> on <paramref name="mod"/>.</summary>
	internal static void Register(Mod mod) => mod.Networking.RegisterMessage<FurniturePaintSyncMessage>();

	/// <summary>Broadcasts a furniture piece's updated two-tone paint state from server to all clients.</summary>
	internal static void BroadcastFurniturePaint(long furnitureId, FurniturePaintState state) {
		if (!NetworkManager.IsServer) {
			return;
		}

		new FurniturePaintSyncMessage {
			FurnitureId = furnitureId,
			PrimaryColor = state.PrimaryColor,
			SecondaryColor = state.SecondaryColor
		}.SendToPeers();
	}
}
