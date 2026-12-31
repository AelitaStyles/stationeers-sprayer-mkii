// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System.Text;
using Assets.Scripts;
using Assets.Scripts.Inventory;
using Assets.Scripts.Localization2;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Items;
using Stationeers.ModKit;

namespace SprayerMkII;

/// <summary>
/// Validates spray cans, builds tooltips, consumes paint, and applies two-tone Primary/Secondary
/// colours (or single-can vanilla resets) on completed furniture structures.
/// </summary>
internal static class FurniturePaintExecutor {
	/// <summary>Validates spray cans for a furniture target, returning the first failure message or <c>null</c>.</summary>
	internal static string ValidateCans(Structure furniture, SprayCan primaryCan, SprayCan secondaryCan) {
		string primaryBlock = SprayerMkIIApi.ValidateCanForTarget(primaryCan, furniture);
		if (!string.IsNullOrEmpty(primaryBlock)) {
			return primaryBlock;
		}
		return SprayerMkIIApi.ValidateCanForTarget(secondaryCan, furniture);
	}

	/// <summary>
	/// Evaluates a dual-can furniture spray action, applying Primary (cushions/top/bedding)
	/// and Secondary (frame/base) colours on the simulation authority when <paramref name="doAction"/> is <c>true</c>.
	/// </summary>
	internal static Thing.DelayedActionInstance ExecuteDual(
		Structure furniture,
		FurnitureKind kind,
		DynamicThing sourceItem,
		ISprayer sprayer,
		SprayCan primaryCan,
		SprayCan secondaryCan,
		bool doAction
	) {
		FurniturePaintCatalog.GetZoneLabels(kind, out string primaryLabel, out string secondaryLabel);
		var action = new Thing.DelayedActionInstance {
			Duration = sprayer.TimeToUse(),
			ActionMessage = $"Paint ({primaryLabel} / {secondaryLabel})"
		};

		if (TryFailBasicChecks(action, sourceItem, sprayer, secondaryCan)) {
			return action;
		}

		int primarySwatch = AttackInteractionHelper.GetCanSwatchIndex(primaryCan);
		int secondarySwatch = AttackInteractionHelper.GetCanSwatchIndex(secondaryCan);
		if (primarySwatch < 0 || secondarySwatch < 0) {
			return action.Fail(GameStrings.NotEnoughSprayPaint, sprayer.ToTooltip());
		}

		int vanillaColor = AttackInteractionHelper.GetVanillaColorIndex(furniture);
		FurniturePaintState current = FurniturePaintStore.Get(furniture.ReferenceId);
		current.Resolve(vanillaColor, out int curPrimary, out int curSecondary);
		bool hasPrimaryOverride = kind == FurnitureKind.Table
			&& SprayerMkIIApi.ResolveFurniturePrimaryOverride(furniture) != null;
		bool hasSecondaryOverride = SprayerMkIIApi.ResolveFurnitureSecondaryOverride(furniture) != null;

		if (!hasPrimaryOverride && !hasSecondaryOverride && curPrimary == primarySwatch && curSecondary == secondarySwatch) {
			return FailSameColour(action, furniture, primarySwatch);
		}

		action.ExtendedMessage = BuildDualTooltip(
			primaryLabel,
			secondaryLabel,
			primaryCan,
			primarySwatch,
			secondaryCan,
			secondarySwatch
		);

		if (doAction && GameManager.RunSimulation) {
			ApplyDualOnServer(
				furniture,
				sourceItem,
				sprayer,
				secondaryCan,
				primarySwatch,
				secondarySwatch,
				curPrimary,
				curSecondary,
				hasPrimaryOverride,
				hasSecondaryOverride
			);
		}
		return action;
	}

	/// <summary>
	/// Evaluates a single-can spray on furniture that currently carries custom two-tone paint or
	/// an external tabletop override, resetting it cleanly back to vanilla single-tone appearance.
	/// </summary>
	internal static Thing.DelayedActionInstance ExecuteSingleReset(
		Structure furniture,
		DynamicThing sourceItem,
		ISprayer sprayer,
		SprayCan primaryCan,
		bool doAction
	) {
		var action = new Thing.DelayedActionInstance {
			Duration = sprayer.TimeToUse(),
			ActionMessage = ActionStrings.Paint
		};

		if (TryFailBasicChecks(action, sourceItem, sprayer, secondaryCan: null)) {
			return action;
		}

		int primarySwatch = AttackInteractionHelper.GetCanSwatchIndex(primaryCan);
		if (primarySwatch < 0) {
			return action.Fail(GameStrings.NotEnoughSprayPaint, sprayer.ToTooltip());
		}

		action.ExtendedMessage = BuildSingleTooltip(primaryCan, primarySwatch);

		if (doAction && GameManager.RunSimulation) {
			if (!sprayer.OnUseItem(sprayer.GetUseAmount(), furniture)) {
				return action;
			}

			if (sprayer.TimeToUse() <= float.Epsilon) {
				AudioEvent.Create(sourceItem, ISprayer.SprayPaintSoundHash);
			}

			SprayerMkIIApi.NotifyFurniturePainted(furniture);
			FurniturePaintStore.Set(furniture, FurniturePaintState.Default, broadcast: true);
			OnServer.SetCustomColor(furniture, primarySwatch);
		}
		return action;
	}

	private static void ApplyDualOnServer(
		Structure furniture,
		DynamicThing sourceItem,
		ISprayer sprayer,
		SprayCan secondaryCan,
		int primarySwatch,
		int secondarySwatch,
		int curPrimary,
		int curSecondary,
		bool hasPrimaryOverride,
		bool hasSecondaryOverride
	) {
		bool primaryNeedsPaint = hasPrimaryOverride || curPrimary != primarySwatch;
		bool secondaryNeedsPaint = hasSecondaryOverride || curSecondary != secondarySwatch;

		bool primaryOk = true;
		if (primaryNeedsPaint) {
			primaryOk = sprayer.OnUseItem(sprayer.GetUseAmount(), furniture);
		}

		bool secondaryOk = true;
		if (secondaryNeedsPaint) {
			secondaryOk = SprayerMkIIApi.TryConsumeSprayCan(sourceItem as SprayGun, secondaryCan, furniture);
		}

		int nextPrimary = primaryOk ? primarySwatch : curPrimary;
		int nextSecondary = secondaryOk ? secondarySwatch : curSecondary;
		if (!hasPrimaryOverride && !hasSecondaryOverride && nextPrimary == curPrimary && nextSecondary == curSecondary) {
			return;
		}

		if (sprayer.TimeToUse() <= float.Epsilon) {
			AudioEvent.Create(sourceItem, ISprayer.SprayPaintSoundHash);
		}

		if (primaryOk) {
			SprayerMkIIApi.NotifyFurniturePainted(furniture);
			if (nextPrimary >= 0) {
				OnServer.SetCustomColor(furniture, nextPrimary);
			}
		}
		if (secondaryOk) {
			SprayerMkIIApi.NotifyFurnitureSecondaryPainted(furniture);
		}

		FurniturePaintState updated = FurniturePaintState.FromDualPaint(nextPrimary, nextSecondary);
		FurniturePaintStore.Set(furniture, updated, broadcast: true);
	}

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
		if (sprayer.IsEmpty || (secondaryCan != null && secondaryCan.IsEmpty)) {
			action.Fail(GameStrings.NotEnoughSprayPaint, sprayer.ToTooltip());
			return true;
		}
		return false;
	}

	private static Thing.DelayedActionInstance FailSameColour(Thing.DelayedActionInstance action, Structure furniture, int primarySwatch) {
		ColorSwatch swatch = GameManager.GetColorSwatch(primarySwatch);
		return swatch != null && swatch.IsSet
			? action.Fail(GameStrings.CantPaintSameColour, furniture.ToTooltip(), swatch.ToTooltip())
			: action.Fail(GameStrings.CantPaintSameColour);
	}

	private static string BuildDualTooltip(
		string primaryLabel,
		string secondaryLabel,
		SprayCan primaryCan,
		int primarySwatch,
		SprayCan secondaryCan,
		int secondarySwatch
	) {
		var sb = new StringBuilder();
		ColorSwatch primaryColor = GameManager.GetColorSwatch(primarySwatch);
		ColorSwatch secondaryColor = GameManager.GetColorSwatch(secondarySwatch);
		if (primaryColor != null && secondaryColor != null) {
			sb.AppendLine($"{primaryLabel}: {primaryColor.ToTooltip()} / {secondaryLabel}: {secondaryColor.ToTooltip()}");
		}
		if (primaryCan != null) {
			sb.AppendLine(GameStrings.ItemInSlotValue.AsString(primaryCan.ToTooltip(), primaryCan.GetQuantityText()));
		}
		if (secondaryCan != null) {
			sb.AppendLine(GameStrings.ItemInSlotValue.AsString(secondaryCan.ToTooltip(), secondaryCan.GetQuantityText()));
		}
		return sb.ToString();
	}

	private static string BuildSingleTooltip(SprayCan primaryCan, int primarySwatch) {
		var sb = new StringBuilder();
		ColorSwatch color = GameManager.GetColorSwatch(primarySwatch);
		if (color != null) {
			sb.AppendLine(color.ToTooltip());
		}
		if (primaryCan != null) {
			sb.AppendLine(GameStrings.ItemInSlotValue.AsString(primaryCan.ToTooltip(), primaryCan.GetQuantityText()));
		}
		return sb.ToString();
	}
}
