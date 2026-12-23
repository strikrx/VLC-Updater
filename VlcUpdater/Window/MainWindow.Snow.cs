using Microsoft.UI;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using Microsoft.UI.Xaml.Shapes;

namespace VlcUpdater;

/// <summary>The seasonal touch.</summary>
public sealed partial class MainWindow
{
    private static bool IsSnowSeason => DateTime.Now is { Month: 12, Day: >= 15 } or { Month: 1, Day: 1 };

    /// <summary>Light snow, December 15 to January 1. Never takes clicks; off when Windows animations are off.</summary>
    private void StartSnow()
    {
        if (!IsSnowSeason || !new Windows.UI.ViewManagement.UISettings().AnimationsEnabled) return;
        var sky = new Canvas { IsHitTestVisible = false };
        Grid.SetRowSpan(sky, 2);
        Root.Children.Add(sky);
        for (var i = 0; i < 36; i++)
        {
            var size = 2 + Random.Shared.NextDouble() * 3;
            var x = Random.Shared.NextDouble();
            var move = new TranslateTransform();
            var flake = new Ellipse
            {
                Width = size, Height = size, Opacity = 0.2 + Random.Shared.NextDouble() * 0.35,
                Fill = new SolidColorBrush(Colors.White), RenderTransform = move
            };
            Canvas.SetTop(flake, -10);
            sky.Children.Add(flake);
            sky.SizeChanged += (_, e) => Canvas.SetLeft(flake, x * e.NewSize.Width);
            var fall = new DoubleAnimation
            {
                From = 0, To = 1400, RepeatBehavior = RepeatBehavior.Forever,
                Duration = TimeSpan.FromSeconds(16 + Random.Shared.NextDouble() * 14),
                BeginTime = TimeSpan.FromSeconds(Random.Shared.NextDouble() * 18)
            };
            Storyboard.SetTarget(fall, move);
            Storyboard.SetTargetProperty(fall, "Y");
            var story = new Storyboard();
            story.Children.Add(fall);
            story.Begin();
        }
    }
}
