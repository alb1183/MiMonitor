using System.Windows;
using System.Windows.Media;

namespace MiMonitor;

/// <summary>The recent history of one sensor as a thin line with a soft fill under it.</summary>
sealed class Sparkline : FrameworkElement
{
    public static readonly DependencyProperty SensorProperty = DependencyProperty.Register(
        nameof(Sensor), typeof(SensorView), typeof(Sparkline),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender, OnSensorChanged));

    public static readonly DependencyProperty LineOpacityProperty = DependencyProperty.Register(
        nameof(LineOpacity), typeof(double), typeof(Sparkline),
        new FrameworkPropertyMetadata(1.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public SensorView? Sensor { get => (SensorView?)GetValue(SensorProperty); set => SetValue(SensorProperty, value); }
    public double LineOpacity { get => (double)GetValue(LineOpacityProperty); set => SetValue(LineOpacityProperty, value); }

    /// <summary>Optional fixed range (0–100 for load); otherwise the line uses the history's own range.</summary>
    public double? Floor { get; set; }
    public double? Ceiling { get; set; }
    /// <summary>The smallest range drawn, so 46→47 °C does not look like a spike. Default: 10 % of the value.</summary>
    public double? MinSpan { get; set; }

    /// <summary>A sparkline scaled for this sensor's type.</summary>
    public static Sparkline For(SensorView s)
    {
        var line = new Sparkline { Sensor = s };
        switch (s.Type)
        {
            case LibreHardwareMonitor.Hardware.SensorType.Load or LibreHardwareMonitor.Hardware.SensorType.Control
                or LibreHardwareMonitor.Hardware.SensorType.Level or LibreHardwareMonitor.Hardware.SensorType.Humidity:
                line.Floor = 0; line.Ceiling = 100; break;
            case LibreHardwareMonitor.Hardware.SensorType.Temperature: line.MinSpan = 10; break;
            case LibreHardwareMonitor.Hardware.SensorType.Fan: line.MinSpan = 300; break;
            case LibreHardwareMonitor.Hardware.SensorType.Voltage: line.MinSpan = 0.1; break;
        }
        return line;
    }

    public Sparkline()
    {
        IsHitTestVisible = false;
        SnapsToDevicePixels = true;
        Loaded += (_, _) => Attach(Sensor);
        Unloaded += (_, _) => Detach(Sensor);
    }

    static void OnSensorChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var line = (Sparkline)d;
        line.Detach(e.OldValue as SensorView);
        if (line.IsLoaded) line.Attach(e.NewValue as SensorView);
    }

    void Attach(SensorView? s) { if (s != null) { s.Updated -= InvalidateVisual; s.Updated += InvalidateVisual; } }
    void Detach(SensorView? s) { if (s != null) s.Updated -= InvalidateVisual; }

    protected override void OnRender(DrawingContext dc)
    {
        var s = Sensor;
        double w = ActualWidth, h = ActualHeight;
        if (s == null || s.HistoryCount < 2 || w < 4 || h < 4) return;

        int n = s.HistoryCount;
        double lo = double.MaxValue, hi = double.MinValue;
        for (int i = 0; i < n; i++) { double v = s.HistoryAt(i); lo = Math.Min(lo, v); hi = Math.Max(hi, v); }
        double minSpan = MinSpan ?? Math.Max(Math.Abs(hi), Math.Abs(lo)) * 0.1;
        if (hi - lo < minSpan)
        {
            double mid = (hi + lo) / 2;
            lo = mid - minSpan / 2;
            hi = mid + minSpan / 2;
        }
        if (Floor is double f) lo = Math.Min(lo, f);
        if (Ceiling is double c) hi = Math.Max(hi, c);
        if (hi - lo < 1e-6) { hi += 1; lo -= 1; }
        // a little head room so a flat line does not hug the top
        double span = hi - lo;
        lo -= span * 0.08; hi += span * 0.12;

        // a full history spans the width; a short one grows in from the right, at least 30 samples wide
        double step = w / (Math.Max(n, 30) - 1);
        double x0 = w - step * (n - 1);
        Point P(int i) => new(x0 + i * step, h - (s.HistoryAt(i) - lo) / (hi - lo) * h);

        var line = new StreamGeometry();
        using (var g = line.Open())
        {
            g.BeginFigure(P(0), false, false);
            for (int i = 1; i < n; i++) g.LineTo(P(i), true, true);
        }
        line.Freeze();

        var fill = new StreamGeometry();
        using (var g = fill.Open())
        {
            g.BeginFigure(new Point(x0, h), true, true);
            for (int i = 0; i < n; i++) g.LineTo(P(i), false, true);
            g.LineTo(new Point(w, h), false, false);
        }
        fill.Freeze();

        var c0 = s.Color;
        var gradient = new LinearGradientBrush(
            Color.FromArgb((byte)(70 * LineOpacity), c0.R, c0.G, c0.B),
            Color.FromArgb(0, c0.R, c0.G, c0.B), 90);
        gradient.Freeze();
        var pen = new Pen(new SolidColorBrush(Color.FromArgb((byte)(255 * LineOpacity), c0.R, c0.G, c0.B)), 1.5)
        {
            LineJoin = PenLineJoin.Round,
        };
        pen.Freeze();

        dc.PushClip(new RectangleGeometry(new Rect(0, 0, w, h)));
        dc.DrawGeometry(gradient, null, fill);
        dc.DrawGeometry(null, pen, line);
        dc.Pop();
    }
}
