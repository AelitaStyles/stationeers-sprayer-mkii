// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.Objects;
using Stationeers.PrefabKit;
using UnityEngine;

namespace SprayerMkII;

/// <summary>
/// Generates, caches, and applies recoloured atlas materials for painted <c>ItemSprayGunMkII</c> instances.
/// </summary>
internal static class MkIIPaintMaterialHelper {
	// Orange swatch (#FF662B) in the model texture atlas that gets recoloured when the MkII is painted.
	private static readonly Color32 PaintableOrangeRgb = new(255, 102, 43, 255);
	private static readonly MaterialVariantCache<Texture2D> BaseMaterials = new();
	private static readonly MaterialVariantCache<int> PaintedMaterials = new();
	private static readonly HashSet<Material> KnownPaintedMaterials = new();

	/// <summary>Destroys cached base and painted materials along with their recoloured atlas textures.</summary>
	internal static void Reset() {
		PaintedMaterials.Clear();
		KnownPaintedMaterials.Clear();
		BaseMaterials.Clear();
	}

	/// <summary>Binds the embedded colour atlas texture onto untextured bundle materials and returns the primary material.</summary>
	internal static Material BindAtlasTextures(GameObject modelRoot, Texture2D coloursTex) {
		Material bundleMaterial = null;

		foreach (var mr in modelRoot.GetComponentsInChildren<MeshRenderer>(true)) {
			var firstMat = BindRendererMaterials(mr, coloursTex);
			if (bundleMaterial == null) {
				bundleMaterial = firstMat;
			}
		}

		return bundleMaterial;
	}

	/// <summary>Clones any untextured material slots on <paramref name="mr"/> with <paramref name="coloursTex"/>.</summary>
	private static Material BindRendererMaterials(MeshRenderer mr, Texture2D coloursTex) {
		var mats = mr.sharedMaterials;
		if (mats == null || mats.Length == 0) {
			return null;
		}

		Material firstMaterial = null;
		var updated = false;
		for (var i = 0; i < mats.Length; i++) {
			var mat = mats[i];
			if (mat == null) {
				continue;
			}
			if (coloursTex != null && mat.mainTexture == null) {
				mat = BaseMaterials.GetOrCreate(
					mat,
					coloursTex,
					"SprayerMkIIMaterial",
					cloned => cloned.mainTexture = coloursTex
				) ?? mat;
				mats[i] = mat;
				updated = true;
			}
			if (firstMaterial == null) {
				firstMaterial = mat;
			}
		}

		if (updated) {
			mr.sharedMaterials = mats;
		}
		return firstMaterial;
	}

	/// <summary>
	/// Returns a cached or newly generated painted body material for <paramref name="swatch"/>.
	/// </summary>
	internal static Material GetPaintedMaterial(ColorSwatch swatch, Material baseMaterial) {
		if (PrefabRegistryHelper.IsHeadless || baseMaterial == null) {
			return swatch?.Normal;
		}

		if (swatch == null || !swatch.IsSet || baseMaterial.mainTexture == null) {
			return baseMaterial;
		}

		var paintedMat = PaintedMaterials.GetOrCreateWithTexture(
			baseMaterial,
			swatch.Index,
			$"SprayerMkII_{swatch.Name}",
			mat => ApplyRecolouredAtlas(mat, swatch, baseMaterial.mainTexture)
		);
		if (paintedMat != null) {
			KnownPaintedMaterials.Add(paintedMat);
		}
		return paintedMat ?? baseMaterial;
	}

	/// <summary>
	/// Applies the recoloured MkII body material matching <paramref name="thing"/>'s current custom colour.
	/// </summary>
	internal static void ApplyPaintedMaterial(Thing thing, Material baseMaterial) {
		if (PrefabRegistryHelper.IsHeadless || thing == null || baseMaterial == null) {
			return;
		}

		var targetMat = GetPaintedMaterial(thing.CustomColor, baseMaterial);
		if (targetMat == null) {
			return;
		}

		var bundleModelRoot = thing.transform.Find("MkII_BundleModel");
		if (thing.Renderers != null && thing.Renderers.Count > 0) {
			ApplyToThingRenderers(thing.Renderers, bundleModelRoot, baseMaterial, targetMat);
		} else if (bundleModelRoot != null) {
			ApplyToBundleMeshRenderers(bundleModelRoot, targetMat);
		}
	}

	/// <summary>Recolours <paramref name="srcTex"/> for <paramref name="swatch"/> and assigns it onto <paramref name="targetMat"/>.</summary>
	private static Texture2D ApplyRecolouredAtlas(Material targetMat, ColorSwatch swatch, Texture srcTex) {
		var targetColor = ResolveTargetColor(swatch);
		var recolouredTex = PrefabMaterialHelper.RemapColorBand(
			srcTex,
			PaintableOrangeRgb,
			channelTolerance: 40,
			targetColor,
			mipChain: true
		);
		if (recolouredTex == null) {
			return null;
		}
		recolouredTex.name = $"SprayerMkII_Colours_{swatch.Name}";
		targetMat.mainTexture = recolouredTex;
		return recolouredTex;
	}

	/// <summary>Resolves the opaque target <see cref="Color32"/> from a Stationeers colour swatch.</summary>
	private static Color32 ResolveTargetColor(ColorSwatch swatch) {
		Color32 targetColor;
		if (swatch.Color.a > 0.01f) {
			targetColor = swatch.Color;
		} else if (swatch.Normal != null) {
			targetColor = swatch.Normal.color;
		} else {
			targetColor = new Color32(255, 255, 255, 255);
		}
		targetColor.a = 255;
		return targetColor;
	}

	/// <summary>Updates all paintable slots on a spawned thing's registered <see cref="ThingRenderer"/> list.</summary>
	private static void ApplyToThingRenderers(
		List<ThingRenderer> renderers,
		Transform bundleModelRoot,
		Material baseMaterial,
		Material targetMat
	) {
		for (int i = 0; i < renderers.Count; i++) {
			ThingRenderer tr = renderers[i];
			if (tr != null) {
				ApplyToSingleThingRenderer(tr, bundleModelRoot, baseMaterial, targetMat);
			}
		}
	}

	/// <summary>Updates paintable material slots on one <see cref="ThingRenderer"/> and its backing <see cref="Renderer"/>.</summary>
	private static void ApplyToSingleThingRenderer(
		ThingRenderer tr,
		Transform bundleModelRoot,
		Material baseMaterial,
		Material targetMat
	) {
		var renderer = tr.GetRenderer();
		var mats = tr.sharedMaterials;
		if (renderer == null || mats == null || mats.Length == 0) {
			return;
		}

		var isBundleRenderer = bundleModelRoot != null && renderer.transform.IsChildOf(bundleModelRoot);
		var changed = false;
		for (var i = 0; i < mats.Length; i++) {
			if ((isBundleRenderer || IsMkIIPaintableSlot(mats[i], baseMaterial)) && mats[i] != targetMat) {
				mats[i] = targetMat;
				changed = true;
			}
		}

		if (changed) {
			tr.sharedMaterials = mats;
			tr.RenderStateChanged();
			renderer.sharedMaterials = mats;
		}
	}

	/// <summary>Fallback path for prefabs or unawakened instances that have no populated <see cref="Thing.Renderers"/>.</summary>
	private static void ApplyToBundleMeshRenderers(Transform bundleModelRoot, Material targetMat) {
		foreach (var mr in bundleModelRoot.GetComponentsInChildren<MeshRenderer>(true)) {
			var mats = mr.sharedMaterials;
			if (ReplaceAllMaterials(mats, targetMat)) {
				mr.sharedMaterials = mats;
			}
		}
	}

	/// <summary>Replaces every slot in <paramref name="mats"/> with <paramref name="targetMat"/>, returning whether any changed.</summary>
	private static bool ReplaceAllMaterials(Material[] mats, Material targetMat) {
		var changed = false;
		for (var i = 0; i < mats.Length; i++) {
			if (mats[i] != targetMat) {
				mats[i] = targetMat;
				changed = true;
			}
		}
		return changed;
	}

	/// <summary>Returns <c>true</c> if <paramref name="mat"/> is the MkII base material or one of its painted variants.</summary>
	private static bool IsMkIIPaintableSlot(Material mat, Material baseMaterial) =>
		mat != null && (mat == baseMaterial || KnownPaintedMaterials.Contains(mat));
}
