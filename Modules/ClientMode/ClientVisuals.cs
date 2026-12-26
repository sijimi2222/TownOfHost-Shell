using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace TownOfHost.Modules;

// 各自の画面だけに出す絵。通信もダミーも使わないので、数や動きに制限がない。
// 役職は、状態をホストから受け取った時に絵を足し、絵は毎フレーム役職の状態を見て自分で動く。
internal abstract class ClientVisual
{
    // 影で隠れる物の層。見えない所にいる人の絵が、壁の向こうから見えないようにする
    private const int ObjectsLayer = 11;
    private const string ImagePath = "TownOfHost.Resources.ClientMode.";

    private readonly GameObject root;
    /// <summary>会議の間は隠すだけで、終わったらまた出す (ポータルなど、残り続ける物)</summary>
    internal virtual bool StaysThroughMeeting => false;
    internal bool Gone { get; private set; }

    protected ClientVisual(string name) => root = new GameObject(name) { layer = ObjectsLayer };

    /// <summary>毎フレーム。false を返すと消える</summary>
    internal abstract bool Tick(float deltaTime);

    /// <param name="depth">小さいほど手前</param>
    protected SpriteRenderer Add(string image, float pixelsPerUnit, float depth)
    {
        var obj = new GameObject(image) { layer = ObjectsLayer };
        obj.transform.SetParent(root.transform, false);
        obj.transform.localPosition = new Vector3(0f, 0f, depth);
        var renderer = obj.AddComponent<SpriteRenderer>();
        renderer.sprite = UtilsSprite.LoadSprite(ImagePath + image + ".png", pixelsPerUnit);
        renderer.enabled = false;
        return renderer;
    }

    protected static void Place(SpriteRenderer renderer, Vector2 position, float angle, float width, float height, Color color)
    {
        var transform = renderer.transform;
        transform.localPosition = new Vector3(position.x, position.y, transform.localPosition.z);
        transform.localEulerAngles = new Vector3(0f, 0f, angle);
        transform.localScale = new Vector3(width, height, 1f);
        renderer.color = color;
        renderer.enabled = true;
    }

    /// <summary>絵全体を動かす。奥行きは人と同じ決まり (下にいるほど手前) に合わせる</summary>
    protected void MoveRoot(Vector2 position) => root.transform.position = new Vector3(position.x, position.y, position.y / 1000f);

    /// <summary>文字。名前と同じ書体なので、大きさは <size=…%> で決める</summary>
    protected TMPro.TextMeshPro AddText(float depth)
    {
        var source = PlayerControl.LocalPlayer.cosmetics.nameText;
        var text = UnityEngine.Object.Instantiate(source, root.transform);
        text.gameObject.layer = ObjectsLayer;
        var scale = source.transform.lossyScale;
        text.transform.localScale = new Vector3(Mathf.Abs(scale.x), Mathf.Abs(scale.y), 1f);
        text.transform.localPosition = new Vector3(0f, 0f, depth);
        text.alignment = TMPro.TextAlignmentOptions.Center;
        text.color = Color.white;
        text.text = "";
        text.gameObject.SetActive(true);
        return text;
    }

    internal void SetVisible(bool visible)
    {
        if (root != null && root.activeSelf != visible) root.SetActive(visible);
    }

    internal void Destroy()
    {
        if (Gone) return;
        Gone = true;
        if (root != null) UnityEngine.Object.Destroy(root);
    }
}

internal static class ClientVisuals
{
    private static readonly List<ClientVisual> visuals = new();

    internal static void Add(ClientVisual visual) => visuals.Add(visual);

    internal static void Tick(float deltaTime)
    {
        if (visuals.Count == 0) return;
        // 試合の終わりには必ず全部消す。会議では、残り続ける物は隠し、ほかは消す
        bool over = ShipStatus.Instance == null || !GameStates.InGame, meeting = MeetingHud.Instance != null;
        for (int i = visuals.Count - 1; i >= 0; i--)
        {
            var visual = visuals[i];
            bool keep = false;
            try
            {
                keep = !over && !visual.Gone && (!meeting || visual.StaysThroughMeeting);
                if (keep)
                {
                    visual.SetVisible(!meeting);
                    if (!meeting) keep = visual.Tick(deltaTime);
                }
            }
            catch (Exception e) { keep = false; Logger.Exception(e, "ClientVisuals"); }
            if (keep) continue;
            visuals.RemoveAt(i);
            visual.Destroy();
        }
    }
}

[HarmonyPatch(typeof(HudManager), nameof(HudManager.Update))]
internal static class ClientVisualsUpdatePatch
{
    public static void Postfix()
    {
        try { ClientAim.Tick(); }
        catch (Exception e) { ClientAim.Break(e); }
        ClientEffect.Tick();
        ClientDraw.Flush();
        ClientVisuals.Tick(Time.deltaTime);
        Island.IslandStage.Tick(Time.deltaTime);
    }
}
