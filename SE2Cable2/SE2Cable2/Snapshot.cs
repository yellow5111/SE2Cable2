using System;
using Keen.VRage.Library.Mathematics;

namespace SE2Cable2;

internal sealed record Snapshot
{
	public bool Holding { get; init; }

	public Vector3D BeamEnd { get; init; }

	public BeamState State { get; init; }

	public float Load { get; init; }

	public double Mass { get; init; }

	public double Capacity { get; init; }

	public float Distance { get; init; }

	public OrientedBoundingBoxD? HeldBox { get; init; }

	public OrientedBoundingBoxD? GhostBox { get; init; }

	public float SnapQuality { get; init; }

	public BubbleView[] Bubbles { get; init; } = Array.Empty<BubbleView>();

	public FaceView? Face { get; init; }

	public bool Prying { get; init; }

	public float PryProgress { get; init; }

	public OrientedBoundingBoxD? PryBox { get; init; }

	public GridFrame[] Frames { get; init; } = Array.Empty<GridFrame>();

	public int HeldFrame { get; init; } = -1;

	public int GhostFrame { get; init; } = -1;

	public int PryFrame { get; init; } = -1;

	public string? Toast { get; init; }

	public DateTime ToastAt { get; init; }

	public static readonly Snapshot Empty = new Snapshot();
}
