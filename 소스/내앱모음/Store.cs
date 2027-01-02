using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace StudyTimer
{
    // 막을 게임 한 줄. 설치 폴더(Folder)나 실행 파일 이름(Exes)으로 알아본다.
    class Rule
    {
        public string Id;
        public string Name;
        public string[] Exes = new string[0];
        public string Folder = "";
        public string Source = "";
        public bool Java;        // 자바로 돌아가는 마인크래프트까지 막기
        public bool On = true;
        public bool Custom;      // 직접 추가한 것
        public bool Auto;        // 켜졌을 때 알아본 것
    }

    class Record { public DateTime Start; public DateTime End; public bool Done; public double Studied; }
    class BlockEvent { public DateTime At; public string Name; }

    class SavedSession
    {
        public Phase Phase;
        public double Total, Break, Done, RestLeft;
        public int Parts, Breaks;
        public DateTime StartAt, First, SegmentStart, LastSeen;
    }

    // 설정과 기록을 %APPDATA%\StudyTimer 안에 글자 파일로 저장한다.
    class Store
    {
        public readonly string Dir;
        public List<Rule> Rules = new List<Rule>();
        public List<Record> Records = new List<Record>();
        public List<BlockEvent> Events = new List<BlockEvent>();
        public List<Record> Toeic = new List<Record>();
        public int LastMinutes = 360;
        public double MiniX = double.NaN, MiniY = double.NaN;
        public bool MiniPinned = true;       // 작은 타이머를 오른쪽 위에 고정
        public int Parts = 1, BreakMinutes = 30, AtMinutes = 9 * 60;      // 나누기, 쉬는 시간, 예약 시각

        string SettingsPath { get { return Path.Combine(Dir, "settings.txt"); } }
        string RecordsPath { get { return Path.Combine(Dir, "records.txt"); } }
        string SessionPath { get { return Path.Combine(Dir, "session.txt"); } }

        public Store()
        {
            Dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "StudyTimer");
            Directory.CreateDirectory(Dir);
            LoadSettings();
            LoadRecords();
            Merge(GameFinder.Find());
        }

        // 직접 끈 게임은 게임을 다시 찾아도 꺼진 채로 둔다.
        readonly HashSet<string> off = new HashSet<string>();
        readonly HashSet<string> known = new HashSet<string>();
        public string NewGames = "";      // 새로 깔려서 자동으로 들어온 게임 이름

        // 찾은 게임으로 목록을 새로 채운다. 직접 추가한 것과 켜질 때 알아본 것은 남긴다. 바뀌었으면 true.
        public bool Merge(List<Rule> found)
        {
            bool first = known.Count == 0;
            var next = new List<Rule>(found);
            foreach (Rule r in Rules)
            {
                if (!r.Custom && !r.Auto) continue;
                bool dup = false;
                foreach (Rule f in found)
                    foreach (string e in r.Exes.Length > 0 ? r.Exes : new[] { "" })
                        if (GameFinder.Match(f, e, r.Folder)) dup = true;
                if (!dup) next.Add(r);
            }
            var fresh = new List<string>();
            foreach (Rule r in next)
            {
                r.On = !off.Contains(r.Id);
                if (known.Add(r.Id) && !first) fresh.Add(r.Name);
            }
            bool changed = fresh.Count > 0 || next.Count != Rules.Count;
            if (!changed) for (int i = 0; i < next.Count; i++) if (next[i].Id != Rules[i].Id) changed = true;
            Rules = next;
            if (fresh.Count > 0) NewGames += (NewGames.Length > 0 ? ", " : "") + string.Join(", ", fresh.ToArray());
            if (changed || first) SaveSettings();
            return changed;
        }

        public void AddRule(Rule r)
        {
            Rules.Add(r);
            known.Add(r.Id);
            off.Remove(r.Id);
            if (r.Auto) NewGames += (NewGames.Length > 0 ? ", " : "") + r.Name;
            SaveSettings();
        }

        public void Turn(Rule r, bool on)
        {
            r.On = on;
            if (on) off.Remove(r.Id); else off.Add(r.Id);
            SaveSettings();
        }

        public static string Iso(DateTime t) { return t.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture); }

        static bool TryIso(string s, out DateTime t)
        {
            bool ok = DateTime.TryParseExact(s, "yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out t);
            if (ok) t = t.ToLocalTime();
            return ok;
        }

        static string Clean(string s) { return (s ?? "").Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' '); }

        static string[] ReadLines(string path)
        {
            try { return File.Exists(path) ? File.ReadAllLines(path, Encoding.UTF8) : new string[0]; }
            catch (IOException) { return new string[0]; }
            catch (UnauthorizedAccessException) { return new string[0]; }
        }

        // 쓰는 도중에 꺼져도 원래 파일이 깨지지 않게 임시 파일에 먼저 쓴다.
        static void WriteSafe(string path, string text)
        {
            string tmp = path + ".tmp";
            File.WriteAllText(tmp, text, new UTF8Encoding(false));
            if (File.Exists(path)) File.Delete(path);
            File.Move(tmp, path);
        }

        void LoadSettings()
        {
            foreach (string line in ReadLines(SettingsPath))
            {
                string[] p = line.Split('\t');
                int m;
                double x, y;
                if (p[0] == "goal" && p.Length > 1 && int.TryParse(p[1], out m) && m >= 1 && m <= 1439) LastMinutes = m;
                else if (p[0] == "mini" && p.Length > 2 && double.TryParse(p[1], NumberStyles.Float, CultureInfo.InvariantCulture, out x)
                    && double.TryParse(p[2], NumberStyles.Float, CultureInfo.InvariantCulture, out y)) { MiniX = x; MiniY = y; }
                else if (p[0] == "pin" && p.Length > 1) MiniPinned = p[1] != "0";
                else if (p[0] == "plan" && p.Length > 3 && int.TryParse(p[1], out m))
                {
                    int br, at;
                    Parts = Math.Max(1, Math.Min(6, m));
                    if (int.TryParse(p[2], out br)) BreakMinutes = Math.Max(5, Math.Min(180, br));
                    if (int.TryParse(p[3], out at)) AtMinutes = Math.Max(0, Math.Min(1439, at));
                }
                else if (p[0] == "off" && p.Length > 1)
                    off.Add(p[1]);
                else if (p[0] == "known" && p.Length > 1)
                    known.Add(p[1]);
                else if (p[0] == "custom" && p.Length > 3 && p[2].Length > 0)
                {
                    var c = new Rule { Id = "custom:" + p[2].ToLowerInvariant(), Name = p[1], Exes = new[] { p[2] }, Source = p[2], Custom = true };
                    if (p[3] != "1") off.Add(c.Id);
                    Rules.Add(c);
                }
                else if (p[0] == "auto" && p.Length > 4)
                    Rules.Add(new Rule { Id = p[1], Name = p[2], Exes = p[3].Length > 0 ? new[] { p[3] } : new string[0], Folder = p[4], Source = "켜졌을 때 알아봤어요", Auto = true });
            }
        }

        public void SaveSettings()
        {
            var sb = new StringBuilder();
            sb.Append("goal\t").Append(LastMinutes).Append("\r\n");
            sb.Append("plan\t").Append(Parts).Append('\t').Append(BreakMinutes).Append('\t').Append(AtMinutes).Append("\r\n");
            sb.Append("pin\t").Append(MiniPinned ? "1" : "0").Append("\r\n");
            if (!double.IsNaN(MiniX))
                sb.Append("mini\t").Append(MiniX.ToString("0", CultureInfo.InvariantCulture)).Append('\t').Append(MiniY.ToString("0", CultureInfo.InvariantCulture)).Append("\r\n");
            foreach (Rule r in Rules)
            {
                if (r.Custom) sb.Append("custom\t").Append(Clean(r.Name)).Append('\t').Append(Clean(r.Exes[0])).Append('\t').Append(r.On ? "1" : "0").Append("\r\n");
                else if (r.Auto) sb.Append("auto\t").Append(Clean(r.Id)).Append('\t').Append(Clean(r.Name)).Append('\t').Append(r.Exes.Length > 0 ? Clean(r.Exes[0]) : "").Append('\t').Append(Clean(r.Folder)).Append("\r\n");
            }
            foreach (string id in off) sb.Append("off\t").Append(Clean(id)).Append("\r\n");
            foreach (string id in known) sb.Append("known\t").Append(Clean(id)).Append("\r\n");
            WriteSafe(SettingsPath, sb.ToString());
        }

        void LoadRecords()
        {
            foreach (string line in ReadLines(RecordsPath))
            {
                string[] p = line.Split('\t');
                DateTime a, b;
                if (p[0] == "study" && p.Length > 3 && TryIso(p[1], out a) && TryIso(p[2], out b))
                    Records.Add(new Record { Start = a, End = b, Done = p[3] == "1" });
                else if (p[0] == "toeic" && p.Length > 2 && TryIso(p[1], out a) && TryIso(p[2], out b))
                    Toeic.Add(new Record { Start = a, End = b });
                else if (p[0] == "block" && p.Length > 2 && TryIso(p[1], out a))
                    Events.Add(new BlockEvent { At = a, Name = p[2] });
            }
        }

        public void AddRecord(DateTime start, DateTime end, bool done)
        {
            if ((end - start).TotalSeconds < 1) return;
            Records.Add(new Record { Start = start, End = end, Done = done });
            File.AppendAllText(RecordsPath, "study\t" + Iso(start) + "\t" + Iso(end) + "\t" + (done ? "1" : "0") + "\r\n", new UTF8Encoding(false));
        }

        public void AddToeic(DateTime start, DateTime end)
        {
            if ((end - start).TotalSeconds < 1) return;
            Toeic.Add(new Record { Start = start, End = end });
            File.AppendAllText(RecordsPath, "toeic\t" + Iso(start) + "\t" + Iso(end) + "\r\n", new UTF8Encoding(false));
        }

        public void AddEvent(DateTime at, string name)
        {
            Events.Add(new BlockEvent { At = at, Name = name });
            File.AppendAllText(RecordsPath, "block\t" + Iso(at) + "\t" + Clean(name) + "\r\n", new UTF8Encoding(false));
        }

        static string Num(double d) { return d.ToString("0.###", CultureInfo.InvariantCulture); }

        public void SaveSession(SavedSession s)
        {
            WriteSafe(SessionPath, string.Join("\t", new[]
            {
                "v2", s.Phase.ToString(), Num(s.Total), s.Parts.ToString(), Num(s.Break), s.Breaks.ToString(), Num(s.Done), Num(s.RestLeft),
                Iso(s.StartAt), Iso(s.First), Iso(s.SegmentStart), Iso(s.LastSeen)
            }));
        }

        public void ClearSession() { if (File.Exists(SessionPath)) File.Delete(SessionPath); }

        public SavedSession LoadSession()
        {
            string[] lines = ReadLines(SessionPath);
            if (lines.Length == 0) return null;
            string[] p = lines[0].Split('\t');
            var s = new SavedSession { Parts = 1, RestLeft = -1 };
            if (p[0] == "v2" && p.Length >= 12)
            {
                bool ok = Enum.TryParse(p[1], out s.Phase) && s.Phase != Phase.None && Real(p[2], out s.Total) && int.TryParse(p[3], out s.Parts) && Real(p[4], out s.Break)
                    && int.TryParse(p[5], out s.Breaks) && Real(p[6], out s.Done) && Real(p[7], out s.RestLeft);
                if (!ok || s.Total <= 0 || s.Parts < 1 || !TryIso(p[11], out s.LastSeen)) return null;
                TryIso(p[8], out s.StartAt);
                TryIso(p[9], out s.First);
                TryIso(p[10], out s.SegmentStart);
                return s;
            }
            // 예전 버전이 남긴 것
            DateTime end;
            int m;
            if (p.Length < 4 || !TryIso(p[0], out s.SegmentStart) || !TryIso(p[1], out end) || !TryIso(p[2], out s.LastSeen) || !int.TryParse(p[3], out m)) return null;
            s.Phase = Phase.Study;
            s.Total = m * 60;
            s.First = s.SegmentStart;
            s.Done = Math.Max(0, s.Total - (end - s.SegmentStart).TotalSeconds);
            return s;
        }

        static bool Real(string t, out double d) { return double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out d); }
    }
}
