using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace StudyTimer
{
    // 날짜별 기록. 날짜는 자정에 바뀌고, 자정을 넘긴 공부는 두 날로 나눠 적는다.
    class History
    {
        readonly Store store;
        readonly Session session;
        readonly Toeic toeic;
        public History(Store st, Session se, Toeic t) { store = st; session = se; toeic = t; }

        public static DateTime DayOf(DateTime t) { return t.Date; }
        public static DateTime WeekOf(DateTime day) { return day.AddDays(-(int)day.DayOfWeek); }

        public List<Record> Spans(DateTime day)
        {
            DateTime from = day, to = from.AddDays(1), now = DateTime.Now;
            var all = new List<Record>(store.Records);
            if (session.Phase == Phase.Study) all.Add(new Record { Start = session.Start, End = now });
            var res = new List<Record>();
            foreach (Record r in all)
                if (r.End > from && r.Start < to)
                    res.Add(new Record { Start = r.Start > from ? r.Start : from, End = r.End < to ? r.End : to });
            return res;
        }

        // 앱을 껐다 켜서 끊긴 기록은 한 번에 공부한 것으로 이어 붙인다.
        public List<Record> Sessions(DateTime day)
        {
            List<Record> all = Spans(day);
            all.Sort((a, b) => a.Start.CompareTo(b.Start));
            var res = new List<Record>();
            foreach (Record r in all)
            {
                Record last = res.Count > 0 ? res[res.Count - 1] : null;
                r.Studied = (r.End - r.Start).TotalSeconds;
                if (last != null && (r.Start - last.End).TotalMinutes < 2) { last.End = r.End; last.Studied += r.Studied; }
                else res.Add(r);
            }
            return res;
        }

        public double Seconds(DateTime day)
        {
            double s = 0;
            foreach (Record r in Spans(day)) s += (r.End - r.Start).TotalSeconds;
            return s;
        }

        // 그날 공부한 시간 가운데 토익 앱을 보고 있던 시간
        public double ToeicSeconds(DateTime day)
        {
            DateTime from = day, to = from.AddDays(1);
            double s = 0;
            var all = new List<Record>(store.Toeic);
            if (toeic.Live != null) all.Add(toeic.Live);
            foreach (Record r in all)
                if (r.End > from && r.Start < to)
                    s += ((r.End < to ? r.End : to) - (r.Start > from ? r.Start : from)).TotalSeconds;
            return s;
        }

        public List<DateTime> Blocks(DateTime day)
        {
            DateTime from = day, to = from.AddDays(1);
            var res = new List<DateTime>();
            foreach (BlockEvent e in store.Events) if (e.At >= from && e.At < to) res.Add(e.At);
            return res;
        }
    }

    // 일~토 막대 7개. 누르면 그날을 보여 준다.
    class WeekBars : FrameworkElement
    {
        public History Data;
        public DateTime Week, Picked;
        public event Action<DateTime> Pick;
        const string Names = "일월화수목금토";

        public WeekBars() { Cursor = Cursors.Hand; }

        protected override void OnRender(DrawingContext dc)
        {
            dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));
            if (Data == null) return;
            double top = 8 * 3600, w = ActualWidth / 7, base0 = ActualHeight - 22, max = base0 - 2;
            var secs = new double[7];
            for (int i = 0; i < 7; i++) { secs[i] = Data.Seconds(Week.AddDays(i)); top = Math.Max(top, secs[i]); }
            DateTime today = History.DayOf(DateTime.Now);
            for (int i = 0; i < 7; i++)
            {
                DateTime d = Week.AddDays(i);
                bool on = d == Picked;
                double x = i * w + w / 2, bw = 22;
                dc.DrawRoundedRectangle(Look.Track, null, new Rect(x - bw / 2, 0, bw, base0), 7, 7);
                double h = secs[i] < 60 ? 0 : Math.Max(8, max * secs[i] / top);
                if (h > 0) dc.DrawRoundedRectangle(on ? Look.Focus : Look.Mid, null, new Rect(x - bw / 2, base0 - h, bw, h), 7, 7);
                FormattedText t = Look.Text(this, Names.Substring(i, 1), 12.5, on ? FontWeights.Bold : FontWeights.Normal,
                    on ? Look.Ink : d > today ? Look.Faint : Look.Soft);
                dc.DrawText(t, new Point(x - t.Width / 2, base0 + 5));
            }
        }

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            int i = Math.Max(0, Math.Min(6, (int)(e.GetPosition(this).X / (ActualWidth / 7))));
            DateTime d = Week.AddDays(i);
            if (d <= History.DayOf(DateTime.Now) && Pick != null) Pick(d);
        }
    }

    // 하루를 한 줄로. 초록은 공부한 시간, 주황 점은 게임을 켜려다 막힌 때.
    class DayStrip : FrameworkElement
    {
        public History Data;
        public DateTime Day;

        protected override void OnRender(DrawingContext dc)
        {
            if (Data == null) return;
            double w = ActualWidth, h = 24;
            DateTime from = Day;
            var track = new Rect(0, 4, w, h);
            dc.DrawRoundedRectangle(Look.Track, null, track, 8, 8);
            dc.PushClip(new RectangleGeometry(track, 8, 8));
            foreach (Record r in Data.Spans(Day))
            {
                double a = (r.Start - from).TotalDays * w, b = (r.End - from).TotalDays * w;
                dc.DrawRectangle(Look.Focus, null, new Rect(a, 4, Math.Max(1.5, b - a), h));
            }
            dc.Pop();
            foreach (DateTime t in Data.Blocks(Day))
                dc.DrawEllipse(Look.Stop, Look.Line2(Brushes.White, 1.5), new Point((t - from).TotalDays * w, 4 + h / 2), 5, 5);
            double now = (DateTime.Now - from).TotalDays;
            if (now >= 0 && now < 1) dc.DrawLine(Look.Line2(Look.Ink, 2), new Point(now * w, 1), new Point(now * w, h + 7));
            string[] names = { "0시", "6시", "12시", "18시", "24시" };
            for (int i = 0; i < 5; i++)
            {
                FormattedText t = Look.Text(this, names[i], 11.5, FontWeights.Normal, Look.Soft);
                double x = w * i / 4 - (i == 0 ? 0 : i == 4 ? t.Width : t.Width / 2);
                dc.DrawText(t, new Point(x, h + 12));
            }
        }
    }
}
