using System.Collections.Generic;
using UnityEngine;

namespace TownOfHost.Modules.Island;

// マップ画面。自分のいる階の絵を出す。右上の矢印を押すと、もう片方の階を見られる。
internal static class IslandMapView
{
    internal const float Scale = 9.3f; // マップ画面の1が、ゲームの何マス分か

    private static MapBehaviour map;
    private static readonly GameObject[] pages = new GameObject[2];
    private static Transform here;
    private static TMPro.TextMeshPro toggle;
    private static SpriteRenderer arrow;
    private static TMPro.TextMeshPro letters; // 文字のひな形 (マップにもともとある部屋の名前)
    private static readonly Vector2 ArrowAt = new(4.02f, 2.05f);
    private static bool under;
    private static readonly List<SpriteRenderer> marks = new(); // タスクの印
    private static readonly List<Vector2> spots = new();
    private static float nextMarks;

    internal static void Reset()
    {
        map = null; here = null; toggle = null; arrow = null; letters = null;
        pages[0] = pages[1] = null;
        marks.Clear();
        nextMarks = 0f;
    }

    /// <summary>マップを開いた時</summary>
    internal static void Open(MapBehaviour opened)
    {
        if (opened == null || PlayerControl.LocalPlayer == null || IslandStage.MapOf(0) == null) return;
        if (map != opened) { map = opened; Build(); }
        Turn(IslandMap.IsUnder(PlayerControl.LocalPlayer.GetTruePosition()));
    }

    private static void Build()
    {
        // このマップの部屋の名前は、確かに画面に見えている文字なので、同じ物を写して使う
        var original = map.transform.Find("RoomNames");
        letters = original == null ? null : original.GetComponentInChildren<TMPro.TextMeshPro>(true);
        if (letters == null) Logger.Warn("マップの文字のひな形がありません。部屋の名前の文字で代わりにします", "Island");

        var keep = new List<Transform>();
        foreach (Component part in new Component[] { map.HerePoint, map.TrackedHerePoint, map.countOverlay, map.infectedOverlay, map.taskOverlay })
            if (part != null) keep.Add(part.transform);
        if (map.fadedBackground != null) keep.Add(map.fadedBackground.transform);

        // 元のスケルドの絵と部屋の名前を隠す。閉じるボタンなどは残す
        for (int i = 0; i < map.transform.childCount; i++)
        {
            var child = map.transform.GetChild(i);
            if (child.GetComponentInChildren<PassiveButton>(true) != null || keep.Exists(k => k == child || k.IsChildOf(child))) continue;
            child.gameObject.SetActive(false);
        }
        float depth = 0f;
        if (map.ColorControl != null)
        {
            depth = map.ColorControl.transform.localPosition.z;
            var old = map.ColorControl.GetComponent<SpriteRenderer>();
            if (old != null) old.enabled = false;
        }

        const float NameDepth = -10f;
        for (int i = 0; i < 2; i++)
        {
            var page = new GameObject(i == 0 ? "Surface" : "Under") { layer = map.gameObject.layer };
            page.transform.SetParent(map.transform, false);
            page.transform.localPosition = new Vector3(0f, 0f, depth);
            var view = IslandMap.MapViews[i];
            var renderer = page.AddComponent<SpriteRenderer>();
            renderer.sprite = IslandStage.MapOf(i);
            renderer.color = new Color(0.82f, 0.88f, 1f, 0.95f);
            page.transform.localScale = Vector3.one / Scale;
            // 名前は、人数の印やタスクの印より手前に出す
            var names = new GameObject("Names") { layer = map.gameObject.layer }.transform;
            names.SetParent(page.transform, false);
            names.localScale = Vector3.one * Scale;
            names.localPosition = new Vector3(0f, 0f, (NameDepth - depth) * Scale);
            foreach (var room in IslandMap.Rooms)
                if (room.Under == (i == 1)) Shadowed(names, IslandStage.RoomName(room.Id), (room.Center - view.center) / Scale, 1.25f);
            foreach (var place in IslandMap.Places)
                if (place.Under == (i == 1) && place.At is Vector2 at) Shadowed(names, IslandStage.Name(place.Japanese, place.English), (at - view.center) / Scale, 1.1f);
            pages[i] = page;
        }

        // 自分の印とタスクの印は、見ている階の真ん中が画面の真ん中に来るようにずらす
        here = map.HerePoint.transform.parent;
        if (here == map.transform)
        {
            here = new GameObject("Here") { layer = map.gameObject.layer }.transform;
            here.SetParent(map.transform, false);
            map.HerePoint.transform.SetParent(here, false);
        }
        var button = new GameObject("Arrow") { layer = map.gameObject.layer };
        button.transform.SetParent(map.transform, false);
        button.transform.localPosition = new Vector3(ArrowAt.x, ArrowAt.y, NameDepth - 1f);
        arrow = button.AddComponent<SpriteRenderer>();
        arrow.sprite = UtilsSprite.LoadSprite("TownOfHost.Resources.ClientMode.Island.MapArrow.png", 300f);
        toggle = Text(map.transform, "", new Vector2(ArrowAt.x - 1.2f, ArrowAt.y), 1.8f, NameDepth - 1f);
        // ゲームの印は1階分しか考えていないので隠し、同じ絵で自分で出す
        if (map.taskOverlay != null) map.taskOverlay.transform.localScale = Vector3.zero;
        ArrangeSabotages();
    }

    // 明るい床の上でも読めるよう、黒い影を後ろに置く
    private static void Shadowed(Transform parent, string value, Vector2 position, float size)
    {
        Text(parent, value, position + new Vector2(0.018f, -0.018f), size, 0.05f).color = Color.black;
        Text(parent, value, position, size, 0f);
    }

    private static TMPro.TextMeshPro Text(Transform parent, string value, Vector2 position, float size, float depth)
    {
        var text = Letters(parent);
        text.gameObject.layer = map.gameObject.layer;
        text.rectTransform.pivot = new Vector2(0.5f, 0.5f);
        text.transform.localPosition = new Vector3(position.x, position.y, depth);
        text.transform.localRotation = Quaternion.identity;
        text.transform.localScale = Vector3.one;
        text.alignment = TMPro.TextAlignmentOptions.Center;
        text.enableAutoSizing = false;
        text.enableWordWrapping = false;
        text.fontSize = size;
        text.color = Color.white;
        text.text = value;
        text.gameObject.SetActive(true);
        return text;
    }

    // 元の文字には、言語に合わせて書き直す部品が付いている。動かない所で写しを作り、部品を外してから出す
    private static TMPro.TextMeshPro Letters(Transform parent)
    {
        if (letters == null) return IslandPlaceName.Copy(HudManager.Instance.roomTracker, parent);
        var holder = new GameObject("TOH-Shell Copy");
        holder.SetActive(false);
        try
        {
            var text = Object.Instantiate(letters, holder.transform);
            var translator = text.GetComponent<TextTranslatorTMP>();
            if (translator != null) Object.DestroyImmediate(translator);
            text.transform.SetParent(parent, false);
            return text;
        }
        finally { Object.Destroy(holder); }
    }

    // サボのボタンは停電・源泉・落盤の3つだけを、下に並べる
    private static void ArrangeSabotages()
    {
        var overlay = map.infectedOverlay;
        if (overlay == null || overlay.rooms == null) return;
        foreach (var room in overlay.rooms)
        {
            if (room == null) continue;
            if (room.door != null) room.door.gameObject.SetActive(false);
            if (room.special == null) continue;
            int slot = room.room switch { SystemTypes.Electrical => 0, SystemTypes.Reactor => 1, SystemTypes.LifeSupp => 2, _ => -1 };
            room.special.gameObject.SetActive(slot >= 0);
            if (slot < 0) continue;
            var spot = new Vector3(-1.8f + slot * 1.8f, -2.6f, 0f);
            float z = room.special.transform.position.z;
            var world = overlay.transform.TransformPoint(spot);
            room.special.transform.position = new Vector3(world.x, world.y, z);
            string key = slot switch { 0 => "IslandSabLights", 1 => "IslandSabTide", _ => "IslandSabCollapse" };
            Text(overlay.transform, Translator.GetString(key), new Vector2(spot.x, spot.y - 0.3f), 1.5f, overlay.transform.InverseTransformPoint(room.special.transform.position).z - 0.1f);
        }
    }

    private static void Turn(bool toUnder)
    {
        under = toUnder;
        for (int i = 0; i < 2; i++) if (pages[i] != null) pages[i].SetActive(i == 1 == under);
        Vector2 shift = -IslandMap.MapViews[under ? 1 : 0].center / Scale;
        if (here != null) here.localPosition = new Vector3(shift.x, shift.y, here.localPosition.z);
        if (arrow != null) arrow.flipX = under;
        PlaceCounts();
        MarkTasks();
    }

    // アドミンの人数の印を、見ている階の部屋の名前の下へ動かす。もう片方の階の分は画面の外へ
    private static void PlaceCounts()
    {
        var overlay = map.countOverlay;
        if (overlay == null || overlay.CountAreas == null) return;
        foreach (var area in overlay.CountAreas)
        {
            if (area == null) continue;
            if (area.myIcons != null && area.myIcons.Count > 0) area.UpdateCount(0); // 動かした所で並べ直させる
            var room = IslandMap.RoomOf(area.RoomType);
            var at = new Vector2(100f, 100f);
            if (room != null && room.Under == under) at = (room.Center - IslandMap.MapViews[under ? 1 : 0].center) / Scale + new Vector2(0f, -0.26f);
            var world = map.transform.TransformPoint(new Vector3(at.x, at.y, 0f));
            area.transform.position = new Vector3(world.x, world.y, area.transform.position.z);
        }
    }

    // バニラと同じで、まだ終わっていない自分のタスクの「次に行く所」に印を出す
    private static void MarkTasks()
    {
        nextMarks = Time.time + 0.3f;
        spots.Clear();
        if (map.taskOverlay != null && map.taskOverlay.gameObject.activeInHierarchy)
            foreach (var task in PlayerControl.LocalPlayer.myTasks)
            {
                if (task == null || task.IsComplete || (task.TryCast<NormalPlayerTask>() == null && !PlayerTask.TaskIsEmergency(task))) continue;
                foreach (var console in ShipStatus.Instance.AllConsoles)
                    if (console != null && console.Image != null && task.ValidConsole(console)) spots.Add(console.transform.position);
            }
        var prefab = map.taskOverlay == null || map.taskOverlay.icons == null || map.taskOverlay.icons.Prefab == null ? null : map.taskOverlay.icons.Prefab.GetComponentInChildren<SpriteRenderer>(true);
        if (prefab == null) spots.Clear();
        int other = 0;
        for (int i = 0; i < spots.Count; i++)
        {
            if (i == marks.Count)
            {
                var obj = new GameObject("Task") { layer = map.gameObject.layer };
                obj.transform.SetParent(map.transform, false);
                marks.Add(obj.AddComponent<SpriteRenderer>());
                marks[i].sprite = prefab.sprite;
                marks[i].transform.localScale = Vector3.one * 0.8f;
            }
            bool here = IslandMap.IsUnder(spots[i]) == under;
            if (!here) other++;
            marks[i].enabled = here;
            Vector2 at = (spots[i] - IslandMap.MapViews[under ? 1 : 0].center) / Scale;
            marks[i].transform.localPosition = new Vector3(at.x, at.y, pages[0].transform.localPosition.z - 0.5f);
        }
        for (int i = spots.Count; i < marks.Count; i++) marks[i].enabled = false;
        if (toggle != null) toggle.text = Translator.GetString(under ? "IslandMapUnder" : "IslandMapSurface") + (other == 0 ? "" : $" <color=#ffe04a>●{other}</color>");
    }

    internal static void Tick()
    {
        if (map == null || toggle == null || !map.IsOpen) return;
        if (Time.time >= nextMarks) MarkTasks();
        if (!Input.GetMouseButtonDown(0)) return;
        var camera = HudManager.Instance.UICamera;
        if (camera == null) return;
        Vector2 touch = camera.ScreenToWorldPoint(Input.mousePosition), label = toggle.transform.position;
        // 矢印と、その左の文字のどちらを押してもよい (指でも押せる広さ)
        float x = touch.x - label.x;
        if (x > -0.9f && x < 1.8f && Mathf.Abs(touch.y - label.y) < 0.5f) Turn(!under);
    }
}
