# Brutus Tag System (BTS)

A VRChat world prefab that lets players pick tags (pronouns, interests, ice-breakers, anything you design) from a menu and shows them above their heads to everyone in the instance. Each player's picks and tag height are saved with VRChat persistence, so they come back on the next visit.

Credit is appreciated but not required (MIT licence). Thanks to [PlayerBush001](https://www.youtube.com/@PlayerBush001) for the tutorial and troubleshooting help behind the first version.

**[Demo world](https://vrchat.com/home/launch?worldId=wrld_341620ab-e985-4176-b842-599cdfb20ed1)**

## Requirements

- Unity 2022.3 (the VRChat version)
- VRChat Worlds SDK 3.10.5 or later (includes UdonSharp). BTS uses PlayerObject persistence, which arrived in SDK 3.7.4. 3.0.0 was tested on SDK 3.10.5 and 3.10.6; 3.1.0 on 3.10.6.
- TXL - CommonTXL 2.1.1 or later (`com.texelsaur.common`) and TXL - AccessTXL 1.3.0 or later (`com.texelsaur.access`), by Texelsaur. Required from 3.1.0, even if you don't use an auto tag: BTS's scripts reference them, so it won't compile without them. They come from Texelsaur's TXL listing ([TXL VPM packages](https://vrctxl.github.io/VPM/), listing URL `https://vrctxl.github.io/VPM/index.json`). With that listing added, the VCC installs them with BTS; with the .unitypackage, install them first.

No other packages are needed. (Versions before 2.0 needed CyanPlayerObjectPool; BTS no longer uses it.)

## Installing

Both ways install the same files to `Packages/com.pupbrutus.brutustagsystem`.

**Creator Companion (VCC / ALCOM).** Open the [listing page](https://pupbrutus.github.io/BrutusTagSystem/) and click **Add to VCC**, or in the VCC go to Settings > Packages > Add Repository and paste `https://pupbrutus.github.io/BrutusTagSystem/index.json`. Also add Texelsaur's TXL listing the same way ([TXL VPM packages](https://vrctxl.github.io/VPM/), or paste `https://vrctxl.github.io/VPM/index.json`), so the VCC can install CommonTXL and AccessTXL with it. Then add *Brutus Tag System* to your project from Manage Project. Updates then show up in the VCC.

**.unitypackage.** Download `com.pupbrutus.brutustagsystem-<version>.unitypackage` from the [releases page](https://github.com/PupBrutus/BrutusTagSystem/releases) and import it (Assets > Import Package > Custom Package) after installing CommonTXL and AccessTXL. To update, import the newer one.

Upgrading from 2.x? Read [Upgrading from 2.x](#upgrading-from-2x) first.

## Setting up your world

1. Drag `Packages/Brutus Tag System/Runtime/Prefabs/BTS` into your scene. Place `BTS/TagUIManager` (the tag menu) where players can reach it.
2. Right-click `BTS` > Prefab > **Unpack** (not *Unpack Completely*). Keep `btsTagDisplay` and `TagUIManager` as prefabs.
3. Build & Test. The menu toggles tags; the slider sets their height. `Demo/TagSetupScene` shows a working setup.

Out of the box BTS has 31 example menu tags (ids 0–30), plus tag 31, `Staff`, for the [auto tag](#auto-tag-for-example-a-staff-tag) (it has no menu button). To use your own, see [Your own tags](#your-own-tags).

**Things not to change**

- **Don't delete and re-add BTS once your world is public.** Saved tags are stored against the scene network ID of `btsTagDisplay` (a PlayerObject). A new object gets a new ID and every player's saved tags are lost. For the same reason, never use *Regenerate Scene IDs* in the Network ID Utility on a live world.
- **Don't rename `btsTagDisplay`.** `btsUiManager` finds each player's copy by that name.
- **Tag ids are positions.** A tag's id is its position in the tag config, and each button's GameObject name is the id it saves. Never reorder or remove entries; only append.

## Your own tags

Tags are drawn as plain meshes that share one atlas texture and one material, not as UI Canvases (see [Performance](#performance)). The baker builds them from a **tag config**: a list of tag images in tag-id order.

1. Make each tag image from `Tag Template/TEMPLATE.psd` or an image in `Example Tags/`. Import it with **Texture Type: Sprite (2D and UI)**. Keep your images anywhere under `Assets/`, never in the package folder, which updates replace.
2. Run **Tools > Brutus Tag System > Bake Tag Meshes** with your scene open. The first time, choose **Create my config**: this copies the example config to `Assets/BrutusTagSystem Tags/TagBakeConfig.asset` and bakes it. Your baked atlas, material and meshes go into `Assets/BrutusTagSystem Tags/Baked/`. To keep them somewhere else, see [Where your tag files live](#where-your-tag-files-live).
3. Select your `TagBakeConfig` and **append** your sprites to *Tag Sprites*. To add several at once, select them in the Project window and drag them onto the *Tag Sprites* name in the Inspector; then check the order they landed in, because each entry's position is its tag id. To start from your own set instead of the examples, replace the entries before any player has saved tags; after launch, only append.
4. For each new tag, duplicate a button under `TagUIManager/UI-Canvas/ViewPort/Content/`, rename it to the tag's id (its position in the config, from 0), and set its Image's *Source Image* to the tag sprite. Check its `btsUiManager`, `enabledIndicator` and `MaxTagsMessage` references.
5. Bake again, then save the scene.

The bake rebuilds `btsTagSourceMesh` (inactive templates, one per tag) next to `btsTagDisplay`, links them and each tag's height to `btsTagDisplay`, and points every button that shows a tag image at its atlas sprite, so the original images stay out of the world build. `Max Tags` on `TagUIManager` (default 5) caps how many tags a player can wear.

### Where your tag files live

There are no folder settings: the location of your `TagBakeConfig` decides where the bake goes.

| What | Where | To change it |
|---|---|---|
| Tag images | Anywhere under `Assets/`. The config lists the sprites themselves, not a folder | Move or rename them freely in the Project window; the config keeps pointing at them |
| `TagBakeConfig` | `Assets/BrutusTagSystem Tags/` after *Create my config* | Move or rename it in the Project window, or create one wherever you like (right-click > Create > Brutus Tag System > Tag Bake Config). Keep exactly one under `Assets/`: the baker finds it by type, wherever it is |
| Baked atlas, material and meshes | A `Baked` folder next to the config | Move the config, then bake again. The bake writes a new `Baked` folder there and links the scene to it; delete the old `Baked` folder once you've saved the scene |

The config and the original images only matter in the editor. A world build includes only what the scene uses: the baked atlas, material and meshes.

## Tag visibility

These settings on `btsTagDisplay` only change what each player sees. They never touch tag data, sync or saved tags.

| Setting | Default | What it does |
|---|---|---|
| `maxTagDistance` | 60 | Tags of players farther away than this (metres) are hidden |
| `nearDistance` / `midDistance` | 15 / 30 | Within `nearDistance` a tag moves every frame, within `midDistance` every 2nd frame, beyond it every 3rd |
| `visibilityCheckInterval` | 0.5 | Seconds between visibility checks for each tag |
| `tagMirror` | empty | Optional. Your own tag only shows (and moves) while this mirror object is on, since you can't see it above your own head. Empty: always shown. Have the mirror's toggle also call `btsUiManager._OnTagMirrorChanged` so it updates at once |
| `zoneTemplate` / `zoneVariableName` | empty / `zoneId` | Optional zone filter, see below. Empty: distance only |

Tag meshes are on the **UI** layer, so mirrors and cameras only show them if their culling or reflect layers include UI.

### Optional zone filter

In a world with separate areas (rooms, floors, an outside), you can hide the tags of players who are in a different area, even when they're within range through a wall.

1. Drag `Runtime/Prefabs/btsZones` into your scene.
2. Move its marker children to the middle of each area and set `btsZoneMap` > *Marker Zone* to each marker's zone id (1–255; several markers can share an id). A player belongs to the zone of the nearest marker within *Max Marker Distance*; farther than that counts as 0, which matches every zone.
3. Drag `btsZones/btsPlayerZone` (a PlayerObject, one copy per player) into `btsTagDisplay` > *Zone Template*.

Each player's copy syncs one byte, and only when their zone changes. You can use your own zone script instead: any PlayerObject UdonBehaviour with a synced `byte` named as in `zoneVariableName`.

Optional: fill `btsZoneMap` > *Zone Names* (element 0 is "unknown", then one name per zone id) and the [staff board](#staff-board) shows where each person is.

## Auto tag (for example a Staff tag)

An auto tag is added on top of the stack, automatically, for the players on a list you choose: staff, event hosts, performers. Nobody picks it from the menu, it is never saved in a player's tags, and it doesn't count toward `Max Tags`. Every client checks the list itself before drawing it, so a saved or modded tag list can't fake it, and someone taken off the list loses it.

1. Add the tag image to your tag config like any other tag (append it) and bake. Don't make a menu button for it. Note its tag id (its position in the config). The example config's last entry, `Example Tags/Staff.png`, is there for this; if you don't want an auto tag, you can delete that last entry before your world launches.
2. Add the list, one of:
   - `Runtime/Scripts/AutoTag/btsAutoTagList` on an empty object, with the display names that get the tag, or
   - `Runtime/Scripts/AutoTag/btsAccessTagSource` on an empty object, with your AccessTXL lists in *Lists*: an `AccessControlRemoteUserList` (a list each client downloads, for example from GitHub Pages) and/or an `AccessControlUserList` (inspector names, a fallback if the download fails). AccessTXL has a prefab of each in `Packages/TXL - AccessTXL/Runtime/Prefabs/User Lists/`: *Remote Whitelist* and *Static Whitelist*. On the remote list, set the URL and leave the format as one name per line; the [staff list template](https://github.com/PupBrutus/BTS-StaffList-Template) publishes a file in that format. It re-requests remote lists that failed to load (AccessTXL doesn't retry by itself) and raises the list version when they arrive. It never accepts an `AccessControlDynamicUserList` (the keypad list) or an `AccessControl`: a leaked keypad code, or being instance owner, must not give anyone a tag that tells other players they're trusted. Keypad grants can still open staff-only areas; that's separate.
3. On `btsTagDisplay`, set *Auto Tag Source* to that object and *Auto Tag Id* to the tag id.
4. Optional: let those players switch their own auto tag off and on. Add a UI Toggle to the tag menu, drag it into `TagUIManager` > *Auto Tag Toggle*, and set its *On Value Changed* to `UdonBehaviour.SendCustomEvent("_OnAutoTagToggleChanged")` on `TagUIManager`. Only players on the list see the toggle. Their choice is saved (VRChat PlayerData key `bts.autoTagHidden`) and every client respects it.

**Your own list.** To use a downloaded list or an access-control system instead of names in the inspector, write a scene script with the same four members as `btsAutoTagList` and use it as the source:

| Member | What it is |
|---|---|
| `public VRCPlayerApi btsCheckPlayer` | Set by BTS before it sends `_BtsCheck` |
| `public bool btsCheckResult` | Your answer: does `btsCheckPlayer` get the auto tag? |
| `public int btsListVersion` | Add 1 whenever your list changes (for example when a download arrives); BTS then asks again |
| `public void _BtsCheck()` | Works out `btsCheckResult` |

The list must be the same on every client (inspector names, or a list each client downloads itself), and it should only contain people you trust: anyone on it gets the tag. Lists match on display names, so update yours when someone renames.

## Staff board

`btsStaffBoard` shows a list of people (your staff, or any team) with their title and picture, which of them are in this instance and, with the zone filter, where. It's a display only, not proof of who is staff: that's the auto tag's job.

The quickest start is the **[BTS Staff List Template](https://github.com/PupBrutus/BTS-StaffList-Template)**: click *Use this template*, edit the staff names, titles and pictures, and GitHub Pages publishes the staff list (for AccessTXL and `btsAccessTagSource`) plus `board.txt` and `atlas.png` for you. To host the files yourself instead:

1. Host two files on a host on VRChat's string and image loading allowlist, for example GitHub Pages (`*.github.io`). Files on other hosts (including `raw.githubusercontent.com`) only load for players who turned on **Allow Untrusted URLs**, and images must not redirect:
   - `board.txt`: first line `BTSBOARD<TAB>1<TAB>8` (the last number is the picture grid size), then one line per person in the order to show them: `display name<TAB>title<TAB>picture cell<TAB>shown name`. *Display name* must match VRChat exactly; *shown name* is optional and is what the board prints (use it to swap symbols your font doesn't have). *Picture cell* is -1 for no picture.
   - `atlas.png`: all pictures in one square grid (8 x 8 above), cell 0 at the top left, then left to right, top to bottom. One image download for everyone.
2. Put `Runtime/Scripts/StaffBoard/btsStaffBoard` on an always-active object and set *Board Url* and *Atlas Url*. It downloads in the background after *Load Delay* (let your AccessTXL lists go first: VRChat loads one text file every 5 seconds), retries failures, and keeps the result for the session.
3. Build each display (a world menu page, a board on a wall) as UI rows (photo RawImage, initial, name, title, status text, dot Image) and add `btsStaffBoardView`. Fill its row arrays, set *Board*, and add the view to the board's *Views*. Give the board *Max Staff* rows' worth at most.
   - *Open While Enabled*: refreshes while its GameObject is active (a menu page).
   - *Open While Player Inside*: refreshes while the local player is in this object's trigger collider (a wall board: put the collider in front of it).
4. Optional: set *Zone Template* (the same `btsPlayerZone` template as `btsTagDisplay`) and *Zone Map*; people present show their zone's name from *Zone Names*.

Every display is drawn once when the data arrives; after that only open displays redraw, every *Refresh Interval* seconds, so idle boards cost nothing.

## Performance

The 3.0 tag display was rebuilt for crowded instances:

- Baked mesh tags with one shared atlas and material instead of a Canvas per player, so tags batch together.
- Tags out of range or in another zone are hidden; distant tags move less often; your own tag only updates while the tag mirror is on.
- No Camera, AudioListener, Canvas or layout components in the per-player object.

Measured in the Unity editor with ClientSim, 80 simulated players wearing 5 random tags each, in the world BTS was developed for (not measured in the VRChat client; one 3.0 run against the average of eight 2.x runs):

| Per frame | 2.x | 3.0 |
|---|---|---|
| Tag draw calls | ~125 | ~3.5 |
| Udon tag cost | 1.46 ms | 1.02 ms |
| Canvas update | 2.79 ms | 0.07 ms |
| Whole player loop | 4.96 ms | 1.00 ms |

Your numbers will differ with your world and tag count.

## Test world (Demo/TagSetupScene)

The demo scene is a generic test location for every feature. Upload it as a private world, or use Build & Test with 2 or more clients. Tag visibility depends on where other players are, so one client can't show it.

| Area | What to check |
|---|---|
| Spawn (blue floor, zone 1) | The tag menu and height slider. Rejoin and your picks and height come back (persistence). The **Tag mirror** toggle: your own tag shows only while the mirror is on |
| Zone 2 (orange room) | One player each side of the doorway: within 15 m of each other, but each player's tag is hidden for the other because they're in different zones. Step through and it shows |
| Staff board (spawn, right wall) | Walk up to it: it refreshes while you stand in front. It reads the template repo's example data (`https://pupbrutus.github.io/BTS-StaffList-Template/`), shows who of them is in the instance and in which zone (*Zone Names*: Spawn, Side room). `*.github.io` is on VRChat's allowlist, so it loads without **Allow Untrusted URLs** |
| Staff tag | `Staff List (auto tag)` gives tag 31 (Staff) to the names on it; in ClientSim that's the local player. Swap the `btsAutoTagList` for a `btsAccessTagSource` to read an AccessTXL list instead |
| Distance lane (behind spawn) | Stand on the dark pad; another player walks down the lane. Gates at 15, 30 and 60 m match `nearDistance`, `midDistance` and `maxTagDistance`: past 15 m their tag moves every 2nd frame, past 30 m every 3rd, past 60 m it hides |

The **status boards** (spawn, lane, zone 2) show your zone, whether your own tag is visible, and for each other player: distance, zone, and whether their tag is hidden (and why) or how often it moves. `btsDemoStatusBoard` only reads state and is for this scene only; your world doesn't need it.

The zone setup is the `btsZones` prefab with four markers: three for zone 1 (spawn, lane at 30 m and 60 m) and one for zone 2. The mirror toggle is a plain UI Toggle with two events, `GameObject.SetActive` on the mirror and `UdonBehaviour.SendCustomEvent("_OnTagMirrorChanged")` on `TagUIManager`, so you can copy it as is.

## How it works

| Script | On | Role |
|---|---|---|
| `btsTagDisplay` | `btsTagDisplay` (PlayerObject with persistence, Manual sync) | One per player. Syncs and saves that player's tags (`_playerTagString`, a JSON list of tag ids) and tag height (`_playerHeightOffset`). Every client stacks the matching mesh templates above the owner's head in `PostLateUpdate`, with the visibility rules above |
| `btsTagButton` | each tag button | Adds or removes its tag (its GameObject name) in the local player's list, enforces `Max Tags`, shows its enabled indicator |
| `btsUiManager` | `TagUIManager` | Finds the local player's `btsTagDisplay`, holds `Max Tags`, forwards tag mirror changes |
| `btsSlider` | the height slider | Writes the local player's tag height |
| `btsZoneMap`, `btsPlayerZone` | `btsZones` (optional) | The zone filter above |
| `btsAutoTagList` | any scene object (optional) | Auto tag source: the display names that get the auto tag |
| `btsAccessTagSource` | any scene object (optional) | Auto tag source built on AccessTXL remote and static user lists; retries failed downloads |
| `btsStaffBoard` | an always-active object (optional) | Downloads `board.txt` and `atlas.png`, tracks which listed people are in the instance and their zone |
| `btsStaffBoardView` | each board display (optional) | Draws the board's rows; refreshes only while open |

Editor only: `BtsTagMeshBaker` (the bake) and `BtsTagBakeConfig` (the tag config asset type).

## Upgrading from 3.0

Add Texelsaur's TXL listing to the VCC (`https://vrctxl.github.io/VPM/index.json`), then update BTS; the VCC adds CommonTXL and AccessTXL. With the .unitypackage, install CommonTXL and AccessTXL first, then import the new one. Nothing else changes until you set an auto tag: saved tags, sync and your tag config are untouched. Your own `TagBakeConfig` doesn't get the new `Staff` example tag; append it (or your own) if you want an auto tag.

## Upgrading from 2.x

Script, prefab and image GUIDs are unchanged, so your scene's BTS objects reconnect to the new files. Saved tags carry over as long as the scene's `btsTagDisplay` object (and its network ID) stays.

1. Back up your project.
2. Move any tag images you added out of `Assets/BrutusTagSystem` (for example to `Assets/BrutusTagSystem Tags/`).
3. Delete `Assets/BrutusTagSystem`, then install the current version (VCC or .unitypackage; from 3.1.0 add the TXL listing or install CommonTXL and AccessTXL first, see [Installing](#installing)). Don't install first, or Unity will see two copies of every file.
4. Open your scene. In `Assets/BrutusTagSystem Tags/`, create an **empty** config: right-click > Create > Brutus Tag System > Tag Bake Config.
5. Run **Tools > Brutus Tag System > Bake Tag Meshes**. With an empty config, the baker fills it from your scene's current tag templates in tag-id order, then bakes. Check the order, then save the scene. If it reports it can't read a tag (for example because BTS wasn't unpacked, so the old templates came from the prefab), fill the config by hand in tag-id order and bake again.
6. If you use a tag mirror, make sure its reflect layers include **UI**, and optionally set `tagMirror` (see [Tag visibility](#tag-visibility)).

## Troubleshooting

- **`The type or namespace name 'Texel' could not be found`** (or other compile errors after installing or updating): CommonTXL or AccessTXL is missing or too old. Add the TXL listing and install them (see [Installing](#installing)); in the VCC, use Manage Project to resolve missing packages.
- **Auto tag or staff board stays empty:** the download failed or hasn't happened yet. Check the URL is the `*.github.io` one and opens in a browser, and allow for the delay (VRChat loads one text file and one image every 5 seconds for the whole world). Turn on *Debug Logging* on the AccessTXL list or `btsStaffBoard` and read the log.
- **No tags appear:** check the scene has exactly one `btsTagDisplay` and that `btsTagSourceMesh` exists next to it; re-run the bake and save the scene.
- **Wrong tag shows for a button:** the button's name must equal its position in the config.
- **"More than one tag config under Assets":** keep one `TagBakeConfig` under `Assets/`.
- **Your own tag isn't visible:** that's intended unless the tag mirror is on (when `tagMirror` is set).
- Report problems on [GitHub issues](https://github.com/PupBrutus/BrutusTagSystem/issues). The scripts contain commented-out `Debug.Log` lines you can enable while debugging.
