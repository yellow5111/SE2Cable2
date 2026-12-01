using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Keen.Game2.Simulation.GameSystems.BlockPlacement;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks.MechanicalBlocks;
using Keen.Game2.Simulation.WorldObjects.CubeGrids;
using Keen.Game2.Simulation.WorldObjects.CubeGrids.Physicss;
using Keen.VRage.Core.Game.Components;
using Keen.VRage.Core.Game.Systems;
using Keen.VRage.DCS.Components;
using Keen.VRage.DCS.ObjectBuilders;
using Keen.VRage.DCS.Serialization;
using Keen.VRage.Physics.Data;
using SE2Core;

namespace SE2Cable2;

internal static class Detach
{
	internal static MethodInfo? CloneOnSplit;

	public static string? CanDetach(CubeBlockComponent block)
	{
		if (block.Entity.TryGet<ToppedMechanicalBlockComponent>() != null)
		{
			return "Mechanical blocks can't be detached";
		}
		int count = 0;
		block.Grid.VisitAllBlocksWithComponent((CubeBlockComponent _) =>
		{
			count++;
		}, includeSubgrids: false);
		if (count > 1)
		{
			return null;
		}
		return "Single block - just beam it";
	}

	public static CubeGridComponent? Run(Session session, CubeBlockComponent block)
	{
		CubeGridComponent grid = block.Grid;
		Dictionary<Entity, Entity> externalPairings = new Dictionary<Entity, Entity>();
		EntityBundle entityBundle = new EntityBundle();
		session.EntitySerializer.Serialize(grid.Entity, entityBundle, Condition, new GameEntitySerializer.BundleSerializationParameters
		{
			SkipReferencedEntitiesSerialization = true
		});
		entityBundle = entityBundle.CloneBundle(new EntityCloningContext(externalPairings));
		EntityObjectBuilder entityObjectBuilder = entityBundle.Builders[0];
		entityObjectBuilder.DebugName += "_Cable";
		try
		{
			CubeGridSplitterComponent cubeGridSplitterComponent = grid.Entity.TryGet<CubeGridSplitterComponent>();
			if (cubeGridSplitterComponent != null && CloneOnSplit != null)
			{
				CloneOnSplit.Invoke(cubeGridSplitterComponent, new object[1] { entityObjectBuilder });
			}
		}
		catch (Exception ex)
		{
			Diag.Once("detach-clone", "CloneComponentsOnGridSplit failed (continuing): " + ex.Message);
		}
		CubeGridObjectBuilder obj = entityObjectBuilder.OB<CubeGridComponent, CubeGridObjectBuilder>();
		obj.DelayInitSyncOps = false;
		obj.SpawnedFromSplit = true;
		GridPhysicsObjectBuilder gridPhysicsObjectBuilder = entityObjectBuilder.TryGetOB<GridPhysicsComponent, GridPhysicsObjectBuilder>();
		if (gridPhysicsObjectBuilder != null)
		{
			gridPhysicsObjectBuilder.MotionType = BodyArgs.Motion.Dynamic;
		}
		List<Entity> blocks = new List<Entity> { block.Entity };
		try
		{
			session.Get<IBlockPlacement>().OnBlocksRemoved(blocks);
		}
		catch (Exception ex2)
		{
			Diag.Once("detach-fx", "OnBlocksRemoved failed (effects only): " + ex2.Message);
		}
		session.MarkEntityForClose(block.Entity);
		Entity[] array = session.Get<IEntitySpawner>().SpawnBundle(entityBundle);
		CubeGridComponent cubeGridComponent = array.Select((Entity e) => e.TryGet<CubeGridComponent>()).FirstOrDefault((CubeGridComponent g) => g != null);
		if (cubeGridComponent == null)
		{
			Log.Write("Detach: spawn produced no grid.");
			return null;
		}
		HarmonyLib.AccessTools.Method(typeof(CubeGridComponent), "CommitBlockChanges").Invoke(cubeGridComponent, null);
		Log.Write($"DETACHED '{block.Definition.UIData.Name}' from '{grid.DisplayName}' ({array.Length} entities spawned).");
		return cubeGridComponent;
		bool Condition(Entity entity, bool _)
		{
			CubeBlockComponent cubeBlockComponent = entity.TryGet<CubeBlockComponent>();
			CubeGridComponent cubeGridComponent2 = entity.TryGet<CubeGridComponent>();
			if (cubeGridComponent2 != null || cubeBlockComponent == null || cubeBlockComponent.Grid != grid)
			{
				if (cubeGridComponent2 != grid)
				{
					externalPairings.TryAdd(entity, entity);
				}
				return true;
			}
			return cubeBlockComponent == block;
		}
	}
}
