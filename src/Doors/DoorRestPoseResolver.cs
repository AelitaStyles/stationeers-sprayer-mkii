// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Structures;
using UnityEngine;

namespace SprayerMkII.Doors;

/// <summary>
/// Resolves local-to-door-root transform matrices for door renderers, matching animated leaves against
/// their closed rest pose on <see cref="Thing.SourcePrefab"/> by name and same-name sibling ordinal.
/// </summary>
internal static class DoorRestPoseResolver {
	/// <summary>
	/// Computes the transform from <paramref name="mr"/>'s local space into <paramref name="door"/>'s root space,
	/// preferring the closed prefab rest pose for animated door leaves.
	/// </summary>
	internal static Matrix4x4 ResolveMeshToDoorRoot(Door door, MeshRenderer mr, bool isLeaf) {
		if (isLeaf && TryResolvePrefabTransformMatrix(door, mr.transform, out Matrix4x4 prefabMatrix)) {
			return prefabMatrix;
		}
		return door.transform.worldToLocalMatrix * mr.transform.localToWorldMatrix;
	}

	/// <summary>Resolves the rest-pose transform matrix of <paramref name="child"/> from <paramref name="door"/>'s source prefab.</summary>
	private static bool TryResolvePrefabTransformMatrix(Door door, Transform child, out Matrix4x4 matrix) {
		matrix = Matrix4x4.identity;
		Thing prefab = door.SourcePrefab;
		if (prefab == null || !TryFindMatchingPrefabChild(door.transform, child, prefab.transform, out Transform prefabChild)) {
			return false;
		}

		Matrix4x4 acc = Matrix4x4.identity;
		Transform cur = prefabChild;
		while (cur != null && cur != prefab.transform) {
			acc = Matrix4x4.TRS(cur.localPosition, cur.localRotation, cur.localScale) * acc;
			cur = cur.parent;
		}
		matrix = acc;
		return true;
	}

	/// <summary>Matches <paramref name="child"/> under <paramref name="instanceRoot"/> to its counterpart under <paramref name="prefabRoot"/> using name and same-name sibling ordinal.</summary>
	private static bool TryFindMatchingPrefabChild(
		Transform instanceRoot,
		Transform child,
		Transform prefabRoot,
		out Transform matched
	) {
		matched = null;
		if (child == null || child == instanceRoot) {
			return false;
		}

		var path = new List<(string Name, int SameNameOrdinal)>(4);
		Transform cur = child;
		while (cur != null && cur != instanceRoot) {
			path.Add((cur.name, GetSameNameSiblingOrdinal(cur)));
			cur = cur.parent;
		}
		if (cur != instanceRoot) {
			return false;
		}

		Transform target = prefabRoot;
		for (int i = path.Count - 1; i >= 0; i--) {
			if (!TryFindNthChildByName(target, path[i].Name, path[i].SameNameOrdinal, out target)) {
				return false;
			}
		}
		matched = target;
		return matched != null;
	}

	/// <summary>Returns the zero-based ordinal of <paramref name="child"/> among siblings sharing the exact same name.</summary>
	private static int GetSameNameSiblingOrdinal(Transform child) {
		Transform parent = child.parent;
		if (parent == null) {
			return 0;
		}

		int ordinal = 0;
		string name = child.name;
		int count = parent.childCount;
		for (int i = 0; i < count; i++) {
			Transform sibling = parent.GetChild(i);
			if (sibling == child) {
				return ordinal;
			}
			if (string.Equals(sibling.name, name, StringComparison.Ordinal)) {
				ordinal++;
			}
		}
		return ordinal;
	}

	/// <summary>Finds the <paramref name="ordinal"/>-th direct child of <paramref name="parent"/> whose name matches <paramref name="name"/>.</summary>
	private static bool TryFindNthChildByName(Transform parent, string name, int ordinal, out Transform matched) {
		matched = null;
		if (parent == null) {
			return false;
		}

		int seen = 0;
		int count = parent.childCount;
		for (int i = 0; i < count; i++) {
			Transform candidate = parent.GetChild(i);
			if (!string.Equals(candidate.name, name, StringComparison.Ordinal)) {
				continue;
			}
			if (seen == ordinal) {
				matched = candidate;
				return true;
			}
			seen++;
		}
		return false;
	}
}
