[b]Version 3.0.0[/b]

Alternative Game Interface: a flexible Sea Power UI. Desktop mode with several monitors, windows that remember their place and state, transparency, a richer interface for missions and campaigns.

[b]Source code:[/b] [url=https://github.com/rgreat/SeaPower.AlternativeGameInterface]rgreat/SeaPower.AlternativeGameInterface[/url] - the mod's release repository: full source code and the released builds.

[h1]Requires [b]R.A.T.S. Keel[/b] (main) or [b]Anchor Chain[/b] (fallback)[/h1]

[h1]Features[/h1]
[olist]
[*]Remembers the position and size of chosen windows and restores them when a window is opened again.
[*]Double-click a window's title bar to maximize it, double-click again to restore it. A window closed maximized opens maximized.
[*]Clicking a window brings it to the front. Mission briefings and scripted messages always stay on top; a maximized Tactical Display or World View stays at the back.
[*]Windows snap to the screen edges and to each other.
[*]Several windows of one kind (e.g. Weapon Reference) open slightly shifted.
[*]Windows can be dragged partly off the screen.
[*]Remembers which mission windows were open and restores that at the next mission start.
[*]Thin, customizable frame around draggable windows and the game's tooltips.
[*]In-game settings window (gear button in the title bar of a remembered window): tabs, search, hints, undo, a row of mods, one shared language.
[*]Background pictures of the main menu and loading screens: only the mods' (default), mixed with the game's, or only the game's. Main menu: slideshow (default) or game video.
[*]Main menu: "Encyclopedia" opens the Unit Reference window at once, "Encyclopedia 3D" is the game's own (optional). Save / Load in the pause menu of Encyclopedia 3D. Mod Profiles get a Save button.
[*]Mission editor: the open-mission picker starts in the last mission's folder; *.ini files are light blue. Save / Load windows remember their last folder and sort order; Load game opens on entering Scenarios / Campaign, beside the menu; Create Mod fills in the Workshop item's folder and picture, its window is remembered, Change Log / Description scroll instead of overflowing the window.
[*]Enhances the UI of the Unit Reference (encyclopedia) window:
Adds a movable splitter between the unit tree and the unit data; the tree width is remembered.
The country, the search panel (category, filters, text) and the shown / hidden tree are remembered.
A tidier tree: classes sorted by service date, loadout variants (Early, Late, ASW...) gathered under the class.
The tree scrolls to the selected unit; the wheel scrolls it only over the tree.
A click on a class selects its earliest variant (optional).
The unit the window was opened for stays in the tree despite filters.
Without "Search by name only" the search also covers descriptions and unit ids.
Tooltips on the links to weapons, sensors, systems.
Loadout selector for ships, submarines and land units too, not only aircraft.
"Source" drop-down by the search box: show units of the ticked sources (base game, mods).
"Armed only" (hides unarmed units); countries show unit counts, sortable.
Propulsion of ships and submarines (engine type and power) next to Max Speed.
Tabs: double-click a unit to open it in a tab (Shift: new window); drag tabs to reorder or out into a window.
[*]Unit Status window:
Reference tab: the Unit Reference of the selected unit right in the window (also of a known-type contact).
Damage Control tab: adjustable minimum height (the Auto DC panel stays visible); the damage lists scroll with the wheel.
The window title and the name beside the tabs show the unit's name, class or type and class, as you choose.
[*]Right click on the flag or name in the unit panel opens the unit's context menu.
[*]Campaign "Strict loadouts" (optional): a check box on the start screen; the Task Force Builder offers ship versions only for ships the mission offers or you own.
[*]Localization: settings and hints in the game's 9 languages; texts editable (lang folder).
[*]Desktop mode (on by default) ("Enable desktop mode"): Tactical Display and World View work as ordinary windows (free move and size, snapping, levels). The "Toggle fullscreen minimap" key (Tab by default) switches between 2 - 5 desktops: each keeps the place, size, look and open state of the windows; the active desktop is remembered. A replaceable backdrop picture is behind them. Backspace shows the 3D view full screen. The compass tape moves into the World View window.
[*]A small arrow next to the gear of a window opens its look menu: opacity, scale, text contrast and level; World View: camera offset (as the Camera Offset mod). The Tactical Display and World View start at the bottom level.
[*]The mission's time panel and the mission timer under it can be dragged; double-click puts them back. The place is kept per desktop. A saved mission can be paused as soon as it is loaded and its briefing closed at once (two options).
[*]Unit Status: a "Track State" tab for a selected contact of another side, in an optional compact layout.
[*]Campaign: the "Upgrade ship..." button in the Task Force Builder; a damaged ship can be dismissed (repair cost deducted); loadouts are sorted by date; a hull swap is priced from the roster. A submarine away for service stays in the Reserve and is shown on the Submarines tab.
[*]Main menu: the News window gets the mod's gear and frame and fills the free area; "_Custom Mission" is hidden in SCENARIOS; the game's resize cursors work outside a mission.
[*]Optional "Keep map view on resize": the Tactical Display's zoom follows its window size, so the visible area stays.
[*]Event Log: every track number is a link; a repeated click centres the Tactical Display on it (both optional). A compact layout and wrapping of long lines (optional).
[*]Settings entry "Game Interface" in the main menu (under Mod Manager) and the pause menu (under Options); with several of the author's mods it becomes "Alternative Mods".
[*]Binoculars: at max zoom they start with the normal view instead of the night / thermal filter (by day, optional). Ship binoculars can look below the horizon (In Mission tab).
[*]Desktop mode: the other monitors work like the main one for windows (Monitor in the window's menu).
[*]Formation Manager: optionally a click goes to the unit and a double click centres the map.
[*]Tactical Display: unit labels on a chosen side, without overlaps (other sides first, then fewer lines); formation names around the formation (with distance and altitude for flights), formation lines, FRND inside the label; Shift + wheel zooms finer. A contact's position ellipse never comes nearer than the sensor; many sonobuoys shrink and lose their text.
[*]Video options: the Frame Rate Limit slider goes up to 250, with a "Remove frame rate limit" check box; the V-Sync list gets "Adaptive V-Sync"; an optional FPS counter on every monitor (its place is kept per desktop).
[/olist]

[h1]Compatibility[/h1]
[list]
[*]Supports Sea Power version 0.9.2 and newer.
[*]Loaders: R.A.T.S. Keel (main) or Anchor Chain (fallback).
[/list]

[h1]Install[/h1]
[olist]
[*]Subscribe to [url=https://steamcommunity.com/workshop/filedetails/?id=3835527459]RATS Keel[/url] (the main loader; [url=https://steamcommunity.com/workshop/filedetails/?id=3380210757]Anchor Chain[/url] is a fallback) and follow instructions on mods page.
[*]Subscribe to this mod.
[*]Start [b]Sea Power[/b].
[*]Enable mod in game's [b]Mod Manager[/b] and press [b]Apply[/b] button.
[/olist]

[h1]Usage[/h1]
[list]
[*]Windows remembered by default: Tactical Display, World View, Unit Reference, Unit Status, Event Log, Formation Manager, Task Force Builder, Weapon Reference, Sensor Reference, Standing Orders, Formation Editor, Notifications list, Create Mod.
Move or resize them as usual; they come back where you left them.
[*]To remember another window, add its name in the settings window (Remembered Windows).
[*]Most features can be turned off or customized in the settings window (the gear in the title bar of a remembered window). They are stored in:
Sea Power/Sea Power_Data/StreamingAssets/user/AlternativeGameInterface/AlternativeGameInterface.cfg
[/list]