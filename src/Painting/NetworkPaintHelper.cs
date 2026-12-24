// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Networks;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Electrical;
using Assets.Scripts.Objects.Pipes;
using Networks;

namespace SprayerMkII;

/// <summary>
/// Collects all paintable segments in a network (pipes, cables, chutes, and optional
/// LibConstruct/modded networks) and assigns each segment a stable stripe index.
///
/// Ordering uses BFS hop distance from the clicked segment along grid/connection edges
/// so stripe patterns flow evenly down straight runs and branches.
/// </summary>
internal static class NetworkPaintHelper {
	/// <summary>
	/// A paintable network segment paired with its deterministic stripe pattern step index.
	/// </summary>
	internal readonly struct SegmentEntry {
		/// <summary>Network segment <see cref="Thing"/> to paint.</summary>
		public readonly Thing Segment;
		/// <summary>Deterministic hop index from the component's stripe root.</summary>
		public readonly int PatternIndex;

		/// <summary>Initialises a segment entry with its assigned stripe index.</summary>
		public SegmentEntry(Thing segment, int patternIndex) {
			Segment = segment;
			PatternIndex = patternIndex;
		}
	}

	/// <summary>
	/// Collects all paintable segments belonging to <paramref name="startThing"/>'s network,
	/// ordered outward from the clicked segment with stable stripe indices.
	/// </summary>
	internal static bool TryGetNetworkSegments(Thing startThing, out List<SegmentEntry> ordered) {
		ordered = null;
		if (startThing == null) {
			return false;
		}

		if (startThing is Pipe startPipe) {
			return TryGetPipeSegments(startPipe, out ordered);
		}
		if (startThing is Cable startCable) {
			return TryGetCableSegments(startCable, out ordered);
		}
		if (startThing is Chute startChute) {
			return TryGetChuteSegments(startChute, out ordered);
		}
		if (startThing is SmallGrid startGrid && startThing is not Device) {
			return TryGetCustomGridSegments(startGrid, out ordered);
		}

		return false;
	}

	/// <summary>Returns <c>true</c> when <paramref name="thing"/> exists and supports standard custom-colour painting.</summary>
	internal static bool IsPaintable(Thing thing) =>
		thing != null && thing.IsPaintable && !thing.HasColorState;

	/// <summary>
	/// Orders all connected components using two-pass BFS: outward from the clicked segment for paint order,
	/// and from a deterministic root for stable stripe indices across refills.
	/// </summary>
	internal static List<SegmentEntry> OrderNetwork<T>(
		T startSegment,
		List<T> allMembers,
		Func<T, List<T>> getNeighbors,
		Func<T, bool> shouldPaint = null
	) where T : SmallGrid {
		var result = new List<SegmentEntry>(Math.Max(allMembers.Count, 1));
		var visited = new HashSet<T>();

		if (IsPaintable(startSegment) && visited.Add(startSegment)) {
			ProcessComponent(startSegment, visited, getNeighbors, shouldPaint, result);
		}

		// Include segments in the same network separated by an inline device.
		for (int i = 0; i < allMembers.Count; i++) {
			T member = allMembers[i];
			if (member != null && visited.Add(member)) {
				ProcessComponent(member, visited, getNeighbors, shouldPaint, result);
			}
		}

		return result;
	}

	/// <summary>Collects paintable pipe and inline tank segments from a pipe network.</summary>
	private static bool TryGetPipeSegments(Pipe startPipe, out List<SegmentEntry> ordered) {
		ordered = null;
		// Vents, radiators, and standalone tanks also inherit from Pipe;
		// limit pipe network painting to pipes and inline tanks.
		if (!IsNetworkPipeSegment(startPipe) || startPipe.StructureNetwork == null) {
			return false;
		}

		var members = CollectFromStructureNetwork<Pipe>(startPipe.StructureNetwork, IsNetworkPipeSegment);
		ordered = OrderNetwork(
			startPipe,
			members,
			node => GetSmallCellNeighbors(node, n => n.StructureNetwork == startPipe.StructureNetwork && IsPaintable(n)),
			IsNetworkPipeSegment
		);
		return ordered.Count > 0;
	}

	/// <summary>Collects paintable cable segments from a cable network.</summary>
	private static bool TryGetCableSegments(Cable startCable, out List<SegmentEntry> ordered) {
		ordered = null;
		if (startCable.CableNetwork == null) {
			return false;
		}

		var members = new List<Cable>();
		var cableList = startCable.CableNetwork.CableList;
		if (cableList != null) {
			for (int i = 0; i < cableList.Count; i++) {
				Cable cable = cableList[i];
				if (IsPaintable(cable)) {
					members.Add(cable);
				}
			}
		}

		ordered = OrderNetwork(
			startCable,
			members,
			node => GetSmallCellNeighbors(node, n => n.CableNetwork == startCable.CableNetwork && IsPaintable(n))
		);
		return ordered.Count > 0;
	}

	/// <summary>Collects paintable chute segments from a chute network.</summary>
	private static bool TryGetChuteSegments(Chute startChute, out List<SegmentEntry> ordered) {
		ordered = null;
		if (startChute.StructureNetwork == null) {
			return false;
		}

		var members = CollectFromStructureNetwork<Chute>(startChute.StructureNetwork);
		ordered = OrderNetwork(
			startChute,
			members,
			node => GetSmallCellNeighbors(node, n => n.StructureNetwork == startChute.StructureNetwork && IsPaintable(n))
		);
		return ordered.Count > 0;
	}

	/// <summary>Collects paintable segments from optional LibConstruct pseudo-networks or custom structure networks.</summary>
	private static bool TryGetCustomGridSegments(SmallGrid startGrid, out List<SegmentEntry> ordered) {
		if (PseudoNetworkHelper.TryGetPseudoNetworkSegments(startGrid, out ordered)) {
			return ordered.Count > 0;
		}

		if (startGrid is INetworkedStructure netStruct && netStruct.StructureNetwork != null) {
			var members = CollectFromStructureNetwork<SmallGrid>(netStruct.StructureNetwork, g => g is not Device);
			ordered = PseudoNetworkHelper.OrderByConnections(startGrid, members, g => g.OpenEnds);
			return ordered.Count > 0;
		}

		ordered = null;
		return false;
	}

	/// <summary>Returns <c>true</c> for straight/curved pipes and inline tanks, excluding vents, radiators, and tanks.</summary>
	private static bool IsNetworkPipeSegment(Pipe pipe) => pipe is Piping || pipe is InLineTank;

	/// <summary>Collects all paintable members of type <typeparamref name="T"/> from a <see cref="StructureNetwork"/>.</summary>
	private static List<T> CollectFromStructureNetwork<T>(StructureNetwork network, Func<T, bool> filter = null)
		where T : SmallGrid {
		var list = new List<T>();
		if (network.StructureList == null) {
			return list;
		}

		foreach (var member in network.StructureList) {
			if (member is T typed && IsPaintable(typed) && (filter == null || filter(typed))) {
				list.Add(typed);
			}
		}

		return list;
	}

	/// <summary>Finds adjacent <see cref="SmallCell"/> neighbours connected to <paramref name="current"/>'s open ends.</summary>
	private static List<T> GetSmallCellNeighbors<T>(T current, Func<T, bool> canTraverse) where T : SmallGrid {
		var neighbors = new List<T>(4);
		if (current.OpenEnds == null) {
			return neighbors;
		}

		for (int i = 0; i < current.OpenEnds.Count; i++) {
			Connection end = current.OpenEnds[i];
			if (end == null) {
				continue;
			}
			end.Initialize();
			TryAddCellNeighbor(current, end, end.FacingGrid, canTraverse, neighbors);
			if (end.LocalGrid != end.FacingGrid) {
				TryAddCellNeighbor(current, end, end.LocalGrid, canTraverse, neighbors);
			}
		}

		return neighbors;
	}

	/// <summary>Appends a connected traversable <see cref="SmallCell"/> neighbour at <paramref name="grid"/> if not yet listed.</summary>
	private static void TryAddCellNeighbor<T>(
		T current,
		Connection end,
		Grid3 grid,
		Func<T, bool> canTraverse,
		List<T> neighbors
	) where T : SmallGrid {
		var neighbor = SmallCell.Get<T>(grid);
		if (neighbor != null
			&& neighbor != current
			&& neighbor.IsConnected(end)
			&& canTraverse(neighbor)
			&& !neighbors.Contains(neighbor)) {
			neighbors.Add(neighbor);
		}
	}

	/// <summary>Delegates one connected component to <see cref="NetworkOrderingLogic.ProcessComponent{T}"/>.</summary>
	private static void ProcessComponent<T>(
		T seed,
		HashSet<T> visited,
		Func<T, List<T>> getNeighbors,
		Func<T, bool> shouldPaint,
		List<SegmentEntry> result
	) where T : SmallGrid {
		NetworkOrderingLogic.ProcessComponent(
			seed,
			visited,
			getNeighbors,
			shouldPaint,
			ComparePosition,
			(node, index) => result.Add(new SegmentEntry(node, index))
		);
	}

	/// <summary>Compares two <see cref="Thing"/> instances by rounded world position, tie-breaking by <c>ReferenceId</c>.</summary>
	private static int ComparePosition(Thing a, Thing b) {
		var pa = a.Position;
		var pb = b.Position;
		return NetworkOrderingLogic.ComparePosition(
			pa.x,
			pa.y,
			pa.z,
			a.ReferenceId,
			pb.x,
			pb.y,
			pb.z,
			b.ReferenceId
		);
	}
}
