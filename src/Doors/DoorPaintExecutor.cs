// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System.Text;
using Assets.Scripts;
using Assets.Scripts.Localization2;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.Objects.Structures;
using Stationeers.ModKit;

namespace SprayerMkII.Doors;

/// <summary>
/// Validates spray cans, builds tooltips, consumes paint, and applies independent front/back
/// wall and door-leaf colours on completed <see cref="Door"/> structures.
/// </summary>
internal static class DoorPaintExecutor {
	/// <summary>Validates spray cans for a door target, returning the first failure message or <c>null</c>.</summary>
	internal static string ValidateCans(Door door, SprayCan primaryCan, SprayCan secondaryCan) {
		string primaryBlock = SprayerMkIIApi.ValidateCanForTarget(primaryCan, door);
		if (!string.IsNullOrEmpty(primaryBlock)) {
			return primaryBlock;
		}
		return SprayerMkIIApi.ValidateCanForTarget(secondaryCan, door);
	}

	/// <summary>
	/// Evaluates a door spray action, builds hover tooltips, and consumes paint plus applies state when
	/// <paramref name="doAction"/> is <c>true</c> on the simulation authority.
	/// </summary>
	internal static Thing.DelayedActionInstance Execute(
		Door door,
		DynamicThing sourceItem,
		ISprayer sprayer,
		SprayCan primaryCan,
		SprayCan secondaryCan,
		bool isBack,
		bool doAction
	) {
		int secondarySwatch = secondaryCan != null ? AttackInteractionHelper.GetCanSwatchIndex(secondaryCan) : -1;
		bool hasSecondary = secondarySwatch >= 0;

		var action = new Thing.DelayedActionInstance {
			Duration = sprayer.TimeToUse(),
			ActionMessage = ResolveActionLabel(isBack, hasSecondary)
		};

		if (TryFailBasicChecks(action, sourceItem, sprayer, secondaryCan)) {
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

		if (curWall == wallSwatch && curDoor == doorSwatch) {
			return FailSameColour(action, door, wallSwatch);
		}

		action.ExtendedMessage = BuildTooltip(primaryCan, wallSwatch, hasSecondary ? secondaryCan : null, doorSwatch);

		if (doAction && GameManager.RunSimulation) {
			ApplyOnServer(door, sourceItem, sprayer, secondaryCan, hasSecondary, isBack, wallSwatch, doorSwatch, curWall, curDoor, vanillaColor, current);
		}
		return action;
	}

	/// <summary>Consumes paint, plays instant spray audio when applicable, and stores + broadcasts the updated door paint state.</summary>
	private static void ApplyOnServer(
		Door door,
		DynamicThing sourceItem,
		ISprayer sprayer,
		SprayCan secondaryCan,
		bool hasSecondary,
		bool isBack,
		int wallSwatch,
		int doorSwatch,
		int curWall,
		int curDoor,
		int vanillaColor,
		in DoorPaintState current
	) {
		ConsumeCans(
			door,
			sourceItem as SprayGun,
			sprayer,
			secondaryCan,
			hasSecondary,
			curWall != wallSwatch,
			curDoor != doorSwatch,
			out bool wallApplied,
			out bool doorApplied
		);

		int nextWall = wallApplied ? wallSwatch : curWall;
		int nextDoor = doorApplied ? doorSwatch : curDoor;
		if (nextWall == curWall && nextDoor == curDoor) {
			return;
		}

		if (sprayer.TimeToUse() <= float.Epsilon) {
			AudioEvent.Create(sourceItem, ISprayer.SprayPaintSoundHash);
		}

		DoorPaintState updated = current.WithSidePainted(isBack, nextWall, nextDoor, vanillaColor);
		DoorPaintStore.Set(door, updated, broadcast: true);
	}

	/// <summary>Consumes primary and optional secondary spray cans for the wall and door-leaf channels that changed.</summary>
	private static void ConsumeCans(
		Door door,
		SprayGun gun,
		ISprayer sprayer,
		SprayCan secondaryCan,
		bool hasSecondary,
		bool wallNeedsPaint,
		bool doorNeedsPaint,
		out bool wallApplied,
		out bool doorApplied
	) {
		bool primaryOk = true;
		if (wallNeedsPaint || !hasSecondary) {
			primaryOk = sprayer.OnUseItem(sprayer.GetUseAmount(), door);
		}

		bool secondaryOk = true;
		if (hasSecondary && doorNeedsPaint) {
			secondaryOk = SprayerMkIIApi.TryConsumeSprayCan(gun, secondaryCan, door);
		}

		wallApplied = primaryOk;
		doorApplied = hasSecondary ? secondaryOk : primaryOk;
	}

	/// <summary>Fails <paramref name="action"/> with the vanilla same-colour message.</summary>
	private static Thing.DelayedActionInstance FailSameColour(Thing.DelayedActionInstance action, Door door, int wallSwatch) {
		ColorSwatch swatch = GameManager.GetColorSwatch(wallSwatch);
		return swatch != null && swatch.IsSet
			? action.Fail(GameStrings.CantPaintSameColour, door.ToTooltip(), swatch.ToTooltip())
			: action.Fail(GameStrings.CantPaintSameColour);
	}

	/// <summary>Builds the hover tooltip showing target colour swatches and remaining paint quantities.</summary>
	private static string BuildTooltip(SprayCan primaryCan, int wallSwatch, SprayCan secondaryCan, int doorSwatch) {
		var sb = new StringBuilder();
		AppendColourSummary(sb, wallSwatch, secondaryCan != null, doorSwatch);
		if (primaryCan != null) {
			sb.AppendLine(GameStrings.ItemInSlotValue.AsString(primaryCan.ToTooltip(), primaryCan.GetQuantityText()));
		}
		if (secondaryCan != null) {
			sb.AppendLine(GameStrings.ItemInSlotValue.AsString(secondaryCan.ToTooltip(), secondaryCan.GetQuantityText()));
		}
		return sb.ToString();
	}

	/// <summary>Appends either a single swatch name or a dual-can Frame/Door swatch pair to <paramref name="sb"/>.</summary>
	private static void AppendColourSummary(StringBuilder sb, int wallSwatch, bool hasSecondary, int doorSwatch) {
		ColorSwatch wallColor = GameManager.GetColorSwatch(wallSwatch);
		if (wallColor == null) {
			return;
		}
		if (!hasSecondary) {
			sb.AppendLine(wallColor.ToTooltip());
			return;
		}

		ColorSwatch doorColor = GameManager.GetColorSwatch(doorSwatch);
		if (doorColor != null) {
			sb.AppendLine($"Frame: {wallColor.ToTooltip()} / Door: {doorColor.ToTooltip()}");
		}
	}

	/// <summary>Resolves the effective wall and door-leaf swatch indices for the aimed side of a door.</summary>
	private static void ResolveSideColors(in DoorPaintState current, int vanillaColor, bool isBack, out int curWall, out int curDoor) {
		current.Resolve(vanillaColor, out int fw, out int fd, out int bw, out int bd);
		curWall = isBack ? bw : fw;
		curDoor = isBack ? bd : fd;
	}

	/// <summary>Checks power state and empty-can conditions, failing <paramref name="action"/> when unusable.</summary>
	private static bool TryFailBasicChecks(
		Thing.DelayedActionInstance action,
		DynamicThing sourceItem,
		ISprayer sprayer,
		SprayCan secondaryCan
	) {
		if (sourceItem is Tool { OnOff: false } tool) {
			action.Fail(GameStrings.CannotUseWhenNotOn, tool.ToTooltip());
			return true;
		}
		// Refuse to paint when a loaded secondary can is empty so two-tone door jobs are not silently overwritten.
		if (sprayer.IsEmpty || (secondaryCan != null && secondaryCan.IsEmpty)) {
			action.Fail(GameStrings.NotEnoughSprayPaint, sprayer.ToTooltip());
			return true;
		}
		return false;
	}

	/// <summary>Returns the contextual action label for front/back single-can or dual-can door painting.</summary>
	private static string ResolveActionLabel(bool isBack, bool hasSecondary) {
		if (hasSecondary) {
			return isBack ? "Paint Back (Wall/Door)" : "Paint Front (Wall/Door)";
		}
		return isBack ? "Paint Back" : "Paint Front";
	}
}
