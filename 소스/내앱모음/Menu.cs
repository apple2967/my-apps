using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using MyApps;

namespace StudyTimer
{
    // 첫 화면. 아래에서 앱을 고르면 배경과 그림이 바뀌고, 시작하기를 누르면 그 앱으로 넘어간다.
    class Menu
    {
        readonly Window win;
        readonly Apps apps;
        readonly Session session;
        readonly History history;
        readonly Toeic toeic;
        readonly Grid view;
        readonly StackPanel tiles, words, bars;
        readonly TextBlock title, line, more, note;
        readonly Button go, pill;
        readonly Scene scene = new Scene();
        readonly SolidColorBrush ground = new SolidColorBrush(Color.FromRgb(0x5C, 0xC6, 0x98));
        readonly List<RadioButton> buttons = new List<RadioButton>();
        string picked = Apps.SelfId, built = "";
        double opening = -100;

        public event Action Study;       // 공부 타이머로
        public event Action Away;        // 다른 앱을 열었다

        static readonly Dictionary<string, string> Colors = new Dictionary<string, string>
        {
            { "study-timer", "#5CC698" }, { "toeic", "#F5C152" }, { "tarkov", "#F3906A" }
        };

        public Menu(Window w, Apps a, Session s, History h, Toeic t)
        {
            win = w; apps = a; session = s; history = h; toeic = t;
            view = Ui.Find<Grid>(win, "menu");
            tiles = Ui.Find<StackPanel>(win, "menuTiles");
            words = Ui.Find<StackPanel>(win, "menuWords");
            bars = Ui.Find<StackPanel>(win, "menuBars");
            title = Ui.Find<TextBlock>(win, "menuTitle");
            line = Ui.Find<TextBlock>(win, "menuLine");
            more = Ui.Find<TextBlock>(win, "menuMore");
            note = Ui.Find<TextBlock>(win, "menuNote");
            go = Ui.Find<Button>(win, "menuGo");
            pill = Ui.Find<Button>(win, "menuStudy");
            Ui.Find<Border>(win, "stage").Background = ground;
            Ui.Find<Border>(win, "sceneHost").Child = scene;
            scene.Data = h;
            go.Click += delegate { Start(); };
            pill.Click += delegate { if (Study != null) Study(); };
            view.PreviewMouseWheel += delegate(object o, MouseWheelEventArgs e)
            {
                var v = Ui.Find<ScrollViewer>(win, "menuScroll");
                v.ScrollToHorizontalOffset(v.HorizontalOffset - e.Delta);
                e.Handled = true;
            };
            apps.Changed += delegate { Build(); Show(); };
            Build();
            Pick(picked, false);
        }

        public bool Open { get { return view.Visibility == Visibility.Visible; } }

        static bool Lively { get { return SystemParameters.ClientAreaAnimation; } }

        public void Enter()
        {
            view.BeginAnimation(UIElement.OpacityProperty, null);
            view.Opacity = 1;
            view.Visibility = Visibility.Visible;
            opening = -100;
            Show();
            scene.InvalidateVisual();
            if (Lively) view.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(160)));
            Keyboard.ClearFocus();
            win.Focus();
        }

        // 넘어갈 때는 메뉴가 걷히면서 뒤의 화면이 드러난다.
        public void Leave()
        {
            if (!Open) return;
            if (!Lively || !win.IsLoaded) { view.Visibility = Visibility.Collapsed; return; }
            view.IsHitTestVisible = false;
            var a = new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(200)) { EasingFunction = new QuadraticEase() };
            a.Completed += delegate { view.IsHitTestVisible = true; if (view.Opacity < 0.01) view.Visibility = Visibility.Collapsed; };
            view.BeginAnimation(UIElement.OpacityProperty, a);
        }

        AppInfo Now { get { return Feed.Find(apps.All, picked) ?? apps.All[0]; } }

        static ImageSource IconOf(AppInfo a)
        {
            try
            {
                string f = Feed.IconFile(a);
                Stream s = a.Id == Apps.SelfId ? Assembly.GetExecutingAssembly().GetManifestResourceStream("study.png") : f != null ? File.OpenRead(f) : null;
                if (s == null) return null;
                using (s)
                {
                    var b = new BitmapImage();
                    b.BeginInit();
                    b.CacheOption = BitmapCacheOption.OnLoad;
                    b.StreamSource = s;
                    b.EndInit();
                    b.Freeze();
                    return b;
                }
            }
            catch (IOException) { return null; }
            catch (NotSupportedException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
        }

        // 앱이 늘거나 그림이 도착했을 때만 다시 만든다.
        void Build()
        {
            string key = "";
            foreach (AppInfo a in apps.All) key += a.Id + "|" + a.Name + "|" + (Feed.IconFile(a) ?? "") + "\n";
            if (key == built) return;
            built = key;
            tiles.Children.Clear();
            buttons.Clear();
            foreach (AppInfo x in apps.All)
            {
                AppInfo a = x;
                var face = new StackPanel { Orientation = Orientation.Horizontal };
                ImageSource icon = IconOf(a);
                if (icon != null)
                {
                    var img = new Image { Source = icon, Width = 46, Height = 46 };
                    RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
                    face.Children.Add(img);
                }
                else
                {
                    var c = new Border { Width = 46, Height = 46, CornerRadius = new CornerRadius(23), Background = Look.Ink };
                    c.Child = new TextBlock { Text = a.Name.Substring(0, 1), FontSize = 19, FontWeight = FontWeights.Bold, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                    face.Children.Add(c);
                }
                face.Children.Add(new TextBlock { Text = a.Name, Width = 108, Margin = new Thickness(12, 0, 0, 0), TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center, LineHeight = 20 });
                var b = new RadioButton { Style = (Style)Application.Current.FindResource("Tile"), GroupName = "menu", Content = face, Tag = a.Id, IsChecked = a.Id == picked };
                AutomationProperties.SetName(b, a.Name);
                b.Checked += delegate { Pick(a.Id, true); };
                b.MouseDoubleClick += delegate { Start(); };
                buttons.Add(b);
                tiles.Children.Add(b);
            }
            if (Feed.Find(apps.All, picked) == null) picked = apps.All[0].Id;
        }

        void Pick(string id, bool lively)
        {
            bool same = id == picked && lively;
            picked = id;
            opening = -100;
            AppInfo a = Now;
            string hex = Regex.IsMatch(a.Color, "^#[0-9A-Fa-f]{6}$") ? a.Color : Colors.ContainsKey(a.Id) ? Colors[a.Id] : "#9CC7D8";
            var to = (Color)ColorConverter.ConvertFromString(hex);
            scene.Kind = a.Id;
            scene.Icon = IconOf(a);
            scene.InvalidateVisual();
            Show();
            if (!lively || same || !Lively) { ground.BeginAnimation(SolidColorBrush.ColorProperty, null); ground.Color = to; return; }
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            ground.BeginAnimation(SolidColorBrush.ColorProperty, new ColorAnimation(to, TimeSpan.FromMilliseconds(260)) { EasingFunction = ease });
            var move = new TranslateTransform();
            scene.RenderTransform = move;
            move.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(70, 0, TimeSpan.FromMilliseconds(320)) { EasingFunction = ease });
            scene.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(220)));
            words.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(220)));
        }

        // 왼쪽, 오른쪽 화살표로 고르고 Enter로 시작한다.
        public void Key(KeyEventArgs e)
        {
            if (e.Key == System.Windows.Input.Key.Enter && !(Keyboard.FocusedElement is System.Windows.Controls.Primitives.ButtonBase)) { Start(); e.Handled = true; return; }
            int d = e.Key == System.Windows.Input.Key.Left ? -1 : e.Key == System.Windows.Input.Key.Right ? 1 : 0;
            if (d == 0) return;
            int i = Math.Max(0, Math.Min(buttons.Count - 1, buttons.FindIndex(b => b.IsChecked == true) + d));
            buttons[i].IsChecked = true;
            buttons[i].BringIntoView();
            if (Keyboard.FocusedElement is RadioButton) buttons[i].Focus();
            e.Handled = true;
        }

        void Start()
        {
            AppInfo a = Now;
            if (a.Id == Apps.SelfId) { if (Study != null) Study(); return; }
            if (Native.Seconds() - opening < 2) return;        // 두 번 눌러 두 개가 열리지 않게
            if (!apps.Go(a)) return;
            opening = Native.Seconds();
            if (Away != null) Away();
        }

        public void Minute() { if (Open) { Show(); scene.InvalidateVisual(); } }

        public void Show()
        {
            AppInfo a = Now;
            string l = a.About, m = "", b = "시작하기";
            var goals = new List<Goal>();
            DateTime today = DateTime.Today, week = History.WeekOf(today);

            string studying = session.Phase == Phase.Study ? "공부 중 " + Ui.Countdown(session.Remaining) : session.Phase == Phase.Rest ? "쉬는 중"
                : session.Phase == Phase.Wait ? Ui.When(session.StartAt) + " 시작 예약" : "";
            pill.Content = studying;
            pill.Visibility = studying.Length > 0 && a.Id != Apps.SelfId ? Visibility.Visible : Visibility.Collapsed;
            note.Text = apps.Note;

            if (a.Id == Apps.SelfId)
            {
                double s = history.Seconds(today), w = 0;
                for (int i = 0; i < 7; i++) w += history.Seconds(week.AddDays(i));
                l = studying.Length > 0 ? studying : s >= 60 ? "오늘 " + Ui.Span(s) + " 공부했어요" : "오늘은 아직 시작 전이에요";
                m = studying.Length > 0 && session.Phase != Phase.Rest ? Ui.When(session.End) + "에 끝나요" : w >= 60 ? "이번 주 " + Ui.Span(w) : "";
                if (studying.Length > 0) b = "타이머로 가기";
            }
            else if (a.Kind == "exe")
            {
                int p = apps.Percent(a);
                string path = Feed.Where(a);
                if (path == null) b = p >= 0 ? "받는 중 " + p + "%" : "받기";
                else m = Feed.VersionOf(path).ToString(2) + " 버전" + (p >= 0 ? ", 새 버전 받는 중 " + p + "%" : "");
            }
            else if (a.Id == "toeic")
            {
                double w = 0;
                for (int i = 0; i < 7; i++) w += history.ToeicSeconds(week.AddDays(i));
                if (w >= 60) m = "이번 주 " + Ui.Span(w) + " 공부했어요";
                goals = toeic.Goals();
            }
            if (apps.Problem(a).Length > 0) m = apps.Problem(a);

            title.Text = a.Name;
            line.Text = l;
            more.Text = m;
            more.Visibility = m.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            go.Content = b;
            go.IsEnabled = !b.StartsWith("받는 중");
            Bars(goals);
        }

        string drawn = "";
        void Bars(List<Goal> goals)
        {
            string key = "";
            foreach (Goal g in goals) key += g + ";";
            if (key == drawn) return;
            drawn = key;
            bars.Children.Clear();
            foreach (Goal g in goals)
            {
                var row = new Grid { Width = 264, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 10) };
                row.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                row.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                row.Children.Add(new TextBlock { Text = g.Name, FontSize = 14, FontWeight = FontWeights.SemiBold, Foreground = Look.Ink });
                row.Children.Add(new TextBlock { Text = g.Done + " / " + g.All, FontSize = 14, Foreground = Look.Ink, HorizontalAlignment = HorizontalAlignment.Right });
                var track = new Border { Height = 8, CornerRadius = new CornerRadius(4), Background = new SolidColorBrush(Color.FromArgb(0x80, 255, 255, 255)), Margin = new Thickness(0, 5, 0, 0) };
                double w = 264.0 * Math.Min(1, (double)g.Done / g.All);
                if (w > 0) track.Child = new Border { CornerRadius = new CornerRadius(4), Background = Look.Ink, HorizontalAlignment = HorizontalAlignment.Left, Width = Math.Max(8, w) };
                Grid.SetRow(track, 1);
                row.Children.Add(track);
                bars.Children.Add(row);
            }
        }
    }
}
