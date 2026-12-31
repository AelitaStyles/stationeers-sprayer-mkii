// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using Assets.Scripts;
using Assets.Scripts.Objects;
using Stationeers.PrefabKit;
using UnityEngine;

namespace SprayerMkII;

/// <summary>
/// Resolves paintable submesh masks, baseline unpainted material arrays, zone-mapped material arrays,
/// and cached tinted <c>Bedding</c> materials for <see cref="FurniturePaintVisuals"/>.
/// </summary>
internal static class FurnitureMaterialResolver {
	private static readonly MaterialVariantCache<int> BeddingTintCache = new();

	/// <summary>Clears cached tinted bedding materials on <c>Prefab.Clear</c> or plugin shutdown.</summary>
	internal static void Reset() => BeddingTintCache.Clear();

	/// <summary>Clones <paramref name="currentMats"/> and normalises paintable slots back to <see cref="Thing.PaintableMaterial"/>.</summary>
	internal static Material[] BuildUnpaintedBaseline(Structure furniture, Material[] currentMats) {
		Material paintableMat = furniture.PaintableMaterial;
		Material vanillaCustom = furniture.CustomColor != null && furniture.CustomColor.IsSet ? furniture.CustomColor.Normal : null;
		var result = (Material[])currentMats.Clone();
		if (paintableMat == null) {
			return result;
		}

		for (int i = 0; i < result.Length && i < 31; i++) {
			Material m = result[i];
			if (m != null && ((vanillaCustom != null && m == vanillaCustom) || IsTextureArrayMaterial(m))) {
				result[i] = paintableMat;
			}
		}
		return result;
	}

	/// <summary>Builds a submesh bitmask identifying paintable <c>Color*</c> slots (excluding <c>Bedding</c>).</summary>
	internal static int ComputePaintableMask(Structure furniture, Material[] mats) {
		Material paintableMat = furniture.PaintableMaterial;
		Material vanillaCustom = furniture.CustomColor != null && furniture.CustomColor.IsSet ? furniture.CustomColor.Normal : null;
		int mask = 0;

		for (int i = 0; i < mats.Length && i < 31; i++) {
			Material m = mats[i];
			if (m == null || IsBeddingMaterial(m)) {
				continue;
			}
			if (IsPaintableSlot(m, paintableMat, vanillaCustom)) {
				mask |= 1 << i;
			}
		}
		return mask;
	}

	/// <summary>Maps zone-split submeshes onto Primary, Secondary, WoodTop, tinted Bedding, or preserved materials.</summary>
	internal static Material[] BuildSplitMaterials(
		FurnitureKind kind,
		SplitFurnitureMesh split,
		FurnitureZoneSplitMode splitMode,
		Material[] originalMaterials,
		int primarySwatch,
		Material primaryMat,
		Material secondaryMat,
		Material primaryOverride,
		Material secondaryOverride
	) {
		int count = split.SourceSubmesh.Count;
		var mats = new Material[count];
		for (int i = 0; i < count; i++) {
			int srcIdx = split.SourceSubmesh[i];
			Material fallback = srcIdx < originalMaterials.Length ? originalMaterials[srcIdx] : null;
			mats[i] = ResolveSubmeshMaterial(
				kind,
				split.Roles[i],
				splitMode,
				fallback,
				primarySwatch,
				primaryMat,
				secondaryMat,
				primaryOverride,
				secondaryOverride
			);
		}
		return mats;
	}

	private static Material ResolveSubmeshMaterial(
		FurnitureKind kind,
		FurnitureZoneRole role,
		FurnitureZoneSplitMode splitMode,
		Material fallback,
		int primarySwatch,
		Material primaryMat,
		Material secondaryMat,
		Material primaryOverride,
		Material secondaryOverride
	) {
		switch (role) {
			case FurnitureZoneRole.WoodTop:
				return primaryOverride != null ? primaryOverride : fallback;
			case FurnitureZoneRole.Primary:
				if (primaryOverride != null && splitMode != FurnitureZoneSplitMode.RectangularTableWood) {
					return primaryOverride;
				}
				return primaryMat != null ? primaryMat : fallback;
			case FurnitureZoneRole.Secondary:
				if (secondaryOverride != null) {
					return secondaryOverride;
				}
				return secondaryMat != null ? secondaryMat : fallback;
			default:
				if (kind == FurnitureKind.Bed && primarySwatch >= 0 && IsBeddingMaterial(fallback)) {
					return GetTintedBeddingMaterial(fallback, primarySwatch);
				}
				return fallback;
		}
	}

	private static Material GetTintedBeddingMaterial(Material baseMat, int swatchIndex) {
		if (baseMat == null || swatchIndex < 0 || !GameManager.IsValidColor(swatchIndex)) {
			return baseMat;
		}

		ColorSwatch swatch = GameManager.GetColorSwatch(swatchIndex);
		if (swatch == null || !swatch.IsSet) {
			return baseMat;
		}

		Color tint = swatch.Color;
		return BeddingTintCache.GetOrCreate(
			baseMat,
			swatchIndex,
			$"SprayerMkII_Bedding_{swatchIndex}",
			cloned => cloned.color = new Color(tint.r, tint.g, tint.b, 1f)
		);
	}

	private static bool IsPaintableSlot(Material mat, Material paintableMat, Material vanillaCustom) {
		if (mat == paintableMat
			|| (vanillaCustom != null && mat == vanillaCustom)
			|| IsTextureArrayMaterial(mat)) {
			return true;
		}

		string name = mat.name;
		return !string.IsNullOrEmpty(name)
			&& paintableMat != null
			&& name.StartsWith(paintableMat.name, StringComparison.OrdinalIgnoreCase);
	}

	private static bool IsBeddingMaterial(Material mat) =>
		mat != null && !string.IsNullOrEmpty(mat.name) && mat.name.StartsWith("Bedding", StringComparison.OrdinalIgnoreCase);

	private static bool IsTextureArrayMaterial(Material mat) =>
		mat != null && (mat == GameManager.GetTextureArrayColorMaterial() || mat.mainTexture is Texture2DArray);
}
