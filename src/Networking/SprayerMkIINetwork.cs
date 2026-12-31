// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Runtime.CompilerServices;
using Assets.Scripts;
using Assets.Scripts.Networking;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Items;
using HarmonyLib;
using LaunchPadBooster;
using LaunchPadBooster.Networking;

namespace SprayerMkII;

/// <summary>
/// Synchronises server-authoritative paint can capacity and Spray Gun efficiency to joining clients
/// via LaunchPadBooster, enforces major.minor version compatibility, and attaches per-attack spray
/// options (single-segment modifier and stripe pattern) to <see cref="AttackWithMessage"/>.
/// </summary>
internal static class SprayerMkIINetwork {
	/// <summary>
	/// Configures LaunchPadBooster multiplayer requirements, version validation, and join config sync.
	/// </summary>
	internal static void Register(Mod mod) {
		mod.Networking.Required = true;
		mod.Networking.VersionValidator = VersionValidators.SameMinor(mod);
		mod.Networking.JoinPrefixSerializer = new JoinConfigSerializer();
		mod.Networking.JoinSuffixSerializer = new JoinPaintStateSerializer();
		DoorPaintSync.Register(mod);
		FurniturePaintSync.Register(mod);
	}

	/// <summary>Serialises and restores custom door and furniture paint states in the LaunchPadBooster join suffix.</summary>
	private sealed class JoinPaintStateSerializer : IJoinSuffixSerializer {
		private const byte DoorOnlyWireVersion = 1;
		private const byte CurrentWireVersion = 2;

		public void SerializeJoinSuffix(RocketBinaryWriter writer) {
			writer.WriteByte(CurrentWireVersion);
			DoorPaintStore.SerializeJoinSnapshot(writer);
			FurniturePaintStore.SerializeJoinSnapshot(writer);
		}

		public void DeserializeJoinSuffix(RocketBinaryReader reader) {
			byte version = reader.ReadByte();
			if (version != DoorOnlyWireVersion && version != CurrentWireVersion) {
				SprayerMkIIPlugin.Log?.LogWarning($"Unsupported paint state join wire version {version}.");
				return;
			}

			DoorPaintStore.DeserializeJoinSnapshot(reader);
			if (version >= CurrentWireVersion) {
				FurniturePaintStore.DeserializeJoinSnapshot(reader);
			}
		}
	}

	/// <summary>Serialises server-authoritative capacity and efficiency multipliers in the LaunchPadBooster join prefix.</summary>
	private sealed class JoinConfigSerializer : IJoinPrefixSerializer {
		/// <summary>Writes the host's sanitised paint can capacity and Spray Gun efficiency multipliers.</summary>
		public void SerializeJoinPrefix(RocketBinaryWriter writer) {
			writer.WriteSingle(SprayerMkIIConfig.GetCanCapacityMultiplier());
			writer.WriteSingle(SprayerMkIIConfig.GetSprayGunEfficiency());
		}

		/// <summary>Reads and applies the host's capacity and efficiency overrides on joining clients.</summary>
		public void DeserializeJoinPrefix(RocketBinaryReader reader) {
			var capacityMultiplier = reader.ReadSingle();
			var sprayGunEfficiency = reader.ReadSingle();
			ApplyServerOverrides(capacityMultiplier, sprayGunEfficiency);
		}
	}

	/// <summary>
	/// Per-attack spray modifier and stripe pattern unpacked from a remote <see cref="AttackWithMessage"/>.
	/// </summary>
	internal sealed class SprayAttackOptions {
		/// <summary>Whether the attacker held the single-segment modifier key.</summary>
		public readonly bool SingleSegment;
		/// <summary>Unpacked dual-can stripe pattern steps (<c>true</c> = secondary can).</summary>
		public readonly bool[] StripePattern;

		/// <summary>Initialises a decoded remote spray options payload.</summary>
		public SprayAttackOptions(bool singleSegment, bool[] stripePattern) {
			SingleSegment = singleSegment;
			StripePattern = stripePattern;
		}
	}

	private static readonly ConditionalWeakTable<AttackWithMessage, SprayAttackOptions> MessageOptions = new();

	private static float? _serverCanCapacityMultiplier;
	private static float? _serverSprayGunEfficiency;

	/// <summary>
	/// True while a remote <see cref="AttackWithMessage.Process"/> call is executing on the host,
	/// preventing local host keyboard state from bleeding onto remote players' attacks.
	/// </summary>
	internal static bool IsProcessingRemoteAttack { get; set; }

	/// <summary>
	/// Spray options scoped to the <see cref="AttackWithMessage.Process"/> call currently executing on the host.
	/// </summary>
	internal static SprayAttackOptions CurrentRemoteSprayOptions { get; set; }

	/// <summary>
	/// Returns the active paint can capacity multiplier, preferring server overrides when connected as a client.
	/// </summary>
	internal static float GetEffectiveCanCapacityMultiplier() {
		if (NetworkManager.IsClient && _serverCanCapacityMultiplier.HasValue) {
			return _serverCanCapacityMultiplier.Value;
		}

		return SprayerMkIIConfig.GetCanCapacityMultiplier();
	}

	/// <summary>
	/// Returns the active Spray Gun efficiency multiplier, preferring server overrides when connected as a client.
	/// </summary>
	internal static float GetEffectiveSprayGunEfficiency(float fallback = SprayerMkIIConfig.DefaultSprayGunEfficiency) {
		if (NetworkManager.IsClient && _serverSprayGunEfficiency.HasValue) {
			return _serverSprayGunEfficiency.Value;
		}

		return SprayerMkIIConfig.GetSprayGunEfficiency(fallback);
	}

	/// <summary>
	/// Applies sanitised server-authoritative multipliers received on join and refreshes prefabs.
	/// </summary>
	internal static void ApplyServerOverrides(float canCapacityMultiplier, float sprayGunEfficiency) {
		_serverCanCapacityMultiplier = SprayerMkIIConfig.SanitiseFloat(
			canCapacityMultiplier,
			SprayerMkIIConfig.MinCanCapacityMultiplier,
			SprayerMkIIConfig.MaxCanCapacityMultiplier,
			SprayerMkIIConfig.DefaultCanCapacityMultiplier
		);
		_serverSprayGunEfficiency = SprayerMkIIConfig.SanitiseFloat(
			sprayGunEfficiency,
			SprayerMkIIConfig.MinSprayGunEfficiency,
			SprayerMkIIConfig.MaxSprayGunEfficiency,
			SprayerMkIIConfig.DefaultSprayGunEfficiency
		);
		SprayGunPatches.RefreshSprayCans();
		SprayGunPatches.RefreshSprayGuns();
	}

	/// <summary>
	/// Clears server config overrides on disconnect or world unload and restores local prefab values.
	/// </summary>
	internal static void ClearServerOverrides() {
		var hadOverrides = _serverCanCapacityMultiplier.HasValue || _serverSprayGunEfficiency.HasValue;
		_serverCanCapacityMultiplier = null;
		_serverSprayGunEfficiency = null;
		IsProcessingRemoteAttack = false;
		CurrentRemoteSprayOptions = null;

		if (hadOverrides) {
			SprayGunPatches.RefreshSprayCans();
			SprayGunPatches.RefreshSprayGuns();
		}
	}

	/// <summary>
	/// Associates decoded spray options with <paramref name="message"/> until it is processed.
	/// </summary>
	internal static void AttachOptions(AttackWithMessage message, SprayAttackOptions options) {
		if (message == null || options == null) {
			return;
		}

		MessageOptions.Remove(message);
		MessageOptions.Add(message, options);
	}

	/// <summary>
	/// Retrieves decoded spray options attached to <paramref name="message"/>, if any.
	/// </summary>
	internal static bool TryGetOptions(AttackWithMessage message, out SprayAttackOptions options) {
		if (message == null) {
			options = null;
			return false;
		}

		return MessageOptions.TryGetValue(message, out options);
	}

	/// <summary>
	/// Appends spray modifier flags and stripe pattern bytes to an outgoing <see cref="AttackWithMessage"/>.
	/// </summary>
	internal static void WriteSprayAttackOptions(AttackWithMessage message, RocketBinaryWriter writer) {
		var activeSlot = Stationeers.ModKit.ThingLifetime.TryFindAlive(message.AttackParentId, out Thing parent)
			&& parent.Slots != null
			&& message.ActiveHandSlotId < parent.Slots.Count
			? parent.Slots[message.ActiveHandSlotId]
			: null;

		if (activeSlot?.Get() is not ISprayer) {
			writer.WriteByte(0);
			return;
		}

		SprayProtocolLogic.PackSprayOptions(
			SprayerMkIIConfig.IsSinglePaintModifierHeld(),
			SprayerMkIIConfig.GetStripePattern(),
			out var flags,
			out var len,
			out var bits
		);

		writer.WriteByte(flags);
		writer.WriteByte(len);
		writer.WriteUInt16(bits);
	}

	/// <summary>
	/// Reads trailing spray options from an incoming <see cref="AttackWithMessage"/> and attaches them.
	/// </summary>
	internal static void ReadSprayAttackOptions(AttackWithMessage message, RocketBinaryReader reader) {
		var flags = reader.ReadByte();
		if (!SprayProtocolLogic.HasSprayOptions(flags)) {
			return;
		}

		var rawLen = reader.ReadByte();
		var bits = reader.ReadUInt16();

		if (SprayProtocolLogic.TryUnpackSprayOptions(flags, rawLen, bits, out var singleSegment, out var pattern)) {
			AttachOptions(message, new SprayAttackOptions(singleSegment, pattern));
		}
	}
}

/// <summary>
/// Serialises, deserialises, and scopes per-attack spray options on <see cref="AttackWithMessage"/>.
/// </summary>
[HarmonyPatch]
internal static class AttackWithMessagePatches {
	/// <summary>Appends spray options to outgoing <see cref="AttackWithMessage"/> packets.</summary>
	[HarmonyPostfix]
	[HarmonyPatch(typeof(AttackWithMessage), nameof(AttackWithMessage.Serialize))]
	private static void SerializePostfix(AttackWithMessage __instance, RocketBinaryWriter writer) {
		SprayerMkIINetwork.WriteSprayAttackOptions(__instance, writer);
	}

	/// <summary>Reads trailing spray options from incoming <see cref="AttackWithMessage"/> packets.</summary>
	[HarmonyPostfix]
	[HarmonyPatch(typeof(AttackWithMessage), nameof(AttackWithMessage.Deserialize))]
	private static void DeserializePostfix(AttackWithMessage __instance, RocketBinaryReader reader) {
		SprayerMkIINetwork.ReadSprayAttackOptions(__instance, reader);
	}

	/// <summary>Captures previous remote attack scope so nested or failing message processing restores cleanly.</summary>
	private sealed class RemoteAttackScope {
		/// <summary>Previous <see cref="SprayerMkIINetwork.IsProcessingRemoteAttack"/> flag.</summary>
		public readonly bool WasRemote;
		/// <summary>Previous <see cref="SprayerMkIINetwork.CurrentRemoteSprayOptions"/> payload.</summary>
		public readonly SprayerMkIINetwork.SprayAttackOptions PreviousOptions;

		/// <summary>Initialises a saved remote-attack scope snapshot.</summary>
		public RemoteAttackScope(bool wasRemote, SprayerMkIINetwork.SprayAttackOptions previousOptions) {
			WasRemote = wasRemote;
			PreviousOptions = previousOptions;
		}
	}

	/// <summary>Pushes decoded remote spray options onto the active scope before <see cref="AttackWithMessage.Process"/>.</summary>
	[HarmonyPrefix]
	[HarmonyPatch(typeof(AttackWithMessage), nameof(AttackWithMessage.Process))]
	private static void ProcessPrefix(
		AttackWithMessage __instance,
		out RemoteAttackScope __state
	) {
		__state = new RemoteAttackScope(SprayerMkIINetwork.IsProcessingRemoteAttack, SprayerMkIINetwork.CurrentRemoteSprayOptions);
		SprayerMkIINetwork.IsProcessingRemoteAttack = true;
		SprayerMkIINetwork.CurrentRemoteSprayOptions = SprayerMkIINetwork.TryGetOptions(__instance, out var options)
			? options
			: null;
	}

	/// <summary>Restores the previous spray options scope after <see cref="AttackWithMessage.Process"/> completes or throws.</summary>
	[HarmonyFinalizer]
	[HarmonyPatch(typeof(AttackWithMessage), nameof(AttackWithMessage.Process))]
	private static Exception ProcessFinalizer(
		Exception __exception,
		RemoteAttackScope __state
	) {
		if (__state != null) {
			SprayerMkIINetwork.IsProcessingRemoteAttack = __state.WasRemote;
			SprayerMkIINetwork.CurrentRemoteSprayOptions = __state.PreviousOptions;
		}
		return __exception;
	}
}
