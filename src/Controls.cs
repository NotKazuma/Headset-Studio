using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
namespace HeadsetStudio;

/// A Slider that draws itself. It stays a Slider so the keyboard, screen readers and ValueChanged work as usual.
public abstract class DrawnSlider : Slider
{
    protected DrawnSlider() { Template = null; TickFrequency = 1; IsSnapToTickEnabled = true; SmallChange = 1; LargeChange = 5; SetResourceReference(FocusVisualStyleProperty, "FocusRing"); Cursor = Cursors.SizeNS; }

    protected Brush Res(string key) => (Brush)FindResource(key);
    protected void Set(double v) => Value = Math.Clamp(Math.Round(v), Minimum, Maximum);
    protected abstract void Drag(Point p, bool start);

    protected override void OnValueChanged(double a, double b) { base.OnValueChanged(a, b); InvalidateVisual(); }
    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e) { Focus(); CaptureMouse(); Drag(e.GetPosition(this), true); e.Handled = true; }
    protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); if (IsMouseCaptured) Drag(e.GetPosition(this), false); }
    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) { ReleaseMouseCapture(); e.Handled = true; }
    protected override void OnMouseWheel(MouseWheelEventArgs e) { Set(Value + Math.Sign(e.Delta) * Math.Max(1, (Maximum - Minimum) / 50)); e.Handled = true; }
}

/// Volume knob with a ring of lamps. Drag up or down, or scroll. With a negative minimum the lamps start in the middle,
/// and a double-click goes back there.
public class Dial : DrawnSlider
{
    double fromY, fromValue;
    protected override void OnMouseLeftButtonDown(System.Windows.Input.MouseButtonEventArgs e) { if (e.ClickCount == 2 && Minimum < 0) { Value = 0; e.Handled = true; } else base.OnMouseLeftButtonDown(e); }
    protected override void Drag(Point p, bool start)
    {
        if (start) { fromY = p.Y; fromValue = Value; } // grabbing the knob never makes the volume jump
        else Set(fromValue + (fromY - p.Y) * (Maximum - Minimum) / 220);
    }

    protected override void OnRender(DrawingContext dc)
    {
        double size = Math.Min(ActualWidth, ActualHeight), r = size / 2, at = (Value - Minimum) / (Maximum - Minimum);
        var c = new Point(ActualWidth / 2, ActualHeight / 2);
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));
        Point On(double turn, double radius) { double a = (-135 + 270 * turn) * Math.PI / 180; return new(c.X + radius * Math.Sin(a), c.Y - radius * Math.Cos(a)); }
        Pen lit = new(Res("Glow"), 3), dark = new(Res("Groove"), 3);
        bool Lit(int i) => Minimum < 0 ? i >= Math.Min(20, at * 40) - 0.01 && i <= Math.Max(20, at * 40) + 0.01 : at > 0 && i <= at * 40 + 0.01;
        for (int i = 0; i <= 40; i++) dc.DrawLine(Lit(i) ? lit : dark, On(i / 40.0, r - 10), On(i / 40.0, r - 2));
        dc.DrawEllipse(Res("Shadow"), null, new(c.X, c.Y + 5), r - 20, r - 20);
        dc.DrawEllipse(Res("KnobSide"), new(Res("Shadow"), 1.5), c, r - 20, r - 20);
        dc.DrawEllipse(Res("KnobTop"), null, c, r - 31, r - 31);
        dc.DrawLine(new(Res("Ivory"), 4) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, On(at, r - 52), On(at, r - 37));
    }
}

/// One EQ band, drawn like the glowing display on a hi-fi equalizer: bars grow up or down from 0 dB.
public class Band : DrawnSlider
{
    protected override void Drag(Point p, bool start) => Set(Maximum + 0.5 - p.Y / ActualHeight * (Maximum - Minimum + 1));

    protected override void OnRender(DrawingContext dc)
    {
        int rows = (int)(Maximum - Minimum) + 1, v = (int)Math.Round(Value);
        double step = ActualHeight / rows, w = Math.Min(ActualWidth - 8, 34), x = (ActualWidth - w) / 2;
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));
        for (int i = 0; i < rows; i++)
        {
            int db = (int)Maximum - i;
            bool on = db == 0 || (v > 0 ? db > 0 && db <= v : db < 0 && db >= v);
            dc.DrawRectangle(Res(db == v ? "GlowHot" : on ? "Glow" : "GlowOff"), null, new Rect(x, i * step + 1, w, Math.Max(1, step - 2.5)));
        }
    }
}
