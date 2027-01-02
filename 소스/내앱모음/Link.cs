using System;
using System.Globalization;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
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

        // 지금 맨 앞에 있는 창의 제목. 이 프로그램의 창이면 빈칸.
        string Front()
        {
            IntPtr h = GetForegroundWindow();
            if (h == IntPtr.Zero) return "";
            uint pid;
            GetWindowThreadProcessId(h, out pid);
            if (pid == self) return "";
            var s = new StringBuilder(512);
            GetWindowTextW(h, s, s.Capacity);
            return s.ToString();
        }

        bool Looking() { return Front().IndexOf(Title, StringComparison.OrdinalIgnoreCase) >= 0 && Idle() < IdleLimit; }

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

        public static bool Launch()
        {
            return Opener.Web(Feed.Find(Feed.Cached(), "toeic") ?? new AppInfo { Id = "toeic", Name = Title, Kind = "web", Url = Url });
        }

        // 토익 앱은 창 제목 끝에 진도를 적어 준다: 토익 한 달 훈련장 [단어 412/1500, 오늘 3/5]
        // 이름과 숫자만 읽고, 마지막으로 본 진도를 기억해 둔다. 로그인 정보나 공부 내용은 보지 않는다.
        List<Goal> goals;
        DateTime goalsAt;
        string goalsText;
        string GoalsFile { get { return Path.Combine(store.Dir, "toeic.txt"); } }

        public static List<Goal> Parse(string title)
        {
            var list = new List<Goal>();
            Match m = Regex.Match(title, @"\[([^\[\]]{1,90})\]");
            if (!m.Success) return list;
            foreach (string part in m.Groups[1].Value.Split(','))
            {
                Match g = Regex.Match(part, @"^\s*(\S.{0,11}?)\s+(\d{1,5})\s*/\s*(\d{1,5})\s*$");
                if (g.Success && list.Count < 3 && int.Parse(g.Groups[3].Value) > 0)
                    list.Add(new Goal { Name = g.Groups[1].Value, Done = int.Parse(g.Groups[2].Value), All = int.Parse(g.Groups[3].Value) });
            }
            return list;
        }

        // 1초마다, 공부 중이 아니어도 부른다.
        public void Glance()
        {
            string t = Front();
            int at = t.IndexOf(Title, StringComparison.OrdinalIgnoreCase);
            if (at < 0) return;
            string rest = t.Substring(at + Title.Length);
            if (rest == goalsText && goalsAt.Date == DateTime.Today) return;
            List<Goal> found = Parse(rest);
            if (found.Count == 0) return;
            goals = found;
            goalsAt = DateTime.Now;
            goalsText = rest;
            try { File.WriteAllText(GoalsFile, goalsAt.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + "\t[" + string.Join(", ", found) + "]", Encoding.UTF8); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        // "오늘"로 시작하는 항목은 그날에만 보여 준다.
        public List<Goal> Goals()
        {
            if (goals == null)
            {
                goals = new List<Goal>();
                try
                {
                    if (File.Exists(GoalsFile))
                    {
                        string[] f = File.ReadAllText(GoalsFile, Encoding.UTF8).Split('\t');
                        if (f.Length == 2 && DateTime.TryParseExact(f[0], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out goalsAt)) goals = Parse(f[1]);
                    }
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
            return goalsAt.Date == DateTime.Today ? goals : goals.FindAll(g => !g.Name.StartsWith("오늘"));
        }
    }

    class Goal
    {
        public string Name;
        public int Done, All;
        public override string ToString() { return Name + " " + Done + "/" + All; }
    }

    class Updater
    {
        static readonly string Self = System.Reflection.Assembly.GetExecutingAssembly().Location;
        static readonly Version Mine = System.Reflection.Assembly.GetExecutingAssembly().GetName().Version;
        readonly string dir = Path.Combine(Path.GetDirectoryName(Self), "업데이트");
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

        const string Id = Apps.SelfId;

        // 목록에 새 버전이 있으면 업데이트 폴더에 받아 둔다. 그다음은 Check가 알아본다.
        public void Get(AppInfo a)
        {
            if (a.Kind == "exe" && a.Internal == "StudyTimer" && a.Version > Mine) Feed.Download(a, dir, null);
        }

        // 업데이트 폴더에는 아무 프로그램이나 파일을 넣을 수 있다. 이 앱은 관리자 권한으로 돌아가니까,
        // 서명된 목록에 적힌 바로 그 파일이 아니면 버튼도 띄우지 않는다.
        string Found(out AppInfo a)
        {
            a = Feed.Find(Feed.Cached(), Id);
            if (a == null || a.Kind != "exe" || a.Internal != "StudyTimer" || a.Version <= Mine || !Directory.Exists(dir)) return null;
            foreach (string f in Directory.GetFiles(dir, "*.exe"))
            {
                var i = new FileInfo(f);
                if (i.Length != a.Size) continue;
                string key = f + "|" + i.LastWriteTimeUtc.Ticks + "|" + a.Sha;
                if (key == good) return f;
                if (key == bad) continue;
                using (FileStream h = Feed.Hold(f, a)) { if (h != null) { good = key; return f; } }
                bad = key;
            }
            return null;
        }
        string good, bad;      // 3초마다 8MB를 다시 읽지 않게, 확인한 결과를 기억한다

        public void Check()
        {
            Ready = null;
            try
            {
                AppInfo a;
                if (Found(out a) != null) Ready = a.Version;
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        public bool Apply()
        {
            string f = null;
            bool put = false, wrong = false;
            try
            {
                AppInfo a;
                f = Found(out a);
                if (f == null || !Swap.Put(f, Self)) return false;
                put = true;
                // 기억해 둔 결과를 믿지 않고, 켜기 직전에 붙잡은 채로 다시 확인한다.
                using (FileStream h = Feed.Hold(Self, a))
                    if (h != null)
                    {
                        using (Process.Start(new ProcessStartInfo(Self, "--updated") { UseShellExecute = false })) { }
                        return true;
                    }
                wrong = true;
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            catch (Win32Exception) { }
            if (put) Swap.Undo(f, Self);
            good = null;
            if (wrong) Feed.Remove(f);      // 그사이 바뀐 파일은 버리고 다시 받는다
            return false;
        }

        // 이 프로그램으로 합쳐진 옛 프로그램(공부타이머, 내앱모음)이 같은 폴더에 남아 있으면 치운다.
        // 새 프로그램이 잘 켜지는 걸 본 다음에 부른다. 다른 폴더나 다른 프로그램은 건드리지 않는다.
        public static void Tidy()
        {
            try
            {
                foreach (string f in Directory.GetFiles(Path.GetDirectoryName(Self), "*.exe"))
                {
                    if (string.Equals(f, Self, StringComparison.OrdinalIgnoreCase)) continue;
                    FileVersionInfo v = FileVersionInfo.GetVersionInfo(f);
                    if (v.InternalName == "MyApps" || v.InternalName == "StudyTimer" && Feed.Parse4(v.FileVersion) < Mine) Feed.Remove(f);
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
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
