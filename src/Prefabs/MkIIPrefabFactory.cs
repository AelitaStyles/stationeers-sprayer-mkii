// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Items;
using HarmonyLib;
using Stationeers.PrefabKit;
using UnityEngine;

namespace SprayerMkII;

/// <summary>
/// Clones the vanilla ItemSprayGun prefab, applies the MkII model and twin slots,
/// renders an inventory thumbnail, and registers ItemSprayGunMkII with Stationeers.
/// </summary>
internal static class MkIIPrefabFactory {
	/// <summary>Prefab name of the custom dual-can Spray Gun MkII.</summary>
	internal const string PrefabName = "ItemSprayGunMkII";
	/// <summary>Prefab name of the vanilla Spray Gun cloned to build MkII.</summary>
	internal const string VanillaPrefabName = "ItemSprayGun";
	/// <summary>Hashed prefab identifier matching <see cref="PrefabName"/>.</summary>
	internal static readonly int PrefabHash = Animator.StringToHash(PrefabName);

	/// <summary>Registered <c>ItemSprayGunMkII</c> prefab instance, or <c>null</c> before registration.</summary>
	internal static SprayGun MkIIPrefab { get; private set; }
	private static readonly Dictionary<int, Sprite> PaintedThumbnails = new();

	/// <summary>
	/// Clears cached prefab references and destroys generated painted thumbnail sprites and textures.
	/// </summary>
	internal static void Reset() {
		MkIIPrefab = null;
		PrefabCacheCleanup.DestroyAndClear(PaintedThumbnails);
	}

	/// <summary>
	/// Clones <c>ItemSprayGun</c>, applies the MkII model and dual bays, renders its thumbnail, and registers it once.
	/// </summary>
	internal static SprayGun EnsureRegistered() {
		if (MkIIPrefab != null) {
			return MkIIPrefab;
		}

		var existing = Prefab.Find<SprayGun>(PrefabName);
		if (existing != null) {
			MkIIPrefab = existing;
			return existing;
		}

		var vanillaGun = Prefab.Find<SprayGun>(VanillaPrefabName);
		if (vanillaGun == null) {
			SprayerMkIIPlugin.Log.LogError($"Could not find vanilla prefab '{VanillaPrefabName}' to clone.");
			return null;
		}

		var mk2 = PrefabCloneHelper.CloneDormant(vanillaGun, PrefabName, clone => {
			clone.RecipeTier = MachineTier.TierTwo;
			MkIIModelBuilder.ApplyModelAndSlots(clone, vanillaGun);
			SprayGunPatches.ApplyGunEfficiency(clone);
		});
		if (mk2 == null) {
			SprayerMkIIPlugin.Log.LogError("Cloned prefab is missing SprayGun component.");
			return null;
		}

		AssignThumbnail(mk2, vanillaGun);
		PrefabRegistryHelper.RegisterCraftableDynamicThing(mk2, MachineTier.TierTwo, mk2.Thumbnail);

		MkIIPrefab = mk2;
		SprayerMkIIPlugin.Log.LogInfo($"Registered custom prefab '{PrefabName}' (hash {PrefabHash}).");
		return mk2;
	}

	/// <summary>
	/// Re-renders or re-syncs the MkII thumbnail with <see cref="InputPrefabs"/> once fabricator lists exist.
	/// </summary>
	internal static void RefreshThumbnail() {
		if (PrefabRegistryHelper.IsHeadless || MkIIPrefab == null) {
			return;
		}

		var vanillaGun = Prefab.Find<SprayGun>(VanillaPrefabName);
		var vanillaThumb = vanillaGun != null ? vanillaGun.Thumbnail : null;
		if (MkIIPrefab.Thumbnail != null && MkIIPrefab.Thumbnail != vanillaThumb) {
			PrefabRegistryHelper.SyncInputPrefabsThumbnail(MkIIPrefab);
			return;
		}

		AssignThumbnail(MkIIPrefab, vanillaGun);
		PrefabRegistryHelper.SyncInputPrefabsThumbnail(MkIIPrefab);
	}

	/// <summary>Renders and assigns the MkII inventory thumbnail, falling back to vanilla's icon on failure.</summary>
	private static void AssignThumbnail(SprayGun mk2, SprayGun vanillaGun) {
		if (PrefabRegistryHelper.IsHeadless) {
			return;
		}

		var sprite = RenderThumbnailSprite(mk2);
		if (sprite != null) {
			mk2.Thumbnail = sprite;
			mk2.Thumbnails = new[] { sprite };
			return;
		}

		SprayerMkIIPlugin.Log.LogWarning("Thumbnail render returned null, falling back to vanilla icon.");
		if (vanillaGun != null) {
			if (mk2.Thumbnail == null) {
				mk2.Thumbnail = vanillaGun.Thumbnail;
			}
			if (mk2.Thumbnails == null || mk2.Thumbnails.Length == 0) {
				mk2.Thumbnails = vanillaGun.Thumbnails;
			}
		}
	}

	/// <summary>
	/// Returns a cached or newly rendered painted inventory thumbnail for the MkII in <paramref name="swatch"/>.
	/// </summary>
	internal static Sprite GetOrRenderPaintedThumbnail(ColorSwatch swatch, int colorIndex) {
		if (PrefabRegistryHelper.IsHeadless || MkIIPrefab == null || swatch == null || !swatch.IsSet || colorIndex < 0) {
			return null;
		}

		if (PaintedThumbnails.TryGetValue(colorIndex, out var cached) && cached != null) {
			return cached;
		}

		// Guard atlas pixel remapping in MkIIModelBuilder.GetPaintedMaterial; RenderSprite already catches render failures.
		try {
			var sprite = RenderThumbnailSprite(MkIIPrefab, swatch);
			if (sprite != null) {
				PaintedThumbnails[colorIndex] = sprite;
				return sprite;
			}
		} catch (Exception ex) {
			SprayerMkIIPlugin.Log.LogWarning($"Painted thumbnail render failed for swatch '{swatch.Name}': {ex.Message}");
		}

		return null;
	}

	/// <summary>Renders an off-screen 3D sprite of the MkII prefab, optionally tinted to <paramref name="swatch"/>.</summary>
	private static Sprite RenderThumbnailSprite(SprayGun mk2, ColorSwatch swatch = null) {
		var paintedMat = swatch != null && swatch.IsSet
			? MkIIModelBuilder.GetPaintedMaterial(swatch)
			: null;

		Func<Material, Material> materialOverride = paintedMat != null
			? mat => mat == MkIIModelBuilder.BaseMaterial ? paintedMat : mat
			: null;

		return PrefabThumbnailRenderer.RenderSprite(
			mk2,
			viewDir: new Vector3(-0.52f, 0.28f, 0.81f),
			cameraRollDeg: -18f,
			padRatio: 0.02f,
			renderSize: 512,
			spriteName: swatch != null ? $"{PrefabName}_Thumb_{swatch.Name}" : $"{PrefabName}_Thumb",
			trackForReset: swatch == null,
			softShadows: true,
			ambientLight: new Color(0.05f, 0.05f, 0.06f),
			materialOverride: materialOverride
		);
	}
}

/// <summary>
/// Supplies painted inventory and prefab thumbnail sprites for <c>ItemSprayGunMkII</c>.
/// </summary>
[HarmonyPatch]
internal static class MkIIPrefabPatches {
	/// <summary>Supplies painted inventory thumbnails for spawned MkII spray guns.</summary>
	[HarmonyPostfix]
	[HarmonyPatch(typeof(Thing), nameof(Thing.GetThumbnail), new Type[0])]
	private static void GetThumbnailInstancePostfix(Thing __instance, ref Sprite __result) {
		if (PrefabRegistryHelper.IsHeadless
			|| __instance == null
			|| __instance.PrefabHash != MkIIPrefabFactory.PrefabHash
			|| __instance.CustomColor == null
			|| !__instance.CustomColor.IsSet) {
			return;
		}

		var colorIndex = GameManager.GetColorIndex(__instance.CustomColor);
		if (colorIndex >= 0) {
			__result = MkIIPrefabFactory.GetOrRenderPaintedThumbnail(__instance.CustomColor, colorIndex) ?? __result;
		}
	}

	/// <summary>Supplies painted thumbnails for static prefab thumbnail lookups on the MkII spray gun.</summary>
	[HarmonyPostfix]
	[HarmonyPatch(typeof(Thing), nameof(Thing.GetThumbnail), typeof(Thing), typeof(int))]
	private static void GetThumbnailStaticPostfix(Thing prefab, int colorIndex, ref Sprite __result) {
		if (PrefabRegistryHelper.IsHeadless
			|| prefab == null
			|| prefab.PrefabHash != MkIIPrefabFactory.PrefabHash
			|| colorIndex < 0) {
			return;
		}

		var swatch = GameManager.GetColorSwatch(colorIndex);
		if (swatch != null && swatch.IsSet) {
			__result = MkIIPrefabFactory.GetOrRenderPaintedThumbnail(swatch, colorIndex) ?? __result;
		}
	}
}
