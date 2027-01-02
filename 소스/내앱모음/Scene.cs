using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;

namespace StudyTimer
{
    // 메인 메뉴의 큰 그림. 고른 앱에 따라 24시간 시계, 펼친 책, 등고선 지도를 그린다. 모르는 앱이면 아이콘을 크게 그린다.
    class Scene : FrameworkElement
    {
        public string Kind = "";
        public History Data;
        public ImageSource Icon;

        static readonly Brush Ink = Look.Ink, White = Brushes.White, Paper = B(0xF7, 0xFB, 0xF8), Hour = B(0xB9, 0xC9, 0xC1), Done = B(0x17, 0x8A, 0x5D),
            Shade = A(0x17, 0x30, 0x2A, 0x1C), PageR = B(0xFF, 0xF3, 0xD6), Rule = A(0x17, 0x30, 0x2A, 0x2E), Mark = B(0xE2, 0x8E, 0x12);

        public Scene() { IsHitTestVisible = false; }

        static Brush B(byte r, byte g, byte b) { return A(r, g, b, 255); }
        static Brush A(byte r, byte g, byte b, byte a) { var x = new SolidColorBrush(Color.FromArgb(a, r, g, b)); x.Freeze(); return x; }

        static Pen Line(Brush b, double w) { return Look.Line2(b, w); }

        static Point At(Point c, double r, double turn)
        {
            double a = (turn - 0.25) * 2 * Math.PI;
            return new Point(c.X + r * Math.Cos(a), c.Y + r * Math.Sin(a));
        }

        static void Bend(DrawingContext dc, Pen p, Point c, double r, double from, double to)
        {
            var g = new StreamGeometry();
            using (StreamGeometryContext s = g.Open())
            {
                s.BeginFigure(At(c, r, from), false, false);
                s.ArcTo(At(c, r, to), new Size(r, r), 0, to - from > 0.5, SweepDirection.Clockwise, true, true);
            }
            g.Freeze();
            dc.DrawGeometry(null, p, g);
        }

        static Geometry Shape(bool closed, params double[] xy)
        {
            var g = new StreamGeometry();
            using (StreamGeometryContext s = g.Open())
            {
                s.BeginFigure(new Point(xy[0], xy[1]), closed, closed);
                for (int i = 2; i < xy.Length; i += 2) s.LineTo(new Point(xy[i], xy[i + 1]), true, true);
            }
            g.Freeze();
            return g;
        }

        protected override void OnRender(DrawingContext dc)
        {
            if (Kind == "study-timer") Clock(dc);
            else if (Kind == "toeic") Book(dc);
            else if (Kind == "tarkov") Map(dc);
            else if (Icon != null) dc.DrawImage(Icon, new Rect(470, 130, 240, 240));
        }

        // 24시간 시계. 바깥 띠에는 오늘 실제로 공부한 시간이 칠해진다.
        void Clock(DrawingContext dc)
        {
            var c = new Point(626, 286);
            dc.DrawEllipse(Shade, null, new Point(c.X, c.Y + 10), 252, 252);
            dc.DrawEllipse(Paper, null, c, 246, 246);
            dc.DrawEllipse(null, Line(Look.Track, 22), c, 216, 216);
            if (Data != null)
                foreach (Record r in Data.Spans(DateTime.Today))
                {
                    double a = r.Start.TimeOfDay.TotalDays, b = r.End.Date > DateTime.Today ? 1 : r.End.TimeOfDay.TotalDays;
                    if (b - a > 0.0005) Bend(dc, new Pen(Done, 22), c, 216, a, Math.Min(b, a + 0.9999));
                }
            for (int h = 0; h < 24; h++)
            {
                if (h % 2 == 0)
                {
                    FormattedText t = Look.Text(this, h.ToString(), h % 6 == 0 ? 27 : 16, h % 6 == 0 ? FontWeights.Bold : FontWeights.SemiBold, h % 6 == 0 ? Ink : Look.Faint);
                    Point p = At(c, 176, h / 24.0);
                    dc.DrawText(t, new Point(p.X - t.Width / 2, p.Y - t.Height / 2));
                }
                else dc.DrawEllipse(Hour, null, At(c, 176, h / 24.0), 2.4, 2.4);
            }
            double now = DateTime.Now.TimeOfDay.TotalDays;
            dc.DrawLine(Line(Ink, 9), c, At(c, 140, now));
            dc.DrawEllipse(Ink, null, c, 17, 17);
            dc.DrawEllipse(Paper, null, c, 6, 6);
        }

        // 펼친 책과 그 위로 지나가는 말소리
        void Book(DrawingContext dc)
        {
            double[] voice = { 20, 46, 96, 58, 130, 164, 92, 122, 64, 104, 48, 26 };
            for (int i = 0; i < voice.Length; i++)
            {
                double x = 612 + (i - (voice.Length - 1) / 2.0) * 31;
                dc.DrawLine(Line(i == 5 || i == 2 || i == 9 ? White : Ink, 15), new Point(x, 168 - voice[i] / 2 + 7), new Point(x, 168 + voice[i] / 2 - 7));
            }
            dc.DrawGeometry(Shade, null, Shape(true, 398, 300, 612, 356, 826, 300, 826, 520, 612, 576, 398, 520));
            dc.DrawGeometry(Ink, null, Shape(true, 398, 282, 612, 340, 826, 282, 826, 506, 612, 564, 398, 506));
            dc.DrawGeometry(White, null, Shape(true, 414, 268, 604, 320, 604, 546, 414, 494));
            dc.DrawGeometry(PageR, null, Shape(true, 810, 268, 620, 320, 620, 546, 810, 494));
            double[] len = { 1, 0.72, 0.9, 0.55, 0.82 };
            for (int i = 0; i < 5; i++)
            {
                double y = 306 + i * 34, x2 = 440 + 138 * len[i];
                dc.DrawLine(Line(i == 1 ? Mark : Rule, i == 1 ? 12 : 8), new Point(440, y), new Point(x2, y + (x2 - 440) * 52 / 190));
                double x3 = 784 - 138 * len[4 - i];
                dc.DrawLine(Line(i == 3 ? Mark : Rule, i == 3 ? 12 : 8), new Point(784, y), new Point(x3, y + (784 - x3) * 52 / 190));
            }
        }

        // 등고선 지도와 목적지
        void Map(DrawingContext dc)
        {
            Brush up = A(255, 255, 255, 0x24);
            Pen line = new Pen(A(0x17, 0x30, 0x2A, 0x50), 2);
            line.Freeze();
            for (int k = 0; k < 8; k++) dc.DrawGeometry(up, line, Ring(new Point(672 - k * 4, 286 + k * 2), 264 - k * 32, 1.1 + k * 0.16));
            for (int k = 0; k < 3; k++) dc.DrawGeometry(up, line, Ring(new Point(468 + k * 2, 424), 66 - k * 21, 4 + k * 0.3));
            var path = new Pen(Ink, 7) { DashStyle = new DashStyle(new double[] { 0.1, 2.4 }, 0), DashCap = PenLineCap.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            var g = new StreamGeometry();
            using (StreamGeometryContext s = g.Open())
            {
                s.BeginFigure(new Point(470, 424), false, false);
                s.BezierTo(new Point(560, 470), new Point(540, 350), new Point(634, 372), true, true);
                s.BezierTo(new Point(720, 392), new Point(742, 330), new Point(650, 288), true, true);
            }
            g.Freeze();
            dc.DrawGeometry(null, path, g);
            dc.DrawEllipse(Ink, null, new Point(470, 424), 11, 11);
            // 핀
            var at = new Point(648, 278);
            dc.DrawEllipse(Shade, null, new Point(at.X, at.Y + 4), 30, 9);
            var pin = new StreamGeometry();
            using (StreamGeometryContext s = pin.Open())
            {
                s.BeginFigure(at, true, true);
                s.BezierTo(new Point(at.X - 16, at.Y - 46), new Point(at.X - 58, at.Y - 66), new Point(at.X - 58, at.Y - 112), true, true);
                s.ArcTo(new Point(at.X + 58, at.Y - 112), new Size(58, 58), 0, true, SweepDirection.Clockwise, true, true);
                s.BezierTo(new Point(at.X + 58, at.Y - 66), new Point(at.X + 16, at.Y - 46), at, true, true);
            }
            pin.Freeze();
            dc.DrawGeometry(Ink, null, pin);
            dc.DrawEllipse(White, null, new Point(at.X, at.Y - 114), 23, 23);
        }

        static Geometry Ring(Point c, double r, double seed)
        {
            var g = new StreamGeometry();
            using (StreamGeometryContext s = g.Open())
                for (int i = 0; i <= 90; i++)
                {
                    double a = i % 90 / 90.0 * 2 * Math.PI;
                    double k = r * (1 + 0.11 * Math.Sin(2 * a + seed) + 0.07 * Math.Sin(3 * a - seed * 1.7) + 0.03 * Math.Sin(5 * a + seed * 2.3));
                    var p = new Point(c.X + k * Math.Cos(a), c.Y + k * 0.82 * Math.Sin(a));
                    if (i == 0) s.BeginFigure(p, true, true); else s.LineTo(p, true, true);
                }
            g.Freeze();
            return g;
        }
    }
}
