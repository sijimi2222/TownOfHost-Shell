using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Unity.IL2CPP.Utils.Collections;
using HarmonyLib;
using Innersloth.Assets;
using PowerTools;
using UnityEngine;

namespace TownOfHost.Modules;

// オリジナルのスキン (着る物。2026-12-28 から)。ID の送り方と見え方は CustomHats と同じで、MOD を入れた人同士でだけ見える。
// 本体のスキンは動きごとの絵 (AnimationClip) で出来ていて、MOD からは作れない。
// そこで、スキンの枠には ID だけを入れ、本体には「スキンなし」を着せて、服の絵を1枚、体の上・バイザーとハットの下に重ねる。
// 位置はハットと同じ体の節 (揺れない方の節1) に付けるので、体の動きについて行く。
// 足すときは Resources/Cosmetics/Skins に 300x375 の PNG (CustomHats と同じ台紙) を置いて、Defs に1行足す。
public static class CustomSkins
{
    // Climb: はしごを登るとき (後ろから見たとき) の絵。Left: 左を向いたときの絵。Icon: 一覧に出す部分 (左・下・幅・高さ)
    // Paint: 体の色で変わるスキン。Resource は赤・青・黒だけで描き (赤=体の色、青=影の色)、色を変えない所は Paint の絵で上に重ねる
    internal sealed record SkinDef(string Id, string Name, string Resource, string Climb, Rect Icon, string Left = null, PaintDef Paint = null);
    // Preview: 一覧に出す絵 (色は変わらない)
    internal sealed record PaintDef(string Main, string Left, string Climb, string Preview);

    // 絵は、「ます」が絵師のあいぬあさん、ほかは AI (Claude) が描いたもの
    static readonly SkinDef[] Defs =
    {
        new("tohs_skin_omochi", "おもち", "omochi.png", "omochi.png", new Rect(61, 50, 218, 116)),
        new("tohs_skin_miko", "巫女さん", "miko.png", "miko_climb.png", new Rect(61, 46, 216, 122)),
        new("tohs_skin_furisode", "振袖", "furisode.png", "furisode_climb.png", new Rect(57, 45, 228, 135)),
        new("tohs_skin_fukubukuro", "福袋", "fukubukuro.png", "fukubukuro_climb.png", new Rect(75, 38, 188, 122), Left: "fukubukuro_left.png"),
        // 2026-12-31。「ます」のはしごは前の絵を使う (絵師さんの指定)
        new("tohs_skin_masu", "ます", "masu.png", "masu.png", new Rect(52, 31, 206, 154)),
        new("tohs_skin_kotatsu", "こたつむり", "kotatsu.png", "kotatsu_climb.png", new Rect(23, 53, 262, 311)),
        new("tohs_skin_daruma", "まるごとだるま", "daruma.png", "daruma.png", new Rect(66, 32, 207, 250), Paint: new("daruma_detail.png", "daruma_detail_left.png", "daruma_detail_climb.png", "daruma_icon.png")),
        new("tohs_skin_bell", "除夜の鐘", "bell.png", "bell_climb.png", new Rect(19, 86, 272, 278)),
        new("tohs_skin_mochitsuki", "餅つき職人", "mochitsuki.png", "mochitsuki_climb.png", new Rect(63, 53, 226, 274)),
    };

    internal sealed class View
    {
        public string Name;
        public Sprite Main, Left, Climb, Icon;
        public Sprite Detail, DetailLeft, DetailClimb; // 体の色で変わるスキンだけ。Detail があれば、下の絵を体の色で染める
    }

    // 着ている人 (CosmeticsLayer) ごとに1つ
    internal sealed class Overlay
    {
        public SkinLayer Skin;
        public HatParent Hat;
        public GameObject Root;
        public SpriteRenderer Renderer, Detail;
        public CosmeticsLayer Cosmetics;
        public SpriteAnimNodeSync Sync, HatSync;
        public View View;
        public bool Climbing, Ghost, MaterialSet, Painted;
        public int Color = -1;
        public int MaskLayer;
        public PlayerMaterial.MaskType MaskType;
        public bool LocalPlayer;
    }

    const string ResourcePrefix = "TownOfHost.Resources.Cosmetics.Skins.";
    const string ObjectName = "TOH-Shell Skin";
    // 一覧の枠からはみ出さない大きさ。背の高い絵は縮める
    const float IconScale = 140f, IconHeight = 1.15f;
    static readonly Dictionary<string, View> views = new();
    static readonly Dictionary<IntPtr, Overlay> bySkin = new();
    static readonly Dictionary<IntPtr, Overlay> byHat = new();
    static bool enabled;
    static bool registered;
    static Harmony harmony;

    // この SkinLayer に「スキンなし」を着せている間は、もう一度割り込まない
    internal static IntPtr Passing;

    public static void Apply()
    {
        harmony = new Harmony(Main.PluginGuid + ".customskins");
        try
        {
            harmony.PatchAll(typeof(CustomSkinPatches));
            enabled = true;
        }
        catch (Exception ex)
        {
            Logger.Error($"オリジナルのスキンを無効にしました: {ex}", "CustomSkins");
            try { harmony.UnpatchSelf(); } catch { }
        }
    }

    internal static void Register(HatManager manager)
    {
        if (!enabled || registered || manager == null || manager.allSkins == null) return;
        registered = true;
        try
        {
            var list = manager.allSkins.ToList();
            foreach (var def in Defs)
            {
                if (list.Any(s => s != null && s.ProductId == def.Id)) continue;
                var main = CustomHats.LoadSprite(ResourcePrefix + def.Resource);
                if (main == null) continue;
                var detail = def.Paint == null ? null : CustomHats.LoadSprite(ResourcePrefix + def.Paint.Main);
                var preview = def.Paint == null ? main : CustomHats.LoadSprite(ResourcePrefix + def.Paint.Preview) ?? main;
                var view = new View
                {
                    Name = def.Name,
                    Main = main,
                    Left = def.Left == null ? null : CustomHats.LoadSprite(ResourcePrefix + def.Left),
                    Climb = CustomHats.LoadSprite(ResourcePrefix + def.Climb, true) ?? main,
                    Icon = Sprite.Create(preview.texture, def.Icon, new Vector2(0.5f, 0.5f), Mathf.Max(IconScale, def.Icon.height / IconHeight)),
                    Detail = detail,
                    DetailLeft = detail == null || def.Paint.Left == null ? null : CustomHats.LoadSprite(ResourcePrefix + def.Paint.Left),
                    DetailClimb = detail == null ? null : CustomHats.LoadSprite(ResourcePrefix + def.Paint.Climb, true) ?? detail,
                };
                view.Icon.hideFlags |= HideFlags.HideAndDontSave | HideFlags.DontUnloadUnusedAsset;
                var skin = ScriptableObject.CreateInstance<SkinData>();
                skin.name = def.Name;
                skin.ProductId = def.Id;
                skin.ChipOffset = Vector2.zero;
                skin.Free = true;
                skin.displayOrder = 99;
                skin.hideFlags |= HideFlags.HideAndDontSave | HideFlags.DontUnloadUnusedAsset;
                views[def.Id] = view;
                list.Add(skin);
            }
            manager.allSkins = list.ToArray();
            Logger.Info($"オリジナルのスキンを {views.Count} 個追加しました", "CustomSkins");
        }
        catch (Exception ex)
        {
            Logger.Error($"オリジナルのスキンを追加できませんでした: {ex}", "CustomSkins");
        }
    }

    internal static bool IsCustom(string id) => id != null && views.ContainsKey(id);
    internal static bool IsCustom(ColorChip chip) => chip != null && (IsCustom(chip.ProductId) || chip.Tag?.TryCast<CosmeticData>() is { } item && IsCustom(item.ProductId));
    internal static bool TryGetView(string id, out View view)
    {
        view = null;
        return id != null && views.TryGetValue(id, out view);
    }

    internal static void Wear(SkinLayer skin, CosmeticsLayer cosmetics, string id)
    {
        try
        {
            if (skin == null || !views.TryGetValue(id, out var view)) return;
            if (bySkin.TryGetValue(skin.Pointer, out var worn) && worn.Root != null && worn.Skin == skin)
            {
                worn.View = view;
                worn.Climbing = worn.Ghost = false;
                Tick(worn);
                return;
            }
            TakeOff(skin);
            Prune();
            if (cosmetics == null) cosmetics = skin.GetComponentInParent<CosmeticsLayer>();
            var hat = cosmetics == null ? null : cosmetics.hat;
            if (hat == null || hat.FrontLayer == null || hat.transform.parent == null) return;

            var root = new GameObject(ObjectName) { layer = hat.gameObject.layer };
            root.transform.SetParent(hat.transform.parent, false);
            root.transform.localPosition = hat.transform.localPosition;
            root.transform.localRotation = hat.transform.localRotation;
            root.transform.localScale = hat.transform.localScale;
            var drawn = root;
            var front = hat.FrontLayer.transform;
            if (front != hat.transform)
            {
                drawn = new GameObject("Front") { layer = root.layer };
                drawn.transform.SetParent(root.transform, false);
                drawn.transform.localPosition = front.localPosition;
                drawn.transform.localRotation = front.localRotation;
                drawn.transform.localScale = front.localScale;
            }
            var overlay = new Overlay { Skin = skin, Hat = hat, Root = root, View = view, Renderer = drawn.AddComponent<SpriteRenderer>(), Cosmetics = cosmetics };
            var detail = new GameObject("Detail") { layer = root.layer };
            detail.transform.SetParent(drawn.transform, false);
            overlay.Detail = detail.AddComponent<SpriteRenderer>();
            overlay.Detail.enabled = false;
            overlay.HatSync = hat.SpriteSyncNode ? hat.SpriteSyncNode : hat.GetComponent<SpriteAnimNodeSync>();
            if (overlay.HatSync)
            {
                var sync = root.AddComponent<SpriteAnimNodeSync>();
                sync.NodeId = 1; // 揺れない方。着けているハットが揺れる物でも、服は揺らさない
                sync.Parent = overlay.HatSync.Parent;
                sync.ParentRenderer = overlay.HatSync.ParentRenderer;
                sync.Renderer = overlay.Renderer;
                overlay.Sync = sync;
            }
            bySkin[skin.Pointer] = overlay;
            byHat[hat.Pointer] = overlay;
            Logger.Info($"SKIN_WEAR {id} skinLayer={(skin.layer != null && skin.layer.enabled ? 1 : 0)} sync={(overlay.Sync ? 1 : 0)} frontIsRoot={(front == hat.transform ? 1 : 0)}", "CustomSkins");

            Tick(overlay);
        }
        catch (Exception ex) { Logger.Warn($"スキンを着せられませんでした: {ex.Message}", "CustomSkins"); }
    }

    internal static void TakeOff(SkinLayer skin)
    {
        if (skin == null) return;
        if (bySkin.TryGetValue(skin.Pointer, out var worn))
        {
            bySkin.Remove(skin.Pointer);
            foreach (var key in byHat.Where(p => p.Value == worn).Select(p => p.Key).ToArray()) byHat.Remove(key);
            if (worn.Root != null) UnityEngine.Object.Destroy(worn.Root);
        }
    }

    // 部屋を移るなどで消えた人の分を忘れる
    static void Prune()
    {
        foreach (var key in bySkin.Where(p => p.Value.Root == null || p.Value.Skin == null).Select(p => p.Key).ToArray()) bySkin.Remove(key);
        foreach (var key in byHat.Where(p => p.Value.Root == null || p.Value.Hat == null).Select(p => p.Key).ToArray()) byHat.Remove(key);
    }

    internal static void SetPose(SkinLayer skin, bool climbing, bool ghost)
    {
        if (bySkin.Count == 0 || skin == null || !bySkin.TryGetValue(skin.Pointer, out var worn)) return;
        worn.Climbing = climbing;
        worn.Ghost = ghost;
        Tick(worn);
    }

    internal static void Tick(HatParent hat)
    {
        if (byHat.Count != 0 && byHat.TryGetValue(hat.Pointer, out var worn)) Tick(worn);
    }

    static void Tick(Overlay worn)
    {
        if (worn.Root == null || worn.Skin == null || worn.Hat == null) return;
        var layer = worn.Skin.layer;
        var body = worn.Hat.Parent;
        var renderer = worn.Renderer;
        if (layer == null || renderer == null) return;

        bool visible = !worn.Ghost && layer.enabled && layer.gameObject.activeInHierarchy && (!body || body.enabled);
        if (renderer.enabled != visible) renderer.enabled = visible;
        var detail = worn.Detail;
        bool painted = worn.View.Detail && detail;
        if (detail && detail.enabled != (visible && painted)) detail.enabled = visible && painted;
        if (!visible) return;

        var root = worn.Root.transform;
        var hat = worn.Hat.transform;
        bool flip;
        if (worn.Sync)
        {
            var source = worn.HatSync;
            if (source)
            {
                worn.Sync.enabled = source.enabled;
                worn.Sync.flipOffset = source.flipOffset;
                worn.Sync.normalOffset = source.normalOffset;
            }
            flip = worn.Sync.ParentRenderer ? worn.Sync.ParentRenderer.flipX : body && body.flipX;
        }
        else
        {
            root.localPosition = hat.localPosition;
            root.localRotation = hat.localRotation;
            flip = body ? body.flipX : layer.flipX;
        }
        root.localScale = hat.localScale;
        renderer.flipX = flip;

        // 奥行きは、スキンのすぐ前 (バイザーとハットより後ろ)
        float back = layer.transform.position.z, front = worn.Hat.FrontLayer.transform.position.z;
        var position = root.position;
        position.z = front < back ? Mathf.Lerp(back, front, 0.1f) : back - 0.00001f;
        root.position = position;

        renderer.sprite = worn.Climbing ? worn.View.Climb : flip && worn.View.Left ? worn.View.Left : worn.View.Main;
        renderer.color = layer.color;
        renderer.maskInteraction = layer.maskInteraction;
        renderer.sortingLayerID = layer.sortingLayerID;
        renderer.sortingOrder = layer.sortingOrder;
        if (painted)
        {
            detail.sprite = worn.Climbing ? worn.View.DetailClimb : flip && worn.View.DetailLeft ? worn.View.DetailLeft : worn.View.Detail;
            detail.flipX = flip;
            detail.color = renderer.color;
            detail.maskInteraction = renderer.maskInteraction;
            detail.sortingLayerID = renderer.sortingLayerID;
            detail.sortingOrder = renderer.sortingOrder;
            // 染めた絵のすぐ前 (バイザーとハットより後ろ)
            var above = detail.transform.position;
            above.z = front < back ? Mathf.Lerp(back, front, 0.2f) : back - 0.00002f;
            detail.transform.position = above;
        }

        var props = worn.Skin.matProperties;
        int color = !painted ? -1 : worn.Cosmetics ? worn.Cosmetics.ColorId : props.ColorId;
        if (worn.MaterialSet && worn.Painted == painted && worn.Color == color && worn.MaskLayer == props.MaskLayer && worn.MaskType == props.MaskType && worn.LocalPlayer == props.IsLocalPlayer || !HatManager.InstanceExists) return;
        worn.MaterialSet = true;
        worn.MaskLayer = props.MaskLayer;
        worn.MaskType = props.MaskType;
        worn.LocalPlayer = props.IsLocalPlayer;
        worn.Painted = painted;
        worn.Color = color;
        SetMaterial(renderer, props.MaskType, props.MaskLayer, props.IsLocalPlayer, painted);
        if (!painted) return;
        if (color >= 0 && color < Palette.PlayerColors.Length) PlayerMaterial.SetColors(color, renderer);
        SetMaterial(detail, props.MaskType, props.MaskLayer, props.IsLocalPlayer, false);
    }

    static void SetMaterial(SpriteRenderer renderer, PlayerMaterial.MaskType maskType, int maskLayer, bool localPlayer, bool playerColor)
    {
        renderer.sharedMaterial = CustomHats.MaterialFor(maskType, playerColor);
        renderer.material.SetInt(PlayerMaterial.MaskLayer, maskLayer);
        if (maskLayer <= 0) PlayerMaterial.SetMaskLayerBasedOnLocalPlayer(renderer, localPlayer);
    }
}

// CustomSkins.Apply から別の Harmony で当てる (クラスに [HarmonyPatch] を付けないので、main の PatchAll には拾われない)
public static class CustomSkinPatches
{
    [HarmonyPatch(typeof(SkinsTab), nameof(SkinsTab.OnEnable)), HarmonyPostfix]
    static void SkinsTabOpenPostfix(SkinsTab __instance) => CosmeticSections.Build(__instance, "CosmeticSkin", CustomSkins.IsCustom);

    [HarmonyPatch(typeof(SkinsTab), nameof(SkinsTab.Update)), HarmonyPostfix]
    static void SkinsTabUpdatePostfix(SkinsTab __instance) => CosmeticSections.Tick(__instance);

    [HarmonyPatch(typeof(HatManager), nameof(HatManager.GetSkinById)), HarmonyPrefix]
    static void GetSkinByIdPrefix(HatManager __instance) => CustomSkins.Register(__instance);

    [HarmonyPatch(typeof(HatManager), nameof(HatManager.GetUnlockedSkins)), HarmonyPrefix]
    static void GetUnlockedSkinsPrefix(HatManager __instance) => CustomSkins.Register(__instance);

    [HarmonyPatch(typeof(HatManager), nameof(HatManager.CheckValidCosmetic)), HarmonyPrefix]
    static void CheckValidCosmeticPrefix(HatManager __instance) => CustomSkins.Register(__instance);

    // 会議や結果画面の前の読み込みと、キルの演出などで使う絵は「スキンなし」の物を渡す
    [HarmonyPatch(typeof(CosmeticsCache), nameof(CosmeticsCache.CoAddSkin)), HarmonyPrefix]
    static bool CacheCoAddSkinPrefix(CosmeticsCache __instance, string id, ref Il2CppSystem.Collections.IEnumerator __result)
    {
        if (!CustomSkins.IsCustom(id)) return true;
        __result = __instance.CoAddSkin(SkinData.EmptyId);
        return false;
    }

    [HarmonyPatch(typeof(CosmeticsCache), nameof(CosmeticsCache.GetSkin)), HarmonyPrefix]
    static bool CacheGetSkinPrefix(CosmeticsCache __instance, string id, ref SkinViewData __result)
    {
        if (!CustomSkins.IsCustom(id)) return true;
        __result = __instance.GetSkin(SkinData.EmptyId);
        return false;
    }

    [HarmonyPatch(typeof(CosmeticData), nameof(CosmeticData.GetItemName)), HarmonyPostfix]
    static void GetItemNamePostfix(CosmeticData __instance, ref string __result)
    {
        if (CustomSkins.TryGetView(__instance.ProductId, out var view)) __result = view.Name;
    }

    [HarmonyPatch(typeof(CosmeticData), nameof(CosmeticData.SetPreview)), HarmonyPrefix]
    static bool SetPreviewPrefix(CosmeticData __instance, SpriteRenderer renderer)
    {
        if (!CustomSkins.TryGetView(__instance.ProductId, out var view)) return true;
        if (renderer != null) renderer.sprite = view.Icon;
        return false;
    }

    [HarmonyPatch(typeof(SkinData), nameof(SkinData.CoLoadIcon)), HarmonyPrefix]
    static bool CoLoadIconPrefix(SkinData __instance, Il2CppSystem.Action<Sprite, AddressableAsset> onLoaded, ref Il2CppSystem.Collections.IEnumerator __result)
    {
        if (!CustomSkins.TryGetView(__instance.ProductId, out var view)) return true;
        onLoaded?.Invoke(view.Icon, null);
        __result = CustomHats.Empty().WrapToIl2Cpp();
        return false;
    }

    // ---- 着る・脱ぐ。オリジナルのスキンなら絵を重ねて、本体には「スキンなし」を着せる ----

    static bool Change(SkinLayer skin, CosmeticsLayer cosmetics, string id, Action wearNothing)
    {
        if (skin == null || CustomSkins.Passing == skin.Pointer) return true;
        if (HatManager.InstanceExists) CustomSkins.Register(HatManager.Instance);

        if (!CustomSkins.IsCustom(id))
        {
            CustomSkins.TakeOff(skin);
            return true;
        }
        CustomSkins.Wear(skin, cosmetics, id);
        var before = CustomSkins.Passing;
        CustomSkins.Passing = skin.Pointer;
        try { wearNothing(); }
        finally { CustomSkins.Passing = before; }
        return false;
    }

    [HarmonyPatch(typeof(CosmeticsLayer), nameof(CosmeticsLayer.SetSkin), typeof(string), typeof(int), typeof(Il2CppSystem.Action)), HarmonyPrefix]
    static bool LayerSetSkinByIdPrefix(CosmeticsLayer __instance, string skinId, int color, Il2CppSystem.Action onLoaded)
        => Change(__instance.skin, __instance, skinId, () => __instance.SetSkin(SkinData.EmptyId, color, onLoaded));

    [HarmonyPatch(typeof(CosmeticsLayer), nameof(CosmeticsLayer.SetSkin), typeof(SkinData), typeof(int), typeof(Il2CppSystem.Action)), HarmonyPrefix]
    static bool LayerSetSkinDataPrefix(CosmeticsLayer __instance, SkinData skin, int color, Il2CppSystem.Action onLoaded)
        => Change(__instance.skin, __instance, skin == null ? null : skin.ProductId, () => __instance.SetSkin(SkinData.EmptyId, color, onLoaded));

    [HarmonyPatch(typeof(SkinLayer), nameof(SkinLayer.SetSkin), typeof(string), typeof(int), typeof(bool), typeof(CosmeticsLayer), typeof(Il2CppSystem.Action)), HarmonyPrefix]
    static bool SetSkinByIdPrefix(SkinLayer __instance, string skinId, int color, bool isLeft, CosmeticsLayer cosmeticsLayer, Il2CppSystem.Action onLoaded)
        => Change(__instance, cosmeticsLayer, skinId, () => __instance.SetSkin(SkinData.EmptyId, color, isLeft, cosmeticsLayer, onLoaded));

    [HarmonyPatch(typeof(SkinLayer), nameof(SkinLayer.SetSkin), typeof(SkinData), typeof(int), typeof(bool), typeof(CosmeticsLayer), typeof(Il2CppSystem.Action)), HarmonyPrefix]
    static bool SetSkinDataPrefix(SkinLayer __instance, SkinData skinData, int color, bool isLeft, CosmeticsLayer cosmeticsLayer, Il2CppSystem.Action onLoaded)
        => Change(__instance, cosmeticsLayer, skinData == null ? null : skinData.ProductId, () => __instance.SetSkin(SkinData.EmptyId, color, isLeft, cosmeticsLayer, onLoaded));

    // ---- 動きに合わせる ----

    [HarmonyPatch(typeof(HatParent), nameof(HatParent.LateUpdate)), HarmonyPostfix]
    static void HatLateUpdatePostfix(HatParent __instance) => CustomSkins.Tick(__instance);

    [HarmonyPatch(typeof(SkinLayer), nameof(SkinLayer.SetClimb)), HarmonyPostfix]
    static void SetClimbPostfix(SkinLayer __instance) => CustomSkins.SetPose(__instance, true, false);

    [HarmonyPatch(typeof(SkinLayer), nameof(SkinLayer.SetGhost)), HarmonyPostfix]
    static void SetGhostPostfix(SkinLayer __instance) => CustomSkins.SetPose(__instance, false, true);

    [HarmonyPatch(typeof(SkinLayer), nameof(SkinLayer.SetIdle)), HarmonyPostfix]
    static void SetIdlePostfix(SkinLayer __instance) => CustomSkins.SetPose(__instance, false, false);

    [HarmonyPatch(typeof(SkinLayer), nameof(SkinLayer.SetRun)), HarmonyPostfix]
    static void SetRunPostfix(SkinLayer __instance) => CustomSkins.SetPose(__instance, false, false);

    [HarmonyPatch(typeof(SkinLayer), nameof(SkinLayer.SetSpawn)), HarmonyPostfix]
    static void SetSpawnPostfix(SkinLayer __instance) => CustomSkins.SetPose(__instance, false, false);

    [HarmonyPatch(typeof(SkinLayer), nameof(SkinLayer.SetEnterVent)), HarmonyPostfix]
    static void SetEnterVentPostfix(SkinLayer __instance) => CustomSkins.SetPose(__instance, false, false);

    [HarmonyPatch(typeof(SkinLayer), nameof(SkinLayer.SetExitVent)), HarmonyPostfix]
    static void SetExitVentPostfix(SkinLayer __instance) => CustomSkins.SetPose(__instance, false, false);

    [HarmonyPatch(typeof(SkinLayer), nameof(SkinLayer.SetJump)), HarmonyPostfix]
    static void SetJumpPostfix(SkinLayer __instance) => CustomSkins.SetPose(__instance, false, false);
}
