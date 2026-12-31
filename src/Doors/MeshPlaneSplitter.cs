// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

using Stationeers.PrefabKit;

namespace SprayerMkII;

/// <summary>
/// Result of splitting a mesh's selected submeshes into positive-Z (front) and negative-Z (back)
/// halves across a target-space <c>Z = 0</c> plane.
/// </summary>
public sealed class SplitPlaneMesh {
	/// <summary>Owned split mesh instance.</summary>
	public Mesh Mesh { get; }

	/// <summary>Maps each output submesh index back to its source submesh index.</summary>
	public IReadOnlyList<int> SourceSubmesh { get; }

	/// <summary>Indicates whether each output submesh was clipped across the split plane.</summary>
	public IReadOnlyList<bool> IsSplitSubmesh { get; }

	/// <summary>Indicates whether each clipped output submesh lies on the negative-Z side.</summary>
	public IReadOnlyList<bool> IsNegativeSide { get; }

	/// <summary>Initialises a split-mesh descriptor.</summary>
	public SplitPlaneMesh(Mesh mesh, int[] sourceSubmesh, bool[] isSplitSubmesh, bool[] isNegativeSide) {
		Mesh = mesh;
		SourceSubmesh = Array.AsReadOnly(sourceSubmesh);
		IsSplitSubmesh = Array.AsReadOnly(isSplitSubmesh);
		IsNegativeSide = Array.AsReadOnly(isNegativeSide);
	}
}

/// <summary>
/// Clips readable meshes along a target-space <c>Z = 0</c> plane so front and rear faces
/// can receive independent materials.
/// </summary>
public static class MeshPlaneSplitter {
	private const float PlaneEpsilon = 1e-4f;
	private const float PlaneQuantiseScale = 1000f;

	/// <summary>Quantised cache key combining mesh identity, submesh mask, and splitting plane equation.</summary>
	private readonly struct CacheKey : IEquatable<CacheKey> {
		public readonly int MeshId;
		public readonly int SubmeshMask;
		public readonly int PlaneX;
		public readonly int PlaneY;
		public readonly int PlaneZ;
		public readonly int PlaneD;

		public CacheKey(int meshId, int submeshMask, Matrix4x4 meshToPlaneSpace) {
			MeshId = meshId;
			SubmeshMask = submeshMask;
			// Quantise row 2 (plane Z = m20*x + m21*y + m22*z + m23) so shared meshes at different
			// rotations or offsets never collide in the cache.
			PlaneX = Mathf.RoundToInt(meshToPlaneSpace.m20 * PlaneQuantiseScale);
			PlaneY = Mathf.RoundToInt(meshToPlaneSpace.m21 * PlaneQuantiseScale);
			PlaneZ = Mathf.RoundToInt(meshToPlaneSpace.m22 * PlaneQuantiseScale);
			PlaneD = Mathf.RoundToInt(meshToPlaneSpace.m23 * PlaneQuantiseScale);
		}

		/// <inheritdoc />
		public bool Equals(CacheKey other) =>
			MeshId == other.MeshId
			&& SubmeshMask == other.SubmeshMask
			&& PlaneX == other.PlaneX
			&& PlaneY == other.PlaneY
			&& PlaneZ == other.PlaneZ
			&& PlaneD == other.PlaneD;

		/// <inheritdoc />
		public override bool Equals(object obj) => obj is CacheKey other && Equals(other);

		/// <inheritdoc />
		public override int GetHashCode() {
			unchecked {
				int hash = MeshId;
				hash = (hash * 397) ^ SubmeshMask;
				hash = (hash * 397) ^ PlaneX;
				hash = (hash * 397) ^ PlaneY;
				hash = (hash * 397) ^ PlaneZ;
				return (hash * 397) ^ PlaneD;
			}
		}
	}

	private static readonly Dictionary<CacheKey, SplitPlaneMesh> Cache = new();

	/// <summary>Destroys all cached split meshes on <c>Prefab.Clear</c> or shutdown.</summary>
	public static void Reset() {
		foreach (SplitPlaneMesh entry in Cache.Values) {
			Mesh mesh = entry?.Mesh;
			PrefabCacheCleanup.DestroyAndNull(ref mesh);
		}
		Cache.Clear();
	}

	/// <summary>
	/// Returns a cached split mesh where each submesh in <paramref name="submeshMask"/> is clipped
	/// across the <c>Z = 0</c> plane of <paramref name="meshToPlaneSpace"/> into positive and negative submeshes.
	/// </summary>
	public static SplitPlaneMesh GetOrCreate(Mesh source, Matrix4x4 meshToPlaneSpace, int submeshMask) {
		if (PrefabRegistryHelper.IsHeadless || source == null || !source.isReadable || submeshMask == 0) {
			return null;
		}

		var key = new CacheKey(source.GetInstanceID(), submeshMask, meshToPlaneSpace);
		if (Cache.TryGetValue(key, out SplitPlaneMesh cached) && cached != null && cached.Mesh != null) {
			return cached;
		}

		SplitPlaneMesh built = BuildSplitMesh(source, meshToPlaneSpace, submeshMask);
		if (built != null) {
			Cache[key] = built;
		}
		return built;
	}

	private static SplitPlaneMesh BuildSplitMesh(Mesh source, Matrix4x4 meshToPlaneSpace, int submeshMask) {
		var builder = new SplitMeshBuilder(source, meshToPlaneSpace);
		int subCount = source.subMeshCount;
		var submeshTris = new List<List<int>>();
		var srcMap = new List<int>();
		var splitFlags = new List<bool>();
		var negativeFlags = new List<bool>();

		for (int sm = 0; sm < subCount; sm++) {
			int[] tris = source.GetTriangles(sm);
			if ((submeshMask & (1 << sm)) == 0) {
				submeshTris.Add(new List<int>(tris));
				srcMap.Add(sm);
				splitFlags.Add(false);
				negativeFlags.Add(false);
				continue;
			}

			var posTris = new List<int>(tris.Length / 2);
			var negTris = new List<int>(tris.Length / 2);
			builder.SplitTriangles(tris, posTris, negTris);

			submeshTris.Add(posTris);
			srcMap.Add(sm);
			splitFlags.Add(true);
			negativeFlags.Add(false);

			submeshTris.Add(negTris);
			srcMap.Add(sm);
			splitFlags.Add(true);
			negativeFlags.Add(true);
		}

		Mesh mesh = builder.ToMesh(source.name + "_Split", submeshTris);
		return new SplitPlaneMesh(mesh, srcMap.ToArray(), splitFlags.ToArray(), negativeFlags.ToArray());
	}

	/// <summary>Clips mesh triangles against the <c>Z = 0</c> plane and welds newly created intersection vertices.</summary>
	private sealed class SplitMeshBuilder {
		private readonly List<Vector3> _verts;
		private readonly List<Vector3> _normals;
		private readonly List<Vector4> _tangents;
		private readonly List<Vector2> _uv0;
		private readonly List<float> _planeZ;
		private readonly bool _hasNormals;
		private readonly bool _hasTangents;
		private readonly bool _hasUv0;
		private readonly Dictionary<(int, int), int> _edgeCache = new();

		public SplitMeshBuilder(Mesh source, Matrix4x4 meshToPlaneSpace) {
			Vector3[] srcVerts = source.vertices;
			Vector3[] srcNormals = source.normals;
			Vector4[] srcTangents = source.tangents;
			Vector2[] srcUv0 = source.uv;

			_verts = new List<Vector3>(srcVerts);
			_hasNormals = srcNormals != null && srcNormals.Length == srcVerts.Length;
			_normals = _hasNormals ? new List<Vector3>(srcNormals) : null;
			_hasTangents = srcTangents != null && srcTangents.Length == srcVerts.Length;
			_tangents = _hasTangents ? new List<Vector4>(srcTangents) : null;
			_hasUv0 = srcUv0 != null && srcUv0.Length == srcVerts.Length;
			_uv0 = _hasUv0 ? new List<Vector2>(srcUv0) : null;

			_planeZ = new List<float>(srcVerts.Length);
			for (int i = 0; i < srcVerts.Length; i++) {
				_planeZ.Add(meshToPlaneSpace.MultiplyPoint3x4(srcVerts[i]).z);
			}
		}

		/// <summary>Clips every triangle in <paramref name="tris"/> into positive-Z and negative-Z index lists.</summary>
		public void SplitTriangles(int[] tris, List<int> posOut, List<int> negOut) {
			for (int i = 0; i + 2 < tris.Length; i += 3) {
				ClipTriangle(tris[i], tris[i + 1], tris[i + 2], posOut, negOut);
			}
		}

		private void ClipTriangle(int i0, int i1, int i2, List<int> posOut, List<int> negOut) {
			float d0 = _planeZ[i0];
			float d1 = _planeZ[i1];
			float d2 = _planeZ[i2];

			if (d0 >= -PlaneEpsilon && d1 >= -PlaneEpsilon && d2 >= -PlaneEpsilon) {
				posOut.Add(i0);
				posOut.Add(i1);
				posOut.Add(i2);
				return;
			}

			if (d0 <= PlaneEpsilon && d1 <= PlaneEpsilon && d2 <= PlaneEpsilon) {
				negOut.Add(i0);
				negOut.Add(i1);
				negOut.Add(i2);
				return;
			}

			ClipStraddlingTriangle(i0, i1, i2, d0 >= 0f, d1 >= 0f, d2 >= 0f, posOut, negOut);
		}

		private void ClipStraddlingTriangle(
			int i0,
			int i1,
			int i2,
			bool p0,
			bool p1,
			bool p2,
			List<int> posOut,
			List<int> negOut
		) {
			if (p0 != p1 && p0 != p2) {
				EmitClipped(i0, i1, i2, p0, posOut, negOut);
			} else if (p1 != p0 && p1 != p2) {
				EmitClipped(i1, i2, i0, p1, posOut, negOut);
			} else {
				EmitClipped(i2, i0, i1, p2, posOut, negOut);
			}
		}

		private void EmitClipped(int lone, int otherA, int otherB, bool loneIsPos, List<int> posOut, List<int> negOut) {
			int cutA = GetOrCreateIntersection(lone, otherA);
			int cutB = GetOrCreateIntersection(lone, otherB);

			List<int> loneTarget = loneIsPos ? posOut : negOut;
			List<int> pairTarget = loneIsPos ? negOut : posOut;

			loneTarget.Add(lone);
			loneTarget.Add(cutA);
			loneTarget.Add(cutB);

			pairTarget.Add(cutA);
			pairTarget.Add(otherA);
			pairTarget.Add(otherB);

			pairTarget.Add(cutA);
			pairTarget.Add(otherB);
			pairTarget.Add(cutB);
		}

		private int GetOrCreateIntersection(int a, int b) {
			var key = a < b ? (a, b) : (b, a);
			if (_edgeCache.TryGetValue(key, out int existing)) {
				return existing;
			}

			float da = _planeZ[a];
			float db = _planeZ[b];
			float denom = da - db;
			float t = Mathf.Abs(denom) > 1e-6f ? Mathf.Clamp01(da / denom) : 0.5f;

			int idx = _verts.Count;
			_verts.Add(Vector3.Lerp(_verts[a], _verts[b], t));
			_planeZ.Add(0f);

			if (_hasNormals) {
				_normals.Add(Vector3.Lerp(_normals[a], _normals[b], t).normalized);
			}
			if (_hasTangents) {
				Vector4 ta = _tangents[a];
				Vector4 tb = _tangents[b];
				Vector3 dir = Vector3.Lerp(new Vector3(ta.x, ta.y, ta.z), new Vector3(tb.x, tb.y, tb.z), t).normalized;
				_tangents.Add(new Vector4(dir.x, dir.y, dir.z, ta.w));
			}
			if (_hasUv0) {
				_uv0.Add(Vector2.Lerp(_uv0[a], _uv0[b], t));
			}

			_edgeCache[key] = idx;
			return idx;
		}

		/// <summary>Materialises the clipped vertices, attributes, and submeshes into a new Unity <see cref="Mesh"/>.</summary>
		public Mesh ToMesh(string meshName, List<List<int>> submeshes) {
			var mesh = new Mesh {
				name = meshName,
				hideFlags = HideFlags.HideAndDontSave,
				indexFormat = _verts.Count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16
			};

			mesh.SetVertices(_verts);
			if (_hasNormals) mesh.SetNormals(_normals);
			if (_hasTangents) mesh.SetTangents(_tangents);
			if (_hasUv0) mesh.SetUVs(0, _uv0);

			mesh.subMeshCount = submeshes.Count;
			for (int i = 0; i < submeshes.Count; i++) {
				mesh.SetTriangles(submeshes[i], i, calculateBounds: false);
			}

			mesh.RecalculateBounds();
			return mesh;
		}
	}
}
