using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Media;

namespace MixDesk.Controls;

/// <summary>
/// "Motorised" travel for a control's displayed position (0..1): jumps while the user drags,
/// glides with an ease-out when the value is changed from outside (layer switch, scene recall).
/// </summary>
internal sealed class Motion
{
    readonly UIElement owner;
    readonly double msPerFullTravel, minMs;
    double from, to, durMs;
    long start;
    bool hooked, initialised;

    public double Shown { get; private set; }

    public Motion(UIElement owner, double msPerFullTravel = 420, double minMs = 120)
    {
        this.owner = owner; this.msPerFullTravel = msPerFullTravel; this.minMs = minMs;
    }

    public void Jump(double pos)
    {
        Stop();
        Shown = pos; initialised = true;
    }

    public void MoveTo(double pos)
    {
        if (!initialised || !owner.IsVisible) { Jump(pos); return; }
        double dist = Math.Abs(pos - Shown);
        if (dist < 0.002) { Jump(pos); return; }
        from = Shown; to = pos;
        durMs = minMs + msPerFullTravel * Math.Sqrt(dist);
        start = Stopwatch.GetTimestamp();
        if (!hooked) { CompositionTarget.Rendering += Tick; hooked = true; }
    }

    void Tick(object? s, EventArgs e)
    {
        double t = (Stopwatch.GetTimestamp() - start) * 1000.0 / Stopwatch.Frequency / durMs;
        if (t >= 1) { Shown = to; Stop(); }
        else
        {
            // ease-in-out like a servo: quick start, soft landing
            double k = t < 0.5 ? 4 * t * t * t : 1 - Math.Pow(-2 * t + 2, 3) / 2;
            Shown = from + (to - from) * k;
        }
        owner.InvalidateVisual();
    }

    void Stop()
    {
        if (hooked) { CompositionTarget.Rendering -= Tick; hooked = false; }
    }
}
