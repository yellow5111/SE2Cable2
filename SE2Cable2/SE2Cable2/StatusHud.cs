using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using SE2PluginHub.Shared;

namespace SE2Cable2;

internal static class StatusHud
{
	private static string? _lastText;

	private static TextBlock? _label;

	private static Border? _panel;

	public static void Update(Snapshot snap)
	{
		string text = null;
		Color color = Colors.White;
		if (Shared.ModeOn)
		{
			if (!Shared.Gate)
			{
				text = "C.A.B.L.E  -  needs empty hands";
			}
			else if (snap.Holding)
			{
				string value = snap.State switch
				{
					BeamState.Green => "FULL CONTROL", 
					BeamState.Orange => "STRAINING", 
					_ => "CANNOT LIFT", 
				};
				color = snap.State switch
				{
					BeamState.Green => Color.FromRgb(90, byte.MaxValue, 130), 
					BeamState.Orange => Color.FromRgb(byte.MaxValue, 165, 50), 
					_ => Color.FromRgb(byte.MaxValue, 70, 60), 
				};
				string value2 = (double.IsInfinity(snap.Mass) ? "static" : $"{snap.Mass:N0} kg");
				text = $"{value}   {value2} / {snap.Capacity:N0} kg lift   {snap.Distance:F1} m";
				if (snap.SnapQuality >= 1f)
				{
					text += "   -  FUSING";
				}
				else if (snap.SnapQuality > 0f)
				{
					text += "   -  aligned to bubble";
				}
				if (Tuning.Current.ShowHints)
				{
					text += "\nWheel distance  -  Ctrl + WASD/QE rotate  -  RMB bubble";
				}
			}
			else if (snap.Prying)
			{
				color = snap.State switch
				{
					BeamState.Green => Color.FromRgb(90, byte.MaxValue, 130), 
					BeamState.Orange => Color.FromRgb(byte.MaxValue, 165, 50), 
					_ => Color.FromRgb(byte.MaxValue, 70, 60), 
				};
				text = ((snap.State == BeamState.Red) ? $"CANNOT DETACH   {snap.Mass:N0} kg / {snap.Capacity:N0} kg lift" : $"PRYING  {snap.PryProgress * 100f:F0}%   {snap.Mass:N0} kg");
			}
			else
			{
				text = (Tuning.Current.ShowHints ? ("C.A.B.L.E\nHold LMB beam  -  Hold MMB detach block  -  RMB bubble (hold: precision, release: place)  -  " + HubKeys.Label("toggle", "Keyboard::Numpad3") + " off") : "C.A.B.L.E");
			}
			if (snap.Toast != null && (DateTime.UtcNow - snap.ToastAt).TotalSeconds < 2.5)
			{
				text = text + "\n" + snap.Toast;
			}
		}
		if (!(text == _lastText))
		{
			_lastText = text;
			Color c = color;
			Dispatcher.UIThread.Post(() =>
			{
				Apply(text, c);
			});
		}
	}

	private static void Apply(string? text, Color color)
	{
		try
		{
			if (EnsureAttached())
			{
				_panel.IsVisible = text != null;
				_label.Text = text ?? "";
				_label.Foreground = new SolidColorBrush(color);
			}
		}
		catch (Exception ex)
		{
			Diag.Once("hud-fail", "Status HUD failed: " + ex.Message);
		}
	}

	private static bool EnsureAttached()
	{
		if (_panel?.Parent != null)
		{
			return true;
		}
		Window top = (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.MainWindow;
		if (top == null)
		{
			return false;
		}
		OverlayLayer overlayLayer = OverlayLayer.GetOverlayLayer(top);
		if (overlayLayer == null)
		{
			return false;
		}
		_label = new TextBlock
		{
			FontSize = 18.0,
			TextAlignment = TextAlignment.Center,
			Foreground = Brushes.White
		};
		_panel = new Border
		{
			Child = _label,
			Background = new SolidColorBrush(Color.FromArgb(150, 0, 0, 0)),
			CornerRadius = new CornerRadius(4.0),
			Padding = new Thickness(14.0, 6.0),
			IsHitTestVisible = false,
			HorizontalAlignment = HorizontalAlignment.Center
		};
		overlayLayer.Children.Add(_panel);
		_panel.LayoutUpdated += (object? _, EventArgs _) =>
		{
			Place();
		};
		Place();
		return true;
		void Place()
		{
			double num = Math.Round(Math.Max(0.0, (top.Bounds.Width - _panel.Bounds.Width) / 2.0));
			double num2 = Math.Round(top.Bounds.Height * 0.72);
			if (Canvas.GetLeft(_panel) != num)
			{
				Canvas.SetLeft(_panel, num);
			}
			if (Canvas.GetTop(_panel) != num2)
			{
				Canvas.SetTop(_panel, num2);
			}
		}
	}
}
