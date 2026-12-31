using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Win11GamingOptimizer.Services;

public static class MotionHelper
{
    public static bool IsReducedMotion => !SystemParameters.ClientAreaAnimation;

    public static void AnimatePageEntrance(UIElement page)
    {
        if (page == null) return;

        var transform = EnsureTranslateTransform(page);
        if (IsReducedMotion)
        {
            transform.BeginAnimation(TranslateTransform.YProperty, null);
            transform.Y = 0;
            page.BeginAnimation(UIElement.OpacityProperty,
                new DoubleAnimation(0.85, 1.0, TimeSpan.FromMilliseconds(120))
                {
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
                });
            return;
        }

        page.BeginAnimation(UIElement.OpacityProperty,
            new DoubleAnimation(0.68, 1.0, TimeSpan.FromMilliseconds(140))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            });
        transform.BeginAnimation(TranslateTransform.YProperty,
            new DoubleAnimation(8.0, 0.0, TimeSpan.FromMilliseconds(140))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            });
    }

    public static void AnimateStaggeredDashboardEntrance(params UIElement[] chunks)
    {
        if (chunks.Length == 0) return;

        for (int i = 0; i < chunks.Length; i++)
        {
            var el = chunks[i];
            if (el == null) continue;

            var transform = EnsureTranslateTransform(el);
            if (IsReducedMotion)
            {
                transform.BeginAnimation(TranslateTransform.YProperty, null);
                transform.Y = 0;
                el.BeginAnimation(UIElement.OpacityProperty,
                    new DoubleAnimation(0.75, 1.0, TimeSpan.FromMilliseconds(140))
                    {
                        EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
                    });
                continue;
            }

            var delay = TimeSpan.FromMilliseconds(i * 100);
            var duration = TimeSpan.FromMilliseconds(300);
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };

            el.Opacity = 0;
            el.BeginAnimation(UIElement.OpacityProperty,
                new DoubleAnimation(0.0, 1.0, duration)
                {
                    BeginTime = delay,
                    EasingFunction = ease
                });

            transform.Y = 12.0;
            transform.BeginAnimation(TranslateTransform.YProperty,
                new DoubleAnimation(12.0, 0.0, duration)
                {
                    BeginTime = delay,
                    EasingFunction = ease
                });
        }
    }

    public static void AnimateDetailsDrawerOpen(UIElement drawer)
    {
        if (drawer == null) return;

        var transform = EnsureTranslateTransform(drawer);
        if (IsReducedMotion)
        {
            transform.BeginAnimation(TranslateTransform.YProperty, null);
            transform.Y = 0;
            drawer.BeginAnimation(UIElement.OpacityProperty,
                new DoubleAnimation(0.7, 1.0, TimeSpan.FromMilliseconds(120))
                {
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
                });
            return;
        }

        drawer.BeginAnimation(UIElement.OpacityProperty,
            new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(150))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            });
        transform.BeginAnimation(TranslateTransform.YProperty,
            new DoubleAnimation(-6.0, 0.0, TimeSpan.FromMilliseconds(150))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            });
    }

    private static TranslateTransform EnsureTranslateTransform(UIElement element)
    {
        if (element.RenderTransform is TranslateTransform tt && !tt.IsFrozen)
            return tt;

        var fresh = new TranslateTransform(0, 0);
        element.RenderTransform = fresh;
        return fresh;
    }
}

