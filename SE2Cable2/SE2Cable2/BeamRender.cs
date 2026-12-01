using System;
using System.Diagnostics;
using System.Linq;
using Keen.Game2.Client.GameSystems.CameraSystems;
using Keen.Game2.Client.GameSystems.UI3D;
using Keen.VRage.Core;
using Keen.VRage.Core.Game.Data;
using Keen.VRage.Core.Game.Systems;
using Keen.VRage.DCS.Components;
using Keen.VRage.Library.Mathematics;
using SE2Core;

namespace SE2Cable2;

internal static class BeamRender
{
	private static readonly Stopwatch Clock = Stopwatch.StartNew();

	private static Entity? _cameraSystem;

	private static object? _cameraSession;

	internal static void Declare(Feature f)
	{
		f.Postfix(typeof(UI3DSessionComponent), "UpdateTransform", typeof(BeamRender), "Postfix");
	}

	public static bool TryGetCamera(out WorldTransform wt)
	{
		wt = default;
		Session client = Sessions.Client;
		if (client == null)
		{
			return false;
		}
		if (client != _cameraSession || _cameraSystem == null)
		{
			_cameraSession = client;
			_cameraSystem = client.GetEntitiesOfType<CameraSystemComponent>().FirstOrDefault();
		}
		Entity entity = _cameraSystem?.TryGet<CameraSystemComponent>()?.RenderCameraEntity;
		if (entity == null)
		{
			return false;
		}
		wt = entity.Data.GetWorldTransform();
		return true;
	}

	private static void Postfix(UI3DSessionComponent __instance)
	{
		try
		{
			if (TryGetCamera(out var wt))
			{
				Shared.SetCamera(wt);
				Snapshot snapshot = Shared.Snapshot;
				StatusHud.Update(snapshot);
				if (Shared.ModeOn)
				{
					Draw(__instance, wt, snapshot);
					Diag.Once("render-first", "Beam renderer live.");
				}
			}
		}
		catch (Exception value)
		{
			Diag.Once("render-fail", $"Beam render failed: {value}");
		}
	}

	private static ColorSRGB StateColor(BeamState s, float a = 1f)
	{
		return s switch
		{
			BeamState.Green => new ColorSRGB(0.25f, 1f, 0.45f, a), 
			BeamState.Orange => new ColorSRGB(1f, 0.6f, 0.12f, a), 
			_ => new ColorSRGB(1f, 0.18f, 0.12f, a), 
		};
	}

	private static void Draw(UI3DSessionComponent ui, WorldTransform cam, Snapshot snap)
	{
		Tuning current = Tuning.Current;
		float num = (float)Clock.Elapsed.TotalSeconds;
		Vector3 vector = M.Rotate(cam.Orientation, M.Forward);
		Vector3 vector2 = M.Rotate(cam.Orientation, M.Right);
		Vector3 vector3 = M.Rotate(cam.Orientation, M.Up);
		if (snap.Holding || snap.Prying)
		{
			Vector3D vector3D = M.Add(cam.Position, vector * 0.45f + vector2 * 0.22f - vector3 * 0.2f);
			Rebase rebase = new Rebase(snap, snap.Prying ? snap.PryFrame : snap.HeldFrame);
			Vector3D vector3D2 = rebase.P(snap.BeamEnd);
			Vector3 vector4 = M.Sub(vector3D2, vector3D);
			float num2 = M.Len(vector4);
			float num3 = (snap.Prying ? (0.4f + snap.PryProgress) : Math.Clamp(snap.Load, 0f, 1.5f));
			float num4 = current.BeamThickness * (0.7f + num3);
			Vector3 vector5 = M.Norm(Vector3.Cross(vector4, vector));
			if (vector5 == Vector3.Zero)
			{
				vector5 = vector2;
			}
			Vector3 vector6 = M.Norm(Vector3.Cross(vector4, vector5));
			Vector3D start = vector3D;
			for (int i = 1; i <= 16; i++)
			{
				float num5 = (float)i / 16f;
				Vector3D vector3D3 = M.Add(vector3D, vector4 * num5);
				if (i < 16)
				{
					float num6 = MathF.Sin(num5 * (float)Math.PI);
					float num7 = snap.State switch
					{
						BeamState.Orange => 0.05f + 0.02f * num2, 
						BeamState.Red => 0.02f, 
						_ => 0.006f, 
					} * num6 * (snap.Prying ? (1.5f + 3f * snap.PryProgress) : 1f);
					vector3D3 = M.Add(vector3D3, vector5 * (MathF.Sin(num * 23f + num5 * 17f) * num7) + vector6 * (MathF.Cos(num * 19f + num5 * 11f) * num7 * 0.6f));
				}
				float a = 0.75f + 0.25f * MathF.Sin(num * 12f - num5 * 9f);
				ui.DrawLine(start, StateColor(snap.State, a), vector3D3, StateColor(snap.State, a), num4);
				start = vector3D3;
			}
			ui.DrawLine(vector3D, new ColorSRGB(1f, 1f, 1f, 0.5f), vector3D2, new ColorSRGB(1f, 1f, 1f, 0.5f), num4 * 0.35f);
			Cross(ui, vector3D2, vector2, vector3, 0.08f, StateColor(snap.State), num4);
			OrientedBoundingBoxD? pryBox = snap.PryBox;
			if (pryBox.HasValue)
			{
				OrientedBoundingBoxD valueOrDefault = pryBox.GetValueOrDefault();
				OrientedBoundingBoxD bounds = rebase.Box(valueOrDefault);
				float num8 = 0.5f + 0.5f * MathF.Sin(num * (8f + 30f * snap.PryProgress));
				ui.DrawHighlightOutline(bounds, StateColor(snap.State, 0.5f + 0.5f * num8), current.OutlineWidth * (1f + snap.PryProgress), 0.2f + 0.8f * snap.PryProgress);
			}
			pryBox = snap.HeldBox;
			if (pryBox.HasValue)
			{
				OrientedBoundingBoxD valueOrDefault2 = pryBox.GetValueOrDefault();
				OrientedBoundingBoxD bounds2 = rebase.Box(valueOrDefault2);
				ui.DrawHighlightOutline(bounds2, StateColor(snap.State, 0.85f), current.OutlineWidth, 0.25f);
			}
			pryBox = snap.GhostBox;
			if (pryBox.HasValue)
			{
				OrientedBoundingBoxD valueOrDefault3 = pryBox.GetValueOrDefault();
				OrientedBoundingBoxD bounds3 = new Rebase(snap, snap.GhostFrame).Box(valueOrDefault3);
				bool flag = snap.SnapQuality >= 1f;
				float a2 = (flag ? (0.6f + 0.4f * MathF.Sin(num * 18f)) : (0.45f + 0.2f * MathF.Sin(num * 5f)));
				ColorSRGB color = (flag ? new ColorSRGB(0.3f, 1f, 0.5f, a2) : new ColorSRGB(0.3f, 0.85f, 1f, a2));
				ui.DrawHighlightOutline(bounds3, color, current.OutlineWidth, 1f);
			}
		}
		BubbleView[] bubbles = snap.Bubbles;
		for (int j = 0; j < bubbles.Length; j++)
		{
			BubbleView bubbleView = bubbles[j];
			Rebase rebase2 = new Rebase(snap, bubbleView.Frame);
			DrawBubble(ui, bubbleView with
			{
				Position = rebase2.P(bubbleView.Position),
				Normal = rebase2.D(bubbleView.Normal),
				AxisU = rebase2.D(bubbleView.AxisU),
				AxisV = rebase2.D(bubbleView.AxisV)
			}, num);
		}
		FaceView? face = snap.Face;
		if (face.HasValue)
		{
			FaceView valueOrDefault4 = face.GetValueOrDefault();
			Rebase rebase3 = new Rebase(snap, valueOrDefault4.Frame);
			DrawFace(ui, valueOrDefault4 with
			{
				Center = rebase3.P(valueOrDefault4.Center),
				Normal = rebase3.D(valueOrDefault4.Normal),
				AxisU = rebase3.D(valueOrDefault4.AxisU),
				AxisV = rebase3.D(valueOrDefault4.AxisV),
				MountQuads = valueOrDefault4.MountQuads.Select(((Rebase)rebase3).P).ToArray()
			});
		}
	}

	private static void DrawBubble(UI3DSessionComponent ui, BubbleView b, float time)
	{
		Tuning current = Tuning.Current;
		float num = Math.Clamp(b.Age / 0.25f, 0f, 1f);
		float num2 = (b.Aligned ? (0.65f + 0.35f * MathF.Sin(time * 20f)) : (0.75f + 0.25f * MathF.Sin(time * 4f)));
		ColorSRGB colorSRGB = (b.Aligned ? new ColorSRGB(0.35f, 1f, 0.5f, num2) : new ColorSRGB(0.3f, 0.85f, 1f, num2));
		Vector3D vector3D = M.Add(b.Position, b.Normal * 0.01f);
		float num3 = 0.125f * num;
		Vector3 vector = b.AxisU * num3;
		Vector3 vector2 = b.AxisV * num3;
		Vector3D[] array = new Vector3D[4]
		{
			M.Add(vector3D, -vector - vector2),
			M.Add(vector3D, vector - vector2),
			M.Add(vector3D, vector + vector2),
			M.Add(vector3D, -vector + vector2)
		};
		ui.DrawQuad(array[0], array[1], array[2], array[3], new ColorSRGB(colorSRGB, 0.55f * num2));
		for (int i = 0; i < 4; i++)
		{
			ui.DrawLine(array[i], colorSRGB, array[(i + 1) % 4], colorSRGB, current.BubbleLineWidth);
		}
		float num4 = current.BubbleSize * (b.Aligned ? 1.4f : 1f) * num;
		Vector3D a = M.Add(b.Position, b.Normal * (num4 * 1.8f + 0.04f * MathF.Sin(time * 3f)));
		Vector3D vector3D2 = M.Add(a, b.Normal * num4);
		Vector3D vector3D3 = M.Add(a, -b.Normal * num4);
		Vector3D[] array2 = new Vector3D[4]
		{
			M.Add(a, b.AxisU * num4),
			M.Add(a, b.AxisV * num4),
			M.Add(a, -b.AxisU * num4),
			M.Add(a, -b.AxisV * num4)
		};
		for (int j = 0; j < 4; j++)
		{
			Vector3D vector3D4 = array2[(j + 1) % 4];
			ui.DrawQuad(array2[j], vector3D4, vector3D2, vector3D2, new ColorSRGB(colorSRGB, 0.35f * num2));
			ui.DrawQuad(array2[j], vector3D4, vector3D3, vector3D3, new ColorSRGB(colorSRGB, 0.25f * num2));
			ui.DrawLine(array2[j], colorSRGB, vector3D4, colorSRGB, current.BubbleLineWidth);
			ui.DrawLine(array2[j], colorSRGB, vector3D2, colorSRGB, current.BubbleLineWidth);
			ui.DrawLine(array2[j], colorSRGB, vector3D3, colorSRGB, current.BubbleLineWidth);
		}
		ui.DrawLine(vector3D3, colorSRGB, vector3D, new ColorSRGB(colorSRGB, 0.3f), current.BubbleLineWidth * 0.6f);
		if (current.BubbleBeacon > 0f)
		{
			ui.DrawLine(vector3D2, new ColorSRGB(colorSRGB, 0.8f * num2), M.Add(vector3D2, b.Normal * current.BubbleBeacon), new ColorSRGB(colorSRGB, 0f), current.BubbleLineWidth);
		}
	}

	private static void DrawFace(UI3DSessionComponent ui, FaceView face)
	{
		ColorSRGB colorSRGB = new ColorSRGB(1f, 1f, 1f, 0.35f);
		for (int i = -6; i <= 7; i++)
		{
			float num = ((float)i - 0.5f) * 0.25f;
			float num2 = 1.625f;
			Vector3D start = M.Add(face.Center, face.AxisU * num - face.AxisV * num2);
			Vector3D end = M.Add(face.Center, face.AxisU * num + face.AxisV * num2);
			Vector3D start2 = M.Add(face.Center, face.AxisV * num - face.AxisU * num2);
			Vector3D end2 = M.Add(face.Center, face.AxisV * num + face.AxisU * num2);
			ColorSRGB colorSRGB2 = new ColorSRGB(colorSRGB, 0.03f);
			Vector3D vector3D = M.Add(face.Center, face.AxisU * num);
			Vector3D vector3D2 = M.Add(face.Center, face.AxisV * num);
			ui.DrawLine(start, colorSRGB2, vector3D, colorSRGB, 1.5f);
			ui.DrawLine(vector3D, colorSRGB, end, colorSRGB2, 1.5f);
			ui.DrawLine(start2, colorSRGB2, vector3D2, colorSRGB, 1.5f);
			ui.DrawLine(vector3D2, colorSRGB, end2, colorSRGB2, 1.5f);
		}
		ui.DrawLine(face.Center, new ColorSRGB(0.3f, 0.9f, 1f, 0.9f), M.Add(face.Center, face.Normal * 0.6f), new ColorSRGB(0.3f, 0.9f, 1f, 0f), 3f);
		ui.DrawLine(face.Center, new ColorSRGB(1f, 0.3f, 0.3f, 0.9f), M.Add(face.Center, face.AxisU * 0.5f), new ColorSRGB(1f, 0.3f, 0.3f, 0f), 3f);
		ui.DrawLine(face.Center, new ColorSRGB(0.3f, 1f, 0.3f, 0.9f), M.Add(face.Center, face.AxisV * 0.5f), new ColorSRGB(0.3f, 1f, 0.3f, 0f), 3f);
		if (face.HasMount)
		{
			float num3 = (float)Clock.Elapsed.TotalSeconds;
			float num4 = 0.6f + 0.4f * MathF.Sin(num3 * 8f);
			ColorSRGB colorSRGB3 = new ColorSRGB(0.3f, 0.85f, 1f, num4);
			float num5 = 0.125f;
			Vector3D vector3D3 = M.Add(face.Center, -face.AxisU * num5 - face.AxisV * num5);
			Vector3D vector3D4 = M.Add(face.Center, face.AxisU * num5 - face.AxisV * num5);
			Vector3D vector3D5 = M.Add(face.Center, face.AxisU * num5 + face.AxisV * num5);
			Vector3D vector3D6 = M.Add(face.Center, -face.AxisU * num5 + face.AxisV * num5);
			ui.DrawQuad(vector3D3, vector3D4, vector3D5, vector3D6, new ColorSRGB(colorSRGB3, 0.45f * num4));
			ui.DrawLine(vector3D3, colorSRGB3, vector3D4, colorSRGB3, Tuning.Current.BubbleLineWidth);
			ui.DrawLine(vector3D4, colorSRGB3, vector3D5, colorSRGB3, Tuning.Current.BubbleLineWidth);
			ui.DrawLine(vector3D5, colorSRGB3, vector3D6, colorSRGB3, Tuning.Current.BubbleLineWidth);
			ui.DrawLine(vector3D6, colorSRGB3, vector3D3, colorSRGB3, Tuning.Current.BubbleLineWidth);
		}
		ColorSRGB colorSRGB4 = new ColorSRGB(0.8f, 1f, 0.3f, 0.9f);
		for (int j = 0; j + 3 < face.MountQuads.Length; j += 4)
		{
			for (int k = 0; k < 4; k++)
			{
				ui.DrawLine(face.MountQuads[j + k], colorSRGB4, face.MountQuads[j + (k + 1) % 4], colorSRGB4, 2.5f);
			}
			ui.DrawQuad(face.MountQuads[j], face.MountQuads[j + 1], face.MountQuads[j + 2], face.MountQuads[j + 3], new ColorSRGB(0.8f, 1f, 0.3f, 0.12f));
		}
	}

	private static void Cross(UI3DSessionComponent ui, Vector3D p, Vector3 right, Vector3 up, float s, ColorSRGB c, float thick)
	{
		ui.DrawLine(M.Add(p, -right * s), c, M.Add(p, right * s), c, thick);
		ui.DrawLine(M.Add(p, -up * s), c, M.Add(p, up * s), c, thick);
	}

	public static void Reset()
	{
		_cameraSystem = null;
		_cameraSession = null;
	}
}
