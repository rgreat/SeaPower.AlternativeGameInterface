using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;

namespace AlternativeGameInterface
{
    /// <summary>
    /// Create Mod window (Mods menu): with "Update Existing" and a Workshop item chosen, Pick Folder and Pick Image are filled in at once - the folder
    /// of the mod in StreamingAssets (a top-level folder with an _info.ini whose name is the item's title, or whose folder name is the title without spaces)
    /// and its picture (thumbnail.jpg / .png, up to the game's 1 MB limit).
    ///
    /// ModCreateFit: the game's form lets the Change Log box grow with its text without a limit (its row is 'Auto'), a long log pushes the rows below it
    /// (Required Workshop IDs, Engagement presets, Submit) out of the window - the boxes cannot be scrolled either (the game's TextBox template keeps the
    /// inner scrollviewer without the scroll properties). Here: the Change Log box stops at 30 % of the window's height (kept while the window is resized,
    /// the window itself is remembered by the mod) and the Change Log / Mod Description boxes get a vertical scrollbar when their text does not fit.
    /// </summary>
    public partial class AlternativeGameInterfacePlugin
    {
        ConfigEntry<bool> _modCreateFill;
        ConfigEntry<bool> _modCreateFit;
        static FieldInfo _mcPreviewPath;
        McFitHandler _mcFitHandler;
        /// <summary>Windows of the Create Mod form that already have their Change Log box: window -> the box.</summary>
        static readonly ConditionalWeakTable<object, object> McFitBoxes = new ConditionalWeakTable<object, object>();
        /// <summary>Create Mod views already set up (a view whose window was not attached yet is tried again at its Loaded).</summary>
        static readonly ConditionalWeakTable<object, object> McFitDone = new ConditionalWeakTable<object, object>();

        void BindModCreateConfig()
        {
            _modCreateFill = Config.Bind("General", "ModCreateFill", true,
                "Create Mod window: with Update Existing, choosing a Workshop item fills in Pick Folder (the mod's folder in StreamingAssets) and Pick Image (its thumbnail.jpg).");
            _modCreateFit = Config.Bind("General", "ModCreateFit", true,
                "Create Mod window: the Change Log box stops at 30 % of the window's height (it follows the window when it is resized) and the Change Log / Mod " +
                "Description boxes scroll vertically when their text is longer than the box. Without it the game's boxes grow with the text and push the rows " +
                "below out of the window. Applies to the windows opened after the switch.");
        }

        void HookModCreate(Harmony harmony, Assembly asm)
        {
            var v = asm.GetType("SeapowerUI.CreateModMenuView");
            var ctor = v == null ? null : v.GetConstructor(Type.EmptyTypes);
            if (ctor != null) { harmony.Patch(ctor, postfix: Hm("ModCreateViewCreated")); Trace("patched CreateModMenuView..ctor"); }
            else Trace("CreateModMenuView not found: ModCreateFit is not available");

            var t = asm.GetType("SeapowerUI.ViewModels.CreateModMenuViewModel");
            var p = t == null ? null : t.GetProperty("SelectedUserCreatedMod", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            var set = p == null ? null : p.GetSetMethod(true);
            _mcPreviewPath = t == null ? null : t.GetField("previewImagePath", BindingFlags.Instance | BindingFlags.NonPublic);
            if (set != null && _mcPreviewPath != null) { TryPatch(harmony, set, null, "ModCreateSelectedPostfix", null); Trace("patched CreateModMenuViewModel.SelectedUserCreatedMod"); }
            else Trace("CreateModMenuViewModel not found: ModCreateFill not available");
        }

        /// <summary>Receives the Loaded event of a Create Mod view and the SizeChanged of its window (bound to Noesis' delegates by reflection).</summary>
        sealed class McFitHandler
        {
            public AlternativeGameInterfacePlugin Plugin;
            public void Loaded(object sender, object e) { if (Enabled) Plugin.FitCreateMod(sender, "loaded"); }
            public void WinSize(object sender, object e) { Plugin.CreateModWinSize(sender); }
        }

        static void ModCreateViewCreated(object __instance)
        {
            var a = Active;
            if ((object)a == null || a._modCreateFit == null || !a._modCreateFit.Value || __instance == null) return;
            if (a._mcFitHandler == null) a._mcFitHandler = new McFitHandler { Plugin = a };
            a.Hook(__instance, "Loaded", a._mcFitHandler, "Loaded");
            a.FitCreateMod(__instance, "created");     // the view has no window yet here; retried at Loaded
        }

        /// <summary>Change Log = the box with MinLines (3 in the game's XAML), Mod Description = the other box that wraps its text.</summary>
        void FitCreateMod(object view, string when)
        {
            try
            {
                var root = view as Noesis.FrameworkElement;
                if (root == null || _modCreateFit == null || !_modCreateFit.Value || McFitDone.TryGetValue(view, out _)) return;
                Noesis.TextBox changelog = null, description = null;
                var stack = new Stack<Noesis.DependencyObject>(); stack.Push(root);
                for (int budget = 5000; stack.Count > 0 && --budget > 0;)
                {
                    var e = stack.Pop();
                    var tb = e as Noesis.TextBox;
                    if (tb != null)
                    {
                        if (tb.MinLines >= 3) changelog = tb;
                        else if (tb.TextWrapping == Noesis.TextWrapping.Wrap) description = tb;
                        continue;
                    }
                    int n = Noesis.VisualTreeHelper.GetChildrenCount(e);
                    for (int k = 0; k < n; k++) { var c = Noesis.VisualTreeHelper.GetChild(e, k); if (c != null) stack.Push(c); }
                }
                if (changelog == null && description == null) return;      // the boxes are not in the tree yet
                var win = AncestorWindow(root);
                if (win == null) return;                                   // the view is not in a window yet: retried at Loaded
                McFitDone.Add(view, new object());
                foreach (var tb in new[] { changelog, description })
                {
                    if (tb == null) continue;
                    tb.VerticalScrollBarVisibility = Noesis.ScrollBarVisibility.Auto;
                    tb.HorizontalScrollBarVisibility = Noesis.ScrollBarVisibility.Disabled;   // both wrap their text, no sideways scrolling
                    var sv = FindDescendant<Noesis.ScrollViewer>(tb);    // the game's TextBox template keeps the inner scrollviewer without these values
                    if (sv != null) { sv.VerticalScrollBarVisibility = Noesis.ScrollBarVisibility.Auto; sv.HorizontalScrollBarVisibility = Noesis.ScrollBarVisibility.Disabled; }
                }
                if (changelog != null)
                {
                    McFitBoxes.Remove(win); McFitBoxes.Add(win, changelog);
                    changelog.MaxHeight = Math.Max(60f, ((Noesis.FrameworkElement)win).ActualHeight * 0.3f);
                    Hook(win, "SizeChanged", _mcFitHandler, "WinSize");
                    Trace("create mod: Change Log capped at 30 % of the window, boxes scroll vertically (" + when + ")");
                }
                else Trace("create mod: no Change Log box found (game updated?), description only (" + when + ")");
            }
            catch (Exception e) { Trace("create mod fit: " + e.Message); }
        }

        /// <summary>The window of the form was resized: the Change Log box follows at 30 % of the window's height.</summary>
        void CreateModWinSize(object win)
        {
            try
            {
                var fe = win as Noesis.FrameworkElement;
                if (McFitBoxes.TryGetValue(win, out var box) && box is Noesis.TextBox tb && fe != null)
                    tb.MaxHeight = Math.Max(60f, fe.ActualHeight * 0.3f);
            }
            catch { }
        }

        /// <summary>The game's window (SeapowerUI.Window) that holds the element, up the visual tree.</summary>
        object AncestorWindow(Noesis.DependencyObject e)
        {
            for (var p = Noesis.VisualTreeHelper.GetParent(e); p != null; p = Noesis.VisualTreeHelper.GetParent(p))
                if (_winType != null && _winType.IsInstanceOfType(p)) return p;
            return null;
        }

        static string Plain(string s)
        {
            var sb = new System.Text.StringBuilder();
            foreach (var ch in s ?? "") if (char.IsLetterOrDigit(ch)) sb.Append(char.ToLowerInvariant(ch));
            return sb.ToString();
        }

        /// <summary>Names written in the _info.ini of a mod (Name= of every Language_ section).</summary>
        static List<string> InfoNames(string ini)
        {
            var names = new List<string>();
            try
            {
                bool lang = false;
                foreach (var raw in File.ReadAllLines(ini))
                {
                    var l = raw.Trim();
                    if (l.StartsWith("[")) { lang = l.StartsWith("[Language_", StringComparison.OrdinalIgnoreCase); continue; }
                    if (lang && l.StartsWith("Name=", StringComparison.OrdinalIgnoreCase)) names.Add(l.Substring(5).Trim());
                }
            }
            catch { }
            return names;
        }

        static string FindModFolder(string title)
        {
            string want = Plain(title);
            if (want.Length == 0) return null;
            string byName = null;
            foreach (var dir in Directory.GetDirectories(Application.streamingAssetsPath))
            {
                string leaf = Path.GetFileName(dir);
                if (string.Equals(leaf, "original", StringComparison.OrdinalIgnoreCase)) continue;
                string ini = Path.Combine(dir, "_info.ini");
                if (!File.Exists(ini)) continue;
                if (Plain(leaf) == want) return dir;
                if (byName == null) foreach (var n in InfoNames(ini)) if (Plain(n) == want) { byName = dir; break; }
            }
            return byName;
        }

        static Texture2D _mcTex;

        static Texture2D LoadPicture(string path)
        {
            try
            {
                var tex = new Texture2D(2, 2);
                Type ic = null;
                foreach (var asm in AppDomain.CurrentDomain.GetAssemblies()) { ic = asm.GetType("UnityEngine.ImageConversion"); if (ic != null) break; }
                var load = ic == null ? null : ic.GetMethod("LoadImage", new[] { typeof(Texture2D), typeof(byte[]) });
                if (load != null && (bool)load.Invoke(null, new object[] { tex, File.ReadAllBytes(path) })) return tex;
                UnityEngine.Object.Destroy(tex);
            }
            catch { }
            return null;
        }

        static void ModCreateSelectedPostfix(object __instance)
        {
            var a = Active;
            if ((object)a == null || a._modCreateFill == null || !a._modCreateFill.Value) return;
            try
            {
                var sel = a.Get(__instance, "SelectedUserCreatedMod");
                if (sel == null || !(a.Get(__instance, "UpdateExisting") is bool) || !(bool)a.Get(__instance, "UpdateExisting")) return;
                var title = sel.GetType().GetProperty("Item2").GetValue(sel, null) as string;
                string folder = FindModFolder(title);
                if (folder == null) { Trace("Create Mod: no local folder for '" + title + "'"); return; }
                a.SetV(__instance, "FolderPath", folder);
                Trace("Create Mod: folder " + folder);
                // the named picture first; else any picture of the folder that is 512 x 512 (the Workshop's size) and within the game's 1 MB limit
                var order = new List<string>();
                foreach (var n in new[] { "thumbnail.jpg", "thumbnail.jpeg", "thumbnail.png", "preview.jpg", "preview.png" }) order.Add(Path.Combine(folder, n));
                var rest = new List<string>();
                foreach (var f in Directory.GetFiles(folder))
                {
                    string ext = Path.GetExtension(f).ToLowerInvariant();
                    if ((ext == ".jpg" || ext == ".jpeg" || ext == ".png") && !order.Exists(x => string.Equals(x, f, StringComparison.OrdinalIgnoreCase))) rest.Add(f);
                }
                rest.Sort(StringComparer.OrdinalIgnoreCase);
                int named = order.Count; order.AddRange(rest);
                for (int k = 0; k < order.Count; k++)
                {
                    var f = order[k];
                    if (!File.Exists(f) || new FileInfo(f).Length > 1000000) continue;
                    var tex = LoadPicture(f);
                    if (tex == null) continue;
                    if (k >= named && (tex.width != 512 || tex.height != 512)) { UnityEngine.Object.Destroy(tex); continue; }
                    a.SetV(__instance, "PreviewImage", new Noesis.TextureSource(tex));
                    var old = _mcTex; _mcTex = tex;
                    if (old != null) { try { UnityEngine.Object.Destroy(old); } catch { } }      // the picture of the previous choice
                    _mcPreviewPath.SetValue(__instance, f);
                    Trace("Create Mod: image " + f + " " + tex.width + "x" + tex.height);
                    return;
                }
                Trace("Create Mod: no picture in " + folder);
            }
            catch (Exception e) { Trace("Create Mod fill: " + e.Message); }
        }
    }
}
