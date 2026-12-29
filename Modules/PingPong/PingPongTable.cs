using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Events;

namespace TownOfHost.Modules.PingPong;

// ロビーに置く卓球台 (2026-12-28 ユーザー指示)。MOD を入れている人の画面だけに出る飾りで、当たり判定は無い。
// 全部 LobbyBehaviour の子にしてあるので、試合が始まってロビーが無くなると一緒に消える。
internal static class PingPongTable
{
    internal const string ImagePath = "TownOfHost.Resources.PingPong.";
    /// <summary>絵の点が、画面の1マスにいくつ入るか</summary>
    internal const float Density = 150f;
    private const float LobbyScale = 0.55f, UseDistance = 1.7f;

    private static readonly SpriteRenderer[] bats = new SpriteRenderer[2];
    private static GameObject root, button;
    private static SpriteRenderer ball, shadow, buttonImage;
    private static TMPro.TextMeshPro score;
    private static Vector2 place;
    private static float scale = 1f, startedAt;
    private static int bounced = -1, struck = -1;
    private static bool failed;

    internal static Sprite Image(string name) => UtilsSprite.LoadSprite($"{ImagePath}{name}.png", Density);

    internal static bool Near(Vector2 at, float distance) => root != null && Vector2.Distance(at, place) <= distance;

    internal static void Reset()
    {
        PingPongGame.Reset();
        PingPongRoom.Reset();
        if (root != null) UnityEngine.Object.Destroy(root);
        if (button != null) UnityEngine.Object.Destroy(button);
        root = button = null;
        ball = shadow = buttonImage = null;
        score = null;
        bounced = struck = -1;
        startedAt = Time.time;
        failed = false;
    }

    private static void Tick(LobbyBehaviour lobby)
    {
        if (failed || Time.time - startedAt < 0.6f || PlayerControl.LocalPlayer == null || HudManager.Instance == null) return;
        try
        {
            if (root == null) Build(lobby);
            PingPongRoom.Tick();
            ShowTable();
            ShowButton();
            PingPongGame.Tick(Time.deltaTime);
        }
        catch (Exception e) // ロビーの処理は止めない
        {
            failed = true;
            Logger.Exception(e, "PingPong");
            if (button != null) button.SetActive(false);
            PingPongGame.Reset();
        }
    }

    // ---- 台 ----

    private static void Build(LobbyBehaviour lobby)
    {
        FindPlace(lobby);
        root = new GameObject("TOH-Shell PingPong") { layer = LayerMask.NameToLayer("Ship") };
        root.transform.SetParent(lobby.transform, false);
        // 人と同じ決まり (下にいるほど手前) で重なるように、台の足元の高さで前後を決める
        root.transform.position = new Vector3(place.x, place.y, (place.y - 0.42f * scale) / 1000f);
        root.transform.localScale = Vector3.one * (LobbyScale * scale);
        var table = NewSprite(root.transform, "Table", "Lobby");
        table.transform.localPosition = new Vector3(0f, -5f / Density, 0f);
        shadow = NewSprite(root.transform, "Shadow", "Dot");
        shadow.color = new Color(0.02f, 0.07f, 0.17f, 0.45f);
        shadow.transform.localScale = new Vector3(0.36f, 0.17f, 1f);
        ball = NewSprite(root.transform, "Ball", "Ball");
        ball.transform.localScale = Vector3.one * 0.42f;
        for (int side = 0; side < 2; side++)
        {
            bats[side] = NewSprite(root.transform, "Bat" + side, side == 0 ? "BatRed" : "BatBlue");
            bats[side].transform.localScale = Vector3.one * 0.27f;
        }
        score = NewText(root.transform, 4f);
        if (score != null) score.transform.localPosition = new Vector3(0f, 1.25f, -0.0002f);
        Logger.Info($"卓球台を置きました ({place.x:F1}, {place.y:F1}) 倍率{scale:F2}", "PingPong");
    }

    private static void FindPlace(LobbyBehaviour lobby)
    {
        const int half = 20;
        Vector2 middle = Vector2.zero;
        var spawns = new List<Vector2>();
        foreach (var spawn in lobby.SpawnPositions) { spawns.Add(spawn); middle += spawn; }
        middle = spawns.Count == 0 ? PlayerControl.LocalPlayer.GetTruePosition() : middle / spawns.Count;
        var free = new bool[half * 2 + 1, half * 2 + 1];
        int mask = Constants.ShipAndObjectsMask;
        for (int x = 0; x <= half * 2; x++)
            for (int y = 0; y <= half * 2; y++)
                free[x, y] = !Blocked(middle + new Vector2(x - half, y - half) * PingPongPlace.Cell, mask);
        var starts = new List<(int, int)>();
        foreach (var spawn in spawns)
        {
            var cell = (spawn - middle) / PingPongPlace.Cell;
            starts.Add((Mathf.RoundToInt(cell.x) + half, Mathf.RoundToInt(cell.y) + half));
        }
        if (starts.Count == 0) starts.Add((half, half));
        bool found = PingPongPlace.Find(free, starts, out float atX, out float atY, out scale);
        place = found ? middle + new Vector2(atX - half, atY - half) * PingPongPlace.Cell : middle;
        if (!found) { scale = 0.7f; Logger.Warn("台を置ける広い所が見つからないので、真ん中に置きます", "PingPong"); }
    }

    private static bool Blocked(Vector2 at, int mask)
    {
        foreach (var collider in Physics2D.OverlapCircleAll(at, 0.17f, mask))
        {
            if (collider == null || !collider.isActiveAndEnabled) continue;
            if (!collider.isTrigger) return true;
            var size = collider.bounds.size; // 着せかえの机などの「使う」物。部屋全体の範囲は数えない
            if (size.x < 2f && size.y < 2f) return true;
        }
        return false;
    }

    private static void ShowTable()
    {
        double now = PingPongRoom.Now;
        var table = PingPongRoom.Table;
        var state = table.State;
        bool shown = table.TryBall(now, true, out var at);
        int serving = table.Serving(now);
        if (!shown && serving >= 0) { shown = true; at = PingPongRules.Ball(new Shot(serving, 0, 0f, 0f, 1f), 0f); }
        ball.enabled = shown;
        shadow.enabled = shown && at.Z >= 0f && at.Z <= PingPongRules.Length && at.Y >= 0f;
        if (shown)
        {
            var (x, y) = PingPongRules.OnLobbyTable(at);
            ball.transform.localPosition = new Vector3(x / Density, y / Density, -0.0004f);
            (x, y) = PingPongRules.OnLobbyTable((at.X, 0f, at.Z));
            shadow.transform.localPosition = new Vector3(x / Density, y / Density, -0.0002f);
        }
        for (int side = 0; side < 2; side++)
        {
            bats[side].enabled = state.Seat(side) != PingPongRules.Nobody;
            if (!bats[side].enabled) continue;
            float aim = !shown || table.Receiving < 0 ? 0f : table.Receiving == side ? table.Shot.To : table.Shot.From;
            var (x, y) = PingPongRules.OnLobbyTable((aim, 0.2f, side == 0 ? -0.22f : PingPongRules.Length + 0.22f));
            var target = new Vector3(x / Density, y / Density, -0.0003f);
            var transform = bats[side].transform;
            transform.localPosition = Vector3.Lerp(transform.localPosition, target, Mathf.Clamp01(Time.deltaTime * 9f));
            transform.localRotation = Quaternion.Euler(0f, 0f, side == 0 ? -30f : 30f);
        }
        if (score != null)
        {
            string text = !state.Full ? "" : $"<color=#ff6a62>{state.Score0}</color> - <color=#7da0ff>{state.Score1}</color>";
            if (score.text != text) score.text = text;
        }
        // 近くで見ている人にも、小さく音を出す
        if (!PingPongGame.Open && Near(PlayerControl.LocalPlayer.GetTruePosition(), 3.5f)) Sounds(table, now, 0.25f, ref struck, ref bounced);
    }

    /// <summary>打った音と弾んだ音。同じ球で2回は鳴らさない</summary>
    internal static void Sounds(Replica table, double now, float volume, ref int struck, ref int bounced)
    {
        if (table.Receiving < 0) return;
        var shot = table.Shot;
        if (struck != shot.Number) { struck = shot.Number; Knock(volume, 1.9f); }
        else if (bounced != shot.Number && table.Elapsed(now) >= PingPongRules.BounceTime(shot)) { bounced = shot.Number; Knock(volume * 0.7f, 2.4f); }
    }

    internal static void Knock(float volume, float pitch)
    {
        if (!global::Constants.ShouldPlaySfx() || HudManager.Instance.TaskUpdateSound == null) return;
        SoundManager.Instance.PlaySoundImmediate(HudManager.Instance.TaskUpdateSound, false, volume, pitch, SoundManager.Instance.SfxChannel);
    }

    // ---- 「使う」 ----

    private static void ShowButton()
    {
        var me = PlayerControl.LocalPlayer;
        var use = HudManager.Instance.UseButton;
        var pet = HudManager.Instance.PetButton;
        // ペットを付けていると、近くに使う物が無い間は「使う」が消えて「なでる」に替わる。その間の currentTarget は最後に近づいた物のままなので見ない
        bool petting = use != null && !use.gameObject.activeSelf && pet != null && pet.gameObject.activeSelf;
        // ゲームの「使う」物の前にいる時は、そちらに譲る
        bool shown = !PingPongGame.Open && me.CanMove && use != null && (petting || use.currentTarget == null) && Near(me.GetTruePosition(), UseDistance);
        if (button == null)
        {
            if (!shown) return;
            BuildButton(use);
        }
        if (button.activeSelf != shown) button.SetActive(shown);
        if (!shown) return;
        button.transform.position = (petting ? pet.transform : use.transform).position + new Vector3(0f, 1.05f * button.transform.lossyScale.y, -1f);
        float glow = 0.9f + 0.1f * Mathf.Sin(Time.time * 5f);
        buttonImage.color = new Color(glow, glow, glow, 1f);
        if (KeyPressed) Use();
    }

    private static bool KeyPressed => Input.GetKeyDown(KeyCode.Space) || Input.GetKeyDown(KeyCode.E);

    private static void BuildButton(UseButton use)
    {
        button = new GameObject("TOH-Shell PingPong Use") { layer = use.gameObject.layer };
        button.transform.SetParent(HudManager.Instance.transform, false); // ボタンの並びの中に入れると、ほかのボタンがずれる
        buttonImage = NewSprite(button.transform, "Image", "Button");
        buttonImage.transform.localScale = Vector3.one * 0.56f;
        var label = NewText(button.transform, 2.2f);
        if (label != null)
        {
            label.transform.localPosition = new Vector3(0f, -0.27f, -0.1f);
            label.color = new Color(0.08f, 0.09f, 0.11f);
            label.text = Translator.GetString("PingPongUse");
        }
        var collider = button.AddComponent<BoxCollider2D>();
        collider.size = new Vector2(0.86f, 0.86f);
        var passive = button.AddComponent<PassiveButton>();
        passive.Colliders = new Collider2D[] { collider };
        passive.OnClick = new();
        passive.OnClick.AddListener((UnityAction)(() => Use()));
        passive.OnMouseOut = new();
        passive.OnMouseOver = new();
    }

    private static void Use()
    {
        var me = PlayerControl.LocalPlayer;
        if (failed || PingPongGame.Open || !me.CanMove || !Near(me.GetTruePosition(), UseDistance)) return;
        PingPongGame.Begin(me.GetTruePosition().x < place.x ? 0 : 1);
    }

    // ---- 部品 ----

    internal static SpriteRenderer NewSprite(Transform parent, string name, string image)
    {
        var obj = new GameObject(name) { layer = parent.gameObject.layer };
        obj.transform.SetParent(parent, false);
        var renderer = obj.AddComponent<SpriteRenderer>();
        renderer.sprite = Image(image);
        return renderer;
    }

    /// <summary>ゲームの文字 (日本語の出る字体) を借りる</summary>
    internal static TMPro.TextMeshPro NewText(Transform parent, float size)
    {
        var tracker = HudManager.Instance.roomTracker;
        if (tracker == null || tracker.text == null) return null;
        var holder = new GameObject("TOH-Shell Copy");
        holder.SetActive(false);
        try
        {
            var text = UnityEngine.Object.Instantiate(tracker.text, holder.transform);
            var part = text.GetComponent<RoomTracker>();
            if (part != null) UnityEngine.Object.DestroyImmediate(part);
            text.name = "Text";
            text.gameObject.layer = parent.gameObject.layer;
            text.transform.SetParent(parent, false);
            text.transform.localScale = Vector3.one;
            text.gameObject.SetActive(true);
            text.alignment = TMPro.TextAlignmentOptions.Center;
            text.enableWordWrapping = false;
            text.enableAutoSizing = false;
            text.fontSize = text.fontSizeMax = size;
            text.color = Color.white;
            text.text = "";
            return text;
        }
        finally { UnityEngine.Object.Destroy(holder); }
    }

    // 卓球を始めるキーで、一緒にペットをなでない。「なでる」ボタンを直接押した時はそのまま
    [HarmonyPatch(typeof(PetButton), nameof(PetButton.DoClick))]
    private static class PetPatch { public static bool Prefix() => !PingPongGame.Open && !(button != null && button.activeSelf && KeyPressed); }

    [HarmonyPatch(typeof(LobbyBehaviour), nameof(LobbyBehaviour.Start))]
    private static class StartPatch { public static void Postfix() => Reset(); }

    [HarmonyPatch(typeof(LobbyBehaviour), nameof(LobbyBehaviour.Update))]
    private static class UpdatePatch { public static void Postfix(LobbyBehaviour __instance) => Tick(__instance); }
}
