using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Events;

namespace TownOfHost.Modules.Island;

// 部屋を作る画面と、部屋の設定のマップ選びに「温泉街」を足す。
// 通信の上ではスケルドなので、選ぶとマップはスケルドになり、Main.IslandStage を立てて見分ける。
internal static class IslandPicker
{
    private const string ImagePath = "TownOfHost.Resources.ClientMode.Island.";

    private sealed class View
    {
        internal IntPtr FirstButton;          // 元のボタンが作り直されたら、こちらも作り直す
        internal MapSelectButton Button;
        internal bool Chosen;
        internal bool Shown = true;
        internal readonly List<(MapSelectButton Button, Vector3 Position, Vector3 Scale)> Before = new(); // 温泉街を足す前の並び
        internal readonly List<(Vector3 Position, Vector3 Scale)> After = new();
    }

    private static readonly Dictionary<IntPtr, View> views = new();

    /// <summary>温泉街を選んでいるか (マップがスケルドの間だけ有効)</summary>
    private static bool Chosen(GameOptionsMapPicker picker) => Main.IslandStage.Value && picker.selectedMapId == 0;

    internal static void Tick(GameOptionsMapPicker picker)
    {
        if (picker.TryCast<FilterMapPicker>() != null) return; // 部屋を探す画面の絞り込みには足さない
        var buttons = picker.mapButtons;
        if (buttons == null || buttons.Count == 0 || buttons[0] == null) return;
        if (!views.TryGetValue(picker.Pointer, out var view)) views[picker.Pointer] = view = new View();
        if (view.Button == null || view.FirstButton != buttons[0].Pointer)
        {
            if (view.Button != null) UnityEngine.Object.Destroy(view.Button.gameObject);
            view.Before.Clear(); view.After.Clear(); view.Shown = true;
            view.Button = Add(picker, buttons, view);
            view.FirstButton = buttons[0].Pointer;
            view.Chosen = false;
            if (view.Button == null) return;
        }
        // クライアントモードの部屋だけのステージなので、ホストMODモードの間は出さない。選んだままなら、スケルドに戻す
        bool allowed = Allowed();
        if (allowed != view.Shown) Arrange(view, allowed);
        if (!allowed) Main.IslandStage.Value = false;
        // ほかのマップを選んだら、温泉街はやめる
        if (picker.selectedMapId != 0) Main.IslandStage.Value = false;
        bool chosen = Chosen(picker);
        if (chosen != view.Chosen) Mark(picker, view, chosen);
        if (chosen) Show(picker);
    }

    // 部屋を作る画面では選んでいるモード、ロビーではその部屋のモード
    private static bool Allowed() => LobbyBehaviour.Instance != null ? ClientMode.RoomActive : Main.ClientModeRoom.Value;

    // ボタンの並びを、温泉街がある時と無い時で入れ替える
    private static void Arrange(View view, bool shown)
    {
        view.Shown = shown;
        view.Button.gameObject.SetActive(shown);
        for (int i = 0; i < view.Before.Count; i++)
        {
            var (button, position, scale) = view.Before[i];
            if (button == null) continue;
            button.transform.localPosition = shown ? view.After[i].Position : position;
            button.transform.localScale = shown ? view.After[i].Scale : scale;
        }
    }

    private static MapSelectButton Add(GameOptionsMapPicker picker, Il2CppSystem.Collections.Generic.List<MapSelectButton> buttons, View view)
    {
        MapSelectButton skeld = null;
        for (int i = 0; i < buttons.Count; i++) if (buttons[i] != null && buttons[i].MapID == 0) { skeld = buttons[i]; break; }
        if (skeld == null) return null;

        var button = UnityEngine.Object.Instantiate(skeld, skeld.transform.parent);
        button.name = "IslandStage";
        button.MapID = 0;
        foreach (var icon in button.MapIcon)
            if (icon != null) icon.sprite = Fit("PickIcon.png", icon.sprite, false) ?? icon.sprite;
        button.Button.OnClick = new();
        button.Button.OnClick.AddListener((UnityAction)(() => Choose(picker, button)));
        button.Button.SelectButton(false);
        // 普通のスケルドを押したら、温泉街をやめる
        skeld.Button.OnClick.AddListener((UnityAction)(() => { Main.IslandStage.Value = false; }));

        // 今の横幅の中に1つ増えた分が収まるよう、間を詰めて少し小さくする
        int count = buttons.Count;
        var first = buttons[0].transform.localPosition;
        var last = buttons[count - 1].transform.localPosition;
        float step = count > 1 ? (last.x - first.x) / count : picker.SpacingX;
        float scale = count > 1 ? (count - 1f) / count : 1f;
        for (int i = 0; i <= count; i++)
        {
            var target = i < count ? buttons[i] : button;
            if (target == null) continue;
            if (i < count) view.Before.Add((target, target.transform.localPosition, target.transform.localScale));
            target.transform.localPosition = new Vector3(first.x + step * i, first.y, first.z);
            target.transform.localScale *= scale;
            if (i < count) view.After.Add((target.transform.localPosition, target.transform.localScale));
        }
        Logger.Info($"マップ選びに温泉街を足しました ({count} 個の右)", "IslandPicker");
        return button;
    }

    private static void Choose(GameOptionsMapPicker picker, MapSelectButton button)
    {
        if (picker.selectedButton != null) picker.selectedButton.Button.SelectButton(false);
        Main.IslandStage.Value = true;
        picker.SelectMap(0);
        picker.selectedButton = button;
        button.Button.SelectButton(true);
        // 元のマップのボタンと同じ。SelectMap は画面の絵を変えるだけで、これが無いと部屋のマップは前のまま
        picker.UpdateValue();
        picker.OnValueChanged?.Invoke(picker);
    }

    // 選んだ・やめた時に1回
    private static void Mark(GameOptionsMapPicker picker, View view, bool chosen)
    {
        view.Chosen = chosen;
        view.Button.Button.SelectButton(chosen);
        if (chosen)
        {
            // 前に選んだまま画面を開いた時は、スケルドのボタンに印が付いている
            if (picker.selectedButton != null && picker.selectedButton != view.Button) picker.selectedButton.Button.SelectButton(false);
            picker.selectedButton = view.Button;
        }
        else if (picker.selectedMapId == 0)
        {
            var skeld = SkeldIcon(picker);
            if (skeld != null)
            {
                if (picker.MapImage != null) picker.MapImage.sprite = skeld.MapImage;
                if (picker.MapName != null) picker.MapName.sprite = skeld.NameImage;
            }
            if (picker.selectedButton == null || picker.selectedButton == view.Button)
                for (int i = 0; i < picker.mapButtons.Count; i++)
                    if (picker.mapButtons[i] != null && picker.mapButtons[i].MapID == 0)
                    {
                        picker.selectedButton = picker.mapButtons[i];
                        picker.selectedButton.Button.SelectButton(true);
                    }
        }
        Banner(UnityEngine.Object.FindObjectOfType<CreateGameOptions>());
        RefreshLobby();
    }

    /// <summary>ロビーの右の、マップの名前の絵を出し直す</summary>
    internal static void RefreshLobby()
    {
        if (GameStartManager.InstanceExists && Main.NormalOptions != null) GameStartManager.Instance.UpdateMapImage((MapNames)Main.NormalOptions.MapId);
    }

    /// <summary>ゲームがマップの名前の絵を出した後に、温泉街なら差し替える</summary>
    internal static void LobbyImage(GameStartManager manager, MapNames map)
    {
        if (map == MapNames.Skeld) LobbyImage(manager);
    }

    /// <summary>ロビーの板の絵がスケルドのままなら、温泉街の絵にする</summary>
    internal static void LobbyImage(GameStartManager manager)
    {
        if (!IslandLobby.Shown || manager.MapImage == null || manager.MapImage.sprite == null || manager.AllMapIcons == null) return;
        var now = manager.MapImage.sprite.Pointer;
        for (int i = 0; i < manager.AllMapIcons.Count; i++)
        {
            var icon = manager.AllMapIcons[i];
            if (icon == null || icon.Name != MapNames.Skeld) continue;
            if (icon.NameImage != null && icon.NameImage.Pointer == now) Put(manager.MapImage, "PickName.png", icon.NameImage, false);
            else if (icon.MapImage != null && icon.MapImage.Pointer == now) Put(manager.MapImage, "PickPicture.jpg", icon.MapImage, true);
            return;
        }
    }

    private static MapIconByName SkeldIcon(GameOptionsMapPicker picker)
    {
        if (picker.AllMapIcons != null)
            for (int i = 0; i < picker.AllMapIcons.Count; i++)
                if (picker.AllMapIcons[i] != null && picker.AllMapIcons[i].Name == MapNames.Skeld) return picker.AllMapIcons[i];
        return null;
    }

    private static void Show(GameOptionsMapPicker picker)
    {
        var skeld = SkeldIcon(picker);
        if (skeld == null) return;
        Put(picker.MapImage, "PickPicture.jpg", skeld.MapImage, true);
        Put(picker.MapName, "PickName.png", skeld.NameImage, false);
    }

    /// <summary>部屋を作る画面の左下の、マップの名前の絵</summary>
    internal static void Banner(CreateGameOptions screen)
    {
        if (screen == null || screen.mapPicker == null || screen.mapBanner == null || screen.mapBanners == null || screen.mapBanners.Length == 0) return;
        if (screen.mapPicker.selectedMapId != 0) return;
        if (Chosen(screen.mapPicker)) Put(screen.mapBanner, "PickName.png", screen.mapBanners[0], false);
        else screen.mapBanner.sprite = screen.mapBanners[0];
    }

    private static void Put(SpriteRenderer renderer, string file, Sprite original, bool fill)
    {
        if (renderer == null || original == null) return;
        var sprite = Fit(file, original, fill);
        if (sprite != null && renderer.sprite != sprite) renderer.sprite = sprite;
    }

    private static readonly Dictionary<(string, IntPtr), Sprite> fitted = new();

    /// <summary>元の絵と同じ大きさで出る絵を作る。fill なら枠いっぱいに切り抜き、そうでなければ枠に全部収める</summary>
    private static Sprite Fit(string file, Sprite original, bool fill)
    {
        if (original == null) return null;
        var key = (file, original.Pointer);
        if (fitted.TryGetValue(key, out var made) && made != null) return made;
        var texture = UtilsSprite.GetOrLoadTexture(ImagePath + file, keepReadable: false);
        if (texture == null) return null;
        texture.hideFlags |= HideFlags.DontUnloadUnusedAsset;
        Vector2 size = original.bounds.size;
        var (area, pixels) = IslandRules.Fit(texture.width, texture.height, size.x, size.y, fill);
        var pivot = fill ? new Vector2(original.pivot.x / original.rect.width, original.pivot.y / original.rect.height) : new Vector2(0.5f, 0.5f);
        made = Sprite.Create(texture, area, pivot, pixels, 0, SpriteMeshType.FullRect);
        made.hideFlags |= HideFlags.DontUnloadUnusedAsset;
        return fitted[key] = made;
    }

    // ===== 開始ボタン =====
    /// <summary>開始してよいか。クライアントモードの部屋でないのに温泉街を選んでいたら、止めて知らせ、スケルドに戻す</summary>
    internal static bool CanBegin()
    {
        if (!AmongUsClient.Instance.AmHost || !Main.IslandStage.Value) return true;
        if (Main.NormalOptions.MapId != 0) { Main.IslandStage.Value = false; return true; }
        if (ClientMode.RoomActive) return true;
        Main.IslandStage.Value = false;
        RefreshLobby();
        var text = Translator.GetString("IslandStageClientOnly");
        Logger.Info("クライアントモードの部屋ではないので、温泉街ステージでの開始を止めました", "Island");
        HudManager.Instance.ShowPopUp(text);
        return false;
    }
}

[HarmonyPatch(typeof(GameOptionsMapPicker), nameof(GameOptionsMapPicker.FixedUpdate))]
internal static class IslandPickerPatch
{
    private static bool failed;
    public static void Postfix(GameOptionsMapPicker __instance)
    {
        if (failed) return;
        try { IslandPicker.Tick(__instance); }
        catch (Exception e) { failed = true; Logger.Exception(e, "IslandPicker"); } // 元のマップ選びは止めない
    }
}

[HarmonyPatch(typeof(GameStartManager), nameof(GameStartManager.UpdateMapImage))]
internal static class IslandLobbyImagePatch
{
    public static void Postfix(GameStartManager __instance, [HarmonyArgument(0)] MapNames map)
    {
        try { IslandPicker.LobbyImage(__instance, map); }
        catch (Exception e) { Logger.Exception(e, "IslandPicker"); }
    }
}

[HarmonyPatch(typeof(CreateGameOptions), nameof(CreateGameOptions.MapChanged))]
internal static class IslandBannerPatch
{
    public static void Postfix(CreateGameOptions __instance)
    {
        try { IslandPicker.Banner(__instance); }
        catch (Exception e) { Logger.Exception(e, "IslandPicker"); }
    }
}
