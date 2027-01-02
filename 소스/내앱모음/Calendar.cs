using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace StudyTimer
{
    // 한 달 달력. 칸마다 그날 공부한 시간을 숫자로 적고, 많이 한 날일수록 진하게 칠한다.
    class MonthGrid : FrameworkElement
    {
        public History Data;
        public DateTime Month;      // 그달 1일
        public DateTime Picked;
        public DateTime? Planned;   // 예약해 둔 시작 시각
        public event Action<DateTime> Pick;
        const double Head = 28, Gap = 6;
        const string Names = "일월화수목금토";
        static readonly Brush[] Fill = { Rgb(0xDD, 0xF0, 0xE6), Rgb(0xBC, 0xE1, 0xCF), Rgb(0x8F, 0xCD, 0xB2), Rgb(0x12, 0x7A, 0x51) };
        static readonly Brush Sun = Rgb(0xC9, 0x3F, 0x2B), Sat = Rgb(0x2B, 0x66, 0xB0);
        DateTime hover = DateTime.MinValue;

        public MonthGrid()
        {
            Focusable = true;
            FocusVisualStyle = null;
            Cursor = Cursors.Hand;
        }

        static Brush Rgb(byte r, byte g, byte b)
        {
            var x = new SolidColorBrush(Color.FromRgb(r, g, b));
            x.Freeze();
            return x;
        }

        static DateTime Today { get { return History.DayOf(DateTime.Now); } }
        DateTime First { get { return History.WeekOf(Month); } }

        Rect Cell(int i)
        {
            double w = (ActualWidth - Gap * 6) / 7, h = (ActualHeight - Head - Gap * 5) / 6;
            return new Rect(i % 7 * (w + Gap), Head + i / 7 * (h + Gap), w, h);
        }

        static int Level(double seconds)
        {
            double h = seconds / 3600;
            return h < 2 ? 0 : h < 4 ? 1 : h < 6 ? 2 : 3;
        }

        protected override void OnRender(DrawingContext dc)
        {
            dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));
            if (Data == null) return;
            DateTime today = Today;
            for (int i = 0; i < 7; i++)
            {
                Rect c = Cell(i);
                FormattedText t = Look.Text(this, Names.Substring(i, 1), 13, FontWeights.SemiBold, i == 0 ? Sun : i == 6 ? Sat : Look.Soft);
                dc.DrawText(t, new Point(c.X + (c.Width - t.Width) / 2, 2));
            }
            for (int i = 0; i < 42; i++)
            {
                DateTime d = First.AddDays(i);
                Rect c = Cell(i);
                if (d.Month != Month.Month)
                {
                    // 앞뒤 달 날짜는 흐리게
                    dc.DrawText(Look.Text(this, d.Day.ToString(), 12.5, FontWeights.Normal, Look.Faint), new Point(c.X + 9, c.Y + 6));
                    continue;
                }
                double s = d > today ? 0 : Data.Seconds(d);
                bool any = s >= 60;
                int level = any ? Level(s) : -1;
                Brush back = any ? Fill[level] : d > today ? Brushes.Transparent : Brushes.White;
                Pen edge = d == hover && d != Picked ? new Pen(Look.Faint, 1.5) : d > today ? new Pen(Look.Line, 1) : null;
                dc.DrawRoundedRectangle(back, edge, c, 11, 11);

                Brush ink = level == 3 ? Brushes.White : Look.Ink;
                // 오늘은 윈도우 달력처럼 동그라미로 표시한다.
                bool now = d == today;
                Brush num = now ? (level == 3 ? Look.Ink : Brushes.White) : level == 3 ? Brushes.White : i % 7 == 0 ? Sun : i % 7 == 6 ? Sat : any ? Look.Ink : Look.Soft;
                FormattedText n = Look.Text(this, d.Day.ToString(), 12.5, now ? FontWeights.Bold : FontWeights.Normal, num);
                if (now)
                {
                    var mid = new Point(c.X + 17, c.Y + 16);
                    dc.DrawEllipse(level == 3 ? Brushes.White : Look.Focus, null, mid, 11, 11);
                    dc.DrawText(n, new Point(mid.X - n.Width / 2, mid.Y - n.Height / 2));
                }
                else dc.DrawText(n, new Point(c.X + 9, c.Y + 6));

                if (any)
                {
                    // 6시간 / 20분 두 줄. 1시간이 안 되면 분만 적는다.
                    int m = (int)(s / 60 + 0.001);
                    string a = m >= 60 ? m / 60 + "시간" : m + "분", b = m >= 60 && m % 60 > 0 ? m % 60 + "분" : "";
                    FormattedText ta = Look.Text(this, a, 15.5, FontWeights.Bold, ink), tb = Look.Text(this, b, 12.5, FontWeights.SemiBold, ink);
                    dc.DrawText(ta, new Point(c.Right - 9 - ta.Width, c.Bottom - (b.Length > 0 ? 40 : 26)));
                    if (b.Length > 0) dc.DrawText(tb, new Point(c.Right - 9 - tb.Width, c.Bottom - 21));
                }
                else if (Planned != null && Planned.Value.Date == d)
                {
                    FormattedText pa = Look.Text(this, Planned.Value.ToString("H:mm"), 15.5, FontWeights.Bold, Look.Focus), pb = Look.Text(this, "예약", 12.5, FontWeights.SemiBold, Look.Focus);
                    dc.DrawText(pa, new Point(c.Right - 9 - pa.Width, c.Bottom - 40));
                    dc.DrawText(pb, new Point(c.Right - 9 - pb.Width, c.Bottom - 21));
                }
                if (d == Picked)
                    dc.DrawRoundedRectangle(null, new Pen(Look.Ink, 2), new Rect(c.X + 1, c.Y + 1, c.Width - 2, c.Height - 2), 10, 10);
            }
        }

        DateTime At(Point p)
        {
            for (int i = 0; i < 42; i++)
            {
                DateTime d = First.AddDays(i);
                if (Cell(i).Contains(p)) return d;
            }
            return DateTime.MinValue;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            DateTime d = At(e.GetPosition(this));
            Cursor = d == DateTime.MinValue ? null : Cursors.Hand;
            if (d == hover) return;
            hover = d;
            InvalidateVisual();
        }

        protected override void OnMouseLeave(MouseEventArgs e) { hover = DateTime.MinValue; InvalidateVisual(); }

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            Focus();
            DateTime d = At(e.GetPosition(this));
            if (d != DateTime.MinValue && Pick != null) Pick(d);
            e.Handled = true;
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            int by = e.Key == Key.Left ? -1 : e.Key == Key.Right ? 1 : e.Key == Key.Up ? -7 : e.Key == Key.Down ? 7 : 0;
            if (by == 0) return;
            e.Handled = true;
            if (Pick != null) Pick(Picked.AddDays(by));
        }
    }
}
