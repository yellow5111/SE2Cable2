using System;
using System.Reflection;
using Keen.Game2.Client.GameSystems.CameraSystems.Adapters;
using Keen.VRage.DCS.Components;
using SE2Core;

namespace SE2Cable2;

internal static class LocalCharacter
{
	private static FieldInfo? _characterField;

	public static Entity? Entity { get; private set; }

	internal static void Declare(Feature f)
	{
		f.Postfix(typeof(CharacterHUDComponent), "Keen.VRage.Core.Game.Systems.IInSceneListener.OnAddedToScene", typeof(LocalCharacter), "AddedPostfix", Type.EmptyTypes);
		f.Prefix(typeof(CharacterHUDComponent), "Keen.VRage.Core.Game.Systems.IInSceneListener.OnBeforeRemovedFromScene", typeof(LocalCharacter), "RemovedPrefix", Type.EmptyTypes);
		_characterField = f.NeedField(typeof(CharacterHUDComponent), "_character");
	}

	private static void AddedPostfix(CharacterHUDComponent __instance)
	{
		Entity = _characterField?.GetValue(__instance) as Entity;
		Log.Write("Local character acquired.");
	}

	private static void RemovedPrefix(CharacterHUDComponent __instance)
	{
		if (!(_characterField?.GetValue(__instance) is Entity entity) || entity == Entity)
		{
			Entity = null;
			Log.Write("Local character released.");
		}
	}
}
