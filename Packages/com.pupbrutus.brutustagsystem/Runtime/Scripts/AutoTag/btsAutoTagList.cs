using UdonSharp;
using UnityEngine;
using VRC.SDKBase;

// An auto tag source: players whose display name is on this list get btsTagDisplay's auto tag (for example "Staff").
// Put it on any scene object and drag it into btsTagDisplay > Auto Tag Source.
//
// To use another list instead (a downloaded list, an access-control system), write a script with the same contract:
//   public VRCPlayerApi btsCheckPlayer;  set by BTS before it sends _BtsCheck
//   public bool btsCheckResult;           your answer: does btsCheckPlayer get the auto tag?
//   public int btsListVersion;            add 1 whenever the list changes, so BTS asks again
//   public void _BtsCheck()               work out btsCheckResult for btsCheckPlayer
// Every client asks its own copy of the list, so the list must be the same on every client.
[UdonBehaviourSyncMode(BehaviourSyncMode.None)]
public class btsAutoTagList : UdonSharpBehaviour
{
    [Tooltip("Display names that get the auto tag, exactly as VRChat shows them")]
    public string[] displayNames = new string[0];

    [System.NonSerialized] public VRCPlayerApi btsCheckPlayer;
    [System.NonSerialized] public bool btsCheckResult;
    [System.NonSerialized] public int btsListVersion = 1;

    public void _BtsCheck()
    {
        btsCheckResult = false;
        if (!Utilities.IsValid(btsCheckPlayer) || displayNames == null) return;
        string playerName = btsCheckPlayer.displayName;
        for (int i = 0; i < displayNames.Length; i++)
        {
            if (displayNames[i] == playerName)
            {
                btsCheckResult = true;
                return;
            }
        }
    }

    // For changing the list at runtime from another script: replace it, then BTS asks again
    public void _SetDisplayNames(string[] names)
    {
        displayNames = names == null ? new string[0] : names;
        btsListVersion++;
    }
}
