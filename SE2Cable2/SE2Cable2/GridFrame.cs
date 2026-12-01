using Keen.VRage.Core;
using Keen.VRage.Library.Mathematics;

namespace SE2Cable2;

internal readonly record struct GridFrame(object Grid, WorldTransform Server, Vector3I? Probe);
