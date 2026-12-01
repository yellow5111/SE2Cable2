using System;
using Keen.VRage.Library.Mathematics;

namespace SE2Cable2;

internal static class M
{
	public static readonly Vector3 Right = new Vector3(1f, 0f, 0f);

	public static readonly Vector3 Up = new Vector3(0f, 1f, 0f);

	public static readonly Vector3 Forward = new Vector3(0f, 0f, -1f);

	public static float Len(Vector3 v)
	{
		return MathF.Sqrt(Vector3.Dot(v, v));
	}

	public static double Len(Vector3D v)
	{
		return Math.Sqrt(v.X * v.X + v.Y * v.Y + v.Z * v.Z);
	}

	public static Vector3 Norm(Vector3 v)
	{
		float num = Len(v);
		if (!(num > 1E-06f))
		{
			return Vector3.Zero;
		}
		return v * (1f / num);
	}

	public static Vector3 ClampLen(Vector3 v, float max)
	{
		float num = Len(v);
		if (!(num > max) || !(num > 1E-06f))
		{
			return v;
		}
		return v * (max / num);
	}

	public static Vector3 F(Vector3D v)
	{
		return new Vector3((float)v.X, (float)v.Y, (float)v.Z);
	}

	public static Vector3D D(Vector3 v)
	{
		return new Vector3D(v.X, v.Y, v.Z);
	}

	public static Vector3 Sub(Vector3D a, Vector3D b)
	{
		return new Vector3((float)(a.X - b.X), (float)(a.Y - b.Y), (float)(a.Z - b.Z));
	}

	public static Vector3D Add(Vector3D a, Vector3 b)
	{
		return new Vector3D(a.X + (double)b.X, a.Y + (double)b.Y, a.Z + (double)b.Z);
	}

	public static Vector3 Rotate(Quaternion q, Vector3 v)
	{
		return Vector3.Transform(v, q);
	}

	public static Vector3 Lerp(Vector3 a, Vector3 b, float t)
	{
		return a + (b - a) * t;
	}

	public static Vector3 ToRotationVector(Quaternion q)
	{
		if (q.W < 0f)
		{
			q = new Quaternion(0f - q.X, 0f - q.Y, 0f - q.Z, 0f - q.W);
		}
		float num = Math.Clamp(q.W, -1f, 1f);
		float num2 = 2f * MathF.Acos(num);
		float num3 = MathF.Sqrt(Math.Max(0f, 1f - num * num));
		if (num3 < 1E-05f)
		{
			return new Vector3(q.X, q.Y, q.Z) * 2f;
		}
		return new Vector3(q.X, q.Y, q.Z) * (num2 / num3);
	}

	public static float Angle(Quaternion a, Quaternion b)
	{
		return Len(ToRotationVector(b * Quaternion.Inverse(a)));
	}

	public static Vector3I NearestAxis(Vector3 v)
	{
		float num = MathF.Abs(v.X);
		float num2 = MathF.Abs(v.Y);
		float num3 = MathF.Abs(v.Z);
		if (num >= num2 && num >= num3)
		{
			return new Vector3I((Math.Sign(v.X) == 0) ? 1 : Math.Sign(v.X), 0, 0);
		}
		if (num2 >= num3)
		{
			return new Vector3I(0, (Math.Sign(v.Y) == 0) ? 1 : Math.Sign(v.Y), 0);
		}
		return new Vector3I(0, 0, (Math.Sign(v.Z) == 0) ? 1 : Math.Sign(v.Z));
	}

	public static Quaternion SnapOrientation(Quaternion q)
	{
		Vector3I vector3I = NearestAxis(Rotate(q, Forward));
		Vector3 vector = Rotate(q, Up);
		Vector3 vector2 = new Vector3(vector3I.X, vector3I.Y, vector3I.Z);
		Vector3I vector3I2 = NearestAxis(vector - vector2 * Vector3.Dot(vector, vector2));
		if (vector3I2 == vector3I || vector3I2 == -vector3I)
		{
			vector3I2 = ((NearestAxis(Rotate(q, Right)) == vector3I) ? new Vector3I(0, 1, 0) : NearestAxis(Rotate(q, Up)));
		}
		return Quaternion.Normalize(Quaternion.CreateFromForwardUp(new Vector3(vector3I.X, vector3I.Y, vector3I.Z), new Vector3(vector3I2.X, vector3I2.Y, vector3I2.Z)));
	}

	public static Vector3I RotateI(Quaternion snapped, Vector3I v)
	{
		Vector3 vector = Rotate(snapped, new Vector3(v.X, v.Y, v.Z));
		return new Vector3I((int)MathF.Round(vector.X), (int)MathF.Round(vector.Y), (int)MathF.Round(vector.Z));
	}
}
