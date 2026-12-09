using System;
using System.Reflection;
using BepInEx.Configuration;
using HarmonyLib;
using Noesis;


namespace AlternativeGameInterface
{
    /// <summary>
    /// [General] LoadScreenInfo: a line under the progress bar of the loading screen with this mod's name and version (made once, kept after
    /// every change of the load screen's text, LoadScreen.LoadText).
    /// </summary>
    public partial class AlternativeGameInterfacePlugin
    {
        ConfigEntry<bool> _loadInfo;
        static string _loadInfoText = "";
        static WeakReference _loadInfoBlock = new WeakReference(null);
        static Type _lsViewType;
        static bool _loadInfoWarned;

        void HookLoadInfo(Harmony harmony, Assembly asm)
        {
            _loadInfo = Config.Bind("General", "LoadScreenInfo", true, "Show this mod's name and version under the progress bar of the loading screen.");
            if (!_loadInfo.Value) return;
            var ls = asm.GetType("SeaPower.LoadScreen");
            var set = ls == null ? null : ls.GetProperty("LoadText", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic) == null ? null
                : ls.GetProperty("LoadText", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).GetSetMethod(true);
            _lsViewType = asm.GetType("SeapowerUI.LoadScreenView");
            if (set == null || _lsViewType == null) { Trace("loading screen info: LoadScreen.LoadText / LoadScreenView not found"); return; }
            harmony.Patch(set, postfix: Hm("LoadTextPostfix"));
            Trace("patched LoadScreen.LoadText (mods on the loading screen)");
            LoadTextPostfix();   // the screen that is already up gets the line (and a mod's picture) at once, not at the next load step
        }

        static void LoadTextPostfix()
        {
            try
            {
                var a = Active;
                if ((object)a == null) return;
                a.RerollFirstBackground();   // the very first loading screen is running: its picture is replaced as soon as the mod can act
                if (a._loadInfo == null || !a._loadInfo.Value) return;
                string text = ModsLine();
                var box = _loadInfoBlock.Target as Border;
                if (box != null && text == _loadInfoText) return;
                if (box == null)
                {
                    var inst = _lsViewType.GetProperty("Instance", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.FlattenHierarchy);
                    var view = inst == null ? null : inst.GetValue(null, null) as UserControl;
                    var grid = view == null ? null : view.Content as Grid;
                    if (grid == null) { if (!_loadInfoWarned) { _loadInfoWarned = true; Trace("loading screen info: no view yet (view " + (view != null) + ")"); } return; }
                    // the look of the game's loading tip (dark grey panel, thin border, 14 pt light text), but made of opaque solid colours: the tip's own translucent
                    // background / border brush and Opacity gave coloured dashes along the edges and a brighter, denser panel when copied (screenshots of 2.4.0 builds)
                    var tb = new TextBlock { FontSize = 14f, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, IsHitTestVisible = false, Foreground = new SolidColorBrush(Color.FromRgb(214, 216, 220)), UseLayoutRounding = true };
                    box = new Border
                    {
                        Child = tb, Background = new SolidColorBrush(Color.FromRgb(44, 48, 52)), BorderBrush = new SolidColorBrush(Color.FromRgb(70, 74, 80)), BorderThickness = new Thickness(1f),
                        Padding = new Thickness(10f, 6f, 10f, 6f), Margin = new Thickness(0f, 12f, 0f, 0f), UseLayoutRounding = true,
                        HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top, IsHitTestVisible = false
                    };
                    Grid.SetRow(box, 2); Grid.SetColumn(box, 1);
                    grid.Children.Add(box);
                    SnapPanelToDevicePixels(box, view);
                    _loadInfoBlock = new WeakReference(box);
                    Trace("loading screen info: line added");
                }
                _loadInfoText = text;
                ((TextBlock)box.Child).Text = text;
                box.Visibility = text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
            }
            catch (Exception e) { Trace("loading screen info: " + e.Message); }
        }

        static float _startupDoneSince = -1f;

        /// <summary>
        /// The mod was started after the game's first load screen had already finished (Keel waits for its end; Anchor Chain starts the mods
        /// at its "Done"): the postfix of the load coroutine will never see that end. LoadScreen.LoadText stays "Done" after it; seen for more
        /// than a second with no finished screen counted, the first load screen is taken as finished.
        /// </summary>
        void StartupLoadScreenStep()
        {
            if (LoadScreenDone || LoadScreenCount > 0 || _lsType == null) return;
            try
            {
                var sg = _lsType.Assembly.GetType("SeaPower.Singleton`1");
                var gt = sg == null ? null : sg.MakeGenericType(_lsType);
                var exists = gt == null ? null : gt.GetMethod("InstanceExists", BindingFlags.Static | BindingFlags.Public);
                if (exists == null || !(bool)exists.Invoke(null, new object[] { false })) return;
                var inst = gt.GetProperty("Instance", BindingFlags.Static | BindingFlags.Public).GetValue(null, null);
                var text = inst == null ? null : Get(inst, "LoadText") as string;
                if (text != "Done") { _startupDoneSince = -1f; return; }
                float now = UnityEngine.Time.unscaledTime;
                if (_startupDoneSince < 0f) { _startupDoneSince = now; return; }
                if (now - _startupDoneSince < 1f) return;
                LoadScreenDone = true; ModsChanged = true; LoadScreenCount++;
                Trace("the first load screen was already finished when the mod started (LoadText Done): hooks go in now");
                // the settings hub waits for the end of the load-screen coroutine, which is already over: give it its signal
                try
                {
                    var m = typeof(Rgreat.Hub.SettingsHub).GetMethod("LoadScreenPostfix", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
                    if (m != null) { m.Invoke(null, new object[] { false }); Trace("settings hub: menu entries installed"); }
                    else Trace("settings hub: LoadScreenPostfix not found");
                }
                catch (Exception e2) { Trace("settings hub late install: " + e2.Message); }
            }
            catch (Exception e) { _startupDoneSince = -1f; Trace("startup load screen check: " + e.Message); }
        }

        /// <summary>The line: this mod's name and version.</summary>
        static string ModsLine()
        {
            return "Alternative Game Interface " + PluginVersion;
        }

        /// <summary>
        /// 2.10.4: the right edge of the panel showed a 1 px column of junk in OTHER UI's colours (screenshots
        /// of 2.10.0 - 2.10.2) on a screen whose UI scale has a fraction (2560x1440 = 4/3): the centred panel's
        /// edges land between the screen's physical pixels, and the game's redraws (the progress bar, the load
        /// text) leave the fractional edge column painted with whatever was there before - the junk appeared
        /// only after the first redraws. 2.10.3 stopped relying on the centring at all: HorizontalAlignment
        /// Left, the size rounded up to whole device pixels, explicit margins - both vertical edges whole pixel
        /// columns BY CONSTRUCTION, and the junk went away. But the margin counts from the panel's CELL, while
        /// 2.10.3 centred over the whole grid: the load screen's columns are * | 3* | *, so the panel sat one
        /// left column (1/5 of the grid) too far right (the user's screenshot of 2.10.3). Now the placement is
        /// computed inside the cell: the left edge goes to round((cellLeft + (cellW - panelW) * scaleX / 2))
        /// device pixels - exactly the game's own centring of the snapped panel, rounded - the top edge to the
        /// device position of the rows above plus the panel's 12 UI gap, rounded; the clip keeps everything
        /// inside the panel's own edges. Without the scale (an older game build) or without the grid's column
        /// definitions nothing changes at all.
        /// </summary>
        static void SnapPanelToDevicePixels(Border box, UserControl view)
        {
            try
            {
                var grid = box.Parent as Grid;
                var st = view == null ? null : view.FindName("LoadScreen_ScaleTransform") as ScaleTransform;
                double sx = st == null || !(st.ScaleX > 0.0) ? 0.0 : st.ScaleX;
                double sy = st == null || !(st.ScaleY > 0.0) ? sx : st.ScaleY;
                if (sx <= 0.0) { Trace("loading screen info: no scale, the panel is not pixel aligned"); return; }
                var cols = grid == null ? null : grid.ColumnDefinitions;
                int col = Grid.GetColumn(box);
                if (cols == null || cols.Count <= col)
                { Trace("loading screen info: no grid columns, the panel keeps the game's centring"); return; }
                _panelNatW = -1f; _panelNatH = -1f; _panelPlaced = -1.0; _panelPlacedTop = -1.0;   // a new panel is measured anew
                _panelBaseTop = box.Margin.Top;   // the 12 UI gap above the panel (set at creation)
                box.HorizontalAlignment = HorizontalAlignment.Left;   // the placement below is explicit, centring fights it
                box.SizeChanged += (o, e) =>
                {
                    try
                    {
                        var b = o as Border;
                        double w = e.NewSize.Width, h = e.NewSize.Height;
                        if (b == null || w <= 0.0 || h <= 0.0) return;
                        if (_panelNatW <= 0f) { _panelNatW = (float)w; _panelNatH = (float)h; }   // the natural (text) size, once
                        double nw = Math.Ceiling(_panelNatW * sx) / sx, nh = Math.Ceiling(_panelNatH * sy) / sy;
                        if (Math.Abs(b.Width - nw) > 0.001 || Math.Abs(b.Height - nh) > 0.001)
                        {
                            b.Width = (float)nw; b.Height = (float)nh;   // Noesis sizes are float
                            Trace("loading screen info: the panel snapped to device pixels (" + w.ToString("0.##") + " x " + h.ToString("0.##") + " -> " + nw.ToString("0.##") + " x " + nh.ToString("0.##") + " UI at scale " + sx.ToString("0.###") + ")");
                        }
                        b.Clip = new RectangleGeometry(new Rect(0f, 0f, (float)nw, (float)nh));   // nothing beyond the panel's own edges
                        PlacePanel(b, sx, sy);
                    }
                    catch (Exception ex) { Trace("loading screen info snap: " + ex.Message); }
                };
                box.LayoutUpdated += (o, e) =>
                {
                    try { var b = o as Border; if (b != null && _panelNatW > 0f) PlacePanel(b, sx, sy); }
                    catch (Exception ex) { Trace("loading screen info snap: " + ex.Message); }
                };
                if (grid != null) grid.LayoutUpdated += (o, e) =>
                {
                    try { if (_panelNatW > 0f && box.Width > 0f) PlacePanel(box, sx, sy); }
                    catch (Exception ex) { Trace("loading screen info snap: " + ex.Message); }
                };
            }
            catch (Exception e) { Trace("loading screen info snap: " + e.Message); }
        }

        /// <summary>Device-pixel placement inside the panel's own cell: explicit margins, centred in the column (see SnapPanelToDevicePixels).</summary>
        static void PlacePanel(Border b, double sx, double sy)
        {
            var grid = b.Parent as Grid;
            if (grid == null || _panelNatW <= 0f) return;
            var cols = grid.ColumnDefinitions;
            int col = Grid.GetColumn(b);
            if (cols == null || cols.Count <= col) return;
            double cellL = 0.0, cellW = cols[col].ActualWidth;   // the cell's left edge and width, UI units
            for (int i = 0; i < col; i++) cellL += cols[i].ActualWidth;
            if (cellW <= 0.0) return;
            double nw = Math.Ceiling(_panelNatW * sx) / sx;
            double x0 = Math.Round((cellL + (cellW - nw) / 2.0) * sx);   // device x of the left edge: the cell-centred position, rounded
            double rowsH = 0.0;   // device height of the rows above the panel's row
            var rows = grid.RowDefinitions;
            if (rows != null && rows.Count >= 2) rowsH = (rows[0].ActualHeight + rows[1].ActualHeight) * sy;
            double y0 = Math.Round(rowsH + _panelBaseTop * sy);   // device y of the top edge
            double ml = x0 / sx - cellL, mt = y0 / sy - (rowsH / sy);   // the margins count from the cell, not the grid
            var m = b.Margin;
            if (Math.Abs(m.Left - ml) > 0.001 || Math.Abs(m.Top - mt) > 0.001)
            {
                b.Margin = new Thickness((float)ml, (float)mt, 0f, 0f);
                if (_panelPlaced != x0 || _panelPlacedTop != y0)
                    Trace("loading screen info: the panel placed on device pixels (cell left " + Math.Round(cellL * sx).ToString("0") + ", left " + x0.ToString("0") + ", top " + y0.ToString("0") + " px, cell " + (cellW * sx).ToString("0") + " x " + (grid.ActualHeight * sy).ToString("0") + ", scale " + sx.ToString("0.###") + "/" + sy.ToString("0.###") + ")");
                _panelPlaced = x0; _panelPlacedTop = y0;
            }
        }

        static float _panelNatW = -1f, _panelNatH = -1f;   // the panel's natural (text) size, UI units
        static double _panelBaseTop = 12.0;                // the panel's own top gap, UI units
        static double _panelPlaced = -1.0, _panelPlacedTop = -1.0;
    }
}
