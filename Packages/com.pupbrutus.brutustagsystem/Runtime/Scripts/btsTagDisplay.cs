using UdonSharp;
using UnityEngine;
using VRC.SDKBase;
using VRC.Udon;
using VRC.SDK3.Data;
using System.Collections.Generic;
using VRC.Udon.Common.Interfaces;
using VRC.SDK3.Persistence;

[UdonBehaviourSyncMode(BehaviourSyncMode.Manual)]
public class btsTagDisplay : UdonSharpBehaviour
{
    [UdonSynced, FieldChangeCallback(nameof(playerTagString))] public string _playerTagString; 
    [UdonSynced, FieldChangeCallback(nameof(playerHeightOffset))] public float _playerHeightOffset = 0.15f;

    public string playerTagString
    {
        get => _playerTagString; 
        set
        {
            if (_playerTagString != value)
            {
                //Debug.Log("playerTagString changed to: " + value);
                _playerTagString = value;
                deserializePlayerData();
            }
        }   
    }

    public float playerHeightOffset
    {
        get => _playerHeightOffset;
        set
        {
            if (_playerHeightOffset != value)
            {
                //Debug.Log("playerHeightOffset changed to: " + value);
                _playerHeightOffset = value;
                // Never push before persistence has restored, or the default overwrites the saved value
                if (restored && Networking.IsOwner(gameObject)) RequestSerialization();
            }
        }
    }

    

    public Vector3 newPosition;

    // Baked mesh tags, by tag id (BtsTagMeshBaker); one shared atlas and material
    public GameObject[] _tagTemplates;
    // Height of each tag in panel units, by tag id, and the gap under the bottom tag (baked with the templates)
    public float[] _tagHeights;
    public float stackBottomPadding = 250f;

    public GameObject LayoutPanel;

    private DataToken _tempToken;
    private DataList _userTagList;

    private GameObject[] _activeTags;

    public bool active = false;

    private VRCPlayerApi localPlayer;

    private VRCPlayerApi ownerPlayer;

    private float localPlayerViewOffset;

    // True once VRChat has restored the owner's persisted data into this object
    [System.NonSerialized] public bool restored = false;

    // Display only: which tags are drawn and how often they move. Never synced, never writes tag data.
    [Header("Visibility")]
    [Tooltip("Optional. A per-player object template (PlayerObject) whose script holds the player's zone as a synced byte. " +
             "Tags of players in another zone are hidden; zone 0 means everywhere. Leave empty to use distance only.")]
    public UdonSharpBehaviour zoneTemplate;
    [Tooltip("Name of the byte variable on the zone script that holds the zone id")]
    public string zoneVariableName = "zoneId";
    public float maxTagDistance = 60f;
    [Tooltip("Within this distance a tag moves every frame")]
    public float nearDistance = 15f;
    [Tooltip("Within this distance every 2nd frame, beyond it every 3rd")]
    public float midDistance = 30f;
    public float visibilityCheckInterval = 0.5f;
    [Tooltip("The tag mirror's mirror object. Your own tag only shows (and only moves) while it is on; you can't see it above your head otherwise.")]
    public GameObject tagMirror;

    // Display only: an extra tag every client adds on top for players a scene list accepts (for example staff).
    // It is never saved in the player's tags, so it never counts toward Max Tags and nobody can pick it.
    [Header("Auto tag")]
    [Tooltip("Optional. The script that decides who gets the auto tag: btsAutoTagList (a list of display names), btsAccessTagSource (AccessTXL lists), or your own " +
             "script with the same variables and event (see the README). Empty: no auto tag.")]
    public UdonBehaviour autoTagSource;
    [Tooltip("Tag id (position in the tag config) to add on top for players the source accepts. It can't be picked from the menu. -1: off")]
    public int autoTagId = -1;

    // PlayerData key: true while the player has switched their own auto tag off (btsUiManager's auto tag toggle)
    public const string AutoTagHiddenKey = "bts.autoTagHidden";

    private bool _autoTag;
    private int _autoTagSourceVersion = -1;

    private bool _hasTags;
    private bool _visible = true;
    private int _tier = 1;
    private int _frameOffset;
    private float _nextVisibilityCheck;
    private UdonBehaviour _ownerZone;
    private UdonBehaviour _localZone;


    void Start()
    {
        gameObject.SetActive(true);
        ownerPlayer = Networking.GetOwner(gameObject);
        localPlayer = Networking.LocalPlayer;

        Vector3 LocalHeadPosition = localPlayer.GetTrackingData(VRCPlayerApi.TrackingDataType.Head).position;
        Vector3 LocalOriginPosition = localPlayer.GetTrackingData(VRCPlayerApi.TrackingDataType.Origin).position;
        Vector3 LocalHeight = LocalHeadPosition - LocalOriginPosition;
        
        localPlayerViewOffset = LocalHeight.y/10;
        //Debug.Log("localPlayerViewOffset: " + localPlayerViewOffset);

        _visible = !Utilities.IsValid(LayoutPanel) || LayoutPanel.activeSelf;
        // Spread tags across frames and check times so they don't all do their work together
        _frameOffset = Random.Range(0, 6);
        _nextVisibilityCheck = Time.time + Random.Range(0f, visibilityCheckInterval);
    }

    public override void OnPlayerRestored(VRCPlayerApi player)
    {
        if (!Utilities.IsValid(player)) return;
        if (player.isLocal && Networking.IsOwner(gameObject))
        {
            restored = true;
            deserializePlayerData();
            return;
        }
        // This tag's owner (someone else) finished joining here. The auto tag was first checked as soon as this object
        // started, which can be before its owner was ready, and the source's list version never changes again on a
        // client that loaded it long ago, so check once more now.
        if (Networking.IsOwner(player, gameObject)) _RecheckAutoTag();
    }

    public override void OnOwnershipTransferred(VRCPlayerApi player)
    {
        _RecheckAutoTag();
    }

    // Re-reads the owner and rebuilds only if the auto tag answer changed
    private void _RecheckAutoTag()
    {
        if (autoTagId < 0) return;
        ownerPlayer = Networking.GetOwner(gameObject);
        if (_ShouldShowAutoTag() != _autoTag) deserializePlayerData();
    }

    // The owner switched their auto tag on or off (PlayerData reaches every client)
    public override void OnPlayerDataUpdated(VRCPlayerApi player, PlayerData.Info[] infos)
    {
        if (autoTagId < 0 || !Utilities.IsValid(player) || player != ownerPlayer) return;
        if (_ShouldShowAutoTag() != _autoTag) deserializePlayerData();
    }

    public void deserializePlayerData() 
    { 
        ownerPlayer = Networking.GetOwner(gameObject);
        // Nothing synced or restored yet; show no tags
        string tagJson = string.IsNullOrEmpty(_playerTagString) ? "[]" : _playerTagString;
        if (VRCJson.TryDeserializeFromJson(tagJson, out _tempToken))
        {
            if (_tempToken.IsNull)
            {
                Debug.LogError("Failed to deserialize playerTagString _tempToken=null, creating new _userTagList");
                active = false;
                ResetTagList();
                return;
            }
            else if (_tempToken.TokenType == TokenType.DataList)
            {
                _userTagList = _tempToken.DataList;
                //Debug.Log("Deserialized playerTagString: " + _playerTagString);
                active = true;
                TagUpdate();
                return;
            }
            else
            {
                Debug.LogError("Failed to deserialize playerTagString - not DataList: " + _playerTagString + ", creating new _userTagList");
                active = false;
                ResetTagList();
                return;
            }
        }
        else
        {
            Debug.LogError("Failed to deserialize playerTagString into JSON: " + _playerTagString + ", creating new _userTagList");
            active = false;
            ResetTagList();
            return;
        }
    }

    private void ResetTagList()
    {
        // Display-only reset: leave _playerTagString alone so a bad read never overwrites saved tags
        _userTagList = new DataList();
        TagUpdate();
    }

    private void TagUpdate()
    {
        //Debug.Log("Running TagUpdate");

        // Destroy current active tags
        if (_activeTags != null)
        {
            foreach (GameObject tag in _activeTags)
            {
                if (tag != null)
                {
                    Destroy(tag);
                }
            }

            _activeTags = null;
        }

        // Reset the _activeTags array. Slot 0 is the auto tag (top of the stack), then the picked tags.
        _autoTag = _ShouldShowAutoTag();
        _activeTags = new GameObject[_userTagList.Count + 1];
        int[] tagIds = new int[_userTagList.Count + 1];
        int builtCount = 0;

        if (_autoTag)
        {
            GameObject autoTagObject = Instantiate(_tagTemplates[autoTagId], LayoutPanel.transform);
            autoTagObject.name = autoTagId.ToString();
            autoTagObject.SetActive(true);
            _activeTags[0] = autoTagObject;
            tagIds[0] = autoTagId;
            builtCount++;
        }

        for (int i = 0; i < _userTagList.Count; i++)
        {
            DataToken tagName = _userTagList[i];
            int intTagName;
            if (int.TryParse(tagName.String, out intTagName) && intTagName >= 0 && intTagName < _tagTemplates.Length)
            {
                // The auto tag only comes from the source, never from saved tags
                if (intTagName == autoTagId) continue;
                GameObject tagObject = _tagTemplates[intTagName];
                GameObject newTagObject = Instantiate(tagObject, LayoutPanel.transform);
                newTagObject.name = tagName.String;
                newTagObject.SetActive(true);
                _activeTags[i + 1] = newTagObject;
                tagIds[i + 1] = intTagName;
                builtCount++;
                //Debug.Log("Instantiated and activated tag: " + tagName.String);
            }
            else
            {
                Debug.LogError("Invalid tag index: " + tagName.String);
                continue;
            }
        }

        // Stack the tags in the order they were picked: first picked on top, last just above the bottom gap.
        // Same placement the layout group gave the UI tags, worked out once here instead of by a Canvas.
        float stackY = stackBottomPadding;
        for (int i = _activeTags.Length - 1; i >= 0; i--)
        {
            if (_activeTags[i] == null) continue;
            float height = _tagHeights[tagIds[i]];
            _activeTags[i].transform.localPosition = new Vector3(0f, stackY + height * 0.5f, 0f);
            stackY += height;
        }

        _hasTags = builtCount > 0;
        // Re-decide visibility on the next frame instead of waiting for the next check
        _nextVisibilityCheck = 0f;

        if (restored && Networking.IsOwner(gameObject)) RequestSerialization();
    }

    public override void PostLateUpdate()
    {
        bool checkNow = Time.time >= _nextVisibilityCheck;
        if (checkNow)
        {
            _nextVisibilityCheck = Time.time + visibilityCheckInterval;
            // Before the early return below: a player with no picked tags can still get the auto tag
            _CheckAutoTagSource();
        }

        // Nothing to draw: no valid tag data, or an empty tag list
        if (!active || !_hasTags)
        {
            if (_visible) _SetVisible(false);
            return;
        }

        if (checkNow)
        {
            bool show = _DecideVisibility();
            if (show != _visible)
            {
                // Place the tag before it appears so it never flashes at an old spot
                if (show) _PositionTag();
                _SetVisible(show);
                return;
            }
        }

        if (!_visible) return;
        if (_tier > 1 && (Time.frameCount + _frameOffset) % _tier != 0) return;
        _PositionTag();
    }

    // Called when the tag mirror is switched, so your own tag shows or hides right away instead of at its next check
    public void _RecheckVisibility()
    {
        _nextVisibilityCheck = 0f;
    }

    // The source's list can arrive or change after this tag was built (a downloaded list takes a few seconds), so
    // rebuild when its version changes and the answer for this player changed. One variable read per check.
    private void _CheckAutoTagSource()
    {
        if (autoTagId < 0 || !Utilities.IsValid(autoTagSource)) return;
        int version = (int)autoTagSource.GetProgramVariable("btsListVersion");
        if (version == _autoTagSourceVersion) return;
        _autoTagSourceVersion = version;
        if (_ShouldShowAutoTag() != _autoTag) deserializePlayerData();
    }

    // The owner is on the source's list and hasn't switched their auto tag off
    private bool _ShouldShowAutoTag()
    {
        if (autoTagId < 0 || autoTagId >= _tagTemplates.Length || !Utilities.IsValid(autoTagSource)) return false;
        if (!Utilities.IsValid(ownerPlayer)) return false;
        bool hidden;
        if (PlayerData.TryGetBool(ownerPlayer, AutoTagHiddenKey, out hidden) && hidden) return false;
        return _SourceAccepts(autoTagSource, ownerPlayer);
    }

    // The auto tag source contract: set btsCheckPlayer, send _BtsCheck, read btsCheckResult
    public static bool _SourceAccepts(UdonBehaviour source, VRCPlayerApi player)
    {
        if (!Utilities.IsValid(source) || !Utilities.IsValid(player)) return false;
        source.SetProgramVariable("btsCheckPlayer", player);
        source.SendCustomEvent("_BtsCheck");
        return (bool)source.GetProgramVariable("btsCheckResult");
    }

    // Same zone, within range, and the update tier for this tag. Your own tag shows only while the tag mirror is on.
    private bool _DecideVisibility()
    {
        if (!Utilities.IsValid(ownerPlayer)) return false;
        if (ownerPlayer == localPlayer)
        {
            _tier = 1;
            return !Utilities.IsValid(tagMirror) || tagMirror.activeInHierarchy;
        }
        if (!_IsSameZone()) return false;

        float distanceSq = (ownerPlayer.GetPosition() - localPlayer.GetPosition()).sqrMagnitude;
        if (distanceSq > maxTagDistance * maxTagDistance) return false;

        if (distanceSq <= nearDistance * nearDistance) _tier = 1;
        else if (distanceSq <= midDistance * midDistance) _tier = 2;
        else _tier = 3;
        return true;
    }

    // Fails open: if either zone is unknown or not found yet, treat it as the same zone and let distance decide
    private bool _IsSameZone()
    {
        if (!Utilities.IsValid(zoneTemplate)) return true;
        // Per-player objects can appear after Start and vanish without warning, so look up again until found
        if (!Utilities.IsValid(_ownerZone)) _ownerZone = _FindZone(ownerPlayer);
        if (!Utilities.IsValid(_localZone)) _localZone = _FindZone(localPlayer);
        if (!Utilities.IsValid(_ownerZone) || !Utilities.IsValid(_localZone)) return true;

        byte ownerZoneId = (byte)_ownerZone.GetProgramVariable(zoneVariableName);
        byte localZoneId = (byte)_localZone.GetProgramVariable(zoneVariableName);
        return ownerZoneId == 0 || localZoneId == 0 || ownerZoneId == localZoneId;
    }

    private UdonBehaviour _FindZone(VRCPlayerApi player)
    {
        Component found = Networking.FindComponentInPlayerObjects(player, zoneTemplate);
        if (!Utilities.IsValid(found)) return null;
        return (UdonBehaviour)found;
    }

    // Hides only the tag panel (the spawned tags' parent): this object and script stay active so tag updates keep arriving
    private void _SetVisible(bool visible)
    {
        _visible = visible;
        if (Utilities.IsValid(LayoutPanel)) LayoutPanel.SetActive(visible);
    }

    // The original per-frame positioning, unchanged (inner block kept so the lines stay as they were)
    private void _PositionTag()
    {
        {
            Vector3 targetHeadPosition;
            Vector3 targetOriginPosition;

            // Use the same reference point for both local and remote players
            targetHeadPosition = ownerPlayer.GetTrackingData(VRCPlayerApi.TrackingDataType.Head).position;
            //Debug.Log(ownerPlayer.displayName + " targetHeadPosition: " + targetHeadPosition);
            targetOriginPosition = ownerPlayer.GetTrackingData(VRCPlayerApi.TrackingDataType.Origin).position;
            //Debug.Log(ownerPlayer.displayName + " targetOriginPosition: " + targetOriginPosition);

            Vector3 targetHeight = targetHeadPosition - targetOriginPosition;

            float offset = targetHeight.y * _playerHeightOffset;

            if (ownerPlayer != localPlayer)
            {
                //Debug.Log("ownerPlayer != localPlayer");
                offset = offset+localPlayerViewOffset;
            }

            newPosition = targetHeadPosition + new Vector3(0, offset, 0);
            //Debug.Log("newPosition: " + newPosition);
            transform.position = newPosition;

            if (ownerPlayer != localPlayer)
            {
                Vector3 lookAtPosition = localPlayer.GetTrackingData(VRCPlayerApi.TrackingDataType.Head).position;
                transform.LookAt(lookAtPosition);
            }
            else if (Utilities.IsValid(tagMirror))
            {
                // Your own tag only shows while the tag mirror is on: face it into the room, parallel to the mirror,
                // so the mirror sees it face-on (and, the tag being double-sided, it reads the right way round there)
                transform.rotation = Quaternion.LookRotation(-tagMirror.transform.forward, Vector3.up);
            }

        }
    }
}
