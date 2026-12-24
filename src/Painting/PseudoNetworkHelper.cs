// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Pipes;

namespace SprayerMkII;

/// <summary>
/// Optional reflection bridge for <c>LibConstruct.IPseudoNetworkMember`1</c> networks and
/// spatial connection-graph ordering for custom <see cref="SmallGrid"/> networks.
/// </summary>
internal static class PseudoNetworkHelper {
	/// <summary>Cached reflection metadata for a type implementing <c>LibConstruct.IPseudoNetworkMember`1</c>.</summary>
	private sealed class PseudoNetworkInfo {
		public readonly PropertyInfo NetworkProp;
		public readonly PropertyInfo ConnectionsProp;
		public PropertyInfo MembersProp;

		/// <summary>Initialises cached interface properties for a pseudo-network member type.</summary>
		public PseudoNetworkInfo(PropertyInfo networkProp, PropertyInfo connectionsProp) {
			NetworkProp = networkProp;
			ConnectionsProp = connectionsProp;
		}
	}

	private const string PseudoNetworkInterfaceName = "LibConstruct.IPseudoNetworkMember`1";
	private static readonly Dictionary<Type, PseudoNetworkInfo> PseudoNetworkCache = new();

	/// <summary>Queries optional <c>LibConstruct</c> pseudo-networks via cached reflection, failing softly on error.</summary>
	internal static bool TryGetPseudoNetworkSegments(
		SmallGrid startGrid,
		out List<NetworkPaintHelper.SegmentEntry> ordered
	) {
		ordered = null;

		try {
			var info = GetPseudoNetworkInfo(startGrid.GetType());
			if (!TryGetRawPseudoMembers(startGrid, info, out var rawMembers)) {
				return false;
			}

			var members = CollectPaintablePseudoMembers(rawMembers);
			if (members.Count == 0) {
				return false;
			}

			ordered = OrderByConnections(startGrid, members, grid => GetPseudoConnections(grid, info));
			return true;
		} catch (Exception ex) {
			SprayerMkIIPlugin.Log?.LogWarning($"Failed to inspect pseudo-network for {startGrid.PrefabName}: {ex.Message}");
			ordered = null;
			return false;
		}
	}

	/// <summary>Builds a spatial connection graph for custom/pseudo-network members and orders them via two-pass BFS.</summary>
	internal static List<NetworkPaintHelper.SegmentEntry> OrderByConnections(
		SmallGrid startGrid,
		List<SmallGrid> allMembers,
		Func<SmallGrid, IEnumerable<Connection>> getConnections
	) {
		BuildConnectionIndex(allMembers, getConnections, out var connsByMember, out var membersByGrid);
		return NetworkPaintHelper.OrderNetwork(
			startGrid,
			allMembers,
			current => FindConnectedNeighbors(current, connsByMember, membersByGrid)
		);
	}

	/// <summary>Resolves the <c>Members</c> enumerable from a <c>LibConstruct</c> pseudo-network.</summary>
	private static bool TryGetRawPseudoMembers(SmallGrid startGrid, PseudoNetworkInfo info, out IEnumerable rawMembers) {
		rawMembers = null;
		var network = info?.NetworkProp.GetValue(startGrid);
		if (network == null) {
			return false;
		}

		info.MembersProp ??= network.GetType().GetProperty("Members", BindingFlags.Public | BindingFlags.Instance);
		rawMembers = info.MembersProp?.GetValue(network) as IEnumerable;
		return rawMembers != null;
	}

	/// <summary>Filters and deduplicates paintable non-device <see cref="SmallGrid"/> members from a raw enumerable.</summary>
	private static List<SmallGrid> CollectPaintablePseudoMembers(IEnumerable rawMembers) {
		var members = new List<SmallGrid>();
		var seen = new HashSet<SmallGrid>();
		foreach (var item in rawMembers) {
			if (item is SmallGrid grid && grid is not Device && NetworkPaintHelper.IsPaintable(grid) && seen.Add(grid)) {
				members.Add(grid);
			}
		}
		return members;
	}

	/// <summary>Returns the reflected <c>Connections</c> for <paramref name="grid"/>, falling back to <see cref="SmallGrid.OpenEnds"/>.</summary>
	private static IEnumerable<Connection> GetPseudoConnections(SmallGrid grid, PseudoNetworkInfo fallbackInfo) {
		var gridInfo = GetPseudoNetworkInfo(grid.GetType()) ?? fallbackInfo;
		var connProp = gridInfo.ConnectionsProp;
		if (connProp?.DeclaringType?.IsInstanceOfType(grid) == true
			&& connProp.GetValue(grid) is IEnumerable<Connection> conns) {
			return conns;
		}

		return grid.OpenEnds;
	}

	/// <summary>Caches <c>LibConstruct.IPseudoNetworkMember`1</c> property descriptors for <paramref name="type"/>.</summary>
	private static PseudoNetworkInfo GetPseudoNetworkInfo(Type type) {
		if (PseudoNetworkCache.TryGetValue(type, out var cached)) {
			return cached;
		}

		PseudoNetworkInfo found = null;
		foreach (var iface in type.GetInterfaces()) {
			if (!iface.IsGenericType || iface.GetGenericTypeDefinition().FullName != PseudoNetworkInterfaceName) {
				continue;
			}

			var netProp = iface.GetProperty("Network", BindingFlags.Public | BindingFlags.Instance);
			var connProp = iface.GetProperty("Connections", BindingFlags.Public | BindingFlags.Instance);
			if (netProp != null) {
				found = new PseudoNetworkInfo(netProp, connProp);
				break;
			}
		}

		PseudoNetworkCache[type] = found;
		return found;
	}

	/// <summary>Indexes every member's connections by member and by <see cref="Grid3"/> cell.</summary>
	private static void BuildConnectionIndex(
		List<SmallGrid> allMembers,
		Func<SmallGrid, IEnumerable<Connection>> getConnections,
		out Dictionary<SmallGrid, List<Connection>> connsByMember,
		out Dictionary<Grid3, List<SmallGrid>> membersByGrid
	) {
		connsByMember = new Dictionary<SmallGrid, List<Connection>>(allMembers.Count);
		membersByGrid = new Dictionary<Grid3, List<SmallGrid>>();

		foreach (var member in allMembers) {
			var conns = CollectMemberConnections(member, getConnections(member), membersByGrid);
			if (conns.Count == 0 && member.SmallCell != null) {
				IndexAtGrid(membersByGrid, member.SmallCell.SmallGrid, member);
			}
			connsByMember[member] = conns;
		}
	}

	/// <summary>Initialises non-null connections for <paramref name="member"/> and indexes them in <paramref name="membersByGrid"/>.</summary>
	private static List<Connection> CollectMemberConnections(
		SmallGrid member,
		IEnumerable<Connection> raw,
		Dictionary<Grid3, List<SmallGrid>> membersByGrid
	) {
		var conns = new List<Connection>();
		if (raw == null) {
			return conns;
		}

		foreach (var conn in raw.Where(c => c != null)) {
			conn.Initialize();
			conns.Add(conn);
			IndexAtGrid(membersByGrid, conn.LocalGrid, member);
		}
		return conns;
	}

	/// <summary>Adds <paramref name="member"/> to the cell bucket at <paramref name="grid"/>.</summary>
	private static void IndexAtGrid(Dictionary<Grid3, List<SmallGrid>> membersByGrid, Grid3 grid, SmallGrid member) {
		if (!membersByGrid.TryGetValue(grid, out var list)) {
			list = new List<SmallGrid>(2);
			membersByGrid[grid] = list;
		}

		if (!list.Contains(member)) {
			list.Add(member);
		}
	}

	/// <summary>Finds all members spatially connected to <paramref name="current"/> via indexed open ends.</summary>
	private static List<SmallGrid> FindConnectedNeighbors(
		SmallGrid current,
		Dictionary<SmallGrid, List<Connection>> connsByMember,
		Dictionary<Grid3, List<SmallGrid>> membersByGrid
	) {
		var neighbors = new List<SmallGrid>(4);
		if (!connsByMember.TryGetValue(current, out var conns)) {
			return neighbors;
		}

		foreach (var end in conns) {
			CollectLinkedAt(current, end, end.FacingGrid, connsByMember, membersByGrid, neighbors);
			if (end.LocalGrid != end.FacingGrid) {
				CollectLinkedAt(current, end, end.LocalGrid, connsByMember, membersByGrid, neighbors);
			}
		}

		return neighbors;
	}

	/// <summary>Appends any member at <paramref name="targetGrid"/> linked to <paramref name="end"/> into <paramref name="neighbors"/>.</summary>
	private static void CollectLinkedAt(
		SmallGrid current,
		Connection end,
		Grid3 targetGrid,
		Dictionary<SmallGrid, List<Connection>> connsByMember,
		Dictionary<Grid3, List<SmallGrid>> membersByGrid,
		List<SmallGrid> neighbors
	) {
		if (!membersByGrid.TryGetValue(targetGrid, out var candidates)) {
			return;
		}

		foreach (var candidate in candidates.Where(
			c => c != current && !neighbors.Contains(c) && IsLinked(end, c, connsByMember)
		)) {
			neighbors.Add(candidate);
		}
	}

	/// <summary>Returns <c>true</c> if <paramref name="candidate"/> connects to <paramref name="end"/> directly or via matching facing grids.</summary>
	private static bool IsLinked(
		Connection end,
		SmallGrid candidate,
		Dictionary<SmallGrid, List<Connection>> connsByMember
	) {
		if (candidate.IsConnected(end)) {
			return true;
		}

		return connsByMember.TryGetValue(candidate, out var otherConns)
			&& otherConns.Any(other => other.LocalGrid == end.FacingGrid && other.FacingGrid == end.LocalGrid);
	}
}
