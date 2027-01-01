using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using MyApps;

namespace StudyTimer
{
    // 토익 한 달 훈련장과 연결. 그 앱의 창을 보고 있는 동안을 토익 시간으로 센다.
    // 창 이름으로 알아보기 때문에 PC 앱, 크롬, 나중에 만들 새 앱에서 모두 된다.
    class Toeic
    {
        public const string Title = "토익 한 달 훈련장";
        const string Url = "https://claude.ai/artifact/NuRqX4hBnM5Kjs7najLMkJ";
        const double IdleLimit = 300;     // 5분 넘게 손을 안 대면 세지 않는다
        const double Chunk = 300;         // 5분마다 나눠 저장해서 갑자기 꺼져도 덜 잃는다

        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowTextW(IntPtr h, StringBuilder s, int max);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [StructLayout(LayoutKind.Sequential)] struct LASTINPUTINFO { public uint cbSize; public uint dwTime; }
        [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref LASTINPUTINFO i);

        readonly Store store;
        readonly uint self = (uint)Process.GetCurrentProcess().Id;
        DateTime from, to;
        bool on;

        public Toeic(Store s) { store = s; }

        public bool Now { get { return on; } }
        public Record Live { get { return on ? new Record { Start = from, End = to } : null; } }

        static double Idle()
        {
            var i = new LASTINPUTINFO { cbSize = 8 };
            if (!GetLastInputInfo(ref i)) return 0;
            return unchecked((uint)Environment.TickCount - i.dwTime) / 1000.0;
        }

        bool Looking()
        {
            IntPtr h = GetForegroundWindow();
            if (h == IntPtr.Zero) return false;
            uint pid;
            GetWindowThreadProcessId(h, out pid);
            if (pid == self) return false;
            var s = new StringBuilder(512);
            GetWindowTextW(h, s, s.Capacity);
            return s.ToString().IndexOf(Title, StringComparison.OrdinalIgnoreCase) >= 0 && Idle() < IdleLimit;
        }

        // 공부 중일 때 1초마다 부른다.
        public void Tick()
        {
            DateTime now = DateTime.Now;
            if (Looking())
            {
                if (on && (now - to).TotalSeconds > 5) Stop();       // PC가 잠들었다 깨어난 경우
                if (!on) { on = true; from = now; }
                to = now;
                if ((to - from).TotalSeconds >= Chunk) { Stop(); on = true; from = to = now; }
            }
            else Stop();
        }

        public void Stop()
        {
            if (!on) return;
            on = false;
            store.AddToeic(from, to);
        }

        // 토익 앱 주소가 바뀌면 목록만 고치면 되게, 받아 둔 목록의 주소를 먼저 쓴다.
        static string Link()
        {
            AppInfo a = Feed.Find(Feed.Cached(), "toeic");
            return a != null && a.Kind == "web" ? a.Url : Url;
        }

        // 설치한 앱이 있으면 그걸로, 없으면 브라우저로 연다.
        // 탐색기에 맡겨서 여는 이유: 타이머의 관리자 권한이 토익 앱에 옮겨 가지 않게 하려고.
        public static bool Launch()
        {
            try
            {
                using (Process.Start("explorer.exe", "\"" + (Feed.Shortcut(Title) ?? Link()) + "\"")) { }
                return true;
            }
            catch (Win32Exception) { return false; }
        }
    }

    // 새 버전으로 바꾸기. "업데이트" 폴더에 더 높은 버전이 들어오면 알아챈다.
    class Updater
    {
        static readonly string Self = System.Reflection.Assembly.GetExecutingAssembly().Location;
        static readonly Version Mine = System.Reflection.Assembly.GetExecutingAssembly().GetName().Version;
        readonly string dir = Path.Combine(Path.GetDirectoryName(Self), "업데이트");
        long lastSize = -1;
        public Version Ready;

        public static string VersionText { get { return Mine.Major + "." + Mine.Minor; } }

        // 이전 버전이 켜져 있으면 끄고 자리를 넘겨받는다. 폴더나 파일 이름이 달라도 알아본다.
        // 남은 시간과 기록은 파일에 저장돼 있어서 이어진다. 같은 버전이나 더 새 버전이면 그대로 둔다.
        public static bool TakeOver()
        {
            bool any = false;
            int self = Process.GetCurrentProcess().Id;
            foreach (System.Collections.Generic.KeyValuePair<int, string> p in Native.Processes())
            {
                if (p.Key == self) continue;
                string path = Native.PathOf(p.Key);
                if (path.Length == 0 || !path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) continue;
                try
                {
                    FileVersionInfo v = FileVersionInfo.GetVersionInfo(path);
                    Version ver;
                    if (v.InternalName != "StudyTimer" || !Version.TryParse(v.FileVersion, out ver) || ver >= Mine) continue;
                    using (Process old = Process.GetProcessById(p.Key))
                    {
                        old.Kill();
                        old.WaitForExit(5000);
                        any = true;
                    }
                }
                catch (IOException) { }
                catch (ArgumentException) { }
                catch (InvalidOperationException) { }
                catch (Win32Exception) { }
            }
            return any;
        }

        public Updater()
        {
            try { Directory.CreateDirectory(dir); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            Feed.SetWhere(Id, Self);
        }

        const string Id = "study-timer";
#if TEST
        const double First = 3, Every = 6;
#else
        const double First = 10, Every = 300;
#endif
        double next = Native.Seconds() + First;
        volatile bool asking;

        // 5분마다 인터넷의 목록을 보고, 새 버전이 있으면 업데이트 폴더에 받아 둔다. 그다음은 Check가 알아본다.
        void Ask()
        {
            if (asking || Ready != null || Native.Seconds() < next) return;
            asking = true;
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    AppInfo a = Feed.Find(Feed.Fetch(), Id);
                    if (a != null && a.Kind == "exe" && a.Internal == "StudyTimer" && a.Version > Mine) Feed.Download(a, dir, null);
                }
                finally { next = Native.Seconds() + Every; asking = false; }
            });
        }

        // 여러 개가 있으면 가장 높은 버전
        string Found(out Version best)
        {
            string hit = null;
            best = Mine;
            if (!Directory.Exists(dir)) return null;
            foreach (string f in Directory.GetFiles(dir, "*.exe"))
            {
                FileVersionInfo v = FileVersionInfo.GetVersionInfo(f);
                Version ver = Feed.Parse4(v.FileVersion);
                if (v.InternalName == "StudyTimer" && ver > best) { best = ver; hit = f; }
            }
            return hit;
        }

        // 다 들어온 파일인지(크기가 그대로인지) 확인한 다음 알린다.
        public void Check()
        {
            Ready = null;
            try
            {
                Version ver;
                string f = Found(out ver);
                if (f == null) { lastSize = -1; Ask(); return; }
                long size = new FileInfo(f).Length;
                if (size != lastSize || size < 100000) { lastSize = size; return; }
                using (new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.Read)) { }
                Ready = ver;
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        public bool Apply()
        {
            string f = null;
            try
            {
                Version ver;
                f = Found(out ver);
                if (f == null || !Swap.Put(f, Self)) return false;
                using (Process.Start(new ProcessStartInfo(Self, "--updated") { UseShellExecute = false })) { }
                return true;
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            catch (Win32Exception) { }
            if (f != null) Swap.Undo(f, Self);
            return false;
        }

        // 바꾸고 남은 옛 파일과, 이미 지난 버전의 업데이트 파일을 치운다.
        public static void CleanUp()
        {
            Swap.CleanOld(Self);
            string dir = Path.Combine(Path.GetDirectoryName(Self), "업데이트");
            try
            {
                if (!Directory.Exists(dir)) return;
                foreach (string f in Directory.GetFiles(dir, Id + "-*.part")) Feed.Remove(f);
                foreach (string f in Directory.GetFiles(dir, "*.exe"))
                {
                    FileVersionInfo v = FileVersionInfo.GetVersionInfo(f);
                    if (v.InternalName == "StudyTimer" && Feed.Parse4(v.FileVersion) <= Mine) Feed.Remove(f);
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }
}
