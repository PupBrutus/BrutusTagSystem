using TMPro;
using UdonSharp;
using UnityEngine;
using UnityEngine.UI;
using VRC.SDKBase;

// One staff board display (rows, summary line). The data comes from btsStaffBoard, which draws every display once when
// the list arrives and afterwards redraws only the open ones. A display is open while:
//   openWhileEnabled       its GameObject is active (for example a page in your world menu), or
//   openWhilePlayerInside  the local player is inside this object's trigger collider (for example a board on a wall:
//                          put the collider in front of it, so it only refreshes for people standing there).
[UdonBehaviourSyncMode(BehaviourSyncMode.None)]
public class btsStaffBoardView : UdonSharpBehaviour
{
    public btsStaffBoard board;

    [Header("When this display counts as open")]
    public bool openWhileEnabled = true;
    [Tooltip("Needs a trigger Collider on this GameObject")]
    public bool openWhilePlayerInside;

    [Header("UI (rows are filled top to bottom; extra rows are hidden)")]
    public GameObject[] rows;
    public RawImage[] rowPhotos;
    public TextMeshProUGUI[] rowInitials;
    public TextMeshProUGUI[] rowNames;
    public TextMeshProUGUI[] rowTitles;
    public TextMeshProUGUI[] rowStatus;
    [Tooltip("Small dot per row: green while that staff member is in this instance")]
    public Image[] rowDots;
    public TextMeshProUGUI summaryText;
    public Color hereColor = new Color(0.42f, 0.89f, 0.54f, 1f);
    public Color awayColor = new Color(0.45f, 0.45f, 0.45f, 1f);
    public Color photoBackground = new Color(0.25f, 0.25f, 0.3f, 1f);

    [Header("Optional guidance line, set once for the local player's platform (VR or desktop)")]
    public TextMeshProUGUI guidanceText;
    [TextArea] public string desktopGuidance;
    [TextArea] public string vrGuidance;

    private bool isOpen;

    private Collider _zone;
    private int[] _shownIndex = new int[0];
    private string[] _shownStatus = new string[0];

    void Start()
    {
        _zone = GetComponent<Collider>();
        _EnsureCaches();
        if (Utilities.IsValid(guidanceText))
        {
            VRCPlayerApi local = Networking.LocalPlayer;
            guidanceText.text = Utilities.IsValid(local) && local.IsUserInVR() ? vrGuidance : desktopGuidance;
        }
        if (Utilities.IsValid(board)) board._ViewReady(this);
    }

    void _EnsureCaches()
    {
        if (_shownIndex.Length == rows.Length) return;
        _shownIndex = new int[rows.Length];
        _shownStatus = new string[rows.Length];
        for (int r = 0; r < rows.Length; r++) _shownIndex[r] = -1;
    }

    // ---- Open / close ----

    void OnEnable()
    {
        if (openWhileEnabled) _Open();
    }

    // Always close: a disabled display can't be seen, and a zone display gets no trigger exit once it's off.
    void OnDisable()
    {
        if (isOpen) _Close();
    }

    public override void OnPlayerTriggerEnter(VRCPlayerApi player)
    {
        if (openWhilePlayerInside && Utilities.IsValid(player) && player.isLocal) _Open();
    }

    public override void OnPlayerTriggerExit(VRCPlayerApi player)
    {
        if (openWhilePlayerInside && Utilities.IsValid(player) && player.isLocal) _Close();
    }

    void _Open()
    {
        isOpen = true;
        if (Utilities.IsValid(board)) board._ViewOpened(this);
    }

    void _Close()
    {
        isOpen = false;
        if (Utilities.IsValid(board)) board._ViewClosed(this);
    }

    // Called by the board's refresh loop. Also closes a zone display if the local player left without an exit event
    // (respawn, teleport).
    public bool _CheckOpen()
    {
        if (isOpen && openWhilePlayerInside && !openWhileEnabled)
        {
            VRCPlayerApi local = Networking.LocalPlayer;
            if (!Utilities.IsValid(local) || !Utilities.IsValid(_zone) || !_zone.bounds.Contains(local.GetPosition()))
                isOpen = false;
        }
        return isOpen;
    }

    // ---- Drawing ----

    public void _ShowSummary()
    {
        if (Utilities.IsValid(summaryText) && summaryText.text != board.summary) summaryText.text = board.summary;
    }

    public void _Draw()
    {
        _EnsureCaches();
        int count = board.count;
        int[] order = board.order;
        string[] statuses = board.statuses;
        bool[] present = board.present;
        string[] shownNames = null;
        string[] titles = null;
        for (int r = 0; r < rows.Length; r++)
        {
            if (r >= count)
            {
                if (rows[r].activeSelf) rows[r].SetActive(false);
                _shownIndex[r] = -1;
                continue;
            }
            int i = order[r];
            if (!rows[r].activeSelf) rows[r].SetActive(true);
            if (_shownIndex[r] != i)
            {
                if (shownNames == null) { shownNames = board.shownNames; titles = board.titles; }
                _shownIndex[r] = i;
                _shownStatus[r] = null;
                rowNames[r].text = shownNames[i];
                rowTitles[r].text = titles[i];
                rowInitials[r].text = _Initial(shownNames[i]);
                _ApplyPhoto(r, i);
            }
            string status = statuses[i];
            if (_shownStatus[r] != status)
            {
                _shownStatus[r] = status;
                rowStatus[r].text = status;
                rowDots[r].color = present[i] ? hereColor : awayColor;
            }
        }
        _ShowSummary();
    }

    public void _ApplyPhotos()
    {
        _EnsureCaches();
        for (int r = 0; r < rows.Length; r++)
        {
            if (_shownIndex[r] >= 0) _ApplyPhoto(r, _shownIndex[r]);
        }
    }

    void _ApplyPhoto(int r, int i)
    {
        RawImage photo = rowPhotos[r];
        Texture atlas = board.atlas;
        int grid = board.grid;
        int cell = board.cells[i];
        bool hasPicture = Utilities.IsValid(atlas) && cell >= 0 && cell < grid * grid;
        if (hasPicture)
        {
            float size = 1f / grid;
            int col = cell % grid;
            int row = cell / grid;
            photo.texture = atlas;
            photo.uvRect = new Rect(col * size, 1f - (row + 1) * size, size, size);
            photo.color = Color.white;
        }
        else
        {
            photo.texture = null;
            photo.uvRect = new Rect(0f, 0f, 1f, 1f);
            photo.color = photoBackground;
        }
        rowInitials[r].enabled = !hasPicture;
    }

    string _Initial(string name)
    {
        for (int c = 0; c < name.Length; c++)
        {
            if (char.IsLetterOrDigit(name[c])) return name.Substring(c, 1).ToUpper();
        }
        return "?";
    }
}
