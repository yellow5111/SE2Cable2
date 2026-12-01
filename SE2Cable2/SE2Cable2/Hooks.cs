using System;
using System.Reflection;
using Keen.Game2.Simulation.WorldObjects.CubeGrids;
using Keen.VRage.Core.Game.Systems;
using Keen.VRage.DCS.Scenes;
using SE2Core;

namespace SE2Cable2;

[FeatureDeclarations]
internal static class Hooks
{
	public static Feature Character;

	public static Feature Beam;

	public static Feature Fusion;

	public static Feature Swallow;

	public static Feature HoldStill;

	private static Session? _lastServer;

	public static void Declare()
	{
		InputCapture.Init();
		Character = Feature.Define("Local character", LocalCharacter.Declare);
		Beam = Feature.Define("C.A.B.L.E beam", DeclareBeam, Character);
		Fusion = Feature.Define("Bubble fusion", SE2Cable2.Fusion.Declare, Beam);
		Swallow = Feature.Define("Beam takes the mouse", InputCapture.DeclareSwallow, Beam);
		HoldStill = Feature.Define("Ctrl-rotate holds still", InputCapture.DeclareHoldStill, Beam);
	}

	private static void DeclareBeam(Feature f)
	{
		f.Prefix(typeof(Scene), "Tick", typeof(Hooks), "TickPrefix", new Type[1] { typeof(bool) });
		BeamRender.Declare(f);
		Detach.CloneOnSplit = Bind.Method(typeof(CubeGridSplitterComponent), "CloneComponentsOnGridSplit", null, null, out string _) as MethodInfo;
	}

	public static void Tick()
	{
		Beam.Run(() =>
		{
			Session server = Sessions.Server;
			if (server != _lastServer)
			{
				_lastServer = server;
				CableServer.Reset();
				BeamRender.Reset();
				GridPairing.Reset();
				Shared.ModeOn = false;
			}
			Tuning.Reload();
			InputCapture.EnsureSubscribed();
		});
	}

	private static void TickPrefix(Scene __instance)
	{
		Session server = Sessions.Server;
		if (server != null && __instance == server.Scene)
		{
			Diag.Once("server-tick", "Server tick hook live.");
			CableServer.Tick(server);
		}
	}
}
