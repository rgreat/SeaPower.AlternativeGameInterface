using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Runtime.CompilerServices;
using BepInEx.Configuration;
using HarmonyLib;
using Noesis;

namespace AlternativeGameInterface
{
    /// <summary>
    /// Unit Reference tabs ([UnitReference] ReferenceTabs): a strip of tabs, one per unit, above the unit page (the right pane of the window).
    /// A double click on a unit in the tree adds a tab for it and shows it; a unit already in the strip is not added twice (the tab is just shown).
    /// A Unit Reference that the game would open as a new window for a unit (the unit's menu, the links of a page, the campaign) is added to the
    /// strip of the window that is open already instead. With no such window the new one opens as always, its unit is the first tab.
    /// A tab shows its unit in the same window (the tree follows); the cross on a tab closes it.
    /// The tab is the museum entry only (the unit page of the window, as a click in the tree shows it), no second view model, no second page.
    /// </summary>
    public partial class AlternativeGameInterfacePlugin
    {
        ConfigEntry<bool> _refTabs;
        const float RefTabsH = 28f;
        static object _openCmd;                       // WindowHostCommands.OpenWindowCommand
        static WeakReference _refHostWin;             // the Unit Reference window that takes the tabs
        static readonly ConditionalWeakTable<object, object> HideTreeVms = new ConditionalWeakTable<object, object>();   // new windows of a Shift double click: the tree is hidden when they open
        static bool _refBypass;                       // the mod itself opens a window: RefOpenPrefix leaves it alone
        static readonly ConditionalWeakTable<object, object> ForUnitVms = new ConditionalWeakTable<object, object>();   // view models made for one unit

        sealed class RefTabState
        {
            public readonly List<object> Entries = new List<object>();
            public WeakReference Win, ViewRef;
            public Border Strip; public StackPanel Panel; public ScrollViewer Scroll, Content; public Thickness ContentMargin;
            public readonly List<Border> Heads = new List<Border>(); public readonly List<TextBlock> Names = new List<TextBlock>();
            public readonly Dictionary<object, bool> Multi = new Dictionary<object, bool>();   // the unit page has a loadout drop-down (seen while the unit was shown): the tab omits the variant name
            public bool Hidden;     // the strip was closed down to one tab: hidden until another unit is added
            public bool Shown, Built; public int Version, Drawn = -1, Tries; public object Current;
        }
        static readonly ConditionalWeakTable<object, RefTabState> RefTabsByVm = new ConditionalWeakTable<object, RefTabState>();

        sealed class RefPred
        {
            readonly object _e; readonly AlternativeGameInterfacePlugin _a;
            public RefPred(AlternativeGameInterfacePlugin a, object e) { _a = a; _e = e; }
            public bool Is(object x) { return _a.SamePage(x, _e); }
        }

        void BindRefTabsConfig()
        {
            _refTabs = Config.Bind("UnitReference", "ReferenceTabs", true,
                "Unit Reference: a strip of tabs above the unit page. A double click on a unit in the tree adds a tab for it (the same unit is not added twice); a Unit Reference the game would open as a new window for a unit is added as a tab of the open window instead.");
        }

        void HookRefTabs(Harmony harmony, Assembly asm)
        {
            const BindingFlags all = BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            var cmds = asm.GetType("SeapowerUI.WindowHostCommands");
            var p = cmds == null ? null : cmds.GetProperty("OpenWindowCommand", all);
            _openCmd = p == null ? null : p.GetValue(null, null);
            var crc = asm.GetType("SeapowerUI.CustomRoutedCommand");
            MethodInfo exec = null;
            if (crc != null) foreach (var m in crc.GetMethods(all)) if (m.Name == "Execute" && m.GetParameters().Length == 2) exec = m;
            if (exec != null && _openCmd != null) { TryPatch(harmony, exec, "RefOpenPrefix", null, null); Trace("patched CustomRoutedCommand.Execute (ReferenceTabs: a unit's Unit Reference becomes a tab)"); }
            else Trace("CustomRoutedCommand.Execute / OpenWindowCommand not found: new Unit Reference windows are not turned into tabs");

            var tv = asm.GetType("SeapowerUI.UnitTreeBrowserView");
            var down = tv == null ? null : tv.GetMethod("Tree_PreviewMouseLeftButtonDown", all);
            if (down != null) { TryPatch(harmony, down, "RefTreeDownPrefix", null, null); Trace("patched UnitTreeBrowserView.Tree_PreviewMouseLeftButtonDown (ReferenceTabs: double click)"); }
            else Trace("UnitTreeBrowserView.Tree_PreviewMouseLeftButtonDown not found: ReferenceTabs has no double click");

            var oivm = asm.GetType("SeapowerUI.ViewModels.ObjectInformationViewModel");
            if (oivm != null)
                foreach (var c in oivm.GetConstructors(all))
                {
                    var ps = c.GetParameters();
                    if (ps.Length >= 2 && ps[1].Name == "initialIniRef") TryPatch(harmony, c, null, "RefForUnitIniPostfix", null);
                    else if (ps.Length == 2 && ps[1].Name == "museumEntry") TryPatch(harmony, c, null, "RefForUnitPostfix", null);
                }
        }

        static void RefForUnitIniPostfix(object __instance, string initialIniRef) { if (initialIniRef != null) MarkForUnit(__instance); }
        static void RefForUnitPostfix(object __instance) { MarkForUnit(__instance); }
        static void MarkForUnit(object vm) { try { ForUnitVms.Remove(vm); ForUnitVms.Add(vm, vm); } catch { } }

        /// <summary>A page of the Unit Reference: any museum entry that is a subclass of MuseumEntry (units, weapons, launchers, guns, sensors), as the game's tree selects them; not a folder or a class row.</summary>
        static bool IsPageEntry(object e)
        {
            if (e == null || e.GetType().Name == "MuseumEntry") return false;
            for (var b = e.GetType().BaseType; b != null; b = b.BaseType) if (b.Name == "MuseumEntry") return true;
            return false;
        }

        /// <summary>ObjectInformationViewModel or its weapon / sensor variants.</summary>
        static bool IsRefVm(object vm)
        {
            for (var t = vm == null ? null : vm.GetType(); t != null; t = t.BaseType) if (t.Name == "ObjectInformationViewModel") return true;
            return false;
        }

        // ---------------------------------------------------------------- the tab host

        /// <summary>The Unit Reference window (with a tree) that takes new tabs, or null. It must be on the screen that is up now: a Unit Reference
        /// opened in the main menu keeps its tree alive after the menu is gone (the game does not unload it, IsVisible stays true), so IsOnScreen
        /// alone took it for a live host in missions too - the new units became its tabs and no window was drawn (bug report 2026-12-18).</summary>
        object RefTabHost(out object vm)
        {
            vm = null;
            var w = _refHostWin == null ? null : _refHostWin.Target;
            if (w == null || !IsOnScreen(w) || !IsOfCurrentScreen(w)) return null;
            vm = InfoViewModel(w);
            if (vm == null || !GetB(vm, "ToggleTreeCommandVisible")) { vm = null; return null; }
            return w;
        }

        bool SamePage(object a, object b)
        {
            if (a == null || b == null) return false;
            if (ReferenceEquals(a, b)) return true;
            if (a.GetType() != b.GetType()) return false;
            var ia = TextOf(Get(a, "IniRef")); var ib = TextOf(Get(b, "IniRef"));
            if (ia == null || ia != ib) return false;
            return Equals(Get(a, "VariantIndex"), Get(b, "VariantIndex"));
        }

        int TabIndex(RefTabState st, object entry)
        {
            for (int i = 0; i < st.Entries.Count; i++) if (SamePage(st.Entries[i], entry)) return i;
            return -1;
        }

        /// <summary>The visual root of the screen that is up now (WindowHostManager.CurrentHost.AssociatedObject), or null - no host to ask yet.</summary>
        DependencyObject CurrentHostRoot()
        {
            try
            {
                var h = CurrentHostObj();
                return h == null ? null : Get(h, "AssociatedObject") as DependencyObject;
            }
            catch { return null; }
        }

        /// <summary>Whether the window belongs to the screen that is up now: the current host's root is among its visual ancestors. The game routes
        /// OpenWindowCommand by the target view's host, so tabs are routed the same way; without a host to ask (early in a load) the old check stands.</summary>
        bool IsOfCurrentScreen(object w)
        {
            var root = CurrentHostRoot();
            if (root == null) return true;
            for (DependencyObject p = w as DependencyObject; p != null; p = VisualTreeHelper.GetParent(p))
                if (ReferenceEquals(p, root)) return true;
            return false;
        }

        /// <summary>Adds the unit to the strip (once) and shows it.</summary>
        void AddRefTab(object w, object vm, object entry)
        {
            var st = RefTabsByVm.GetOrCreateValue(vm);
            int at = TabIndex(st, entry);
            if (at < 0) { st.Entries.Add(entry); st.Hidden = false; st.Version++; Trace("reference tab added: " + TextOf(Get(entry, "DisplayName"))); }
            st.Win = new WeakReference(w);
            _refHostWin = new WeakReference(w);
            if (!ReferenceEquals(Get(vm, "SelectedMuseumEntry"), entry)) ShowRefEntry(vm, entry);
        }

        /// <summary>The window shows this unit: the tree follows (RevealEntry + SelectedEntry as the game's own opening for a unit), then the page.</summary>
        void ShowRefEntry(object vm, object entry)
        {
            var browser = Get(vm, "Browser");
            try
            {
                var rev = browser == null ? null : browser.GetType().GetMethod("RevealEntry");
                if (rev != null)
                {
                    var d = Delegate.CreateDelegate(rev.GetParameters()[0].ParameterType, new RefPred(this, entry), typeof(RefPred).GetMethod("Is"));
                    var found = rev.Invoke(browser, new object[] { d });
                    if (found != null) SetV(browser, "SelectedEntry", found);
                }
            }
            catch (Exception e) { Trace("reference tab: the tree did not follow: " + (e.InnerException ?? e).Message); }
            try { if (!SamePage(Get(vm, "SelectedMuseumEntry"), entry)) SetV(vm, "SelectedMuseumEntry", entry); }
            catch (Exception e) { Trace("reference tab: " + (e.InnerException ?? e).Message); }
        }

        // ---------------------------------------------------------------- the game opens a Unit Reference for a unit

        static bool RefOpenPrefix(object __instance, object parameter)
        {
            var a = Active;
            if ((object)a == null || a._refTabs == null || !a._refTabs.Value || parameter == null || !ReferenceEquals(__instance, _openCmd)) return true;
            try
            {
                object dummy;
                if (!IsRefVm(parameter) || !ForUnitVms.TryGetValue(parameter, out dummy)) return true;
                var entry = a.Get(parameter, "SelectedMuseumEntry");
                if (entry == null || !IsPageEntry(entry)) return true;
                if (_refBypass) return true;
                if (ShiftHeld())                                              // Shift: a window of its own, the tree hidden (as the '<' button does)
                {
                    if (a.GetB(parameter, "ToggleTreeCommandVisible")) MarkHideTree(parameter);
                    return true;
                }
                object host;
                var w = a.RefTabHost(out host);
                if (w == null)
                {
                    if (a.GetB(parameter, "ToggleTreeCommandVisible"))        // opens as always; its unit is the first tab
                    {
                        var st0 = RefTabsByVm.GetOrCreateValue(parameter);
                        if (st0.Entries.Count == 0) { st0.Entries.Add(entry); st0.Version++; }
                    }
                    return true;
                }
                a.AddRefTab(w, host, entry);
                var dispose = parameter.GetType().GetMethod("Dispose", Type.EmptyTypes);
                if (dispose != null) try { dispose.Invoke(parameter, null); } catch { }
                return false;
            }
            catch (Exception e) { Trace("ReferenceTabs (open): " + (e.InnerException ?? e).Message); return true; }
        }

        static bool ShiftHeld() { return UnityEngine.Input.GetKey(UnityEngine.KeyCode.LeftShift) || UnityEngine.Input.GetKey(UnityEngine.KeyCode.RightShift); }
        static void MarkHideTree(object vm) { try { HideTreeVms.Remove(vm); HideTreeVms.Add(vm, vm); } catch { } }

        /// <summary>Shift + double click: the unit gets a new Unit Reference window (as the game opens one for a unit: the same view models), tree hidden.</summary>
        object OpenRefWindow(object w, object vm, object entry)
        {
            try
            {
                var asm = GameAssembly();
                var mgv = asm == null ? null : asm.GetType("SeapowerUI.MainGameView");
                var f = mgv == null ? null : mgv.GetField("Instance", BindingFlags.Static | BindingFlags.Public);
                var ctx = (f == null ? null : f.GetValue(null)) as UIElement ?? w as UIElement;
                if (ctx == null || _openCmd == null) return null;
                object nvm = null;
                bool unit = false;
                for (var t = entry.GetType(); t != null; t = t.BaseType) if (t.Name == "MuseumObjectEntry") unit = true;
                if (unit)
                {
                    nvm = Activator.CreateInstance(vm.GetType(), new object[] { ctx, TextOf(Get(entry, "IniRef")), Convert.ToInt32(Get(entry, "VariantIndex")), true, null });
                    MarkHideTree(nvm);
                }
                else
                {
                    string vmName = "ObjectInformationViewModel";
                    for (var t = entry.GetType(); t != null; t = t.BaseType)
                    {
                        if (t.Name == "MuseumWeaponEntry") { vmName = "ObjectWeaponInformationViewModel"; break; }
                        if (t.Name == "MuseumSensorEntry") { vmName = "ObjectSensorInformationViewModel"; break; }
                    }
                    var vt = asm.GetType("SeapowerUI.ViewModels." + vmName);
                    nvm = Activator.CreateInstance(vt, new object[] { ctx, entry });     // a page without the tree, as the game's links open it
                }
                var exec = _openCmd.GetType().GetMethod("Execute", new[] { typeof(object), typeof(UIElement) });
                _refBypass = true;
                try { exec.Invoke(_openCmd, new object[] { nvm, ctx }); } finally { _refBypass = false; }
                Trace("reference: new window for " + TextOf(Get(entry, "DisplayName")));
                return nvm;
            }
            catch (Exception e) { _refBypass = false; Trace("ReferenceTabs (new window): " + (e.InnerException ?? e).Message); return null; }
        }

        // ---------------------------------------------------------------- double click in the tree

        static bool RefTreeDownPrefix(object sender, MouseButtonEventArgs e)
        {
            var a = Active;
            if ((object)a == null || a._refTabs == null || !a._refTabs.Value || e == null || e.ClickCount < 2) return true;
            try
            {
                var tree = sender as TreeView;
                var browser = tree == null ? null : tree.DataContext;
                var w = tree == null ? null : a.WindowAbove(tree);
                var vm = w == null ? null : a.InfoViewModel(w);
                if (vm == null || !a.GetB(vm, "ToggleTreeCommandVisible") || !ReferenceEquals(a.Get(vm, "Browser"), browser)) return true;
                object item = null;
                for (var d = e.Source as DependencyObject; d != null; d = VisualTreeHelper.GetParent(d))
                {
                    if (d is ToggleButton) return true;                       // the expander arrow: the game's own
                    var tvi = d as TreeViewItem;
                    if (tvi != null) { item = tvi.DataContext; break; }
                }
                object entry = null;
                if (item != null && IsPageEntry(item)) entry = item;
                else if (item != null && a.GetB(item, "IsGroupNode"))        // a class row: the unit the game picked for it on the first click
                {
                    var cur = a.Get(vm, "SelectedMuseumEntry");
                    if (cur != null && IsPageEntry(cur)) entry = cur;
                }
                if (entry == null) return true;                               // a folder: the game's own
                if (ShiftHeld()) { a.OpenRefWindow(w, vm, entry); e.Handled = true; return false; }
                a.AddRefTab(w, vm, entry);
                e.Handled = true;
                return false;
            }
            catch (Exception ex) { Trace("ReferenceTabs (double click): " + (ex.InnerException ?? ex).Message); return true; }
        }

        // ---------------------------------------------------------------- the strip

        /// <summary>Each round for a Unit Reference window on screen: builds the strip once the view is there, keeps the tabs and the shown one up to date.</summary>
        void RefTabsStep(object w, object vm)
        {
            if (_refTabs == null || !GetB(vm, "ToggleTreeCommandVisible")) return;
            RefTabState st;
            if (!RefTabsByVm.TryGetValue(vm, out st))
            {
                if (!_refTabs.Value) return;
                st = RefTabsByVm.GetOrCreateValue(vm);
            }
            if (_refHostWin == null || _refHostWin.Target == null || !IsOnScreen(_refHostWin.Target) || !IsOfCurrentScreen(_refHostWin.Target)) _refHostWin = new WeakReference(w);
            WeakReference vr;
            var view = InfoViewByWindow.TryGetValue(w, out vr) ? vr.Target as UserControl : null;
            if (view == null) return;
            if (st.Built && (st.ViewRef == null || !ReferenceEquals(st.ViewRef.Target, view) || VisualTreeHelper.GetParent(st.Strip) == null)) { st.Built = false; st.Shown = false; st.Drawn = -1; }
            if (!st.Built)
            {
                if (!_refTabs.Value || st.Tries > 40) return;
                st.Tries++;
                if (!BuildRefStrip(st, view)) return;
            }
            st.Win = new WeakReference(w);
            object hid;
            if (!_improvedUI.Value && _treeSetter != null && HideTreeVms.TryGetValue(vm, out hid))      // with Layout Improvements the splitter setup hides it (and narrows the window)
            {
                HideTreeVms.Remove(vm);
                bool prev = _treeShown.Value;
                Invoke(_treeSetter, vm, false);
                if (_treeShown.Value != prev) _treeShown.Value = prev;
            }
            bool want = _refTabs.Value && st.Entries.Count > 0 && !st.Hidden;
            if (want != st.Shown)
            {
                st.Strip.Visibility = want ? Visibility.Visible : Visibility.Collapsed;
                var m = st.ContentMargin;
                st.Content.Margin = want ? new Thickness(m.Left, m.Top + RefTabsH, m.Right, m.Bottom) : m;
                st.Shown = want;
            }
            if (!want) return;
            var cur = Get(vm, "SelectedMuseumEntry");
            int ci = cur == null ? -1 : TabIndex(st, cur);
            if (ci >= 0)
            {
                // the unit is shown: has its page the loadout drop-down? then the variant name "[Level 1]" is left out of the tab
                bool multi = GetB(vm, "HasMultipleLoadouts"), old;
                var key = st.Entries[ci];
                if (!st.Multi.TryGetValue(key, out old) || old != multi) { st.Multi[key] = multi; st.Version++; }
            }
            if (st.Drawn != st.Version) DrawRefTabs(st, vm);
            if (!ReferenceEquals(cur, st.Current)) { st.Current = cur; PaintRefTabs(st, view); }
        }

        bool BuildRefStrip(RefTabState st, UserControl view)
        {
            var root = view.Content as Grid;
            if (root == null) return false;
            ScrollViewer sv = null;
            foreach (var ch in root.Children) { var s = ch as ScrollViewer; if (s != null && Grid.GetColumn(s) == 2 && Grid.GetRow(s) == 1) { sv = s; break; } }
            if (sv == null) { Trace("reference tabs: the unit page's ScrollViewer was not found in " + view.GetType().Name); return false; }
            var dark = view.TryFindResource("Brush.Window.BackgroundDark") as Brush ?? new SolidColorBrush(Color.FromRgb(30, 32, 38));
            st.Panel = new StackPanel { Orientation = Orientation.Horizontal };
            st.Scroll = new ScrollViewer { HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = st.Panel };
            var scroll = st.Scroll;
            st.Scroll.PreviewMouseWheel += (o, e) => { try { scroll.ScrollToHorizontalOffset(scroll.HorizontalOffset - e.Delta / 2f); e.Handled = true; } catch { } };
            st.Strip = new Border { Background = dark, Height = RefTabsH, VerticalAlignment = VerticalAlignment.Top, HorizontalAlignment = HorizontalAlignment.Stretch, Child = st.Scroll, Visibility = Visibility.Collapsed };
            Grid.SetColumn(st.Strip, 2); Grid.SetRow(st.Strip, 1);
            root.Children.Add(st.Strip);
            st.Content = sv; st.ContentMargin = sv.Margin; st.ViewRef = new WeakReference(view);
            st.Built = true; st.Shown = false; st.Drawn = -1;
            Trace("reference tabs: strip added to " + view.GetType().Name);
            return true;
        }

        void DrawRefTabs(RefTabState st, object vm)
        {
            st.Panel.Children.Clear(); st.Heads.Clear(); st.Names.Clear();
            var norm = new SolidColorBrush(Color.FromRgb(170, 176, 186));
            foreach (var entry in st.Entries.ToArray())
            {
                var e1 = entry;
                var name = new TextBlock { Text = RefTabName(st, e1), FontSize = 14f, MaxWidth = 190f, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center, Foreground = norm };
                var close = new TextBlock { Text = "×", FontSize = 16f, Margin = new Thickness(8f, -1f, 0f, 0f), VerticalAlignment = VerticalAlignment.Center, Foreground = norm, Cursor = Cursors.Hand };
                close.MouseEnter += (o, ev) => close.Foreground = new SolidColorBrush(Color.FromRgb(255, 255, 255));
                close.MouseLeave += (o, ev) => close.Foreground = norm;
                var row = new StackPanel { Orientation = Orientation.Horizontal };
                row.Children.Add(name); row.Children.Add(close);
                var head = new Border { Child = row, Padding = new Thickness(10f, 0f, 8f, 0f), Margin = new Thickness(0f, 0f, 2f, 0f), BorderThickness = new Thickness(0f, 0f, 0f, 2f), Cursor = Cursors.Hand, Background = new SolidColorBrush(Color.FromArgb(0, 0, 0, 0)), BorderBrush = new SolidColorBrush(Color.FromArgb(0, 0, 0, 0)) };
                bool down = false, dragged = false, tearing = false; float x0 = 0f, grab = 0f; object nvm = null, nwin = null;
                head.MouseLeftButtonDown += (o, ev) =>
                {
                    try
                    {
                        down = true; dragged = false; tearing = false; nvm = null; nwin = null; x0 = ev.GetPosition(st.Panel).X;
                        int at = TabIndex(st, e1); float left = 0f;
                        for (int k = 0; k < at && k < st.Heads.Count; k++) left += st.Heads[k].ActualWidth + 2f;
                        grab = x0 - left;                                      // where on the tab it was taken
                        head.CaptureMouse(); ev.Handled = true;
                    }
                    catch (Exception ex) { Trace("reference tab press: " + ex.Message); }
                };
                head.MouseMove += (o, ev) =>
                {
                    if (!down) return;
                    try
                    {
                        float x = ev.GetPosition(st.Panel).X;
                        if (!dragged)
                        {
                            if (Math.Abs(x - x0) < 6f) return;
                            dragged = true; Panel.SetZIndex(head, 50); head.Opacity = 0.92f; head.Background = new SolidColorBrush(Color.FromRgb(70, 76, 88));
                            head.BorderBrush = new SolidColorBrush(Color.FromRgb(224, 120, 40));
                            Trace("reference tab drag: " + TextOf(Get(e1, "DisplayName")));
                        }
                        float away = RefTabAway(st, ev);
                        if (!tearing) head.Opacity = 0.92f - 0.45f * Math.Min(1f, away / RefTearDistance);     // paler the farther from the strip
                        if (!tearing && away >= RefTearDistance)
                        {
                            var w0 = st.Win == null ? null : st.Win.Target;
                            if (w0 != null) { nvm = OpenRefWindow(w0, vm, e1); tearing = nvm != null; }
                            if (tearing) { head.Opacity = 0.0f; Trace("reference tab torn out of the window: its window follows the mouse"); }
                        }
                        if (tearing)
                        {
                            if (nwin == null) nwin = RefFindWindow(nvm);
                            var scr = head.PointToScreen(ev.GetPosition(head));
                            if (nwin != null) { RefMoveWindow(nwin, scr); RefDockHover(nwin, scr); }
                            return;
                        }
                        RefTabDragTo(st, e1, x, grab);
                    }
                    catch (Exception ex) { Trace("reference tab drag: " + ex.Message); }
                };
                Action reset = () => { down = false; dragged = false; head.Opacity = 1f; head.RenderTransform = null; Panel.SetZIndex(head, 0); head.Background = new SolidColorBrush(Color.FromArgb(0, 0, 0, 0)); head.BorderBrush = new SolidColorBrush(Color.FromArgb(0, 0, 0, 0)); st.Current = null; };
                head.MouseLeftButtonUp += (o, ev) =>
                {
                    if (!down) return;
                    try
                    {
                        bool was = dragged, tore = tearing; var win = nwin;
                        var scr = head.PointToScreen(ev.GetPosition(head));
                        tearing = false; nwin = null; head.ReleaseMouseCapture(); ev.Handled = true; reset();
                        if (tore)
                        {
                            var target = RefDockTarget(win, scr); RefDockClear();
                            var src = st.Win == null ? null : st.Win.Target;
                            if (win != null && target != null && ReferenceEquals(target, src)) { CloseWindowLikeGame(win); Trace("reference tab put back into its window"); }     // dropped on its own strip: nothing changes
                            else
                            {
                                RefTabClose(st, vm, e1);
                                if (win != null && target != null) RefDockInto(win, target);
                                else if (win != null) NewsUserChanged(win, "moved");
                            }
                        }
                        else if (!was) RefTabClick(st, vm, e1);
                    }
                    catch (Exception ex) { Trace("reference tab release: " + ex.Message); }
                };
                head.LostMouseCapture += (o, ev) => { if (down && !tearing) reset(); };
                close.MouseLeftButtonDown += (o, ev) => { try { RefTabClose(st, vm, e1); ev.Handled = true; } catch (Exception ex) { Trace("reference tab close: " + ex.Message); } };
                st.Panel.Children.Add(head); st.Heads.Add(head); st.Names.Add(name);
            }
            st.Drawn = st.Version; st.Current = null;       // painted next
        }

        static readonly Regex VariantTail = new Regex(@"\s*\[[^\]]*\]\s*$", RegexOptions.Compiled);

        /// <summary>The unit's name; without the trailing "[variant]" when the unit's page has a loadout drop-down.</summary>
        string RefTabName(RefTabState st, object entry)
        {
            var name = TextOf(Get(entry, "DisplayName")) ?? "?";
            bool multi;
            if (st.Multi.TryGetValue(entry, out multi) && multi)
            {
                var cut = VariantTail.Replace(name, "");
                if (cut.Length > 0) name = cut;
            }
            return name;
        }

        /// <summary>The shown tab: lighter ground, orange line under it, white name.</summary>
        void PaintRefTabs(RefTabState st, UserControl view)
        {
            var on = view.TryFindResource("Brush.Window.Background") as Brush ?? new SolidColorBrush(Color.FromRgb(48, 52, 60));
            var line = view.TryFindResource("Brush.Glyph.Emphasis") as Brush ?? new SolidColorBrush(Color.FromRgb(224, 120, 40));
            var white = new SolidColorBrush(Color.FromRgb(255, 255, 255));
            var norm = new SolidColorBrush(Color.FromRgb(170, 176, 186));
            var none = new SolidColorBrush(Color.FromArgb(0, 0, 0, 0));
            for (int i = 0; i < st.Heads.Count && i < st.Entries.Count; i++)
            {
                bool sel = SamePage(st.Entries[i], st.Current);
                st.Heads[i].Background = sel ? on : none;
                st.Heads[i].BorderBrush = sel ? line : none;
                st.Names[i].Foreground = sel ? white : norm;
                if (sel) try { st.Heads[i].BringIntoView(); } catch { }
            }
        }

        // ---------------------------------------------------------------- a tab torn out as a window; a window docked back as tabs

        /// <summary>The Unit Reference view model of a window (a unit's, or a weapon's / sensor's), whatever the page.</summary>
        object AnyInfoVm(object w)
        {
            var c = Get(w, "Content");
            var b = c == null ? null : Get(c, "Body");
            foreach (var o in new[] { Get(w, "DataContext"), c, c == null ? null : Get(c, "DataContext"), b, b == null ? null : Get(b, "DataContext") })
                if (o != null && IsRefVm(o)) return o;
            return null;
        }

        /// <summary>The window that shows this view model (the game makes it a frame or two after the open command).</summary>
        object RefFindWindow(object nvm)
        {
            if (nvm == null) return null;
            foreach (var t in _tracked)
            {
                var o = t.Ref.Target;
                if (o != null && ReferenceEquals(AnyInfoVm(o), nvm)) return o;
            }
            return null;
        }

        /// <summary>Puts the window under the pointer (screen point): the grip is on its title bar. The window's X / Y are in its own units (px per unit from the screen).</summary>
        void RefMoveWindow(object win, Point scr)
        {
            var me = win as FrameworkElement;
            var mp = me == null ? null : TemplateRootPanel(win);
            var thumb = Get(win, "HeaderThumb") as FrameworkElement;
            if (mp == null || thumb == null || mp.ActualWidth <= 1f || thumb.ActualHeight <= 1f) return;
            try
            {
                me.UpdateLayout();
                var s0 = mp.PointToScreen(new Point(0f, 0f)); var s1 = mp.PointToScreen(new Point(100f, 100f));
                float kx = (s1.X - s0.X) / 100f, ky = (s1.Y - s0.Y) / 100f;
                if (kx < 0.01f || ky < 0.01f) return;
                var tp = thumb.TranslatePoint(new Point(0f, 0f), mp);
                float gx = tp.X + Math.Min(90f, thumb.ActualWidth * 0.5f), gy = tp.Y + thumb.ActualHeight * 0.5f;
                float x0 = GetF(win, "X", 0f), y0 = GetF(win, "Y", 0f);
                SetF(win, "X", x0 + (scr.X - gx * kx - s0.X) / kx);
                SetF(win, "Y", y0 + (scr.Y - gy * ky - s0.Y) / ky);
                try { if (_markUserPositioned != null) _markUserPositioned.Invoke(win, null); } catch { }
            }
            catch (Exception e) { Trace("reference window follow: " + e.Message); }
        }

        static bool InScreenRect(FrameworkElement e, Point p)
        {
            if (e == null || e.ActualWidth <= 1f || e.ActualHeight <= 1f) return false;
            var a = e.PointToScreen(new Point(0f, 0f)); var b = e.PointToScreen(new Point((float)e.ActualWidth, (float)e.ActualHeight));
            return p.X >= Math.Min(a.X, b.X) && p.X <= Math.Max(a.X, b.X) && p.Y >= Math.Min(a.Y, b.Y) && p.Y <= Math.Max(a.Y, b.Y);
        }

        /// <summary>The Unit Reference window (not 'dragged') whose strip, or title bar when it has no strip, is under the screen point.</summary>
        object RefDockTarget(object dragged, Point scr)
        {
            if (_refTabs == null || !_refTabs.Value) return null;
            foreach (var t in _tracked)
            {
                var o = t.Ref.Target as FrameworkElement;
                if (o == null || ReferenceEquals(o, dragged) || !IsOnScreen(o) || !IsOfCurrentScreen(o)) continue;
                var vm = InfoViewModel(o);
                if (vm == null || !GetB(vm, "ToggleTreeCommandVisible")) continue;
                RefTabState st;
                if (RefTabsByVm.TryGetValue(vm, out st) && st.Shown && st.Strip != null) { if (InScreenRect(st.Strip, scr)) return o; continue; }
                var th = Get(o, "HeaderThumb") as FrameworkElement;      // no strip yet: the title bar and the band under it where the strip will appear
                if (th == null || th.ActualWidth <= 1f || th.ActualHeight <= 1f) continue;
                var a = th.PointToScreen(new Point(0f, 0f)); var b = th.PointToScreen(new Point((float)th.ActualWidth, (float)th.ActualHeight));
                float top = Math.Min(a.Y, b.Y), bot = Math.Max(a.Y, b.Y), band = Math.Abs(b.Y - a.Y) + 40f;
                if (scr.X >= Math.Min(a.X, b.X) && scr.X <= Math.Max(a.X, b.X) && scr.Y >= top && scr.Y <= top + band) return o;
            }
            return null;
        }

        WeakReference _dockHover, _dockDragged;

        /// <summary>While a Unit Reference window is dragged: over the strip / title bar of another one it turns pale and that strip lights up (the drop will add its units as tabs there).</summary>
        void RefDockHover(object dragged, Point scr)
        {
            var target = RefDockTarget(dragged, scr);
            var old = _dockHover == null ? null : _dockHover.Target;
            if (ReferenceEquals(old, target)) return;
            RefDockClear();
            if (target == null) return;
            _dockHover = new WeakReference(target); _dockDragged = new WeakReference(dragged);
            var d = dragged as FrameworkElement; if (d != null) d.Opacity = 0.55f;
            var vm = InfoViewModel(target); RefTabState st = null;
            if (vm != null && RefTabsByVm.TryGetValue(vm, out st) && st.Shown && st.Strip != null) st.Strip.Background = new SolidColorBrush(Color.FromRgb(120, 70, 25));
            var th = Get(target, "HeaderThumb") as FrameworkElement; if (th != null && !(st != null && st.Shown)) th.Opacity = 0.5f;
        }

        void RefDockClear()
        {
            var t = _dockHover == null ? null : _dockHover.Target; var d = _dockDragged == null ? null : _dockDragged.Target as FrameworkElement;
            _dockHover = null; _dockDragged = null;
            if (d != null) d.Opacity = 1f;
            if (t == null) return;
            var vm = InfoViewModel(t); RefTabState st;
            if (vm != null && RefTabsByVm.TryGetValue(vm, out st) && st.Strip != null) st.Strip.Background = (Brush)(((FrameworkElement)st.Strip).TryFindResource("Brush.Window.BackgroundDark") ?? new SolidColorBrush(Color.FromRgb(30, 32, 38)));
            var th = Get(t, "HeaderThumb") as FrameworkElement; if (th != null) th.Opacity = 1f;
        }

        /// <summary>The units of window 'dw' (its tabs, else the unit it shows) become tabs of window 'tw'; 'dw' is closed.</summary>
        void RefDockInto(object dw, object tw)
        {
            try
            {
                var dvm = AnyInfoVm(dw); var tvm = InfoViewModel(tw);
                if (dvm == null || tvm == null) return;
                var list = new List<object>(); RefTabState ds;
                if (RefTabsByVm.TryGetValue(dvm, out ds)) list.AddRange(ds.Entries);
                var cur = Get(dvm, "SelectedMuseumEntry");
                if (cur != null && IsPageEntry(cur) && !list.Exists(x => SamePage(x, cur))) list.Add(cur);
                var tst = RefTabsByVm.GetOrCreateValue(tvm);
                if (tst.Entries.Count == 0)                     // a window without tabs: the unit it shows is the first tab
                {
                    var tc = Get(tvm, "SelectedMuseumEntry");
                    if (tc != null && IsPageEntry(tc)) { tst.Entries.Add(tc); tst.Version++; }
                }
                foreach (var e in list) AddRefTab(tw, tvm, e);
                if (cur != null) ShowRefEntry(tvm, cur);
                tst.Hidden = false; tst.Version++;
                Trace("reference: window docked as " + list.Count + " tab(s)");
                CloseWindowLikeGame(dw);
            }
            catch (Exception e) { Trace("reference dock: " + (e.InnerException ?? e).Message); }
        }

        sealed class DockHandler
        {
            public AlternativeGameInterfacePlugin P; public object Win; public FrameworkElement Thumb; public Point Grip;
            public void Start(object sender, object e) { Grip = new Point(P.GetF(e, "HorizontalOffset", 0f), P.GetF(e, "VerticalOffset", 0f)); }
            public void Move(object sender, object e) { P.RefDockMove(Win, Thumb, Grip); }
            public void Done(object sender, object e) { P.RefDockDone(Win); }
        }
        static readonly ConditionalWeakTable<object, object> DockHooked = new ConditionalWeakTable<object, object>();

        /// <summary>Once per Unit Reference window: its title bar reports the drag (the pointer = where the title bar was taken, as the window follows the mouse) and the release (dock).</summary>
        void RefDockHook(object w)
        {
            object d;
            if (DockHooked.TryGetValue(w, out d)) return;
            var thumb = Get(w, "HeaderThumb") as FrameworkElement;
            if (thumb == null) return;
            DockHooked.Add(w, w);
            var h = new DockHandler { P = this, Win = w, Thumb = thumb };
            bool ok = Hook(thumb, "DragStarted", h, "Start") & Hook(thumb, "DragDelta", h, "Move") & Hook(thumb, "DragCompleted", h, "Done");
            Trace("reference tabs: title bar hooked for docking " + (ok ? "" : "(failed)"));
        }

        void RefDockMove(object w, FrameworkElement thumb, Point grip)
        {
            try
            {
                if (!_refTabs.Value) return;
                RefDockHover(w, thumb.PointToScreen(grip));
            }
            catch (Exception e) { Trace("reference dock hover: " + e.Message); }
        }

        void RefDockDone(object w)
        {
            try
            {
                var target = _dockHover == null ? null : _dockHover.Target;
                RefDockClear();
                if (target != null && IsOnScreen(target) && IsOfCurrentScreen(target) && IsOnScreen(w)) RefDockInto(w, target);
            }
            catch (Exception e) { Trace("reference dock: " + e.Message); }
        }

        const float RefTearDistance = 80f;     // how far from the strip (units) a tab is taken before it turns into a window

        /// <summary>How far the pointer is from the tab strip (0 on it).</summary>
        float RefTabAway(RefTabState st, MouseEventArgs ev)
        {
            var q = ev.GetPosition(st.Strip);
            float dx = q.X < 0f ? -q.X : (q.X > st.Strip.ActualWidth ? q.X - (float)st.Strip.ActualWidth : 0f);
            float dy = q.Y < 0f ? -q.Y : (q.Y > st.Strip.ActualHeight ? q.Y - (float)st.Strip.ActualHeight : 0f);
            return (float)Math.Sqrt(dx * dx + dy * dy);
        }

        /// <summary>Drag of a tab: the tab swaps places with a neighbour once the pointer (x in the strip) passes the middle of that neighbour.
        /// The strip's lists (entries, heads, names) and the panel's children are moved together, so no redraw (it would drop the mouse capture).</summary>
        void RefTabDragTo(RefTabState st, object entry, float x, float grab)
        {
            int cur = TabIndex(st, entry);
            if (cur < 0 || cur >= st.Heads.Count || st.Heads.Count != st.Entries.Count) return;
            for (int guard = 0; guard < st.Heads.Count; guard++)
            {
                float left = 0f;
                for (int i = 0; i < cur - 1; i++) left += st.Heads[i].ActualWidth + 2f;
                int to = cur;
                if (cur > 0)
                {
                    float w = st.Heads[cur - 1].ActualWidth + 2f;
                    if (x < left + w * 0.5f) to = cur - 1;
                }
                if (to == cur && cur < st.Heads.Count - 1)
                {
                    float l2 = left + (cur > 0 ? st.Heads[cur - 1].ActualWidth + 2f : 0f) + st.Heads[cur].ActualWidth + 2f;
                    float w = st.Heads[cur + 1].ActualWidth + 2f;
                    if (x > l2 + w * 0.5f) to = cur + 1;
                }
                if (to == cur) break;
                var e = st.Entries[cur]; var h = st.Heads[cur]; var n = st.Names[cur];
                st.Entries.RemoveAt(cur); st.Heads.RemoveAt(cur); st.Names.RemoveAt(cur);
                st.Entries.Insert(to, e); st.Heads.Insert(to, h); st.Names.Insert(to, n);
                var nb = st.Heads[cur];                 // the neighbour (now at 'cur') moves round the dragged tab: the dragged one stays in the tree and keeps the mouse capture
                st.Panel.Children.Remove(nb); st.Panel.Children.Insert(cur, nb);
                cur = to;
            }
            // the tab follows the pointer: its offset from the slot it sits in (the strip's order is already the new one)
            float slot = 0f;
            for (int i = 0; i < cur; i++) slot += st.Heads[i].ActualWidth + 2f;
            st.Heads[cur].RenderTransform = new TranslateTransform(x - grab - slot, 0f);
        }

        void RefTabClick(RefTabState st, object vm, object entry)
        {
            var w = st.Win == null ? null : st.Win.Target;
            if (w != null) _refHostWin = new WeakReference(w);
            ShowRefEntry(vm, entry);
        }

        void RefTabClose(RefTabState st, object vm, object entry)
        {
            int at = TabIndex(st, entry);
            if (at < 0) return;
            bool wasShown = SamePage(entry, Get(vm, "SelectedMuseumEntry"));
            st.Entries.RemoveAt(at); st.Version++;
            if (st.Entries.Count == 1) st.Hidden = true;       // one tab left: the strip goes away
            if (wasShown && st.Entries.Count > 0) ShowRefEntry(vm, st.Entries[Math.Min(at, st.Entries.Count - 1)]);
        }
    }
}
