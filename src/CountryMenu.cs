using System;
using System.Collections;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Noesis;

namespace AlternativeGameInterface
{
    /// <summary>
    /// The country drop-down of the Unit Reference (with ImprovedUnitReferenceUI): the game's combo box is kept (hidden, its binding stays) and
    /// replaced by a drop-down of the mod: flag, name and the number of units found in the open tab; its menu has the sort switch on top
    /// ("A-Z" / "9-1") and the countries below it (flag, name, count). The counts come from SyncNations (TreeSearch.cs).
    /// </summary>
    public partial class AlternativeGameInterfacePlugin
    {
        sealed class NatInfo { public readonly Dictionary<object, int> Count = new Dictionary<object, int>(); public int Total = -1, MultiCount = -1; public Action Refresh; public HashSet<string> Multi; }
        static readonly ConditionalWeakTable<object, NatInfo> NatInfos = new ConditionalWeakTable<object, NatInfo>();

        static readonly Color MenuBack = Color.FromRgb(30, 33, 38), MenuLine = Color.FromRgb(70, 76, 86), MenuText = Color.FromRgb(230, 232, 235),
            MenuDim = Color.FromRgb(150, 156, 166), MenuHot = Color.FromRgb(62, 69, 79), MenuOn = Color.FromRgb(46, 98, 150);
        static SolidColorBrush MB(Color c) { return new SolidColorBrush(c); }

        /// <summary>The several countries chosen with the ticks (2 or more), or null. The game itself then has "All" selected; the mod filters (FilteredEntriesPostfix).</summary>
        HashSet<string> NatMultiOf(object browser)
        {
            NatInfo ni;
            return browser != null && NatInfos.TryGetValue(browser, out ni) && ni.Multi != null && ni.Multi.Count >= 2 ? ni.Multi : null;
        }

        void NatMultiSet(object browser, HashSet<string> set)
        {
            var ni = NatInfos.GetOrCreateValue(browser);
            ni.Multi = set != null && set.Count >= 2 ? set : null;
        }

        /// <summary>The countries that are ticked: the several, else the single one chosen (not "All").</summary>
        HashSet<string> NatTicked(object browser)
        {
            var r = new HashSet<string>();
            var multi = NatMultiOf(browser);
            if (multi != null) { foreach (var id in multi) r.Add(id); return r; }
            var sel = Get(browser, "SelectedNation");
            var sid = sel == null ? null : Get(sel, "NationId") as string;
            if (!string.IsNullOrEmpty(sid) && sid != "All") r.Add(sid);
            return r;
        }

        object NationById(object browser, string id)
        {
            var list = Get(browser, "Nations") as IList;
            if (list != null) foreach (var n in list) if ((Get(n, "NationId") as string) == id) return n;
            return null;
        }

        /// <summary>A tick was clicked: the country joins / leaves the chosen ones. None: all; one: just that country (as a click on its name); more: the mod's filter.</summary>
        void NatToggle(object browser, string id)
        {
            var set = NatTicked(browser);
            if (id == "All") set.Clear(); else if (!set.Remove(id)) set.Add(id);
            var list = Get(browser, "Nations") as IList;
            if (set.Count <= 1)
            {
                var one = set.Count == 0 ? (list == null || list.Count == 0 ? null : list[0]) : NationById(browser, new List<string>(set)[0]);
                if (one != null) NatChoose(browser, one);
                return;
            }
            NatMultiSet(browser, set);
            var all = list == null || list.Count == 0 ? null : list[0];
            var sel = Get(browser, "SelectedNation");
            bool was = _nationRestoring;
            _nationRestoring = true;   // not the country to remember, no clearing of the several
            try
            {
                if (all != null && !ReferenceEquals(sel, all)) SetV(browser, "SelectedNation", all);   // its setter runs the filters
                else if (_updateFiltered != null) Invoke(_updateFiltered, browser);
            }
            finally { _nationRestoring = was; }
            Trace("countries: " + set.Count + " ticked");
        }

        /// <summary>A click on a name: only this country, as before.</summary>
        void NatChoose(object browser, object nation)
        {
            NatMultiSet(browser, null);
            var sel = Get(browser, "SelectedNation");
            if (ReferenceEquals(sel, nation)) { if (_updateFiltered != null) Invoke(_updateFiltered, browser); }
            else SetV(browser, "SelectedNation", nation);
        }

        void NatRefreshFor(object browser)
        {
            NatInfo ni;
            if (browser != null && NatInfos.TryGetValue(browser, out ni) && ni.Refresh != null) ni.Refresh();
        }

        /// <summary>Replaces the game's country combo box by the mod's drop-down. Returns false when it could not.</summary>
        bool BuildCountryMenu(object browser, ComboBox combo, StackPanel host)
        {
            var ni = NatInfos.GetOrCreateValue(browser);
            var bref = new WeakReference(browser);
            float fs = combo.FontSize;

            var flag = new Image { Height = fs + 2f, Stretch = Stretch.Uniform, Margin = new Thickness(0f, 0f, 6f, 0f), VerticalAlignment = VerticalAlignment.Center };
            var name = new TextBlock { FontSize = fs, VerticalAlignment = VerticalAlignment.Center, Foreground = MB(MenuText) };
            var arrow = new TextBlock { Text = "▾", FontSize = fs, Margin = new Thickness(8f, 0f, 0f, 0f), VerticalAlignment = VerticalAlignment.Center, Foreground = MB(MenuDim) };
            var head = new StackPanel { Orientation = Orientation.Horizontal };
            head.Children.Add(flag); head.Children.Add(name); head.Children.Add(arrow);
            var btn = new Button
            {
                Content = head, Padding = new Thickness(8f, 0f, 8f, 0f), MinWidth = Math.Max(combo.ActualWidth, 120f),
                Height = combo.ActualHeight > 4f ? combo.ActualHeight : float.NaN, HorizontalContentAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Center, Margin = combo.Margin
            };
            Popup popup = null;

            Func<object, string> label = n =>
            {
                string t = NationPlainName(n);
                int c = CountFor(ni, n);
                return c >= 0 ? t + " (" + c + ")" : t;
            };
            Action<Image, object> setFlag = (img, n) =>
            {
                try { var f = Get(n, "Flag") as ImageSource; img.Source = f; img.Visibility = f == null ? Visibility.Collapsed : Visibility.Visible; }
                catch { img.Visibility = Visibility.Collapsed; }
            };
            Action header = () =>
            {
                var b = bref.Target; if (b == null) return;
                var sel = Get(b, "SelectedNation");
                var multi = NatMultiOf(b);
                if (multi != null)
                {
                    var names = new List<string>();
                    var lst = Get(b, "Nations") as IList;
                    if (lst != null) foreach (var n in lst) if (multi.Contains(Get(n, "NationId") as string)) names.Add(NationPlainName(n));
                    string t = names.Count <= 2 ? string.Join(", ", names.ToArray()) : names[0] + ", " + names[1] + " +" + (names.Count - 2);
                    name.Text = ni.MultiCount >= 0 ? t + " (" + ni.MultiCount + ")" : t;
                    flag.Visibility = Visibility.Collapsed;
                    return;
                }
                name.Text = sel == null ? "" : label(sel);
                setFlag(flag, sel);
            };

            // the menu
            var rows = new StackPanel { Orientation = Orientation.Vertical };
            var segA = new Border(); var segB = new Border();
            var ta = new TextBlock { Text = Loc.T("ui.natAlpha"), FontSize = fs, HorizontalAlignment = HorizontalAlignment.Center };
            var tb = new TextBlock { Text = "9-1", FontSize = fs, HorizontalAlignment = HorizontalAlignment.Center };
            Action paintSwitch = () =>
            {
                bool byCount = _natCount.Value;
                segA.Background = MB(byCount ? Color.FromArgb(0, 0, 0, 0) : MenuOn); segB.Background = MB(byCount ? MenuOn : Color.FromArgb(0, 0, 0, 0));
                ta.Foreground = MB(byCount ? MenuDim : MenuText); tb.Foreground = MB(byCount ? MenuText : MenuDim);
            };
            Action fill = null;
            fill = () =>
            {
                var b = bref.Target; if (b == null) return;
                paintSwitch();
                rows.Children.Clear();
                var list = Get(b, "Nations") as IList; var sel = Get(b, "SelectedNation");
                if (list == null) return;
                var ticks = NatTicked(b);
                var items = new List<object>(); foreach (var it in list) items.Add(it);
                foreach (var n in items)
                {
                    var nation = n;
                    var g = new Grid();
                    g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                    g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                    g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1f, GridUnitType.Star) });
                    g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                    var fi = new Image { Height = fs, Stretch = Stretch.Uniform, Margin = new Thickness(0f, 0f, 6f, 0f), VerticalAlignment = VerticalAlignment.Center };
                    setFlag(fi, nation);
                    var nm = new TextBlock { Text = NationPlainName(nation), FontSize = fs, Foreground = MB(MenuText), VerticalAlignment = VerticalAlignment.Center };
                    int c = CountFor(ni, nation);
                    var ct = new TextBlock { Text = c >= 0 ? c.ToString() : "", FontSize = fs, Foreground = MB(MenuDim), Margin = new Thickness(16f, 0f, 0f, 0f), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
                    var nid = Get(nation, "NationId") as string;
                    bool ticked = nid == "All" ? ticks.Count == 0 : ticks.Contains(nid);
                    var tick = new Border
                    {
                        Width = fs + 2f, Height = fs + 2f, VerticalAlignment = VerticalAlignment.Center,
                        BorderBrush = MB(MenuDim), BorderThickness = new Thickness(1f), Background = MB(ticked ? MenuOn : Color.FromArgb(0, 0, 0, 0)),
                        Child = ticked ? new TextBlock { Text = "✓", FontSize = fs - 2f, Foreground = MB(MenuText), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } : null
                    };
                    // the hit area of the tick is larger than the box (the gap to the flag belongs to it)
                    var tickHit = new Border { Padding = new Thickness(2f, 2f, 8f, 2f), Child = tick, Background = MB(Color.FromArgb(0, 0, 0, 0)), VerticalAlignment = VerticalAlignment.Stretch };
                    try { ToolTipService.SetToolTip(tickHit, Loc.T("tip.natCheck")); } catch { }
                    Grid.SetColumn(tickHit, 0); Grid.SetColumn(fi, 1); Grid.SetColumn(nm, 2); Grid.SetColumn(ct, 3);
                    g.Children.Add(tickHit); g.Children.Add(fi); g.Children.Add(nm); g.Children.Add(ct);
                    bool on = sel != null && ReferenceEquals(nation, sel) && NatMultiOf(b) == null;
                    var row = new Border { Padding = new Thickness(6f, 3f, 6f, 3f), Child = g, Background = MB(on ? MenuOn : Color.FromArgb(0, 0, 0, 0)) };
                    row.MouseEnter += (s, e) => row.Background = MB(on ? MenuOn : MenuHot);
                    row.MouseLeave += (s, e) => row.Background = MB(on ? MenuOn : Color.FromArgb(0, 0, 0, 0));
                    row.PreviewMouseLeftButtonDown += (s, e) =>
                    {
                        e.Handled = true;
                        var bb = bref.Target; if (bb == null) return;
                        bool onTick = tickHit.IsMouseOver;
                        if (!onTick)
                        {
                            try { var pt = e.GetPosition(tickHit); onTick = pt.X >= 0f && pt.Y >= 0f && pt.X <= tickHit.ActualWidth && pt.Y <= tickHit.ActualHeight; } catch { }
                        }
                        if (onTick)   // the tick: the menu stays open, whatever happens
                        {
                            try { NatToggle(bb, nid); } catch (Exception ex) { Trace("country menu (tick): " + ex.Message); }
                            try { fill(); } catch (Exception ex) { Trace("country menu (fill): " + ex.Message); }
                            return;
                        }
                        try { NatChoose(bb, nation); } catch (Exception ex) { Trace("country menu: " + ex.Message); }
                        try { if (popup != null) popup.IsOpen = false; } catch { }
                    };
                    rows.Children.Add(row);
                    if (on) { var r = row; try { r.BringIntoView(); } catch { } }
                }
            };
            ni.Refresh = () => { header(); if (popup != null && popup.IsOpen) fill(); };

            Action<Border, bool> wire = (seg, byCountValue) =>
            {
                seg.Padding = new Thickness(0f, 3f, 0f, 3f);
                seg.PreviewMouseLeftButtonDown += (s, e) =>
                {
                    e.Handled = true;
                    try
                    {
                        var bb = bref.Target; if (bb == null || _natCount.Value == byCountValue) return;
                        SetNatCount(bb, byCountValue);   // the filters run, SyncNations sorts the list and calls Refresh
                        fill();
                    }
                    catch (Exception ex) { Trace("country menu: " + ex.Message); }
                };
                try { ToolTipService.SetToolTip(seg, Loc.T(byCountValue ? "tip.natCount" : "tip.natAlpha")); } catch { }
            };
            segA.Child = ta; segB.Child = tb; wire(segA, false); wire(segB, true);
            var sw = new Grid { Margin = new Thickness(0f, 0f, 0f, 4f) };
            sw.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1f, GridUnitType.Star) });
            sw.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1f, GridUnitType.Star) });
            Grid.SetColumn(segA, 0); Grid.SetColumn(segB, 1); sw.Children.Add(segA); sw.Children.Add(segB);
            var swFrame = new Border { BorderBrush = MB(MenuLine), BorderThickness = new Thickness(1f), Child = sw, Margin = new Thickness(0f, 0f, 0f, 4f) };
            var scroll = new ScrollViewer { MaxHeight = 360f, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = rows };
            var col = new StackPanel { Orientation = Orientation.Vertical };
            col.Children.Add(swFrame); col.Children.Add(scroll);
            var back = new Border
            {
                HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Padding = new Thickness(6f),
                Background = MB(MenuBack), BorderBrush = MB(MenuLine), BorderThickness = new Thickness(1f), Child = col
            };
            popup = new Popup { PlacementTarget = btn, Placement = PlacementMode.Bottom, StaysOpen = true, Child = back };
            bool entered = false;
            back.MouseEnter += (s, e) => entered = true;
            back.MouseLeave += (s, e) =>
            {
                if (!entered) return;
                // the rows are made again after a tick: the game may then report a leave although the mouse is still inside - only a mouse outside closes
                try
                {
                    var pt = e.GetPosition(back);
                    if (pt.X >= 0f && pt.Y >= 0f && pt.X <= back.ActualWidth && pt.Y <= back.ActualHeight) return;
                }
                catch { }
                try { popup.IsOpen = false; } catch { }
            };
            btn.Click += (o, e) =>
            {
                try
                {
                    if (popup.IsOpen) { popup.IsOpen = false; return; }
                    entered = false;
                    back.MinWidth = Math.Max(btn.ActualWidth, 120f);
                    fill();
                    popup.IsOpen = true;
                }
                catch (Exception ex) { Trace("country menu: " + ex.Message); }
            };

            host.Children.Insert(host.Children.IndexOf(combo) + 1, btn);
            host.Children.Add(popup);
            combo.Visibility = Visibility.Collapsed;
            header();
            return true;
        }

        static int CountFor(NatInfo ni, object nation)
        {
            int c;
            if (ni.Count.TryGetValue(nation, out c)) return c;
            return -1;
        }
    }
}
