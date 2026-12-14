using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Windows.Foundation;

namespace Fwdtt.App;

// A lightweight, dependency-free sparkline. It draws real samples only and
// never animates on its own, so streaming counters stay cheap to render.
internal sealed class Sparkline : Grid
{
    private readonly Polygon area = new() { StrokeThickness = 0, IsHitTestVisible = false };
    private readonly Polyline line = new() { StrokeThickness = 2, StrokeLineJoin = PenLineJoin.Round, IsHitTestVisible = false };
    private readonly List<double> values = [];
    private Brush stroke = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 149, 101, 245));

    internal Sparkline()
    {
        Clip = new RectangleGeometry();
        Children.Add(area);
        Children.Add(line);
        SizeChanged += (_, _) => Redraw();
        Visibility = Visibility.Collapsed;
    }

    internal Brush Stroke
    {
        get => stroke;
        set
        {
            stroke = value;
            line.Stroke = value;
            area.Fill = Soft(value);
            Redraw();
        }
    }

    internal int Count => values.Count;

    internal void Add(double value, int capacity)
    {
        if (!double.IsFinite(value) || value < 0) return;
        values.Add(value);
        while (values.Count > capacity) values.RemoveAt(0);
        Visibility = values.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
        Redraw();
    }

    internal void Reset()
    {
        values.Clear();
        line.Points.Clear();
        area.Points.Clear();
        Visibility = Visibility.Collapsed;
    }

    private void Redraw()
    {
        double width = ActualWidth, height = ActualHeight;
        if (Clip is RectangleGeometry clip) clip.Rect = new Rect(0, 0, Math.Max(0, width), Math.Max(0, height));
        if (width <= 1 || height <= 1)
        {
            line.Points.Clear();
            area.Points.Clear();
            return;
        }
        if (values.Count < 2)
        {
            line.Points.Clear();
            area.Points.Clear();
            return;
        }
        double max = values.Max();
        if (max <= 0) max = 1;
        line.Points.Clear();
        area.Points.Clear();
        area.Points.Add(new Point(0, height));
        for (int i = 0; i < values.Count; i++)
        {
            double x = i * width / (values.Count - 1);
            double y = height - 3 - Math.Clamp(values[i] / max, 0, 1) * Math.Max(1, height - 6);
            line.Points.Add(new Point(x, y));
            area.Points.Add(new Point(x, y));
        }
        area.Points.Add(new Point(width, height));
    }

    private static Brush Soft(Brush brush)
    {
        if (brush is not SolidColorBrush solid) return new SolidColorBrush(Windows.UI.Color.FromArgb(28, 149, 101, 245));
        var c = solid.Color;
        return new SolidColorBrush(Windows.UI.Color.FromArgb(38, c.R, c.G, c.B));
    }
}
