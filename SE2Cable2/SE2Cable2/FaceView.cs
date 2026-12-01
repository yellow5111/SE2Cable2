using Keen.VRage.Library.Mathematics;

namespace SE2Cable2;

internal readonly record struct FaceView(Vector3D Center, Vector3 Normal, Vector3 AxisU, Vector3 AxisV, Vector3D[] MountQuads, bool HasMount, int Frame);
