using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Threading;
using Microsoft.Win32;
using MyApps;

namespace StudyTimer
{
    // 내가 만든 앱들의 목록. 인터넷의 목록을 보고, 깔려 있는 앱과 이 프로그램의 새 버전을 받아 둔다.
    class Apps
    {
        public const string SelfId = "study-timer";
#if TEST
        const double First = 2, Every = 6;
#else
        const double First = 3, Every = 300;
#endif
        static readonly string Got = Path.Combine(Feed.Dir, "받은 파일");

        readonly Updater updater;
        readonly Dispatcher screen = Dispatcher.CurrentDispatcher;
        readonly Dictionary<string, int> percent = new Dictionary<string, int>();
        readonly Dictionary<string, string> problem = new Dictionary<string, string>();
        double next = Native.Seconds() + First;
        bool busy;

        public List<AppInfo> All { get; private set; }
        public string Note = "";            // 목록에 문제가 있을 때만
        public event Action Changed;

        public Apps(Updater u) { updater = u; Fill(Feed.Cached()); }

        // 이 프로그램은 목록에 없어도 늘 맨 앞에 있다.
        void Fill(List<AppInfo> list)
        {
            var all = new List<AppInfo>();
            foreach (AppInfo a in list) if (a.Kind != "hub") all.Add(a);
            if (Feed.Find(all, SelfId) == null) all.Insert(0, new AppInfo { Id = SelfId, Name = "공부 타이머", Kind = "exe" });
            All = all;
        }

        public int Percent(AppInfo a) { int p; return percent.TryGetValue(a.Id, out p) ? p : -1; }
        public string Problem(AppInfo a) { string s; return problem.TryGetValue(a.Id, out s) ? s : ""; }

        void Tell() { if (Changed != null) Changed(); }
        void OnScreen(Action a) { screen.BeginInvoke(a); }

        void Mark(string id, int p, string bad)
        {
            OnScreen(delegate { percent[id] = p; problem[id] = bad; Tell(); });
        }

        public void Tick()
        {
            if (busy || Native.Seconds() < next) return;
            busy = true;
            bool ready = updater.Ready != null;
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    Feed.Forged = false;
                    List<AppInfo> all = Feed.Fetch();
                    string note = all != null ? "" : Feed.Forged ? "목록 서명이 달라 업데이트를 멈췄어요" : "";
                    OnScreen(delegate { if (all != null) Fill(all); Note = note; Tell(); });
                    if (all == null) return;
                    bool drew = false;
                    foreach (AppInfo a in all) drew |= Feed.FetchIcon(a);
                    if (drew) OnScreen(Tell);
                    foreach (AppInfo a in all)
                    {
                        if (a.Kind != "exe") continue;
                        if (a.Id == SelfId) { if (!ready) updater.Get(a); continue; }
                        string path = Feed.Where(a);
                        if (path != null && a.Version > Feed.VersionOf(path)) Bring(a, path);
                    }
                }
                finally { OnScreen(delegate { next = Native.Seconds() + Every; busy = false; }); }
            });
        }

        static bool Running(string exe)
        {
            foreach (KeyValuePair<int, string> p in Native.Processes())
                if (string.Equals(p.Value, Path.GetFileName(exe), StringComparison.OrdinalIgnoreCase))
                {
                    string at = Native.PathOf(p.Key);
                    if (at.Length == 0 || string.Equals(at, exe, StringComparison.OrdinalIgnoreCase)) return true;
                }
            return false;
        }

        // 받아서 제자리에 넣는다. 켜져 있으면 그 앱의 업데이트 폴더에 두고, 바꾸는 건 그 앱의 버튼에 맡긴다.
        void Bring(AppInfo a, string path)
        {
            string wait = path == null ? null : Path.Combine(Path.GetDirectoryName(path), "업데이트");
            string left = wait == null ? null : Path.Combine(wait, a.Id + "-" + a.VersionText + ".exe");
            if (left != null && File.Exists(left) && Running(path)) return;
            Mark(a.Id, 0, "");
            string f = Feed.Download(a, Got, delegate(int p) { Mark(a.Id, p, ""); }), bad = "";
            if (f == null) bad = path == null ? "받지 못했어요. 다시 눌러 주세요" : "새 버전을 받지 못했어요. 잠시 뒤 다시 받을게요";
            else if (path != null && Running(path))
            {
                try
                {
                    Directory.CreateDirectory(wait);
                    string part = Path.ChangeExtension(left, ".part");
                    File.Copy(f, part, true);
                    if (!File.Exists(left)) File.Move(part, left);
                    Feed.Remove(f);
                }
                catch (IOException) { bad = "앱 폴더에 넣지 못했어요"; }
                catch (UnauthorizedAccessException) { bad = "앱 폴더에 넣지 못했어요"; }
            }
            else
            {
                string to = path ?? Feed.Home(a);
                if (Swap.Put(f, to)) { Swap.CleanOld(to); Feed.SetWhere(a.Id, to); }
                else bad = "새 버전으로 바꾸지 못했어요";
            }
            Mark(a.Id, -1, bad);
        }

        // 앱을 연다. 깔려 있지 않은 프로그램이면 받기 시작하고 false.
        public bool Go(AppInfo a)
        {
            if (a.Kind == "exe")
            {
                string path = Feed.Where(a);
                if (path == null)
                {
                    if (Percent(a) >= 0) return false;
                    percent[a.Id] = 0;
                    Tell();
                    ThreadPool.QueueUserWorkItem(delegate { Bring(a, null); });
                    return false;
                }
                return Opened(a, Opener.Open(path));
            }
            return Opened(a, Opener.Web(a));
        }

        bool Opened(AppInfo a, bool ok)
        {
            problem[a.Id] = ok ? "" : "열지 못했어요. 다시 눌러 주세요";
            Tell();
            return ok;
        }
    }

    // 다른 앱을 연다. 탐색기에 맡겨서 여는 이유: 이 프로그램의 관리자 권한이 그 앱에 옮겨 가지 않게 하려고.
    static class Opener
    {
        public static bool Open(string what)
        {
            try
            {
                using (Process.Start(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"), "\"" + what + "\"")) { }
                return true;
            }
            catch (Win32Exception) { return false; }
            catch (FileNotFoundException) { return false; }
        }

        // 설치해 둔 앱이 있으면 그걸로, 없으면 주소창 없는 앱 창으로, 그것도 안 되면 브라우저로 연다.
        public static bool Web(AppInfo a) { return Open(Feed.Shortcut(a.Name) ?? AppWindow(a) ?? a.Url); }

        // 기본 브라우저가 크롬 계열이면 앱처럼 따로 뜨는 창으로 여는 바로가기를 만든다.
        static string AppWindow(AppInfo a)
        {
            try
            {
                string exe = Browser();
                if (exe == null) return null;
                string dir = Path.Combine(Feed.Dir, "links"), to = Path.Combine(dir, a.Id + ".lnk");
                Directory.CreateDirectory(dir);
                var link = (IShellLinkW)new ShellLink();
                link.SetPath(exe);
                link.SetArguments("--app=" + a.Url);
                link.SetWorkingDirectory(Path.GetDirectoryName(exe));
                ((IPersistFile)link).Save(to, true);
                Marshal.FinalReleaseComObject(link);
                return File.Exists(to) ? to : null;
            }
            catch (COMException) { return null; }
            catch (InvalidCastException) { return null; }
            catch (IOException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
            catch (System.Security.SecurityException) { return null; }
        }

        static readonly string[] Chromium = { "chrome.exe", "msedge.exe", "whale.exe", "brave.exe" };

        static string Browser()
        {
            string id = Value(Registry.CurrentUser, @"Software\Microsoft\Windows\Shell\Associations\UrlAssociations\https\UserChoice", "ProgId");
            if (id.Length == 0) return null;
            string cmd = Value(Registry.ClassesRoot, id + @"\shell\open\command", "").Trim();
            string exe = cmd.StartsWith("\"") && cmd.IndexOf('"', 1) > 0 ? cmd.Substring(1, cmd.IndexOf('"', 1) - 1) : cmd.Split(' ')[0];
            if (exe.Length == 0 || exe.IndexOfAny(Path.GetInvalidPathChars()) >= 0) return null;
            return Array.IndexOf(Chromium, Path.GetFileName(exe).ToLowerInvariant()) >= 0 && File.Exists(exe) ? exe : null;
        }

        static string Value(RegistryKey root, string key, string name)
        {
            using (RegistryKey k = root.OpenSubKey(key)) return k == null ? "" : k.GetValue(name) as string ?? "";
        }

        [ComImport, Guid("00021401-0000-0000-C000-000000000046")] class ShellLink { }

        [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("000214F9-0000-0000-C000-000000000046")]
        interface IShellLinkW
        {
            void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder file, int max, IntPtr data, uint flags);
            void GetIDList(out IntPtr list);
            void SetIDList(IntPtr list);
            void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder name, int max);
            void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string name);
            void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder dir, int max);
            void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string dir);
            void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder args, int max);
            void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string args);
            void GetHotkey(out short key);
            void SetHotkey(short key);
            void GetShowCmd(out int cmd);
            void SetShowCmd(int cmd);
            void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder path, int max, out int index);
            void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string path, int index);
            void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string path, uint reserved);
            void Resolve(IntPtr window, uint flags);
            void SetPath([MarshalAs(UnmanagedType.LPWStr)] string file);
        }

        [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("0000010b-0000-0000-C000-000000000046")]
        interface IPersistFile
        {
            void GetClassID(out Guid id);
            [PreserveSig] int IsDirty();
            void Load([MarshalAs(UnmanagedType.LPWStr)] string file, uint mode);
            void Save([MarshalAs(UnmanagedType.LPWStr)] string file, [MarshalAs(UnmanagedType.Bool)] bool remember);
            void SaveCompleted([MarshalAs(UnmanagedType.LPWStr)] string file);
            void GetCurFile([MarshalAs(UnmanagedType.LPWStr)] out string file);
        }
    }
}
