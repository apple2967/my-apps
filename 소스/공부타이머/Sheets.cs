using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace StudyTimer
{
    // 창 안에 떠오르는 카드들 (막을 게임, 프로그램 고르기, 확인)
    class Sheets
    {
        readonly Grid veil;
        readonly Border sheet;
        readonly Store store;
        readonly Session session;
        readonly DispatcherTimer timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
        Action tick;
        public event Action Closed;

        public Sheets(Grid v, Border s, Store st, Session se)
        {
            veil = v;
            sheet = s;
            store = st;
            session = se;
            System.Windows.Input.KeyboardNavigation.SetTabNavigation(sheet, System.Windows.Input.KeyboardNavigationMode.Cycle);
            timer.Tick += delegate { if (tick != null) tick(); };
        }

        public bool Open { get { return veil.Visibility == Visibility.Visible; } }

        public void Close()
        {
            tick = null;
            timer.Stop();
            sheet.Child = null;
            veil.Visibility = Visibility.Collapsed;
            if (Closed != null) Closed();
        }

        void Show(UIElement content, UIElement focus)
        {
            sheet.Child = content;
            veil.Visibility = Visibility.Visible;
            veil.UpdateLayout();
            if (focus != null) focus.Focus();
        }

        static Style S(string key) { return (Style)Application.Current.FindResource(key); }

        static TextBlock T(string s, double size, bool bold, Brush b)
        {
            return new TextBlock { Text = s, FontSize = size, FontWeight = bold ? FontWeights.Bold : FontWeights.Normal, Foreground = b, TextWrapping = TextWrapping.Wrap };
        }

        static Button B(string text, string style, Action click)
        {
            var b = new Button { Content = text, Style = S(style), Height = 46 };
            b.Click += delegate { click(); };
            return b;
        }

        static Grid Pair(Button a, Button b)
        {
            var g = new Grid { Margin = new Thickness(0, 24, 0, 0) };
            g.ColumnDefinitions.Add(new ColumnDefinition());
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.35, GridUnitType.Star) });
            Grid.SetColumn(b, 2);
            g.Children.Add(a);
            g.Children.Add(b);
            return g;
        }

        // 게임이 켜져 있을 때 시작하면 먼저 물어본다.
        public void AskRunning(List<string> games, Action yes)
        {
            var p = new StackPanel { Width = 380 };
            p.Children.Add(T("게임이 켜져 있어요", 21, true, Look.Ink));
            p.Children.Add(new TextBlock { Text = string.Join(", ", games.ToArray()), FontSize = 15, FontWeight = FontWeights.SemiBold, Foreground = Look.Focus, Margin = new Thickness(0, 8, 0, 0), TextWrapping = TextWrapping.Wrap });
            TextBlock d = T("시작하면 " + Session.GraceSeconds + "초 뒤에 꺼지니 그 전에 저장하세요.\n게임이 한창이면 취소하고 끝난 뒤에 시작하세요.", 14.5, false, Look.Soft);
            d.Margin = new Thickness(0, 12, 0, 0);
            d.LineHeight = 22;
            p.Children.Add(d);
            Button go = B(Session.GraceSeconds + "초 뒤에 끄고 시작", "Main", delegate { Close(); yes(); });
            p.Children.Add(Pair(B("취소", "Soft2", Close), go));
            Show(p, go);
        }

        // 밥 먹거나 쉴 때. 정한 시간이 지나면 저절로 이어지고, 0이면 직접 돌아올 때까지 쉰다.
        public void AskRest(Action<int> go)
        {
            var p = new StackPanel { Width = 380 };
            p.Children.Add(T("얼마나 쉴까요?", 21, true, Look.Ink));
            TextBlock d = T("쉬는 동안 공부 시간은 멈추고, 게임은 계속 막혀 있어요.\n정한 시간이 지나면 공부가 자동으로 이어져요.", 14.5, false, Look.Soft);
            d.Margin = new Thickness(0, 10, 0, 18);
            d.LineHeight = 22;
            p.Children.Add(d);
            var g = new System.Windows.Controls.Primitives.UniformGrid { Rows = 1, Margin = new Thickness(-4, 0, -4, 0) };
            foreach (int m in new[] { 10, 30, 60 })
            {
                int me = m;
                Button b = B(m < 60 ? m + "분" : "1시간", "Soft2", delegate { Close(); go(me); });
                b.Margin = new Thickness(4, 0, 4, 0);
                g.Children.Add(b);
            }
            p.Children.Add(g);
            Button open = B("돌아와서 직접 누를게요", "Soft2", delegate { Close(); go(0); });
            open.Margin = new Thickness(0, 8, 0, 0);
            p.Children.Add(open);
            Button no = B("계속 공부하기", "Quiet", Close);
            no.Margin = new Thickness(0, 8, 0, 0);
            p.Children.Add(no);
            Show(p, no);
        }

        // 충동적으로 그만두지 않게 잠깐 기다리게 한다.
        public void AskQuit(Action yes)
        {
            double until = Native.Seconds() + Session.GiveUpSeconds;
            var p = new StackPanel { Width = 380 };
            TextBlock head = T("", 21, true, Look.Ink);
            p.Children.Add(head);
            TextBlock d = T("그만두려면 " + Session.GiveUpSeconds + "초를 기다려야 해요.\n기다리는 동안에도 게임은 막혀 있어요.", 14.5, false, Look.Soft);
            d.Margin = new Thickness(0, 10, 0, 0);
            d.LineHeight = 22;
            p.Children.Add(d);
            Button quit = B("", "Soft2", delegate { Close(); yes(); }), stay = B("계속 공부하기", "Main", Close);
            p.Children.Add(Pair(quit, stay));
            tick = delegate
            {
                if (!session.Active) { Close(); return; }
                int left = (int)Math.Ceiling(until - Native.Seconds());
                head.Text = Ui.Countdown(session.Remaining) + " 남았어요";
                quit.IsEnabled = left <= 0;
                quit.Content = left > 0 ? left + "초 뒤에 가능" : "그만두기";
            };
            tick();
            timer.Start();
            Show(p, stay);
        }

        string note = "";

        public void Rules()
        {
            store.Merge(GameFinder.Find());
            note = store.NewGames.Length > 0 ? "새로 찾았어요: " + store.NewGames : "";
            store.NewGames = "";
            BuildRules(null);
        }

        void BuildRules(Rule reveal)
        {
            bool locked = session.Active;
            var p = new StackPanel { Width = 460 };
            p.Children.Add(T("내 게임 " + store.Rules.Count + "가지", 21, true, Look.Ink));
            TextBlock sub = T(note.Length > 0 ? note : store.Rules.Count == 0 ? "찾은 게임이 없어요. 게임을 켠 다음 아래에서 추가하세요." : locked ? "공부 중에는 추가만 할 수 있어요." : "이 컴퓨터에서 찾은 게임이에요. 새로 깔아도 알아서 들어와요.", 14, false, note.Length > 0 ? Look.Focus : Look.Soft);
            sub.Margin = new Thickness(0, 4, 0, 12);
            p.Children.Add(sub);

            var rows = new StackPanel();
            FrameworkElement target = null;
            foreach (Rule r in store.Rules)
            {
                FrameworkElement row = Row(r, locked, sub);
                rows.Children.Add(row);
                if (r == reveal) target = row;
            }
            var scroll = new ScrollViewer { Content = rows, Height = 330, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Margin = new Thickness(0, 0, -12, 0), Focusable = false };
            p.Children.Add(scroll);

            var g = new Grid { Margin = new Thickness(0, 16, 0, 0) };
            for (int i = 0; i < 5; i++) g.ColumnDefinitions.Add(new ColumnDefinition { Width = i % 2 == 1 ? new GridLength(8) : new GridLength(i == 0 ? 1.7 : 1, GridUnitType.Star) });
            Button a = B("켜져 있는 프로그램에서 추가", "Soft2", Pick), b = B("파일에서 추가", "Soft2", FromFile), c = B("완료", "Main", Close);
            a.Padding = b.Padding = c.Padding = new Thickness(6, 0, 6, 0);
            Grid.SetColumn(b, 2);
            Grid.SetColumn(c, 4);
            g.Children.Add(a);
            g.Children.Add(b);
            g.Children.Add(c);
            p.Children.Add(g);
            Show(p, c);
            if (target != null) target.BringIntoView();
        }

        FrameworkElement Row(Rule r, bool locked, TextBlock sub)
        {
            var g = new Grid { MinHeight = 54, Margin = new Thickness(0, 0, 18, 0) };
            g.ColumnDefinitions.Add(new ColumnDefinition());
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var t = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            t.Children.Add(new TextBlock { Text = r.Name, FontSize = 15, FontWeight = FontWeights.SemiBold, Foreground = Look.Ink, TextTrimming = TextTrimming.CharacterEllipsis });
            t.Children.Add(new TextBlock { Text = r.Source, FontSize = 12.5, Foreground = Look.Soft, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 1, 12, 0) });
            g.Children.Add(t);
            if (r.Custom && !locked)
            {
                Button x = B("빼기", "Quiet", delegate { store.Rules.Remove(r); store.SaveSettings(); note = "목록에서 뺐어요: " + r.Name; BuildRules(null); });
                x.Height = 34;
                x.Padding = new Thickness(12, 0, 12, 0);
                x.Margin = new Thickness(0, 0, 8, 0);
                Grid.SetColumn(x, 1);
                g.Children.Add(x);
            }
            var s = new CheckBox { Style = S("Switch"), IsChecked = r.On, VerticalAlignment = VerticalAlignment.Center, IsEnabled = !(locked && r.On) };
            AutomationProperties.SetName(s, r.Name + " 막기");
            s.Click += delegate
            {
                store.Turn(r, s.IsChecked == true);
                if (locked) s.IsEnabled = !r.On;
            };
            Grid.SetColumn(s, 2);
            g.Children.Add(s);
            var line = new Border { BorderBrush = Look.Line, BorderThickness = new Thickness(0, 0, 0, 1), Child = g };
            return line;
        }

        void AddExe(string name, string exe, string path)
        {
            string self = Path.GetFileName(System.Reflection.Assembly.GetExecutingAssembly().Location);
            if (Blocker.IsProtected(exe, path) || string.Equals(exe, self, StringComparison.OrdinalIgnoreCase))
            {
                note = "윈도우나 이 타이머가 쓰는 파일이라 막을 수 없어요: " + exe;
                BuildRules(null);
                return;
            }
            foreach (Rule r in store.Rules)
                if (GameFinder.Match(r, exe, path))
                {
                    store.Turn(r, true);
                    note = "이미 있는 게임이라 켜기만 했어요: " + r.Name;
                    BuildRules(r);
                    return;
                }
            var made = new Rule { Id = "custom:" + exe.ToLowerInvariant(), Name = name, Exes = new[] { exe }, Source = exe, Custom = true };
            store.AddRule(made);
            note = "추가했어요: " + name;
            BuildRules(made);
        }

        void FromFile()
        {
            var d = new Microsoft.Win32.OpenFileDialog { Title = "막을 게임의 실행 파일 고르기", Filter = "실행 파일 (*.exe)|*.exe", DereferenceLinks = true };
            if (d.ShowDialog(Window.GetWindow(veil)) == true) AddExe(NameOf(d.FileName), Path.GetFileName(d.FileName), d.FileName);
        }

        static string NameOf(string path)
        {
            string plain = Path.GetFileNameWithoutExtension(path);
            try
            {
                string d = FileVersionInfo.GetVersionInfo(path).FileDescription;
                return string.IsNullOrEmpty(d) || d.Trim().Length == 0 ? plain : d.Trim();
            }
            catch (IOException) { return plain; }
            catch (ArgumentException) { return plain; }
        }

        class Prog { public string Name, Exe, Path; }

        static List<Prog> Programs()
        {
            var res = new List<Prog>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            int self = Process.GetCurrentProcess().Id;
            foreach (Process p in Process.GetProcesses())
                using (p)
                {
                    try
                    {
                        if (p.Id == self || p.MainWindowHandle == IntPtr.Zero || p.MainWindowTitle.Length == 0) continue;
                        string path = Native.PathOf(p.Id);
                        if (path.Length == 0) continue;
                        string exe = Path.GetFileName(path);
                        if (Blocker.IsProtected(exe, path) || !seen.Add(exe)) continue;
                        res.Add(new Prog { Name = NameOf(path), Exe = exe, Path = path });
                    }
                    catch (InvalidOperationException) { }
                    catch (Win32Exception) { }
                }
            res.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.CurrentCulture));
            return res;
        }

        void Pick()
        {
            List<Prog> list = Programs();
            Prog picked = null;
            var p = new StackPanel { Width = 420 };
            p.Children.Add(T("켜져 있는 프로그램", 21, true, Look.Ink));
            TextBlock sub = T(list.Count > 0 ? "막을 게임을 고르세요." : "켜져 있는 게임이 없어요. 게임을 켠 다음 다시 열어 보세요.", 14, false, Look.Soft);
            sub.Margin = new Thickness(0, 4, 0, 12);
            p.Children.Add(sub);
            Button ok = B("막을 게임에 추가", "Main", delegate { AddExe(picked.Name, picked.Exe, picked.Path); });
            ok.IsEnabled = false;
            var rows = new StackPanel();
            foreach (Prog it in list)
            {
                Prog me = it;
                var t = new StackPanel();
                t.Children.Add(new TextBlock { Text = me.Name, FontSize = 15, FontWeight = FontWeights.SemiBold, Foreground = Look.Ink, TextTrimming = TextTrimming.CharacterEllipsis });
                t.Children.Add(new TextBlock { Text = me.Exe, FontSize = 12.5, Foreground = Look.Soft });
                var r = new RadioButton { Style = S("Pick"), Content = t, GroupName = "pick", Margin = new Thickness(0, 0, 14, 2) };
                r.Checked += delegate { picked = me; ok.IsEnabled = true; };
                rows.Children.Add(r);
            }
            p.Children.Add(new ScrollViewer { Content = rows, Height = 290, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Margin = new Thickness(0, 0, -12, 0), Focusable = false });
            Grid g = Pair(B("뒤로", "Soft2", delegate { BuildRules(null); }), ok);
            g.Margin = new Thickness(0, 16, 0, 0);
            p.Children.Add(g);
            Show(p, g.Children[0]);
        }
    }
}
