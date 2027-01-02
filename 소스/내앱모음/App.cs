using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Media;
using System.Reflection;
using System.Runtime.Versioning;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

[assembly: AssemblyTitle("내 앱 모음")]
[assembly: AssemblyProduct("내 앱 모음")]
[assembly: AssemblyDescription("공부 타이머와 내가 만든 앱을 한곳에서 여는 프로그램")]
[assembly: AssemblyVersion("3.0.0.0")]
[assembly: AssemblyFileVersion("3.0.0.0")]
[assembly: TargetFramework(".NETFramework,Version=v4.8", FrameworkDisplayName = ".NET Framework 4.8")]

namespace StudyTimer
{
    class Shell
    {
        const int Max = 1439, Step5 = 5;       // 하루를 넘지 않게 23시간 59분까지

        readonly Store store = new Store();
        readonly Blocker blocker;
        readonly Session session;
        readonly History history;
        readonly Window win;
        readonly Mini mini;
        readonly Toeic toeic;
        readonly Updater updater = new Updater();
        readonly Apps apps;
        readonly Menu menu;
        double born = Native.Seconds();
        bool tidied;
        readonly Button update;
        readonly Sheets sheets;
        readonly Dial dial = new Dial { CanDrag = true, ToolTip = "끌어서 끝나는 시각을 정하세요" };
        readonly WeekBars bars = new WeekBars();
        readonly DayStrip strip = new DayStrip();
        readonly MonthGrid grid = new MonthGrid();
        readonly RadioButton tabTimer, tabCalendar;
        readonly DispatcherTimer clock = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
        readonly StackPanel idle, running;
        readonly TextBlock headline, until, phase, atDay, remain, ends, statusA, statusB, weekTitle, dayTitle, dayNote;
        readonly Border status;
        readonly Wheel hour, minute;
        readonly Wheel atHour, atMinute;
        readonly RadioButton atNow, atLater;
        readonly Button rules, start, nextWeek, actA, actB, quit;
        Action doA, doB;
        readonly uint wake;

        int minutes;             // 길이로 정했을 때
        DateTime? fixedEnd;      // 끝나는 시각으로 정했을 때
        DateTime day, seenToday;
        DateTime calDay;         // 달력에서 고른 날
        double lastFind = Native.Seconds();
        bool finding;
        double lastUpdate = -100, noticeTick = -100, phaseTick = -100;
        double lastPolice = -10, lastTop = -10, blockedTick = -100;
        int lastSecond = -1, lastMinute = -1;
        string failure = "";

        public Window Window { get { return win; } }

        public Shell(uint wakeMessage)
        {
            wake = wakeMessage;
            Ui.PrepareFont(store.Dir);
            blocker = new Blocker(store);
            session = new Session(store, blocker);
            toeic = new Toeic(store);
            history = new History(store, session, toeic);
            minutes = store.LastMinutes;
            day = seenToday = calDay = History.DayOf(DateTime.Now);

            win = (Window)Ui.Load("main.xaml");
            win.FontFamily = Look.Font;
            using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("app.ico"))
                win.Icon = BitmapFrame.Create(s, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);

            // 화면이 작으면 창을 줄여서 다 보이게 한다.
            var root = Ui.Find<Grid>(win, "root");
            double fit = Math.Min(1, Math.Min(SystemParameters.WorkArea.Height / root.Height, SystemParameters.WorkArea.Width / root.Width));
            if (fit < 1) root.LayoutTransform = new ScaleTransform(fit, fit);

            idle = Ui.Find<StackPanel>(win, "idle");
            running = Ui.Find<StackPanel>(win, "running");
            headline = Text("headline"); until = Text("until"); phase = Text("phase"); atDay = Text("atDay");
            remain = Text("remain"); ends = Text("ends"); statusA = Text("statusA"); statusB = Text("statusB");
            weekTitle = Text("weekTitle"); dayTitle = Text("dayTitle"); dayNote = Text("dayNote");
            status = Ui.Find<Border>(win, "status");
            Ui.Find<Border>(win, "dialHost").Child = dial;
            Ui.Find<Border>(win, "weekHost").Child = bars;
            Ui.Find<Border>(win, "dayHost").Child = strip;
            Ui.Find<Border>(win, "monthHost").Child = grid;
            bars.Data = strip.Data = grid.Data = history;
            grid.Month = new DateTime(calDay.Year, calDay.Month, 1);
            Text("version").Text = Updater.VersionText + " 버전";
            apps = new Apps(updater);
            menu = new Menu(win, apps, session, history, toeic);
            menu.Study += delegate { ShowMenu(false); };
            menu.Away += Shrink;
            Click("home", delegate { ShowMenu(true); });
            tabTimer = Ui.Find<RadioButton>(win, "tabTimer");
            tabCalendar = Ui.Find<RadioButton>(win, "tabCalendar");
            tabTimer.Checked += delegate { ShowTab(); };
            tabCalendar.Checked += delegate { ShowTab(); };

            sheets = new Sheets(Ui.Find<Grid>(win, "veil"), Ui.Find<Border>(win, "sheet"), store, session);
            sheets.Closed += Sync;
            mini = new Mini(store);
            mini.Expand += Restore;

            Click("fold", delegate { win.WindowState = WindowState.Minimized; });
            actA = Click("actA", delegate { if (doA != null) doA(); });
            actB = Click("actB", delegate { if (doB != null) doB(); });
            Click("close", delegate { win.Close(); });
            Click("toeic", OpenToeic);
            Click("toeicIdle", OpenToeic);
            update = Click("update", Update);
            Click("more", delegate { sheets.Rules(); });
            quit = Click("quit", delegate { if (session.Phase == Phase.Wait) Quit(); else sheets.AskQuit(Quit); });
            rules = Click("rules", delegate { sheets.Rules(); });
            start = Click("start", StartClicked);
            Click("prevWeek", delegate { Go(day.AddDays(-7)); });
            nextWeek = Click("nextWeek", delegate { Go(day.AddDays(7)); });
            bars.Pick += Go;
            Click("prevMonth", delegate { ShowMonth(grid.Month.AddMonths(-1)); });
            Click("nextMonth", delegate { ShowMonth(grid.Month.AddMonths(1)); });
            Click("thisMonth", delegate { PickDay(History.DayOf(DateTime.Now)); });
            grid.Pick += PickDay;

            hour = MakeWheel("hourHost", 24, 1, "시간", false);
            minute = MakeWheel("minuteHost", 60, Step5, "분", false);
            atHour = MakeWheel("atHourHost", 24, 1, "", true);
            atMinute = MakeWheel("atMinuteHost", 60, Step5, "", true);
            hour.Changed += delegate(int v, int dir) { Length(v * 60 + minute.Value); };
            hour.Typed += delegate(int v) { Length(Math.Min(23, v) * 60 + minute.Value); };
            minute.Changed += delegate(int v, int dir) { Length(hour.Value * 60 + v); };
            minute.Typed += delegate(int v) { Length(hour.Value * 60 + v); };       // 90을 치면 1시간 30분
            atHour.Changed += delegate(int v, int dir) { SetAt(v * 60 + atMinute.Value); };
            atHour.Typed += delegate(int v) { SetAt(Math.Min(23, v) * 60 + atMinute.Value); };
            atMinute.Changed += delegate(int v, int dir) { SetAt(atHour.Value * 60 + v); };
            atMinute.Typed += delegate(int v) { SetAt(atHour.Value * 60 + Math.Min(59, v)); };
            atNow = Ui.Find<RadioButton>(win, "atNow");
            atLater = Ui.Find<RadioButton>(win, "atLater");
            atNow.Checked += delegate { Later(false); };
            atLater.Checked += delegate { Later(true); };
            Stepper("parts", delegate(int d) { store.Parts = Math.Max(1, Math.Min(6, store.Parts + d)); });
            Stepper("break", delegate(int d) { store.BreakMinutes = Math.Max(5, Math.Min(180, (d > 0 ? store.BreakMinutes / 5 + 1 : (store.BreakMinutes + 4) / 5 - 1) * 5)); });
            // 시계판의 끝을 끌면 끝나는 시각이 정해진다. 쉬는 시간을 뺀 만큼이 공부 시간이 된다.
            dial.Dragged += delegate(double sweep)
            {
                DateTime t = Begins().AddMinutes(sweep);
                fixedEnd = sweep >= Max ? (DateTime?)null : t.AddSeconds(30).Date.AddMinutes(Math.Round(t.TimeOfDay.TotalMinutes));
                minutes = (int)Math.Max(Step5, Math.Min(Max, sweep - Breaks()));
                if (sweep - Breaks() < Step5) fixedEnd = null;
                Calm();
                ShowLength();
            };

            // 빈 곳을 누르면 숫자 입력을 끝낸다.
            Ui.Find<Grid>(win, "page").MouseLeftButtonDown += delegate { Keyboard.ClearFocus(); };
            Ui.Find<Grid>(win, "bar").MouseLeftButtonDown += delegate { if (Mouse.LeftButton == MouseButtonState.Pressed) win.DragMove(); };
            win.KeyDown += delegate(object o, KeyEventArgs e)
            {
                if (e.Key != Key.Escape) return;
                if (sheets.Open) sheets.Close(); else if (!menu.Open) ShowMenu(true); else return;
                e.Handled = true;
            };
            win.PreviewKeyDown += delegate(object o, KeyEventArgs e) { if (menu.Open && !sheets.Open) menu.Key(e); };
            win.StateChanged += delegate { Fold(); };
            win.Closing += OnClosing;
            win.Closed += delegate { mini.Close(); };
            win.SourceInitialized += delegate
            {
                HwndSource.FromHwnd(new WindowInteropHelper(win).Handle).AddHook(Hook);
            };

            session.Blocked += OnBlocked;
            session.Finished += OnFinished;
            session.Changed += OnChanged;
            headline.Text = "얼마나 공부할까요?";
            SetAt(store.AtMinutes);
            session.TryResume();
            Sync();
            ShowMenu(!session.On);      // 하던 공부가 있으면 바로 타이머로
            clock.Tick += delegate { Step(); };
            clock.Start();
        }

        TextBlock Text(string n) { return Ui.Find<TextBlock>(win, n); }

        // 메인 메뉴와 공부 타이머 사이를 오간다.
        void ShowMenu(bool on)
        {
            if (on) menu.Enter(); else menu.Leave();
            Ui.Find<StackPanel>(win, "barMenu").Visibility = on ? Visibility.Visible : Visibility.Collapsed;
            Ui.Find<StackPanel>(win, "barTimer").Visibility = on ? Visibility.Collapsed : Visibility.Visible;
            ShowTab();
            if (!on && !session.On) start.Focus();
        }

        Button Click(string n, Action a)
        {
            var b = Ui.Find<Button>(win, n);
            b.Click += delegate { a(); };
            return b;
        }

        void Calm() { headline.Text = "얼마나 공부할까요?"; }

        // count개를 돌고 도는 휠. 분은 5분 칸으로 돌지만, 숫자를 치면 1분 단위로 정할 수 있다.
        Wheel MakeWheel(string host, int count, int step, string unit, bool small)
        {
            var w = new Wheel
            {
                Next = v => (v / step + 1) * step % count,
                Prev = v => (v % step != 0 ? v / step * step : v + count - step) % count,
                Unit = unit,
                Format = small || step > 1 ? "00" : "0"
            };
            if (small) { w.Size = 18; w.Row = 24; }
            w.Submit += delegate { start.Focus(); };
            Ui.Find<Border>(win, host).Child = w;
            return w;
        }

        void Length(int total)
        {
            fixedEnd = null;
            minutes = Math.Max(0, Math.Min(Max, total));
            Calm();
            ShowLength();
        }

        void Stepper(string name, Action<int> move)
        {
            Ui.Find<RepeatButton>(win, name + "Up").Click += delegate { move(1); fixedEnd = null; ShowLength(); };
            Ui.Find<RepeatButton>(win, name + "Down").Click += delegate { move(-1); fixedEnd = null; ShowLength(); };
            double sum = 0;
            Ui.Find<StackPanel>(win, name + "Box").PreviewMouseWheel += delegate(object o, MouseWheelEventArgs e)
            {
                e.Handled = true;
                int n = Wheel.Notches(ref sum, e.Delta);
                if (n == 0) return;
                for (int i = 0; i < Math.Abs(n); i++) move(Math.Sign(n));
                fixedEnd = null;
                ShowLength();
            };
        }

        // 예약을 켜면 다음 정각부터 권한다.
        void Later(bool on)
        {
            fixedEnd = null;
            Ui.Find<StackPanel>(win, "atBox").Visibility = on ? Visibility.Visible : Visibility.Collapsed;
            SetAt(store.AtMinutes);
        }

        void SetAt(int m)
        {
            store.AtMinutes = (m % 1440 + 1440) % 1440;
            fixedEnd = null;
            atHour.Set(store.AtMinutes / 60);
            atMinute.Set(store.AtMinutes % 60);
            ShowLength();
        }

        // 언제 시작하는지. 예약한 시각이 이미 지났으면 내일이다.
        DateTime Begins()
        {
            DateTime now = DateTime.Now;
            if (atLater.IsChecked != true) return now;
            DateTime t = now.Date.AddMinutes(store.AtMinutes);
            return t > now ? t : t.AddDays(1);
        }

        double Breaks() { return (store.Parts - 1) * store.BreakMinutes; }

        double Chosen()
        {
            if (fixedEnd == null) return minutes;
            double m = (fixedEnd.Value - Begins()).TotalMinutes - Breaks();
            if (m >= 1) return Math.Min(Max, m);
            fixedEnd = null;
            return minutes;
        }

        static int Whole(double m) { return (int)Math.Ceiling(m - 0.02); }

        void ShowLength()
        {
            if (start == null || atMinute == null) return;     // 화면을 만드는 중
            double m = Chosen();
            int whole = Whole(m), n = store.Parts;
            hour.Set(whole / 60);
            minute.Set(whole % 60);
            bool later = atLater.IsChecked == true;
            DateTime from = Begins(), end = fixedEnd ?? from.AddMinutes(m + Breaks());
            atDay.Text = from.Date == DateTime.Today ? "오늘" : "내일";
            Text("partsText").Text = n > 1 ? n + "번" : "한 번에";
            Text("breakText").Text = Ui.Span(store.BreakMinutes * 60);
            Ui.Find<StackPanel>(win, "breakRow").Visibility = n > 1 ? Visibility.Visible : Visibility.Hidden;

            start.IsEnabled = whole > 0;
            start.Content = later ? Ui.When(from) + "에 시작 예약" : "공부 시작";
            string each = n > 1 ? Ui.Span(Math.Round(m / n) * 60) + "씩 " + n + "번, " : later ? "" : "지금 시작하면 ";
            until.Text = whole > 0 ? each + Ui.When(end) + "에 끝나요" : "공부할 시간을 정해 주세요";

            var arcs = new List<Arc>();
            foreach (KeyValuePair<DateTime, double> x in Session.Lay(from, m * 60, n, store.BreakMinutes * 60, 0, 1)) Put(arcs, from, x.Key, x.Value, false);
            dial.Set(DateTime.Now, from, m + Breaks(), arcs);
        }

        // 24시간짜리 시계판이라 기준 시각에서 하루를 넘는 부분은 그리지 않는다.
        static void Put(List<Arc> list, DateTime origin, DateTime at, double seconds, bool past)
        {
            DateTime a = at, b = at.AddSeconds(seconds), limit = origin.AddHours(24);
            if (a < origin) a = origin;
            if (b > limit) b = limit;
            if (b > a) list.Add(new Arc(a, (b - a).TotalSeconds, past));
        }

        void Sync()
        {
            bool on = session.On;
            idle.Visibility = on ? Visibility.Collapsed : Visibility.Visible;
            running.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
            dial.CanDrag = !on;
            dial.Cursor = on ? null : Cursors.Hand;
            dial.ToolTip = on ? null : "끌어서 끝나는 시각을 정하세요";
            CountRules();
            if (on) ShowRunning(); else ShowLength();
            ShowHistory();
        }

        void Act(Button b, string text, Action a, bool first)
        {
            b.Content = text;
            if (first) doA = a; else doB = a;
        }

        void Shrink() { win.WindowState = WindowState.Minimized; }

        void ShowRunning()
        {
            Phase ph = session.Phase;
            if (ph == Phase.None) return;
            DateTime now = DateTime.Now, end = session.End;
            string big, small, a, b;
            bool alert = false;
            quit.Content = ph == Phase.Wait ? "예약 취소" : "그만두기";

            if (ph == Phase.Wait)
            {
                phase.Text = "시작까지";
                big = Ui.Countdown(session.WaitLeft);
                ends.Text = Ui.When(session.StartAt) + "부터 " + Ui.Span(session.Total) + (session.Parts > 1 ? ", " + session.Parts + "번 나눠서" : "");
                a = "그 시각부터 게임을 막아요";
                b = "그때까지 컴퓨터와 이 앱을 켜 두세요.";
                small = Ui.When(session.StartAt) + "에 시작";
                Act(actA, "작게 보기", Shrink, true);
                Act(actB, "지금 시작하기", delegate { session.BeginPlanned(); Sync(); }, false);
            }
            else if (ph == Phase.Rest)
            {
                phase.Text = "쉬는 중";
                big = Ui.Countdown(session.RestTimed ? session.RestLeft : session.RestPassed);
                ends.Text = "공부는 " + Ui.Countdown(session.Remaining) + " 남았어요";
                a = "게임은 계속 막혀 있어요";
                b = session.RestTimed ? Ui.Clock(now.AddSeconds(session.RestLeft)) + "에 공부가 자동으로 이어져요." : "돌아오면 다시 공부하기를 누르세요.";
                small = session.RestTimed ? Ui.Clock(now.AddSeconds(session.RestLeft)) + "까지 쉬기" : "쉬는 중";
                Act(actA, "다시 공부하기", delegate { session.Back(); Sync(); }, true);
                Act(actB, "작게 보기", Shrink, false);
            }
            else
            {
                phase.Text = session.Parts > 1 ? "남은 시간, " + session.Parts + "번 중 " + session.Part + "번째" : "남은 시간";
                big = Ui.Countdown(session.Remaining);
                bool more = session.ToBreak >= 0;
                string rest = more ? Ui.Clock(now.AddSeconds(session.ToBreak)) : "";
                ends.Text = (more ? rest + "에 쉬고 " : "") + Ui.When(end) + "에 끝나요";
                small = more ? rest + "에 쉬기" : Ui.When(end) + "까지";
                double t = history.ToeicSeconds(History.DayOf(now));
                List<Goal> goals = toeic.Goals();
                if (session.BlockCount > 0) { a = "껐어요: " + session.LastBlocked; b = Ui.Clock(session.LastBlockedAt) + ", 이번에 " + session.BlockCount + "번 막았어요."; }
                else if (t >= 60) { a = "오늘 토익 " + Ui.Span(t); b = goals.Count > 0 ? string.Join(", ", goals) : "토익 훈련장을 보고 있는 동안만 세요."; }
                else if (goals.Count > 0) { a = "토익 진도"; b = string.Join(", ", goals); }
                else { a = "게임을 켜면 바로 꺼져요"; b = "밥 먹을 때는 쉬기를 누르세요. 시간이 멈춰요."; }
                if (toeic.Now) small = "토익 하는 중";
                Act(actA, "작게 보기", Shrink, true);
                Act(actB, "쉬기", delegate { sheets.AskRest(delegate(int m) { toeic.Stop(); session.Rest(m * Session.Unit); Sync(); }); }, false);
            }

            double tick = Native.Seconds();
            if (tick - phaseTick < 8) { alert = true; small = ph == Phase.Rest ? "쉬는 시간이에요" : "공부 시작!"; }
            if (tick - noticeTick < 10) small = "새 버전이 있어요";
            if (session.Active && tick - blockedTick < 6) { alert = true; a = "껐어요: " + session.LastBlocked; b = Ui.Clock(session.LastBlockedAt) + ", 이번에 " + session.BlockCount + "번 막았어요."; small = a; }
            if (session.GraceLeft > 0) { alert = true; a = session.GraceLeft + "초 뒤에 켜져 있던 게임을 꺼요"; b = "지금 저장하세요."; small = session.GraceLeft + "초 뒤 게임 종료"; }
            if (session.Failed.Length > 0) { alert = true; a = "끄지 못했어요: " + session.Failed; b = "게임 보안 프로그램이 막고 있어요. 직접 꺼 주세요."; small = a; }
            if (failure.Length > 0) { alert = true; a = failure; b = "타이머와 차단은 계속 돌아가요."; }

            remain.Text = big;
            statusA.Text = a;
            statusB.Text = b;
            status.Background = alert ? new SolidColorBrush(Color.FromRgb(0xFC, 0xE6, 0xDC)) : Look.Track;

            // 지난 구간은 연하게, 남은 구간은 진하게. 쉬는 시간은 비워 둔다.
            var arcs = new List<Arc>();
            DateTime origin = ph == Phase.Wait ? session.StartAt : session.First < end.AddHours(-24) ? end.AddHours(-24) : session.First;
            if (origin > now && ph != Phase.Wait) origin = now;
            if (session.Active)
            {
                foreach (Record r in store.Records) if (r.End > session.First) Put(arcs, origin, r.Start > session.First ? r.Start : session.First, (r.End - (r.Start > session.First ? r.Start : session.First)).TotalSeconds, true);
                if (ph == Phase.Study) Put(arcs, origin, session.Start, (now - session.Start).TotalSeconds, true);
            }
            foreach (KeyValuePair<DateTime, double> x in session.Ahead()) Put(arcs, origin, x.Key, x.Value, false);
            dial.Set(now, now, 0, arcs);
            mini.Update(big, small, alert, arcs);
        }

        void Go(DateTime d)
        {
            DateTime today = History.DayOf(DateTime.Now);
            day = d > today ? today : d;
            ShowHistory();
        }

        static bool Seen(UIElement e) { return e.Visibility == Visibility.Visible; }

        void ShowTab()
        {
            bool cal = tabCalendar.IsChecked == true, here = !Seen(Ui.Find<StackPanel>(win, "barMenu"));
            Ui.Find<Grid>(win, "timerTop").Visibility = Ui.Find<Border>(win, "timerBottom").Visibility = cal || !here ? Visibility.Collapsed : Visibility.Visible;
            Ui.Find<Grid>(win, "calendar").Visibility = cal && here ? Visibility.Visible : Visibility.Collapsed;
            if (cal && here) PickDay(History.DayOf(DateTime.Now));
        }

        void PickDay(DateTime d)
        {
            calDay = d;
            grid.Month = new DateTime(calDay.Year, calDay.Month, 1);
            ShowCalendar();
        }

        // 다른 달로 넘기면 그달에서 마지막으로 공부한 날, 없으면 오늘이나 1일을 골라 둔다.
        void ShowMonth(DateTime first)
        {
            DateTime today = History.DayOf(DateTime.Now), last = first.AddMonths(1).AddDays(-1), d = last > today ? today : last;
            while (d > first && history.Seconds(d) < 60) d = d.AddDays(-1);
            bool here = today >= first && today <= last;
            PickDay(history.Seconds(d) >= 60 && d >= first ? d : here ? today : first);
        }

        void ShowCalendar()
        {
            DateTime today = History.DayOf(DateTime.Now), first = grid.Month;
            Text("monthTitle").Text = first.ToString("yyyy년 M월");
            DateTime? planned = session.Phase == Phase.Wait ? session.StartAt : (DateTime?)null;
            grid.Planned = planned;
            grid.Picked = calDay;
            grid.InvalidateVisual();

            double sum = 0, best = 0, sumToeic = 0;
            int days = 0;
            DateTime bestDay = first;
            for (DateTime d = first; d.Month == first.Month && d <= today; d = d.AddDays(1))
            {
                double x = history.Seconds(d);
                sumToeic += history.ToeicSeconds(d);
                if (x < 60) continue;
                days++;
                sum += x;
                if (x > best) { best = x; bestDay = d; }
            }
            Text("sumLabel").Text = first.Month + "월 합계";
            Text("sumTotal").Text = Ui.Span(sum);
            Text("sumNote").Text = days == 0 ? "아직 공부한 날이 없어요" :
                "공부한 날 " + days + "일\n공부한 날 평균 " + Ui.Span(sum / days) + "\n가장 많이 한 날 " + bestDay.Day + "일" + (sumToeic >= 60 ? "\n토익 합계 " + Ui.Span(sumToeic) : "");

            double s = history.Seconds(calDay);
            Text("pickLabel").Text = calDay == today ? "오늘, " + Ui.Day(calDay) : Ui.Day(calDay);
            bool booked = planned != null && planned.Value.Date == calDay;
            Text("pickTotal").Text = s >= 60 ? Ui.Span(s) : booked ? Ui.Span(session.Total) + " 예약" : calDay > today ? "아직 오지 않은 날" : "기록 없음";
            double te = history.ToeicSeconds(calDay);
            Text("pickToeic").Text = te >= 60 ? "그중 토익 " + Ui.Span(te) : "";
            Text("pickToeic").Visibility = te >= 60 ? Visibility.Visible : Visibility.Collapsed;
            var list = Ui.Find<StackPanel>(win, "pickList");
            list.Children.Clear();
            if (booked)
                foreach (KeyValuePair<DateTime, double> x in session.Ahead()) AddRow(list, x.Key, x.Key.AddSeconds(x.Value), x.Value);
            foreach (Record r in history.Sessions(calDay))
            {
                if (r.Studied < 60) continue;
                AddRow(list, r.Start, r.End, r.Studied);
            }
            int n = history.Blocks(calDay).Count;
            Text("pickNote").Text = n > 0 ? "게임을 켜려다 " + n + "번 막혔어요" : "";
            Text("pickNote").Visibility = n > 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        static void AddRow(StackPanel list, DateTime from, DateTime to, double seconds)
        {
            var row = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            row.Children.Add(new TextBlock { Text = from.ToString("HH:mm") + " ~ " + to.ToString("HH:mm"), FontSize = 13, Foreground = Look.Ink });
            row.Children.Add(new TextBlock { Text = Ui.Span(seconds), FontSize = 13, Foreground = Look.Soft, HorizontalAlignment = HorizontalAlignment.Right });
            list.Children.Add(row);
        }

        void ShowHistory()
        {
            if (tabCalendar.IsChecked == true) ShowCalendar();
            DateTime today = History.DayOf(DateTime.Now), week = History.WeekOf(day);
            if (today != seenToday)
            {
                if (day == seenToday) { day = today; week = History.WeekOf(day); }
                seenToday = today;
            }
            double sum = 0;
            for (int i = 0; i < 7; i++) sum += history.Seconds(week.AddDays(i));
            bool now = week == History.WeekOf(today);
            weekTitle.Text = (now ? "이번 주 " : week.ToString("M월 d일") + "부터 ") + Ui.Span(sum);
            nextWeek.IsEnabled = !now;
            bars.Week = week;
            bars.Picked = day;
            bars.InvalidateVisual();

            double s = history.Seconds(day);
            dayTitle.Text = (day == today ? "오늘 " : Ui.Day(day) + " ") + Ui.Span(s);
            int n = history.Blocks(day).Count;
            double te = history.ToeicSeconds(day);
            string toe = te >= 60 ? "그중 토익 " + Ui.Span(te) + ". " : "";
            dayNote.Text = n > 0 || toe.Length > 0 ? toe + (n > 0 ? "게임을 켜려다 " + n + "번 막혔어요." : "") : "";
            strip.Day = day;
            strip.InvalidateVisual();
        }

        void Step()
        {
            double now = Native.Seconds();
            if (session.On && now - lastPolice >= 1)
            {
                lastPolice = now;
                try { if (session.Phase == Phase.Study) toeic.Tick(); else toeic.Stop(); session.Tick(); if (session.Phase != Phase.Study) toeic.Stop(); failure = ""; }
                catch (IOException) { failure = "기록 파일을 저장하지 못했어요."; }
                catch (UnauthorizedAccessException) { failure = "기록 파일을 저장하지 못했어요."; }
            }
            int sec = (int)Math.Floor(now);
            if (sec != lastSecond)
            {
                lastSecond = sec;
                toeic.Glance();
                if (session.On) { ShowRunning(); if (menu.Open && win.WindowState != WindowState.Minimized) menu.Show(); }
            }
            apps.Tick();
            if (!tidied && now - born > 60) { tidied = true; Updater.Tidy(); }
            if (now - lastTop >= 2) { lastTop = now; if (!session.On && mini.Visible) IdleMini(); mini.StayOnTop(); }
            if (now - lastFind >= 30 && !finding) FindGames();
            if (now - lastUpdate >= 3) { lastUpdate = now; CheckUpdate(); }
            int min = DateTime.Now.Minute;
            if (min != lastMinute)
            {
                lastMinute = min;
                if (!session.On && Mouse.Captured != dial) ShowLength();
                ShowHistory();
                menu.Minute();
            }
        }

        void StartClicked()
        {
            if (Whole(Chosen()) < 1) return;
            if (atLater.IsChecked == true)
            {
                double m = Remember();
                session.Plan(Begins(), m * Session.Unit, store.Parts, store.BreakMinutes * Session.Unit);
                After();
                return;
            }
            List<Found> on = blocker.Scan();
            if (on.Count == 0) { Begin(on); return; }
            var names = new List<string>();
            foreach (Found f in on) if (!names.Contains(f.Game)) names.Add(f.Game);
            sheets.AskRunning(names, delegate { Begin(blocker.Scan()); });
        }

        // 다음에 켰을 때도 같은 길이로 시작한다. 시계판으로 정했으면 5분 단위로 맞춘다.
        double Remember()
        {
            double m = Chosen();
            store.LastMinutes = fixedEnd == null ? minutes : Math.Max(Step5, Math.Min(Max, (int)Math.Round(m / Step5) * Step5));
            store.SaveSettings();
            return m;
        }

        void Begin(List<Found> on)
        {
            double m = Remember();
            session.Begin(m * Session.Unit, store.Parts, store.BreakMinutes * Session.Unit, on);
            After();
        }

        void After()
        {
            day = History.DayOf(DateTime.Now);
            blockedTick = phaseTick = -100;
            fixedEnd = null;
            minutes = store.LastMinutes;
            lastSecond = -1;
            Sync();
        }

        // 예약한 시각이 됐거나, 쉬는 시간이 시작되거나 끝났을 때
        void OnChanged(Phase p)
        {
            phaseTick = Native.Seconds();
            toeic.Stop();
            Sync();
            SystemSounds.Exclamation.Play();
        }

        // 공부 중에 열면 타이머는 작게 접어서 자리를 비켜 준다.
        void OpenToeic()
        {
            if (!Toeic.Launch()) return;
            if (session.On) win.WindowState = WindowState.Minimized;
        }

        void Update()
        {
            toeic.Stop();
            session.SaveForExit();
            if (!updater.Apply())
            {
                update.Content = "바꾸지 못했어요, 다시 시도";
                return;
            }
            Ending = true;       // 남은 시간은 새 버전이 이어받는다
            win.Close();
        }

        // 30초마다 뒤에서 다시 찾는다. 새로 깐 게임은 자동으로 목록에 들어간다.
        void FindGames()
        {
            finding = true;
            ThreadPool.QueueUserWorkItem(delegate
            {
                List<Rule> found = GameFinder.Find();
                win.Dispatcher.BeginInvoke(new Action(delegate
                {
                    finding = false;
                    lastFind = Native.Seconds();
                    if (sheets.Open) return;           // 목록을 보고 있을 때는 바꾸지 않는다
                    try { if (store.Merge(found)) CountRules(); }
                    catch (IOException) { }
                    catch (UnauthorizedAccessException) { }
                }));
            });
        }

        void CountRules()
        {
            int n = 0;
            foreach (Rule r in store.Rules) if (r.On) n++;
            rules.Content = n > 0 ? "막을 게임 " + n + "가지 보기" : "막을 게임을 골라 주세요";
        }

        void CheckUpdate()
        {
            bool had = updater.Ready != null;
            updater.Check();
            update.Visibility = updater.Ready != null ? Visibility.Visible : Visibility.Collapsed;
            if (!had && updater.Ready != null) { update.Content = "새 버전으로 다시 시작"; noticeTick = Native.Seconds(); }
        }

        void Quit()
        {
            if (!session.On) return;
            toeic.Stop();
            double did = session.Active ? session.Studied : 0;
            session.GiveUp();
            headline.Text = did >= 60 ? Ui.Span(did) + " 공부하고 멈췄어요" : "얼마나 공부할까요?";
            Sync();
        }

        void OnBlocked(string game)
        {
            blockedTick = Native.Seconds();
            ShowRunning();
            ShowHistory();
            // 접어 둔 상태면 작은 타이머에서만 알리고, 펼쳐져 있으면 창을 앞으로 꺼낸다.
            if (!mini.Visible) { tabTimer.IsChecked = true; ShowMenu(false); Restore(); }
        }

        void OnFinished()
        {
            headline.Text = Ui.Span(session.Total) + "을 다 채웠어요";
            if (sheets.Open) sheets.Close();
            tabTimer.IsChecked = true;
            ShowMenu(false);
            Sync();
            Restore();
            SystemSounds.Exclamation.Play();
        }

        // 공부 중이 아닐 때 작은 타이머에는 오늘 공부한 시간이 나온다.
        void IdleMini()
        {
            double s = history.Seconds(DateTime.Today);
            mini.Update(s >= 60 ? Ui.Span(s) : "시작 전", s >= 60 ? "오늘 공부한 시간" : "누르면 열려요", false, new List<Arc>());
        }

        // 접으면 언제나 작은 타이머가 뜬다.
        void Fold()
        {
            if (win.WindowState == WindowState.Minimized) { if (session.On) ShowRunning(); else IdleMini(); mini.Show(); }
            else
            {
                mini.Hide();
                ShowHistory();
                menu.Minute();
            }
        }

        void Restore()
        {
            mini.Hide();
            if (win.WindowState == WindowState.Minimized) win.WindowState = WindowState.Normal;
            win.Topmost = true;
            win.Topmost = false;
            win.Activate();
        }

        IntPtr Hook(IntPtr h, int msg, IntPtr w, IntPtr l, ref bool handled)
        {
            if (wake != 0 && msg == (int)wake) Restore();
            return IntPtr.Zero;
        }

        public bool Ending;      // 윈도우를 끄는 중

        void OnClosing(object o, CancelEventArgs e)
        {
            if (session.On && !Ending)
            {
                e.Cancel = true;
                win.WindowState = WindowState.Minimized;
                return;
            }
            toeic.Stop();
            session.SaveForExit();
        }
    }

    static class Program
    {
        [STAThread]
        static void Main(string[] args)
        {
            uint wake = Native.RegisterWindowMessage("StudyTimer.Wake");
            bool first;
            using (var one = new Mutex(true, "StudyTimer.OneAtATime", out first))
            {
                bool updated = args.Length > 0 && args[0] == "--updated";
                if (!first && updated)
                {
                    // 이전 버전이 꺼질 때까지 기다렸다가 이어받는다.
                    try { first = one.WaitOne(15000); }
                    catch (AbandonedMutexException) { first = true; }
                }
                if (!first && Updater.TakeOver())
                {
                    try { first = one.WaitOne(8000); }
                    catch (AbandonedMutexException) { first = true; }
                }
                if (!first)
                {
                    // 이미 켜져 있으면 그 창을 앞으로 꺼낸다.
                    Native.PostMessage(Native.HWND_BROADCAST, wake, IntPtr.Zero, IntPtr.Zero);
                    return;
                }
                Updater.CleanUp();
                var app = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
                app.Resources.MergedDictionaries.Add((ResourceDictionary)Ui.Load("styles.xaml"));
                var m = new Shell(wake);
                app.SessionEnding += delegate { m.Ending = true; };
                app.Run(m.Window);
                GC.KeepAlive(one);
            }
        }
    }
}
