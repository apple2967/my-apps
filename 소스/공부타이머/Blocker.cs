using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;

namespace StudyTimer
{
    class Found { public int Pid; public string Exe; public string Game; public double Age; }

    // 실행 중인 프로그램을 살펴보고 막을 게임이면 끈다.
    class Blocker
    {
        readonly Store store;
        readonly Dictionary<string, string> paths = new Dictionary<string, string>();
        readonly Dictionary<string, double> born = new Dictionary<string, double>();      // 처음 본 때
        static readonly string WinDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows).TrimEnd('\\') + "\\";
        static readonly int SelfPid = Process.GetCurrentProcess().Id;

        // 끄면 윈도우가 이상해지는 것들
        static readonly HashSet<string> Never = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "explorer.exe", "dwm.exe", "csrss.exe", "wininit.exe", "winlogon.exe", "services.exe", "lsass.exe",
            "svchost.exe", "smss.exe", "system", "taskmgr.exe", "sihost.exe", "ctfmon.exe", "fontdrvhost.exe"
        };

        public Blocker(Store s) { store = s; }

        public static bool IsProtected(string exe, string path)
        {
            if (Never.Contains(exe)) return true;
            return path.Length > 0 && path.StartsWith(WinDir, StringComparison.OrdinalIgnoreCase);
        }

        public List<Found> Scan()
        {
            var found = new List<Found>();
            var alive = new HashSet<string>();
            double now = Native.Seconds();
            foreach (KeyValuePair<int, string> p in Native.Processes())
            {
                if (p.Key == 0 || p.Key == 4 || p.Key == SelfPid) continue;
                string key = p.Key + "|" + p.Value;
                alive.Add(key);
                if (!born.ContainsKey(key)) born[key] = now;
                string path;
                if (!paths.TryGetValue(key, out path))
                {
                    path = Native.PathOf(p.Key);
                    if (path.Length > 0) paths[key] = path;
                }
                if (IsProtected(p.Value, path)) continue;
                string game = Match(p.Value, path);
                if (game != null) found.Add(new Found { Pid = p.Key, Exe = p.Value, Game = game, Age = now - born[key] });
            }
            var gone = new List<string>();
            foreach (string k in born.Keys) if (!alive.Contains(k)) gone.Add(k);
            foreach (string k in gone) { born.Remove(k); paths.Remove(k); }
            return found;
        }

        // 목록에 있으면 그 설정대로. 없는데 게임으로 보이면 목록에 새로 넣고 막는다.
        string Match(string exe, string path)
        {
            Rule hit = null;
            foreach (Rule r in store.Rules)
                if (GameFinder.Match(r, exe, path))
                {
                    if (r.Custom) { hit = r; break; }       // 직접 정한 것이 먼저다
                    if (hit == null) hit = r;
                }
            if (hit == null)
            {
                hit = GameFinder.Recognize(exe, path);
                if (hit != null) store.AddRule(hit);
            }
            return hit != null && hit.On ? hit.Name : null;
        }

        // 창 닫기 버튼을 누른 것처럼 부드럽게 닫는다.
        public static void AskToClose(int pid)
        {
            try { using (Process p = Process.GetProcessById(pid)) p.CloseMainWindow(); }
            catch (ArgumentException) { }
            catch (InvalidOperationException) { }
            catch (Win32Exception) { }
        }

        // 바로 끈다. 못 끄면 false.
        public static bool Kill(int pid)
        {
            try
            {
                using (Process p = Process.GetProcessById(pid)) p.Kill();
                return true;
            }
            catch (ArgumentException) { return true; }          // 이미 꺼짐
            catch (InvalidOperationException) { return true; }  // 이미 꺼짐
            catch (Win32Exception) { return false; }            // 권한 부족 또는 보호된 프로그램
        }
    }
}
