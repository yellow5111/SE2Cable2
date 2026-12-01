using System;
using Keen.Game2.Simulation.WorldObjects.CubeGrids;
using Keen.VRage.Library.Mathematics;

namespace SE2Cable2;

internal sealed class Bubble
{
	public required CubeGridComponent Grid;

	public required Vector3I SurfaceCell;

	public required Vector3I Dir;

	public DateTime Created = DateTime.UtcNow;

	public Vector3I AnchorCell => SurfaceCell + Dir;

	public Vector3 LocalPosition => CubeGridCoords.GridToLocal(SurfaceCell) + new Vector3(Dir.X, Dir.Y, Dir.Z) * 0.125f;
}
