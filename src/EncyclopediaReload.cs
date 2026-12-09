using System;
using System.Reflection;
using System.Runtime.CompilerServices;
using BepInEx.Configuration;

namespace AlternativeGameInterface
{
    /// <summary>
    /// Encyclopedia (3D): the Test button of the Unit Reference window, pressed for the unit that is already on the stage, only re-reads the variant (names,
    /// flag, livery) and leaves the unit and its ini files as they were loaded. With this option the button drops the game's ini cache and makes the unit
    /// again (ObjectBase.ReloadUnit, what the game's test-mode key ReloadCurrentObject does): the model, the ini of the unit and of its weapons are read from
    /// the files again. For another unit the cache is dropped before the game makes it.
    /// </summary>
    public partial class AlternativeGameInterfacePlugin
    {
        ConfigEntry<bool> _testReload;
        static readonly ConditionalWeakTable<object, object> TestWrapped = new ConditionalWeakTable<object, object>();
        const BindingFlags AnyInst = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        void BindEncReloadConfig()
        {
            _testReload = Config.Bind("UnitReference", "EncyclopediaReload", true,
                "Encyclopedia (3D): the Test button re-reads the model and the ini files of the unit that is already shown (the game drops its ini cache and makes the unit again). Off = as in the game: only the variant is refreshed.");
        }

        /// <summary>Once per Unit Reference view model of the Encyclopedia: puts its own command in place of the Test button's.</summary>
        void EncReloadStep(object vm)
        {
            if (_testReload == null || !_testReload.Value || !GetB(vm, "IsTestMode")) return;
            object d;
            if (TestWrapped.TryGetValue(vm, out d)) return;
            var orig = Get(vm, "TestCommand");
            var dc = GameAssembly() == null ? null : GameAssembly().GetType("SeaPower.DelegateCommand");
            if (orig == null || dc == null) return;
            Action<object> run = x => EncReload(vm, orig, x);
            var cmd = Activator.CreateInstance(dc, new object[] { run });
            SetV(vm, "TestCommand", cmd);
            TestWrapped.Add(vm, cmd);
            Trace("Encyclopedia: Test button reloads the unit and its ini files");
        }

        static object Single(Assembly asm, string type)
        {
            var t = asm.GetType(type); var sg = asm.GetType("SeaPower.Singleton`1");
            var p = t == null || sg == null ? null : sg.MakeGenericType(t).GetProperty("Instance", BindingFlags.Static | BindingFlags.Public);
            return p == null ? null : p.GetValue(null, null);
        }

        static object SelectedObject(Assembly asm)
        {
            var rp = Single(asm, "SeaPower.RenderPosition");
            var m = rp == null ? null : rp.GetType().GetMethod("getSelectedObject", AnyInst, null, Type.EmptyTypes, null);
            return m == null ? null : m.Invoke(rp, null);
        }

        void EncReload(object vm, object orig, object x)
        {
            var asm = GameAssembly();
            try
            {
                var entry = Get(vm, "SelectedMuseumEntry");
                var sel = SelectedObject(asm);
                var obp = sel == null ? null : sel.GetType().GetField("_obp", AnyInst | BindingFlags.FlattenHierarchy) == null ? null : GetFieldValue(sel, "_obp");
                var ini = sel == null ? null : sel.GetType().GetMethod("getObjectIniName", AnyInst, null, Type.EmptyTypes, null);
                bool same = entry != null && obp != null && ini != null && TextOf(ini.Invoke(sel, null)) == TextOf(Get(entry, "IniRef"));
                Trace("Encyclopedia Replace pressed: entry=" + (entry == null ? "none" : TextOf(Get(entry, "IniRef")) + " " + entry.GetType().Name) + ", unit on the stage=" + (ini == null ? "none" : TextOf(ini.Invoke(sel, null))) + ", same=" + same);
                var inv = asm.GetType("SeaPower.IniHandler");
                var im = inv == null ? null : inv.GetMethod("invalidateCache", BindingFlags.Static | BindingFlags.Public, null, Type.EmptyTypes, null);
                if (im != null) im.Invoke(null, null);
                if (same)
                {
                    var lo = Get(vm, "SelectedLoadout"); var name = TextOf(Get(lo, "Name"));
                    var loadout = lo != null && !string.IsNullOrEmpty(name) && name != "None" ? name : "Default";
                    var f = obp.GetType().GetField("_loadoutVariant", AnyInst);
                    if (f != null) f.SetValue(obp, loadout);
                    var rl = sel.GetType().GetMethod("ReloadUnit", AnyInst, null, Type.EmptyTypes, null);
                    if (rl != null)
                    {
                        rl.Invoke(sel, null);
                        var now = SelectedObject(asm);
                        var cv = vm.GetType().GetMethod("ChangeVariant", AnyInst);
                        if (now != null && cv != null) cv.Invoke(vm, new object[] { now, entry });   // the chosen variant on the new object, as the game does
                        Trace("Encyclopedia: unit " + TextOf(Get(entry, "IniRef")) + " made again, ini cache dropped (loadout " + loadout + ")");
                        return;
                    }
                }
            }
            catch (Exception e) { Trace("Encyclopedia reload: " + (e.InnerException ?? e).Message); }
            try { ((System.Windows.Input.ICommand)orig).Execute(x); Trace("Encyclopedia Replace: the game's command done"); }
            catch (Exception e) { Trace("Encyclopedia Replace: the game's command failed: " + (e.InnerException ?? e)); }
        }

        static object GetFieldValue(object o, string name)
        {
            for (var t = o.GetType(); t != null; t = t.BaseType)
            { var f = t.GetField(name, AnyInst | BindingFlags.DeclaredOnly); if (f != null) return f.GetValue(o); }
            return null;
        }
    }
}
