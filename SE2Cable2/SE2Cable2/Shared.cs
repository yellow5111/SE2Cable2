using Keen.VRage.Core;
using Keen.VRage.Library.Mathematics;

namespace SE2Cable2;

internal static class Shared
{
	private static readonly object Lock = new object();

	public static volatile bool ModeOn;

	public static volatile bool Gate;

	public static volatile bool BeamHeld;

	public static volatile bool DetachHeld;

	public static volatile bool Precision;

	public static volatile bool CtrlHeld;

	private static float _wheel;

	private static int _bubbleTaps;

	private static Vector3 _rotInput;

	private static WorldTransform _camera;

	private static bool _cameraValid;

	public static volatile Snapshot Snapshot = SE2Cable2.Snapshot.Empty;

	public static Vector3 RotInput
	{
		get
		{
			lock (Lock)
			{
				return _rotInput;
			}
		}
		set
		{
			lock (Lock)
			{
				_rotInput = value;
			}
		}
	}

	public static void AddWheel(float notches)
	{
		lock (Lock)
		{
			_wheel += notches;
		}
	}

	public static float TakeWheel()
	{
		lock (Lock)
		{
			float wheel = _wheel;
			_wheel = 0f;
			return wheel;
		}
	}

	public static void AddBubbleTap()
	{
		lock (Lock)
		{
			_bubbleTaps++;
		}
	}

	public static int TakeBubbleTaps()
	{
		lock (Lock)
		{
			int bubbleTaps = _bubbleTaps;
			_bubbleTaps = 0;
			return bubbleTaps;
		}
	}

	public static void SetCamera(WorldTransform wt)
	{
		lock (Lock)
		{
			_camera = wt;
			_cameraValid = true;
		}
	}

	public static bool TryGetCamera(out WorldTransform wt)
	{
		lock (Lock)
		{
			wt = _camera;
			return _cameraValid;
		}
	}
}
