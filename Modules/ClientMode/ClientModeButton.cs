using System;
using System.Collections.Generic;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.Events;

namespace TownOfHost.Modules;

// 部屋を作る画面に「ホストMODモード」「クライアントモード」を並べ、押したほうの部屋にする。
// TOH-Shell オプションの中のボタンと同じ設定を変える
[HarmonyPatch]
internal static class ClientModeButton
{
    private static PassiveButton host, client;
    private static GameObject title;
    private static readonly List<(TextMeshPro Label, string Text)> labels = new();

    private static void Create(CreateGameOptions screen)
    {
        if (host != null && client != null) { Paint(); return; }
        var modes = screen.modeButtons;
        var levels = screen.levelButtons;
        if (modes == null || modes.Length < 2 || levels == null || levels.Length == 0 || screen.serverButton == null) return;
        labels.Clear();

        // 「クラシック」「かくれんぼ」と同じ並びで、「地域」の1つ下の行に置く
        var parent = modes[1].transform.parent;
        float server = parent.InverseTransformPoint(screen.serverButton.transform.position).y;
        float row = Mathf.Abs(parent.InverseTransformPoint(levels[0].transform.position).y - server);
        host = Add(screen, modes[1], modes[0].transform.localPosition, server - row, "HostModMode", false);
        client = Add(screen, modes[1], modes[1].transform.localPosition, server - row, "ClientMode", true);
        Paint();
        try { title = AddTitle(screen, parent.TransformVector(new Vector3(0f, -row, 0f))); }
        catch (Exception e) { Logger.Exception(e, "ClientMode"); } // 見出しは無くても選べる
        Logger.Info($"部屋を作る画面にモードのボタンを置きました (見出し {(title != null ? "あり" : "なし")})", "ClientMode");
    }

    private static PassiveButton Add(CreateGameOptions screen, PassiveButton source, Vector3 place, float y, string key, bool clientMode)
    {
        var button = UnityEngine.Object.Instantiate(source, source.transform.parent);
        button.name = key + "Button";
        button.transform.localPosition = new Vector3(place.x, y, place.z);
        Write(button.gameObject, Translator.GetString(key));
        button.OnMouseOver = new();
        button.OnMouseOut = new();
        button.OnMouseOver.AddListener((UnityAction)(() => Explain(screen, clientMode)));
        button.OnClick = new();
        button.OnClick.AddListener((UnityAction)(() =>
        {
            if (Main.ClientModeRoom.Value != clientMode)
            {
                Main.ClientModeRoom.Value = clientMode;
                ClientMode.ApplyRegistration();
                OptionsMenuBehaviourStartPatch.RefreshClientMode();
            }
            Paint();
            Explain(screen, clientMode);
        }));
        return button;
    }

    // 「地域」の見出しを写して、1つ下の行に置く
    private static GameObject AddTitle(CreateGameOptions screen, Vector3 down)
    {
        var server = screen.serverButton.transform;
        TextMeshPro nearest = null;
        foreach (var text in server.root.GetComponentsInChildren<TextMeshPro>(false))
        {
            var away = text.transform.position - server.position;
            if (text.transform.IsChildOf(server) || away.x >= 0f || Mathf.Abs(away.y) > Mathf.Abs(down.y) * 0.4f) continue;
            if (nearest == null || text.transform.position.x > nearest.transform.position.x) nearest = text;
        }
        if (nearest == null) return null;
        var whole = nearest.transform; // 見出しの枠ごと
        while (whole.parent != null && !server.IsChildOf(whole.parent)) whole = whole.parent;
        if (whole.parent == null || whole.GetComponentsInChildren<TextMeshPro>(true).Length != 1) return null;
        var made = UnityEngine.Object.Instantiate(whole.gameObject, whole.parent);
        made.name = "ClientModeTitle";
        made.transform.position = whole.position + down;
        Write(made, Translator.GetString("ClientModeRow"));
        return made;
    }

    private static void Write(GameObject target, string text)
    {
        // 翻訳の部品が残っていると、元の「かくれんぼ」に書き戻される
        foreach (var translator in target.GetComponentsInChildren<TextTranslatorTMP>(true)) UnityEngine.Object.DestroyImmediate(translator);
        foreach (var label in target.GetComponentsInChildren<TextMeshPro>(true))
        {
            label.enableWordWrapping = false;
            label.fontSizeMax = label.fontSize;
            label.fontSizeMin = 0.5f;
            label.enableAutoSizing = true;
            label.text = text;
            labels.Add((label, text));
        }
    }

    /// <summary>部屋を作る画面が出ている間。文字を書き戻されていたら直す</summary>
    internal static void Tick()
    {
        foreach (var (label, text) in labels)
            if (label != null && label.text != text) label.text = text;
    }

    private static void Paint()
    {
        host.SelectButton(!Main.ClientModeRoom.Value);
        client.SelectButton(Main.ClientModeRoom.Value);
    }

    private static void Explain(CreateGameOptions screen, bool clientMode)
    {
        if (screen != null && screen.tooltip != null) screen.tooltip.text = Translator.GetString(clientMode ? "ClientModeCreateInfo" : "HostModModeInfo");
    }

    // 地域の一覧は下に開いて重なるので、開いている間は隠す
    private static void Visible(bool visible)
    {
        if (host != null) host.gameObject.SetActive(visible);
        if (client != null) client.gameObject.SetActive(visible);
        if (title != null) title.SetActive(visible);
        if (visible && host != null && client != null) Paint();
    }

    [HarmonyPatch(typeof(CreateGameOptions), nameof(CreateGameOptions.Show)), HarmonyPostfix]
    public static void ShowPostfix(CreateGameOptions __instance)
    {
        try { Create(__instance); Visible(true); }
        catch (Exception e) { Logger.Exception(e, "ClientMode"); } // 部屋を作る画面は止めない
    }

    [HarmonyPatch(typeof(CreateGameOptions), nameof(CreateGameOptions.OpenServerDropdown)), HarmonyPostfix]
    public static void OpenServerPostfix() => Visible(false);

    [HarmonyPatch(typeof(CreateGameOptions), nameof(CreateGameOptions.CloseServerDropdown)), HarmonyPostfix]
    public static void CloseServerPostfix() => Visible(true);

    [HarmonyPatch(typeof(ServerDropdown), nameof(ServerDropdown.OnDisable)), HarmonyPostfix]
    public static void ServerDisabledPostfix() => Visible(true);

    [HarmonyPatch(typeof(GameOptionsMapPicker), nameof(GameOptionsMapPicker.FixedUpdate)), HarmonyPostfix]
    public static void TickPostfix() => Tick();
}
