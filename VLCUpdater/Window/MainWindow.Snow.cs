using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;

namespace VLCUpdater;

/// <summary>Seasonal snow in three depths: far flakes are small, faint and slow. Never takes clicks.</summary>
public sealed partial class MainWindow
{
    private Canvas? _sky;
    private readonly List<Flake> _flakes = [];
    private TimeSpan _lastFrame;

    private sealed class Flake
    {
        public required TranslateTransform Move;
        public double X, Y, Speed, Sway, Phase, Rate;
    }

    private void ApplySnow()
    {
        Settings.ShowSnow(Season.IsSnow && IsDark); // white snow: dark mode only
        var want = _state.Snow && IsDark && Season.IsSnow && new Windows.UI.ViewManagement.UISettings().AnimationsEnabled;
        if (want == (_sky is not null)) return;
        if (!want)
        {
            CompositionTarget.Rendering -= SnowFrame;
            Root.Children.Remove(_sky!);
            _sky = null;
            _flakes.Clear();
            return;
        }

        _sky = new Canvas { IsHitTestVisible = false };
        Grid.SetRowSpan(_sky, 2);
        Root.Children.Add(_sky);
        var rnd = Random.Shared;
        for (var i = 0; i < 70; i++)
        {
            var depth = i < 40 ? 0 : i < 60 ? 1 : 2;
            var size = (depth + 1) * 1.8 + rnd.NextDouble() * 2;
            var soft = new RadialGradientBrush();
            soft.GradientStops.Add(new GradientStop { Color = Colors.White, Offset = 0.35 });
            soft.GradientStops.Add(new GradientStop { Color = Windows.UI.Color.FromArgb(0, 255, 255, 255), Offset = 1 });
            var flake = new Flake
            {
                Move = new TranslateTransform(),
                X = rnd.NextDouble(), Y = rnd.NextDouble(),
                Speed = 14 + depth * 14 + rnd.NextDouble() * 10,
                Sway = 8 + depth * 7,
                Phase = rnd.NextDouble() * Math.Tau,
                Rate = 0.4 + rnd.NextDouble() * 0.6
            };
            _sky.Children.Add(new Ellipse
            {
                Width = size, Height = size, Fill = soft, Opacity = 0.25 + depth * 0.15, RenderTransform = flake.Move
            });
            _flakes.Add(flake);
        }
        CompositionTarget.Rendering += SnowFrame;
        Closed += (_, _) => CompositionTarget.Rendering -= SnowFrame;
    }

    private void SnowFrame(object? sender, object e)
    {
        if (_sky is null || e is not RenderingEventArgs frame) return;
        var dt = Math.Min((frame.RenderingTime - _lastFrame).TotalSeconds, 0.05);
        _lastFrame = frame.RenderingTime;
        double w = _sky.ActualWidth, h = _sky.ActualHeight;
        if (h <= 0) return;
        foreach (var f in _flakes)
        {
            f.Y += f.Speed * dt / h;
            f.Phase += f.Rate * dt;
            if (f.Y > 1) { f.Y = -0.02; f.X = Random.Shared.NextDouble(); }
            f.Move.X = f.X * w + Math.Sin(f.Phase) * f.Sway;
            f.Move.Y = f.Y * h;
        }
    }

    /// <summary>#recache#: the release asked for cached VLC installers to be fetched again.</summary>
    private void ClearCacheIfTagged()
    {
        if (!Version.TryParse(_state.ClearCacheAtVersion, out var at) || Services.Net.CurrentVersion < at) return;
        Services.InstallerCache.Clear();
        _state.ClearCacheAtVersion = null;
        Services.StateStore.Save(_state);
    }
}
