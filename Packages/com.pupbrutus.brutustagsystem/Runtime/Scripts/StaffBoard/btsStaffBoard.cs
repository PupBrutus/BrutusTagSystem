using UdonSharp;
using UnityEngine;
using VRC.SDK3.Data;
using VRC.SDK3.Image;
using VRC.SDK3.StringLoading;
using VRC.SDKBase;
using VRC.Udon;
using VRC.Udon.Common.Interfaces;

// Staff board data for Brutus Tag System: downloads a staff (or any team) list once per session and feeds every
// display (btsStaffBoardView), for example a page in your world menu and a board on a wall.
// Data is two files on a web host VRChat allows for untrusted URLs (for example GitHub Pages, *.github.io):
//   board.txt  "BTSBOARD<TAB>1<TAB>grid" on the first line, then one line per person, already in display order:
//              "display name<TAB>title<TAB>picture cell<TAB>shown name". Display name must match VRChat exactly (it is
//              used to find the player); shown name is optional and is what the board prints (use it to swap symbols
//              your font lacks). Picture cell is the person's square in atlas.png, -1 for none. "IFRBOARD" is also
//              accepted as the header.
//   atlas.png  every picture in one grid x grid image, cell 0 top left, left to right then top to bottom.
// Display only: this is not proof that someone is staff. Use btsAccessTagSource for the auto tag that is.
// Put it on an always-active object so it downloads in the background at world start, slowly and one request at a
// time: the board text after loadDelay (let your access lists load first), then the picture atlas after atlasDelay.
// Failed downloads retry every retryDelay seconds, up to maxRetries. Every display is drawn once when the data arrives.
// After that, only displays that are open (a menu page is showing, or the local player is standing in a wall board's
// zone) are redrawn, with zones refreshed every refreshInterval; with nothing open, joins and leaves are only noted.
// "In this instance" is all Udon can see: it can't tell whether someone is online elsewhere.
[UdonBehaviourSyncMode(BehaviourSyncMode.None)]
public class btsStaffBoard : UdonSharpBehaviour
{
    [Header("Data (use a host on VRChat's allowlist, such as *.github.io; others need Allow Untrusted URLs)")]
    public VRCUrl boardUrl;
    public VRCUrl atlasUrl;
    [Tooltip("Seconds after world start before downloading the board text. VRChat loads one text file every 5 s, " +
             "and access lists should go first")]
    public float loadDelay = 15f;
    [Tooltip("Seconds after the board text arrives before downloading the picture atlas")]
    public float atlasDelay = 10f;
    [Tooltip("Seconds before retrying a failed download")]
    public float retryDelay = 60f;
    public int maxRetries = 3;
    [Tooltip("Seconds between zone refreshes while any display is open")]
    public float refreshInterval = 2f;

    [Header("Displays")]
    public btsStaffBoardView[] views;
    [Tooltip("Most staff shown (each display needs at least this many rows)")]
    public int maxStaff = 48;

    [Header("Zones (optional: shows where each person is, by btsZoneMap > Zone Names)")]
    [Tooltip("The btsPlayerZone per-player template (the same one btsTagDisplay uses)")]
    public UdonSharpBehaviour zoneTemplate;
    public btsZoneMap zoneMap;

    public bool debugLogging;

    // Serialized so Unity creates the instance (TextureInfo is a class in Udon; an unserialized field stays null)
    [HideInInspector] public TextureInfo textureInfo;

    // Read by the views when they draw
    [System.NonSerialized] public bool loaded;
    [System.NonSerialized] public int count;
    [System.NonSerialized] public int grid = 8;
    [System.NonSerialized] public string[] shownNames = new string[0];
    [System.NonSerialized] public string[] titles = new string[0];
    [System.NonSerialized] public int[] cells = new int[0];
    [System.NonSerialized] public Texture atlas;
    [System.NonSerialized] public int[] order = new int[0];          // display order: staff here first, then the rest
    [System.NonSerialized] public string[] statuses = new string[0]; // per staff index
    [System.NonSerialized] public bool[] present = new bool[0];      // per staff index
    [System.NonSerialized] public string summary = "Loading staff list...";

    private string[] _names = new string[0];
    private DataDictionary _indexByName = new DataDictionary();
    private VRCPlayerApi[] _staffPlayer = new VRCPlayerApi[0];
    private UdonBehaviour[] _zoneRefs = new UdonBehaviour[0];
    private byte[] _zone = new byte[0];

    private bool _loading;
    private int _boardTries;
    private bool _atlasLoading;
    private int _atlasTries;
    private VRCImageDownloader _imageDownloader;

    private bool _tickPending; // a _Tick is scheduled; only one refresh loop runs at a time
    private VRCPlayerApi[] _playerBuffer = new VRCPlayerApi[100];

    // Per view. Only views that have started are ever called: a view on an object that has never been active (the
    // a menu page before it's first opened) isn't running yet, and reading or calling it would fail.
    private bool[] _viewReady = new bool[0];
    private bool[] _viewOpen = new bool[0];

    void Start()
    {
        if (_viewReady.Length != views.Length) { _viewReady = new bool[views.Length]; _viewOpen = new bool[views.Length]; }
        summary = "Loading staff list...";
        SendCustomEventDelayedSeconds(nameof(_RequestBoard), loadDelay);
    }

    int _ViewIndex(btsStaffBoardView view)
    {
        if (_viewReady.Length != views.Length) { _viewReady = new bool[views.Length]; _viewOpen = new bool[views.Length]; }
        for (int i = 0; i < views.Length; i++) if (views[i] == view) return i;
        return -1;
    }

    // ---- Displays ----

    // A view calls this from its Start: it can be drawn from now on
    public void _ViewReady(btsStaffBoardView view)
    {
        int v = _ViewIndex(view);
        if (v < 0) return;
        _viewReady[v] = true;
        if (loaded)
        {
            _Compute();
            view._Draw();
        }
        else
        {
            view._ShowSummary();
        }
    }

    // A view calls this when it opens (its page is shown, or the local player walked into its zone)
    public void _ViewOpened(btsStaffBoardView view)
    {
        int v = _ViewIndex(view);
        if (v < 0) return;
        _viewReady[v] = true;
        _viewOpen[v] = true;
        if (loaded)
        {
            _ScanPlayers();
            _Compute();
            view._Draw();
        }
        else
        {
            view._ShowSummary();
            if (!_loading && _boardTries >= maxRetries)
            {
                // Gave up earlier: one more try because someone is looking
                _boardTries = maxRetries - 1;
                _RequestBoard();
            }
        }
        // One refresh loop at a time; start a new one if the old one stopped
        if (!_tickPending)
        {
            _tickPending = true;
            SendCustomEventDelayedSeconds(nameof(_Tick), refreshInterval);
        }
    }

    public void _ViewClosed(btsStaffBoardView view)
    {
        int v = _ViewIndex(view);
        if (v >= 0) _viewOpen[v] = false;
    }

    public void _Tick()
    {
        _tickPending = false;
        bool anyOpen = false;
        for (int v = 0; v < views.Length; v++)
        {
            if (!_viewOpen[v]) continue;
            if (Utilities.IsValid(views[v]) && views[v]._CheckOpen()) anyOpen = true;
            else _viewOpen[v] = false;
        }
        if (!anyOpen) return; // loop stops; the next view that opens starts it again
        if (loaded) _DrawOpen();
        _tickPending = true;
        SendCustomEventDelayedSeconds(nameof(_Tick), refreshInterval);
    }

    void _DrawOpen()
    {
        bool computed = false;
        for (int v = 0; v < views.Length; v++)
        {
            if (!_viewOpen[v] || !Utilities.IsValid(views[v])) continue;
            if (!computed) { _Compute(); computed = true; }
            views[v]._Draw();
        }
    }

    void _DrawAll()
    {
        _Compute();
        for (int v = 0; v < views.Length; v++)
        {
            if (_viewReady[v] && Utilities.IsValid(views[v])) views[v]._Draw();
        }
    }

    void _SetSummary(string text)
    {
        summary = text;
        for (int v = 0; v < views.Length; v++)
        {
            if (_viewReady[v] && Utilities.IsValid(views[v])) views[v]._ShowSummary();
        }
    }

    // ---- Downloads ----

    public void _RequestBoard()
    {
        if (loaded || _loading || !Utilities.IsValid(boardUrl)) return;
        _loading = true;
        _boardTries++;
        _SetSummary("Loading staff list...");
        VRCStringDownloader.LoadUrl(boardUrl, (IUdonEventReceiver)this);
    }

    public void _RequestAtlas()
    {
        if (Utilities.IsValid(atlas) || _atlasLoading || !Utilities.IsValid(atlasUrl)) return;
        _atlasLoading = true;
        _atlasTries++;
        if (textureInfo == null) textureInfo = new TextureInfo();
        textureInfo.GenerateMipMaps = false; // mips on a downloaded texture stalled frames in the logo loader
        textureInfo.WrapModeU = TextureWrapMode.Clamp;
        textureInfo.WrapModeV = TextureWrapMode.Clamp;
        if (_imageDownloader != null) _imageDownloader.Dispose();
        _imageDownloader = new VRCImageDownloader();
        _imageDownloader.DownloadImage(atlasUrl, null, (IUdonEventReceiver)this, textureInfo);
    }

    public override void OnStringLoadSuccess(IVRCStringDownload result)
    {
        _loading = false;
        if (!_ParseBoard(result.Result))
        {
            if (debugLogging) Debug.Log("[btsStaffBoard] board.txt didn't parse");
            _RetryBoard();
            return;
        }
        loaded = true;
        _ScanPlayers();
        _DrawAll(); // every display gets the list once, open or not
        SendCustomEventDelayedSeconds(nameof(_RequestAtlas), atlasDelay);
    }

    public override void OnStringLoadError(IVRCStringDownload result)
    {
        _loading = false;
        if (loaded) return;
        if (debugLogging) Debug.Log("[btsStaffBoard] board load failed: " + result.ErrorCode + " " + result.Error);
        _RetryBoard();
    }

    void _RetryBoard()
    {
        if (_boardTries < maxRetries)
        {
            SendCustomEventDelayedSeconds(nameof(_RequestBoard), retryDelay);
            _SetSummary("Staff list unavailable, retrying...");
        }
        else
        {
            _SetSummary("Staff list unavailable");
        }
    }

    public override void OnImageLoadSuccess(IVRCImageDownload result)
    {
        _atlasLoading = false;
        atlas = result.Result;
        for (int v = 0; v < views.Length; v++)
        {
            if (_viewReady[v] && Utilities.IsValid(views[v])) views[v]._ApplyPhotos();
        }
    }

    public override void OnImageLoadError(IVRCImageDownload result)
    {
        _atlasLoading = false;
        if (debugLogging) Debug.Log("[btsStaffBoard] picture atlas load failed: " + result.Error);
        // Rows show initials meanwhile
        if (_atlasTries < maxRetries) SendCustomEventDelayedSeconds(nameof(_RequestAtlas), retryDelay);
    }

    // board.txt: "BTSBOARD<TAB>1<TAB>grid", then "name<TAB>title<TAB>cell<TAB>shown name" per line.
    // name is the exact display name (for matching); shown name swaps symbols the board font lacks.
    public bool _ParseBoard(string text)
    {
        if (string.IsNullOrEmpty(text)) return false;
        string[] lines = text.Split('\n');
        if (lines.Length == 0) return false;
        string[] header = lines[0].Trim().Split('\t');
        if (header.Length < 3 || (header[0] != "BTSBOARD" && header[0] != "IFRBOARD")) return false;
        int g;
        if (int.TryParse(header[2], out g) && g > 0) grid = g;

        int max = Mathf.Min(lines.Length - 1, maxStaff);
        _names = new string[max];
        shownNames = new string[max];
        titles = new string[max];
        cells = new int[max];
        _indexByName = new DataDictionary();
        int n = 0;
        for (int i = 1; i < lines.Length && n < max; i++)
        {
            string line = lines[i].TrimEnd('\r');
            if (line.Length == 0) continue;
            string[] parts = line.Split('\t');
            string name = parts[0];
            if (name.Length == 0 || _indexByName.ContainsKey(name)) continue;
            int cell = -1;
            if (parts.Length > 2 && !int.TryParse(parts[2], out cell)) cell = -1;
            _names[n] = name;
            shownNames[n] = parts.Length > 3 && parts[3].Length > 0 ? parts[3] : name;
            titles[n] = parts.Length > 1 ? parts[1] : "";
            cells[n] = cell;
            _indexByName.SetValue(name, n);
            n++;
        }
        count = n;
        _staffPlayer = new VRCPlayerApi[n];
        _zoneRefs = new UdonBehaviour[n];
        _zone = new byte[n];
        order = new int[n];
        statuses = new string[n];
        present = new bool[n];
        return true;
    }

    // ---- Who's here ----

    void _ScanPlayers()
    {
        for (int i = 0; i < count; i++) _staffPlayer[i] = null;
        int playerCount = VRCPlayerApi.GetPlayerCount();
        if (_playerBuffer.Length < playerCount) _playerBuffer = new VRCPlayerApi[playerCount + 16];
        VRCPlayerApi.GetPlayers(_playerBuffer);
        for (int p = 0; p < playerCount; p++) _MarkPlayer(_playerBuffer[p], true);
    }

    void _MarkPlayer(VRCPlayerApi player, bool here)
    {
        if (!Utilities.IsValid(player)) return;
        DataToken token;
        if (!_indexByName.TryGetValue(player.displayName, out token)) return;
        int i = token.Int;
        if (here)
        {
            _staffPlayer[i] = player;
        }
        else if (Utilities.IsValid(_staffPlayer[i]) && _staffPlayer[i].playerId == player.playerId)
        {
            _staffPlayer[i] = null;
        }
        _zoneRefs[i] = null;
        _zone[i] = 0;
    }

    public override void OnPlayerJoined(VRCPlayerApi player)
    {
        if (!loaded) return;
        _MarkPlayer(player, true);
        _DrawOpen();
    }

    public override void OnPlayerLeft(VRCPlayerApi player)
    {
        if (!loaded) return;
        _MarkPlayer(player, false);
        _DrawOpen();
    }

    void _UpdateZones()
    {
        if (!Utilities.IsValid(zoneTemplate)) return;
        for (int i = 0; i < count; i++)
        {
            VRCPlayerApi player = _staffPlayer[i];
            if (!Utilities.IsValid(player)) { _zone[i] = 0; continue; }
            // Per-player objects can appear after join, so look up again until found
            if (!Utilities.IsValid(_zoneRefs[i]))
            {
                Component found = Networking.FindComponentInPlayerObjects(player, zoneTemplate);
                if (Utilities.IsValid(found)) _zoneRefs[i] = (UdonBehaviour)found;
            }
            if (Utilities.IsValid(_zoneRefs[i])) _zone[i] = (byte)_zoneRefs[i].GetProgramVariable("zoneId");
        }
    }

    // Fills order, present, statuses and summary for the views
    void _Compute()
    {
        _UpdateZones();
        int k = 0;
        int here = 0;
        for (int i = 0; i < count; i++)
        {
            bool isHere = Utilities.IsValid(_staffPlayer[i]);
            present[i] = isHere;
            statuses[i] = _StatusFor(i, isHere);
            if (isHere) { order[k++] = i; here++; }
        }
        for (int i = 0; i < count; i++) if (!present[i]) order[k++] = i;
        summary = here == 1 ? "1 staff member in this instance" : here + " staff in this instance";
    }

    // Plain text only, since many TMP fonts lack bullet or middle-dot glyphs (each row's dot Image shows presence)
    string _StatusFor(int i, bool isHere)
    {
        if (!isHere) return "Not in this instance";
        int zone = _zone[i];
        if (zone > 0 && Utilities.IsValid(zoneMap) && zoneMap.zoneNames != null && zone < zoneMap.zoneNames.Length)
            return zoneMap.zoneNames[zone];
        return "In this instance";
    }

    void OnDestroy()
    {
        if (_imageDownloader != null) _imageDownloader.Dispose();
    }
}
