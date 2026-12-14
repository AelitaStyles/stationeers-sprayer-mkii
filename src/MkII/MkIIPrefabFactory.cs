// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.UI;
using HarmonyLib;
using Stationeers.PrefabKit;
using UnityEngine;
using Object = UnityEngine.Object;

namespace SprayerMkII;

/// <summary>
/// Clones the vanilla ItemSprayGun prefab, applies the MkII model and twin slots,
/// renders an inventory thumbnail, and registers ItemSprayGunMkII with Stationeers.
/// </summary>
internal static class MkIIPrefabFactory {
	internal const string PrefabName = "ItemSprayGunMkII";
	internal const string VanillaPrefabName = "ItemSprayGun";
	internal static readonly int PrefabHash = Animator.StringToHash(PrefabName);

	internal static SprayGun MkIIPrefab { get; private set; }
	private static readonly Dictionary<int, Sprite> PaintedThumbnails = new();

	/// <summary>
	/// Clears cached prefab references and destroys generated painted thumbnail sprites and textures.
	/// </summary>
	internal static void Reset() {
		MkIIPrefab = null;
		foreach (var sprite in PaintedThumbnails.Values) {
			if (sprite == null) continue;
			if (sprite.texture != null) {
				Object.Destroy(sprite.texture);
			}
			Object.Destroy(sprite);
		}
		PaintedThumbnails.Clear();
	}

	/// <summary>
	/// Clones <c>ItemSprayGun</c>, applies the MkII model and dual bays, renders its thumbnail, and registers it once.
	/// </summary>
	internal static SprayGun EnsureRegistered() {
		if (MkIIPrefab != null) {
			return MkIIPrefab;
		}

		if (Prefab.Find<SprayGun>(PrefabName) is { } existing) {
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
			PrefabPatches.ApplyGunEfficiency(clone);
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
		if (MkIIPrefab.Thumbnail != null && MkIIPrefab.Thumbnail != vanillaGun?.Thumbnail) {
			PrefabRegistryHelper.SyncInputPrefabsThumbnail(MkIIPrefab);
			return;
		}

		AssignThumbnail(MkIIPrefab, vanillaGun);
		PrefabRegistryHelper.SyncInputPrefabsThumbnail(MkIIPrefab);
	}

	private static void AssignThumbnail(SprayGun mk2, SprayGun vanillaGun) {
		if (PrefabRegistryHelper.IsHeadless) {
			return;
		}

		try {
			var sprite = RenderThumbnailSprite(mk2);
			if (sprite != null) {
				mk2.Thumbnail = sprite;
				mk2.Thumbnails = new[] { sprite };
				return;
			}
		} catch (Exception ex) {
			SprayerMkIIPlugin.Log.LogWarning($"Thumbnail render failed, falling back to vanilla icon: {ex.Message}");
		}

		if (vanillaGun != null) {
			mk2.Thumbnail ??= vanillaGun.Thumbnail;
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
/// Registers localisation and the MkII prefab before fabricator input lists are populated.
/// </summary>
[HarmonyPatch(typeof(InputPrefabs), nameof(InputPrefabs.PopulateList))]
internal static class InputPrefabsPopulateListPatch {
	[HarmonyPrefix]
	private static void Prefix() {
		try {
			MkIIRegistration.RegisterLocalization();
			MkIIPrefabFactory.EnsureRegistered();
		} catch (Exception ex) {
			SprayerMkIIPlugin.Log.LogError($"Failed to register {MkIIPrefabFactory.PrefabName} before InputPrefabs.PopulateList: {ex}");
		}
	}
}

/// <summary>
/// Refreshes the MkII thumbnail before Stationpedia builds its item icons.
/// </summary>
[HarmonyPatch(typeof(Stationpedia), nameof(Stationpedia.Initialize))]
internal static class StationpediaInitializePatch {
	[HarmonyPrefix]
	private static void Prefix() => MkIIPrefabFactory.RefreshThumbnail();
}

/// <summary>
/// Registers the MkII prefab before world save data is loaded.
/// </summary>
[HarmonyPatch(typeof(WorldManager), nameof(WorldManager.BeforeLoadDataFiles))]
internal static class WorldManagerBeforeLoadDataFilesPatch {
	[HarmonyPrefix]
	private static void Prefix() {
		try {
			MkIIPrefabFactory.EnsureRegistered();
		} catch (Exception ex) {
			SprayerMkIIPlugin.Log.LogError($"Failed to register {MkIIPrefabFactory.PrefabName}: {ex}");
		}
	}
}

/// <summary>
/// Supplies painted inventory thumbnails for spawned MkII spray guns.
/// </summary>
[HarmonyPatch(typeof(Thing), nameof(Thing.GetThumbnail), new Type[0])]
internal static class MkIIGetThumbnailPatch {
	[HarmonyPostfix]
	private static void Postfix(Thing __instance, ref Sprite __result) {
		if (__instance == null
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
}

/// <summary>
/// Supplies painted thumbnails for static prefab thumbnail lookups on the MkII spray gun.
/// </summary>
[HarmonyPatch(typeof(Thing), nameof(Thing.GetThumbnail), new[] { typeof(Thing), typeof(int) })]
internal static class MkIIGetThumbnailStaticPatch {
	[HarmonyPostfix]
	private static void Postfix(Thing prefab, int colorIndex, ref Sprite __result) {
		if (prefab == null || prefab.PrefabHash != MkIIPrefabFactory.PrefabHash || colorIndex < 0) {
			return;
		}

		var swatch = GameManager.GetColorSwatch(colorIndex);
		if (swatch != null && swatch.IsSet) {
			__result = MkIIPrefabFactory.GetOrRenderPaintedThumbnail(swatch, colorIndex) ?? __result;
		}
	}
}
