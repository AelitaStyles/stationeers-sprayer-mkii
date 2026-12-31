// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System.Collections.Generic;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Items;
using HarmonyLib;
using UnityEngine;

namespace SprayerMkII;

/// <summary>
/// Scales spray paint can capacity and applies configured Spray Gun efficiency on prefab load.
/// </summary>
[HarmonyPatch(typeof(Thing), nameof(Thing.OnPrefabLoad))]
internal static class SprayGunPatches {
	/// <summary>Slot string key for the Spray Gun MkII primary paint bay.</summary>
	internal const string PrimarySlotKey = "PrimaryPaint";
	/// <summary>Slot string key for the Spray Gun MkII secondary paint bay.</summary>
	internal const string SecondarySlotKey = "SecondaryPaint";
	/// <summary>Localised display label for the primary paint bay.</summary>
	internal const string PrimarySlotDisplayName = "Primary Paint";
	/// <summary>Localised display label for the secondary paint bay.</summary>
	internal const string SecondarySlotDisplayName = "Secondary Paint";

	private static readonly Dictionary<int, float> BaseCanCapacities = new();
	private static readonly List<SprayCan> CanPrefabs = new();
	private static readonly List<SprayGun> GunPrefabs = new();

	/// <summary>
	/// Clears cached prefab references on <see cref="Prefab.Clear"/> while preserving base capacities.
	/// </summary>
	internal static void Reset() {
		CanPrefabs.Clear();
		GunPrefabs.Clear();
	}

	/// <summary>Applies configured capacity or efficiency scaling whenever a SprayCan or SprayGun prefab loads.</summary>
	[HarmonyPostfix]
	private static void Postfix(Thing __instance) {
		if (__instance is SprayCan can) {
			ApplyCanCapacity(can);
		} else if (__instance is SprayGun gun) {
			ApplyGunEfficiency(gun);
		}
	}

	/// <summary>
	/// Reapplies the effective capacity multiplier to all loaded spray paint can prefabs.
	/// </summary>
	internal static void RefreshSprayCans() {
		for (int i = 0; i < CanPrefabs.Count; i++) {
			SprayCan can = CanPrefabs[i];
			if (can != null) {
				ApplyCanCapacity(can);
			}
		}
	}

	/// <summary>
	/// Reapplies the effective efficiency multiplier to all loaded Spray Gun prefabs.
	/// </summary>
	internal static void RefreshSprayGuns() {
		for (int i = 0; i < GunPrefabs.Count; i++) {
			SprayGun gun = GunPrefabs[i];
			if (gun != null) {
				ApplyGunEfficiency(gun);
			}
		}
	}

	/// <summary>Scales a spray paint can prefab's maximum and initial quantity from its recorded vanilla base.</summary>
	private static void ApplyCanCapacity(SprayCan can) {
		if (!BaseCanCapacities.TryGetValue(can.PrefabHash, out var baseMax)) {
			baseMax = can.MaxQuantity;
			BaseCanCapacities[can.PrefabHash] = baseMax;
		}
		if (!CanPrefabs.Contains(can)) {
			CanPrefabs.Add(can);
		}

		var multiplier = SprayerMkIINetwork.GetEffectiveCanCapacityMultiplier();
		var scaledMax = Mathf.Max(baseMax, baseMax * multiplier);

		can.MaxQuantity = scaledMax;
		can.quantity = scaledMax;
	}

	/// <summary>
	/// Sets configured efficiency and copies missing spray audio keys onto a Spray Gun prefab.
	/// </summary>
	internal static void ApplyGunEfficiency(SprayGun gun) {
		if (gun == null) {
			return;
		}
		if (!GunPrefabs.Contains(gun)) {
			GunPrefabs.Add(gun);
		}

		gun.Efficiency = SprayerMkIINetwork.GetEffectiveSprayGunEfficiency();

		// Copy spray audio from a standard paint can so network spraying plays sound while active.
		var templateCan = Prefab.Find<SprayCan>("ItemSprayCanWhite");
		if (templateCan != null) {
			if (string.IsNullOrEmpty(gun.UsingSound) && !string.IsNullOrEmpty(templateCan.UsingSound)) {
				gun.UsingSound = templateCan.UsingSound;
			}
			if (string.IsNullOrEmpty(gun.UseCompleteSound) && !string.IsNullOrEmpty(templateCan.UseCompleteSound)) {
				gun.UseCompleteSound = templateCan.UseCompleteSound;
			}
		}
	}

	/// <summary>
	/// Returns the <see cref="SprayCan"/> in <paramref name="gun"/>'s secondary slot, or <c>null</c>.
	/// </summary>
	internal static SprayCan GetSecondarySprayCan(this SprayGun gun) {
		if (gun == null || gun.Slots == null) {
			return null;
		}

		foreach (var slot in gun.Slots) {
			if (slot != null && slot.StringKey == SecondarySlotKey) {
				return slot.Get<SprayCan>();
			}
		}

		return null;
	}
}

/// <summary>
/// Falls back to the secondary paint can only when the primary slot has no can at all,
/// so a lone can in either slot works while an empty primary can still blocks painting.
/// </summary>
[HarmonyPatch(typeof(SprayGun), nameof(SprayGun.SprayCan), MethodType.Getter)]
internal static class SprayGunSprayCanPatch {
	/// <summary>Returns the secondary paint can when the primary slot holds no can.</summary>
	[HarmonyPostfix]
	private static void Postfix(SprayGun __instance, ref SprayCan __result) {
		if (__result != null || __instance == null) {
			return;
		}

		var secondary = __instance.GetSecondarySprayCan();
		if (secondary != null) {
			__result = secondary;
		}
	}
}

/// <summary>
/// Vanilla SprayGun.GetUseAmount() divides by Efficiency once, and SprayGun.OnUseItem()
/// divides by Efficiency a second time. Skip the duplicate division so Efficiency matches config.
/// </summary>
[HarmonyPatch(typeof(SprayGun), nameof(SprayGun.OnUseItem))]
internal static class SprayGunOnUseItemPatch {
	/// <summary>Consumes paint directly from the active can without vanilla's second Efficiency division.</summary>
	[HarmonyPrefix]
	private static bool Prefix(SprayGun __instance, float quantity, Thing useOnThing, ref bool __result) {
		if (__instance == null) {
			__result = false;
			return false;
		}

		var can = __instance.IsOperable ? __instance.SprayCan : null;
		__result = can != null && can.OnUseItem(quantity, useOnThing);
		return false;
	}
}
