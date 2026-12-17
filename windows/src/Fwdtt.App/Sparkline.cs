using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Windows.Foundation;
using Path = Microsoft.UI.Xaml.Shapes.Path;

namespace Fwdtt.App;

// A lightweight, dependency-free sparkline. It draws real samples only and
// never animates on its own, so streaming counters stay cheap to render.
// The line is smoothed (Catmull-Rom cubic beziers), backed by a soft glow and
// a vertical gradient area fill for the Premium Dark graph style.
internal sealed class Sparkline : Grid
{
    private readonly Path area = new() { StrokeThickness = 0, IsHitTestVisible = false };
    private readonly Path glow = new() { StrokeThickness = 8, Opacity = 0.16, StrokeLineJoin = PenLineJoin.Round, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, IsHitTestVisible = false };
    private readonly Path line = new() { StrokeThickness = 2.1, StrokeLineJoin = PenLineJoin.Round, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, IsHitTestVisible = false };
    private readonly List<double> values = [];
    private Brush stroke = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 149, 101, 245));

    internal Sparkline()
    {
        Clip = new RectangleGeometry();
        Children.Add(area);
        Children.Add(glow);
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
            glow.Stroke = value;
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
        line.Data = null;
        glow.Data = null;
        area.Data = null;
        Visibility = Visibility.Collapsed;
    }

    private void Redraw()
    {
        double width = ActualWidth, height = ActualHeight;
        if (Clip is RectangleGeometry clip) clip.Rect = new Rect(0, 0, Math.Max(0, width), Math.Max(0, height));
        if (width <= 1 || height <= 1 || values.Count < 2)
        {
            line.Data = null;
            glow.Data = null;
            area.Data = null;
            return;
        }
        double max = values.Max();
        if (max <= 0) max = 1;
        var points = new List<Point>(values.Count);
        for (int i = 0; i < values.Count; i++)
        {
            double x = i * width / (values.Count - 1);
            double y = height - 3 - Math.Clamp(values[i] / max, 0, 1) * Math.Max(1, height - 6);
            points.Add(new Point(x, y));
        }
        var lineFigure = new PathFigure { StartPoint = points[0], IsClosed = false, IsFilled = false };
        var areaFigure = new PathFigure { StartPoint = new Point(points[0].X, height), IsClosed = true, IsFilled = true };
        areaFigure.Segments.Add(new LineSegment { Point = points[0] });
        for (int i = 1; i < points.Count; i++)
        {
            Point p0 = points[Math.Max(0, i - 2)];
            Point p1 = points[i - 1];
            Point p2 = points[i];
            Point p3 = points[Math.Min(points.Count - 1, i + 1)];
            var p1Control = new Point(p1.X + (p2.X - p0.X) / 6.0, p1.Y + (p2.Y - p0.Y) / 6.0);
            var p2Control = new Point(p2.X - (p3.X - p1.X) / 6.0, p2.Y - (p3.Y - p1.Y) / 6.0);
            lineFigure.Segments.Add(new BezierSegment { Point1 = p1Control, Point2 = p2Control, Point3 = p2 });
            areaFigure.Segments.Add(new BezierSegment { Point1 = p1Control, Point2 = p2Control, Point3 = p2 });
        }
        areaFigure.Segments.Add(new LineSegment { Point = new Point(points[^1].X, height) });
        area.Data = new PathGeometry { Figures = { areaFigure } };

        // A WinUI Geometry instance cannot be attached to two Shapes at once,
        // so the line and its glow each get their own copy of the curve.
        PathGeometry CurveGeometry()
        {
            var figure = new PathFigure { StartPoint = points[0], IsClosed = false, IsFilled = false };
            for (int i = 1; i < points.Count; i++)
            {
                Point p0 = points[Math.Max(0, i - 2)];
                Point p1 = points[i - 1];
                Point p2 = points[i];
                Point p3 = points[Math.Min(points.Count - 1, i + 1)];
                figure.Segments.Add(new BezierSegment
                {
                    Point1 = new Point(p1.X + (p2.X - p0.X) / 6.0, p1.Y + (p2.Y - p0.Y) / 6.0),
                    Point2 = new Point(p2.X - (p3.X - p1.X) / 6.0, p2.Y - (p3.Y - p1.Y) / 6.0),
                    Point3 = p2
                });
            }
            return new PathGeometry { Figures = { figure } };
        }
        line.Data = CurveGeometry();
        glow.Data = CurveGeometry();
    }

    private static Brush Soft(Brush brush)
    {
        Windows.UI.Color color;
        if (brush is SolidColorBrush solid) color = solid.Color;
        else if (brush is LinearGradientBrush gradient && gradient.GradientStops.Count > 0) color = gradient.GradientStops[^1].Color;
        else color = Windows.UI.Color.FromArgb(255, 149, 101, 245);
        var fill = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
        fill.GradientStops.Add(new GradientStop { Color = Windows.UI.Color.FromArgb(128, color.R, color.G, color.B), Offset = 0 });
        fill.GradientStops.Add(new GradientStop { Color = Windows.UI.Color.FromArgb(48, color.R, color.G, color.B), Offset = 0.55 });
        fill.GradientStops.Add(new GradientStop { Color = Windows.UI.Color.FromArgb(0, color.R, color.G, color.B), Offset = 1 });
        return fill;
    }
}
