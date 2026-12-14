// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using Assets.Scripts;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Electrical;
using HarmonyLib;
using Reagents;
using Stationeers.PrefabKit;

namespace SprayerMkII;

/// <summary>
/// Registers display strings and the Tier 2 Tool Manufactory recipe for Spray Gun MkII.
/// </summary>
internal static class MkIIRegistration {
	internal const string DisplayName = "Spray Gun MkII";
	internal const string Description =
		"Holds two {SLOT:SprayCan} cans side by side for striped network painting.";

	/// <summary>
	/// Subscribes to language changes and registers initial MkII display strings.
	/// </summary>
	internal static void Initialize() {
		Localization.OnLanguageChanged -= RegisterLocalization;
		Localization.OnLanguageChanged += RegisterLocalization;
		RegisterLocalization();
	}

	/// <summary>
	/// Unsubscribes from language change events on plugin shutdown.
	/// </summary>
	internal static void Dispose() {
		Localization.OnLanguageChanged -= RegisterLocalization;
	}

	/// <summary>
	/// Registers the MkII display name, description, and primary/secondary slot labels.
	/// </summary>
	internal static void RegisterLocalization() {
		PrefabLocalization.RegisterThing(MkIIPrefabFactory.PrefabHash, DisplayName, Description);
		PrefabLocalization.RegisterSlot(PrefabPatches.PrimarySlotKey, PrefabPatches.PrimarySlotDisplayName);
		PrefabLocalization.RegisterSlot(PrefabPatches.SecondarySlotKey, PrefabPatches.SecondarySlotDisplayName);
	}

	/// <summary>
	/// Injects the Tier 2 Tool Manufactory recipe for Spray Gun MkII.
	/// </summary>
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

/// <summary>
/// Registers the MkII prefab, localisation, and Tool Manufactory recipe once game data loads.
/// </summary>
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
