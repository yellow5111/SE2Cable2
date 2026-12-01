using System;
using System.IO;
using System.Text.Json;
using SE2Core;

namespace SE2Cable2;

internal sealed class Tuning
{
	private static DateTime _stamp;

	private static readonly JsonSerializerOptions Options = new JsonSerializerOptions
	{
		WriteIndented = true,
		ReadCommentHandling = JsonCommentHandling.Skip,
		AllowTrailingCommas = true
	};

	public float LiftKgPerPlayer { get; set; } = 25000f;

	public int AssistingPlayers { get; set; }

	public float GreenFraction { get; set; } = 0.5f;

	public float MinDistance { get; set; } = 2.5f;

	public float MaxDistance { get; set; } = 25f;

	public float GrabRange { get; set; } = 25f;

	public float ScrollStep { get; set; } = 0.75f;

	public float Clearance { get; set; } = 1f;

	public float Stiffness { get; set; } = 6f;

	public float MaxSpeed { get; set; } = 14f;

	public float Response { get; set; } = 10f;

	public float LoadLag { get; set; } = 0.6f;

	public float OrangeControl { get; set; } = 0.35f;

	public float OrangeWobble { get; set; } = 0.12f;

	public float AngularStiffness { get; set; } = 6f;

	public float MaxAngularSpeed { get; set; } = 4f;

	public float RotationSpeedDeg { get; set; } = 90f;

	public float GravityCompensation { get; set; } = 2f;

	public float ThrowMaxSpeed { get; set; } = 12f;

	public float BreakSlack { get; set; } = 4f;

	public float BreakGraceSeconds { get; set; } = 0.6f;

	public bool BreakOnLineOfSight { get; set; } = true;

	public float BubbleLifetime { get; set; } = 180f;

	public int MaxBubbles { get; set; } = 8;

	public float SnapRange { get; set; } = 0.9f;

	public float SnapAngleDeg { get; set; } = 15f;

	public float FuseDistance { get; set; } = 0.06f;

	public float FuseAngleDeg { get; set; } = 2.5f;

	public float FuseHoldSeconds { get; set; } = 0.2f;

	public bool RequireMountOnHeld { get; set; } = true;

	public int MaxFuseCells { get; set; } = 6000;

	public float DetachSeconds { get; set; } = 0.6f;

	public float DetachKick { get; set; } = 2f;

	public float BeamThickness { get; set; } = 5f;

	public float OutlineWidth { get; set; } = 3f;

	public float BubbleLineWidth { get; set; } = 3.5f;

	public float BubbleSize { get; set; } = 0.14f;

	public float BubbleBeacon { get; set; } = 2.5f;

	public bool ShowHints { get; set; } = true;

	public static Tuning Current { get; private set; } = new Tuning();

	private static string FilePath => Path.Combine(Path.GetDirectoryName(typeof(Tuning).Assembly.Location) ?? ".", "Cable.json");

	public static void Reload()
	{
		try
		{
			if (!File.Exists(FilePath))
			{
				File.WriteAllText(FilePath, JsonSerializer.Serialize(Current, Options));
				_stamp = File.GetLastWriteTimeUtc(FilePath);
				Log.Write("Wrote default tuning to " + FilePath);
				return;
			}
			DateTime lastWriteTimeUtc = File.GetLastWriteTimeUtc(FilePath);
			if (!(lastWriteTimeUtc == _stamp))
			{
				_stamp = lastWriteTimeUtc;
				Tuning tuning = JsonSerializer.Deserialize<Tuning>(File.ReadAllText(FilePath), Options) ?? new Tuning();
				tuning.Sanitise();
				Current = tuning;
				Log.Write($"Tuning loaded: lift {tuning.LiftKgPerPlayer} kg x {1 + tuning.AssistingPlayers} players, range {tuning.MinDistance}-{tuning.MaxDistance} m");
			}
		}
		catch (Exception ex)
		{
			Log.Write("Tuning file unreadable, keeping previous values: " + ex.Message);
		}
	}

	private void Sanitise()
	{
		LiftKgPerPlayer = Math.Max(1f, LiftKgPerPlayer);
		AssistingPlayers = Math.Clamp(AssistingPlayers, 0, 16);
		GreenFraction = Math.Clamp(GreenFraction, 0.05f, 1f);
		MinDistance = Math.Clamp(MinDistance, 0.5f, 50f);
		MaxDistance = Math.Clamp(MaxDistance, MinDistance + 0.5f, 200f);
		GrabRange = Math.Clamp(GrabRange, 1f, 200f);
		Stiffness = Math.Clamp(Stiffness, 0.1f, 60f);
		Response = Math.Clamp(Response, 0.1f, 120f);
		LoadLag = Math.Clamp(LoadLag, 0f, 0.95f);
		OrangeControl = Math.Clamp(OrangeControl, 0.01f, 1f);
		FuseHoldSeconds = Math.Clamp(FuseHoldSeconds, 0f, 5f);
		MaxBubbles = Math.Clamp(MaxBubbles, 1, 64);
		DetachSeconds = Math.Clamp(DetachSeconds, 0.05f, 10f);
		if (BeamThickness < 1f)
		{
			BeamThickness = 5f;
		}
		OutlineWidth = Math.Clamp(OutlineWidth, 0.5f, 30f);
		BubbleLineWidth = Math.Clamp(BubbleLineWidth, 0.5f, 30f);
		BubbleSize = Math.Clamp(BubbleSize, 0.03f, 1f);
	}
}
