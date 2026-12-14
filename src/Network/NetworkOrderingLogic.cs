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
		var paintOrder = new List<T>();
		var adjacency = new Dictionary<T, List<T>>();
		var queue = new Queue<T>();
		queue.Enqueue(seed);

		while (queue.Count > 0) {
			var current = queue.Dequeue();
			paintOrder.Add(current);

			var neighbors = getNeighbors(current);
			adjacency[current] = neighbors;

			foreach (var neighbor in neighbors) {
				if (visited.Add(neighbor)) {
					queue.Enqueue(neighbor);
				}
			}
		}

		var root = PickPatternRoot(paintOrder, adjacency, shouldPaint, compareNodes);
		var patternIndex = new Dictionary<T, int>(paintOrder.Count) { [root] = 0 };
		var distQueue = new Queue<(T Node, int Index)>();
		distQueue.Enqueue((root, 0));

		while (distQueue.Count > 0) {
			var (current, index) = distQueue.Dequeue();
			var nextIndex = shouldPaint == null || shouldPaint(current) ? index + 1 : index;

			if (!adjacency.TryGetValue(current, out var neighbors)) {
				continue;
			}

			foreach (var neighbor in neighbors) {
				if (!patternIndex.ContainsKey(neighbor)) {
					patternIndex[neighbor] = nextIndex;
					distQueue.Enqueue((neighbor, nextIndex));
				}
			}
		}

		foreach (var node in paintOrder) {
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

		foreach (var node in component) {
			if (shouldPaint != null && !shouldPaint(node)) {
				continue;
			}

			if (bestAny == null || compareNodes(node, bestAny) < 0) {
				bestAny = node;
			}

			var degree = adjacency.TryGetValue(node, out var neighbors) ? neighbors.Count : 0;
			if (degree <= 1 && (bestEndpoint == null || compareNodes(node, bestEndpoint) < 0)) {
				bestEndpoint = node;
			}
		}

		return bestEndpoint ?? bestAny ?? component[0];
	}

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

	private static int RoundCoord(float coord) =>
		(int)Math.Round((double)(coord * 100f), MidpointRounding.ToEven);
}
