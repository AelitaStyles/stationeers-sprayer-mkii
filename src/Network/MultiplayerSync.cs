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
internal static class MultiplayerSync {
	/// <summary>
	/// Configures LaunchPadBooster multiplayer requirements, version validation, and join config sync.
	/// </summary>
	internal static void Register(Mod mod) {
		mod.Networking.Required = true;
		mod.Networking.VersionValidator = VersionValidators.SameMinor(mod);
		mod.Networking.JoinPrefixSerializer = new JoinConfigSerializer();
	}

	private sealed class JoinConfigSerializer : IJoinPrefixSerializer {
		public void SerializeJoinPrefix(RocketBinaryWriter writer) {
			writer.WriteSingle(SprayerMkIIPlugin.GetSanitizedCanCapacityMultiplier());
			writer.WriteSingle(SprayerMkIIPlugin.GetSanitizedSprayGunEfficiency());
		}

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
		public readonly bool SingleSegment;
		public readonly bool[] StripePattern;

		public SprayAttackOptions(bool singleSegment, bool[] stripePattern) {
			SingleSegment = singleSegment;
			StripePattern = stripePattern;
		}
	}

	private static readonly ConditionalWeakTable<AttackWithMessage, SprayAttackOptions> MessageOptions = new();

	private static float? _serverCanCapacityMultiplier;
	private static float? _serverSprayGunEfficiency;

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

		return SprayerMkIIPlugin.GetSanitizedCanCapacityMultiplier();
	}

	/// <summary>
	/// Returns the active Spray Gun efficiency multiplier, preferring server overrides when connected as a client.
	/// </summary>
	internal static float GetEffectiveSprayGunEfficiency(float fallback = 6f) {
		if (NetworkManager.IsClient && _serverSprayGunEfficiency.HasValue) {
			return _serverSprayGunEfficiency.Value;
		}

		return SprayerMkIIPlugin.GetSanitizedSprayGunEfficiency(fallback);
	}

	/// <summary>
	/// Applies sanitised server-authoritative multipliers received on join and refreshes prefabs.
	/// </summary>
	internal static void ApplyServerOverrides(float canCapacityMultiplier, float sprayGunEfficiency) {
		_serverCanCapacityMultiplier = SprayerMkIIPlugin.SanitizeFloat(canCapacityMultiplier, 1f, 100f, 5f);
		_serverSprayGunEfficiency = SprayerMkIIPlugin.SanitizeFloat(sprayGunEfficiency, 1f, 32f, 6f);
		PrefabPatches.RefreshSprayCans();
		PrefabPatches.RefreshSprayGuns();
	}

	/// <summary>
	/// Clears server config overrides on disconnect or world unload and restores local prefab values.
	/// </summary>
	internal static void ClearServerOverrides() {
		var hadOverrides = _serverCanCapacityMultiplier.HasValue || _serverSprayGunEfficiency.HasValue;
		_serverCanCapacityMultiplier = null;
		_serverSprayGunEfficiency = null;
		CurrentRemoteSprayOptions = null;

		if (hadOverrides) {
			PrefabPatches.RefreshSprayCans();
			PrefabPatches.RefreshSprayGuns();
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
		var parent = Thing.Find(message.AttackParentId);
		var activeSlot = parent?.Slots != null
			&& message.ActiveHandSlotId >= 0
			&& message.ActiveHandSlotId < parent.Slots.Count
			? parent.Slots[message.ActiveHandSlotId]
			: null;

		if (activeSlot?.Get() is not SprayGun) {
			writer.WriteByte(0);
			return;
		}

		SprayProtocolLogic.PackSprayOptions(
			SprayInputHelper.IsSinglePaintModifierHeld(),
			SprayPatches.GetStripePattern(),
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
/// Appends spray options to outgoing <see cref="AttackWithMessage"/> packets.
/// </summary>
[HarmonyPatch(typeof(AttackWithMessage), nameof(AttackWithMessage.Serialize))]
internal static class AttackWithMessageSerializePatch {
	[HarmonyPostfix]
	private static void Postfix(AttackWithMessage __instance, RocketBinaryWriter writer) {
		MultiplayerSync.WriteSprayAttackOptions(__instance, writer);
	}
}

/// <summary>
/// Reads trailing spray options from incoming <see cref="AttackWithMessage"/> packets.
/// </summary>
[HarmonyPatch(typeof(AttackWithMessage), nameof(AttackWithMessage.Deserialize))]
internal static class AttackWithMessageDeserializePatch {
	[HarmonyPostfix]
	private static void Postfix(AttackWithMessage __instance, RocketBinaryReader reader) {
		MultiplayerSync.ReadSprayAttackOptions(__instance, reader);
	}
}

/// <summary>
/// Scopes decoded remote spray options for the duration of <see cref="AttackWithMessage.Process"/>.
/// </summary>
[HarmonyPatch(typeof(AttackWithMessage), nameof(AttackWithMessage.Process))]
internal static class AttackWithMessageProcessPatch {
	[HarmonyPrefix]
	private static void Prefix(AttackWithMessage __instance) {
		MultiplayerSync.CurrentRemoteSprayOptions = MultiplayerSync.TryGetOptions(__instance, out var options)
			? options
			: null;
	}

	[HarmonyFinalizer]
	private static Exception Finalizer(Exception __exception) {
		MultiplayerSync.CurrentRemoteSprayOptions = null;
		return __exception;
	}
}
