using Keen.VRage.Library.Mathematics;

namespace SE2Cable2;

internal readonly record struct BubbleView(Vector3D Position, Vector3 Normal, Vector3 AxisU, Vector3 AxisV, bool Aligned, float Age, int Frame);
