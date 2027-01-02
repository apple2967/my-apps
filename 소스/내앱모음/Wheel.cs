using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace StudyTimer
{
    // 위아래로 돌리는 숫자 휠. 위로 갈수록 큰 수이고, 끝에 닿으면 처음으로 이어진다.
    // 마우스 휠, 끌기(튕기면 더 돌아감), 위아래 숫자 누르기, 화살표 키, 숫자 입력이 모두 된다.
    class Wheel : FrameworkElement
    {
        public Func<int, int> Next, Prev;
        public string Format = "0", Unit = "";
        public double Size = 38, Row = 40;       // 가운데 숫자 크기, 한 칸 높이
        public event Action<int, int> Changed;   // 새 값, 방향(+1 / -1)
        public event Action<int> Typed;          // 숫자를 직접 쳤을 때
        public event Action Submit;

        int value;
        double off, speed, wheel, lastY, moved;  // off: 가운데에서 벗어난 정도(칸)
        bool held, running;
        readonly Stopwatch watch = new Stopwatch();
        double lastTime, lastMove;
        string typed = "";
        double typedAt = -10;

        public Wheel()
        {
            Focusable = true;
            FocusVisualStyle = null;
            Cursor = Cursors.SizeNS;
            ClipToBounds = true;
            InputMethod.SetIsInputMethodEnabled(this, false);
            watch.Start();
        }

        public int Value { get { return value; } }
        double Now { get { return watch.Elapsed.TotalSeconds; } }

        public void Set(int v)
        {
            if (v == value) return;
            value = v;
            InvalidateVisual();
        }

        void Step(int dir)
        {
            value = dir > 0 ? Next(value) : Prev(value);
            off -= dir;
            typed = "";
            if (Changed != null) Changed(value, dir);
        }

        // 손으로 끈 만큼 칸을 넘긴다.
        void Cross()
        {
            while (off > 0.5) Step(1);
            while (off < -0.5) Step(-1);
        }

        void Run()
        {
            if (!SystemParameters.ClientAreaAnimation) { off = speed = 0; InvalidateVisual(); return; }
            if (running) return;
            running = true;
            lastTime = Now;
            CompositionTarget.Rendering += Frame;
        }

        void Frame(object o, EventArgs e)
        {
            double t = Now, dt = Math.Min(0.05, t - lastTime);
            lastTime = t;
            if (held) return;
            if (Math.Abs(speed) > 1.2)
            {
                off += speed * dt;
                speed *= Math.Exp(-3.4 * dt);
                Cross();
            }
            else
            {
                speed = 0;
                off *= Math.Exp(-15 * dt);
                if (Math.Abs(off) < 0.004)
                {
                    off = 0;
                    running = false;
                    CompositionTarget.Rendering -= Frame;
                }
            }
            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext dc)
        {
            dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));
            if (Next == null) return;
            double cx = ActualWidth / 2, cy = ActualHeight / 2;
            if (IsKeyboardFocused)
                dc.DrawRoundedRectangle(Look.Pale, null, new Rect(cx - Size * 0.73, cy - Size * 0.54, Size * 1.46, Size * 1.08), Size * 0.24, Size * 0.24);

            int up = value, down = value;
            Draw(dc, value, off, cx, cy);
            for (int i = 1; i <= 2; i++)
            {
                up = Next(up);
                down = Prev(down);
                Draw(dc, up, off - i, cx, cy);
                Draw(dc, down, off + i, cx, cy);
            }
            if (Unit.Length > 0)
            {
                FormattedText u = Look.Text(this, Unit, Size * 0.42, FontWeights.SemiBold, Look.Soft);
                dc.DrawText(u, new Point(cx + Size * 0.78, cy + Size * 0.36 - u.Baseline));
            }
        }

        // place: 가운데가 0, 위가 음수, 아래가 양수
        void Draw(DrawingContext dc, int v, double place, double cx, double cy)
        {
            double far = Math.Abs(place);
            if (far > 1.9) return;
            double scale = 1 - 0.42 * Math.Min(1, far), alpha = far < 1 ? 1 - 0.68 * far : Math.Max(0, 0.32 - 0.36 * (far - 1));
            if (alpha < 0.02) return;
            FormattedText t = Look.Text(this, v.ToString(Format, CultureInfo.InvariantCulture), Size, FontWeights.Bold, Look.Ink);
            dc.PushOpacity(alpha);
            dc.PushTransform(new TranslateTransform(cx, cy + place * Row));
            dc.PushTransform(new ScaleTransform(scale, scale));
            dc.DrawText(t, new Point(-t.Width / 2, -t.Height / 2));
            dc.Pop();
            dc.Pop();
            dc.Pop();
        }

        protected override void OnMouseWheel(MouseWheelEventArgs e)
        {
            e.Handled = true;
            speed = 0;
            int n = Notches(ref wheel, e.Delta);
            for (int i = 0; i < Math.Abs(n); i++) Step(Math.Sign(n));
            if (n != 0) Run();
        }

        // 터치패드는 아주 작은 값이 여러 번 오기 때문에 한 칸만큼 모아서 넘긴다. 방향이 바뀌면 바로 따라간다.
        public static int Notches(ref double sum, int delta)
        {
            if (Math.Sign(delta) != Math.Sign(sum)) sum = 0;
            sum += delta;
            int n = (int)(sum / 120);
            sum -= n * 120;
            return n;
        }

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            Focus();
            CaptureMouse();
            held = true;
            speed = moved = 0;
            lastY = e.GetPosition(this).Y;
            lastMove = Now;
            e.Handled = true;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (!held) return;
            double y = e.GetPosition(this).Y, dy = y - lastY, t = Now, dt = Math.Max(0.004, t - lastMove);
            if (dy == 0) return;
            lastY = y;
            lastMove = t;
            moved += Math.Abs(dy);
            off += dy / Row;
            speed = speed * 0.6 + dy / Row / dt * 0.4;
            Cross();
            InvalidateVisual();
        }

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            if (!held) return;
            held = false;
            ReleaseMouseCapture();
            if (moved < 4)
            {
                // 위아래에 흐리게 보이는 숫자를 누르면 그 숫자로 넘어간다.
                double d = e.GetPosition(this).Y - ActualHeight / 2;
                if (Math.Abs(d) > Row * 0.55) Step(d < 0 ? 1 : -1);
                speed = 0;
            }
            else if (Now - lastMove > 0.08) speed = 0;
            else speed = Math.Max(-28, Math.Min(28, speed));
            Run();
        }

        protected override void OnLostMouseCapture(MouseEventArgs e) { if (held) { held = false; speed = 0; Run(); } }
        protected override void OnGotKeyboardFocus(KeyboardFocusChangedEventArgs e) { typed = ""; InvalidateVisual(); }
        protected override void OnLostKeyboardFocus(KeyboardFocusChangedEventArgs e) { typed = ""; InvalidateVisual(); }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            int d = e.Key >= Key.D0 && e.Key <= Key.D9 ? e.Key - Key.D0 : e.Key >= Key.NumPad0 && e.Key <= Key.NumPad9 ? e.Key - Key.NumPad0 : -1;
            if (e.Key == Key.Up || e.Key == Key.Down) { speed = 0; Step(e.Key == Key.Up ? 1 : -1); Run(); }
            else if (e.Key == Key.Enter) { if (Submit != null) Submit(); }
            else if (d >= 0)
            {
                typed = typed.Length == 1 && Now - typedAt < 1.5 ? typed + d : d.ToString();
                typedAt = Now;
                off = speed = 0;
                if (Typed != null) Typed(int.Parse(typed, CultureInfo.InvariantCulture));
                InvalidateVisual();
            }
            else return;
            e.Handled = true;
        }
    }
}
