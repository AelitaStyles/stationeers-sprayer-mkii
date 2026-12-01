// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using Assets.Scripts;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Electrical;
using HarmonyLib;
using Reagents;
using Stationeers.PrefabKit;
using UnityEngine;

namespace SprayerMkII;

/// <summary>
/// Registers display strings and the Tier 2 Tool Manufactory recipe for Spray Gun MkII.
/// </summary>
internal static class MkIIRegistration {
	internal const string DisplayName = "Spray Gun MkII";
	internal const string Description =
		"Holds a primary and secondary {SLOT:SprayCan} side by side to paint whole networks in stripes.";

	internal static void Initialize() {
		Localization.OnLanguageChanged -= RegisterLocalization;
		Localization.OnLanguageChanged += RegisterLocalization;
		RegisterLocalization();
	}

	internal static void Dispose() {
		Localization.OnLanguageChanged -= RegisterLocalization;
	}

	internal static void RegisterLocalization() {
		PrefabLocalization.RegisterThing(MkIIPrefabFactory.PrefabHash, DisplayName, Description);
		PrefabLocalization.RegisterSlot(PrefabPatches.PrimarySlotKey, PrefabPatches.PrimarySlotDisplayName);
		PrefabLocalization.RegisterSlot(PrefabPatches.SecondarySlotKey, PrefabPatches.SecondarySlotDisplayName);
	}

	internal static void RegisterRecipe() {
		var recipes = ToolManufactory.RecipeComparable;
		if (recipes == null) {
			SprayerMkIIPlugin.Log.LogWarning("ToolManufactory.RecipeComparable is null; skipping MkII recipe.");
			return;
		}

		var recipe = new Recipe {
			Steel = 10f,
			Silicon = 10f,
			Electrum = 5f,
			Time = 10f,
			Energy = 2000f
		};

		if (PrefabRecipeHelper.TryInjectRecipe(
			recipes,
			MkIIPrefabFactory.PrefabName,
			recipe,
			MachineTier.TierTwo,
			refreshList: true
		)) {
			SprayerMkIIPlugin.Log.LogInfo($"Registered Tier 2 Tool Manufactory recipe for {MkIIPrefabFactory.PrefabName}.");
		}
	}
}

[HarmonyPatch(typeof(Localization), nameof(Localization.LoadLanguageFilesFromXml))]
internal static class LocalizationLoadPatch {
	[HarmonyPostfix]
	private static void Postfix() => MkIIRegistration.RegisterLocalization();
}

[HarmonyPatch(typeof(WorldManager), nameof(WorldManager.AfterLoadDataFiles))]
internal static class WorldManagerAfterLoadDataFilesPatch {
	[HarmonyPrefix]
	private static void Prefix() {
		try {
			MkIIPrefabFactory.EnsureRegistered();
			MkIIRegistration.RegisterLocalization();
			MkIIRegistration.RegisterRecipe();
		} catch (Exception ex) {
			SprayerMkIIPlugin.Log.LogError($"Failed to register MkII recipe/localisation: {ex}");
		}
	}
}
