// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Runtime.CompilerServices;
using Assets.Scripts;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Structures;
using Stationeers.ModKit;
using Stationeers.PrefabKit;
using UnityEngine;

namespace SprayerMkII.Doors;

/// <summary>
/// Applies independent front/back and wall/door-leaf paint swatches to <see cref="Door"/> renderers,
/// splitting readable meshes along the door's centreline and preserving Delightful Diegetics / Cozy Living overrides.
/// </summary>
internal static class DoorPaintVisuals {
	/// <summary>Cached pre-split mesh, split descriptor, and unpainted baseline materials for one door renderer.</summary>
	private sealed class RendererBaseline {
		/// <summary>Original unsplit mesh captured before splitting.</summary>
		public Mesh OriginalMesh;
		/// <summary>Cached plane-split mesh descriptor for this renderer.</summary>
		public SplitPlaneMesh Split;
		/// <summary>Original unpainted material slots matching <see cref="OriginalMesh"/>.</summary>
		public Material[] OriginalMaterials;
	}

	private static readonly ConditionalWeakTable<MeshRenderer, RendererBaseline> Baselines = new();

	/// <summary>Re-applies custom front/back wall and door-leaf colours if <paramref name="door"/> has custom paint.</summary>
	internal static void ApplyIfPainted(Door door) {
		if (PrefabRegistryHelper.IsHeadless || !ThingLifetime.IsAlive(door) || door.IsCursor || !door.IsStructureCompleted) {
			return;
		}

		DoorPaintState state = DoorPaintStore.Get(door.ReferenceId);
		if (state.IsDefault) {
			return;
		}

		int vanillaColor = AttackInteractionHelper.GetVanillaColorIndex(door);
		state.Resolve(vanillaColor, out int frontWall, out int frontDoor, out int backWall, out int backDoor);

		Material frontWallMat = AttackInteractionHelper.ResolveSwatchMaterial(frontWall);
		Material backWallMat = AttackInteractionHelper.ResolveSwatchMaterial(backWall);
		Material frontDoorMat = AttackInteractionHelper.ResolveSwatchMaterial(frontDoor);
		Material backDoorMat = AttackInteractionHelper.ResolveSwatchMaterial(backDoor);

		MeshRenderer[] renderers = door.GetComponentsInChildren<MeshRenderer>(true);
		for (int i = 0; i < renderers.Length; i++) {
			ApplyToRenderer(door, renderers[i], frontWallMat, backWallMat, frontDoorMat, backDoorMat);
		}
	}

	/// <summary>Restores any previously split door renderers back to their original mesh and materials.</summary>
	internal static void RestoreIfSplit(Door door) {
		if (PrefabRegistryHelper.IsHeadless || !ThingLifetime.IsAlive(door) || door.IsCursor) {
			return;
		}

		MeshRenderer[] renderers = door.GetComponentsInChildren<MeshRenderer>(true);
		bool restoredAny = false;
		for (int i = 0; i < renderers.Length; i++) {
			if (TryRestoreRenderer(door, renderers[i])) {
				restoredAny = true;
			}
		}

		if (restoredAny && door.CustomColor != null && door.CustomColor.IsSet) {
			door.SetCustomColor(door.CustomColor);
		}
	}

	/// <summary>Restores a single split renderer back to its original mesh and materials.</summary>
	private static bool TryRestoreRenderer(Door door, MeshRenderer mr) {
		if (mr == null || !Baselines.TryGetValue(mr, out RendererBaseline baseline)) {
			return false;
		}
		Baselines.Remove(mr);
		if (baseline.OriginalMesh != null) {
			PrefabMeshOverrideHelper.SwapRendererMesh(door, mr.transform, baseline.OriginalMesh);
		}
		if (baseline.OriginalMaterials != null) {
			PrefabRegistryHelper.ApplySharedMaterials(door, mr, baseline.OriginalMaterials, notifyRenderStateChanged: true);
		}
		return true;
	}

	/// <summary>Returns <c>true</c> when <paramref name="renderer"/> belongs to a sliding door leaf rather than the wall/frame.</summary>
	internal static bool IsDoorLeafRenderer(Door door, MeshRenderer renderer) {
		if (door == null || renderer == null || renderer.transform == door.transform) {
			return false;
		}

		string name = renderer.gameObject.name;
		return name.StartsWith("Door", StringComparison.OrdinalIgnoreCase)
			|| name.StartsWith("InteriorDoor", StringComparison.OrdinalIgnoreCase)
			|| name.StartsWith("Hatch_Door", StringComparison.OrdinalIgnoreCase)
			|| name.StartsWith("Handle", StringComparison.OrdinalIgnoreCase)
			|| name.IndexOf("GateDoor", StringComparison.OrdinalIgnoreCase) >= 0;
	}

	/// <summary>Applies front/back wall or door-leaf materials onto a single door renderer.</summary>
	private static void ApplyToRenderer(
		Door door,
		MeshRenderer mr,
		Material frontWallMat,
		Material backWallMat,
		Material frontDoorMat,
		Material backDoorMat
	) {
		if (mr == null || ShouldSkipRenderer(door, mr)) {
			return;
		}

		MeshFilter mf = mr.GetComponent<MeshFilter>();
		if (mf == null || mf.sharedMesh == null) {
			return;
		}

		bool isLeaf = IsDoorLeafRenderer(door, mr);
		RendererBaseline baseline = EnsureBaseline(door, mr, mf, isLeaf);
		if (baseline == null || baseline.Split == null) {
			return;
		}

		if (mf.sharedMesh != baseline.Split.Mesh) {
			PrefabMeshOverrideHelper.SwapRendererMesh(door, mr.transform, baseline.Split.Mesh);
		}

		Material frontMat = isLeaf ? frontDoorMat : frontWallMat;
		Material backMat = isLeaf ? backDoorMat : backWallMat;
		Material[] mats = BuildMaterials(baseline, frontMat, backMat);
		PrefabRegistryHelper.ApplySharedMaterials(door, mr, mats, notifyRenderStateChanged: true);
	}

	/// <summary>Returns or builds the split-mesh baseline for <paramref name="mr"/>.</summary>
	private static RendererBaseline EnsureBaseline(Door door, MeshRenderer mr, MeshFilter mf, bool isLeaf) {
		Mesh currentMesh = mf.sharedMesh;
		if (TryReuseBaseline(mr, currentMesh, out RendererBaseline reused, out Material[] preservedOriginalMats)) {
			return reused;
		}

		Material[] currentMats = preservedOriginalMats ?? mr.sharedMaterials;
		if (currentMats == null || currentMats.Length == 0) {
			return null;
		}

		int paintableMask = ComputePaintableMask(door, currentMats, isLeaf);
		Mesh readableMesh = paintableMask != 0 ? ResolveReadableMesh(door, mr, currentMesh) : null;
		if (readableMesh == null || !readableMesh.isReadable) {
			return null;
		}

		Matrix4x4 meshToDoorRoot = DoorRestPoseResolver.ResolveMeshToDoorRoot(door, mr, isLeaf);
		SplitPlaneMesh split = MeshPlaneSplitter.GetOrCreate(readableMesh, meshToDoorRoot, paintableMask);
		if (split == null) {
			return null;
		}

		var baseline = new RendererBaseline {
			OriginalMesh = currentMesh,
			Split = split,
			OriginalMaterials = BuildUnpaintedBaselineMaterials(door, currentMats, paintableMask)
		};
		Baselines.Add(mr, baseline);
		return baseline;
	}

	/// <summary>Reuses an existing split baseline when the mesh still matches, or preserves its original materials across frame swaps.</summary>
	private static bool TryReuseBaseline(
		MeshRenderer mr,
		Mesh currentMesh,
		out RendererBaseline reused,
		out Material[] preservedOriginalMats
	) {
		reused = null;
		preservedOriginalMats = null;
		if (!Baselines.TryGetValue(mr, out RendererBaseline existing)) {
			return false;
		}
		if (existing.Split?.Mesh != null && currentMesh == existing.Split.Mesh) {
			reused = existing;
			return true;
		}

		// Underlying mesh changed (e.g., Delightful Diegetics swapped the frame mesh): preserve the unsplit
		// material layout if its submesh count still matches, since mr.sharedMaterials holds split slots.
		if (existing.OriginalMaterials != null && existing.OriginalMaterials.Length == currentMesh.subMeshCount) {
			preservedOriginalMats = existing.OriginalMaterials;
		}
		Baselines.Remove(mr);
		return false;
	}

	/// <summary>Clones <paramref name="currentMats"/> and normalises paintable slots back to <see cref="Thing.PaintableMaterial"/>.</summary>
	private static Material[] BuildUnpaintedBaselineMaterials(Door door, Material[] currentMats, int paintableMask) {
		Material paintableMat = door.PaintableMaterial;
		Material vanillaCustom = door.CustomColor != null && door.CustomColor.IsSet ? door.CustomColor.Normal : null;
		var result = (Material[])currentMats.Clone();
		if (paintableMat == null) {
			return result;
		}

		// If the door was vanilla-painted or uses TextureArrayColorMaterial, record PaintableMaterial as the unpainted fallback.
		for (int i = 0; i < result.Length && i < 31; i++) {
			if ((paintableMask & (1 << i)) != 0
				&& ((vanillaCustom != null && result[i] == vanillaCustom) || IsTextureArrayMaterial(result[i]))) {
				result[i] = paintableMat;
			}
		}
		return result;
	}

	/// <summary>Returns <paramref name="currentMesh"/> when readable, or falls back to an embedded readable door mesh.</summary>
	private static Mesh ResolveReadableMesh(Door door, MeshRenderer mr, Mesh currentMesh) {
		if (currentMesh != null && currentMesh.isReadable) {
			return currentMesh;
		}
		if (DoorMeshAssetLoader.TryGetReadableMesh(door.PrefabName, mr.gameObject.name, out Mesh replacement)) {
			return replacement;
		}
		return currentMesh;
	}

	/// <summary>Builds a submesh bitmask identifying paintable material slots on a door renderer.</summary>
	private static int ComputePaintableMask(Door door, Material[] mats, bool isLeaf) {
		Material paintableMat = door.PaintableMaterial;
		Material vanillaCustom = door.CustomColor != null && door.CustomColor.IsSet ? door.CustomColor.Normal : null;
		int mask = 0;

		for (int i = 0; i < mats.Length && i < 31; i++) {
			Material m = mats[i];
			if (m == null) {
				continue;
			}
			if (IsPaintableSlot(m, paintableMat, vanillaCustom, isLeaf)) {
				mask |= 1 << i;
			}
		}
		return mask;
	}

	/// <summary>Returns <c>true</c> when <paramref name="mat"/> should be split and recoloured for door painting.</summary>
	private static bool IsPaintableSlot(Material mat, Material paintableMat, Material vanillaCustom, bool isLeaf) {
		if (mat == paintableMat
			|| (vanillaCustom != null && mat == vanillaCustom)
			|| IsTextureArrayMaterial(mat)) {
			return true;
		}

		string name = mat.name;
		if (string.IsNullOrEmpty(name)) {
			return false;
		}
		if (isLeaf && name.StartsWith("ColorGray", StringComparison.OrdinalIgnoreCase)) {
			return true;
		}
		return paintableMat != null && name.StartsWith(paintableMat.name, StringComparison.OrdinalIgnoreCase);
	}

	/// <summary>Returns <c>true</c> when <paramref name="mat"/> uses Stationeers' texture-array paint material.</summary>
	private static bool IsTextureArrayMaterial(Material mat) =>
		mat != null && (mat == GameManager.GetTextureArrayColorMaterial() || mat.mainTexture is Texture2DArray);

	/// <summary>Maps split submeshes onto front, back, or preserved non-paintable materials.</summary>
	private static Material[] BuildMaterials(RendererBaseline baseline, Material frontMat, Material backMat) {
		SplitPlaneMesh split = baseline.Split;
		var mats = new Material[split.SourceSubmesh.Count];
		for (int i = 0; i < mats.Length; i++) {
			int srcIdx = split.SourceSubmesh[i];
			Material fallback = srcIdx < baseline.OriginalMaterials.Length ? baseline.OriginalMaterials[srcIdx] : null;
			if (!split.IsSplitSubmesh[i]) {
				mats[i] = fallback;
			} else {
				Material chosen = split.IsNegativeSide[i] ? backMat : frontMat;
				mats[i] = chosen != null ? chosen : fallback;
			}
		}
		return mats;
	}

	/// <summary>Returns <c>true</c> when <paramref name="mr"/> sits under a glass, status, label, or diegetic display subtree.</summary>
	private static bool ShouldSkipRenderer(Door door, MeshRenderer mr) {
		Transform current = mr.transform;
		while (current != null && current != door.transform) {
			if (ShouldSkipTransformName(current.name)) {
				return true;
			}
			current = current.parent;
		}
		return false;
	}

	/// <summary>Returns <c>true</c> when a transform name belongs to non-paintable glass, damaged, or cross-mod overlay parts.</summary>
	private static bool ShouldSkipTransformName(string name) =>
		name.IndexOf("Glass", StringComparison.OrdinalIgnoreCase) >= 0
		|| name.IndexOf("Window", StringComparison.OrdinalIgnoreCase) >= 0
		|| name.IndexOf("StatusLight", StringComparison.OrdinalIgnoreCase) >= 0
		|| name.IndexOf("Broken", StringComparison.OrdinalIgnoreCase) >= 0
		|| name.IndexOf("Destroyed", StringComparison.OrdinalIgnoreCase) >= 0
		|| name.IndexOf("DoorLabel", StringComparison.OrdinalIgnoreCase) >= 0
		|| name.IndexOf("DoorHazard", StringComparison.OrdinalIgnoreCase) >= 0
		|| string.Equals(name, "Display", StringComparison.OrdinalIgnoreCase)
		|| string.Equals(name, "DiegeticDisplays", StringComparison.OrdinalIgnoreCase);
}
