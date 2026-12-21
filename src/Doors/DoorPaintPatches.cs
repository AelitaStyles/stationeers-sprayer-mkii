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
using UnityEngine;

namespace SprayerMkII.Doors;

/// <summary>
/// Intercepts spray-painting on <see cref="Door"/> structures to paint the facing side independently,
/// mapping primary paint to the wall/frame and optional secondary paint (Sprayer MkII) to the door leaves.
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
		if (__instance is not Door door || !door.IsPaintable || !door.IsStructureCompleted) {
			return true;
		}

#pragma warning disable Harmony003
		if (attack.SourceItem is not ISprayer sprayer
			|| !SprayerMkIIApi.TryGetSprayCans(attack.SourceItem, out SprayCan primaryCan, out SprayCan secondaryCan)) {
			return true;
		}

		string primaryBlock = SprayerMkIIApi.ValidateCanForTarget(primaryCan, door);
		string secondaryBlock = SprayerMkIIApi.ValidateCanForTarget(secondaryCan, door);
		if (!string.IsNullOrEmpty(primaryBlock) || !string.IsNullOrEmpty(secondaryBlock)) {
			__result = InteractionHelper.DelayedActionFailure(
				ActionStrings.Paint,
				!string.IsNullOrEmpty(primaryBlock) ? primaryBlock : secondaryBlock,
				sprayer.TimeToUse()
			);
			return false;
		}

		bool isBack = AttackInteractionHelper.IsFacingBackSide(door.transform, AttackInteractionHelper.ResolveAttackerPosition(attack));
		__result = ExecuteDoorPaint(door, attack.SourceItem, sprayer, primaryCan, secondaryCan, isBack, doAction);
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

	private static void ReapplyIfPainted(Thing thing) {
		if (thing is Door door && DoorPaintStore.HasCustomPaint(door.ReferenceId)) {
			DoorPaintVisuals.ApplyIfPainted(door);
		}
	}

	private static Thing.DelayedActionInstance ExecuteDoorPaint(
		Door door,
		DynamicThing sourceItem,
		ISprayer sprayer,
		SprayCan primaryCan,
		SprayCan secondaryCan,
		bool isBack,
		bool doAction
	) {
		int secondarySwatch = secondaryCan != null && !secondaryCan.IsEmpty ? AttackInteractionHelper.GetCanSwatchIndex(secondaryCan) : -1;
		bool hasSecondary = secondarySwatch >= 0;
		string label = ResolveActionLabel(isBack, hasSecondary);
		var action = new Thing.DelayedActionInstance {
			Duration = sprayer.TimeToUse(),
			ActionMessage = label
		};

		if (TryFailBasicChecks(action, sourceItem, sprayer)) {
			return action;
		}

		int wallSwatch = AttackInteractionHelper.GetCanSwatchIndex(primaryCan);
		int doorSwatch = hasSecondary ? secondarySwatch : wallSwatch;
		if (wallSwatch < 0) {
			return action.Fail(GameStrings.NotEnoughSprayPaint, sprayer.ToTooltip());
		}

		int vanillaColor = AttackInteractionHelper.GetVanillaColorIndex(door);
		DoorPaintState current = DoorPaintStore.Get(door.ReferenceId);
		ResolveSideColors(current, vanillaColor, isBack, out int curWall, out int curDoor);

		bool wallMatches = curWall == wallSwatch;
		bool doorMatches = curDoor == doorSwatch;
		if (wallMatches && doorMatches) {
			return action.Fail(GameStrings.CantPaintSameColour);
		}

		if (doAction && GameManager.RunSimulation) {
			ConsumeDoorPaintCans(door, sourceItem as SprayGun, sprayer, secondaryCan, hasSecondary, wallMatches, doorMatches);
			DoorPaintState updated = current.WithSidePainted(isBack, wallSwatch, doorSwatch, vanillaColor);
			DoorPaintStore.Set(door, updated, broadcast: true);
		}
		return action;
	}

	private static void ResolveSideColors(in DoorPaintState current, int vanillaColor, bool isBack, out int curWall, out int curDoor) {
		current.Resolve(vanillaColor, out int fw, out int fd, out int bw, out int bd);
		curWall = isBack ? bw : fw;
		curDoor = isBack ? bd : fd;
	}

	private static void ConsumeDoorPaintCans(
		Door door,
		SprayGun gun,
		ISprayer sprayer,
		SprayCan secondaryCan,
		bool hasSecondary,
		bool wallMatches,
		bool doorMatches
	) {
		if (!wallMatches || !hasSecondary) {
			sprayer.OnUseItem(sprayer.GetUseAmount(), door);
		}
		if (hasSecondary && !doorMatches) {
			SprayerMkIIApi.TryConsumeSprayCan(gun, secondaryCan, door);
		}
	}

	private static bool TryFailBasicChecks(Thing.DelayedActionInstance action, DynamicThing sourceItem, ISprayer sprayer) {
		if (sourceItem is Tool { OnOff: false } tool) {
			action.Fail(GameStrings.CannotUseWhenNotOn, tool.ToTooltip());
			return true;
		}
		if (sprayer.IsEmpty) {
			action.Fail(GameStrings.NotEnoughSprayPaint, sprayer.ToTooltip());
			return true;
		}
		return false;
	}

	private static string ResolveActionLabel(bool isBack, bool hasSecondary) {
		if (hasSecondary) {
			return isBack ? "Paint Back (Wall/Door)" : "Paint Front (Wall/Door)";
		}
		return isBack ? "Paint Back" : "Paint Front";
	}
}
