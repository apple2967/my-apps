using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;

namespace StudyTimer
{
    // 접었을 때 다른 창 위에 떠 있는 작은 타이머. 처음에는 오른쪽 위에 고정돼 있고,
    // 핀을 누르면 고정이 풀려서 끌어 옮길 수 있다.
    class Mini
    {
        readonly Window win;
        readonly TextBlock remain, line;
        readonly Dial dial = new Dial { Small = true };
        readonly Store store;
        IntPtr handle;
        static readonly Brush Calm = new SolidColorBrush(Color.FromRgb(0xA9, 0xC9, 0xBB));
        static readonly Brush Alert = new SolidColorBrush(Color.FromRgb(0xFF, 0xB0, 0x8F));

        public event Action Expand;

        public Mini(Store s)
        {
            store = s;
            win = (Window)Ui.Load("mini.xaml");
            win.WindowStartupLocation = WindowStartupLocation.Manual;
            win.FontFamily = Look.Font;
            remain = (TextBlock)win.FindName("remain");
            line = (TextBlock)win.FindName("line");
            ((Border)win.FindName("dialHost")).Child = dial;
            win.SourceInitialized += delegate
            {
                handle = new WindowInteropHelper(win).Handle;
                Native.MakeFloating(handle);
            };
            win.Closing += delegate(object o, System.ComponentModel.CancelEventArgs e)
            {
                if (closing) return;
                e.Cancel = true;
                if (Expand != null) Expand();
            };
            mark = (System.Windows.Shapes.Path)win.FindName("pinMark");
            pin = (Button)win.FindName("pin");
            pin.Click += delegate
            {
                store.MiniPinned = !store.MiniPinned;
                store.MiniX = win.Left;
                store.MiniY = win.Top;
                store.SaveSettings();
                Place();
            };
            // 글이 길어져 창이 넓어져도 오른쪽 끝은 제자리에 있게 한다.
            win.SizeChanged += delegate(object o, SizeChangedEventArgs e)
            {
                if (!placed) return;
                if (store.MiniPinned) { Place(); return; }
                double grow = e.NewSize.Width - e.PreviousSize.Width;
                double mid = SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth / 2;
                if (grow != 0 && win.Left + e.PreviousSize.Width / 2 > mid) win.Left -= grow;
            };
            win.MouseLeftButtonDown += delegate
            {
                pressed = true;
                if (store.MiniPinned) return;
                double x = win.Left, y = win.Top;
                if (Mouse.LeftButton == MouseButtonState.Pressed) win.DragMove();
                pressed = false;
                if (Math.Abs(win.Left - x) + Math.Abs(win.Top - y) < 4) { if (Expand != null) Expand(); return; }
                Keep();
                store.MiniX = win.Left;
                store.MiniY = win.Top;
                store.SaveSettings();
            };
            win.MouseLeftButtonUp += delegate
            {
                if (pressed && store.MiniPinned && Expand != null) Expand();
                pressed = false;
            };
        }

        readonly Button pin;
        readonly System.Windows.Shapes.Path mark;
        bool pressed;

        // 고정 자리는 오른쪽 위. 최대화한 창의 닫기 단추를 가리지 않게 조금 내려 둔다.
        void Place()
        {
            Rect a = SystemParameters.WorkArea;
            if (store.MiniPinned || double.IsNaN(store.MiniX))
            {
                win.Left = a.Right - win.ActualWidth + 2;
                win.Top = a.Top + 28;
            }
            else
            {
                win.Left = store.MiniX;
                win.Top = store.MiniY;
                Keep();
            }
            mark.Fill = store.MiniPinned ? mark.Stroke : Brushes.Transparent;
            pin.ToolTip = store.MiniPinned ? "고정됨. 누르면 옮길 수 있어요" : "오른쪽 위에 고정";
            ((FrameworkElement)win.Content).ToolTip = store.MiniPinned ? "누르면 커져요" : "끌면 옮겨지고, 누르면 커져요";
        }

        bool closing, placed;
        public void Close() { closing = true; win.Close(); }
        public bool Visible { get { return win.IsVisible; } }

        public void Show()
        {
            if (win.IsVisible) return;
            win.Left = -9999;   // 자리를 잡기 전에 다른 곳에서 깜빡이지 않게
            win.Show();
            win.UpdateLayout();
            Place();
            placed = true;
            Native.KeepOnTop(handle);
        }

        // 모니터를 뺐거나 화면 밖으로 끌었어도 항상 보이는 곳에 둔다.
        void Keep()
        {
            double l = SystemParameters.VirtualScreenLeft, t = SystemParameters.VirtualScreenTop;
            double r = l + SystemParameters.VirtualScreenWidth, b = t + SystemParameters.VirtualScreenHeight;
            win.Left = Math.Max(l - 12, Math.Min(win.Left, r - win.ActualWidth + 12));
            win.Top = Math.Max(t - 12, Math.Min(win.Top, b - win.ActualHeight + 12));
        }

        public void Hide() { placed = false; if (win.IsVisible) win.Hide(); }

        public void Update(string time, string text, bool alert, List<Arc> arcs)
        {
            if (remain.Text != time) remain.Text = time;
            line.Text = text;
            line.Foreground = alert ? Alert : Calm;
            dial.Set(DateTime.Now, DateTime.Now, 0, arcs);
        }

        // 다른 창에 밀리지 않게 하고, 해상도나 모니터가 바뀌면 고정 자리로 다시 옮긴다.
        public void StayOnTop()
        {
            if (!win.IsVisible) return;
            if (store.MiniPinned) Place();
            Native.KeepOnTop(handle);
        }
    }
}
