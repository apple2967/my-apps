using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Markup;
using System.Windows.Media;

namespace StudyTimer
{
    static class Ui
    {
        static readonly CultureInfo Ko = new CultureInfo("ko-KR");

        public static object Load(string name)
        {
            using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream(name)) return XamlReader.Load(s);
        }

        // 글꼴을 파일로 풀어 두고 쓴다. 안 되면 맑은 고딕으로 보인다.
        public static void PrepareFont(string dir)
        {
            try
            {
                string to = Path.Combine(dir, "fonts");
                Directory.CreateDirectory(to);
                foreach (string f in new[] { "Pretendard-Regular.ttf", "Pretendard-SemiBold.ttf", "Pretendard-Bold.ttf" })
                    using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream(f))
                    {
                        string path = Path.Combine(to, f);
                        if (File.Exists(path) && new FileInfo(path).Length == s.Length) continue;
                        using (FileStream o = File.Create(path)) s.CopyTo(o);
                    }
                Look.Font = new FontFamily(new Uri(to + "\\"), "./#Pretendard, Malgun Gothic");
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        // 시각은 모두 24시간으로 적는다.
        public static string Clock(DateTime t) { return t.ToString("HH:mm", CultureInfo.InvariantCulture); }

        // 오늘이 아니면 "내일 01:30"처럼 날을 붙인다.
        public static string When(DateTime t)
        {
            int d = (t.Date - DateTime.Today).Days;
            return (d == 0 ? "" : d == 1 ? "내일 " : t.ToString("M월 d일 ", Ko)) + Clock(t);
        }
        public static string Day(DateTime t) { return t.ToString("M월 d일 dddd", Ko); }

        public static string Span(double seconds)
        {
            int m = (int)(seconds / 60 + 0.001);
            if (m < 60) return m + "분";
            return (m / 60) + "시간" + (m % 60 > 0 ? " " + (m % 60) + "분" : "");
        }

        public static string Countdown(double seconds)
        {
            int s = (int)Math.Ceiling(seconds);
            return s >= 3600
                ? string.Format("{0}:{1:00}:{2:00}", s / 3600, s / 60 % 60, s % 60)
                : string.Format("{0:00}:{1:00}", s / 60, s % 60);
        }

        public static T Find<T>(FrameworkElement e, string name) where T : class
        {
            var x = e.FindName(name) as T;
            if (x == null) throw new InvalidOperationException("화면 요소가 없어요: " + name);
            return x;
        }
    }
}
