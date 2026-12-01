using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using Keen.Game2.Client.WorldObjects.Character;
using Keen.Game2.Simulation.WorldObjects.Characters;
using Keen.Game2.Simulation.WorldObjects.Movement;
using Keen.VRage.Core;
using Keen.VRage.Core.Input;
using Keen.VRage.Core.Platform;
using Keen.VRage.DCS.Components;
using Keen.VRage.Input;
using Keen.VRage.Input.EngineComponents;
using Keen.VRage.Library.Mathematics;
using Keen.VRage.Library.Utils;
using SE2Core;
using SE2PluginHub.Shared;

namespace SE2Cable2;

internal static class InputCapture
{
	private const float RmbHoldSeconds = 0.25f;

	private static readonly DigitalInput ToggleKey = HubKeys.Get("toggle", "Keyboard::Numpad3");

	private static readonly HashSet<Guid> MouseActions = new HashSet<Guid>
	{
		new Guid("7dff0428-9066-423e-abb6-0561ffe02ce1"),
		new Guid("f1789abd-986b-464a-9c2a-7ebd13c53c25"),
		new Guid("ba689cc1-83f3-4473-aef6-882607dd3467"),
		new Guid("d7e89256-139e-4394-ba9f-094829416245")
	};

	private static readonly HashSet<Guid> CtrlActions = new HashSet<Guid>();

	private static bool _subscribed;

	private static bool _toggleWas;

	private static bool _modeWas;

	private static bool _rmbWas;

	private static DateTime _rmbDownAt;

	private static bool _rmbLongFired;

	private static IPlatformWindow? _window;

	private static bool Rotating
	{
		get
		{
			if (Shared.Gate && Shared.CtrlHeld)
			{
				return Shared.Snapshot.Holding;
			}
			return false;
		}
	}

	public static void Init()
	{
		LoadBindings();
	}

	internal static void DeclareSwallow(Feature f)
	{
		f.Prefix(typeof(InputContext), "Dispatch", typeof(InputCapture), "DispatchPrefix");
	}

	internal static void DeclareHoldStill(Feature f)
	{
		f.Prefix(typeof(CharacterMovementControlComponent), "RequestMovementChange", typeof(InputCapture), "MovementPrefix");
	}

	private static void LoadBindings()
	{
		try
		{
			_003C_003Ey__InlineArray8<string> buffer = default;
			buffer[0] = AppContext.BaseDirectory;
			buffer[1] = "..";
			buffer[2] = "GameData";
			buffer[3] = "Vanilla";
			buffer[4] = "Content";
			buffer[5] = "MainMenuData";
			buffer[6] = "Input";
			buffer[7] = "ActionControlMapping.def";
			using JsonDocument jsonDocument = JsonDocument.Parse(File.ReadAllText(Path.GetFullPath(Path.Combine(buffer))));
			foreach (JsonProperty item in jsonDocument.RootElement.GetProperty("$Value").GetProperty("ControlsPerAction").EnumerateObject())
			{
				string rawText = item.Value.GetRawText();
				if (Guid.TryParse(item.Name, out var result))
				{
					if (rawText.Contains("Mouse::Left") || rawText.Contains("Mouse::Right") || rawText.Contains("Mouse::Middle") || rawText.Contains("Mouse::VerticalWheel"))
					{
						MouseActions.Add(result);
					}
					if (rawText.Contains("Keyboard::Control"))
					{
						CtrlActions.Add(result);
					}
				}
			}
			Log.Write($"Input: {MouseActions.Count} mouse actions, {CtrlActions.Count} Ctrl actions will be swallowed while active.");
		}
		catch (Exception ex)
		{
			Log.Write("Could not read ActionControlMapping.def (" + ex.Message + "); using built-in tool action list.");
		}
	}

	public static void EnsureSubscribed()
	{
		if (_subscribed)
		{
			return;
		}
		Entity engine = Singleton<VRageCore>.Instance.Engine;
		InputEngineComponent inputEngineComponent = engine?.TryGet<InputEngineComponent>();
		if (inputEngineComponent != null)
		{
			inputEngineComponent.DeviceManager.OnBeforeProcessInput += OnInput;
			try
			{
				_window = engine.Single<IPlatformWindows>().Window;
			}
			catch (Exception ex)
			{
				Log.Write("No platform window (" + ex.Message + "); focus check disabled.");
			}
			_subscribed = true;
			Log.Write("Input polling attached.");
		}
	}

	private static void OnInput(InputDeviceManager dm)
	{
		try
		{
			IInputDevice kb = dm.Keyboard;
			IInputDevice mouse = dm.Mouse;
			if (kb == null || mouse == null)
			{
				return;
			}
			bool flag = _window == null || (_window.IsActive && !_window.ShowCursor);
			Entity entity = LocalCharacter.Entity;
			bool digitalState = kb.GetDigitalState(ToggleKey);
			if (((digitalState && !_toggleWas) & flag) && entity != null)
			{
				Shared.ModeOn = !Shared.ModeOn;
				Log.Write("Mode " + (Shared.ModeOn ? "ON" : "OFF"));
			}
			_toggleWas = digitalState;
			Feature beam = Hooks.Beam;
			if (beam == null || !beam.On)
			{
				Shared.ModeOn = false;
			}
			if (Shared.ModeOn && digitalState && !_modeWas)
			{
				SE2PrototypePack.ModeLock.Take("cable");
			}
			if (Shared.ModeOn && SE2PrototypePack.ModeLock.HeldByOther("cable"))
			{
				Shared.ModeOn = false;
				Log.Write("Mode OFF (another pack tool took the mouse)");
			}
			if (!Shared.ModeOn)
			{
				SE2PrototypePack.ModeLock.Release("cable");
			}
			_modeWas = Shared.ModeOn;
			bool flag2 = entity?.TryGet<ToolsComponent>()?.CurrentTool == null;
			bool num = (Shared.Gate = ((Shared.ModeOn & flag) && entity != null) & flag2);
			bool digitalState2 = mouse.GetDigitalState(MouseInputs.Left);
			bool digitalState3 = mouse.GetDigitalState(MouseInputs.Right);
			bool digitalState4 = kb.GetDigitalState(KeyboardInputs.Control);
			float analogState = mouse.GetAnalogState(MouseInputs.VerticalWheel);
			if (!num)
			{
				Shared.BeamHeld = false;
				Shared.DetachHeld = false;
				Shared.Precision = false;
				Shared.CtrlHeld = false;
				Shared.RotInput = Vector3.Zero;
				_rmbWas = digitalState3;
				return;
			}
			Shared.BeamHeld = digitalState2;
			Shared.DetachHeld = mouse.GetDigitalState(MouseInputs.Middle);
			Shared.CtrlHeld = digitalState4;
			if (analogState != 0f)
			{
				Shared.AddWheel(analogState);
			}
			DateTime utcNow = DateTime.UtcNow;
			if (digitalState3 && !_rmbWas)
			{
				_rmbDownAt = utcNow;
				_rmbLongFired = false;
			}
			if (digitalState3 && !_rmbLongFired && (utcNow - _rmbDownAt).TotalSeconds >= 0.25)
			{
				_rmbLongFired = true;
			}
			if (!digitalState3 && _rmbWas)
			{
				Shared.AddBubbleTap();
			}
			Shared.Precision = digitalState3 && _rmbLongFired;
			_rmbWas = digitalState3;
			if (digitalState4)
			{
				Shared.RotInput = new Vector3(K(KeyboardInputs.W) - K(KeyboardInputs.S), K(KeyboardInputs.A) - K(KeyboardInputs.D), K(KeyboardInputs.Q) - K(KeyboardInputs.E));
			}
			else
			{
				Shared.RotInput = Vector3.Zero;
			}
			float K(DigitalInput k)
			{
				if (!kb.GetDigitalState(k))
				{
					return 0f;
				}
				return 1f;
			}
		}
		catch (Exception value)
		{
			Diag.Once("input-fail", $"Input poll failed: {value}");
		}
	}

	private static bool DispatchPrefix(InputActionDefinition action, ControlActivation activation)
	{
		if (!Shared.Gate || activation == ControlActivation.End || activation == ControlActivation.Cancel)
		{
			return true;
		}
		try
		{
			Guid guid = action.Guid;
			if (MouseActions.Contains(guid))
			{
				return false;
			}
			if (Rotating && CtrlActions.Contains(guid))
			{
				return false;
			}
		}
		catch
		{
		}
		return true;
	}

	private static void MovementPrefix(ref MovementInputs __0)
	{
		if (Rotating)
		{
			__0 = default;
		}
	}
}
