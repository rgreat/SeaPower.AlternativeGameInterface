using System;
using System.Collections;
using System.Reflection;
using BepInEx.Configuration;
using HarmonyLib;
using Noesis;

namespace AlternativeGameInterface
{
    /// <summary>
    /// Mod Profiles (Mods menu): every saved profile gets a Save button next to Load and Delete. It writes the current mod selection and load order over
    /// that profile (the game's own SaveProfileCommand with the profile's name put into the name box first). The game's row template is replaced by
    /// one with the third button; the texts are the game's own (genericsave / genericload / genericdelete).
    /// </summary>
    public partial class AlternativeGameInterfacePlugin
    {
        ConfigEntry<bool> _profileSave;
        static Type _delegateCommand;

        void BindModProfilesConfig()
        {
            _profileSave = Config.Bind("General", "ModProfileSave", true,
                "Mod Profiles (Mods menu): a Save button on every saved profile, next to Load and Delete; it overwrites that profile with the current mod selection and load order.");
        }

        void HookModProfiles(Harmony harmony, Assembly asm)
        {
            var view = asm.GetType("SeapowerUI.ModMenuView");
            _delegateCommand = asm.GetType("SeaPower.DelegateCommand");
            var ctor = view == null ? null : view.GetConstructor(Type.EmptyTypes);
            if (ctor != null && _delegateCommand != null) { TryPatch(harmony, ctor, null, "ModProfilesViewPostfix", null); Trace("patched ModMenuView constructor (ModProfileSave)"); }
            else Trace("ModMenuView / DelegateCommand not found: ModProfileSave not available");
        }

        static void ModProfilesViewPostfix(object __instance)
        {
            var a = Active;
            var v = __instance as FrameworkElement;
            if ((object)a == null || a._profileSave == null || !a._profileSave.Value || v == null) return;
            try
            {
                int tries = 0;
                RoutedEventHandler loaded = null;
                Noesis.EventHandler layout = null;
                Action attempt = () =>
                {
                    if (a.ProfileRowsStep(v) || ++tries > 20) { v.LayoutUpdated -= layout; }
                };
                loaded = (o, e) => { v.Loaded -= loaded; attempt(); if (tries <= 20 && !a.ProfileRowsDone(v)) v.LayoutUpdated += layout; };
                layout = (o, e) => attempt();
                v.Loaded += loaded;
            }
            catch (Exception e) { Trace("ModProfileSave: " + e.Message); }
        }

        static readonly System.Runtime.CompilerServices.ConditionalWeakTable<object, object> ProfileRowsMade = new System.Runtime.CompilerServices.ConditionalWeakTable<object, object>();
        bool ProfileRowsDone(object v) { object d; return ProfileRowsMade.TryGetValue(v, out d); }

        /// <summary>Finds the profiles list of the view and puts the template with the Save button on it. True when done (or nothing more to try).</summary>
        bool ProfileRowsStep(FrameworkElement v)
        {
            if (ProfileRowsDone(v)) return true;
            var vm = v.DataContext;
            var names = vm == null ? null : Get(vm, "ProfileNames");
            if (names == null) return false;
            var ic = FindProfileList(v, names);
            if (ic == null) return false;
            var res = v.TryFindResource("LanguageResourceInterface");
            string save = Lang(res, "genericsave", "Save"), load = Lang(res, "genericload", "Load"), del = Lang(res, "genericdelete", "Delete");
            var vmRef = vm;
            Action<object> run = x =>
            {
                try
                {
                    var name = x as string;
                    if (string.IsNullOrWhiteSpace(name)) return;
                    SetV(vmRef, "ProfileName", name);
                    var cmd = Get(vmRef, "SaveProfileCommand");
                    var ex = cmd == null ? null : cmd.GetType().GetMethod("Execute");
                    if (ex != null) ex.Invoke(cmd, new object[] { null });
                    Trace("mod profile saved over: " + name);
                }
                catch (Exception e) { Trace("ModProfileSave: " + (e.InnerException ?? e).Message); }
            };
            var cmdObj = Activator.CreateInstance(_delegateCommand, new object[] { run });
            ic.Tag = cmdObj;
            string ancestor(string type) { return "{Binding RelativeSource={RelativeSource Mode=FindAncestor, AncestorType=" + type + "}, "; }
            string btn(int col, string text, string path, string bind) =>
                "<Button Grid.Column=\"" + col + "\" Content=\"" + System.Security.SecurityElement.Escape(text) + "\" Padding=\"15,0\" Command=\"" + ancestor(bind) + "Path=" + path + "}\" CommandParameter=\"{Binding}\"/>";
            var xaml = "<DataTemplate xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\" xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\">" +
                "<Grid Margin=\"0,0,0,4\"><Grid.ColumnDefinitions><ColumnDefinition Width=\"*\"/><ColumnDefinition Width=\"5\"/><ColumnDefinition Width=\"Auto\"/><ColumnDefinition Width=\"5\"/><ColumnDefinition Width=\"Auto\"/><ColumnDefinition Width=\"5\"/><ColumnDefinition Width=\"Auto\"/></Grid.ColumnDefinitions>" +
                "<TextBlock Grid.Column=\"0\" Text=\"{Binding}\" VerticalAlignment=\"Center\" Foreground=\"{DynamicResource Brush.Glyph.Highlight}\"/>" +
                btn(2, save, "Tag", "ItemsControl") + btn(4, load, "DataContext.LoadProfileCommand", "UserControl") + btn(6, del, "DataContext.DeleteProfileCommand", "UserControl") +
                "</Grid></DataTemplate>";
            ic.ItemTemplate = (DataTemplate)GUI.ParseXaml(xaml);
            ProfileRowsMade.Add(v, v);
            Trace("mod profiles: a Save button added to every profile row");
            return true;
        }

        string Lang(object res, string key, string fallback)
        {
            try
            {
                var dict = res == null ? null : Get(res, "LanguageDictionary");
                var item = dict == null ? null : dict.GetType().GetProperty("Item", new[] { typeof(string) });
                var s = item == null ? null : item.GetValue(dict, new object[] { key }) as string;
                if (!string.IsNullOrEmpty(s)) return s;
            }
            catch { }
            return fallback;
        }

        static ItemsControl FindProfileList(DependencyObject root, object names)
        {
            var ic = root as ItemsControl;
            if (ic != null && ReferenceEquals(ic.ItemsSource, names)) return ic;
            int n = VisualTreeHelper.GetChildrenCount(root);
            for (int i = 0; i < n; i++)
            {
                var r = FindProfileList(VisualTreeHelper.GetChild(root, i), names);
                if (r != null) return r;
            }
            return null;
        }
    }
}
