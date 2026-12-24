// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;

namespace SprayerMkII;

/// <summary>
/// Pure-C# graph ordering, deterministic pattern root selection, and coordinate
/// tie-breaking helpers for network painting.
/// </summary>
internal static class NetworkOrderingLogic {
	/// <summary>
	/// Runs a two-pass BFS over one connected component: outward from <paramref name="seed"/> for
	/// paint order, and from a deterministic root for stable stripe indices.
	/// </summary>
	internal static void ProcessComponent<T>(
		T seed,
		HashSet<T> visited,
		Func<T, List<T>> getNeighbors,
		Func<T, bool> shouldPaint,
		Comparison<T> compareNodes,
		Action<T, int> emit
	) where T : class {
		var paintOrder = CollectComponent(seed, visited, getNeighbors, out var adjacency);
		var root = PickPatternRoot(paintOrder, adjacency, shouldPaint, compareNodes);
		var patternIndex = ComputePatternIndices(root, paintOrder.Count, adjacency, shouldPaint);
		EmitComponent(paintOrder, patternIndex, shouldPaint, emit);
	}

	/// <summary>Traverses one connected component outward from <paramref name="seed"/> to determine paint order and adjacency.</summary>
	private static List<T> CollectComponent<T>(
		T seed,
		HashSet<T> visited,
		Func<T, List<T>> getNeighbors,
		out Dictionary<T, List<T>> adjacency
	) where T : class {
		var paintOrder = new List<T>();
		adjacency = new Dictionary<T, List<T>>();
		var queue = new Queue<T>();
		queue.Enqueue(seed);

		while (queue.Count > 0) {
			var current = queue.Dequeue();
			paintOrder.Add(current);

			var neighbors = getNeighbors(current);
			adjacency[current] = neighbors;

			for (int i = 0; i < neighbors.Count; i++) {
				T neighbor = neighbors[i];
				if (visited.Add(neighbor)) {
					queue.Enqueue(neighbor);
				}
			}
		}

		return paintOrder;
	}

	/// <summary>Computes deterministic stripe indices via BFS from <paramref name="root"/>, skipping non-paintable bridges.</summary>
	private static Dictionary<T, int> ComputePatternIndices<T>(
		T root,
		int capacity,
		Dictionary<T, List<T>> adjacency,
		Func<T, bool> shouldPaint
	) where T : class {
		var patternIndex = new Dictionary<T, int>(capacity) { [root] = 0 };
		var distQueue = new Queue<(T Node, int Index)>();
		distQueue.Enqueue((root, 0));

		while (distQueue.Count > 0) {
			var (current, index) = distQueue.Dequeue();
			var nextIndex = shouldPaint == null || shouldPaint(current) ? index + 1 : index;

			if (!adjacency.TryGetValue(current, out var neighbors)) {
				continue;
			}

			for (int i = 0; i < neighbors.Count; i++) {
				T neighbor = neighbors[i];
				if (!patternIndex.ContainsKey(neighbor)) {
					patternIndex[neighbor] = nextIndex;
					distQueue.Enqueue((neighbor, nextIndex));
				}
			}
		}

		return patternIndex;
	}

	/// <summary>Emits each paintable node in <paramref name="paintOrder"/> paired with its computed stripe index.</summary>
	private static void EmitComponent<T>(
		List<T> paintOrder,
		Dictionary<T, int> patternIndex,
		Func<T, bool> shouldPaint,
		Action<T, int> emit
	) where T : class {
		for (int i = 0; i < paintOrder.Count; i++) {
			T node = paintOrder[i];
			if (shouldPaint == null || shouldPaint(node)) {
				emit(node, patternIndex.TryGetValue(node, out var idx) ? idx : 0);
			}
		}
	}

	/// <summary>
	/// Selects the lowest-position degree &lt;= 1 endpoint as the stripe root so linear runs start at an end,
	/// falling back to the lowest-position paintable node for closed loops.
	/// </summary>
	internal static T PickPatternRoot<T>(
		List<T> component,
		Dictionary<T, List<T>> adjacency,
		Func<T, bool> shouldPaint,
		Comparison<T> compareNodes
	) where T : class {
		T bestEndpoint = null;
		T bestAny = null;

		for (int i = 0; i < component.Count; i++) {
			T node = component[i];
			if (shouldPaint != null && !shouldPaint(node)) {
				continue;
			}
			if (IsEarlierCandidate(node, bestAny, compareNodes)) {
				bestAny = node;
			}

			var degree = adjacency.TryGetValue(node, out var neighbors) ? neighbors.Count : 0;
			if (degree <= 1 && IsEarlierCandidate(node, bestEndpoint, compareNodes)) {
				bestEndpoint = node;
			}
		}

		return bestEndpoint ?? bestAny ?? component[0];
	}

	/// <summary>Returns <c>true</c> if <paramref name="candidate"/> orders before <paramref name="currentBest"/>.</summary>
	private static bool IsEarlierCandidate<T>(T candidate, T currentBest, Comparison<T> compareNodes) where T : class =>
		currentBest == null || compareNodes(candidate, currentBest) < 0;

	/// <summary>
	/// Compares two world positions rounded to 1 cm precision, tie-breaking by <c>ReferenceId</c>.
	/// </summary>
	internal static int ComparePosition(
		float ax,
		float ay,
		float az,
		long aReferenceId,
		float bx,
		float by,
		float bz,
		long bReferenceId
	) {
		var cmp = RoundCoord(ax).CompareTo(RoundCoord(bx));
		if (cmp != 0) return cmp;

		cmp = RoundCoord(ay).CompareTo(RoundCoord(by));
		if (cmp != 0) return cmp;

		cmp = RoundCoord(az).CompareTo(RoundCoord(bz));
		if (cmp != 0) return cmp;

		return aReferenceId.CompareTo(bReferenceId);
	}

	/// <summary>Rounds a world coordinate to 1 cm integer units using banker's rounding.</summary>
	private static int RoundCoord(float coord) =>
		(int)Math.Round((double)(coord * 100f), MidpointRounding.ToEven);
}
