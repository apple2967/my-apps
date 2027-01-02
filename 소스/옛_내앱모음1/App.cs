using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.Versioning;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

[assembly: AssemblyTitle("내 앱 모음")]
[assembly: AssemblyProduct("내 앱 모음")]
[assembly: AssemblyDescription("내가 만든 앱을 받고, 열고, 새 버전으로 바꿔 주는 앱")]
[assembly: AssemblyVersion("1.2.0.0")]
[assembly: AssemblyFileVersion("1.2.0.0")]
[assembly: TargetFramework(".NETFramework,Version=v4.8", FrameworkDisplayName = ".NET Framework 4.8")]

namespace MyApps
{
    class Hub
    {
#if TEST
        const int Every = 5;
#else
        const int Every = 120;       // 켜져 있는 동안 2분마다 확인
#endif
        public static readonly string Self = Assembly.GetExecutingAssembly().Location;
        static readonly Version Mine = Assembly.GetExecutingAssembly().GetName().Version;
        static readonly string Got = Path.Combine(Feed.Dir, "받은 파일");

        readonly Window win;
        readonly StackPanel list;
        readonly TextBlock note, empty;
        readonly Button renew, again;
        readonly List<Row> rows = new List<Row>();
        readonly DispatcherTimer timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(Every) };
        readonly uint wake;
        bool busy;
        string fresh;                // 받아 둔 내 앱 모음 새 버전
        AppInfo freshInfo;

        public Window Window { get { return win; } }

        public static object Load(string name)
        {
            using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream(name)) return XamlReader.Load(s);
        }

        static T Find<T>(FrameworkElement e, string name) where T : class
        {
            var x = e.FindName(name) as T;
            if (x == null) throw new InvalidOperationException("화면 요소가 없어요: " + name);
            return x;
        }

        public Hub(uint wakeMessage)
        {
            wake = wakeMessage;
            win = (Window)Load("main.xaml");
            win.FontFamily = Font();
            using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("app.ico"))
                win.Icon = BitmapFrame.Create(s, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
            list = Find<StackPanel>(win, "list");
            note = Find<TextBlock>(win, "note");
            empty = Find<TextBlock>(win, "empty");
            renew = Find<Button>(win, "renew");
            again = Find<Button>(win, "again");
            Find<Button>(win, "close").Click += delegate { win.Close(); };
            Find<Button>(win, "fold").Click += delegate { win.WindowState = WindowState.Minimized; };
            Find<Grid>(win, "bar").MouseLeftButtonDown += delegate(object o, MouseButtonEventArgs e) { if (e.ButtonState == MouseButtonState.Pressed) win.DragMove(); };
            again.Click += delegate { Check(); };
            renew.Click += delegate { Renew(); };
            timer.Tick += delegate { Check(); };
            win.Activated += delegate { ShowAll(); };
            win.SourceInitialized += delegate { HwndSource.FromHwnd(new WindowInteropHelper(win).Handle).AddHook(Hook); };
            win.Loaded += delegate { Check(); timer.Start(); };
            Fill(Feed.Cached());
        }

        static FontFamily Font()
        {
            string to = Path.Combine(Feed.Dir, "fonts");
            try
            {
                Directory.CreateDirectory(to);
                foreach (string f in new[] { "Pretendard-Regular.ttf", "Pretendard-SemiBold.ttf" })
                    using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream(f))
                    {
                        string path = Path.Combine(to, f);
                        if (File.Exists(path) && new FileInfo(path).Length == s.Length) continue;
                        using (FileStream o = File.Create(path)) s.CopyTo(o);
                    }
                return new FontFamily(new Uri(to + "\\"), "./#Pretendard, Malgun Gothic");
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            return new FontFamily("Malgun Gothic");
        }

        Row Get(string id)
        {
            foreach (Row r in rows) if (r.Id == id) return r;
            return null;
        }

        void Fill(List<AppInfo> all)
        {
            var now = new List<Row>();
            foreach (AppInfo a in all)
            {
                if (a.Kind == "hub") continue;
                Row r = Get(a.Id) ?? new Row(a, Act);
                r.Info = a;
                now.Add(r);
            }
            rows.Clear();
            rows.AddRange(now);
            list.Children.Clear();
            foreach (Row r in rows) list.Children.Add(r.View);
            ShowAll();
        }

        void ShowAll()
        {
            foreach (Row r in rows) r.Show();
            empty.Visibility = rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        void Run(ThreadStart work) { ThreadPool.QueueUserWorkItem(delegate { work(); }); }
        void OnScreen(Action a) { win.Dispatcher.BeginInvoke(a); }

        // 목록을 새로 보고, 깔려 있는 앱은 새 버전을 바로 받아서 넣는다.
        void Check()
        {
            if (busy) return;
            busy = true;
            again.IsEnabled = false;
            note.Text = "확인하는 중";
            if (rows.Count == 0) empty.Text = "앱 목록을 가져오는 중이에요";
            Run(delegate
            {
                Feed.Forged = false;
                List<AppInfo> all = Feed.Fetch();
                OnScreen(delegate
                {
                    if (all != null) { foreach (Row r in rows) r.Problem = ""; Fill(all); }
                    else empty.Text = Feed.Forged ? "앱 목록의 서명이 맞지 않아서 쓰지 않았어요.\n누가 GitHub의 목록을 바꿨을 수 있어요."
                        : "앱 목록을 가져오지 못했어요.\n인터넷 연결을 보고 다시 확인을 눌러 주세요.";
                    note.Text = all != null ? DateTime.Now.ToString("HH:mm", CultureInfo.InvariantCulture) + "에 확인했어요" : Feed.Forged ? "목록 서명이 달라 업데이트를 멈췄어요" : "인터넷에서 확인하지 못했어요";
                });
                if (all != null)
                {
                    bool drew = false;
                    foreach (AppInfo a in all) drew |= Feed.FetchIcon(a);
                    if (drew) OnScreen(ShowAll);
                    foreach (AppInfo a in all)
                    {
                        if (a.Kind == "exe")
                        {
                            string path = Feed.Where(a);
                            if (path != null && a.Version > Feed.VersionOf(path)) Bring(a, path);
                        }
                        else if (a.Kind == "hub" && a.Internal == "MyApps" && a.Version > Mine && fresh == null)
                        {
                            string f = Feed.Download(a, Got, null);
                            if (f != null) OnScreen(delegate { fresh = f; freshInfo = a; renew.Visibility = Visibility.Visible; note.Text = "내 앱 모음 " + a.VersionText + " 준비됨"; });
                        }
                    }
                }
                OnScreen(delegate { busy = false; again.IsEnabled = true; });
            });
        }

        // 받아서 제자리에 넣는다. 켜져 있으면 그 앱의 업데이트 폴더에 두고, 바꾸는 건 그 앱의 버튼에 맡긴다.
        void Bring(AppInfo a, string path)
        {
            string wait = path == null ? null : Path.Combine(Path.GetDirectoryName(path), "업데이트");
            if (wait != null && Native.Running(path) && File.Exists(Path.Combine(wait, a.Id + "-" + a.VersionText + ".exe"))) return;
            OnScreen(delegate { Row r = Get(a.Id); if (r != null) { r.Percent = 0; r.Problem = ""; r.Show(); } });
            string f = Feed.Download(a, Got, delegate(int p) { OnScreen(delegate { Row r = Get(a.Id); if (r != null) { r.Percent = p; r.Show(); } }); });
            string problem = "";
            if (f == null) problem = path == null ? "받지 못했어요. 다시 눌러 주세요" : "새 버전을 받지 못했어요. 잠시 뒤 다시 받을게요";
            else if (path != null && Native.Running(path))
            {
                if (!Hand(f, wait)) problem = "앱 폴더에 넣지 못했어요";
            }
            else
            {
                string to = path ?? Feed.Home(a);
                if (Swap.Put(f, to)) { Swap.CleanOld(to); Feed.SetWhere(a.Id, to); }
                else problem = "새 버전으로 바꾸지 못했어요";
            }
            OnScreen(delegate { Row r = Get(a.Id); if (r != null) { r.Percent = -1; r.Problem = problem; r.Show(); } });
        }

        // 다 옮겨진 다음에만 .exe 이름이 되게 한다.
        static bool Hand(string f, string dir)
        {
            string part = Path.Combine(dir, Path.GetFileNameWithoutExtension(f) + "-hub.part"), to = Path.Combine(dir, Path.GetFileName(f));
            try
            {
                Directory.CreateDirectory(dir);
                if (!File.Exists(to)) { File.Copy(f, part, true); File.Move(part, to); }
                Feed.Remove(f);
                return true;
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            Feed.Remove(part);
            return File.Exists(to);
        }

        void Act(Row r)
        {
            if (r.Info.Kind == "web") { Open(Feed.Shortcut(r.Info.Name) ?? r.Info.Url, null, r); return; }
            string path = Feed.Where(r.Info);
            if (path != null) { Open(path, Path.GetDirectoryName(path), r); return; }
            if (r.Percent >= 0) return;
            r.Percent = 0;
            r.Show();
            AppInfo a = r.Info;
            Run(delegate { Bring(a, null); });
        }

        void Open(string what, string dir, Row r)
        {
            r.Problem = "";
            try
            {
                var p = new ProcessStartInfo(what) { UseShellExecute = true };
                if (dir != null) p.WorkingDirectory = dir;
                using (Process.Start(p)) { }
            }
            catch (Win32Exception e) { if (e.NativeErrorCode != 1223) r.Problem = "열지 못했어요. 백신이 막았는지 확인해 주세요"; }   // 1223: 권한 창에서 아니요
            catch (FileNotFoundException) { r.Problem = "파일이 없어졌어요. 백신 기록을 확인해 주세요"; }
            r.Show();
        }

        void Renew()
        {
            if (fresh == null) return;
            bool put = false, wrong = false;
            try
            {
                put = Swap.Put(fresh, Self);
                // 켜기 직전에 붙잡은 채로 다시 확인한다.
                if (put)
                    using (FileStream h = Feed.Hold(Self, freshInfo))
                        if (h != null)
                        {
                            using (Process.Start(new ProcessStartInfo(Self, "--updated") { UseShellExecute = false })) { }
                            win.Close();
                            return;
                        }
                wrong = put;
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            catch (Win32Exception) { }
            if (put) Swap.Undo(fresh, Self);
            if (wrong)
            {
                // 그사이 바뀐 파일은 버리고 다시 받는다.
                Feed.Remove(fresh);
                fresh = null;
                renew.Visibility = Visibility.Collapsed;
                Check();
                return;
            }
            renew.Content = "바꾸지 못했어요, 다시 시도";
        }

        IntPtr Hook(IntPtr h, int msg, IntPtr w, IntPtr l, ref bool handled)
        {
            if (wake != 0 && msg == (int)wake)
            {
                if (win.WindowState == WindowState.Minimized) win.WindowState = WindowState.Normal;
                win.Topmost = true;
                win.Topmost = false;
                win.Activate();
            }
            return IntPtr.Zero;
        }
    }

    static class Program
    {
        [STAThread]
        static void Main(string[] args)
        {
            uint wake = Native.RegisterWindowMessage("MyApps.Wake");
            bool first;
            using (var one = new Mutex(true, "MyApps.OneAtATime", out first))
            {
                if (!first && args.Length > 0 && args[0] == "--updated")
                {
                    try { first = one.WaitOne(15000); }
                    catch (AbandonedMutexException) { first = true; }
                }
                if (!first)
                {
                    Native.PostMessage(new IntPtr(0xffff), wake, IntPtr.Zero, IntPtr.Zero);
                    return;
                }
                Swap.CleanOld(Hub.Self);
                var app = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
                app.Resources.MergedDictionaries.Add((ResourceDictionary)Hub.Load("styles.xaml"));
                app.Run(new Hub(wake).Window);
                GC.KeepAlive(one);
            }
        }
    }
}
