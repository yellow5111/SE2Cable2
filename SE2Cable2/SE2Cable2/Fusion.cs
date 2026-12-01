using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using Keen.Game2.Simulation.GameSystems.BlockPlacement;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks;
using Keen.Game2.Simulation.WorldObjects.CubeGrids;
using Keen.VRage.Core;
using Keen.VRage.Core.Game.Components;
using Keen.VRage.Core.Game.Systems;
using Keen.VRage.DCS.Accessors;
using Keen.VRage.DCS.Components;
using Keen.VRage.DCS.ObjectBuilders;
using Keen.VRage.Library.Mathematics;
using Keen.VRage.Physics.Data;
using SE2Core;

namespace SE2Cable2;

internal static class Fusion
{
	private delegate void SerializeEnumerable(GameEntitySerializer serializer, IEnumerable<Entity> startingEntities, EntityBundle targetBundle, GameEntitySerializer.SerializationCondition condition, GameEntitySerializer.BundleSerializationParameters parameters);

	private delegate void SerializeSpan(GameEntitySerializer serializer, Span<Entity> startingEntities, EntityBundle targetBundle, GameEntitySerializer.SerializationCondition condition, GameEntitySerializer.BundleSerializationParameters parameters);

	private static SerializeEnumerable? _serializeEnumerable;

	private static SerializeSpan? _serializeSpan;

	internal static void Declare(Feature f)
	{
		MethodInfo methodInfo = f.NeedMethod(typeof(GameEntitySerializer), "Serialize", null, (MethodBase m) =>
		{
			ParameterInfo[] parameters = m.GetParameters();
			return parameters.Length == 4 && (parameters[0].ParameterType == typeof(IEnumerable<Entity>) || parameters[0].ParameterType == typeof(Span<Entity>));
		}) as MethodInfo;
		_serializeEnumerable = null;
		_serializeSpan = null;
		if (!(methodInfo == null))
		{
			if (methodInfo.GetParameters()[0].ParameterType == typeof(Span<Entity>))
			{
				_serializeSpan = (SerializeSpan)Delegate.CreateDelegate(typeof(SerializeSpan), methodInfo);
			}
			else
			{
				_serializeEnumerable = (SerializeEnumerable)Delegate.CreateDelegate(typeof(SerializeEnumerable), methodInfo);
			}
		}
	}

	private static void SerializeMany(GameEntitySerializer serializer, List<Entity> entities, EntityBundle bundle, GameEntitySerializer.SerializationCondition condition)
	{
		if (_serializeEnumerable != null)
		{
			_serializeEnumerable(serializer, entities, bundle, condition, default);
			return;
		}
		if (_serializeSpan != null)
		{
			_serializeSpan(serializer, CollectionsMarshal.AsSpan(entities), bundle, condition, default);
			return;
		}
		throw new InvalidOperationException("GameEntitySerializer.Serialize(entities) not available on this game build");
	}

	public static bool Fuse(Session session, CubeGridComponent a, CubeGridComponent b, RelativeTransform aInB)
	{
		if (!Hooks.Fusion.On)
		{
			return false;
		}
		List<Entity> blocks = new List<Entity>();
		a.VisitAllBlocksWithComponent((CubeBlockComponent blk) =>
		{
			blocks.Add(blk.Entity);
		}, includeSubgrids: false);
		if (blocks.Count == 0)
		{
			return false;
		}
		HashSet<Entity> set = new HashSet<Entity>(blocks);
		EntityBundle bundle = new EntityBundle();
		SerializeMany(session.EntitySerializer, blocks, bundle, (Entity ent, bool _) => ent.TryGet<CubeGridComponent>() == null && ent.TryGet<CubeBlockComponent>() != null && set.Contains(ent));
		EntityBundle entityBundle = bundle.CloneBundle();
		Dictionary<Entity, Entity> dictionary = new Dictionary<Entity, Entity>();
		int num = 0;
		for (int num2 = 0; num2 < entityBundle.Roots; num2++)
		{
			EntityObjectBuilder prefab = entityBundle.Builders[num2];
			if (prefab.TryGetOB<CubeBlockComponent, CubeBlockObjectBuilder>() != null)
			{
				ChildTransformComponentObjectBuilder childTransformComponentObjectBuilder = prefab.TryGetOB<ChildTransformComponent, ChildTransformComponentObjectBuilder>();
				if (childTransformComponentObjectBuilder != null)
				{
					RelativeTransform transform = childTransformComponentObjectBuilder.Transform;
					childTransformComponentObjectBuilder.Transform = new RelativeTransform(RelativeTransform.Transform(transform.Position, aInB), Quaternion.Normalize(aInB.Orientation * transform.Orientation));
					num++;
				}
				Entity entity = entityBundle.Entities[num2];
				if (entity != null)
				{
					dictionary[entity] = b.Entity;
				}
			}
		}
		DEntityContext data = a.Data;
		if (data.Has<RigidBodyData>())
		{
			data = a.Data;
			ref RigidBodyData writePtr = ref data.GetWritePtr<RigidBodyData>();
			writePtr.LinearVelocity = Vector3.Zero;
			writePtr.AngularVelocity = Vector3.Zero;
		}
		a.GridClosing = true;
		session.MarkEntityForClose(a.Entity);
		List<Entity> list = (from e in session.Get<IEntitySpawner>().SpawnBundle(new GameEntitySerializer.BundleInitArgs
			{
				Bundle = entityBundle,
				EntityParents = dictionary
			})
			where e.TryGet<CubeBlockComponent>() != null
			select e).ToList();
		try
		{
			session.Get<IBlockPlacement>().OnBlocksAdded(list, new BoundingBox(Vector3.Zero, Vector3.Zero));
		}
		catch (Exception ex)
		{
			Diag.Once("fuse-effects", "OnBlocksAdded failed (effects only): " + ex.Message);
		}
		Log.Write($"FUSED {blocks.Count} blocks ({num} re-framed, {list.Count} spawned) into grid '{b.DisplayName}'.");
		return list.Count > 0;
	}
}
