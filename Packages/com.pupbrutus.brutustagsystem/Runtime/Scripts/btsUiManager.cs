using UdonSharp;
using UnityEngine;
using VRC.SDKBase;
using VRC.Udon;
using UnityEngine.UI;
using VRC.SDK3.Persistence;

[UdonBehaviourSyncMode(BehaviourSyncMode.None)]
public class btsUiManager : UdonSharpBehaviour
{
    public UdonBehaviour localPlayerTagDisplay;

    public int maxTags = 5;

    [Tooltip("Optional. A UI Toggle that lets players who get the auto tag (btsTagDisplay > Auto Tag Source) switch it off " +
             "and on. Only those players see it. Set its On Value Changed to UdonBehaviour.SendCustomEvent(\"_OnAutoTagToggleChanged\") on this object.")]
    public Toggle autoTagToggle;

    private bool _localRestored;
    private bool _settingToggle;
    private int _autoTagSourceVersion = -1;

    void Start()
    {
        //Debug.Log("btsUiManager Start: Initializing...");
        findLocalPlayerTagDisplay();
        if (Utilities.IsValid(autoTagToggle))
        {
            autoTagToggle.gameObject.SetActive(false);
            SendCustomEventDelayedSeconds(nameof(_AutoTagToggleTick), 1f);
        }
    }

    public override void OnPlayerRestored(VRCPlayerApi player)
    {
        if (!player.isLocal) return;
        _localRestored = true;
        _RefreshAutoTagToggle();
    }

    // Show the toggle once the source's list (which can be downloaded) accepts the local player
    public void _AutoTagToggleTick()
    {
        SendCustomEventDelayedSeconds(nameof(_AutoTagToggleTick), 1f);
        UdonBehaviour source = _GetAutoTagSource();
        if (!Utilities.IsValid(source)) return;
        int version = (int)source.GetProgramVariable("btsListVersion");
        if (version == _autoTagSourceVersion) return;
        _autoTagSourceVersion = version;
        _RefreshAutoTagToggle();
    }

    public void _RefreshAutoTagToggle()
    {
        if (!Utilities.IsValid(autoTagToggle)) return;
        UdonBehaviour source = _GetAutoTagSource();
        bool eligible = _localRestored && btsTagDisplay._SourceAccepts(source, Networking.LocalPlayer);
        autoTagToggle.gameObject.SetActive(eligible);
        if (!eligible) return;
        bool hidden;
        bool shown = !(PlayerData.TryGetBool(Networking.LocalPlayer, btsTagDisplay.AutoTagHiddenKey, out hidden) && hidden);
        _settingToggle = true;
        autoTagToggle.isOn = shown;
        _settingToggle = false;
    }

    // Called by the auto tag toggle. Saved in PlayerData, which every client reads, so the tag hides for everyone.
    public void _OnAutoTagToggleChanged()
    {
        if (_settingToggle || !_localRestored || !Utilities.IsValid(autoTagToggle)) return;
        PlayerData.SetBool(btsTagDisplay.AutoTagHiddenKey, !autoTagToggle.isOn);
    }

    // The auto tag source is set once, on btsTagDisplay
    private UdonBehaviour _GetAutoTagSource()
    {
        UdonBehaviour display = _GetLocalTagDisplay();
        if (display == null) return null;
        if ((int)display.GetProgramVariable("autoTagId") < 0) return null;
        return (UdonBehaviour)display.GetProgramVariable("autoTagSource");
    }

    // Called by the Tag Mirror toggle: your own tag only shows while the tag mirror is on, so re-check it now
    public void _OnTagMirrorChanged()
    {
        UdonBehaviour display = _GetLocalTagDisplay();
        if (display != null) display.SendCustomEvent("_RecheckVisibility");
    }

    // Player objects can spawn after Start, so callers fetch through here
    public UdonBehaviour _GetLocalTagDisplay()
    {
        if (localPlayerTagDisplay == null) findLocalPlayerTagDisplay();
        return localPlayerTagDisplay;
    }

    private void findLocalPlayerTagDisplay()
    {
        //Debug.Log("findLocalPlayerTagDisplay: Searching for local player tag display...");
        var objects = Networking.GetPlayerObjects(Networking.LocalPlayer);

        if (objects == null || objects.Length == 0)
        {
            Debug.LogError("findLocalPlayerTagDisplay: No objects found for local player.");
            return;
        }

        foreach (var obj in objects)
        {
            //Debug.Log($"findLocalPlayerTagDisplay: Checking object {obj.name}...");
            if (obj.name.StartsWith("btsTagDisplay"))
            {  
                localPlayerTagDisplay = (UdonBehaviour)obj.GetComponent<UdonBehaviour>();
                if (localPlayerTagDisplay != null)
                {
                    //Debug.Log("findLocalPlayerTagDisplay: Successfully found and assigned localPlayerTagDisplay.");
                }
                else
                {
                    Debug.LogError("findLocalPlayerTagDisplay: Found btsTagDisplay but failed to get UdonBehaviour component.");
                }
                break;
            }
        }

        if (localPlayerTagDisplay == null)
        {
            Debug.LogError("findLocalPlayerTagDisplay: Failed to find TagDisplay object for localPlayer.");
        }
    }

}
