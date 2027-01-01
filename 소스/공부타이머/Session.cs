using System;
using System.Collections.Generic;

namespace StudyTimer
{
    enum Phase { None, Wait, Study, Rest }

    // 공부 한 번. 예약, 나눠서 하기, 쉬기, 게임 끄기, 껐다 켰을 때 이어가기를 맡는다.
    // 남은 시간은 "공부한 시간"으로만 줄어든다. 쉬는 동안에는 멈춘다.
    class Session
    {
#if TEST
        public const int GraceSeconds = 8, GiveUpSeconds = 5, Unit = 1;
#else
        public const int GraceSeconds = 60, GiveUpSeconds = 60, Unit = 60;
#endif
        const int CloseWaitSeconds = 5;

        readonly Store store;
        readonly Blocker blocker;
        double done, segTick, restTick, restFrom, graceTick, savedTick;
        int breaks;                          // 지금까지 지난 예정된 쉬는 시간 수
        readonly HashSet<int> grace = new HashSet<int>();
        readonly HashSet<int> asked = new HashSet<int>();
        readonly Dictionary<string, double> lastLogged = new Dictionary<string, double>();

        public Phase Phase = Phase.None;
        public double Total;                 // 공부할 시간(초), 쉬는 시간 제외
        public int Parts = 1;
        public double Break;                 // 나눈 사이의 쉬는 시간(초)
        public DateTime StartAt;             // 예약한 시작 시각
        public DateTime First;               // 처음 시작한 시각
        public DateTime Start;               // 지금 이어서 공부 중인 구간의 시작
        public int BlockCount;
        public string LastBlocked = "";
        public DateTime LastBlockedAt;
        public string Failed = "";

        public event Action<string> Blocked;
        public event Action Finished;
        public event Action<Phase> Changed;  // 예약 시작, 쉬는 시간 시작, 다시 시작

        public Session(Store s, Blocker b) { store = s; blocker = b; }

        public bool On { get { return Phase != Phase.None; } }
        public bool Active { get { return Phase == Phase.Study || Phase == Phase.Rest; } }   // 게임을 막는 동안
        double PartLength { get { return Total / Parts; } }

        public double Studied { get { return Math.Min(Total, done + (Phase == Phase.Study ? Native.Seconds() - segTick : 0)); } }
        public double Remaining { get { return Math.Max(0, Total - Studied); } }
        public int Part { get { return Math.Min(Parts, breaks + 1); } }
        // 다음 예정된 쉬는 시간까지. 없으면 음수.
        public double ToBreak { get { return Part < Parts ? Math.Max(0, Part * PartLength - Studied) : -1; } }
        public bool RestTimed { get { return restTick > 0; } }
        public double RestLeft { get { return RestTimed ? Math.Max(0, restTick - Native.Seconds()) : 0; } }
        public double RestPassed { get { return Native.Seconds() - restFrom; } }
        public double WaitLeft { get { return Math.Max(0, (StartAt - DateTime.Now).TotalSeconds); } }
        public int GraceLeft { get { return grace.Count == 0 ? 0 : (int)Math.Ceiling(Math.Max(0, graceTick - Native.Seconds())); } }

        // 앞으로 공부할 구간들 (시작 시각, 길이). 시계판과 끝나는 시각이 이걸 쓴다.
        public List<KeyValuePair<DateTime, double>> Ahead()
        {
            DateTime from = Phase == Phase.Wait ? StartAt : DateTime.Now.AddSeconds(Phase == Phase.Rest ? RestLeft : 0);
            return Lay(from, Total, Parts, Break, Studied, Part);
        }

        public static List<KeyValuePair<DateTime, double>> Lay(DateTime from, double total, int parts, double rest, double studied, int part)
        {
            var res = new List<KeyValuePair<DateTime, double>>();
            for (int i = part; i <= parts; i++)
            {
                double len = Math.Max(0, total / parts * i - studied);
                res.Add(new KeyValuePair<DateTime, double>(from, len));
                studied += len;
                from = from.AddSeconds(len + rest);
            }
            return res;
        }

        public DateTime End
        {
            get
            {
                List<KeyValuePair<DateTime, double>> a = Ahead();
                return a[a.Count - 1].Key.AddSeconds(a[a.Count - 1].Value);
            }
        }

        void Prepare(double total, int parts, double rest)
        {
            Total = total;
            Parts = Math.Max(1, parts);
            Break = Parts > 1 ? rest : 0;
            done = 0;
            breaks = 0;
            BlockCount = 0;
            LastBlocked = Failed = "";
            grace.Clear();
            asked.Clear();
            lastLogged.Clear();
        }

        public void Plan(DateTime at, double total, int parts, double rest)
        {
            Prepare(total, parts, rest);
            StartAt = at;
            Phase = Phase.Wait;
            Save();
        }

        public void Begin(double total, int parts, double rest, List<Found> running)
        {
            Prepare(total, parts, rest);
            First = DateTime.Now;
            Study();
            Spare(running);
        }

        public void BeginPlanned() { Begin(Total, Parts, Break, blocker.Scan()); }

        // 지금 켜져 있는 게임에는 저장할 시간을 준다.
        void Spare(List<Found> running)
        {
            graceTick = Native.Seconds() + GraceSeconds;
            foreach (Found f in running) grace.Add(f.Pid);
        }

        void Study()
        {
            Phase = Phase.Study;
            Start = DateTime.Now;
            segTick = Native.Seconds();
            Save();
        }

        void CloseSegment(bool finished)
        {
            if (Phase != Phase.Study) return;
            done = Studied;
            store.AddRecord(Start, DateTime.Now, finished);
        }

        // seconds가 0이면 직접 돌아올 때까지 쉰다.
        public void Rest(double seconds)
        {
            if (Phase != Phase.Study) return;
            CloseSegment(false);
            Phase = Phase.Rest;
            restFrom = Native.Seconds();
            restTick = seconds > 0 ? restFrom + seconds : 0;
            Save();
        }

        public void Back() { if (Phase == Phase.Rest) Study(); }

        public void GiveUp()
        {
            CloseSegment(false);
            Phase = Phase.None;
            store.ClearSession();
        }

        // 1초마다 부른다.
        public void Tick()
        {
            double now = Native.Seconds();
            if (Phase == Phase.Wait)
            {
                if (DateTime.Now >= StartAt)
                {
                    BeginPlanned();
                    if (Changed != null) Changed(Phase.Study);
                }
                return;
            }
            if (Phase == Phase.None) return;
            if (Phase == Phase.Study)
            {
                if (Studied >= Total)
                {
                    CloseSegment(true);
                    Phase = Phase.None;
                    store.ClearSession();
                    if (Finished != null) Finished();
                    return;
                }
                if (Part < Parts && ToBreak <= 0)
                {
                    double edge = Part * PartLength;
                    breaks++;
                    Rest(Break);
                    done = edge;
                    Save();
                    if (Changed != null) Changed(Phase.Rest);
                }
            }
            else if (RestTimed && now >= restTick)
            {
                Study();
                if (Changed != null) Changed(Phase.Study);
            }
            Police(now);
            if (now - savedTick >= 15) Save();
        }

        void Save()
        {
            savedTick = Native.Seconds();
            store.SaveSession(new SavedSession
            {
                Phase = Phase, Total = Total, Parts = Parts, Break = Break, Breaks = breaks, Done = done, StartAt = StartAt, First = First,
                SegmentStart = Start, LastSeen = DateTime.Now, RestLeft = Phase == Phase.Rest && RestTimed ? RestLeft : -1
            });
        }

        public void SaveForExit() { if (On) Save(); }

        // 앱이 꺼졌다 켜졌을 때 이어간다. 3시간 넘게 꺼져 있었으면 그만둔 것으로 본다.
        public bool TryResume()
        {
            SavedSession s = store.LoadSession();
            if (s == null) return false;
            DateTime now = DateTime.Now;
            double away = Math.Max(0, (now - s.LastSeen).TotalSeconds);
            if (s.Phase == Phase.Wait)
            {
                if ((now - s.StartAt).TotalHours > 12) { store.ClearSession(); return false; }
                Plan(s.StartAt, s.Total, s.Parts, s.Break);      // 시각이 지났으면 다음 Tick에서 바로 시작한다
                return true;
            }
            double seg = s.Phase == Phase.Study ? Math.Max(0, (s.LastSeen - s.SegmentStart).TotalSeconds) : 0;
            if (seg > 0) store.AddRecord(s.SegmentStart, s.LastSeen, s.Done + seg >= s.Total);
            if (away > 3 * 3600 || s.Done + seg >= s.Total - 1) { store.ClearSession(); return false; }
            Prepare(s.Total, s.Parts, s.Break);
            First = s.First;
            done = s.Done + seg;
            breaks = Math.Min(s.Breaks, Parts - 1);
            if (s.Phase == Phase.Rest && (s.RestLeft < 0 || s.RestLeft > away))
            {
                Phase = Phase.Rest;
                restFrom = Native.Seconds();
                restTick = s.RestLeft < 0 ? 0 : restFrom + s.RestLeft - away;
                Save();
            }
            else Study();
            Spare(blocker.Scan());
            return true;
        }

        void Police(double now)
        {
            var here = new HashSet<int>();
            foreach (Found f in blocker.Scan())
            {
                here.Add(f.Pid);
                if (f.Age > 3 && !grace.Contains(f.Pid))
                {
                    // 켜져 있던 프로그램이 뒤늦게 게임으로 밝혀지면 저장할 시간을 준다.
                    grace.Add(f.Pid);
                    graceTick = now + GraceSeconds;
                }
                bool was = grace.Contains(f.Pid);
                if (was && now < graceTick) continue;
                if (was && now < graceTick + CloseWaitSeconds)
                {
                    if (asked.Add(f.Pid)) Blocker.AskToClose(f.Pid);
                    continue;
                }
                if (!Blocker.Kill(f.Pid)) { Failed = f.Game; continue; }
                if (Failed == f.Game) Failed = "";
                if (was) continue;

                // 게임 하나가 프로그램 여러 개를 띄워도 한 번으로 센다.
                double t;
                bool fresh = !lastLogged.TryGetValue(f.Game, out t) || now - t > 10;
                lastLogged[f.Game] = now;
                if (!fresh) continue;
                BlockCount++;
                LastBlocked = f.Game;
                LastBlockedAt = DateTime.Now;
                store.AddEvent(LastBlockedAt, f.Game);
                if (Blocked != null) Blocked(f.Game);
            }
            grace.IntersectWith(here);
        }
    }
}
