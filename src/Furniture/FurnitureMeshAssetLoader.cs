// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using System.Reflection;
using Stationeers.PrefabKit;
using UnityEngine;

namespace SprayerMkII;

/// <summary>
/// Loads embedded readable furniture meshes (<c>Assets/Build/Furniture/&lt;PrefabName&gt;.glb.gz</c>)
/// for vanilla seats, beds, and tables whose built-in meshes have <c>isReadable == false</c>.
/// </summary>
internal static class FurnitureMeshAssetLoader {
	private static readonly EmbeddedAssetPack AssetPack = new(
		Assembly.GetExecutingAssembly(),
		"SprayerMkII.Assets."
	);

	private static readonly Dictionary<string, Dictionary<string, Mesh>> LoadedByPrefab = new(StringComparer.Ordinal);
	private static readonly HashSet<string> MissingPrefabs = new(StringComparer.Ordinal);

	/// <summary>
	/// Attempts to resolve a readable replacement mesh for <paramref name="nodeName"/> on <paramref name="prefabName"/>.
	/// </summary>
	internal static bool TryGetReadableMesh(string prefabName, string nodeName, out Mesh mesh) {
		mesh = null;
		if (PrefabRegistryHelper.IsHeadless || string.IsNullOrEmpty(prefabName) || string.IsNullOrEmpty(nodeName)) {
			return false;
		}

		if (MissingPrefabs.Contains(prefabName)) {
			return false;
		}

		if (!LoadedByPrefab.TryGetValue(prefabName, out Dictionary<string, Mesh> byNode)) {
			byNode = LoadBundleMeshes(prefabName);
			if (byNode.Count == 0) {
				MissingPrefabs.Add(prefabName);
				return false;
			}
			LoadedByPrefab[prefabName] = byNode;
		}

		if (byNode.TryGetValue(nodeName, out mesh) && mesh != null) {
			return true;
		}

		if (byNode.Count == 1) {
			using Dictionary<string, Mesh>.ValueCollection.Enumerator en = byNode.Values.GetEnumerator();
			if (en.MoveNext() && en.Current != null) {
				mesh = en.Current;
				return true;
			}
		}

		return false;
	}

	/// <summary>Releases cached embedded furniture models on <c>Prefab.Clear</c> or shutdown.</summary>
	internal static void Reset() {
		LoadedByPrefab.Clear();
		MissingPrefabs.Clear();
		AssetPack.Unload();
	}

	private static Dictionary<string, Mesh> LoadBundleMeshes(string prefabName) {
		var map = new Dictionary<string, Mesh>(StringComparer.Ordinal);
		GameObject root = AssetPack.LoadModel("Furniture/" + prefabName);
		if (root == null) {
			return map;
		}
		foreach (MeshFilter mf in root.GetComponentsInChildren<MeshFilter>(true)) {
			if (mf != null && mf.sharedMesh != null && !map.ContainsKey(mf.gameObject.name)) {
				map[mf.gameObject.name] = mf.sharedMesh;
			}
		}
		return map;
	}
}
