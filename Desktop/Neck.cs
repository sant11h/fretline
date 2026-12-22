using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using Fretline.Music;

namespace Fretline;

public static class Paint
{
    static readonly Dictionary<string, SolidColorBrush> Cache = [];
    public static SolidColorBrush Color(string hex)
    {
        if (Cache.TryGetValue(hex, out var brush)) return brush;
        brush = new((Color)ColorConverter.ConvertFromString(hex));
        brush.Freeze();
        return Cache[hex] = brush;
    }
}

public sealed class Neck : FrameworkElement
{
    Instrument instrument = Instrument.Library[0];
    Position? target, hover;
    int first;
    int? focusString;
    bool labels;
    string spelling = "";
    NoteNames names;
    IReadOnlyDictionary<Position, string> shape = new Dictionary<Position, string>();
    const int Span = 12;
    const double Nut = 56;
    double Step => (ActualWidth - Nut - 7) / Span;
    double Spacing => (ActualHeight - 29) / instrument.Open.Length;
    double X(int fret) => fret == 0 ? Nut / 2 - 2 : Nut + Step * (fret - first - .5);
    double Y(int s) => (instrument.Open.Length - s - .5) * Spacing;
    public event Action<Position>? Audition;
    public event Action<Position?>? Inspect;
    public void Set(Instrument model, Position? place, bool all, int focus, string name, IReadOnlyDictionary<Position, string> pattern, NoteNames noteNames, int? singleString)
    {
        instrument = model;
        focusString = singleString;
        if (!IsHitTestVisible) Hover(null);
        spelling = name;
        names = noteNames;
        shape = pattern;
        target = place;
        first = focus > Span ? instrument.Frets - Span : 0;
        labels = all;
        Height = 29 + Math.Max(168, model.Open.Length * 37);
        InvalidateVisual();
    }

    Position? Hit(Point pt)
    {
        if (pt.Y < 0 || pt.Y >= ActualHeight - 29 || pt.X >= Nut + Step * Span) return null;
        return new(instrument.Open.Length - 1 - (int)(pt.Y / Spacing),
            pt.X < Nut ? 0 : 1 + first + (int)((pt.X - Nut) / Step));
    }
    protected override void OnMouseMove(MouseEventArgs e) => Hover(Hit(e.GetPosition(this)));
    protected override void OnMouseLeave(MouseEventArgs e) => Hover(null);
    void Hover(Position? p)
    {
        if (hover == p) return;
        hover = p;
        Cursor = p is null ? Cursors.Arrow : Cursors.Hand;
        Inspect?.Invoke(p);
        InvalidateVisual();
    }
    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        if (Hit(e.GetPosition(this)) is Position p) Audition?.Invoke(p);
    }

    static Brush Metal(bool vertical)
    {
        var brush = new LinearGradientBrush { EndPoint = vertical ? new(1, 0) : new(0, 1) };
        brush.GradientStops.Add(new(Paint.Color("#676C72").Color, 0));
        brush.GradientStops.Add(new(Paint.Color("#FFF7DE").Color, .32));
        brush.GradientStops.Add(new(Paint.Color("#B5B5B1").Color, .65));
        brush.GradientStops.Add(new(Paint.Color("#6E6C6D").Color, 1));
        brush.Freeze();
        return brush;
    }

    protected override void OnRender(DrawingContext dc)
    {
        if (Step <= 0) return;
        double h = ActualHeight - 29, w = Span * Step;
        var scale = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        void Text(string str, double x, double y, string color, double size = 13, bool bold = false)
        {
            var type = new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal,
                bold ? FontWeights.Bold : FontWeights.SemiBold, FontStretches.Normal);
            var text = new FormattedText(str, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                type, size, Paint.Color(color), scale);
            dc.DrawText(text, new(x - text.Width / 2, y - text.Height / 2));
        }

        // A fixed grain pattern keeps the neck still during pointer movement.
        var wood = new LinearGradientBrush(Paint.Color("#533B34").Color, Paint.Color("#322324").Color, 90);
        dc.DrawRectangle(wood, null, new(Nut, 0, w, h));
        var grain = new Random(17);
        for (int i = 0; i < 310; i++)
        {
            double y = grain.NextDouble() * (h - 4) + 2;
            double x = Nut + grain.NextDouble() * w;
            var pen = new Pen(Paint.Color(i % 2 == 0 ? "#20160E10" : "#12FFC791"), grain.NextDouble() * 1.6 + .3);
            dc.DrawLine(pen, new(x, y), new(Math.Min(Nut + w, x + grain.NextDouble() * w * .85), y + grain.NextDouble() * 4 - 2));
        }
        var fret = Metal(true);
        Text("0", X(0), h + 15, "#ACBBCC");
        dc.DrawRectangle(Paint.Color(first == 0 ? "#F0DEC5" : "#948F89"), null, new(Nut - 4, 0, 6, h));
        for (int f = first + 1; f <= first + Span; f++)
        {
            double x = X(f);
            dc.DrawRectangle(Paint.Color("#50100000"), null, new(x + Step / 2 - 3, 0, 6, h));
            dc.DrawRectangle(fret, null, new(x + Step / 2 - 1.7, 0, 3.4, h));
            if (f % 12 is 3 or 5 or 7 or 9 or 0)
            {
                double offset = instrument.Open.Length % 2 == 0 ? 0 : Spacing / 2;
                if (f % 12 == 0)
                {
                    dc.DrawEllipse(Paint.Color("#DCCFB9"), null, new(x, Spacing), 5, 5);
                    dc.DrawEllipse(Paint.Color("#DCCFB9"), null, new(x, h - Spacing), 5, 5);
                }
                else dc.DrawEllipse(Paint.Color("#DCCFB9"), null, new(x, h / 2 + offset), 5, 5);
            }
            Text(f.ToString(), x, h + 15, target?.Fret == f ? "#FFAC82" : "#C0CBDA");
        }
        var metal = Metal(false);
        for (int s = 0; s < instrument.Open.Length; s++)
        {
            if (focusString != null && focusString != s) dc.PushOpacity(.45);
            double y = Y(s), thick = 5.5 - 3.4 * s / (instrument.Open.Length - 1);
            if (focusString == s)
                dc.DrawRoundedRectangle(Paint.Color("#39F99151"), null, new(4, y - 17, Nut + w - 4, 34), 15, 15);
            dc.DrawRectangle(Paint.Color("#70000000"), null, new(Nut, y + 2 - thick / 2, w, thick + 1));
            dc.DrawRectangle(metal, null, new(Nut, y - thick / 2, w, thick));
            var wound = new Pen(Paint.Color("#550E1324"), thick * .68) { DashStyle = new DashStyle([.25, .45], 0) };
            dc.DrawLine(wound, new(Nut, y), new(Nut + w, y));
            foreach (int f in Enumerable.Range(first + 1, Span).Prepend(0))
            {
                var p = new Position(s, f);
                bool active = target == p, over = hover == p;
                bool inPattern = shape.TryGetValue(p, out string? chordTone);
                if (!active && !over && !inPattern && !labels && f != 0) continue;
                double x = X(f);
                if (active) dc.DrawEllipse(Paint.Color("#52FF764B"), null, new(x, y), 20, 20);
                double r = active ? 16 : names.FixedDo ? 15 : 13;
                var fill = Paint.Color(active ? "#FF8558" : over ? "#FFE3C5" : inPattern ? "#176B5D" : "#202B3B");
                var border = new Pen(Paint.Color(active ? "#FFE8D7" : inPattern ? "#80DBBF" : "#758396"), active ? 1.7 : .9);
                dc.DrawEllipse(fill, border, new(x, y), r, r);
                string label = active ? spelling : chordTone ?? names.Pitch(instrument.Pitch(p), false);
                Text(label, x, y - .5, active || over ? "#171F2D" : "#F0F3F6", label.Length >= 4 ? 10 : active && label.Length < 3 ? 15 : 12, true);
            }
            if (focusString != null && focusString != s) dc.Pop();
        }
    }
}
