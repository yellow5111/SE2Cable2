using System;
using System.Collections.Generic;
using System.Diagnostics;
using Keen.Game2.Simulation.WorldObjects.Characters;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks;
using Keen.Game2.Simulation.WorldObjects.CubeGrids;
using Keen.Game2.Simulation.WorldObjects.CubeGrids.Physicss;
using Keen.VRage.Core;
using Keen.VRage.Core.Game.Components;
using Keen.VRage.Core.Game.Data;
using Keen.VRage.Core.Game.GameSystems.Gravity;
using Keen.VRage.Core.Game.GameSystems.Queries;
using Keen.VRage.Core.Game.Systems;
using Keen.VRage.DCS.Accessors;
using Keen.VRage.DCS.Components;
using Keen.VRage.Library.Mathematics;
using Keen.VRage.Library.Memory;
using Keen.VRage.Physics;
using Keen.VRage.Physics.Data;
using Keen.VRage.Physics.Queries;
using SE2Core;

namespace SE2Cable2;

internal static class CableServer
{
	private readonly record struct Snap(Bubble Bubble, Quaternion Rotation, Vector3I Offset, WorldTransform World, float Displacement, float AngleDeg);

	private static readonly Stopwatch Clock = Stopwatch.StartNew();

	private static double _lastTick;

	private static CubeGridComponent? _held;

	private static Vector3 _grabLocal;

	private static Quaternion _targetOri;

	private static float _distance;

	private static float _radius;

	private static BoundingBoxI _heldBounds;

	private static HashSet<Vector3I>? _heldCells;

	private static Vector3I? _heldProbe;

	private static bool _beamLatch;

	private static double _breakTimer;

	private static double _fuseTimer;

	private static float _wobblePhase;

	private static readonly List<Bubble> Bubbles = new List<Bubble>();

	private static readonly List<GridFrame> Frames = new List<GridFrame>();

	private static string? _toast;

	private static DateTime _toastAt;

	private static int _errors;

	private static CubeBlockComponent? _pryBlock;

	private static double _pryTimer;

	private static string? _pryRefusal;

	private static int FrameOf(CubeGridComponent grid, Vector3I? probe = null)
	{
		for (int i = 0; i < Frames.Count; i++)
		{
			if (Frames[i].Grid == grid)
			{
				if (probe.HasValue && !Frames[i].Probe.HasValue)
				{
					Frames[i] = Frames[i]with
					{
						Probe = probe
					};
				}
				return i;
			}
		}
		Frames.Add(new GridFrame(grid, grid.Data.GetWorldTransform(), probe));
		return Frames.Count - 1;
	}

	public static void Tick(Session session)
	{
		double totalSeconds = Clock.Elapsed.TotalSeconds;
		float dt = (float)Math.Clamp(totalSeconds - _lastTick, 1.0 / 240.0, 0.1);
		_lastTick = totalSeconds;
		try
		{
			TickCore(session, dt);
		}
		catch (Exception value)
		{
			if (_errors++ < 5)
			{
				Log.Write($"Server tick failed: {value}");
			}
			Release("error");
		}
	}

	private static void TickCore(Session session, float dt)
	{
		Tuning t = Tuning.Current;
		Frames.Clear();
		if (!Shared.ModeOn)
		{
			Release(null);
			Shared.TakeWheel();
			Shared.TakeBubbleTaps();
			if (Shared.Snapshot != Snapshot.Empty)
			{
				Shared.Snapshot = Snapshot.Empty;
			}
			return;
		}
		if (!Shared.TryGetCamera(out var wt))
		{
			return;
		}
		IPhysics physics = session.Get<IPhysics>();
		Vector3 vector = M.Rotate(wt.Orientation, M.Forward);
		Bubbles.RemoveAll((Bubble bubble2) => !Alive(bubble2.Grid) || (DateTime.UtcNow - bubble2.Created).TotalSeconds > (double)t.BubbleLifetime);
		for (int num = Shared.TakeBubbleTaps(); num > 0; num--)
		{
			PlaceOrRemoveBubble(session, physics, wt, vector);
		}
		if (Shared.BeamHeld)
		{
			if (_held == null && !_beamLatch)
			{
				TryGrab(session, physics, wt, vector);
			}
			_beamLatch = true;
		}
		else
		{
			_beamLatch = false;
		}
		if (!Shared.BeamHeld && !Shared.DetachHeld)
		{
			Release(null);
		}
		if (_held != null && !Alive(_held))
		{
			Release("target lost");
		}
		FaceView? face = (Shared.Precision ? AimFace(session, physics, wt, vector) : ((FaceView?)null));
		if (_held == null)
		{
			Snapshot snapshot = (Shared.DetachHeld ? TickPry(session, physics, wt, vector, dt) : null);
			if (!Shared.DetachHeld)
			{
				ResetPry();
			}
			if (_held == null)
			{
				Publish((snapshot != null) ? snapshot with
				{
					Prying = true,
					Bubbles = BubbleViews(null),
					Face = face
				} : new Snapshot
				{
					Bubbles = BubbleViews(null),
					Face = face
				});
				return;
			}
		}
		CubeGridComponent held = _held;
		DEntityContext data = held.Data;
		if (!_heldProbe.HasValue)
		{
			held.VisitAllBlocksWithComponent((CubeBlockComponent cubeBlockComponent) =>
			{
				Vector3I valueOrDefault = _heldProbe.GetValueOrDefault();
				if (!_heldProbe.HasValue)
				{
					valueOrDefault = cubeBlockComponent.GetFirstOccupiedCell();
					_heldProbe = valueOrDefault;
				}
			}, includeSubgrids: false);
		}
		WorldTransform worldTransform = data.GetWorldTransform();
		RigidBodyMassProperties rigidBodyMassProperties = data.Get<RigidBodyMassProperties>();
		GridPhysicsComponent gridPhysicsComponent = held.Entity.TryGet<GridPhysicsComponent>();
		bool num2 = gridPhysicsComponent == null || gridPhysicsComponent.GridMotionType == BodyArgs.Motion.Static || rigidBodyMassProperties.InvMass <= 0f;
		double num3 = ((rigidBodyMassProperties.InvMass > 0f) ? (1.0 / (double)rigidBodyMassProperties.InvMass) : double.PositiveInfinity);
		double num4 = t.LiftKgPerPlayer * (float)(1 + t.AssistingPlayers);
		float num5 = (float)(num3 / num4);
		BeamState beamState = ((num2 || num5 > 1f) ? BeamState.Red : ((!(num5 <= t.GreenFraction)) ? BeamState.Orange : BeamState.Green));
		float num6 = ((beamState == BeamState.Orange) ? t.OrangeControl : 1f);
		float num7 = Shared.TakeWheel();
		float num8 = Math.Max(t.MinDistance, _radius + t.Clearance);
		_distance = Math.Clamp(_distance + num7 * t.ScrollStep * num6, num8, Math.Max(num8, t.MaxDistance));
		Vector3 rotInput = Shared.RotInput;
		if (rotInput != Vector3.Zero && beamState != BeamState.Red)
		{
			float num9 = t.RotationSpeedDeg * ((float)Math.PI / 180f) * num6 * dt;
			Vector3 axis = M.Rotate(wt.Orientation, M.Right);
			_targetOri = Quaternion.Normalize(Quaternion.CreateFromAxisAngle(M.Rotate(wt.Orientation, M.Up), rotInput.Y * num9) * Quaternion.CreateFromAxisAngle(axis, (0f - rotInput.X) * num9) * Quaternion.CreateFromAxisAngle(vector, (0f - rotInput.Z) * num9) * _targetOri);
		}
		Vector3D vector3D = WorldTransform.Transform((Vector3D)rigidBodyMassProperties.CenterOfMass, in worldTransform);
		Vector3D vector3D2 = M.Add(wt.Position, vector * _distance);
		if (beamState == BeamState.Orange && t.OrangeWobble > 0f)
		{
			_wobblePhase += dt;
			Vector3 vector2 = M.Rotate(wt.Orientation, M.Up);
			Vector3 vector3 = M.Rotate(wt.Orientation, M.Right);
			vector3D2 = M.Add(vector3D2, (vector2 * MathF.Sin(_wobblePhase * 7.3f) + vector3 * MathF.Sin(_wobblePhase * 5.1f + 1f)) * t.OrangeWobble);
		}
		Quaternion quaternion = _targetOri;
		Snap? snap = ((beamState == BeamState.Red) ? ((Snap?)null) : FindSnap(held, worldTransform, vector3D2, rigidBodyMassProperties.CenterOfMass));
		float num10 = 0f;
		OrientedBoundingBoxD? ghostBox = null;
		Snap value;
		int num11;
		float num12;
		if (snap.HasValue)
		{
			value = snap.Value;
			ghostBox = GridGeom.Box(_heldBounds, value.World);
			vector3D2 = WorldTransform.Transform((Vector3D)rigidBodyMassProperties.CenterOfMass, value.World);
			quaternion = value.World.Orientation;
			if (value.Displacement <= t.FuseDistance)
			{
				num11 = ((value.AngleDeg <= t.FuseAngleDeg) ? 1 : 0);
				if (num11 != 0)
				{
					num12 = 1f;
					goto IL_059f;
				}
			}
			else
			{
				num11 = 0;
			}
			num12 = Math.Clamp(1f - value.Displacement / t.SnapRange, 0.05f, 0.95f);
			goto IL_059f;
		}
		_fuseTimer = 0.0;
		goto IL_0669;
		IL_0669:
		if (beamState != BeamState.Red && data.Has<RigidBodyData>())
		{
			float num13 = t.Stiffness * num6;
			float max = t.MaxSpeed * num6;
			Vector3 b = M.ClampLen(M.Sub(vector3D2, vector3D) * num13, max);
			if (data.TryGet<GravityEffectData>(out var data2))
			{
				b -= data2.GravitySum * (t.GravityCompensation * dt);
			}
			float num14 = t.Response * (1f - t.LoadLag * Math.Clamp(num5, 0f, 1f));
			float t2 = 1f - MathF.Exp((0f - num14) * dt);
			Vector3 b2 = M.ClampLen(M.ToRotationVector(quaternion * Quaternion.Inverse(worldTransform.Orientation)) * (t.AngularStiffness * num6), t.MaxAngularSpeed * num6);
			ref RigidBodyData writePtr = ref data.GetWritePtr<RigidBodyData>();
			Vector3 vector4 = M.Lerp(writePtr.LinearVelocity, b, t2);
			Vector3 vector5 = M.Lerp(writePtr.AngularVelocity, b2, t2);
			if (IsFinite(vector4))
			{
				writePtr.LinearVelocity = vector4;
			}
			if (IsFinite(vector5))
			{
				writePtr.AngularVelocity = vector5;
			}
		}
		Vector3D vector3D3 = WorldTransform.Transform((Vector3D)_grabLocal, in worldTransform);
		bool flag = M.Len(M.Sub(vector3D, wt.Position)) > t.MaxDistance + _radius + t.BreakSlack;
		string reason = "out of range";
		if (!flag && t.BreakOnLineOfSight && Blocked(session, physics, wt.Position, vector3D3, held))
		{
			flag = true;
			reason = "line of sight broken";
		}
		_breakTimer = (flag ? (_breakTimer + (double)dt) : 0.0);
		if (_breakTimer > (double)t.BreakGraceSeconds)
		{
			Release(reason);
			Publish(new Snapshot
			{
				Bubbles = BubbleViews(null),
				Face = face
			});
			return;
		}
		Publish(new Snapshot
		{
			Holding = true,
			BeamEnd = vector3D3,
			State = beamState,
			Load = num5,
			Mass = num3,
			Capacity = num4,
			Distance = _distance,
			HeldBox = GridGeom.Box(_heldBounds, worldTransform),
			HeldFrame = FrameOf(held, _heldProbe),
			GhostFrame = (snap.HasValue ? FrameOf(snap.Value.Bubble.Grid, snap.Value.Bubble.SurfaceCell) : (-1)),
			GhostBox = ghostBox,
			SnapQuality = num10,
			Bubbles = BubbleViews(snap?.Bubble, num10 >= 1f),
			Face = face
		});
		return;
		IL_059f:
		num10 = num12;
		_fuseTimer = ((num11 != 0) ? (_fuseTimer + (double)dt) : 0.0);
		if (num11 != 0 && _fuseTimer >= (double)t.FuseHoldSeconds)
		{
			Bubble bubble = value.Bubble;
			RelativeTransform aInB = new RelativeTransform(GridGeom.V(value.Offset) * 0.25f, value.Rotation);
			Release(null);
			Bubbles.Remove(bubble);
			Toast(Fusion.Fuse(session, held, bubble.Grid, aInB) ? "Fused" : "Fusion failed");
			Publish(new Snapshot
			{
				Bubbles = BubbleViews(null),
				Face = face
			});
			return;
		}
		goto IL_0669;
	}

	private static void ResetPry()
	{
		_pryBlock = null;
		_pryTimer = 0.0;
		_pryRefusal = null;
	}

	private static Snapshot? TickPry(Session session, IPhysics physics, WorldTransform cam, Vector3 camFwd, float dt)
	{
		Tuning current = Tuning.Current;
		if (!CastRay(session, physics, cam.Position, camFwd, current.GrabRange, null, out var hit))
		{
			ResetPry();
			return null;
		}
		CubeGridComponent cubeGridComponent = GridFromHit(session, hit);
		if (cubeGridComponent == null)
		{
			ResetPry();
			return null;
		}
		WorldTransform worldTransform = cubeGridComponent.Data.GetWorldTransform();
		Vector3I v = M.NearestAxis(WorldTransform.TransformDirectionInv(hit.Normal, worldTransform));
		Vector3 vector = CubeGridCoords.WorldToLocal(hit.Position, worldTransform);
		CubeBlockComponent cubeBlockComponent = (cubeGridComponent.GetBlock(CubeGridCoords.LocalToGrid(vector - GridGeom.V(v) * 0.06f)) ?? cubeGridComponent.GetBlock(CubeGridCoords.LocalToGrid(vector - GridGeom.V(v) * 0.13f)))?.TryGet<CubeBlockComponent>();
		if (cubeBlockComponent == null)
		{
			ResetPry();
			return null;
		}
		if (cubeBlockComponent != _pryBlock)
		{
			_pryBlock = cubeBlockComponent;
			_pryTimer = 0.0;
			_pryRefusal = Detach.CanDetach(cubeBlockComponent);
			if (_pryRefusal != null)
			{
				Toast(_pryRefusal);
			}
		}
		double num = cubeBlockComponent.Definition.Mass;
		double num2 = current.LiftKgPerPlayer * (float)(1 + current.AssistingPlayers);
		BeamState beamState = ((_pryRefusal != null || num > num2) ? BeamState.Red : ((!(num <= num2 * (double)current.GreenFraction)) ? BeamState.Orange : BeamState.Green));
		if (beamState != BeamState.Red)
		{
			_pryTimer += dt * ((beamState == BeamState.Orange) ? current.OrangeControl : 1f);
		}
		float num3 = (float)Math.Clamp(_pryTimer / (double)current.DetachSeconds, 0.0, 1.0);
		if (num3 >= 1f)
		{
			ResetPry();
			CubeGridComponent cubeGridComponent2 = Detach.Run(session, cubeBlockComponent);
			if (cubeGridComponent2 != null)
			{
				GrabGrid(cubeGridComponent2, hit.Position, cam);
				DEntityContext data = cubeGridComponent2.Data;
				if (data.Has<RigidBodyData>())
				{
					data = cubeGridComponent2.Data;
					data.GetWritePtr<RigidBodyData>().LinearVelocity += -camFwd * current.DetachKick;
				}
				Toast("Detached");
			}
			else
			{
				Toast("Detach failed");
			}
			return null;
		}
		return new Snapshot
		{
			BeamEnd = hit.Position,
			State = beamState,
			PryProgress = num3,
			PryBox = GridGeom.Box(cubeBlockComponent.AABB, worldTransform),
			PryFrame = FrameOf(cubeGridComponent, cubeBlockComponent.GetFirstOccupiedCell()),
			Mass = num,
			Capacity = num2
		};
	}

	private static void TryGrab(Session session, IPhysics physics, WorldTransform cam, Vector3 camFwd)
	{
		Tuning current = Tuning.Current;
		if (CastRay(session, physics, cam.Position, camFwd, current.GrabRange, null, out var hit))
		{
			CubeGridComponent cubeGridComponent = GridFromHit(session, hit);
			if (cubeGridComponent == null)
			{
				Toast("No grid under the reticle");
			}
			else
			{
				GrabGrid(cubeGridComponent, hit.Position, cam);
			}
		}
	}

	private static void GrabGrid(CubeGridComponent grid, Vector3D grabPoint, WorldTransform cam)
	{
		Tuning current = Tuning.Current;
		WorldTransform worldTransform = grid.Data.GetWorldTransform();
		HashSet<Vector3I> hashSet = GridGeom.CollectCells(grid, current.MaxFuseCells, out var bounds, out var blockCount);
		RigidBodyMassProperties rigidBodyMassProperties = grid.Data.Get<RigidBodyMassProperties>();
		Vector3D a = WorldTransform.Transform((Vector3D)rigidBodyMassProperties.CenterOfMass, in worldTransform);
		Vector3 v = GridGeom.V(bounds.Max - bounds.Min + new Vector3I(1)) * 0.125f;
		_held = grid;
		_grabLocal = CubeGridCoords.WorldToLocal(grabPoint, worldTransform);
		_targetOri = worldTransform.Orientation;
		_heldBounds = bounds;
		_heldCells = hashSet;
		_heldProbe = null;
		grid.VisitAllBlocksWithComponent((CubeBlockComponent b) =>
		{
			Vector3I valueOrDefault = _heldProbe.GetValueOrDefault();
			if (!_heldProbe.HasValue)
			{
				valueOrDefault = b.GetFirstOccupiedCell();
				_heldProbe = valueOrDefault;
			}
		}, includeSubgrids: false);
		_radius = M.Len(v);
		_distance = M.Len(M.Sub(a, cam.Position));
		_breakTimer = 0.0;
		_fuseTimer = 0.0;
		grid.Entity.TryGet<GridPhysicsComponent>()?.SetAlwaysActive(state: true);
		double value = ((rigidBodyMassProperties.InvMass > 0f) ? (1.0 / (double)rigidBodyMassProperties.InvMass) : double.PositiveInfinity);
		Log.Write($"Grabbed '{grid.DisplayName}': {blockCount} blocks, {value:F0} kg, radius {_radius:F1} m, at {_distance:F1} m{((hashSet == null) ? " (too big to fuse)" : "")}");
	}

	private static void Release(string? reason)
	{
		CubeGridComponent held = _held;
		if (held == null)
		{
			return;
		}
		_held = null;
		_heldCells = null;
		try
		{
			if (Alive(held))
			{
				held.Entity.TryGet<GridPhysicsComponent>()?.SetAlwaysActive(state: false);
				DEntityContext data = held.Data;
				if (data.Has<RigidBodyData>())
				{
					data = held.Data;
					ref RigidBodyData writePtr = ref data.GetWritePtr<RigidBodyData>();
					writePtr.LinearVelocity = M.ClampLen(writePtr.LinearVelocity, Tuning.Current.ThrowMaxSpeed);
				}
			}
		}
		catch
		{
		}
		if (reason != null)
		{
			Toast("Beam broke: " + reason);
			Log.Write("Beam released (" + reason + ").");
		}
	}

	private static void PlaceOrRemoveBubble(Session session, IPhysics physics, WorldTransform cam, Vector3 camFwd)
	{
		Tuning current = Tuning.Current;
		if (!CastRay(session, physics, cam.Position, camFwd, current.GrabRange, _held, out var hit))
		{
			return;
		}
		for (int num = Bubbles.Count - 1; num >= 0; num--)
		{
			Bubble bubble = Bubbles[num];
			if (M.Len(M.Sub(CubeGridCoords.LocalToWorld(bubble.LocalPosition, bubble.Grid.Data.GetWorldTransform()), hit.Position)) < 0.2f)
			{
				Bubbles.RemoveAt(num);
				Toast("Bubble removed");
				return;
			}
		}
		CubeGridComponent cubeGridComponent = GridFromHit(session, hit);
		if (cubeGridComponent == null)
		{
			Toast("Bubbles attach to grids");
			return;
		}
		if (!GridGeom.TryFindMount(cubeGridComponent, hit.Position, hit.Normal, out CubeBlockComponent _, out Vector3I surfaceCell, out Vector3I dir))
		{
			Toast("No free mount point here");
			return;
		}
		if (Bubbles.Count >= current.MaxBubbles)
		{
			Bubbles.RemoveAt(0);
		}
		Bubbles.Add(new Bubble
		{
			Grid = cubeGridComponent,
			SurfaceCell = surfaceCell,
			Dir = dir
		});
		Log.Write($"Bubble placed on '{cubeGridComponent.DisplayName}' cell {surfaceCell} dir {dir}.");
	}

	private static BubbleView[] BubbleViews(Bubble? aligned, bool fuseReady = false)
	{
		BubbleView[] array = new BubbleView[Bubbles.Count];
		for (int i = 0; i < Bubbles.Count; i++)
		{
			Bubble bubble = Bubbles[i];
			WorldTransform worldTransform = bubble.Grid.Data.GetWorldTransform();
			var (v, v2) = GridGeom.Perpendicular(bubble.Dir);
			array[i] = new BubbleView(CubeGridCoords.LocalToWorld(bubble.LocalPosition, worldTransform), WorldTransform.TransformDirection(GridGeom.V(bubble.Dir), worldTransform), WorldTransform.TransformDirection(GridGeom.V(v), worldTransform), WorldTransform.TransformDirection(GridGeom.V(v2), worldTransform), (bubble == aligned) & fuseReady, (float)(DateTime.UtcNow - bubble.Created).TotalSeconds, FrameOf(bubble.Grid, bubble.SurfaceCell));
		}
		return array;
	}

	private static Snap? FindSnap(CubeGridComponent a, WorldTransform aWorld, Vector3D cameraTarget, Vector3 comLocal)
	{
		Tuning current = Tuning.Current;
		HashSet<Vector3I> heldCells = _heldCells;
		if (heldCells == null || Bubbles.Count == 0)
		{
			return null;
		}
		Snap? result = null;
		foreach (Bubble bubble in Bubbles)
		{
			CubeGridComponent grid = bubble.Grid;
			if (grid == a || !Alive(grid))
			{
				continue;
			}
			WorldTransform worldTransform = grid.Data.GetWorldTransform();
			Vector3D a2 = CubeGridCoords.LocalToWorld(bubble.LocalPosition, worldTransform);
			Vector3D b = WorldTransform.Transform((Vector3D)comLocal, in aWorld);
			if (M.Len(M.Sub(a2, b)) > _radius + current.SnapRange + 0.5f)
			{
				continue;
			}
			WorldTransform relativeTransform = WorldTransform.GetRelativeTransform(aWorld, worldTransform);
			Quaternion quaternion = M.SnapOrientation(relativeTransform.Orientation);
			float num = M.Angle(relativeTransform.Orientation, quaternion) * (180f / (float)Math.PI);
			if (num > current.SnapAngleDeg)
			{
				continue;
			}
			Vector3I vector3I = M.RotateI(quaternion, new Vector3I(1, 0, 0));
			Vector3I vector3I2 = M.RotateI(quaternion, new Vector3I(0, 1, 0));
			Vector3I vector3I3 = M.RotateI(quaternion, new Vector3I(0, 0, 1));
			Quaternion snapped = Quaternion.Inverse(quaternion);
			Vector3D vector3D = relativeTransform.Position / 0.25;
			Vector3I vector3I4 = new Vector3I((int)Math.Round(vector3D.X), (int)Math.Round(vector3D.Y), (int)Math.Round(vector3D.Z));
			Vector3I dir = bubble.Dir;
			(Vector3I a, Vector3I b) tuple = GridGeom.Perpendicular(dir);
			Vector3I item = tuple.a;
			Vector3I item2 = tuple.b;
			int num2 = (int)MathF.Ceiling(current.SnapRange / 0.25f) + 1;
			Vector3I vector3I5 = M.RotateI(snapped, -dir);
			for (int i = -1; i <= num2; i++)
			{
				for (int j = -1; j <= 1; j++)
				{
					for (int k = -1; k <= 1; k++)
					{
						Vector3I vector3I6 = vector3I4 - dir * i + item * j + item2 * k;
						float num3 = (float)(M.Len(new Vector3D((double)vector3I6.X - vector3D.X, (double)vector3I6.Y - vector3D.Y, (double)vector3I6.Z - vector3D.Z)) * 0.25);
						if (num3 > current.SnapRange || (result.HasValue && num3 >= result.Value.Displacement))
						{
							continue;
						}
						Vector3I vector3I7 = M.RotateI(snapped, bubble.AnchorCell - vector3I6);
						if (!heldCells.Contains(vector3I7))
						{
							continue;
						}
						if (current.RequireMountOnHeld)
						{
							CubeBlockComponent cubeBlockComponent = a.GetBlock(vector3I7)?.TryGet<CubeBlockComponent>();
							Vector3I vector3I8 = vector3I7 + vector3I5;
							if (cubeBlockComponent == null || !cubeBlockComponent.CanConnectBlock(new BoundingBoxI(vector3I8, vector3I8), Base6Directions.GetDirection(vector3I5)))
							{
								continue;
							}
						}
						bool flag = true;
						foreach (Vector3I item3 in heldCells)
						{
							Vector3I position = vector3I * item3.X + vector3I2 * item3.Y + vector3I3 * item3.Z + vector3I6;
							if (grid.GetBlock(position) != null)
							{
								flag = false;
								break;
							}
						}
						if (flag)
						{
							WorldTransform world = worldTransform * new WorldTransform(GridGeom.V(vector3I6) * 0.25f, quaternion);
							result = new Snap(bubble, quaternion, vector3I6, world, num3, num);
						}
					}
				}
			}
		}
		if (result.HasValue && M.Len(M.Sub(WorldTransform.Transform((Vector3D)comLocal, result.Value.World), cameraTarget)) > current.SnapRange * 1.75f + 0.25f)
		{
			return null;
		}
		return result;
	}

	private static FaceView? AimFace(Session session, IPhysics physics, WorldTransform cam, Vector3 camFwd)
	{
		if (!CastRay(session, physics, cam.Position, camFwd, Tuning.Current.GrabRange, _held, out var hit))
		{
			return null;
		}
		CubeGridComponent cubeGridComponent = GridFromHit(session, hit);
		if (cubeGridComponent == null)
		{
			return null;
		}
		WorldTransform worldTransform = cubeGridComponent.Data.GetWorldTransform();
		bool flag = GridGeom.TryFindMount(cubeGridComponent, hit.Position, hit.Normal, out CubeBlockComponent block, out Vector3I surfaceCell, out Vector3I dir);
		if (!flag)
		{
			if (block == null)
			{
				return null;
			}
			dir = M.NearestAxis(WorldTransform.TransformDirectionInv(hit.Normal, worldTransform));
			surfaceCell = CubeGridCoords.LocalToGrid(CubeGridCoords.WorldToLocal(hit.Position, worldTransform) - GridGeom.V(dir) * 0.06f);
		}
		var (v, v2) = GridGeom.Perpendicular(dir);
		return new FaceView(CubeGridCoords.LocalToWorld(CubeGridCoords.GridToLocal(surfaceCell) + GridGeom.V(dir) * 0.126f, worldTransform), WorldTransform.TransformDirection(GridGeom.V(dir), worldTransform), WorldTransform.TransformDirection(GridGeom.V(v), worldTransform), WorldTransform.TransformDirection(GridGeom.V(v2), worldTransform), (block != null) ? GridGeom.MountQuads(block, dir, worldTransform) : Array.Empty<Vector3D>(), flag, FrameOf(cubeGridComponent, flag ? new Vector3I?(surfaceCell) : ((Vector3I?)null)));
	}

	private static bool CastRay(Session session, IPhysics physics, Vector3D from, Vector3 dir, float length, CubeGridComponent? ignoreGrid, out SweepQueryHit hit)
	{
		hit = default;
		Buffer<DEntity> ignoredEntities = default;
		foreach (Entity item in session.GetEntitiesOfType<CharacterComponent>())
		{
			if (M.Len(M.Sub(item.Data.GetWorldTransform().Position, from)) < 4f)
			{
				ignoredEntities.Add(item.DEntity);
			}
		}
		if (ignoreGrid != null)
		{
			ignoredEntities.Add(ignoreGrid.DEntity);
		}
		using RayCastArgs args = new RayCastArgs
		{
			Position = from,
			Direction = dir * length,
			IgnoredEntities = ignoredEntities
		};
		using Buffer<SweepQueryHit> buffer = default;
		physics.CastRay(buffer, in args, CollisionPreset.Closest);
		double num = double.MaxValue;
		bool result = false;
		for (int i = 0; i < buffer.Count; i++)
		{
			if (buffer[i].Fraction < num)
			{
				num = buffer[i].Fraction;
				hit = buffer[i];
				result = true;
			}
		}
		return result;
	}

	private static bool Blocked(Session session, IPhysics physics, Vector3D from, Vector3D to, CubeGridComponent held)
	{
		Vector3 vector = M.Sub(to, from);
		float num = M.Len(vector);
		if (num < 0.3f)
		{
			return false;
		}
		if (!CastRay(session, physics, from, vector * (1f / num), num - 0.15f, held, out var _))
		{
			return false;
		}
		return true;
	}

	private static CubeGridComponent? GridFromHit(Session session, SweepQueryHit hit)
	{
		Entity entity = Entity.TryGetFromDataEntity((Scene: session.Scene, Entity: hit.Body));
		CubeGridComponent cubeGridComponent = entity?.TryGet<CubeGridComponent>();
		if (cubeGridComponent == null)
		{
			if (entity == null)
			{
				return null;
			}
			CubeBlockComponent? cubeBlockComponent = entity.TryGet<CubeBlockComponent>();
			if (cubeBlockComponent == null)
			{
				return null;
			}
			cubeGridComponent = cubeBlockComponent.Grid;
		}
		return cubeGridComponent;
	}

	private static bool Alive(CubeGridComponent grid)
	{
		try
		{
			return !grid.GridClosing && grid.Entity.Scene != null;
		}
		catch
		{
			return false;
		}
	}

	private static bool IsFinite(Vector3 v)
	{
		if (float.IsFinite(v.X) && float.IsFinite(v.Y))
		{
			return float.IsFinite(v.Z);
		}
		return false;
	}

	private static void Toast(string text)
	{
		_toast = text;
		_toastAt = DateTime.UtcNow;
	}

	private static void Publish(Snapshot s)
	{
		s = s with
		{
			Frames = Frames.ToArray()
		};
		Shared.Snapshot = ((_toast == null) ? s : s with
		{
			Toast = _toast,
			ToastAt = _toastAt
		});
	}

	public static void Reset()
	{
		_held = null;
		_heldCells = null;
		Bubbles.Clear();
		Shared.Snapshot = Snapshot.Empty;
	}
}
