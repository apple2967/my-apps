using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Text;

namespace MyApps
{
    // 목록(apps.ini)에 적힌 앱 하나
    class AppInfo
    {
        public string Id = "", Name = "", About = "", Kind = "", Url = "", Sha = "", Internal = "", File = "", Icon = "";
        public Version Version = new Version(0, 0, 0, 0);
        public long Size;
        public string VersionText { get { return Version.Major + "." + Version.Minor; } }
    }

    // 내가 만든 앱들이 같이 쓰는 부분. GitHub에 올려 둔 목록을 읽고, 새 버전을 받아서 확인한다.
    static class Feed
    {
#if TEST
        public const string Base = "http://127.0.0.1:8123/";
        const string Files = Base;
#else
        public const string Base = "https://raw.githubusercontent.com/apple2967/my-apps/main/";
        const string Files = "https://github.com/apple2967/my-apps/releases/download/";
#endif
        const string FirstLine = "# my-apps 1";
        const long MaxSize = 200L * 1024 * 1024;

        public static readonly string Dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MyApps");
        static string CacheFile { get { return Path.Combine(Dir, "apps.ini"); } }

        // "2.10"과 "2.10.0.0"을 같은 버전으로 본다.
        public static Version Parse4(string s)
        {
            Version v;
            if (s == null || !Version.TryParse(s.Trim(), out v)) return new Version(0, 0, 0, 0);
            return new Version(v.Major, v.Minor, Math.Max(0, v.Build), Math.Max(0, v.Revision));
        }

        public static Version VersionOf(string exe)
        {
            try { return Parse4(FileVersionInfo.GetVersionInfo(exe).FileVersion); }
            catch (IOException) { return Parse4(null); }
        }

        // 이름에 폴더 표시가 섞여 있으면 엉뚱한 곳에 쓸 수 있으니 받지 않는다.
        static bool Plain(string s)
        {
            return s.Length > 0 && s.IndexOfAny(Path.GetInvalidFileNameChars()) < 0 && Path.GetFileName(s) == s && !s.StartsWith(".");
        }

        static bool Good(AppInfo a)
        {
            if (!Plain(a.Id) || a.Name.Length == 0) return false;
            if (a.Kind == "web") return a.Url.StartsWith("https://", StringComparison.Ordinal);
            if (a.Kind != "exe" && a.Kind != "hub") return false;
            return Plain(a.File) && a.File.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
                && a.Sha.Length == 64 && a.Size > 0 && a.Size <= MaxSize && a.Internal.Length > 0
                && (a.Url.StartsWith(Files, StringComparison.Ordinal) || a.Url.StartsWith(Base, StringComparison.Ordinal));
        }

        // 첫 줄이 다르면 null. 와이파이 로그인 화면 같은 엉뚱한 답을 목록으로 착각하지 않으려고.
        public static List<AppInfo> Read(string text)
        {
            string[] lines = text.TrimStart('\uFEFF').Split('\n');
            if (lines[0].Trim() != FirstLine) return null;
            var all = new List<AppInfo>();
            AppInfo a = null;
            foreach (string raw in lines)
            {
                string l = raw.Trim();
                if (l.Length == 0 || l[0] == '#') continue;
                if (l[0] == '[' && l[l.Length - 1] == ']') { a = new AppInfo { Id = l.Substring(1, l.Length - 2).Trim() }; all.Add(a); continue; }
                int i = l.IndexOf('=');
                if (a == null || i < 1) continue;
                string v = l.Substring(i + 1).Trim();
                switch (l.Substring(0, i).Trim())
                {
                    case "name": a.Name = v; break;
                    case "about": a.About = v; break;
                    case "kind": a.Kind = v; break;
                    case "url": a.Url = v; break;
                    case "version": a.Version = Parse4(v); break;
                    case "sha256": a.Sha = v.ToLowerInvariant(); break;
                    case "size": long.TryParse(v, out a.Size); break;
                    case "internal": a.Internal = v; break;
                    case "file": a.File = v; break;
                    case "icon": a.Icon = v; break;
                }
            }
            all.RemoveAll(delegate(AppInfo x) { return !Good(x); });
            return all;
        }

        static HttpWebResponse Ask(string url)
        {
            var r = (HttpWebRequest)WebRequest.Create(url);
            r.UserAgent = "my-apps";
            r.Timeout = 15000;
            r.ReadWriteTimeout = 30000;
            r.CachePolicy = new System.Net.Cache.RequestCachePolicy(System.Net.Cache.RequestCacheLevel.BypassCache);
            return (HttpWebResponse)r.GetResponse();
        }

        static byte[] Small(string url, int max)
        {
            using (HttpWebResponse r = Ask(url))
            using (Stream s = r.GetResponseStream())
            using (var m = new MemoryStream())
            {
                var buf = new byte[16384];
                int n;
                while ((n = s.Read(buf, 0, buf.Length)) > 0)
                {
                    m.Write(buf, 0, n);
                    if (m.Length > max) throw new IOException("너무 커요");
                }
                return m.ToArray();
            }
        }

        // 인터넷에서 목록을 가져온다. 안 되면 null.
        public static List<AppInfo> Fetch()
        {
            try
            {
                byte[] b = Small(Base + "apps.ini", 256 * 1024);
                List<AppInfo> all = Read(Encoding.UTF8.GetString(b));
                if (all == null || all.Count == 0) return null;
                try
                {
                    Directory.CreateDirectory(Dir);
                    File.WriteAllBytes(CacheFile, b);
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
                return all;
            }
            catch (WebException) { return null; }
            catch (IOException) { return null; }
        }

        // 지난번에 가져온 목록. 인터넷이 없어도 앱은 열 수 있게.
        public static List<AppInfo> Cached()
        {
            try { if (File.Exists(CacheFile)) return Read(File.ReadAllText(CacheFile, Encoding.UTF8)) ?? new List<AppInfo>(); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            return new List<AppInfo>();
        }

        public static AppInfo Find(List<AppInfo> all, string id)
        {
            if (all != null) foreach (AppInfo a in all) if (a.Id == id) return a;
            return null;
        }

        // 새 버전을 dir에 받는다. 크기, 지문(SHA-256), 앱 이름, 버전이 목록과 모두 같을 때만 파일 위치를 돌려준다.
        public static string Download(AppInfo a, string dir, Action<int> progress)
        {
            string to = Path.Combine(dir, a.Id + "-" + a.VersionText + ".exe");
            string part = Path.Combine(dir, a.Id + "-" + Process.GetCurrentProcess().Id + ".part");
            try
            {
                Directory.CreateDirectory(dir);
                if (File.Exists(to))
                {
                    if (Same(to, a)) return to;
                    File.Delete(to);
                }
                long got = 0;
                using (HttpWebResponse r = Ask(a.Url))
                using (Stream s = r.GetResponseStream())
                using (FileStream o = File.Create(part))
                {
                    var buf = new byte[65536];
                    int n, last = -1;
                    while ((n = s.Read(buf, 0, buf.Length)) > 0)
                    {
                        got += n;
                        if (got > a.Size) break;
                        o.Write(buf, 0, n);
                        int p = (int)(got * 100 / a.Size);
                        if (p != last && progress != null) { last = p; progress(p); }
                    }
                }
                if (Same(part, a))
                {
                    FileVersionInfo v = FileVersionInfo.GetVersionInfo(part);
                    if (v.InternalName == a.Internal && Parse4(v.FileVersion) == a.Version)
                    {
                        File.Move(part, to);
                        return to;
                    }
                }
            }
            catch (WebException) { }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            Remove(part);
            return null;
        }

        static bool Same(string path, AppInfo a)
        {
            if (new FileInfo(path).Length != a.Size) return false;
            using (FileStream f = File.OpenRead(path))
            using (SHA256 h = SHA256.Create())
                return BitConverter.ToString(h.ComputeHash(f)).Replace("-", "").ToLowerInvariant() == a.Sha;
        }

        public static void Remove(string path)
        {
            try { if (File.Exists(path)) File.Delete(path); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        // 그림은 이름이 같으면 다시 받지 않는다. 바꿀 때는 파일 이름을 바꿔서 올린다.
        public static string IconFile(AppInfo a)
        {
            if (!Plain(a.Icon)) return null;
            string path = Path.Combine(Dir, "icons", a.Icon);
            return File.Exists(path) ? path : null;
        }

        public static bool FetchIcon(AppInfo a)
        {
            if (!Plain(a.Icon) || IconFile(a) != null) return false;
            try
            {
                byte[] b = Small(Base + "icons/" + a.Icon, 512 * 1024);
                Directory.CreateDirectory(Path.Combine(Dir, "icons"));
                File.WriteAllBytes(Path.Combine(Dir, "icons", a.Icon), b);
                return true;
            }
            catch (WebException) { return false; }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }

        // 앱이 어디에 있는지. 앱이 켜질 때 스스로 적어 두기 때문에 폴더를 옮겨도 찾는다.
        static string WhereFile(string id) { return Path.Combine(Dir, "where", id + ".txt"); }

        public static string Where(AppInfo a)
        {
            try
            {
                if (File.Exists(WhereFile(a.Id)))
                {
                    string p = File.ReadAllText(WhereFile(a.Id), Encoding.UTF8).Trim();
                    if (p.Length > 0 && File.Exists(p) && FileVersionInfo.GetVersionInfo(p).InternalName == a.Internal) return p;
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            catch (ArgumentException) { }
            catch (NotSupportedException) { }
            string mine = Home(a);
            if (File.Exists(mine)) return mine;
            // 아직 한 번도 안 켠 앱이 이 프로그램과 같은 폴더에 있으면 그걸 쓴다. 두 개가 깔리지 않게.
            string near = Path.Combine(Path.GetDirectoryName(System.Reflection.Assembly.GetExecutingAssembly().Location), a.File);
            try { return File.Exists(near) && FileVersionInfo.GetVersionInfo(near).InternalName == a.Internal ? near : null; }
            catch (IOException) { return null; }
        }

        // 내 앱 모음이 새로 설치할 때 쓰는 자리
        public static string Home(AppInfo a) { return Path.Combine(Dir, "apps", a.Id, a.File); }

        public static void SetWhere(string id, string path)
        {
            try
            {
                string f = WhereFile(id);
                if (File.Exists(f) && File.ReadAllText(f, Encoding.UTF8).Trim() == path) return;
                Directory.CreateDirectory(Path.GetDirectoryName(f));
                File.WriteAllText(f, path, Encoding.UTF8);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        // 웹 앱을 PC에 설치해 뒀으면 그 바로가기를 찾는다.
        public static string Shortcut(string title)
        {
            foreach (Environment.SpecialFolder f in new[] { Environment.SpecialFolder.Programs, Environment.SpecialFolder.DesktopDirectory, Environment.SpecialFolder.CommonPrograms })
            {
                try
                {
                    string dir = Environment.GetFolderPath(f);
                    if (dir.Length == 0 || !Directory.Exists(dir)) continue;
                    string[] hit = Directory.GetFiles(dir, "*" + title + "*.lnk", f == Environment.SpecialFolder.DesktopDirectory ? SearchOption.TopDirectoryOnly : SearchOption.AllDirectories);
                    if (hit.Length > 0) return hit[0];
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
                catch (ArgumentException) { }
            }
            return null;
        }
    }

    // 실행 파일을 새 것으로 바꾼다. 켜져 있는 파일은 지울 수 없지만 이름은 바꿀 수 있어서 옛 파일을 비켜 두고 넣는다.
    static class Swap
    {
        public static bool Put(string fresh, string target)
        {
            string old = target + ".old";
            bool moved = false;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(target));
                if (File.Exists(old)) File.Delete(old);
                if (File.Exists(target)) { File.Move(target, old); moved = true; }
                File.Move(fresh, target);
                return true;
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            // 실패하면 원래대로 돌려놓는다.
            try { if (moved && !File.Exists(target)) File.Move(old, target); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            return false;
        }

        // Put 다음에 새 파일이 켜지지 않았을 때 되돌린다.
        public static void Undo(string fresh, string target)
        {
            string old = target + ".old";
            try
            {
                if (!File.Exists(old)) return;
                if (File.Exists(target)) File.Move(target, fresh);
                File.Move(old, target);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        public static void CleanOld(string target)
        {
            for (int i = 0; i < 20; i++)
            {
                try { if (File.Exists(target + ".old")) File.Delete(target + ".old"); return; }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
                System.Threading.Thread.Sleep(150);
            }
        }
    }
}
