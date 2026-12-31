// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.Inventory;
using Assets.Scripts.Localization2;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Items;
using UnityEngine;

namespace SprayerMkII;

/// <summary>
/// Validates spray cans, computes whole-network spray duration and tooltips, and executes
/// striped or solid whole-network painting on the server.
/// </summary>
internal static class NetworkSprayExecutor {
	private const float FallbackSprayCanDuration = 0.5f;
	private const float MkIDurationMultiplier = 0.50f;
	private const float MkIIDurationMultiplier = 0.25f;

	/// <summary>Validated primary and optional secondary paint can state for one spray action.</summary>
	private readonly struct SprayCansContext {
		/// <summary>Active primary paint can.</summary>
		public readonly SprayCan PrimaryCan;
		/// <summary>Paint material of <see cref="PrimaryCan"/>.</summary>
		public readonly Material PrimaryMaterial;
		/// <summary>Resolved colour swatch for <see cref="PrimaryMaterial"/>.</summary>
		public readonly ColorSwatch PrimarySwatch;
		/// <summary>Optional distinct secondary paint can, or <c>null</c>.</summary>
		public readonly SprayCan SecondaryCan;
		/// <summary>Resolved colour swatch for <see cref="SecondaryCan"/>, or <c>null</c>.</summary>
		public readonly ColorSwatch SecondarySwatch;

		/// <summary><c>true</c> when a valid secondary paint can and swatch are loaded for striped painting.</summary>
		public bool HasSecondary => SecondaryCan != null && SecondarySwatch != null;

		/// <summary>Initialises validated can and swatch references.</summary>
		public SprayCansContext(
			SprayCan primaryCan,
			Material primaryMaterial,
			ColorSwatch primarySwatch,
			SprayCan secondaryCan,
			ColorSwatch secondarySwatch
		) {
			PrimaryCan = primaryCan;
			PrimaryMaterial = primaryMaterial;
			PrimarySwatch = primarySwatch;
			SecondaryCan = secondaryCan;
			SecondarySwatch = secondarySwatch;
		}
	}

	/// <summary>Validates cans, computes spray duration and tooltip, and paints the network when <paramref name="doAction"/> is true.</summary>
	internal static Thing.DelayedActionInstance Execute(
		SprayGun gun,
		Thing targetThing,
		List<NetworkPaintHelper.SegmentEntry> networkSegments,
		bool[] pattern,
		bool doAction,
		bool isLocalPlayer
	) {
		var action = new Thing.DelayedActionInstance {
			Duration = gun.TimeToUse(),
			ActionMessage = ActionStrings.Paint
		};

		if (!TryValidateCans(gun, targetThing, action, out var ctx)) {
			return action;
		}

		var toPaint = CollectSegmentsToPaint(networkSegments, pattern, ctx);
		if (toPaint.Count == 0) {
			return action.Fail(GameStrings.CantPaintSameColour, targetThing.ToTooltip(), ctx.PrimarySwatch.ToTooltip());
		}

		var efficiency = SprayerMkIINetwork.GetEffectiveSprayGunEfficiency(gun.Efficiency);
		var costScale = 1f / efficiency;
		var paintableCount = CountPaintableSegments(toPaint, ctx, costScale);
		if (paintableCount == 0) {
			return action.Fail(GameStrings.NotEnoughSprayPaint, gun.ToTooltip());
		}

		ConfigureAction(action, gun, paintableCount, toPaint.Count, pattern, ctx);

		if (!doAction || !GameManager.RunSimulation) {
			if (isLocalPlayer) {
				SprayPatches.SetActiveSprayGun(doAction ? null : gun);
			}
			return action;
		}

		if (isLocalPlayer) {
			SprayPatches.SetActiveSprayGun(null);
		}

		PaintSegments(toPaint, ctx, costScale);
		return action;
	}

	/// <summary>Validates primary/secondary cans, swatches, and cross-mod validators; populates failure on <paramref name="action"/> when invalid.</summary>
	private static bool TryValidateCans(
		SprayGun gun,
		Thing targetThing,
		Thing.DelayedActionInstance action,
		out SprayCansContext context
	) {
		context = default;
		if (!TryValidatePrimaryCan(gun, action, out var primaryCan, out var primaryMat, out var primarySwatch)) {
			return false;
		}

		if (!TryResolveSecondaryCan(gun, primaryCan, action, out var secondaryCan, out var secondarySwatch)) {
			return false;
		}

		var blockedReason = SprayerMkIIApi.ValidateCanForTarget(primaryCan, targetThing)
			?? (secondaryCan != null ? SprayerMkIIApi.ValidateCanForTarget(secondaryCan, targetThing) : null);
		if (!string.IsNullOrEmpty(blockedReason)) {
			action.Fail(blockedReason);
			return false;
		}

		var validSecondary = secondarySwatch != null && secondarySwatch.IsSet;
		context = new SprayCansContext(
			primaryCan,
			primaryMat,
			primarySwatch,
			validSecondary ? secondaryCan : null,
			validSecondary ? secondarySwatch : null
		);
		return true;
	}

	/// <summary>Validates the gun's primary can, power state, quantity, and colour swatch.</summary>
	private static bool TryValidatePrimaryCan(
		SprayGun gun,
		Thing.DelayedActionInstance action,
		out SprayCan primaryCan,
		out Material primaryMat,
		out ColorSwatch primarySwatch
	) {
		primaryCan = gun.SprayCan;
		primaryMat = gun.GetPaintMaterial();
		primarySwatch = null;

		if (primaryCan == null || primaryMat == null) {
			action.Fail(GameStrings.NotEnoughSprayPaint, gun.ToTooltip());
			return false;
		}
		if (!gun.OnOff) {
			action.Fail(GameStrings.CannotUseWhenNotOn, gun.ToTooltip());
			return false;
		}
		if (gun.IsEmpty) {
			action.Fail(GameStrings.NotEnoughSprayPaint, gun.ToTooltip());
			return false;
		}

		primarySwatch = GameManager.GetColorSwatch(primaryMat);
		if (primarySwatch == null || !primarySwatch.IsSet) {
			action.Fail(GameStrings.NotEnoughSprayPaint, gun.ToTooltip());
			return false;
		}

		return true;
	}

	/// <summary>Resolves the optional secondary paint can, failing if a dual-can secondary is empty.</summary>
	private static bool TryResolveSecondaryCan(
		SprayGun gun,
		SprayCan primaryCan,
		Thing.DelayedActionInstance action,
		out SprayCan secondaryCan,
		out ColorSwatch secondarySwatch
	) {
		secondaryCan = gun.GetSecondarySprayCan();
		secondarySwatch = null;
		if (secondaryCan == null || secondaryCan == primaryCan) {
			secondaryCan = null;
			return true;
		}

		// If both slots hold a can and the secondary can is empty, refuse to paint so
		// players don't accidentally overwrite a striped network with a solid colour.
		if (secondaryCan.IsEmpty) {
			action.Fail(GameStrings.NotEnoughSprayPaint, gun.ToTooltip());
			return false;
		}

		secondarySwatch = secondaryCan.PaintMaterial != null
			? GameManager.GetColorSwatch(secondaryCan.PaintMaterial)
			: null;
		return true;
	}

	/// <summary>Filters <paramref name="networkSegments"/> down to segments whose colour differs from their target stripe colour.</summary>
	private static List<(Thing Segment, bool UseSecondary)> CollectSegmentsToPaint(
		List<NetworkPaintHelper.SegmentEntry> networkSegments,
		bool[] pattern,
		in SprayCansContext ctx
	) {
		var toPaint = new List<(Thing Segment, bool UseSecondary)>(networkSegments.Count);
		foreach (var entry in networkSegments) {
			var useSecondary = ctx.HasSecondary && SprayProtocolLogic.IsSecondaryAtStep(pattern, entry.PatternIndex);
			var desiredMat = useSecondary ? ctx.SecondaryCan.PaintMaterial : ctx.PrimaryMaterial;

			if (NeedsRepaint(entry.Segment, desiredMat)) {
				toPaint.Add((entry.Segment, useSecondary));
			}
		}
		return toPaint;
	}

	/// <summary>Populates action duration, sound hashes, and hover tooltip text.</summary>
	private static void ConfigureAction(
		Thing.DelayedActionInstance action,
		SprayGun gun,
		int paintableCount,
		int totalCount,
		bool[] pattern,
		in SprayCansContext ctx
	) {
		var canDuration = ctx.PrimaryCan.TimeToUse();
		if (canDuration <= float.Epsilon) {
			canDuration = FallbackSprayCanDuration;
		}
		var durationMultiplier = gun.PrefabHash == MkIIPrefabFactory.PrefabHash
			? MkIIDurationMultiplier
			: MkIDurationMultiplier;

		action.Duration = paintableCount * canDuration * durationMultiplier;
		action.ActionSoundHash = ISprayer.SprayPaintSoundHash;
		action.ActionCompleteSoundHash = gun.FinishedConstructingSoundHash;
		action.ExtendedMessage = SprayTooltipBuilder.Build(
			paintableCount,
			totalCount,
			pattern,
			ctx.PrimaryCan,
			ctx.PrimarySwatch,
			ctx.SecondaryCan,
			ctx.SecondarySwatch
		);
	}

	/// <summary>Consumes paint and applies custom colours in order, aborting as soon as a required can runs dry.</summary>
	private static void PaintSegments(
		List<(Thing Segment, bool UseSecondary)> toPaint,
		in SprayCansContext ctx,
		float costScale
	) {
		for (int i = 0; i < toPaint.Count; i++) {
			var (segment, useSecondary) = toPaint[i];
			if (segment == null) {
				continue;
			}
			var can = useSecondary ? ctx.SecondaryCan : ctx.PrimaryCan;
			var swatch = useSecondary ? ctx.SecondarySwatch : ctx.PrimarySwatch;

			// Stop as soon as either required can runs dry so the pattern stays intact.
			if (can == null || can.IsEmpty || !can.OnUseItem(can.UseAmount * costScale, segment)) {
				break;
			}

			OnServer.SetCustomColor(segment, swatch.Index);
		}
	}

	/// <summary>Counts how many segments in <paramref name="toPaint"/> can be painted before either required can runs dry.</summary>
	private static int CountPaintableSegments(
		List<(Thing Segment, bool UseSecondary)> toPaint,
		in SprayCansContext ctx,
		float costScale
	) {
		var primaryRemaining = ctx.PrimaryCan.Quantity;
		var secondaryRemaining = ctx.SecondaryCan != null ? ctx.SecondaryCan.Quantity : 0f;
		var count = 0;

		foreach (var (_, useSecondary) in toPaint) {
			var can = useSecondary ? ctx.SecondaryCan : ctx.PrimaryCan;
			if (!TryConsumeSimulatedPaint(can, costScale, useSecondary, ref primaryRemaining, ref secondaryRemaining)) {
				break;
			}
			count++;
		}

		return count;
	}

	/// <summary>Simulates consuming one segment's paint cost from the active can balance.</summary>
	private static bool TryConsumeSimulatedPaint(
		SprayCan can,
		float costScale,
		bool useSecondary,
		ref float primaryRemaining,
		ref float secondaryRemaining
	) {
		if (can == null || can.IsEmpty) {
			return false;
		}

		ref var remaining = ref (useSecondary ? ref secondaryRemaining : ref primaryRemaining);
		if (remaining <= float.Epsilon) {
			return false;
		}

		remaining = Mathf.Max(0f, remaining - can.UseAmount * costScale);
		return true;
	}

	/// <summary>Returns <c>true</c> if <paramref name="segment"/> is not already painted with <paramref name="targetMaterial"/>.</summary>
	private static bool NeedsRepaint(Thing segment, Material targetMaterial) {
		var currentMaterial = segment.CustomColor?.Normal != null
			? segment.CustomColor.Normal
			: segment.PaintableMaterial;
		return currentMaterial != targetMaterial;
	}
}
