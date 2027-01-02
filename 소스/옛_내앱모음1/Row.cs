using System;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace MyApps
{
    // 목록의 한 줄: 그림, 이름, 지금 상태, 버튼 하나
    class Row
    {
        public readonly Grid View = new Grid { Height = 78 };
        public readonly string Id;
        public AppInfo Info;
        public int Percent = -1;          // 받는 중이면 0~100
        public string Problem = "";

        readonly Border icon = new Border { Width = 50, Height = 50, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center };
        readonly TextBlock name = new TextBlock { FontSize = 16.5, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
        readonly TextBlock state = new TextBlock { FontSize = 13, Margin = new Thickness(0, 3, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis };
        readonly Border fill = new Border { CornerRadius = new CornerRadius(2), HorizontalAlignment = HorizontalAlignment.Left };
        readonly Border track = new Border { Height = 4, CornerRadius = new CornerRadius(2), Margin = new Thickness(0, 7, 0, 0) };
        readonly Button act = new Button { Width = 84, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Padding = new Thickness(0) };
        string shown;

        public Row(AppInfo a, Action<Row> go)
        {
            Id = a.Id;
            Info = a;
            View.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(66) });
            View.ColumnDefinitions.Add(new ColumnDefinition());
            View.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(98) });
            name.SetResourceReference(TextBlock.ForegroundProperty, "Ink");
            fill.SetResourceReference(Border.BackgroundProperty, "Focus");
            track.SetResourceReference(Border.BackgroundProperty, "Line");
            track.Child = fill;
            var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            words.Children.Add(name);
            words.Children.Add(state);
            words.Children.Add(track);
            Grid.SetColumn(words, 1);
            Grid.SetColumn(act, 2);
            View.Children.Add(icon);
            View.Children.Add(words);
            View.Children.Add(act);
            act.Click += delegate { go(this); };
        }

        public void Show()
        {
            bool web = Info.Kind == "web";
            string path = web ? null : Feed.Where(Info);
            Version have = path == null ? null : Feed.VersionOf(path);
            bool later = path != null && Info.Version > have;
            name.Text = Info.Name;

            string s;
            if (Percent >= 0) s = (path == null ? "받는 중 " : "새 버전 받는 중 ") + Percent + "%";
            else if (Problem.Length > 0) s = Problem;
            else if (web) s = Info.About;
            else if (path == null) s = Info.About;
            else if (later && Waiting(path)) s = Info.VersionText + " 준비됨. 앱에서 초록 버튼을 누르세요";
            else s = have.Major + "." + have.Minor + " 버전";
            state.Text = s;
            state.ToolTip = s;
            state.SetResourceReference(TextBlock.ForegroundProperty, Problem.Length > 0 && Percent < 0 ? "Stop" : "Soft");

            track.Visibility = Percent >= 0 ? Visibility.Visible : Visibility.Collapsed;
            fill.Width = Math.Max(4, 2.2 * Math.Max(0, Percent));
            track.Width = 220;
            track.HorizontalAlignment = HorizontalAlignment.Left;

            bool open = web || path != null;
            act.Content = open ? "열기" : "받기";
            act.SetResourceReference(FrameworkElement.StyleProperty, open ? "Soft2" : "Main");
            act.IsEnabled = open || Percent < 0;
            AutomationProperties.SetName(act, Info.Name + " " + act.Content);
            ShowIcon();
        }

        bool Waiting(string path)
        {
            return File.Exists(Path.Combine(Path.GetDirectoryName(path), "업데이트", Info.Id + "-" + Info.VersionText + ".exe"));
        }

        void ShowIcon()
        {
            string f = Feed.IconFile(Info);
            string key = f ?? "글자" + Info.Name;
            if (key == shown) return;
            if (f != null)
            {
                try
                {
                    var b = new BitmapImage();
                    using (FileStream s = File.OpenRead(f))
                    {
                        b.BeginInit();
                        b.CacheOption = BitmapCacheOption.OnLoad;
                        b.StreamSource = s;
                        b.EndInit();
                    }
                    var img = new Image { Source = b };
                    RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
                    icon.Background = null;
                    icon.Child = img;
                    shown = key;
                    return;
                }
                catch (IOException) { }
                catch (NotSupportedException) { }
                catch (FileFormatException) { }
            }
            // 그림을 아직 못 받았으면 이름의 첫 글자
            icon.CornerRadius = new CornerRadius(13);
            icon.SetResourceReference(Border.BackgroundProperty, "FocusPale");
            var t = new TextBlock { Text = Info.Name.Substring(0, 1), FontSize = 20, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            t.SetResourceReference(TextBlock.ForegroundProperty, "FocusDeep");
            icon.Child = t;
            shown = key;
        }
    }
}
