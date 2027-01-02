using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace StudyTimer
{
    // 이 컴퓨터에 깔린 게임을 찾는다. 각 게임 프로그램이 남기는 설치 기록과
    // 윈도우가 스스로 게임이라고 알아본 기록을 읽기만 하고, 아무것도 바꾸지 않는다.
    static class GameFinder
    {
        // 목록에는 없지만 켜지면 바로 게임으로 알아보는 실행 파일들
        static readonly string[,] KnownExe =
        {
            { "EscapeFromTarkov.exe", "Escape from Tarkov" }, { "EscapeFromTarkov_BE.exe", "Escape from Tarkov" },
            { "EscapeFromTarkovArena.exe", "Escape from Tarkov Arena" }, { "EscapeFromTarkovArena_BE.exe", "Escape from Tarkov Arena" },
            { "LeagueClient.exe", "리그 오브 레전드" }, { "LeagueClientUx.exe", "리그 오브 레전드" }, { "League of Legends.exe", "리그 오브 레전드" },
            { "VALORANT.exe", "발로란트" }, { "VALORANT-Win64-Shipping.exe", "발로란트" },
            { "TslGame.exe", "배틀그라운드" }, { "Overwatch.exe", "오버워치" }, { "fczf.exe", "FC 온라인" },
            { "MapleStory.exe", "메이플스토리" }, { "DNF.exe", "던전앤파이터" }, { "LOSTARK.exe", "로스트아크" },
            { "suddenattack.exe", "서든어택" }, { "FortniteClient-Win64-Shipping.exe", "포트나이트" },
            { "RobloxPlayerBeta.exe", "로블록스" }, { "WorldOfTanks.exe", "World of Tanks" }, { "WorldOfWarships64.exe", "World of Warships" },
            { "GenshinImpact.exe", "원신" }, { "Minecraft.Windows.exe", "마인크래프트" }
        };

        // 이 폴더 안에서 켜지는 것은 처음 보는 것이라도 게임으로 본다.
        static readonly string[] GameRoots = { @"\steamapps\common\", @"\XboxGames\", @"\Riot Games\", @"\Battlestate Games\" };

        // 게임 폴더 안에 있어도 게임이 아닌 것들
        static readonly HashSet<string> NotGames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "wallpaper_engine", "Steamworks Shared", "Steam Controller Configs", "SteamVR", "Blender", "Krita", "Aseprite", "Soundpad",
            "OBS Studio", "Lossless Scaling", "Godot Engine", "GameMaker Studio 2", "VTube Studio", "GameSave",
            "Riot Client", "BsgLauncher", "Launcher"
        };

        static readonly string[] Publishers =
        {
            "Wargaming", "Battlestate", "Riot Games", "Blizzard", "Nexon", "넥슨", "NCSOFT", "Smilegate", "KRAFTON", "PUBG", "Neople", "네오플",
            "Netmarble", "Pearl Abyss", "펄어비스", "Kakao Games", "카카오게임즈", "Electronic Arts", "Ubisoft", "Rockstar", "Mojang", "miHoYo", "Cognosphere", "HoYoverse",
            "Roblox", "Gaijin", "Paradox Interactive", "Bethesda", "SEGA", "Square Enix", "CAPCOM", "BANDAI NAMCO", "Gravity", "Webzen", "CD PROJEKT", "GOG"
        };
        static readonly Regex NotGameName = new Regex(@"launcher|client$|game ?center|vanguard|battle\.net|ea app|ubisoft connect|origin$|galaxy|redistributable|runtime|anti-?cheat|런처|플러그|보안",
            RegexOptions.IgnoreCase);

        // 윈도우가 게임으로 착각하기 쉬운 것들
        static readonly Regex NotGameExe = new Regex(@"^(chrome|msedge|firefox|whale|opera|brave|iexplore|vlc|mpc-?hc(64)?|potplayer.*|kmplayer.*|gom.*|wmplayer|obs(64)?|discord|zoom|teams|ms-teams|skype|slack|kakaotalk|steam|steamwebhelper|epicgameslauncher|riotclient.*|bsglauncher|javaw?|pythonw?|code|devenv|matlab|excel|winword|powerpnt|hwp|claude|notepad.*|blender|unity|unrealeditor|photoshop|afterfx|premiere.*|voicemod.*)\.exe$",
            RegexOptions.IgnoreCase);
        static readonly Regex NotGameMaker = new Regex(@"microsoft corp|google|mozilla|mathworks|adobe|nvidia|advanced micro|intel corp|realtek|logitech|corsair|asus|samsung|hancom|naver|zoom video|anthropic", RegexOptions.IgnoreCase);

        static readonly string[] MinecraftSigns = { "minecraft", "4297127D64EC6", "modrinth", "curseforge", "prismlauncher" };

        public static List<Rule> Find()
        {
            var res = new List<Rule>();
            Try(delegate { Steam(res); });
            Try(delegate { Riot(res); });
            Try(delegate { Epic(res); });
            Try(delegate { Minecraft(res); });
            Try(delegate { Uninstall(res); });
            Try(delegate { Folders(res); });
            Try(delegate { Windows(res); });
            res.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase));
            return res;
        }

        static void Try(Action a)
        {
            try { a(); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            catch (System.Security.SecurityException) { }
            catch (ArgumentException) { }
            catch (NotSupportedException) { }
        }

        static string Slash(string dir) { return Path.GetFullPath(dir.Replace('/', '\\')).TrimEnd('\\') + "\\"; }

        // 같은 폴더를 두 군데서 찾으면 처음 것만 남긴다.
        static void Add(List<Rule> res, string id, string name, string dir, string source)
        {
            if (name.Trim().Length == 0 || !Directory.Exists(dir)) return;
            string d = Slash(dir);
            if (d.Length < 6 || d.StartsWith(Environment.GetFolderPath(Environment.SpecialFolder.Windows), StringComparison.OrdinalIgnoreCase)) return;
            foreach (Rule r in res)
                if (r.Folder.Length > 0 && (d.StartsWith(r.Folder, StringComparison.OrdinalIgnoreCase) || r.Folder.StartsWith(d, StringComparison.OrdinalIgnoreCase))) return;
            res.Add(new Rule { Id = id.ToLowerInvariant(), Name = name.Trim(), Folder = d, Source = source });
        }

        static string Reg(RegistryHive hive, RegistryView view, string key, string value)
        {
            using (RegistryKey b = RegistryKey.OpenBaseKey(hive, view))
            using (RegistryKey k = b.OpenSubKey(key))
                return k == null ? "" : (k.GetValue(value) ?? "").ToString();
        }

        static string Vdf(string text, string key)
        {
            Match m = Regex.Match(text, "\"" + key + "\"\\s+\"((?:[^\"\\\\]|\\\\.)*)\"", RegexOptions.IgnoreCase);
            return m.Success ? m.Groups[1].Value.Replace("\\\\", "\\").Replace("\\\"", "\"") : "";
        }

        static void Steam(List<Rule> res)
        {
            string root = Reg(RegistryHive.CurrentUser, RegistryView.Default, @"Software\Valve\Steam", "SteamPath");
            if (root.Length == 0) root = Reg(RegistryHive.LocalMachine, RegistryView.Registry32, @"SOFTWARE\Valve\Steam", "InstallPath");
            if (root.Length == 0) root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Steam");
            var libs = new List<string> { root.Replace('/', '\\') };
            string list = Path.Combine(libs[0], @"steamapps\libraryfolders.vdf");
            if (File.Exists(list))
                foreach (Match m in Regex.Matches(File.ReadAllText(list, Encoding.UTF8), "\"path\"\\s+\"((?:[^\"\\\\]|\\\\.)*)\"", RegexOptions.IgnoreCase))
                    libs.Add(m.Groups[1].Value.Replace("\\\\", "\\"));
            foreach (string lib in libs)
            {
                string apps = Path.Combine(lib, "steamapps");
                if (!Directory.Exists(apps)) continue;
                foreach (string acf in Directory.GetFiles(apps, "appmanifest_*.acf"))
                    Try(delegate
                    {
                        string t = File.ReadAllText(acf, Encoding.UTF8), dir = Vdf(t, "installdir"), name = Vdf(t, "name"), id = Vdf(t, "appid");
                        if (dir.Length == 0 || NotGames.Contains(dir) || id == "228980" || Regex.IsMatch(name, "^(Proton|Steam Linux Runtime)")) return;
                        Add(res, "steam:" + id, name.Length > 0 ? name : dir, Path.Combine(apps, "common", dir), "Steam");
                    });
            }
        }

        static string RiotName(string key)
        {
            string k = key.ToLowerInvariant().Replace(" ", "_");
            if (k.StartsWith("league_of_legends")) return "리그 오브 레전드";
            if (k.StartsWith("teamfight")) return "롤토체스";
            if (k.StartsWith("valorant")) return "발로란트";
            if (k.StartsWith("bacon") || k.StartsWith("lor")) return "레전드 오브 룬테라";
            if (k.StartsWith("lion")) return "2XKO";
            return key;
        }

        static void Riot(List<Rule> res)
        {
            string meta = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), @"Riot Games\Metadata");
            if (Directory.Exists(meta))
                foreach (string d in Directory.GetDirectories(meta))
                {
                    string key = Path.GetFileName(d);
                    if (key.StartsWith("Riot", StringComparison.OrdinalIgnoreCase)) continue;
                    foreach (string y in Directory.GetFiles(d, "*.product_settings.yaml"))
                    {
                        Match m = Regex.Match(File.ReadAllText(y, Encoding.UTF8), "product_install_full_path:\\s*\"?([^\"\\r\\n]+)");
                        if (m.Success) Add(res, "riot:" + key, RiotName(key), m.Groups[1].Value.Trim().Replace("\\\\", "\\"), "Riot Games");
                    }
                }
        }

        static void Epic(List<Rule> res)
        {
            string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), @"Epic\EpicGamesLauncher\Data\Manifests");
            if (!Directory.Exists(dir)) return;
            foreach (string f in Directory.GetFiles(dir, "*.item"))
            {
                string t = File.ReadAllText(f, Encoding.UTF8);
                if (!Regex.IsMatch(t, "\"games\"", RegexOptions.IgnoreCase)) continue;      // 언리얼 엔진 같은 도구는 뺀다
                Add(res, "epic:" + Json(t, "AppName"), Json(t, "DisplayName"), Json(t, "InstallLocation"), "Epic Games");
            }
        }

        static string Json(string t, string key)
        {
            Match m = Regex.Match(t, "\"" + key + "\"\\s*:\\s*\"((?:[^\"\\\\]|\\\\.)*)\"");
            return m.Success ? Regex.Unescape(m.Groups[1].Value.Replace("\\/", "/")) : "";
        }

        static List<string> Drives()
        {
            var res = new List<string>();
            foreach (DriveInfo d in DriveInfo.GetDrives()) if (d.DriveType == DriveType.Fixed && d.IsReady) res.Add(d.Name);
            return res;
        }

        static void Minecraft(List<Rule> res)
        {
            string roam = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            bool any = Directory.Exists(Path.Combine(roam, ".minecraft")) || Directory.Exists(Path.Combine(roam, "ModrinthApp")) || Directory.Exists(Path.Combine(local, "ModrinthApp"));
            foreach (string d in Drives()) any |= Directory.Exists(Path.Combine(d, @"XboxGames\Minecraft Launcher"));
            if (any) res.Add(new Rule { Id = "minecraft", Name = "마인크래프트", Source = "런처와 모드 실행기 포함", Exes = new[] { "MinecraftLauncher.exe", "Minecraft.exe", "Minecraft.Windows.exe", "Modrinth App.exe" }, Java = true });
        }

        static void Uninstall(List<Rule> res)
        {
            const string Key = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall";
            Uninstall(res, RegistryHive.LocalMachine, RegistryView.Registry64, Key);
            Uninstall(res, RegistryHive.LocalMachine, RegistryView.Registry32, Key);
            Uninstall(res, RegistryHive.CurrentUser, RegistryView.Default, Key);
        }

        static void Uninstall(List<Rule> res, RegistryHive hive, RegistryView view, string path)
        {
            using (RegistryKey b = RegistryKey.OpenBaseKey(hive, view))
            using (RegistryKey root = b.OpenSubKey(path))
            {
                if (root == null) return;
                foreach (string sub in root.GetSubKeyNames())
                    Try(delegate
                    {
                        if (sub.StartsWith("Steam App", StringComparison.OrdinalIgnoreCase)) return;
                        using (RegistryKey k = root.OpenSubKey(sub))
                        {
                            if (k == null) return;
                            string name = (k.GetValue("DisplayName") ?? "").ToString(), pub = (k.GetValue("Publisher") ?? "").ToString();
                            if (name.Length == 0 || NotGameName.IsMatch(name)) return;
                            bool game = false;
                            foreach (string p in Publishers) if (pub.IndexOf(p, StringComparison.OrdinalIgnoreCase) >= 0) game = true;
                            if (!game) return;
                            string dir = (k.GetValue("InstallLocation") ?? "").ToString().Trim('"', ' ');
                            if (dir.Length == 0)
                            {
                                Match m = Regex.Match((k.GetValue("UninstallString") ?? "").ToString(), "^\"?([A-Za-z]:\\\\[^\"]+?\\.exe)", RegexOptions.IgnoreCase);
                                if (m.Success) dir = Path.GetDirectoryName(m.Groups[1].Value);
                            }
                            // 공용 폴더를 통째로 막지 않게, 게임 전용 폴더일 때만 넣는다.
                            if (dir.Length == 0 || Slash(dir).Split('\\').Length < 4 && !Regex.IsMatch(dir, "^[A-Za-z]:\\\\[^\\\\]*(?i:tarkov|tanks|warships|maple|lostark|dnf)")) return;
                            if (Regex.IsMatch(dir, "InstallShield|Package Cache|Common Files", RegexOptions.IgnoreCase)) return;
                            Add(res, "app:" + sub, name, dir, pub.Trim());
                        }
                    });
            }
        }

        // 게임이 모이는 폴더: Xbox 앱, Riot, 타르코프, 그리고 이름이 Games인 폴더
        static void Folders(List<Rule> res)
        {
            foreach (string d in Drives())
            {
                Under(res, Path.Combine(d, "XboxGames"), "xbox:", "Xbox", false);
                Under(res, Path.Combine(d, "Riot Games"), "riot:", "Riot Games", false);
                Under(res, Path.Combine(d, "Battlestate Games"), "bsg:", "Battlestate Games", true);
                Under(res, Path.Combine(d, "Games"), "games:", d + "Games 폴더", true);
            }
        }

        static void Under(List<Rule> res, string root, string id, string source, bool needExe)
        {
            if (!Directory.Exists(root)) return;
            foreach (string d in Directory.GetDirectories(root))
                Try(delegate
                {
                    string name = Path.GetFileName(d);
                    if (NotGames.Contains(name) || name.StartsWith("Minecraft", StringComparison.OrdinalIgnoreCase)) return;
                    if (needExe && !HasExe(d)) return;
                    Add(res, id + name, id == "riot:" ? RiotName(name) : name.Replace('_', ' '), d, source);
                });
        }

        static bool HasExe(string dir)
        {
            if (Directory.GetFiles(dir, "*.exe").Length > 0) return true;
            foreach (string s in Directory.GetDirectories(dir)) if (Directory.GetFiles(s, "*.exe").Length > 0) return true;
            return false;
        }

        // 윈도우 게임 바가 "이건 게임"이라고 적어 둔 프로그램. 한 번이라도 켜 본 게임이면 대부분 여기 남는다.
        static void Windows(List<Rule> res)
        {
            using (RegistryKey root = Registry.CurrentUser.OpenSubKey(@"System\GameConfigStore\Children"))
            {
                if (root == null) return;
                foreach (string sub in root.GetSubKeyNames())
                    Try(delegate
                    {
                        using (RegistryKey k = root.OpenSubKey(sub))
                        {
                            string exe = k == null ? "" : (k.GetValue("MatchedExeFullPath") ?? "").ToString();
                            if (exe.Length == 0 || !File.Exists(exe)) return;
                            string file = Path.GetFileName(exe);
                            if (NotGameExe.IsMatch(file) || Blocker.IsProtected(file, exe)) return;
                            foreach (Rule r in res) if (Match(r, file, exe)) return;
                            foreach (string n in NotGames) if (exe.IndexOf("\\" + n + "\\", StringComparison.OrdinalIgnoreCase) >= 0) return;
                            FileVersionInfo v = FileVersionInfo.GetVersionInfo(exe);
                            if (NotGameMaker.IsMatch(v.CompanyName ?? "")) return;
                            string name = string.IsNullOrEmpty(v.ProductName) || v.ProductName.Trim().Length < 2 ? Path.GetFileNameWithoutExtension(exe) : v.ProductName.Trim();
                            res.Add(new Rule { Id = "win:" + exe.ToLowerInvariant(), Name = name, Exes = new[] { file }, Source = "윈도우가 게임으로 알아봤어요" });
                        }
                    });
            }
        }

        public static bool Match(Rule r, string exe, string path)
        {
            if (r.Folder.Length > 0 && path.StartsWith(r.Folder, StringComparison.OrdinalIgnoreCase)) return true;
            foreach (string e in r.Exes) if (string.Equals(e, exe, StringComparison.OrdinalIgnoreCase)) return true;
            return r.Java && IsMinecraftJava(exe, path);
        }

        static bool IsMinecraftJava(string exe, string path)
        {
            if (!exe.Equals("javaw.exe", StringComparison.OrdinalIgnoreCase) && !exe.Equals("java.exe", StringComparison.OrdinalIgnoreCase)) return false;
            foreach (string s in MinecraftSigns) if (path.IndexOf(s, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            return false;
        }

        // 목록에 없던 프로그램이 켜졌을 때. 게임이면 새 항목을 만들어 돌려준다.
        public static Rule Recognize(string exe, string path)
        {
            for (int i = 0; i < KnownExe.GetLength(0); i++)
                if (string.Equals(KnownExe[i, 0], exe, StringComparison.OrdinalIgnoreCase))
                    return new Rule { Id = "auto:" + exe.ToLowerInvariant(), Name = KnownExe[i, 1], Exes = new[] { exe }, Source = "켜졌을 때 알아봤어요", Auto = true };
            foreach (string g in GameRoots)
            {
                int i = path.IndexOf(g, StringComparison.OrdinalIgnoreCase);
                if (i < 0) continue;
                string rest = path.Substring(i + g.Length);
                int cut = rest.IndexOf('\\');
                if (cut <= 0) continue;
                string folder = rest.Substring(0, cut);
                if (NotGames.Contains(folder)) return null;
                string dir = path.Substring(0, i + g.Length + cut) + "\\";
                return new Rule { Id = "auto:" + dir.ToLowerInvariant(), Name = folder.Replace('_', ' '), Folder = dir, Source = "켜졌을 때 알아봤어요", Auto = true };
            }
            return null;
        }
    }
}
