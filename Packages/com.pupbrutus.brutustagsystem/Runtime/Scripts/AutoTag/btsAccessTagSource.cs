using Texel;
using UdonSharp;
using UnityEngine;
using VRC.SDKBase;
using VRC.Udon;

// An auto tag source backed by AccessTXL user lists: a player gets btsTagDisplay's auto tag (for example "Staff") when
// their display name is on any of the lists here. Use it with AccessControlRemoteUserList (a list downloaded from a
// URL, such as a GitHub Pages file) and/or AccessControlUserList (names typed in the inspector, a fallback).
// Put it on any scene object and drag it into btsTagDisplay > Auto Tag Source.
//
// Never AccessControlDynamicUserList (the keypad / runtime-granted list) and never an AccessControl itself: a leaked
// keypad code must not let someone wear a tag that tells other players they are trusted, and an AccessControl also
// lets the instance owner in. At runtime only lists whose exact type is AccessControlRemoteUserList or
// AccessControlUserList are used (AccessControlDynamicUserList is a subclass of AccessControlUserList, so this checks the
// exact type); anything else is ignored with a warning. OnValidate also removes a dynamic list if one is dragged in.
//
// Every client checks its own downloaded copy, so a saved or modded tag list can't fake it, and someone removed from
// the remote list loses the tag the next time the list loads.
// AccessTXL never retries a failed download, and its periodic refresh only reloads on the list's network owner, so a
// client whose download failed would show no auto tags for the whole session. This source re-requests any remote list
// that is still empty, a few times, then stops.
// Contract with btsTagDisplay / btsUiManager: btsCheckPlayer, btsCheckResult, btsListVersion, _BtsCheck.
[UdonBehaviourSyncMode(BehaviourSyncMode.None)]
public class btsAccessTagSource : UdonSharpBehaviour
{
    [Tooltip("Vetted lists only (AccessControlRemoteUserList, AccessControlUserList). Never the keypad (dynamic) list.")]
    public AccessControlUserSource[] lists = new AccessControlUserSource[0];

    [Header("Retry empty remote lists")]
    [Tooltip("Seconds after start before the first check for remote lists that failed to load")]
    public float retryFirstDelay = 20f;
    [Tooltip("Seconds between later checks")]
    public float retryInterval = 30f;
    [Tooltip("Checks before giving up")]
    public int retryMaxAttempts = 6;

    [System.NonSerialized] public VRCPlayerApi btsCheckPlayer;
    [System.NonSerialized] public bool btsCheckResult;
    [System.NonSerialized] public int btsListVersion = 1;

    private int _retryAttempts;
    // Lists that passed the exact-type check in Start; _BtsCheck and the retry only use these
    private AccessControlUserSource[] _trusted = new AccessControlUserSource[0];

    void Start()
    {
        long remoteType = GetUdonTypeID<AccessControlRemoteUserList>();
        long staticType = GetUdonTypeID<AccessControlUserList>();
        int count = 0;
        AccessControlUserSource[] trusted = new AccessControlUserSource[lists.Length];
        foreach (AccessControlUserSource list in lists)
        {
            if (!Utilities.IsValid(list)) continue;
            long type = list.GetUdonTypeID();
            if (type != remoteType && type != staticType)
            {
                Debug.LogWarning("[btsAccessTagSource] " + list.name + " is not an AccessControlRemoteUserList or " +
                                 "AccessControlUserList; it can't grant the auto tag and is ignored.");
                continue;
            }
            trusted[count++] = list;
            // A remote list raises this when its download arrives (a few seconds after joining) or refreshes
            list._Register(AccessControlUserSource.EVENT_REVALIDATE, this, nameof(_OnListChanged));
        }
        _trusted = new AccessControlUserSource[count];
        System.Array.Copy(trusted, _trusted, count);
        btsListVersion++;
        if (retryMaxAttempts > 0) SendCustomEventDelayedSeconds(nameof(_RetryEmptyRemoteLists), retryFirstDelay);
    }

    public void _OnListChanged()
    {
        btsListVersion++;
    }

    // Asks every remote list that has a URL but no names yet to download again; stops once all have loaded
    public void _RetryEmptyRemoteLists()
    {
        bool anyEmpty = false;
        foreach (AccessControlUserSource list in _trusted)
        {
            if (!Utilities.IsValid(list)) continue;
            UdonBehaviour listBehaviour = (UdonBehaviour)(Component)list;
            // Only remote lists have a URL; inspector lists are skipped
            VRCUrl url = (VRCUrl)listBehaviour.GetProgramVariable("remoteStringUrl");
            if (url == null || string.IsNullOrEmpty(url.Get())) continue;
            string[] names = (string[])listBehaviour.GetProgramVariable("userList");
            if (names != null && names.Length > 0) continue;
            anyEmpty = true;
            listBehaviour.SendCustomEvent("_LocalRefresh");
        }

        _retryAttempts++;
        if (anyEmpty && _retryAttempts < retryMaxAttempts)
            SendCustomEventDelayedSeconds(nameof(_RetryEmptyRemoteLists), retryInterval);
    }

    public void _BtsCheck()
    {
        btsCheckResult = false;
        if (!Utilities.IsValid(btsCheckPlayer)) return;
        foreach (AccessControlUserSource list in _trusted)
        {
            if (Utilities.IsValid(list) && list._ContainsPlayer(btsCheckPlayer))
            {
                btsCheckResult = true;
                return;
            }
        }
    }

#if !COMPILER_UDONSHARP && UNITY_EDITOR
    // Keeps the keypad list out even if someone drags it in
    void OnValidate()
    {
        if (lists == null) return;
        for (int i = 0; i < lists.Length; i++)
        {
            if (lists[i] is AccessControlDynamicUserList)
            {
                Debug.LogWarning("[btsAccessTagSource] A keypad (dynamic) list can't grant an auto tag; removed " +
                                 lists[i].name + ".", this);
                lists[i] = null;
            }
        }
    }
#endif
}
