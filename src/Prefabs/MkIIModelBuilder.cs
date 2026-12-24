// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Reflection;
using Assets.Scripts;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Items;
using HarmonyLib;
using Stationeers.ModKit;
using Stationeers.PrefabKit;
using UnityEngine;
using Object = UnityEngine.Object;

namespace SprayerMkII;

/// <summary>
/// Loads the <c>ItemSprayGunMkII</c> model and colour atlas from embedded assets,
/// replaces the cloned vanilla SprayGun visuals and collider, and delegates twin bay setup
/// and painted body recolouring.
/// </summary>
internal static class MkIIModelBuilder {
	private const string ModelAssetName = "SprayerMkII";

	private static readonly EmbeddedAssetPack AssetPack = new(
		Assembly.GetExecutingAssembly(),
		"SprayerMkII.Assets."
	);

	/// <summary>Primary atlas material bound onto the embedded MkII body mesh.</summary>
	internal static Material BaseMaterial { get; private set; }

	/// <summary>
	/// Destroys cached painted materials, recoloured atlas textures, and owned base materials on <see cref="Prefab.Clear"/>.
	/// </summary>
	internal static void Reset() {
		MkIIPaintMaterialHelper.Reset();
		BaseMaterial = null;
	}

	/// <summary>
	/// Applies the MkII bundle model, collider, blueprint, and twin paint can bays to the cloned prefab.
	/// </summary>
	internal static void ApplyModelAndSlots(SprayGun mk2, SprayGun vanillaGun) {
		if (!PrefabRegistryHelper.IsHeadless) {
			if (TryApplyEmbeddedModel(mk2, vanillaGun, out var modelRoot)) {
				PrefabRegistryHelper.FitBoundsToModel(
					mk2,
					modelRoot,
					stripMeshColliders: true,
					addBoxColliderIfMissing: true
				);
				PrefabRegistryHelper.ReplaceBlueprintMesh(mk2, vanillaGun, modelRoot);
			} else {
				SprayerMkIIPlugin.Log.LogWarning($"Embedded model '{ModelAssetName}' not found or empty; using vanilla SprayGun mesh.");
			}
		}

		MkIISlotBuilder.SetupTwinSlots(mk2);
		mk2.CachePrefabBounds();
	}

	/// <summary>Unloads embedded model and texture assets on plugin shutdown.</summary>
	internal static void Shutdown() => AssetPack.Unload();

	/// <summary>
	/// Returns a cached or newly generated painted body material for <paramref name="swatch"/>.
	/// </summary>
	internal static Material GetPaintedMaterial(ColorSwatch swatch) =>
		MkIIPaintMaterialHelper.GetPaintedMaterial(swatch, BaseMaterial);

	/// <summary>Instantiates the embedded MkII model, rebinds shaders and atlas textures, and strips vanilla body meshes.</summary>
	private static bool TryApplyEmbeddedModel(SprayGun mk2, SprayGun vanillaGun, out GameObject modelRoot) {
		modelRoot = null;

		var modelAsset = AssetPack.LoadModel(ModelAssetName);
		if (modelAsset == null) {
			SprayerMkIIPlugin.Log.LogWarning($"Embedded assets contained no '{ModelAssetName}' model.");
			return false;
		}

		modelRoot = Object.Instantiate(modelAsset, mk2.transform, false);
		modelRoot.name = "MkII_BundleModel";
		PrefabRegistryHelper.SetLayerRecursively(modelRoot, mk2.gameObject.layer);

		StripVanillaVisuals(mk2, excludeRoot: modelRoot.transform);

		var instancedShader = PrefabMaterialHelper.ResolveStationeersShader(vanillaGun);
		PrefabMaterialHelper.RebindBundleShaders(modelRoot, instancedShader);

		var bundleMaterial = MkIIPaintMaterialHelper.BindAtlasTextures(modelRoot, AssetPack.LoadTexture("colours"));

		// Clear stale vanilla renderer caches so Thing.Awake() registers the bundle renderers on spawn.
		// Keep vanilla's PaintableMaterial so painting resolves a valid swatch while our SetCustomColor
		// postfixes swap in the recoloured atlas material.
		mk2.Renderers?.Clear();
		mk2.RocketRenderers?.Clear();
		BaseMaterial = bundleMaterial;
		mk2.PaintableMaterial = vanillaGun.PaintableMaterial;

		SprayerMkIIPlugin.Log.LogInfo($"Applied embedded model '{modelAsset.name}' for {MkIIPrefabFactory.PrefabName}.");
		var meshFilter = ComponentLookup.FindInSelfOrChildren<MeshFilter>(modelRoot);
		return meshFilter != null && meshFilter.sharedMesh != null;
	}

	/// <summary>Strips vanilla SprayGun body meshes while preserving the embedded model and animated lever.</summary>
	private static void StripVanillaVisuals(SprayGun mk2, Transform excludeRoot) {
		// The FBX replaces only the gun body; keep the vanilla SprayPaintGunLever so the cloned Animator drives it.
		PrefabRegistryHelper.StripMeshComponents(
			mk2.gameObject,
			exclude: t => (excludeRoot != null && t.IsChildOf(excludeRoot))
				|| IsUnderNamedTransform(t, "SprayPaintGunLever"),
			stripLodGroups: true
		);
	}

	/// <summary>Returns <c>true</c> if <paramref name="t"/> or any ancestor matches <paramref name="name"/>.</summary>
	private static bool IsUnderNamedTransform(Transform t, string name) {
		for (var cur = t; cur != null; cur = cur.parent) {
			if (string.Equals(cur.name, name, StringComparison.OrdinalIgnoreCase)) {
				return true;
			}
		}
		return false;
	}
}

/// <summary>
/// Reapplies the recoloured MkII body material after all three <see cref="Thing.SetCustomColor"/> overloads.
/// </summary>
[HarmonyPatch]
internal static class MkIIColorPatches {
	/// <summary>Reapplies the recoloured MkII body material after <see cref="Thing.SetCustomColor(bool)"/>.</summary>
	[HarmonyPostfix]
	[HarmonyPatch(typeof(Thing), nameof(Thing.SetCustomColor), typeof(bool))]
	private static void SetCustomColorBoolPostfix(Thing __instance) => ApplyIfMkII(__instance);

	/// <summary>Reapplies the recoloured MkII body material after <see cref="Thing.SetCustomColor(int, bool)"/>.</summary>
	[HarmonyPostfix]
	[HarmonyPatch(typeof(Thing), nameof(Thing.SetCustomColor), typeof(int), typeof(bool))]
	private static void SetCustomColorIntPostfix(Thing __instance) => ApplyIfMkII(__instance);

	/// <summary>Reapplies the recoloured MkII body material after <see cref="Thing.SetCustomColor(ColorSwatch)"/>.</summary>
	[HarmonyPostfix]
	[HarmonyPatch(typeof(Thing), nameof(Thing.SetCustomColor), typeof(ColorSwatch))]
	private static void SetCustomColorSwatchPostfix(Thing __instance) => ApplyIfMkII(__instance);

	/// <summary>Applies the painted MkII atlas material if <paramref name="thing"/> is a Spray Gun MkII.</summary>
	private static void ApplyIfMkII(Thing thing) {
		if (SprayerMkIIApi.IsMkII(thing)) {
			MkIIPaintMaterialHelper.ApplyPaintedMaterial(thing, MkIIModelBuilder.BaseMaterial);
		}
	}
}
