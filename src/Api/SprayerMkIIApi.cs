// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Items;
using UnityEngine;

namespace SprayerMkII;

/// <summary>
/// Stable public extension facade for third-party mods integrating with Sprayer MkII.
/// All method signatures use standard BCL, Unity, and game types so external mods can either
/// reference <c>SprayerMkII.dll</c> directly or invoke these methods via reflection with no hard dependency.
/// </summary>
public static class SprayerMkIIApi {
	/// <summary>Monotonically increasing API version for reflection callers checking capability level.</summary>
	public const int ApiVersion = 4;

	/// <summary>Prefab name of the custom dual-can Spray Gun MkII.</summary>
	public const string MkIIPrefabName = MkIIPrefabFactory.PrefabName;

	/// <summary>Prefab hash of the custom dual-can Spray Gun MkII.</summary>
	public static int MkIIPrefabHash => MkIIPrefabFactory.PrefabHash;

	private static readonly object ValidatorLock = new();
	private static readonly Dictionary<string, Func<SprayCan, Thing, string>> CanValidators = new(StringComparer.Ordinal);
	private static readonly Dictionary<string, Func<Thing, Material>> FurniturePrimaryOverrides = new(StringComparer.Ordinal);
	private static readonly Dictionary<string, Func<Thing, Material>> FurnitureSecondaryOverrides = new(StringComparer.Ordinal);
	private static readonly Dictionary<string, Action<Thing>> FurniturePaintListeners = new(StringComparer.Ordinal);
	private static readonly Dictionary<string, Action<Thing>> FurnitureSecondaryPaintListeners = new(StringComparer.Ordinal);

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
		gun != null ? SprayerMkIINetwork.GetEffectiveSprayGunEfficiency(gun.Efficiency) : 1f;

	/// <summary>
	/// Returns <c>true</c> when the spray modifier key (single-segment / frame-paint modifier)
	/// is currently held locally, or was set on the active remote <c>AttackWithMessage</c> in multiplayer.
	/// </summary>
	public static bool IsSinglePaintModifierHeld() =>
		SprayerMkIINetwork.IsProcessingRemoteAttack
			? SprayerMkIINetwork.CurrentRemoteSprayOptions?.SingleSegment ?? false
			: SprayerMkIIConfig.IsSinglePaintModifierHeld();

	/// <summary>
	/// Returns the configured local spray modifier <see cref="KeyCode"/>.
	/// </summary>
	public static KeyCode GetSinglePaintModifierKey() =>
		SprayerMkIIConfig.GetSinglePaintModifierKey();

	/// <summary>
	/// Consumes one spray action from <paramref name="can"/> against <paramref name="target"/>,
	/// scaled by <paramref name="gun"/>'s effective efficiency when <paramref name="gun"/> is non-null.
	/// </summary>
	public static bool TryConsumeSprayCan(SprayGun gun, SprayCan can, Thing target) {
		if (can == null || can.IsEmpty) {
			return false;
		}

		var efficiency = gun != null ? SprayerMkIINetwork.GetEffectiveSprayGunEfficiency(gun.Efficiency) : 1f;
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

	/// <summary>
	/// Registers a callback under <paramref name="id"/> (e.g. <c>"cozy-living:table-wood"</c>) that can
	/// supply an override <see cref="Material"/> for a supported furniture structure's primary surface
	/// (such as a wood tabletop) while preserving Sprayer MkII's secondary frame paint.
	/// </summary>
	public static bool RegisterFurniturePrimaryOverride(string id, Func<Thing, Material> resolver) {
		if (string.IsNullOrWhiteSpace(id) || resolver == null) {
			return false;
		}

		lock (ValidatorLock) {
			FurniturePrimaryOverrides[id] = resolver;
		}
		return true;
	}

	/// <summary>Unregisters a previously registered furniture primary surface override.</summary>
	public static bool UnregisterFurniturePrimaryOverride(string id) {
		if (string.IsNullOrWhiteSpace(id)) {
			return false;
		}

		lock (ValidatorLock) {
			return FurniturePrimaryOverrides.Remove(id);
		}
	}

	/// <summary>
	/// Registers a callback under <paramref name="id"/> (e.g. <c>"cozy-living:furniture-frame-wood"</c>)
	/// that can supply an override <see cref="Material"/> for a supported furniture structure's secondary
	/// frame or base surface (such as a wooden sofa or bed frame) while preserving primary paint.
	/// </summary>
	public static bool RegisterFurnitureSecondaryOverride(string id, Func<Thing, Material> resolver) {
		if (string.IsNullOrWhiteSpace(id) || resolver == null) {
			return false;
		}

		lock (ValidatorLock) {
			FurnitureSecondaryOverrides[id] = resolver;
		}
		return true;
	}

	/// <summary>Unregisters a previously registered furniture secondary frame override.</summary>
	public static bool UnregisterFurnitureSecondaryOverride(string id) {
		if (string.IsNullOrWhiteSpace(id)) {
			return false;
		}

		lock (ValidatorLock) {
			return FurnitureSecondaryOverrides.Remove(id);
		}
	}

	/// <summary>
	/// Registers a listener under <paramref name="id"/> invoked on the simulation authority whenever
	/// a supported furniture piece's primary surface is painted over, allowing external surface mods
	/// (e.g. Cozy Living wood tabletops) to clear their override.
	/// </summary>
	public static bool RegisterFurniturePaintListener(string id, Action<Thing> listener) {
		if (string.IsNullOrWhiteSpace(id) || listener == null) {
			return false;
		}

		lock (ValidatorLock) {
			FurniturePaintListeners[id] = listener;
		}
		return true;
	}

	/// <summary>Unregisters a previously registered furniture paint listener.</summary>
	public static bool UnregisterFurniturePaintListener(string id) {
		if (string.IsNullOrWhiteSpace(id)) {
			return false;
		}

		lock (ValidatorLock) {
			return FurniturePaintListeners.Remove(id);
		}
	}

	/// <summary>
	/// Registers a listener under <paramref name="id"/> invoked on the simulation authority whenever
	/// a supported furniture piece's secondary frame/base is painted over via dual-can spraying.
	/// </summary>
	public static bool RegisterFurnitureSecondaryPaintListener(string id, Action<Thing> listener) {
		if (string.IsNullOrWhiteSpace(id) || listener == null) {
			return false;
		}

		lock (ValidatorLock) {
			FurnitureSecondaryPaintListeners[id] = listener;
		}
		return true;
	}

	/// <summary>Unregisters a previously registered furniture secondary paint listener.</summary>
	public static bool UnregisterFurnitureSecondaryPaintListener(string id) {
		if (string.IsNullOrWhiteSpace(id)) {
			return false;
		}

		lock (ValidatorLock) {
			return FurnitureSecondaryPaintListeners.Remove(id);
		}
	}

	/// <summary>
	/// Refreshes Sprayer MkII's live furniture visuals for <paramref name="thing"/> after an external
	/// surface override (such as a tabletop wood finish) is applied, changed, or removed.
	/// </summary>
	public static void NotifyFurnitureVisualsChanged(Thing thing) {
		if (thing is Structure furniture && FurniturePaintCatalog.IsSupportedFurniture(furniture)) {
			FurniturePaintVisuals.Refresh(furniture);
		}
	}

	/// <summary>Resolves the first non-null external primary surface material override for <paramref name="target"/>.</summary>
	internal static Material ResolveFurniturePrimaryOverride(Thing target) =>
		ResolveMaterialOverride(FurniturePrimaryOverrides, target, "primary");

	/// <summary>Resolves the first non-null external secondary frame material override for <paramref name="target"/>.</summary>
	internal static Material ResolveFurnitureSecondaryOverride(Thing target) =>
		ResolveMaterialOverride(FurnitureSecondaryOverrides, target, "secondary");

	/// <summary>Notifies registered external surface listeners that <paramref name="target"/>'s primary surface was painted.</summary>
	internal static void NotifyFurniturePainted(Thing target) =>
		NotifyListeners(FurniturePaintListeners, target, "primary");

	/// <summary>Notifies registered external surface listeners that <paramref name="target"/>'s secondary frame was painted.</summary>
	internal static void NotifyFurnitureSecondaryPainted(Thing target) =>
		NotifyListeners(FurnitureSecondaryPaintListeners, target, "secondary");

	private static Material ResolveMaterialOverride(
		Dictionary<string, Func<Thing, Material>> registry,
		Thing target,
		string channel
	) {
		if (target == null) {
			return null;
		}

		KeyValuePair<string, Func<Thing, Material>>[] snapshot;
		lock (ValidatorLock) {
			if (registry.Count == 0) {
				return null;
			}
			snapshot = new KeyValuePair<string, Func<Thing, Material>>[registry.Count];
			int i = 0;
			foreach (KeyValuePair<string, Func<Thing, Material>> pair in registry) {
				snapshot[i++] = pair;
			}
		}

		for (int i = 0; i < snapshot.Length; i++) {
			try {
				Material mat = snapshot[i].Value(target);
				if (mat != null) {
					return mat;
				}
			} catch (Exception ex) {
				SprayerMkIIPlugin.Log?.LogError($"Furniture {channel} override '{snapshot[i].Key}' threw an exception: {ex}");
			}
		}
		return null;
	}

	private static void NotifyListeners(
		Dictionary<string, Action<Thing>> registry,
		Thing target,
		string channel
	) {
		if (target == null) {
			return;
		}

		KeyValuePair<string, Action<Thing>>[] snapshot;
		lock (ValidatorLock) {
			if (registry.Count == 0) {
				return;
			}
			snapshot = new KeyValuePair<string, Action<Thing>>[registry.Count];
			int i = 0;
			foreach (KeyValuePair<string, Action<Thing>> pair in registry) {
				snapshot[i++] = pair;
			}
		}

		for (int i = 0; i < snapshot.Length; i++) {
			try {
				snapshot[i].Value(target);
			} catch (Exception ex) {
				SprayerMkIIPlugin.Log?.LogError($"Furniture {channel} paint listener '{snapshot[i].Key}' threw an exception: {ex}");
			}
		}
	}

	/// <summary>Clears all registered external paint-can validators and furniture hooks on plugin shutdown.</summary>
	internal static void Shutdown() {
		lock (ValidatorLock) {
			CanValidators.Clear();
			FurniturePrimaryOverrides.Clear();
			FurnitureSecondaryOverrides.Clear();
			FurniturePaintListeners.Clear();
			FurnitureSecondaryPaintListeners.Clear();
		}
	}
}
