using System.Collections.Generic;
using System.Diagnostics;
using Keen.Game2.Simulation.WorldObjects.CubeGrids;
using Keen.VRage.Core;
using Keen.VRage.Core.Game.Data;
using Keen.VRage.Core.Game.Systems;
using Keen.VRage.DCS.Components;
using Keen.VRage.Library.Mathematics;
using SE2Core;

namespace SE2Cable2;

internal static class GridPairing
{
	private sealed class Entry
	{
		public CubeGridComponent? Client;

		public double LastSearch = double.MinValue;
	}

	private const double MaxDistance = 5.0;

	private const float MaxAngle = 0.2f;

	private const double SearchInterval = 0.5;

	private static readonly Dictionary<object, Entry> Cache = new Dictionary<object, Entry>(ReferenceEqualityComparer.Instance);

	private static readonly Stopwatch Clock = Stopwatch.StartNew();

	private static object? _session;

	public static bool TryGetClient(in GridFrame frame, out WorldTransform client)
	{
		client = default;
		Session client2 = Sessions.Client;
		if (client2 == null)
		{
			return false;
		}
		if (client2 != _session)
		{
			Cache.Clear();
			_session = client2;
		}
		if (!Cache.TryGetValue(frame.Grid, out Entry value))
		{
			value = (Cache[frame.Grid] = new Entry());
		}
		if (value.Client != null && Matches(value.Client, in frame, out client))
		{
			return true;
		}
		double totalSeconds = Clock.Elapsed.TotalSeconds;
		if (totalSeconds - value.LastSearch < 0.5)
		{
			return false;
		}
		value.LastSearch = totalSeconds;
		value.Client = null;
		double num = double.MaxValue;
		foreach (Entity item in client2.GetEntitiesOfType<CubeGridComponent>())
		{
			CubeGridComponent cubeGridComponent = item.TryGet<CubeGridComponent>();
			if (cubeGridComponent != null && Matches(cubeGridComponent, in frame, out var wt))
			{
				double num2 = M.Len(wt.Position - frame.Server.Position);
				if (num2 < num)
				{
					num = num2;
					value.Client = cubeGridComponent;
					client = wt;
				}
			}
		}
		if (value.Client != null)
		{
			Diag.Once("pair-first", $"Grid pairing live (first match off by {num * 100.0:F1} cm).");
		}
		return value.Client != null;
	}

	private static bool Matches(CubeGridComponent g, in GridFrame frame, out WorldTransform wt)
	{
		wt = default;
		try
		{
			if (g.GridClosing || g.Entity.Scene == null)
			{
				return false;
			}
			wt = g.Data.GetWorldTransform();
			if (M.Len(wt.Position - frame.Server.Position) > 5.0)
			{
				return false;
			}
			if (M.Angle(wt.Orientation, frame.Server.Orientation) > 0.2f)
			{
				return false;
			}
			Vector3I? probe = frame.Probe;
			int result;
			if (probe.HasValue)
			{
				Vector3I valueOrDefault = probe.GetValueOrDefault();
				result = ((g.GetBlock(valueOrDefault) != null) ? 1 : 0);
			}
			else
			{
				result = 1;
			}
			return (byte)result != 0;
		}
		catch
		{
			return false;
		}
	}

	public static void Reset()
	{
		Cache.Clear();
	}
}
