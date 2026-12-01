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
using Stationeers.ModKit.Networking;
using UnityEngine;

namespace SprayerMkII;

/// <summary>
/// Synchronises server-authoritative paint can capacity / Spray Gun efficiency to joining clients
/// via LaunchPadBooster's sectioned join stream, enforces major.minor version compatibility,
/// and attaches per-attack spray options (single-segment modifier + stripe pattern) to AttackWithMessage.
/// </summary>
internal static class MultiplayerSync {
	internal static void Register(Mod mod) {
		mod.Networking.Required = true;
		mod.Networking.VersionValidator = new MajorMinorVersionValidator(SprayerMkIIPlugin.PluginVersion);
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

	internal static SprayAttackOptions CurrentRemoteSprayOptions { get; set; }

	internal static float GetEffectiveCanCapacityMultiplier() {
		if (NetworkManager.IsClient && _serverCanCapacityMultiplier.HasValue) {
			return _serverCanCapacityMultiplier.Value;
		}

		return SprayerMkIIPlugin.GetSanitizedCanCapacityMultiplier();
	}

	internal static float GetEffectiveSprayGunEfficiency(float fallback = 6f) {
		if (NetworkManager.IsClient && _serverSprayGunEfficiency.HasValue) {
			return _serverSprayGunEfficiency.Value;
		}

		return SprayerMkIIPlugin.GetSanitizedSprayGunEfficiency(fallback);
	}

	internal static void ApplyServerOverrides(float canCapacityMultiplier, float sprayGunEfficiency) {
		_serverCanCapacityMultiplier = SprayerMkIIPlugin.SanitizeFloat(canCapacityMultiplier, 1f, 100f, 5f);
		_serverSprayGunEfficiency = SprayerMkIIPlugin.SanitizeFloat(sprayGunEfficiency, 1f, 32f, 6f);
		PrefabPatches.RefreshSprayCans();
		PrefabPatches.RefreshSprayGuns();
	}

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

	internal static void AttachOptions(AttackWithMessage message, SprayAttackOptions options) {
		if (message == null || options == null) {
			return;
		}

		MessageOptions.Remove(message);
		MessageOptions.Add(message, options);
	}

	internal static bool TryGetOptions(AttackWithMessage message, out SprayAttackOptions options) {
		if (message == null) {
			options = null;
			return false;
		}

		return MessageOptions.TryGetValue(message, out options);
	}

	internal static void WriteSprayAttackOptions(AttackWithMessage message, RocketBinaryWriter writer) {
		var parent = Thing.Find(message.AttackParentId);
		var activeSlot = parent?.Slots != null && message.ActiveHandSlotId < parent.Slots.Count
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

[HarmonyPatch(typeof(WorldManager), nameof(WorldManager.ClearWorld))]
internal static class WorldManagerClearWorldPatch {
	[HarmonyPostfix]
	private static void Postfix() {
		SprayerMkIIPlugin.Lifecycle.RunClearWorld(ex =>
			SprayerMkIIPlugin.Log?.LogError($"[{SprayerMkIIPlugin.PluginName}] ClearWorld callback failed: {ex}")
		);
	}
}

[HarmonyPatch(typeof(AttackWithMessage), nameof(AttackWithMessage.Serialize))]
internal static class AttackWithMessageSerializePatch {
	[HarmonyPostfix]
	private static void Postfix(AttackWithMessage __instance, RocketBinaryWriter writer) {
		MultiplayerSync.WriteSprayAttackOptions(__instance, writer);
	}
}

[HarmonyPatch(typeof(AttackWithMessage), nameof(AttackWithMessage.Deserialize))]
internal static class AttackWithMessageDeserializePatch {
	[HarmonyPostfix]
	private static void Postfix(AttackWithMessage __instance, RocketBinaryReader reader) {
		MultiplayerSync.ReadSprayAttackOptions(__instance, reader);
	}
}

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
