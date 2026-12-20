// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System.Collections.Generic;
using Xunit;

namespace SprayerMkII.Tests;

public sealed class NetworkOrderingLogicTests {
	private sealed class FakeNode {
		public readonly string Name;
		public readonly float X;
		public readonly float Y;
		public readonly float Z;
		public readonly long ReferenceId;
		public readonly bool Paintable;

		public FakeNode(string name, float x, float y, float z, long referenceId, bool paintable = true) {
			Name = name;
			X = x;
			Y = y;
			Z = z;
			ReferenceId = referenceId;
			Paintable = paintable;
		}

		public override string ToString() => Name;
	}

	private static int CompareNodes(FakeNode a, FakeNode b) =>
		NetworkOrderingLogic.ComparePosition(a.X, a.Y, a.Z, a.ReferenceId, b.X, b.Y, b.Z, b.ReferenceId);

	[Fact]
	public void ComparePosition_OrdersByRoundedXThenYThenZThenReferenceId() {
		// X takes precedence over Y, Z, ReferenceId.
		Assert.True(NetworkOrderingLogic.ComparePosition(1.00f, 9.0f, 9.0f, 99, 2.00f, 0.0f, 0.0f, 1) < 0);

		// Equal rounded X -> compare Y.
		Assert.True(NetworkOrderingLogic.ComparePosition(1.001f, 1.00f, 9.0f, 99, 1.004f, 2.00f, 0.0f, 1) < 0);

		// Equal rounded X and Y -> compare Z.
		Assert.True(NetworkOrderingLogic.ComparePosition(1.00f, 2.00f, -0.50f, 99, 1.00f, 2.00f, 0.50f, 1) < 0);

		// Equal rounded X, Y, Z (within 0.004f noise) -> tie-break by ReferenceId.
		Assert.True(NetworkOrderingLogic.ComparePosition(1.001f, 2.002f, 3.003f, 10, 1.004f, 1.999f, 2.999f, 20) < 0);
		Assert.True(NetworkOrderingLogic.ComparePosition(1.001f, 2.002f, 3.003f, 20, 1.004f, 1.999f, 2.999f, 10) > 0);
		Assert.Equal(0, NetworkOrderingLogic.ComparePosition(1.001f, 2.00f, 3.00f, 42, 1.004f, 2.00f, 3.00f, 42));
	}

	[Fact]
	public void ProcessComponent_LinearRunAssignsStableStripeIndicesRegardlessOfClickedSeed() {
		// Linear pipe run: A(0,0,0) - B(1,0,0) - C(2,0,0) - D(3,0,0)
		var a = new FakeNode("A", 0f, 0f, 0f, 1);
		var b = new FakeNode("B", 1f, 0f, 0f, 2);
		var c = new FakeNode("C", 2f, 0f, 0f, 3);
		var d = new FakeNode("D", 3f, 0f, 0f, 4);

		var graph = new Dictionary<FakeNode, List<FakeNode>> {
			[a] = new() { b },
			[b] = new() { a, c },
			[c] = new() { b, d },
			[d] = new() { c }
		};

		// Click C (middle segment): paint radiates outward from C, but pattern index starts at endpoint A.
		var visitedFromC = new HashSet<FakeNode> { c };
		var resultFromC = new List<(FakeNode Node, int Index)>();
		NetworkOrderingLogic.ProcessComponent(
			c,
			visitedFromC,
			n => graph[n],
			null,
			CompareNodes,
			(n, idx) => resultFromC.Add((n, idx))
		);

		Assert.Equal(new[] { c, b, d, a }, resultFromC.ConvertAll(e => e.Node));
		Assert.Equal(new[] { 2, 1, 3, 0 }, resultFromC.ConvertAll(e => e.Index));

		// Click D (far end): pattern indices stay identical to clicking C.
		var visitedFromD = new HashSet<FakeNode> { d };
		var resultFromD = new List<(FakeNode Node, int Index)>();
		NetworkOrderingLogic.ProcessComponent(
			d,
			visitedFromD,
			n => graph[n],
			null,
			CompareNodes,
			(n, idx) => resultFromD.Add((n, idx))
		);

		Assert.Equal(new[] { d, c, b, a }, resultFromD.ConvertAll(e => e.Node));
		Assert.Equal(new[] { 3, 2, 1, 0 }, resultFromD.ConvertAll(e => e.Index));
	}

	[Fact]
	public void PickPatternRoot_ClosedLoopFallsBackToLowestPositionNode() {
		// 4-node loop (every node has degree 2): lowest position is B(0,0,1) with ref 5.
		var a = new FakeNode("A", 1f, 0f, 0f, 1);
		var b = new FakeNode("B", 0f, 0f, 1f, 5);
		var c = new FakeNode("C", 0f, 0f, 1f, 2); // same pos as B, lower ReferenceId -> wins!
		var d = new FakeNode("D", 1f, 1f, 0f, 4);

		var adjacency = new Dictionary<FakeNode, List<FakeNode>> {
			[a] = new() { b, d },
			[b] = new() { a, c },
			[c] = new() { b, d },
			[d] = new() { c, a }
		};

		var root = NetworkOrderingLogic.PickPatternRoot(
			new List<FakeNode> { a, b, c, d },
			adjacency,
			null,
			CompareNodes
		);

		Assert.Same(c, root);
	}

	[Fact]
	public void ProcessComponent_NonPaintableBridgeDoesNotAdvancePatternIndex() {
		// A(paintable) - Bridge(non-paintable) - B(paintable)
		var a = new FakeNode("A", 0f, 0f, 0f, 1, paintable: true);
		var bridge = new FakeNode("Bridge", 1f, 0f, 0f, 2, paintable: false);
		var b = new FakeNode("B", 2f, 0f, 0f, 3, paintable: true);

		var graph = new Dictionary<FakeNode, List<FakeNode>> {
			[a] = new() { bridge },
			[bridge] = new() { a, b },
			[b] = new() { bridge }
		};

		var visited = new HashSet<FakeNode> { a };
		var emitted = new List<(FakeNode Node, int Index)>();
		NetworkOrderingLogic.ProcessComponent(
			a,
			visited,
			n => graph[n],
			n => n.Paintable,
			CompareNodes,
			(n, idx) => emitted.Add((n, idx))
		);

		Assert.Equal(2, emitted.Count);
		Assert.Equal((a, 0), emitted[0]);
		Assert.Equal((b, 1), emitted[1]);
	}
}
