using System;
using System.Windows;
using System.Windows.Media;

namespace MixDesk.Controls;

/// <summary>Segmented LED meter with peak hold. Stereo, mono, or gain-reduction (top-down, amber).</summary>
public sealed class LedMeter : FrameworkElement
{
    public static readonly DependencyProperty LevelLProperty = DependencyProperty.Register(nameof(LevelL), typeof(double), typeof(LedMeter), new FrameworkPropertyMetadata(-100.0, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty LevelRProperty = DependencyProperty.Register(nameof(LevelR), typeof(double), typeof(LedMeter), new FrameworkPropertyMetadata(-100.0, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty StereoProperty = DependencyProperty.Register(nameof(Stereo), typeof(bool), typeof(LedMeter), new FrameworkPropertyMetadata(true, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty GainReductionProperty = DependencyProperty.Register(nameof(GainReduction), typeof(bool), typeof(LedMeter), new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty ShowScaleProperty = DependencyProperty.Register(nameof(ShowScale), typeof(bool), typeof(LedMeter), new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));

    public double LevelL { get => (double)GetValue(LevelLProperty); set => SetValue(LevelLProperty, value); }
    public double LevelR { get => (double)GetValue(LevelRProperty); set => SetValue(LevelRProperty, value); }
    public bool Stereo { get => (bool)GetValue(StereoProperty); set => SetValue(StereoProperty, value); }
    public bool GainReduction { get => (bool)GetValue(GainReductionProperty); set => SetValue(GainReductionProperty, value); }
    public bool ShowScale { get => (bool)GetValue(ShowScaleProperty); set => SetValue(ShowScaleProperty, value); }

    const double MinDb = -60, MaxDb = 0, GrMax = 24;
    static readonly Color Green = Color.FromRgb(76, 195, 95), Yellow = Color.FromRgb(227, 195, 65), Red = Color.FromRgb(229, 72, 63), Amber = Color.FromRgb(232, 163, 58);
    static readonly Brush Bg = Gfx.Brush(255, 5, 6, 8);
    static readonly Pen BgEdge = Gfx.Pen(Gfx.Brush(255, 34, 36, 40), 1);
    static readonly Brush ScaleBrush = Gfx.Brush(255, 105, 115, 128);
    static readonly Brush[] OnBrushes = new Brush[4], OffBrushes = new Brush[4], GlowBrushes = new Brush[4], HotBrushes = new Brush[4], SpillBrushes = new Brush[4];

    static LedMeter()
    {
        var cols = new[] { Green, Yellow, Red, Amber };
        for (int i = 0; i < 4; i++)
        {
            OnBrushes[i] = Gfx.Brush(cols[i]);
            GlowBrushes[i] = Gfx.Brush(Gfx.WithAlpha(cols[i], 40));
            SpillBrushes[i] = Gfx.Brush(Gfx.WithAlpha(cols[i], 7));
            HotBrushes[i] = Gfx.Brush(Gfx.WithAlpha(Gfx.Mix(cols[i], Colors.White, 0.6), 150));
            OffBrushes[i] = Gfx.Brush(Gfx.Mix(Color.FromRgb(10, 12, 14), cols[i], 0.13));
        }
    }

    readonly double[] hold = { -100, -100 };
    readonly long[] holdT = new long[2];

    int ColorIndex(double db) => GainReduction ? 3 : db > -3 ? 2 : db > -15 ? 1 : 0;

    protected override Size MeasureOverride(Size s) => new(Math.Min(s.Width, Stereo ? 14 : 7), Math.Min(s.Height, 100));

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        if (h < 10) return;
        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        double scaleW = ShowScale ? 16 : 0;
        double mw = w - scaleW;
        dc.DrawRectangle(Bg, BgEdge, new Rect(0.5, 0.5, mw - 1, h - 1));
        int chans = Stereo ? 2 : 1;
        const double seg = 3, gap = 1.2;
        int n = Math.Max(4, (int)((h - 4) / (seg + gap)));
        double colW = (mw - 3 - (chans - 1) * 1.5) / chans;
        long now = Environment.TickCount64;
        for (int ch = 0; ch < chans; ch++)
        {
            double lvl = ch == 0 ? LevelL : LevelR;
            double frac = GainReduction ? Math.Clamp(lvl / GrMax, 0, 1) : Math.Clamp((lvl - MinDb) / (MaxDb - MinDb), 0, 1);
            int lit = (int)Math.Round(frac * n);
            if (!GainReduction)
            {
                if (lvl >= hold[ch]) { hold[ch] = lvl; holdT[ch] = now; }
                else if (now - holdT[ch] > 1500) hold[ch] = Math.Max(lvl, hold[ch] - 1.0);
            }
            int holdSeg = GainReduction ? -1 : (int)Math.Round(Math.Clamp((hold[ch] - MinDb) / (MaxDb - MinDb), 0, 1) * n) - 1;
            double x = 1.5 + ch * (colW + 1.5);
            for (int i = 0; i < n; i++)
            {
                double db = GainReduction ? (i + 0.5) / n * GrMax : MinDb + (i + 0.5) / n * (MaxDb - MinDb);
                int ci = ColorIndex(db);
                bool on = i < lit || i == holdSeg && holdSeg > 0;
                double y = GainReduction ? 2 + i * (seg + gap) : h - 2 - (i + 1) * (seg + gap) + gap;
                if (on)
                {
                    dc.DrawRectangle(SpillBrushes[ci], null, new Rect(x - 5, y - 2, colW + 10, seg + 4));
                    dc.DrawRectangle(GlowBrushes[ci], null, new Rect(x - 1, y - 1, colW + 2, seg + 2));
                    dc.DrawRectangle(OnBrushes[ci], null, new Rect(x, y, colW, seg));
                    dc.DrawRectangle(HotBrushes[ci], null, new Rect(x + colW * 0.2, y + 0.6, colW * 0.6, seg - 1.2));
                }
                else dc.DrawRectangle(OffBrushes[ci], null, new Rect(x, y, colW, seg));
            }
        }
        if (ShowScale)
        {
            foreach (var m in GainReduction ? new double[] { 3, 6, 12, 18 } : new double[] { 0, -6, -12, -24, -40 })
            {
                double frac = GainReduction ? m / GrMax : (m - MinDb) / (MaxDb - MinDb);
                double y = GainReduction ? 2 + frac * (h - 4) : h - 2 - frac * (h - 4);
                var t = Gfx.Text(m.ToString(), 8, ScaleBrush, Gfx.FaceCond, dpi);
                dc.DrawText(t, new Point(mw + 2, Math.Clamp(y - t.Height / 2, 0, h - t.Height)));
            }
        }
    }
}
