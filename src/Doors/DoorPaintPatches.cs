// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts;
using Assets.Scripts.Inventory;
using Assets.Scripts.Localization2;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.Objects.Structures;
using HarmonyLib;
using Stationeers.ModKit;

namespace SprayerMkII.Doors;

/// <summary>
/// Harmony hooks routing door spray attacks, save/load persistence, visual reapplication,
/// and destroy cleanup to the door painting subsystem.
/// </summary>
[HarmonyPatch]
internal static class DoorPaintPatches {
	/// <summary>Intercepts spray-painting on completed paintable doors for independent per-side/leaf painting.</summary>
	[HarmonyPrefix]
	[HarmonyPatch(typeof(Thing), nameof(Thing.AttackWith))]
	private static bool ThingAttackWithDoorPrefix(
		Thing __instance,
		Attack attack,
		bool doAction,
		ref Thing.DelayedActionInstance __result
	) {
		if (__instance is not Door door || !door.IsPaintable || door.HasColorState || !door.IsStructureCompleted) {
			return true;
		}

#pragma warning disable Harmony003
		if (attack.SourceItem is not ISprayer sprayer
			|| !SprayerMkIIApi.TryGetSprayCans(attack.SourceItem, out SprayCan primaryCan, out SprayCan secondaryCan)) {
			return true;
		}

		string blockedReason = DoorPaintExecutor.ValidateCans(door, primaryCan, secondaryCan);
		if (!string.IsNullOrEmpty(blockedReason)) {
			__result = InteractionHelper.DelayedActionFailure(ActionStrings.Paint, blockedReason, sprayer.TimeToUse());
			return false;
		}

		bool isBack = AttackInteractionHelper.IsFacingBackSide(door.transform, AttackInteractionHelper.ResolveAttackerPosition(attack));
		__result = DoorPaintExecutor.Execute(door, attack.SourceItem, sprayer, primaryCan, secondaryCan, isBack, doAction);
		return false;
#pragma warning restore Harmony003
	}

	/// <summary>Persists custom door paint channels inside the door's save states.</summary>
	[HarmonyPostfix]
	[HarmonyPatch(typeof(Door), nameof(Door.SerializeSave))]
	private static void DoorSerializeSavePostfix(Door __instance, ThingSaveData __result) =>
		DoorPaintStore.WriteToSaveData(__instance, __result);

	/// <summary>Restores custom door paint channels when a door is loaded from save data.</summary>
	[HarmonyPostfix]
	[HarmonyPatch(typeof(Door), nameof(Door.DeserializeSave))]
	private static void DoorDeserializeSavePostfix(Door __instance, ThingSaveData savedData) =>
		DoorPaintStore.ReadFromSaveData(__instance, savedData);

	/// <summary>Reapplies custom door paint after structure build-state visual updates.</summary>
	[HarmonyPostfix]
	[HarmonyPatch(typeof(Structure), nameof(Structure.UpdateStateVisualizer))]
	private static void StructureUpdateStateVisualizerPostfix(Structure __instance) => ReapplyIfPainted(__instance);

	/// <summary>Reapplies custom door paint after <see cref="Thing.SetCustomColor(bool)"/>.</summary>
	[HarmonyPostfix]
	[HarmonyPatch(typeof(Thing), nameof(Thing.SetCustomColor), typeof(bool))]
	private static void SetCustomColorBoolPostfix(Thing __instance) => ReapplyIfPainted(__instance);

	/// <summary>Reapplies custom door paint after <see cref="Thing.SetCustomColor(int, bool)"/>.</summary>
	[HarmonyPostfix]
	[HarmonyPatch(typeof(Thing), nameof(Thing.SetCustomColor), typeof(int), typeof(bool))]
	private static void SetCustomColorIntPostfix(Thing __instance) => ReapplyIfPainted(__instance);

	/// <summary>Reapplies custom door paint after <see cref="Thing.SetCustomColor(ColorSwatch)"/>.</summary>
	[HarmonyPostfix]
	[HarmonyPatch(typeof(Thing), nameof(Thing.SetCustomColor), typeof(ColorSwatch))]
	private static void SetCustomColorSwatchPostfix(Thing __instance) => ReapplyIfPainted(__instance);

	/// <summary>Removes custom paint state when a door is destroyed.</summary>
	[HarmonyPostfix]
	[HarmonyPatch(typeof(Thing), nameof(Thing.OnDestroy))]
	private static void ThingOnDestroyPostfix(Thing __instance) {
		if (__instance is Door door) {
			DoorPaintStore.Remove(door.ReferenceId);
		}
	}

	/// <summary>Reapplies custom per-side paint when <paramref name="thing"/> is a completed painted door.</summary>
	private static void ReapplyIfPainted(Thing thing) {
		if (thing is Door door && door.IsStructureCompleted && DoorPaintStore.HasCustomPaint(door.ReferenceId)) {
			DoorPaintVisuals.ApplyIfPainted(door);
		}
	}
}
