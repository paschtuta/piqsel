using System.Diagnostics;
using Avalonia;
using Avalonia.Threading;

namespace Piqsel;

/// <summary>
/// Small imperative tween engine, standing in for WPF's BeginAnimation. Runs on the UI thread
/// only while something is animating, and a new tween on the same target+key replaces the old.
/// </summary>
public static class Anim
{
    public static double Linear(double t) => t;
    public static double EaseOut(double t) => 1 - Math.Pow(1 - t, 3);
    public static double EaseInOut(double t) => -(Math.Cos(Math.PI * t) - 1) / 2;
    public static Func<double, double> Back(double amplitude) => t =>
    {
        double u = t - 1;
        return 1 + u * u * ((amplitude + 1) * u + amplitude);
    };

    static readonly Dictionary<(object, string), Tween> Running = new();

    /// <summary>Animates from <paramref name="from"/> to <paramref name="to"/>, calling <paramref name="set"/> every frame.</summary>
    public static Tween To(object target, string key, double from, double to, double ms, Action<double> set,
        Func<double, double>? ease = null, double delayMs = 0, Action? done = null)
    {
        if (Running.TryGetValue((target, key), out var old)) old.Stop();
        ease ??= EaseOut;
        var tween = new Tween(ms, delayMs, t => set(from + (to - from) * ease(t)), () =>
        {
            Running.Remove((target, key));
            done?.Invoke();
        });
        Running[(target, key)] = tween;
        tween.Start();
        return tween;
    }

    public static void Stop(object target, string key)
    {
        if (Running.Remove((target, key), out var tween)) tween.Stop();
    }

    public static Tween Fade(Visual v, double to, double ms, double delayMs = 0, Action? done = null) =>
        To(v, "opacity", v.Opacity, to, ms, x => v.Opacity = x, EaseOut, delayMs, done);
}

public sealed class Tween
{
    readonly double _ms, _delay;
    readonly Action<double> _step;
    readonly Action _done;
    readonly Stopwatch _clock = new();
    DispatcherTimer? _timer;

    internal Tween(double ms, double delay, Action<double> step, Action done)
    {
        _ms = Math.Max(1, ms);
        _delay = delay;
        _step = step;
        _done = done;
    }

    internal void Start()
    {
        if (_delay <= 0) _step(0);
        _clock.Start();
        _timer = new DispatcherTimer(TimeSpan.FromMilliseconds(15), DispatcherPriority.Render, (_, _) => Tick());
        _timer.Start();
    }

    void Tick()
    {
        double elapsed = _clock.Elapsed.TotalMilliseconds - _delay;
        if (elapsed < 0) return;
        double t = Math.Min(1, elapsed / _ms);
        _step(t);
        if (t >= 1)
        {
            Stop();
            _done();
        }
    }

    public void Stop()
    {
        _timer?.Stop();
        _timer = null;
    }
}
