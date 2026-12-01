using Keen.VRage.Core;
using Keen.VRage.Library.Mathematics;

namespace SE2Cable2;

internal readonly struct Rebase
{
	private readonly bool _active;

	private readonly WorldTransform _server;

	private readonly WorldTransform _client;

	public Rebase(Snapshot snap, int frame)
	{
		_active = false;
		_server = (_client = default);
		if (frame >= 0 && frame < snap.Frames.Length)
		{
			GridFrame frame2 = snap.Frames[frame];
			if (GridPairing.TryGetClient(in frame2, out var client))
			{
				_active = true;
				_server = frame2.Server;
				_client = client;
			}
		}
	}

	public Vector3D P(Vector3D p)
	{
		if (!_active)
		{
			return p;
		}
		return WorldTransform.Transform(WorldTransform.TransformInv(p, _server), in _client);
	}

	public Vector3 D(Vector3 d)
	{
		if (!_active)
		{
			return d;
		}
		return WorldTransform.TransformDirection(WorldTransform.TransformDirectionInv(d, _server), _client);
	}

	public OrientedBoundingBoxD Box(OrientedBoundingBoxD b)
	{
		if (!_active)
		{
			return b;
		}
		Quaternion quaternion = _client.Orientation * Quaternion.Inverse(_server.Orientation);
		return new OrientedBoundingBoxD(P(b.Center), in b.HalfExtent, Quaternion.Normalize(quaternion * b.Orientation));
	}
}
