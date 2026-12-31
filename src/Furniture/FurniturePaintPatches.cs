// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts;
using Assets.Scripts.Inventory;
using Assets.Scripts.Localization2;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Items;
using HarmonyLib;
using Stationeers.ModKit;

namespace SprayerMkII;

/// <summary>
/// Harmony hooks routing furniture spray attacks, save/load persistence, visual reapplication,
/// and destroy cleanup to the furniture painting subsystem.
/// </summary>
[HarmonyPatch]
internal static class FurniturePaintPatches {
	/// <summary>
	/// Intercepts dual-can Spray Gun MkII painting on supported seats, beds, and tables, and
	/// resets custom two-tone or wood-override furniture cleanly when sprayed with a single can.
	/// </summary>
	[HarmonyPrefix]
	[HarmonyPatch(typeof(Thing), nameof(Thing.AttackWith))]
	private static bool ThingAttackWithFurniturePrefix(
		Thing __instance,
		Attack attack,
		bool doAction,
		ref Thing.DelayedActionInstance __result
	) {
		if (!TryGetPaintableFurniture(__instance, out Structure furniture, out FurnitureKind kind)) {
			return true;
		}

#pragma warning disable Harmony003
		if (attack.SourceItem is not ISprayer sprayer
			|| !SprayerMkIIApi.TryGetSprayCans(attack.SourceItem, out SprayCan primaryCan, out SprayCan secondaryCan)) {
			return true;
		}

		if (!TryBuildSprayAction(furniture, kind, attack.SourceItem, sprayer, primaryCan, secondaryCan, doAction, out Thing.DelayedActionInstance action)) {
			return true;
		}

		__result = action;
		return false;
#pragma warning restore Harmony003
	}

	private static bool TryGetPaintableFurniture(Thing thing, out Structure furniture, out FurnitureKind kind) {
		furniture = thing as Structure;
		if (furniture == null || !furniture.IsPaintable || furniture.HasColorState || !furniture.IsStructureCompleted) {
			kind = FurnitureKind.None;
			return false;
		}
		kind = FurniturePaintCatalog.Classify(furniture);
		return kind != FurnitureKind.None;
	}

	private static bool TryBuildSprayAction(
		Structure furniture,
		FurnitureKind kind,
		DynamicThing sourceItem,
		ISprayer sprayer,
		SprayCan primaryCan,
		SprayCan secondaryCan,
		bool doAction,
		out Thing.DelayedActionInstance action
	) {
		bool hasTwoCans = secondaryCan != null && FurniturePaintCatalog.SupportsTwoTonePainting(furniture);
		bool hasCustomState = FurniturePaintStore.HasCustomPaint(furniture.ReferenceId);
		bool hasExternalOverride = kind == FurnitureKind.Table
			&& SprayerMkIIApi.ResolveFurniturePrimaryOverride(furniture) != null;

		if (!hasTwoCans && !hasCustomState && !hasExternalOverride) {
			action = null;
			return false;
		}

		string blockedReason = FurniturePaintExecutor.ValidateCans(furniture, primaryCan, hasTwoCans ? secondaryCan : null);
		if (!string.IsNullOrEmpty(blockedReason)) {
			action = InteractionHelper.DelayedActionFailure(ActionStrings.Paint, blockedReason, sprayer.TimeToUse());
			return true;
		}

		action = hasTwoCans
			? FurniturePaintExecutor.ExecuteDual(furniture, kind, sourceItem, sprayer, primaryCan, secondaryCan, doAction)
			: FurniturePaintExecutor.ExecuteSingleReset(furniture, sourceItem, sprayer, primaryCan, doAction);
		return true;
	}

	/// <summary>Persists custom furniture paint channels inside <see cref="ThingSaveData.States"/>.</summary>
	[HarmonyPostfix]
	[HarmonyPatch(typeof(Thing), nameof(Thing.InitialiseSaveData))]
	private static void ThingInitialiseSaveDataPostfix(Thing __instance, ref ThingSaveData savedData) {
		if (savedData != null && __instance is Structure furniture && FurniturePaintCatalog.IsSupportedFurniture(furniture)) {
			FurniturePaintStore.WriteToSaveData(furniture, savedData);
		}
	}

	/// <summary>Restores custom furniture paint channels when a furniture structure loads from save data.</summary>
	[HarmonyPostfix]
	[HarmonyPatch(typeof(Thing), nameof(Thing.DeserializeSave))]
	private static void ThingDeserializeSavePostfix(Thing __instance, ThingSaveData saveData) {
		if (saveData != null && __instance is Structure furniture && FurniturePaintCatalog.IsSupportedFurniture(furniture)) {
			FurniturePaintStore.ReadFromSaveData(furniture, saveData);
		}
	}

	/// <summary>Refreshes furniture paint or external wood overrides once world loading completes.</summary>
	[HarmonyPostfix]
	[HarmonyPatch(typeof(Thing), nameof(Thing.OnFinishedLoad))]
	private static void ThingOnFinishedLoadPostfix(Thing __instance) => ReapplyIfNeeded(__instance);

	/// <summary>Reapplies furniture paint or external wood overrides after build-state visual updates.</summary>
	[HarmonyPostfix]
	[HarmonyPatch(typeof(Structure), nameof(Structure.UpdateStateVisualizer))]
	private static void StructureUpdateStateVisualizerPostfix(Structure __instance) => ReapplyIfNeeded(__instance);

	/// <summary>Removes custom furniture paint state when a structure is destroyed.</summary>
	[HarmonyPostfix]
	[HarmonyPatch(typeof(Thing), nameof(Thing.OnDestroy))]
	private static void ThingOnDestroyPostfix(Thing __instance) {
		if (__instance is Structure furniture && FurniturePaintCatalog.IsSupportedFurniture(furniture)) {
			FurniturePaintStore.Remove(furniture.ReferenceId);
		}
	}

	/// <summary>Reapplies custom furniture paint or tabletop/frame overrides when <paramref name="thing"/> is a completed supported piece.</summary>
	internal static void ReapplyIfNeeded(Thing thing) {
		if (thing is not Structure furniture || !furniture.IsStructureCompleted) {
			return;
		}
		FurnitureKind kind = FurniturePaintCatalog.Classify(furniture);
		if (kind == FurnitureKind.None) {
			return;
		}
		if (FurniturePaintStore.HasCustomPaint(furniture.ReferenceId)
			|| (kind == FurnitureKind.Table && SprayerMkIIApi.ResolveFurniturePrimaryOverride(furniture) != null)
			|| (FurniturePaintCatalog.SupportsTwoTonePainting(furniture) && SprayerMkIIApi.ResolveFurnitureSecondaryOverride(furniture) != null)) {
			FurniturePaintVisuals.Refresh(furniture);
		}
	}
}
