// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using System.Reflection;
using Assets.Scripts;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Items;
using HarmonyLib;
using Stationeers.PrefabKit;
using UnityEngine;
using Object = UnityEngine.Object;

namespace SprayerMkII;

/// <summary>
/// Loads the ItemSprayGunMkII model from the embedded sprayermkii.assets bundle,
/// replaces the cloned vanilla SprayGun visuals and collider, wires up twin paint can slots,
/// and handles recolouring the paintable MkII body.
/// </summary>
internal static class MkIIModelBuilder {
	private const string BundleFileName = "sprayermkii.assets";
	private const string EmbeddedBundleResource = "SprayerMkII.Assets." + BundleFileName;
	private const string BundleModelAssetName = "SprayerMkII";

	// Twin paint can bay mount transforms (in metres) relative to the SprayGun root.
	private static readonly Vector3 PrimaryBayPos = new(-0.1623f, -0.0292f, -0.0928f);
	private static readonly Quaternion PrimaryBayRot = new(0.0064f, 0.9181f, 0.396f, 0.0147f);
	private static readonly Vector3 SecondaryBayPos = new(-0.1623f, -0.0292f, 0.0928f);
	private static readonly Quaternion SecondaryBayRot = new(-0.396f, 0f, 0f, 0.9182f);

	// Orange swatch (#FF662B) in the model texture atlas that gets recoloured when the MkII is painted.
	private static readonly Color32 PaintableOrangeRgb = new(255, 102, 43, 255);
	private static readonly Dictionary<int, Material> PaintedMaterials = new();
	private static readonly EmbeddedBundleHandle BundleHandle = new(
		Assembly.GetExecutingAssembly(),
		BundleFileName,
		EmbeddedBundleResource
	);
	private static bool _ownsBaseMaterial;

	internal static Material BaseMaterial { get; private set; }

	/// <summary>
	/// Destroys cached painted materials and recoloured atlas textures on <see cref="Prefab.Clear"/>.
	/// </summary>
	internal static void Reset() {
		var baseTex = BaseMaterial != null ? BaseMaterial.mainTexture : null;
		foreach (var mat in PaintedMaterials.Values) {
			if (mat == null) continue;
			if (mat.mainTexture != null && mat.mainTexture != baseTex) {
				Object.Destroy(mat.mainTexture);
			}
			Object.Destroy(mat);
		}
		PaintedMaterials.Clear();

		if (_ownsBaseMaterial && BaseMaterial != null) {
			Object.Destroy(BaseMaterial);
		}
		_ownsBaseMaterial = false;
		BaseMaterial = null;
	}

	/// <summary>
	/// Applies the MkII bundle model, collider, blueprint, and twin paint can bays to the cloned prefab.
	/// </summary>
	internal static void ApplyModelAndSlots(SprayGun mk2, SprayGun vanillaGun) {
		if (TryApplyAssetBundle(mk2, vanillaGun, out var modelRoot)) {
			PrefabRegistryHelper.FitBoundsToModel(
				mk2,
				modelRoot,
				stripMeshColliders: true,
				addBoxColliderIfMissing: true
			);
			PrefabRegistryHelper.ReplaceBlueprintMesh(mk2, vanillaGun, modelRoot);
		} else {
			SprayerMkIIPlugin.Log.LogWarning($"AssetBundle '{BundleFileName}' not found or empty; using vanilla SprayGun mesh.");
		}

		SetupTwinSlots(mk2);
		mk2.CachePrefabBounds();
	}

	private static bool TryApplyAssetBundle(SprayGun mk2, SprayGun vanillaGun, out GameObject modelRoot) {
		modelRoot = null;

		var bundle = LoadBundle();
		if (bundle == null) {
			return false;
		}

		var modelAsset = EmbeddedBundleLoader.FindAssetByNames(bundle, BundleModelAssetName);
		if (modelAsset == null) {
			SprayerMkIIPlugin.Log.LogWarning($"AssetBundle '{BundleFileName}' contained no '{BundleModelAssetName}' model.");
			return false;
		}

		modelRoot = Object.Instantiate(modelAsset, mk2.transform, false);
		modelRoot.name = "MkII_BundleModel";
		PrefabRegistryHelper.SetLayerRecursively(modelRoot, mk2.gameObject.layer);

		StripVanillaVisuals(mk2, excludeRoot: modelRoot.transform);

		var instancedShader = PrefabMaterialHelper.ResolveStationeersShader(vanillaGun);
		PrefabMaterialHelper.RebindBundleShaders(modelRoot, instancedShader);

		var coloursTex = EmbeddedBundleLoader.FindAssetByNames<Texture2D>(bundle, "colours");
		Material bundleMaterial = null;
		var ownsBundleMaterial = false;
		foreach (var mr in modelRoot.GetComponentsInChildren<MeshRenderer>(true)) {
			var mats = mr.sharedMaterials;
			if (mats == null || mats.Length == 0) continue;

			var updated = false;
			for (var i = 0; i < mats.Length; i++) {
				var mat = mats[i];
				if (mat == null) continue;
				if (coloursTex != null && mat.mainTexture == null) {
					mat = new Material(mat) {
						name = "SprayerMkIIMaterial",
						mainTexture = coloursTex
					};
					mats[i] = mat;
					updated = true;
					if (bundleMaterial == null) {
						ownsBundleMaterial = true;
					}
				}
				bundleMaterial ??= mat;
			}
			if (updated) {
				mr.sharedMaterials = mats;
			}
		}

		// Clear stale vanilla renderer caches so Thing.Awake() registers the bundle renderers on spawn.
		// Keep vanilla's PaintableMaterial so painting resolves a valid swatch while our SetCustomColor
		// postfixes swap in the recoloured atlas material.
		mk2.Renderers?.Clear();
		mk2.RocketRenderers?.Clear();
		BaseMaterial = bundleMaterial;
		_ownsBaseMaterial = ownsBundleMaterial;
		mk2.PaintableMaterial = vanillaGun.PaintableMaterial;

		SprayerMkIIPlugin.Log.LogInfo($"Applied AssetBundle model '{modelAsset.name}' for {MkIIPrefabFactory.PrefabName}.");
		return modelRoot.GetComponentInChildren<MeshFilter>(true)?.sharedMesh != null;
	}

	private static AssetBundle LoadBundle() => BundleHandle.Load();

	/// <summary>Unloads the embedded AssetBundle on plugin shutdown.</summary>
	internal static void Shutdown() => BundleHandle.Unload(unloadAllLoadedObjects: false);

	private static void StripVanillaVisuals(SprayGun mk2, Transform excludeRoot) {
		// The FBX replaces only the gun body; keep the vanilla SprayPaintGunLever so the cloned Animator drives it.
		PrefabRegistryHelper.StripMeshComponents(
			mk2.gameObject,
			exclude: t => (excludeRoot != null && t.IsChildOf(excludeRoot))
				|| IsUnderNamedTransform(t, "SprayPaintGunLever"),
			stripLodGroups: true
		);
	}

	private static bool IsUnderNamedTransform(Transform t, string name) {
		for (var cur = t; cur != null; cur = cur.parent) {
			if (string.Equals(cur.name, name, StringComparison.OrdinalIgnoreCase)) {
				return true;
			}
		}
		return false;
	}

	private static void SetupTwinSlots(SprayGun mk2) {
		if (mk2.Slots == null || mk2.Slots.Count == 0) {
			SprayerMkIIPlugin.Log.LogWarning("Cloned SprayGun has no slots to configure.");
			return;
		}

		var primary = mk2.Slots[0];

		Interactable slot1Interactable = null;
		if (mk2.Interactables != null) {
			foreach (var item in mk2.Interactables) {
				if (item != null && item.Action == InteractableType.Slot1) {
					slot1Interactable = item;
					break;
				}
			}
		}

		primary.Parent = mk2;
		primary.StringKey = PrefabPatches.PrimarySlotKey;
		primary.StringHash = Animator.StringToHash(PrefabPatches.PrimarySlotKey);
		primary.Location = CreateMount(mk2.transform, "SlotLocation_Primary", PrimaryBayPos, PrimaryBayRot);
		primary.HidesOccupant = false;
		primary.OccupantCastsShadows = true;
		primary.Action = InteractableType.Slot1;
		primary._index = 0;

		var primaryCol = CreateSlotCollider(primary.Location, primary.Collider, "SlotCollider_Primary");
		if (primary.Collider != null && primary.Collider != primaryCol && primary.Collider.gameObject != mk2.gameObject) {
			Object.DestroyImmediate(primary.Collider.gameObject);
		}

		primary.Collider = primaryCol;
		if (slot1Interactable != null) {
			slot1Interactable.StringKey = PrefabPatches.PrimarySlotKey;
			slot1Interactable.StringHash = Animator.StringToHash(PrefabPatches.PrimarySlotKey);
			slot1Interactable.Collider = primaryCol;
			slot1Interactable.Slot = primary;
			primary.Interactable = slot1Interactable;
		}

		while (mk2.Slots.Count > 1) {
			mk2.Slots.RemoveAt(mk2.Slots.Count - 1);
		}

		var secondaryLoc = CreateMount(mk2.transform, "SlotLocation_Secondary", SecondaryBayPos, SecondaryBayRot);
		var secondaryCol = CreateSlotCollider(secondaryLoc, primaryCol, "SlotCollider_Secondary");

		var secondary = new Slot {
			StringKey = PrefabPatches.SecondarySlotKey,
			StringHash = Animator.StringToHash(PrefabPatches.SecondarySlotKey),
			Type = primary.Type,
			SpecificTypePrefabHashes = (int[])primary.SpecificTypePrefabHashes?.Clone(),
			Location = secondaryLoc,
			Parent = mk2,
			EntityControlMode = primary.EntityControlMode,
			UseInternalAtmosphere = primary.UseInternalAtmosphere,
			RealWorldScale = primary.RealWorldScale,
			ScaleMultiplier = primary.ScaleMultiplier,
			OccupantCastsShadows = true,
			HidesOccupant = false,
			IsHiddenInSeat = primary.IsHiddenInSeat,
			IsInteractable = primary.IsInteractable,
			IsSwappable = primary.IsSwappable,
			AllowDragging = primary.AllowDragging,
			IsLocked = false,
			Action = InteractableType.Slot2,
			Collider = secondaryCol,
			Size = primary.Size,
			_index = 1
		};

		// Register a matching Slot2 Interactable for in-world dragging. ParentInteractableIndex
		// must stay -1 (C# default 0 parents it under Interactables[0]) and Bounds must be cached.
		if (mk2.Interactables != null) {
			var secondaryInteractable = new Interactable {
				StringKey = PrefabPatches.SecondarySlotKey,
				StringHash = Animator.StringToHash(PrefabPatches.SecondarySlotKey),
				Parent = mk2,
				Collider = secondaryCol,
				FakeCollider = slot1Interactable?.FakeCollider,
				ParentInteractableIndex = slot1Interactable?.ParentInteractableIndex ?? -1,
				Action = InteractableType.Slot2,
				ActionName = slot1Interactable?.ActionName ?? string.Empty,
				Layer = slot1Interactable?.Layer ?? 0,
				CanKeyInteract = slot1Interactable?.CanKeyInteract ?? true,
				KeyMap = slot1Interactable?.KeyMap ?? string.Empty,
				JoinInProgressSync = slot1Interactable?.JoinInProgressSync ?? false,
				Bounds = slot1Interactable?.Bounds ?? new Bounds(Vector3.zero, secondaryCol.size),
				OriginalBounds = slot1Interactable?.OriginalBounds ?? new Bounds(Vector3.zero, secondaryCol.size),
				Slot = secondary,
				_index = mk2.Interactables.Count
			};
			secondaryInteractable.CacheBounds();
			secondary.Interactable = secondaryInteractable;
			mk2.Interactables.Add(secondaryInteractable);
		}

		mk2.Slots.Add(secondary);
	}

	private static BoxCollider CreateSlotCollider(Transform mount, BoxCollider template, string name) {
		var targetLayer = template != null ? template.gameObject.layer : mount.gameObject.layer;
		var go = new GameObject(name) { layer = targetLayer };
		go.transform.SetParent(mount, false);
		var box = go.AddComponent<BoxCollider>();
		box.isTrigger = template != null && template.isTrigger;
		box.center = Vector3.zero;
		box.size = template != null ? template.size : new Vector3(0.10f, 0.24f, 0.10f);
		return box;
	}

	private static Transform CreateMount(Transform parent, string name, Vector3 pos, Quaternion rot) {
		var mount = new GameObject(name).transform;
		mount.SetParent(parent, false);
		mount.localPosition = pos;
		mount.localRotation = rot;
		return mount;
	}

	/// <summary>
	/// Returns a cached or newly generated painted body material for <paramref name="swatch"/>.
	/// </summary>
	internal static Material GetPaintedMaterial(ColorSwatch swatch) {
		if (PrefabRegistryHelper.IsHeadless || BaseMaterial == null) {
			return swatch?.Normal;
		}

		if (swatch == null || !swatch.IsSet) {
			return BaseMaterial;
		}

		if (PaintedMaterials.TryGetValue(swatch.Index, out var cached) && cached != null) {
			return cached;
		}

		var srcTex = BaseMaterial.mainTexture;
		if (srcTex == null) {
			return BaseMaterial;
		}

		var targetColor = swatch.Color.a > 0.01f
			? (Color32)swatch.Color
			: (swatch.Normal != null ? (Color32)swatch.Normal.color : new Color32(255, 255, 255, 255));
		targetColor.a = 255;

		var recolouredTex = PrefabMaterialHelper.RemapColorBand(
			srcTex,
			PaintableOrangeRgb,
			channelTolerance: 40,
			targetColor,
			mipChain: true
		);
		if (recolouredTex == null) {
			return BaseMaterial;
		}
		recolouredTex.name = $"SprayerMkII_Colours_{swatch.Name}";

		var paintedMat = new Material(BaseMaterial) {
			name = $"SprayerMkII_{swatch.Name}",
			mainTexture = recolouredTex
		};

		PaintedMaterials[swatch.Index] = paintedMat;
		return paintedMat;
	}

	/// <summary>
	/// Applies the recoloured MkII body material matching <paramref name="thing"/>'s current custom colour.
	/// </summary>
	internal static void ApplyPaintedMaterial(Thing thing) {
		if (PrefabRegistryHelper.IsHeadless || thing == null || BaseMaterial == null) {
			return;
		}

		var targetMat = GetPaintedMaterial(thing.CustomColor);
		if (targetMat == null) {
			return;
		}

		var bundleModelRoot = thing.transform.Find("MkII_BundleModel");

		if (thing.Renderers != null && thing.Renderers.Count > 0) {
			foreach (var tr in thing.Renderers) {
				if (tr == null) {
					continue;
				}
				var renderer = tr.GetRenderer();
				var isBundleRenderer = bundleModelRoot != null && renderer != null && renderer.transform.IsChildOf(bundleModelRoot);
				var mats = tr.sharedMaterials;
				if (mats == null || mats.Length == 0) {
					continue;
				}

				var changed = false;
				for (var i = 0; i < mats.Length; i++) {
					if (isBundleRenderer || IsMkIIPaintableSlot(mats[i])) {
						if (mats[i] != targetMat) {
							mats[i] = targetMat;
							changed = true;
						}
					}
				}

				if (changed) {
					tr.sharedMaterials = mats;
					tr.RenderStateChanged();
					if (renderer != null) {
						renderer.sharedMaterials = mats;
					}
				}
			}
		} else if (bundleModelRoot != null) {
			foreach (var mr in bundleModelRoot.GetComponentsInChildren<MeshRenderer>(true)) {
				var mats = mr.sharedMaterials;
				var changed = false;
				for (var i = 0; i < mats.Length; i++) {
					if (mats[i] != targetMat) {
						mats[i] = targetMat;
						changed = true;
					}
				}
				if (changed) {
					mr.sharedMaterials = mats;
				}
			}
		}
	}

	private static bool IsMkIIPaintableSlot(Material mat) {
		if (mat == null) {
			return false;
		}
		if (mat == BaseMaterial) {
			return true;
		}
		foreach (var cached in PaintedMaterials.Values) {
			if (mat == cached) {
				return true;
			}
		}
		return false;
	}
}

/// <summary>
/// Reapplies the recoloured MkII body material after <see cref="Thing.SetCustomColor(bool)"/>.
/// </summary>
[HarmonyPatch(typeof(Thing), nameof(Thing.SetCustomColor), new[] { typeof(bool) })]
internal static class MkIISetCustomColorBoolPatch {
	[HarmonyPostfix]
	private static void Postfix(Thing __instance) {
		if (SprayerMkIIApi.IsMkII(__instance)) {
			MkIIModelBuilder.ApplyPaintedMaterial(__instance);
		}
	}
}

/// <summary>
/// Reapplies the recoloured MkII body material after <see cref="Thing.SetCustomColor(int, bool)"/>.
/// </summary>
[HarmonyPatch(typeof(Thing), nameof(Thing.SetCustomColor), new[] { typeof(int), typeof(bool) })]
internal static class MkIISetCustomColorIntPatch {
	[HarmonyPostfix]
	private static void Postfix(Thing __instance) {
		if (SprayerMkIIApi.IsMkII(__instance)) {
			MkIIModelBuilder.ApplyPaintedMaterial(__instance);
		}
	}
}

/// <summary>
/// Reapplies the recoloured MkII body material after <see cref="Thing.SetCustomColor(ColorSwatch)"/>.
/// </summary>
[HarmonyPatch(typeof(Thing), nameof(Thing.SetCustomColor), new[] { typeof(ColorSwatch) })]
internal static class MkIISetCustomColorSwatchPatch {
	[HarmonyPostfix]
	private static void Postfix(Thing __instance) {
		if (SprayerMkIIApi.IsMkII(__instance)) {
			MkIIModelBuilder.ApplyPaintedMaterial(__instance);
		}
	}
}
