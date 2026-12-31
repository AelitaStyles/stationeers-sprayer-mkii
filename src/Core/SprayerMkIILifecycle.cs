// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Stationeers.ModKit;
using Stationeers.PrefabKit;

namespace SprayerMkII;

/// <summary>
/// Registers Sprayer MkII's world-clear, prefab-clear, data-load, shutdown, and localisation hooks.
/// </summary>
internal static class SprayerMkIILifecycle {
	/// <summary>
	/// Populates <paramref name="lifecycle"/> with all mod reset, registration, and shutdown callbacks
	/// and registers localisation strings.
	/// </summary>
	internal static void Register(ModLifecycle lifecycle) {
		lifecycle.Clear();

		lifecycle.OnClearWorld(SprayerMkIINetwork.ClearServerOverrides);
		lifecycle.OnClearWorld(SprayPatches.Reset);
		lifecycle.OnClearWorld(DoorPaintStore.Clear);
		lifecycle.OnClearWorld(FurniturePaintStore.Clear);

		lifecycle.OnBeforePopulateInputPrefabs(OnBeforePopulateInputPrefabs);
		lifecycle.OnBeforeStationpediaInitialize(MkIIPrefabFactory.RefreshThumbnail);
		lifecycle.OnBeforeLoadDataFiles(() => MkIIPrefabFactory.EnsureRegistered());
		lifecycle.OnAfterLoadDataFiles(OnAfterLoadDataFiles);
		lifecycle.OnCustomColorChanged(DoorPaintPatches.ReapplyIfPainted);
		lifecycle.OnCustomColorChanged(FurniturePaintPatches.ReapplyIfNeeded);
		lifecycle.OnCustomColorChanged(MkIIColorPatches.ApplyIfMkII);

		lifecycle.OnClearPrefabs(PrefabCloneHelper.Reset);
		lifecycle.OnClearPrefabs(MkIIPrefabFactory.Reset);
		lifecycle.OnClearPrefabs(MkIIModelBuilder.Reset);
		lifecycle.OnClearPrefabs(SprayGunPatches.Reset);
		lifecycle.OnClearPrefabs(SprayerMkIINetwork.ClearServerOverrides);
		lifecycle.OnClearPrefabs(DoorMeshAssetLoader.Reset);
		lifecycle.OnClearPrefabs(FurnitureMeshAssetLoader.Reset);
		lifecycle.OnClearPrefabs(FurniturePaintVisuals.Reset);
		lifecycle.OnClearPrefabs(MeshPlaneSplitter.Reset);

		lifecycle.OnShutdown(SprayPatches.Reset);
		lifecycle.OnShutdown(SprayerMkIINetwork.ClearServerOverrides);
		lifecycle.OnShutdown(MkIIPrefabFactory.Reset);
		lifecycle.OnShutdown(MkIIModelBuilder.Reset);
		lifecycle.OnShutdown(SprayGunPatches.Reset);
		lifecycle.OnShutdown(PrefabCloneHelper.Reset);
		lifecycle.OnShutdown(PrefabLocalization.Reset);
		lifecycle.OnShutdown(MkIIModelBuilder.Shutdown);
		lifecycle.OnShutdown(DoorPaintStore.Clear);
		lifecycle.OnShutdown(FurniturePaintStore.Clear);
		lifecycle.OnShutdown(DoorMeshAssetLoader.Reset);
		lifecycle.OnShutdown(FurnitureMeshAssetLoader.Reset);
		lifecycle.OnShutdown(FurniturePaintVisuals.Reset);
		lifecycle.OnShutdown(MeshPlaneSplitter.Reset);
		lifecycle.OnShutdown(SprayerMkIIApi.Shutdown);
		lifecycle.OnShutdown(SprayerMkIIConfig.Dispose);

		MkIIRegistrar.RegisterLocalization();
	}

	/// <summary>Ensures localisation and the MkII prefab exist before fabricator UI lists populate.</summary>
	private static void OnBeforePopulateInputPrefabs() {
		MkIIRegistrar.RegisterLocalization();
		MkIIPrefabFactory.EnsureRegistered();
	}

	/// <summary>Ensures the MkII prefab, localisation, Tier 2 recipe, and gun efficiency are applied after data load.</summary>
	private static void OnAfterLoadDataFiles() {
		MkIIPrefabFactory.EnsureRegistered();
		MkIIRegistrar.RegisterLocalization();
		MkIIRegistrar.RegisterRecipe();
		SprayGunPatches.RefreshSprayGuns();
	}
}
