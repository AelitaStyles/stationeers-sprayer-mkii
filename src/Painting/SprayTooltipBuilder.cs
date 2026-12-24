// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System.Text;
using Assets.Scripts;
using Assets.Scripts.Localization2;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Items;
using Stationeers.ModKit;
using UnityEngine;

namespace SprayerMkII;

/// <summary>
/// Builds multi-line hover tooltips for whole-network spray actions, including segment count,
/// dual-can stripe preview, remaining can quantities, and single-segment modifier hint.
/// </summary>
internal static class SprayTooltipBuilder {
	/// <summary>Builds the multi-line hover tooltip for a whole-network spray action.</summary>
	internal static string Build(
		int paintableCount,
		int totalCount,
		bool[] pattern,
		SprayCan primaryCan,
		ColorSwatch primarySwatch,
		SprayCan secondaryCan,
		ColorSwatch secondarySwatch
	) {
		var sb = new StringBuilder();
		var unit = totalCount == 1 ? "segment" : "segments";
		var countText = paintableCount < totalCount
			? $"{paintableCount} of {totalCount} {unit}"
			: $"{totalCount} {unit}";

		var hasSecondary = secondaryCan != null && secondarySwatch != null;
		if (hasSecondary) {
			AppendStripePreview(sb, countText, pattern, primarySwatch, secondarySwatch);
		} else {
			sb.AppendLine($"Network ({countText}): {primarySwatch.ToTooltip()}");
		}

		sb.AppendLine(GameStrings.ItemInSlotValue.AsString(primaryCan.ToTooltip(), primaryCan.GetQuantityText()));
		if (hasSecondary) {
			sb.AppendLine(GameStrings.ItemInSlotValue.AsString(secondaryCan.ToTooltip(), secondaryCan.GetQuantityText()));
		}

		var modifierKey = SprayerMkIIConfig.GetSinglePaintModifierKey();
		if (modifierKey != KeyCode.None) {
			sb.AppendLine($"Hold {KeyLabelFormatter.FormatKeyName(modifierKey)} for single segment");
		}
		return sb.ToString();
	}

	/// <summary>Appends a preview line of up to 8 steps of the active dual-can stripe pattern.</summary>
	private static void AppendStripePreview(
		StringBuilder sb,
		string countText,
		bool[] pattern,
		ColorSwatch primarySwatch,
		ColorSwatch secondarySwatch
	) {
		sb.Append($"Network ({countText}): ");
		var previewLen = Mathf.Min(pattern.Length, 8);
		for (var i = 0; i < previewLen; i++) {
			if (i > 0) {
				sb.Append(" / ");
			}
			sb.Append(pattern[i] ? secondarySwatch.ToTooltip() : primarySwatch.ToTooltip());
		}
		if (pattern.Length > previewLen) {
			sb.Append(" / ...");
		}
		sb.AppendLine();
	}
}
