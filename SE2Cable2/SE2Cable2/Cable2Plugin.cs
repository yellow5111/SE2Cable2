using System;
using System.Threading;
using HarmonyLib;
using Keen.VRage.Core;
using Keen.VRage.Core.Plugins;
using Keen.VRage.Library.Utils;
using SE2Core;

namespace SE2Cable2;

public class Cable2Plugin : IPlugin, IDisposable
{
	private readonly Timer _timer;

	private bool _installed;

	private int _tickQueued;

	private volatile bool _disposed;

	public Cable2Plugin(PluginHost host)
	{
		Log.Init("Cable2");
		Log.Write("Plugin loaded.");
		_timer = new Timer((object? _) =>
		{
			Pump();
		}, null, TimeSpan.FromSeconds(2L), TimeSpan.FromSeconds(1L));
	}

	private void Pump()
	{
		try
		{
			if (!_disposed && ManualSingleton<VRageCore>.HasValue)
			{
				if (!_installed)
				{
					_installed = true;
					try
					{
						Feature.InstallAll(new Harmony("se2.Cable2".ToLowerInvariant()));
					}
					catch (Exception value)
					{
						Log.Write($"Install failed: {value}");
					}
				}
				if (Interlocked.CompareExchange(ref _tickQueued, 1, 0) == 0)
				{
					Singleton<VRageCore>.Instance.UpdateQueue.Enqueue(() =>
					{
						Interlocked.Exchange(ref _tickQueued, 0);
						if (_disposed)
						{
							return;
						}
						try
						{
							Sessions.Refresh();
						}
						catch (Exception ex2)
						{
							Log.Write("Session refresh failed: " + ex2.Message);
						}
						try
						{
							Hooks.Tick();
						}
						catch (Exception ex3)
						{
							Log.Write("Tick failed: " + ex3.Message);
						}
					});
				}
			}
		}
		catch (Exception ex)
		{
			Log.Write("Pump error: " + ex.Message);
		}
		Log.Flush();
	}

	public void Dispose()
	{
		_disposed = true;
		_timer.Dispose();
		Log.Close();
	}
}
