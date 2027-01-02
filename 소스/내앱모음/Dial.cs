using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace StudyTimer
{
    static class Look
    {
        public static readonly Color InkC = Color.FromRgb(0x17, 0x30, 0x2A);
        public static readonly Brush Ink = B(0x17, 0x30, 0x2A), Soft = B(0x5F, 0x76, 0x6D), Faint = B(0x9D, 0xB0, 0xA7),
            Line = B(0xDC, 0xE6, 0xE0), Track = B(0xE6, 0xEF, 0xEA), Focus = B(0x1E, 0x9A, 0x6A), Pale = B(0xCF, 0xE9, 0xDC), Mid = B(0x8F, 0xCD, 0xB2),
            Stop = B(0xE8, 0x5E, 0x34), Mint = B(0x6F, 0xE0, 0xAE), MintTrack = B(0x2C, 0x4C, 0x43);
        public static FontFamily Font = new FontFamily("Malgun Gothic");

        static Brush B(byte r, byte g, byte b)
        {
            var x = new SolidColorBrush(Color.FromRgb(r, g, b));
            x.Freeze();
            return x;
        }

        public static Pen Line2(Brush b, double w)
        {
            var p = new Pen(b, w) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            p.Freeze();
            return p;
        }

        public static FormattedText Text(Visual v, string s, double size, FontWeight weight, Brush b)
        {
            return new FormattedText(s, System.Globalization.CultureInfo.GetCultureInfo("ko-KR"), FlowDirection.LeftToRight,
                new Typeface(Font, FontStyles.Normal, weight, FontStretches.Normal), size, b);
        }
    }

    struct Arc
    {
        public double At, Sweep;      // 시계판 위의 시작 위치(0~1440)와 길이(분)
        public bool Past;             // 이미 공부한 구간
        public Arc(DateTime t, double seconds, bool past) { At = Dial.Pos(t); Sweep = seconds / 60; Past = past; }
    }

    // 24시간 시계판. 맨 위가 자정, 맨 아래가 낮 12시다. 공부할 구간을 부채꼴로 칠하고, 쉬는 시간은 비워 둔다.
    // 고르는 중에는 끝을 끌어서 옮길 수 있다.
    class Dial : FrameworkElement
    {
        const double Full = 1440;

        List<Arc> arcs = new List<Arc>();
        double now, from, span;     // 바늘 위치, 끌기의 기준이 되는 시작 위치, 쉬는 시간까지 합친 길이
        public bool Small;          // 작은 창용
        public bool CanDrag;
        public event Action<double> Dragged;
        double last;
        bool dragging;

        public Dial() { Focusable = false; }

        public static double Pos(DateTime t) { return t.TimeOfDay.TotalMinutes % Full; }

        public void Set(DateTime nowTime, DateTime start, double spanMinutes, List<Arc> list)
        {
            now = Pos(nowTime);
            from = Pos(start);
            span = Math.Min(Full, spanMinutes);
            arcs = list;
            InvalidateVisual();
        }

        static Point At(Point c, double r, double minutes)
        {
            double a = minutes / Full * 2 * Math.PI - Math.PI / 2;
            return new Point(c.X + r * Math.Cos(a), c.Y + r * Math.Sin(a));
        }

        static void Sector(DrawingContext dc, Brush b, Point c, double r, double from, double sweep)
        {
            if (sweep <= 0.01) return;
            if (sweep >= Full - 0.01) { dc.DrawEllipse(b, null, c, r, r); return; }
            var g = new StreamGeometry();
            using (StreamGeometryContext x = g.Open())
            {
                x.BeginFigure(c, true, true);
                x.LineTo(At(c, r, from), false, false);
                x.ArcTo(At(c, r, from + sweep), new Size(r, r), 0, sweep > Full / 2, SweepDirection.Clockwise, false, false);
            }
            g.Freeze();
            dc.DrawGeometry(b, null, g);
        }

        protected override void OnRender(DrawingContext dc)
        {
            double size = Math.Min(ActualWidth, ActualHeight);
            var c = new Point(ActualWidth / 2, ActualHeight / 2);
            double R = size / 2;

            if (Small)
            {
                dc.DrawEllipse(Look.MintTrack, null, c, R, R);
                foreach (Arc x in arcs) if (!x.Past) Sector(dc, Look.Mint, c, R, x.At, Math.Min(Full, x.Sweep));
                return;
            }

            dc.DrawEllipse(Brushes.White, null, c, R, R);
            double r = R * 0.70;
            dc.DrawEllipse(Look.Track, null, c, r, r);
            foreach (Arc x in arcs) Sector(dc, x.Past ? Look.Pale : Look.Focus, c, r, x.At, Math.Min(Full, x.Sweep));

            // 두 시간마다 숫자, 홀수 시에는 작은 점. 0·6·12·18시는 진하게.
            for (int h = 0; h < 24; h++)
            {
                Point p = At(c, R * 0.86, h * 60);
                if (h % 2 == 1) { dc.DrawEllipse(Look.Faint, null, p, 1.8, 1.8); continue; }
                bool main = h % 6 == 0;
                FormattedText t = Look.Text(this, h.ToString(), R * (main ? 0.108 : 0.088), main ? FontWeights.Bold : FontWeights.SemiBold, main ? Look.Ink : Look.Soft);
                dc.DrawText(t, new Point(p.X - t.Width / 2, p.Y - t.Height / 2));
            }

            // 지금을 가리키는 바늘
            dc.DrawLine(Look.Line2(Look.Ink, 3.5), c, At(c, r - 8, now));
            dc.DrawEllipse(Look.Ink, null, c, 8, 8);
            dc.DrawEllipse(Brushes.White, null, c, 3, 3);

            if (CanDrag)
            {
                Point h = At(c, r, from + span);
                dc.DrawEllipse(Brushes.White, Look.Line2(Look.Focus, 4), h, dragging ? 14 : 12, dragging ? 14 : 12);
                dc.DrawEllipse(Look.Focus, null, h, 3.5, 3.5);
            }
        }

        protected override HitTestResult HitTestCore(PointHitTestParameters p)
        {
            double R = Math.Min(ActualWidth, ActualHeight) / 2;
            Vector v = p.HitPoint - new Point(ActualWidth / 2, ActualHeight / 2);
            return v.Length <= R ? new PointHitTestResult(this, p.HitPoint) : null;
        }

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            if (!CanDrag) return;
            last = span;
            dragging = true;
            CaptureMouse();
            Follow(e.GetPosition(this), true);
            e.Handled = true;
        }

        protected override void OnMouseMove(MouseEventArgs e) { if (dragging) Follow(e.GetPosition(this), false); }

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            if (!dragging) return;
            dragging = false;
            ReleaseMouseCapture();
            InvalidateVisual();
        }

        protected override void OnLostMouseCapture(MouseEventArgs e) { dragging = false; InvalidateVisual(); }

        void Follow(Point p, bool first)
        {
            Vector v = p - new Point(ActualWidth / 2, ActualHeight / 2);
            if (v.Length < 6) return;
            double m = (Math.Atan2(v.Y, v.X) + Math.PI / 2) / (2 * Math.PI) * Full;
            m = Math.Round(m / 5) * 5;                         // 끝나는 시각은 5분 단위
            double s = ((m - from) % Full + Full) % Full;
            // 한 바퀴를 넘겨 끌면 24시간과 5분 사이를 건너뛰지 않고 멈춘다.
            if (!first && last > Full * 0.75 && s < Full * 0.25) s = Full;
            else if (!first && last < Full * 0.25 && s > Full * 0.75) s = 5;
            if (s < 5) s = 5;
            if (s == last && !first) return;
            last = s;
            if (Dragged != null) Dragged(s);
        }
    }
}
