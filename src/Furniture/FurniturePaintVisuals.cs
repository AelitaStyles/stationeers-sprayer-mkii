// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Runtime.CompilerServices;
using Assets.Scripts.Objects;
using Stationeers.ModKit;
using Stationeers.PrefabKit;
using UnityEngine;

namespace SprayerMkII;

/// <summary>
/// Applies two-tone Primary/Secondary paint swatches and optional external tabletop surface
/// overrides (e.g. Cozy Living wood) onto supported <see cref="Structure"/> furniture renderers.
/// </summary>
internal static class FurniturePaintVisuals {
	private sealed class RendererBaseline {
		public Mesh OriginalMesh;
		public Material[] OriginalMaterials;
		public Mesh LastAppliedMesh;
	}

	private static readonly ConditionalWeakTable<MeshRenderer, RendererBaseline> Baselines = new();

	/// <summary>Releases cached furniture materials on <c>Prefab.Clear</c> or plugin shutdown.</summary>
	internal static void Reset() => FurnitureMaterialResolver.Reset();

	/// <summary>Refreshes a furniture piece's visuals from its paint state and any external primary override.</summary>
	internal static void Refresh(Structure furniture) {
		if (PrefabRegistryHelper.IsHeadless || !ThingLifetime.IsAlive(furniture) || furniture.IsCursor || !furniture.IsStructureCompleted) {
			return;
		}

		FurnitureKind kind = FurniturePaintCatalog.Classify(furniture);
		if (kind == FurnitureKind.None) {
			return;
		}

		FurniturePaintState state = FurniturePaintStore.Get(furniture.ReferenceId);
		Material primaryOverride = kind == FurnitureKind.Table
			? SprayerMkIIApi.ResolveFurniturePrimaryOverride(furniture)
			: null;
		Material secondaryOverride = FurniturePaintCatalog.SupportsTwoTonePainting(furniture)
			? SprayerMkIIApi.ResolveFurnitureSecondaryOverride(furniture)
			: null;

		if (state.IsDefault && primaryOverride == null && secondaryOverride == null) {
			RestoreIfModified(furniture);
			return;
		}

		int vanillaColor = AttackInteractionHelper.GetVanillaColorIndex(furniture);
		state.Resolve(vanillaColor, out int primary, out int secondary);

		Material primaryMat = AttackInteractionHelper.ResolveSwatchMaterial(primary);
		Material secondaryMat = AttackInteractionHelper.ResolveSwatchMaterial(secondary);

		MeshRenderer[] renderers = furniture.GetComponentsInChildren<MeshRenderer>(true);
		for (int i = 0; i < renderers.Length; i++) {
			ApplyToRenderer(furniture, kind, renderers[i], primary, primaryMat, secondary, secondaryMat, primaryOverride, secondaryOverride);
		}
	}

	/// <summary>Restores any previously modified furniture renderers back to their original mesh and materials.</summary>
	internal static void RestoreIfModified(Structure furniture) {
		if (PrefabRegistryHelper.IsHeadless || !ThingLifetime.IsAlive(furniture) || furniture.IsCursor) {
			return;
		}

		MeshRenderer[] renderers = furniture.GetComponentsInChildren<MeshRenderer>(true);
		bool restoredAny = false;
		for (int i = 0; i < renderers.Length; i++) {
			if (TryRestoreRenderer(furniture, renderers[i])) {
				restoredAny = true;
			}
		}

		if (restoredAny && furniture.CustomColor != null && furniture.CustomColor.IsSet) {
			furniture.SetCustomColor(furniture.CustomColor);
		}
	}

	private static bool TryRestoreRenderer(Structure furniture, MeshRenderer mr) {
		if (mr == null || !Baselines.TryGetValue(mr, out RendererBaseline baseline)) {
			return false;
		}

		Baselines.Remove(mr);
		if (baseline.OriginalMesh != null) {
			PrefabMeshOverrideHelper.SwapRendererMesh(furniture, mr.transform, baseline.OriginalMesh);
		}
		if (baseline.OriginalMaterials != null) {
			PrefabRegistryHelper.ApplySharedMaterials(furniture, mr, baseline.OriginalMaterials, notifyRenderStateChanged: true);
		}
		return true;
	}

	private static void ApplyToRenderer(
		Structure furniture,
		FurnitureKind kind,
		MeshRenderer mr,
		int primarySwatch,
		Material primaryMat,
		int secondarySwatch,
		Material secondaryMat,
		Material primaryOverride,
		Material secondaryOverride
	) {
		if (!TryPrepareRenderer(furniture, mr, out MeshFilter mf, out RendererBaseline baseline)) {
			return;
		}

		if (FurniturePaintCatalog.IsClassicTwoSubmeshChair(furniture.PrefabName) && baseline.OriginalMaterials.Length >= 2) {
			ApplyClassicChair(furniture, mr, mf, baseline, primaryMat, secondaryMat, secondaryOverride);
			return;
		}

		int splitMask = FurnitureMaterialResolver.ComputePaintableMask(furniture, baseline.OriginalMaterials);
		if (splitMask == 0 || !TryResolveReadableMesh(furniture, mr, baseline.OriginalMesh, out Mesh readable)) {
			return;
		}

		bool hasPrimaryWood = primaryOverride != null;
		bool hasSecondaryWood = secondaryOverride != null;
		FurnitureZoneSplitMode splitMode = ResolveSplitMode(furniture, kind, hasPrimaryWood);
		SplitFurnitureMesh split = FurnitureZoneMeshSplitter.GetOrCreate(
			readable,
			splitMask,
			splitMode,
			remapSecondaryToSwatch: !hasSecondaryWood && secondarySwatch >= 0,
			projectWoodUvs: hasPrimaryWood,
			projectSecondaryWoodUvs: hasSecondaryWood
		);
		if (split == null || split.Mesh == null) {
			return;
		}

		if (mf.sharedMesh != split.Mesh) {
			PrefabMeshOverrideHelper.SwapRendererMesh(furniture, mr.transform, split.Mesh);
		}
		baseline.LastAppliedMesh = split.Mesh;

		Material[] mats = FurnitureMaterialResolver.BuildSplitMaterials(
			kind,
			split,
			splitMode,
			baseline.OriginalMaterials,
			primarySwatch,
			primaryMat,
			secondaryMat,
			primaryOverride,
			secondaryOverride
		);
		PrefabRegistryHelper.ApplySharedMaterials(furniture, mr, mats, notifyRenderStateChanged: true);
	}

	private static bool TryPrepareRenderer(
		Structure furniture,
		MeshRenderer mr,
		out MeshFilter mf,
		out RendererBaseline baseline
	) {
		mf = null;
		baseline = null;
		if (mr == null || ShouldSkipRenderer(furniture, mr)) {
			return false;
		}

		mf = mr.GetComponent<MeshFilter>();
		if (mf == null || mf.sharedMesh == null) {
			return false;
		}

		baseline = EnsureBaseline(furniture, mr, mf);
		return baseline != null && baseline.OriginalMaterials != null && baseline.OriginalMaterials.Length > 0;
	}

	private static void ApplyClassicChair(
		Structure furniture,
		MeshRenderer mr,
		MeshFilter mf,
		RendererBaseline baseline,
		Material primaryMat,
		Material secondaryMat,
		Material secondaryOverride
	) {
		Mesh targetMesh = baseline.OriginalMesh;
		if (secondaryOverride != null && baseline.OriginalMesh != null && baseline.OriginalMesh.isReadable) {
			SplitFurnitureMesh split = FurnitureZoneMeshSplitter.GetOrCreate(
				baseline.OriginalMesh,
				splitSubmeshMask: 1 << 1,
				FurnitureZoneSplitMode.WholeSubmeshSecondary,
				remapSecondaryToSwatch: false,
				projectWoodUvs: false,
				projectSecondaryWoodUvs: true
			);
			if (split?.Mesh != null) {
				targetMesh = split.Mesh;
			}
		}

		if (targetMesh != null && mf.sharedMesh != targetMesh) {
			PrefabMeshOverrideHelper.SwapRendererMesh(furniture, mr.transform, targetMesh);
		}
		baseline.LastAppliedMesh = targetMesh;

		var mats = (Material[])baseline.OriginalMaterials.Clone();
		if (primaryMat != null) {
			mats[0] = primaryMat;
		}
		Material baseMat = secondaryOverride != null ? secondaryOverride : secondaryMat;
		if (baseMat != null) {
			mats[1] = baseMat;
		}
		PrefabRegistryHelper.ApplySharedMaterials(furniture, mr, mats, notifyRenderStateChanged: true);
	}

	private static RendererBaseline EnsureBaseline(Structure furniture, MeshRenderer mr, MeshFilter mf) {
		Mesh currentMesh = mf.sharedMesh;
		if (Baselines.TryGetValue(mr, out RendererBaseline existing)) {
			if (currentMesh == existing.OriginalMesh || currentMesh == existing.LastAppliedMesh) {
				return existing;
			}
			Baselines.Remove(mr);
		}

		Material[] currentMats = mr.sharedMaterials;
		if (currentMats == null || currentMats.Length == 0) {
			return null;
		}

		var baseline = new RendererBaseline {
			OriginalMesh = currentMesh,
			OriginalMaterials = FurnitureMaterialResolver.BuildUnpaintedBaseline(furniture, currentMats),
			LastAppliedMesh = currentMesh
		};
		Baselines.Add(mr, baseline);
		return baseline;
	}

	private static bool TryResolveReadableMesh(Structure furniture, MeshRenderer mr, Mesh originalMesh, out Mesh readable) =>
		ReadableMeshResolver.TryResolveReadableMesh(
			originalMesh,
			() => FurnitureMeshAssetLoader.TryGetReadableMesh(furniture.PrefabName, mr.gameObject.name, out Mesh loaded) ? loaded : null,
			out readable
		);

	private static FurnitureZoneSplitMode ResolveSplitMode(Structure furniture, FurnitureKind kind, bool hasWood) {
		if (kind == FurnitureKind.Bed) {
			return FurnitureZoneSplitMode.BedFrame;
		}
		if (kind == FurnitureKind.Table && hasWood && FurniturePaintCatalog.IsRectangularTable(furniture.PrefabName)) {
			return FurnitureZoneSplitMode.RectangularTableWood;
		}
		return FurnitureZoneSplitMode.StandardSwatch;
	}

	private static bool ShouldSkipRenderer(Structure furniture, MeshRenderer mr) {
		Transform current = mr.transform;
		while (current != null && current != furniture.transform) {
			if (ShouldSkipTransformName(current.name)) {
				return true;
			}
			current = current.parent;
		}
		return false;
	}

	private static bool ShouldSkipTransformName(string name) =>
		name.IndexOf("Switch", StringComparison.OrdinalIgnoreCase) >= 0
		|| name.IndexOf("Glass", StringComparison.OrdinalIgnoreCase) >= 0
		|| name.IndexOf("Window", StringComparison.OrdinalIgnoreCase) >= 0
		|| name.IndexOf("StatusLight", StringComparison.OrdinalIgnoreCase) >= 0
		|| name.IndexOf("Broken", StringComparison.OrdinalIgnoreCase) >= 0
		|| name.IndexOf("Destroyed", StringComparison.OrdinalIgnoreCase) >= 0
		|| string.Equals(name, "Display", StringComparison.OrdinalIgnoreCase)
		|| string.Equals(name, "DiegeticDisplays", StringComparison.OrdinalIgnoreCase);
}
