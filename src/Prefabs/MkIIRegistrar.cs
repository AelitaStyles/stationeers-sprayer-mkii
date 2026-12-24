// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Electrical;
using Reagents;
using Stationeers.PrefabKit;

namespace SprayerMkII;

/// <summary>
/// Registers display strings and the Tier 2 Tool Manufactory recipe for Spray Gun MkII.
/// </summary>
internal static class MkIIRegistrar {
	/// <summary>Localised display name for Spray Gun MkII.</summary>
	internal const string DisplayName = "Spray Gun MkII";

	/// <summary>Localised Stationpedia and tooltip description for Spray Gun MkII.</summary>
	internal const string Description =
		"Holds two {SLOT:SprayCan} cans side by side for striped network painting.";

	/// <summary>
	/// Registers the MkII display name, description, and primary/secondary slot labels.
	/// <see cref="PrefabLocalization"/> automatically reapplies these on XML language reloads.
	/// </summary>
	internal static void RegisterLocalization() {
		PrefabLocalization.RegisterThing(MkIIPrefabFactory.PrefabHash, DisplayName, Description);
		PrefabLocalization.RegisterSlot(SprayGunPatches.PrimarySlotKey, SprayGunPatches.PrimarySlotDisplayName);
		PrefabLocalization.RegisterSlot(SprayGunPatches.SecondarySlotKey, SprayGunPatches.SecondarySlotDisplayName);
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
