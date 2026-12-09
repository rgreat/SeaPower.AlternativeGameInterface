namespace AlternativeGameInterface
{
    /// <summary>
    /// The gear of the World View window (the 3D picture) opens the settings window of the mod used last (SettingsHub.OpenLastOther: another active mod, e.g. Alternative
    /// Special Effects); when the last one is this mod, or none, it opens our own. Every settings window marks its mod as the last one when it is built (kit ModRow ->
    /// SettingsHub.MarkLast), so the menu button and the gear agree.
    /// </summary>
    public partial class AlternativeGameInterfacePlugin
    {
        const string OwnHubId = "alternative-game-interface";
        const string AseHubId = "alternative-special-effects";

        /// <summary>The gear of the World View window: when Alternative Special Effects is installed and ticked in the Mods menu, it opens ITS settings (the 3D picture's effects are set
        /// there), whatever mod was used last. False = the mod is not there: the gear works as before (the mod used last, else ours).</summary>
        bool OpenSpecialEffects(Noesis.UIElement anchor)
        {
            try
            {
                var e = Rgreat.Hub.SettingsHub.ActiveMods().Find(x => Rgreat.Hub.SettingsHub.IdOf(x) == AseHubId);
                var open = e == null || e.Length < 5 ? null : e[4] as System.Action<object>;
                if (open == null) return false;
                Rgreat.Hub.SettingsHub.MarkLast(AseHubId);
                open(anchor);
                Trace("settings gear: World View opens the settings of Alternative Special Effects");
                return true;
            }
            catch (System.Exception ex) { Trace("settings gear: Special Effects: " + ex.Message); return false; }
        }
    }
}
