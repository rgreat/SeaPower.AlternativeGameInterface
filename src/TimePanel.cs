using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using BepInEx.Configuration;
using Noesis;

namespace AlternativeGameInterface
{
    /// <summary>
    /// DragTimePanel (1.7.0): the mission HUD's time panel (TimeCompressionView: date / time, x speed, rewind, play / pause, fast forward) sits in the
    /// top right corner (Canvas.Top / Canvas.Right of its Grid). Pressing it anywhere but on a button and dragging moves it (no resizing); a
    /// double-click puts it back. The place is remembered (TimePanelPosition).
    /// </summary>
    /// <remarks>
    /// NotificationsButton (2.10.0): beta 261216 adds a toggle button at the left edge of the time panel (the alarm clock icon and the "&gt;" /
    /// "&lt;" arrow) that opens the game's "Notifications list" window (SeapowerUI.SeaPower.AlarmClock.ToggleList). The game anchors it to the
    /// panel's *width* (Canvas.Right = the panel's ActualWidth), so once the panel is dragged the button stays behind. Like the mission timer it
    /// follows the panel (flush at its left edge); dragging the button itself gives it a place of its own (NotificationsButton); a double-click
    /// puts it back at the panel. Dragging starts only after the mouse moves a few pixels and steals the mouse capture, so a plain click still
    /// toggles the list and a drag does not.
    /// </remarks>
    public partial class AlternativeGameInterfacePlugin
    {
        ConfigEntry<bool> _timeDrag;
        const string TimeKey = "Time Panel";      // its place is kept like a window's: [Layouts] and the desktops (X, Y from the left / top; no size)
        const float TimeDefR = 6.4f, TimeDefT = 26f;   // desktop mode, nothing saved: a little lower and to the left of the corner (distance from the right / top)
        const string TimerKey = "Time Remaining"; // the mission timer under the panel: its own place once dragged (X, Y from the left / top)
        const string NotifKey = "Notifications Button"; // the alarm clock / notifications list toggle at the panel's left edge
        bool _timerBusy;
        bool _notifBusy;
        WeakReference _timeGrid;
        float _timeNext; bool _timeBusy;
        static readonly ConditionalWeakTable<object, object> TimeAttached = new ConditionalWeakTable<object, object>();

        void BindTimePanelConfig()
        {
            _timeDrag = Config.Bind("InMission", "DragTimePanel", true,
                "The time panel of the mission HUD (date / time, speed, play / pause) can be dragged with the mouse by its frame, the speed text or the gaps between its buttons; " +
                "double-click it to put it back in the corner. The notifications list toggle at its left edge (beta 261216) follows the panel and can be dragged by itself too " +
                "(a plain click still toggles the list, a drag does not); double-click the button to put it back at the panel.");
            // the place: [Layouts] "Time Panel" = x,y,auto,auto (written by the plugin; empty = the game's place, in desktop mode a little lower and to the left)
            var e = BindLayout(TimeKey);
            Layout l;
            if (Layout.TryParse(e.Value, out l)) _saved[TimeKey] = l;
            var et = BindLayout(TimerKey);
            if (Layout.TryParse(et.Value, out l)) _saved[TimerKey] = l;
            var en = BindLayout(NotifKey);
            if (Layout.TryParse(en.Value, out l)) _saved[NotifKey] = l;
        }

        void TimePanelStep(float now)
        {
            if (_timeDrag == null || !_timeDrag.Value || now < _timeNext) return;
            _timeNext = now + 0.5f;
            try
            {
                var grid = _timeGrid == null ? null : _timeGrid.Target as Grid;
                if (grid != null && !grid.IsLoaded) grid = null;
                if (grid == null)
                {
                    if (!InMission()) return;
                    var view = MainGameViewInstance() as FrameworkElement;
                    if (view == null || !view.IsLoaded) return;
                    grid = FindTimeGrid(view);
                    if (grid == null) return;
                    _timeGrid = new WeakReference(grid);
                }
                object done;
                if (!TimeAttached.TryGetValue(grid, out done))
                {
                    TimeAttached.Add(grid, this);
                    Attach(grid);
                    Trace("time panel: draggable");
                }
                if (!_timeBusy) ApplyTimePos(grid);
            }
            catch (Exception e) { _timeNext = now + 5f; Trace("TimePanelStep: " + e.Message); }
        }

        static Grid FindTimeGrid(FrameworkElement view)
        {
            var stack = new Stack<DependencyObject>(); stack.Push(view);
            int budget = 6000;
            while (stack.Count > 0 && --budget > 0)
            {
                var e = stack.Pop();
                if (e is Canvas)
                {
                    var dc = ((FrameworkElement)e).DataContext;
                    if (dc != null && dc.GetType().Name == "TimeCompressionViewModel" && VisualTreeHelper.GetChildrenCount(e) > 0)
                    {
                        var g = VisualTreeHelper.GetChild(e, 0) as Grid;
                        if (g != null) return g;
                    }
                }
                for (int k = VisualTreeHelper.GetChildrenCount(e) - 1; k >= 0; k--) { var c = VisualTreeHelper.GetChild(e, k); if (c != null) stack.Push(c); }
            }
            return null;
        }

        /// <summary>The time panel's place now (X from the left, Y from the top), for the desktop snapshot.</summary>
        bool TimePanelNow(out Layout l)
        {
            l = default(Layout);
            var grid = _timeGrid == null ? null : _timeGrid.Target as Grid;
            if (grid == null || !grid.IsLoaded) return false;
            var canvas = VisualTreeHelper.GetParent(grid) as FrameworkElement;
            if (canvas == null || canvas.ActualWidth < 1f) return false;
            l = new Layout { X = (float)Math.Round(canvas.ActualWidth - NaN0(Canvas.GetRight(grid)) - grid.ActualWidth), Y = (float)Math.Round(NaN0(Canvas.GetTop(grid))), W = float.NaN, H = float.NaN };
            return true;
        }

        static float NaN0(float v) { return float.IsNaN(v) ? 0f : v; }

        // the saved place, kept inside the canvas
        void ApplyTimePos(Grid grid)
        {
            var canvas = VisualTreeHelper.GetParent(grid) as FrameworkElement;
            if (canvas == null || canvas.ActualWidth < 1f) return;
            float r = NaN0(Canvas.GetRight(grid)), t = NaN0(Canvas.GetTop(grid));
            Layout l;
            if (_saved.TryGetValue(TimeKey, out l) && !float.IsNaN(l.X) && !float.IsNaN(l.Y)) { r = canvas.ActualWidth - l.X - grid.ActualWidth; t = l.Y; }
            else if (_windowedMap != null && _windowedMap.Value) { r = TimeDefR; t = TimeDefT; }
            ClampTime(grid, canvas, ref r, ref t);
            if (Math.Abs(NaN0(Canvas.GetRight(grid)) - r) > 0.01f) Canvas.SetRight(grid, r);
            if (Math.Abs(NaN0(Canvas.GetTop(grid)) - t) > 0.01f) Canvas.SetTop(grid, t);
            MoveTimeFollowers(grid);
        }

        // 0.9.0: the mission timer ("Time Remaining") is a second child of the same Canvas, under the controls. By default it follows the panel
        // (the same Canvas.Right, under its bottom edge); dragged by itself it gets a place of its own (TimerKey) and stays there; a double-click
        // puts it back under the panel. It is made hit-testable here (the game has IsHitTestVisible=False).
        static readonly ConditionalWeakTable<object, object> TimerAttached = new ConditionalWeakTable<object, object>();

        static FrameworkElement TimerOf(Grid grid)
        {
            var canvas = VisualTreeHelper.GetParent(grid) as Canvas;
            if (canvas == null) return null;
            // the notifications toggle (261216) is a sibling too; only the timer border counts here
            foreach (var c in canvas.Children) { var f = c as FrameworkElement; if (f != null && !(f is ToggleButton) && !ReferenceEquals(f, grid)) return f; }
            return null;
        }

        /// <summary>The notifications list toggle button of the time panel's canvas, null in the games before 261216.</summary>
        static ToggleButton NotifOf(Grid grid)
        {
            var canvas = VisualTreeHelper.GetParent(grid) as Canvas;
            if (canvas == null) return null;
            foreach (var c in canvas.Children) if (c is ToggleButton) return (ToggleButton)c;
            return null;
        }

        void MoveTimeFollowers(Grid grid)
        {
            var f = TimerOf(grid);
            if (f != null)
            {
                object done;
                if (!TimerAttached.TryGetValue(f, out done)) { TimerAttached.Add(f, this); AttachTimer(f, grid); }
                if (!_timerBusy) PlaceTimer(f, grid);
            }
            var n = NotifOf(grid);
            if (n == null) return;
            object d;
            if (!NotifAttached.TryGetValue(n, out d)) { NotifAttached.Add(n, this); AttachNotif(n, grid); Trace("notifications button: draggable"); }
            if (!_notifBusy) PlaceNotif(n, grid);
        }

        // 2.10.0: the notifications list toggle (beta 261216) follows the panel by default (flush at its left edge, the game anchors it to the
        // panel's width which leaves it behind as soon as the panel is dragged); dragged by itself it gets a place of its own (NotifKey) and stays
        // there; a double-click puts it back at the panel. The drag must not toggle the list: it starts only after the mouse moved 5 px and then
        // steals the mouse capture from the button, which cancels its press (no Click on release).
        static readonly ConditionalWeakTable<object, object> NotifAttached = new ConditionalWeakTable<object, object>();

        void PlaceNotif(FrameworkElement f, Grid grid)
        {
            var canvas = VisualTreeHelper.GetParent(grid) as FrameworkElement;
            if (canvas == null || canvas.ActualWidth < 1f || f.ActualWidth < 1f) return;
            float r, t;
            Layout l;
            if (_saved.TryGetValue(NotifKey, out l) && !float.IsNaN(l.X) && !float.IsNaN(l.Y)) { r = canvas.ActualWidth - l.X - f.ActualWidth; t = l.Y; }
            else { r = NaN0(Canvas.GetRight(grid)) + grid.ActualWidth; t = NaN0(Canvas.GetTop(grid)); }
            ClampTimer(canvas, f, f.ActualWidth, ref r, ref t);
            if (Math.Abs(NaN0(Canvas.GetRight(f)) - r) > 0.01f) Canvas.SetRight(f, r);
            if (Math.Abs(NaN0(Canvas.GetTop(f)) - t) > 0.01f) Canvas.SetTop(f, t);
        }

        void AttachNotif(ToggleButton f, Grid grid)
        {
            bool down = false, dragging = false; Point st0 = new Point(); float r0 = 0f, t0 = 0f;
            // the down handler sits on the button's content, so it runs before the button's own class handler and can stop it
            var inner = f.Content as FrameworkElement;
            if (inner != null) inner.MouseLeftButtonDown += (o, e) =>
            {
                if (e.ClickCount >= 2)
                {
                    _saved.Remove(NotifKey);
                    ConfigEntry<string> le;
                    if (_layoutEntries.TryGetValue(NotifKey, out le)) le.Value = "";
                    e.Handled = true;      // the second click does not toggle the list either
                    PlaceNotif(f, grid);   // back to the panel
                    _dirty = true; _dirtySince = UnityEngine.Time.unscaledTime;
                    return;
                }
                var canvas = VisualTreeHelper.GetParent(f) as FrameworkElement;
                if (canvas == null) return;
                down = true; dragging = false; st0 = e.GetPosition(canvas);
                r0 = NaN0(Canvas.GetRight(f)); t0 = NaN0(Canvas.GetTop(f));
            };
            f.MouseMove += (o, e) =>
            {
                if (!down) return;
                var canvas = VisualTreeHelper.GetParent(f) as FrameworkElement;
                if (canvas == null) return;
                var q = e.GetPosition(canvas);
                if (!dragging)
                {
                    if (Math.Abs(q.X - st0.X) < 5f && Math.Abs(q.Y - st0.Y) < 5f) return;
                    dragging = true; _notifBusy = true;
                    f.ReleaseMouseCapture();  // ends the button's own capture: its press is cancelled (no toggle on release)
                    f.CaptureMouse();         // ours: the moves keep coming while the mouse is outside the button
                }
                float r = r0 - (q.X - st0.X), t = t0 + (q.Y - st0.Y);
                ClampTimer(canvas, f, f.ActualWidth, ref r, ref t);
                Canvas.SetRight(f, r); Canvas.SetTop(f, t);
            };
            f.MouseLeftButtonUp += (o, e) =>
            {
                if (!down) return;
                down = false;
                if (!dragging) return;     // a plain click: the game toggles the list as usual
                dragging = false; _notifBusy = false; f.ReleaseMouseCapture(); e.Handled = true;
                var canvas = VisualTreeHelper.GetParent(f) as FrameworkElement;
                if (canvas == null) return;
                _saved[NotifKey] = new Layout { X = (float)Math.Round(canvas.ActualWidth - NaN0(Canvas.GetRight(f)) - f.ActualWidth), Y = (float)Math.Round(NaN0(Canvas.GetTop(f))), W = float.NaN, H = float.NaN };
                _dirty = true; _dirtySince = UnityEngine.Time.unscaledTime;
            };
        }

        void PlaceTimer(FrameworkElement f, Grid grid)
        {
            var canvas = VisualTreeHelper.GetParent(grid) as Canvas;
            if (canvas == null || canvas.ActualWidth < 1f) return;
            float w = grid.ActualWidth, r, t;
            Layout l;
            if (_saved.TryGetValue(TimerKey, out l) && !float.IsNaN(l.X) && !float.IsNaN(l.Y)) { r = canvas.ActualWidth - l.X - w; t = l.Y; }
            else { r = NaN0(Canvas.GetRight(grid)); t = NaN0(Canvas.GetTop(grid)) + grid.ActualHeight; }
            ClampTimer(canvas, f, w, ref r, ref t);
            if (Math.Abs(NaN0(Canvas.GetRight(f)) - r) > 0.01f) Canvas.SetRight(f, r);
            if (Math.Abs(NaN0(Canvas.GetTop(f)) - t) > 0.01f) Canvas.SetTop(f, t);
        }

        static void ClampTimer(FrameworkElement canvas, FrameworkElement f, float w, ref float r, ref float t)
        {
            r = Math.Max(0f, Math.Min(r, Math.Max(0f, canvas.ActualWidth - w)));
            t = Math.Max(0f, Math.Min(t, Math.Max(0f, canvas.ActualHeight - f.ActualHeight)));
        }

        void AttachTimer(FrameworkElement f, Grid grid)
        {
            bool down = false; Point st0 = new Point(); float r0 = 0f, t0 = 0f;
            f.IsHitTestVisible = true;
            f.MouseLeftButtonDown += (o, e) =>
            {
                var canvas = VisualTreeHelper.GetParent(f) as FrameworkElement;
                if (canvas == null) return;
                if (e.ClickCount >= 2)
                {
                    _saved.Remove(TimerKey);
                    ConfigEntry<string> le;
                    if (_layoutEntries.TryGetValue(TimerKey, out le)) le.Value = "";
                    PlaceTimer(f, grid);        // back under the panel
                    _dirty = true; _dirtySince = UnityEngine.Time.unscaledTime;
                    e.Handled = true; return;
                }
                down = true; _timerBusy = true; st0 = e.GetPosition(canvas); r0 = NaN0(Canvas.GetRight(f)); t0 = NaN0(Canvas.GetTop(f));
                f.CaptureMouse(); e.Handled = true;
            };
            f.MouseMove += (o, e) =>
            {
                if (!down) return;
                var canvas = VisualTreeHelper.GetParent(f) as FrameworkElement;
                if (canvas == null) return;
                var q = e.GetPosition(canvas);
                float r = r0 - (q.X - st0.X), t = t0 + (q.Y - st0.Y);
                ClampTimer(canvas, f, grid.ActualWidth, ref r, ref t);
                Canvas.SetRight(f, r); Canvas.SetTop(f, t);
            };
            f.MouseLeftButtonUp += (o, e) =>
            {
                if (!down) return;
                down = false; _timerBusy = false; f.ReleaseMouseCapture(); e.Handled = true;
                var canvas = VisualTreeHelper.GetParent(f) as FrameworkElement;
                if (canvas == null) return;
                _saved[TimerKey] = new Layout { X = (float)Math.Round(canvas.ActualWidth - NaN0(Canvas.GetRight(f)) - grid.ActualWidth), Y = (float)Math.Round(NaN0(Canvas.GetTop(f))), W = float.NaN, H = float.NaN };
                _dirty = true; _dirtySince = UnityEngine.Time.unscaledTime;
            };
        }

        static void ClampTime(Grid grid, FrameworkElement canvas, ref float r, ref float t)
        {
            r = Math.Max(0f, Math.Min(r, Math.Max(0f, canvas.ActualWidth - grid.ActualWidth)));
            t = Math.Max(0f, Math.Min(t, Math.Max(0f, canvas.ActualHeight - grid.ActualHeight)));
        }

        void Attach(Grid grid)
        {
            bool down = false; Point st0 = new Point(); float r0 = 0f, t0 = 0f;
            grid.MouseLeftButtonDown += (o, e) =>
            {
                var canvas = VisualTreeHelper.GetParent(grid) as FrameworkElement;
                if (canvas == null) return;
                if (e.ClickCount >= 2)
                {
                    _saved.Remove(TimeKey);
                    ConfigEntry<string> le;
                    if (_layoutEntries.TryGetValue(TimeKey, out le)) le.Value = "";
                    Canvas.SetRight(grid, 0f); Canvas.SetTop(grid, 0f);
                    ApplyTimePos(grid);        // the place it has without a saved one
                    _dirty = true; _dirtySince = UnityEngine.Time.unscaledTime;
                    e.Handled = true; return;
                }
                down = true; _timeBusy = true; st0 = e.GetPosition(canvas); r0 = NaN0(Canvas.GetRight(grid)); t0 = NaN0(Canvas.GetTop(grid));
                grid.CaptureMouse(); e.Handled = true;
            };
            grid.MouseMove += (o, e) =>
            {
                if (!down) return;
                var canvas = VisualTreeHelper.GetParent(grid) as FrameworkElement;
                if (canvas == null) return;
                var q = e.GetPosition(canvas);
                float r = r0 - (q.X - st0.X), t = t0 + (q.Y - st0.Y);
                ClampTime(grid, canvas, ref r, ref t);
                Canvas.SetRight(grid, r); Canvas.SetTop(grid, t);
                MoveTimeFollowers(grid);
            };
            grid.MouseLeftButtonUp += (o, e) =>
            {
                if (!down) return;
                down = false; _timeBusy = false; grid.ReleaseMouseCapture(); e.Handled = true;
                var canvas = VisualTreeHelper.GetParent(grid) as FrameworkElement;
                if (canvas == null) return;
                _saved[TimeKey] = new Layout { X = (float)Math.Round(canvas.ActualWidth - NaN0(Canvas.GetRight(grid)) - grid.ActualWidth), Y = (float)Math.Round(NaN0(Canvas.GetTop(grid))), W = float.NaN, H = float.NaN };
                _dirty = true; _dirtySince = UnityEngine.Time.unscaledTime;
            };
        }
    }
}
