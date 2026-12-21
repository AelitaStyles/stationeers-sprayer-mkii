// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Stationeers.ModKit;
using Stationeers.PrefabKit;

namespace SprayerMkII;

/// <summary>
/// Registers Sprayer MkII's world-clear, prefab-clear, shutdown, and localisation hooks.
/// </summary>
internal static class SprayerMkIILifecycle {
	/// <summary>
	/// Populates <paramref name="lifecycle"/> with all mod reset and shutdown callbacks
	/// and registers localisation strings.
	/// </summary>
	internal static void Register(ModLifecycle lifecycle) {
		lifecycle.Clear();
		lifecycle.OnClearWorld(MultiplayerSync.ClearServerOverrides);
		lifecycle.OnClearWorld(SprayPatches.Reset);
		lifecycle.OnClearWorld(Doors.DoorPaintStore.Clear);
		lifecycle.OnBeforePopulateInputPrefabs(OnBeforePopulateInputPrefabs);
		lifecycle.OnBeforeStationpediaInitialize(MkIIPrefabFactory.RefreshThumbnail);
		lifecycle.OnBeforeLoadDataFiles(() => MkIIPrefabFactory.EnsureRegistered());
		lifecycle.OnClearPrefabs(PrefabCloneHelper.Reset);
		lifecycle.OnClearPrefabs(MkIIPrefabFactory.Reset);
		lifecycle.OnClearPrefabs(MkIIModelBuilder.Reset);
		lifecycle.OnClearPrefabs(PrefabPatches.Reset);
		lifecycle.OnClearPrefabs(MultiplayerSync.ClearServerOverrides);
		lifecycle.OnClearPrefabs(MeshPlaneSplitter.Reset);
		lifecycle.OnClearPrefabs(Doors.DoorMeshAssetLoader.Reset);
		lifecycle.OnShutdown(SprayPatches.Reset);
		lifecycle.OnShutdown(MultiplayerSync.ClearServerOverrides);
		lifecycle.OnShutdown(MkIIPrefabFactory.Reset);
		lifecycle.OnShutdown(MkIIModelBuilder.Reset);
		lifecycle.OnShutdown(PrefabPatches.Reset);
		lifecycle.OnShutdown(PrefabCloneHelper.Reset);
		lifecycle.OnShutdown(PrefabLocalization.Reset);
		lifecycle.OnShutdown(MkIIModelBuilder.Shutdown);
		lifecycle.OnShutdown(Doors.DoorPaintStore.Clear);
		lifecycle.OnShutdown(MeshPlaneSplitter.Reset);
		lifecycle.OnShutdown(Doors.DoorMeshAssetLoader.Reset);
		lifecycle.OnShutdown(SprayerMkIIApi.Shutdown);

		MkIIRegistration.RegisterLocalization();
	}

	private static void OnBeforePopulateInputPrefabs() {
		MkIIRegistration.RegisterLocalization();
		MkIIPrefabFactory.EnsureRegistered();
	}
}
