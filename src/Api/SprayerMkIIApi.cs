// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Items;
using Stationeers.PrefabKit;
using UnityEngine;

namespace SprayerMkII;

/// <summary>
/// Stable public extension facade for third-party mods integrating with Sprayer MkII.
/// All method signatures use standard BCL, Unity, and game types so external mods can either
/// reference <c>SprayerMkII.dll</c> directly or invoke these methods via reflection with no hard dependency.
/// </summary>
public static class SprayerMkIIApi {
	/// <summary>Monotonically increasing API version for reflection callers checking capability level.</summary>
	public const int ApiVersion = 2;

	/// <summary>Prefab name of the custom dual-can Spray Gun MkII.</summary>
	public const string MkIIPrefabName = MkIIPrefabFactory.PrefabName;

	/// <summary>Prefab hash of the custom dual-can Spray Gun MkII.</summary>
	public static int MkIIPrefabHash => MkIIPrefabFactory.PrefabHash;

	private static readonly object ValidatorLock = new();
	private static readonly Dictionary<string, Func<SprayCan, Thing, string>> CanValidators = new(StringComparer.Ordinal);

	/// <summary>Returns <c>true</c> if <paramref name="thing"/> is a Spray Gun MkII instance or prefab.</summary>
	public static bool IsMkII(Thing thing) =>
		thing != null && thing.PrefabHash == MkIIPrefabFactory.PrefabHash;

	/// <summary>
	/// Returns the secondary <see cref="SprayCan"/> loaded in <paramref name="gun"/>, or <c>null</c> if none is present.
	/// </summary>
	public static SprayCan GetSecondarySprayCan(SprayGun gun) =>
		gun.GetSecondarySprayCan();

	/// <summary>
	/// Resolves the primary and optional distinct secondary <see cref="SprayCan"/> from a <see cref="SprayGun"/>
	/// or hand-held <see cref="SprayCan"/>. When only the secondary bay holds a can, it is returned as
	/// <paramref name="primaryCan"/> and <paramref name="secondaryCan"/> is <c>null</c>.
	/// </summary>
	public static bool TryGetSprayCans(DynamicThing sourceItem, out SprayCan primaryCan, out SprayCan secondaryCan) {
		primaryCan = null;
		secondaryCan = null;

		if (sourceItem == null) {
			return false;
		}

		if (sourceItem is SprayGun gun) {
			primaryCan = gun.SprayCan;
			var secondary = gun.GetSecondarySprayCan();
			if (secondary != null && secondary != primaryCan) {
				secondaryCan = secondary;
			}
			return true;
		}

		if (sourceItem is SprayCan directCan) {
			primaryCan = directCan;
			return true;
		}

		return false;
	}

	/// <summary>
	/// Returns the effective Spray Gun efficiency multiplier for <paramref name="gun"/>,
	/// accounting for server multiplayer overrides and local configuration.
	/// </summary>
	public static float GetEffectiveEfficiency(SprayGun gun) =>
		gun != null ? MultiplayerSync.GetEffectiveSprayGunEfficiency(gun.Efficiency) : 1f;

	/// <summary>
	/// Returns <c>true</c> when the spray modifier key (single-segment / frame-paint modifier)
	/// is currently held locally, or was set on the active remote <c>AttackWithMessage</c> in multiplayer.
	/// </summary>
	public static bool IsSinglePaintModifierHeld() =>
		MultiplayerSync.IsProcessingRemoteAttack
			? MultiplayerSync.CurrentRemoteSprayOptions?.SingleSegment ?? false
			: !PrefabRegistryHelper.IsHeadless && SprayInputHelper.IsSinglePaintModifierHeld();

	/// <summary>
	/// Returns the configured local spray modifier <see cref="KeyCode"/>.
	/// </summary>
	public static KeyCode GetSinglePaintModifierKey() =>
		SprayerMkIIPlugin.GetSanitisedSinglePaintKey();

	/// <summary>
	/// Consumes one spray action from <paramref name="can"/> against <paramref name="target"/>,
	/// scaled by <paramref name="gun"/>'s effective efficiency when <paramref name="gun"/> is non-null.
	/// </summary>
	public static bool TryConsumeSprayCan(SprayGun gun, SprayCan can, Thing target) {
		if (can == null || can.IsEmpty) {
			return false;
		}

		var efficiency = gun != null ? MultiplayerSync.GetEffectiveSprayGunEfficiency(gun.Efficiency) : 1f;
		var cost = can.UseAmount / Mathf.Max(1f, efficiency);
		return can.OnUseItem(cost, target);
	}

	/// <summary>
	/// Registers a validation callback under a namespaced <paramref name="id"/> (e.g. <c>"signage:phosphor"</c>)
	/// that can block network spraying of a <see cref="SprayCan"/> onto a target <see cref="Thing"/>.
	/// Return <c>null</c> or empty to allow painting, or a user-facing failure reason string to block it.
	/// Re-registering an existing <paramref name="id"/> replaces the previous callback.
	/// </summary>
	public static bool RegisterCanValidator(string id, Func<SprayCan, Thing, string> validator) {
		if (string.IsNullOrWhiteSpace(id) || validator == null) {
			return false;
		}

		lock (ValidatorLock) {
			CanValidators[id] = validator;
		}
		return true;
	}

	/// <summary>
	/// Unregisters a previously registered can validator by its <paramref name="id"/>.
	/// </summary>
	public static bool UnregisterCanValidator(string id) {
		if (string.IsNullOrWhiteSpace(id)) {
			return false;
		}

		lock (ValidatorLock) {
			return CanValidators.Remove(id);
		}
	}

	/// <summary>
	/// Runs all registered can validators for <paramref name="can"/> against <paramref name="target"/>,
	/// returning the first non-empty failure reason or <c>null</c> if allowed.
	/// </summary>
	internal static string ValidateCanForTarget(SprayCan can, Thing target) {
		if (can == null || target == null) {
			return null;
		}

		KeyValuePair<string, Func<SprayCan, Thing, string>>[] snapshot;
		lock (ValidatorLock) {
			if (CanValidators.Count == 0) {
				return null;
			}
			snapshot = new KeyValuePair<string, Func<SprayCan, Thing, string>>[CanValidators.Count];
			var i = 0;
			foreach (var pair in CanValidators) {
				snapshot[i++] = pair;
			}
		}

		foreach (var entry in snapshot) {
			try {
				var reason = entry.Value(can, target);
				if (!string.IsNullOrEmpty(reason)) {
					return reason;
				}
			} catch (Exception ex) {
				SprayerMkIIPlugin.Log?.LogError($"Can validator '{entry.Key}' threw an exception: {ex}");
			}
		}

		return null;
	}

	/// <summary>Clears all registered external paint-can validators on plugin shutdown.</summary>
	internal static void Shutdown() {
		lock (ValidatorLock) {
			CanValidators.Clear();
		}
	}
}
