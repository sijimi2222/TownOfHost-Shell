using UnityEngine;

namespace TownOfHost.Modules.Island;

// 廊下や墓地など、タスクのない場所の名前を、部屋の名前と同じ所に出す。
// 部屋の名前はゲームが出すので、部屋の中にいる間はこちらを消す。
internal static class IslandPlaceName
{
    private static TMPro.TextMeshPro label;
    private static IslandMap.Place shown;

    internal static void Reset()
    {
        if (label != null) Object.Destroy(label.gameObject);
        label = null; shown = null;
    }

    /// <summary>部屋の名前と同じ書体の文字。
    /// 文字には部屋を調べる部品 (RoomTracker) が付いていて、画面に1つしか置けない。動いている写しを作ると、写しの方が消されて
    /// 名前が出なかったので、動かない所で写しを作り、部品を外してから出す</summary>
    internal static TMPro.TextMeshPro Copy(RoomTracker tracker, Transform parent)
    {
        var holder = new GameObject("TOH-Shell Copy");
        holder.SetActive(false);
        try
        {
            var text = Object.Instantiate(tracker.text, holder.transform);
            var part = text.GetComponent<RoomTracker>();
            if (part != null) Object.DestroyImmediate(part);
            text.transform.SetParent(parent, false);
            text.gameObject.SetActive(true);
            return text;
        }
        finally { Object.Destroy(holder); }
    }

    internal static void Tick(PlayerControl player)
    {
        var tracker = HudManager.InstanceExists ? HudManager.Instance.roomTracker : null;
        if (tracker == null || tracker.text == null) return;
        var place = tracker.LastRoom != null || !tracker.gameObject.activeInHierarchy || MeetingHud.Instance != null || !GameStates.IsInTask
            ? null : IslandMap.PlaceAt(player.GetTruePosition());
        if (label != null && place == shown) return;
        if (label == null)
        {
            if (place == null) return;
            label = Copy(tracker, tracker.text.transform.parent);
            label.name = "TOH-Shell Place Name";
            Logger.Info($"場所の名前の文字を作りました ({place.Japanese})", "Island");
            var at = tracker.text.transform.localPosition;
            label.transform.localPosition = new Vector3(at.x, tracker.TargetY, at.z);
            label.color = Color.white;
        }
        shown = place;
        label.text = place == null ? "" : IslandStage.Name(place.Japanese, place.English);
    }
}
