using System;
using System.Collections.Generic;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks;
using Keen.Game2.Simulation.WorldObjects.CubeGrids;
using Keen.VRage.Core;
using Keen.VRage.Core.Game.Data;
using Keen.VRage.Library.Mathematics;

namespace SE2Cable2;

internal static class GridGeom
{
	public const float Cell = 0.25f;

	public static Vector3 V(Vector3I v)
	{
		return new Vector3(v.X, v.Y, v.Z);
	}

	public static (Vector3I a, Vector3I b) Perpendicular(Vector3I n)
	{
		if (n.X == 0)
		{
			if (n.Y == 0)
			{
				return (a: new Vector3I(1, 0, 0), b: new Vector3I(0, 1, 0));
			}
			return (a: new Vector3I(1, 0, 0), b: new Vector3I(0, 0, 1));
		}
		return (a: new Vector3I(0, 1, 0), b: new Vector3I(0, 0, 1));
	}

	public static HashSet<Vector3I>? CollectCells(CubeGridComponent grid, int cap, out BoundingBoxI bounds, out int blockCount)
	{
		HashSet<Vector3I> cells = new HashSet<Vector3I>();
		Vector3I min = new Vector3I(int.MaxValue);
		Vector3I max = new Vector3I(int.MinValue);
		int blocks = 0;
		bool over = false;
		grid.VisitAllBlocksWithComponent((CubeBlockComponent b) =>
		{
			blocks++;
			foreach (BoundingBoxI transformedOccupiedCellGroup in b.GetTransformedOccupiedCellGroups())
			{
				for (int i = transformedOccupiedCellGroup.Min.X; i <= transformedOccupiedCellGroup.Max.X; i++)
				{
					for (int j = transformedOccupiedCellGroup.Min.Y; j <= transformedOccupiedCellGroup.Max.Y; j++)
					{
						for (int k = transformedOccupiedCellGroup.Min.Z; k <= transformedOccupiedCellGroup.Max.Z; k++)
						{
							if (cells.Count >= cap)
							{
								over = true;
								return;
							}
							Vector3I item = new Vector3I(i, j, k);
							cells.Add(item);
							min = new Vector3I(Math.Min(min.X, i), Math.Min(min.Y, j), Math.Min(min.Z, k));
							max = new Vector3I(Math.Max(max.X, i), Math.Max(max.Y, j), Math.Max(max.Z, k));
						}
					}
				}
			}
		}, includeSubgrids: false);
		blockCount = blocks;
		bounds = ((cells.Count > 0) ? new BoundingBoxI(min, max) : new BoundingBoxI(Vector3I.Zero, Vector3I.Zero));
		if (!over)
		{
			return cells;
		}
		return null;
	}

	public static OrientedBoundingBoxD Box(BoundingBoxI cells, WorldTransform gridWorld)
	{
		return CubeGridCoords.GridToWorldOriented(cells, gridWorld);
	}

	public static bool TryFindMount(CubeGridComponent grid, Vector3D hitPos, Vector3 hitNormalWorld, out CubeBlockComponent? block, out Vector3I surfaceCell, out Vector3I dir)
	{
		block = null;
		surfaceCell = default;
		WorldTransform worldTransform = grid.Data.GetWorldTransform();
		Vector3 v = WorldTransform.TransformDirectionInv(hitNormalWorld, worldTransform);
		dir = M.NearestAxis(v);
		Vector3 vector = V(dir);
		Vector3 vector2 = CubeGridCoords.WorldToLocal(hitPos, worldTransform);
		block = (grid.GetBlock(CubeGridCoords.LocalToGrid(vector2 - vector * 0.06f)) ?? grid.GetBlock(CubeGridCoords.LocalToGrid(vector2 - vector * 0.13f)))?.TryGet<CubeBlockComponent>();
		if (block == null)
		{
			return false;
		}
		Base6Directions.Direction direction = Base6Directions.GetDirection(dir);
		Base6Directions.Direction key = block.BlockOrientation.TransformDirectionInverse(direction);
		if (!block.Definition.MountPointsGroupsPerDirection.TryGetValue(key, out var value))
		{
			return false;
		}
		Vector3I mountPointsPositionOffset = block.GetMountPointsPositionOffset();
		MatrixI transformation = new MatrixI(block.BlockOrientation);
		float num = float.MaxValue;
		bool result = false;
		foreach (MountPointsGroupData item in value)
		{
			if (!block.IsMountPointEnabled(item))
			{
				continue;
			}
			Vector3I min = Vector3I.Transform(item.GroupBoundingBox.Min, in transformation);
			Vector3I max = Vector3I.Transform(item.GroupBoundingBox.Max, in transformation);
			Vector3I.MinMax(ref min, ref max);
			for (int i = min.X; i <= max.X; i++)
			{
				for (int j = min.Y; j <= max.Y; j++)
				{
					for (int k = min.Z; k <= max.Z; k++)
					{
						Vector3I vector3I = mountPointsPositionOffset + new Vector3I(i, j, k);
						Vector3 vector3 = CubeGridCoords.GridToLocal(vector3I) - vector2;
						float num2 = Vector3.Dot(vector3, vector3);
						if (num2 < num && grid.GetBlock(vector3I + dir) == null)
						{
							num = num2;
							surfaceCell = vector3I;
							result = true;
						}
					}
				}
			}
		}
		return result;
	}

	public static Vector3D[] MountQuads(CubeBlockComponent block, Vector3I dir, WorldTransform gridWorld)
	{
		List<Vector3D> list = new List<Vector3D>();
		Base6Directions.Direction key = block.BlockOrientation.TransformDirectionInverse(Base6Directions.GetDirection(dir));
		if (!block.Definition.MountPointsGroupsPerDirection.TryGetValue(key, out var value))
		{
			return Array.Empty<Vector3D>();
		}
		Vector3I mountPointsPositionOffset = block.GetMountPointsPositionOffset();
		MatrixI transformation = new MatrixI(block.BlockOrientation);
		var (pu, pv) = Perpendicular(dir);
		foreach (MountPointsGroupData item in value)
		{
			Vector3 mask;
			float plane;
			if (block.IsMountPointEnabled(item))
			{
				Vector3I min = Vector3I.Transform(item.GroupBoundingBox.Min, in transformation);
				Vector3I max = Vector3I.Transform(item.GroupBoundingBox.Max, in transformation);
				Vector3I.MinMax(ref min, ref max);
				Vector3 vector = CubeGridCoords.GridToLocal(mountPointsPositionOffset + min) - new Vector3(0.125f);
				Vector3 vector2 = CubeGridCoords.GridToLocal(mountPointsPositionOffset + max) + new Vector3(0.125f);
				mask = new Vector3(Math.Abs(dir.X), Math.Abs(dir.Y), Math.Abs(dir.Z));
				bool flag = dir.X + dir.Y + dir.Z > 0;
				plane = Vector3.Dot(flag ? vector2 : vector, mask) + (flag ? 0.01f : (-0.01f));
				float u = Vector3.Dot(vector, V(pu));
				float u2 = Vector3.Dot(vector2, V(pu));
				float v = Vector3.Dot(vector, V(pv));
				float v2 = Vector3.Dot(vector2, V(pv));
				Vector3[] array = new Vector3[4]
				{
					P(u, v),
					P(u2, v),
					P(u2, v2),
					P(u, v2)
				};
				foreach (Vector3 position in array)
				{
					list.Add(CubeGridCoords.LocalToWorld(position, gridWorld));
				}
			}
			Vector3 P(float num, float num2)
			{
				return V(pu) * num + V(pv) * num2 + mask * plane;
			}
		}
		return list.ToArray();
	}
}
