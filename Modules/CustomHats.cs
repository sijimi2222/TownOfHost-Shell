using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Unity.IL2CPP.Utils.Collections;
using HarmonyLib;
using Innersloth.Assets;
using PowerTools;
using UnityEngine;

namespace TownOfHost.Modules;

// オリジナルの帽子 (2026-12-20 から)。絵は絵師さんが描いたもの (作者は Defs と Credits.md に書く)。
// 帽子の ID (ProductId) は通常の帽子と同じ通信で送られるので、MOD を入れた人同士でだけ見え、MOD の無い人には何も表示されない。
// 公式の帽子 (有料のものを含む) には一切触らない。追加するのはこの MOD の画像で作った帽子だけ。
// 見た目の処理は TheOtherRoles (GPL-3.0) の CustomHats を参考にした。
// 失敗したときに MOD 全体の PatchAll を止めないよう、別の Harmony で当て、1つでも失敗したら全部外して無効にする。
public static class CustomHats
{
    // Climb: はしごを登るとき (後ろから見たとき) の絵。ClimbShift: はしごの絵を体の位置に合わせてずらす (前と同じ台紙で描いた絵用)。
    // Left: 左を向いたときの絵 (反転して表示されるので、文字だけ先に裏返しておく)。
    // Adaptive: 赤・青で塗った所がプレイヤーの色になる (SNR の「ボディカラー反映」)
    sealed record HatDef(string Id, string Name, string Author, string Resource, string Climb = null, bool Adaptive = false, bool ClimbShift = false, string Left = null);

    static readonly HatDef[] Defs =
    {
        new("tohs_hat_ookamituki", "狼憑き", "あいぬあ", "ookamituki.png", Climb: "ookamituki_climb.png", Adaptive: true),
        new("tohs_hat_alice", "アリス", "花鳥風月", "alice.png"),
        new("tohs_hat_kitsune", "狐", "花鳥風月", "kitsune.png", Climb: "kitsune_climb.png", Adaptive: true),
        new("tohs_hat_wiener", "ウインナー", "花鳥風月", "wiener.png", Climb: "wiener_climb.png", Adaptive: true),
        new("tohs_hat_possess", "POSSESS", "あいぬあ", "possess.png", Climb: "possess_climb.png", Adaptive: true),
        // 正月 (2026-12-27)。絵は AI (Claude) が描いたもの
        new("tohs_hat_kagamimochi", "鏡もち", "AI", "kagamimochi.png", Climb: "kagamimochi.png", ClimbShift: true),
        new("tohs_hat_hitsuji", "ひつじ", "AI", "hitsuji.png", Climb: "hitsuji.png", ClimbShift: true),
        new("tohs_hat_kadomatsu", "門松", "AI", "kadomatsu.png", Climb: "kadomatsu.png", ClimbShift: true),
        new("tohs_hat_shishimai", "獅子舞", "AI", "shishimai.png", Climb: "shishimai_climb.png", ClimbShift: true),
        new("tohs_hat_hatsuhinode", "初日の出", "AI", "hatsuhinode.png", Climb: "hatsuhinode.png", ClimbShift: true),
        // 頭の飾りだけ。服は 2026-12-28 に CustomSkins へ分けた (v2.4.7 では服と1枚になっていた)
        new("tohs_hat_omochi", "みかん", "AI", "omochi.png", Climb: "omochi.png", ClimbShift: true),
        new("tohs_hat_miko", "巫女の冠", "AI", "miko.png", Climb: "miko_climb.png", ClimbShift: true),
        new("tohs_hat_furisode", "花の髪飾り", "AI", "furisode.png", Climb: "furisode_climb.png", ClimbShift: true),

    };

    const string ResourcePrefix = "TownOfHost.Resources.Cosmetics.Hats.";
    static readonly Dictionary<string, HatViewData> viewData = new();
    static readonly Dictionary<string, string> names = new();
    static bool enabled;
    static bool registered;
    static Harmony harmony;

    public static void Apply()
    {
        harmony = new Harmony(Main.PluginGuid + ".customhats");
        try
        {
            harmony.PatchAll(typeof(CustomHatPatches));
            enabled = true;
        }
        catch (Exception ex)
        {
            Logger.Error($"オリジナルの帽子を無効にしました: {ex}", "CustomHats");
            try { harmony.UnpatchSelf(); } catch { }
        }
    }

    internal static void Register(HatManager manager)
    {
        if (!enabled || registered || manager == null || manager.allHats == null) return;
        registered = true;
        try
        {
            var list = manager.allHats.ToList();
            foreach (var def in Defs)
            {
                if (list.Any(h => h != null && h.ProductId == def.Id)) continue;
                var sprite = LoadSprite(ResourcePrefix + def.Resource);
                if (sprite == null) continue;
                var view = ScriptableObject.CreateInstance<HatViewData>();
                view.MainImage = sprite;
                view.FloorImage = sprite;
                if (def.Left != null) view.LeftMainImage = LoadSprite(ResourcePrefix + def.Left);
                if (def.Climb != null)
                {
                    view.ClimbImage = LoadSprite(ResourcePrefix + def.Climb, def.ClimbShift);
                    view.LeftClimbImage = view.ClimbImage;
                }
                view.MatchPlayerColor = def.Adaptive;
                view.hideFlags |= HideFlags.HideAndDontSave | HideFlags.DontUnloadUnusedAsset;
                var hat = ScriptableObject.CreateInstance<HatData>();
                hat.name = def.Name;
                hat.ProductId = def.Id;
                hat.InFront = true;
                hat.NoBounce = true;
                hat.ChipOffset = new Vector2(0f, 0.2f);
                hat.Free = true;
                hat.PreviewCrewmateColor = def.Adaptive;
                hat.displayOrder = 99;
                hat.hideFlags |= HideFlags.HideAndDontSave | HideFlags.DontUnloadUnusedAsset;
                viewData[def.Id] = view;
                names[def.Id] = def.Name;
                list.Add(hat);
            }
            manager.allHats = list.ToArray();
            Logger.Info($"オリジナルの帽子を {viewData.Count} 個追加しました", "CustomHats");
        }
        catch (Exception ex)
        {
            Logger.Error($"オリジナルの帽子を追加できませんでした: {ex}", "CustomHats");
        }
    }

    // 台紙は 300x375。登っている体は、立っている体より左へ16・上へ45ずれた所にある
    internal static Sprite LoadSprite(string path, bool climbShift = false)
    {
        var texture = UtilsSprite.GetOrLoadTexture(path);
        if (texture == null || texture.width <= 1) return null;
        var sprite = Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height), climbShift ? new Vector2(0.53f + 16f / 300f, 0.575f - 45f / 375f) : new Vector2(0.53f, 0.575f), texture.width * 0.375f);
        texture.hideFlags |= HideFlags.HideAndDontSave | HideFlags.DontUnloadUnusedAsset;
        sprite.hideFlags |= HideFlags.HideAndDontSave | HideFlags.DontUnloadUnusedAsset;
        return sprite;
    }

    internal static bool IsCustom(string id) => id != null && viewData.ContainsKey(id);
    internal static bool TryGetView(string id, out HatViewData view)
    {
        view = null;
        return id != null && viewData.TryGetValue(id, out view);
    }
    internal static bool TryGetView(HatData hat, out HatViewData view)
    {
        view = null;
        return hat != null && TryGetView(hat.ProductId, out view);
    }
    internal static bool TryGetView(HatParent parent, out HatViewData view)
    {
        view = null;
        return parent != null && TryGetView(parent.Hat, out view);
    }
    /// <summary>本体の帽子と同じ材質の選び方。ComplexUI と ScrollingUI (チャットの吹き出しなど) は、枠からはみ出した分を隠す材質</summary>
    internal static Material MaterialFor(PlayerMaterial.MaskType mask, bool playerColor)
    {
        var manager = HatManager.Instance;
        return mask is PlayerMaterial.MaskType.ComplexUI or PlayerMaterial.MaskType.ScrollingUI
            ? playerColor ? manager.MaskedPlayerMaterial : manager.MaskedMaterial
            : playerColor ? manager.PlayerMaterial : manager.DefaultShader;
    }
    internal static string GetName(string id) => id != null && names.TryGetValue(id, out var n) ? n : null;

    internal static bool IsCustom(ColorChip chip) => chip != null && (IsCustom(chip.ProductId) || chip.Tag?.TryCast<CosmeticData>() is { } item && IsCustom(item.ProductId));

    internal static IEnumerator Empty()
    {
        yield break;
    }
}

// CustomHats.Apply から別の Harmony で当てる (クラスに [HarmonyPatch] を付けないので、main の PatchAll には拾われない)
public static class CustomHatPatches
{
    [HarmonyPatch(typeof(HatsTab), nameof(HatsTab.OnEnable)), HarmonyPostfix]
    static void HatsTabOpenPostfix(HatsTab __instance) => CosmeticSections.Build(__instance, "CosmeticHat", CustomHats.IsCustom);

    [HarmonyPatch(typeof(HatsTab), nameof(HatsTab.Update)), HarmonyPostfix]
    static void HatsTabUpdatePostfix(HatsTab __instance) => CosmeticSections.Tick(__instance);

    [HarmonyPatch(typeof(HatManager), nameof(HatManager.GetHatById)), HarmonyPrefix]
    static void GetHatByIdPrefix(HatManager __instance) => CustomHats.Register(__instance);

    [HarmonyPatch(typeof(HatManager), nameof(HatManager.GetUnlockedHats)), HarmonyPrefix]
    static void GetUnlockedHatsPrefix(HatManager __instance) => CustomHats.Register(__instance);

    [HarmonyPatch(typeof(HatManager), nameof(HatManager.CheckValidCosmetic)), HarmonyPrefix]
    static void CheckValidCosmeticPrefix(HatManager __instance) => CustomHats.Register(__instance);

    [HarmonyPatch(typeof(CosmeticsCache), nameof(CosmeticsCache.GetHat)), HarmonyPrefix]
    static bool CacheGetHatPrefix(string id, ref HatViewData __result)
    {
        if (!CustomHats.TryGetView(id, out var view)) return true;
        __result = view;
        return false;
    }

    // 会議や結果画面の前に全員の見た目を読み込む処理。オリジナルの帽子は読み込むものが無いので飛ばす
    [HarmonyPatch(typeof(CosmeticsCache), nameof(CosmeticsCache.CoAddHat)), HarmonyPrefix]
    static bool CacheCoAddHatPrefix(string id, ref Il2CppSystem.Collections.IEnumerator __result)
    {
        if (!CustomHats.IsCustom(id)) return true;
        __result = CustomHats.Empty().WrapToIl2Cpp();
        return false;
    }

    [HarmonyPatch(typeof(CosmeticData), nameof(CosmeticData.GetItemName)), HarmonyPostfix]
    static void GetItemNamePostfix(CosmeticData __instance, ref string __result)
    {
        var name = CustomHats.GetName(__instance.ProductId);
        if (name != null) __result = name;
    }

    [HarmonyPatch(typeof(CosmeticData), nameof(CosmeticData.SetPreview)), HarmonyPrefix]
    static bool SetPreviewPrefix(CosmeticData __instance, SpriteRenderer renderer, int color)
    {
        if (!CustomHats.TryGetView(__instance.ProductId, out var view)) return true;
        if (renderer == null) return false;
        renderer.sprite = view.MainImage;
        if (view.MatchPlayerColor && HatManager.InstanceExists)
        {
            renderer.sharedMaterial = HatManager.Instance.PlayerMaterial;
            PlayerMaterial.SetColors(color, renderer);
        }
        return false;
    }

    [HarmonyPatch(typeof(HatData), nameof(HatData.CoLoadIcon)), HarmonyPrefix]
    static bool CoLoadIconPrefix(HatData __instance, Il2CppSystem.Action<Sprite, AddressableAsset> onLoaded, ref Il2CppSystem.Collections.IEnumerator __result)
    {
        if (!CustomHats.TryGetView(__instance, out var view)) return true;
        onLoaded?.Invoke(view.MainImage, null);
        __result = CustomHats.Empty().WrapToIl2Cpp();
        return false;
    }

    [HarmonyPatch(typeof(HatParent), nameof(HatParent.IsLoaded), MethodType.Getter), HarmonyPostfix]
    static void IsLoadedPostfix(HatParent __instance, ref bool __result)
    {
        if (!__result && CustomHats.TryGetView(__instance, out _)) __result = true;
    }

    static void ShowCustom(HatParent parent, HatData hat, int color)
    {
        try { parent.UnloadAsset(); } catch { }
        parent.Hat = hat;
        parent.viewAsset = null;
        parent.PopulateFromViewData();
        parent.SetMaterialColor(color);
    }

    [HarmonyPatch(typeof(HatParent), nameof(HatParent.SetHat), typeof(string), typeof(int)), HarmonyPrefix]
    static bool SetHatByIdPrefix(HatParent __instance, string hatId, int color)
    {
        if (!CustomHats.IsCustom(hatId) || !HatManager.InstanceExists) return true;
        var hat = HatManager.Instance.GetHatById(hatId);
        if (hat == null) return true;
        ShowCustom(__instance, hat, color);
        return false;
    }

    [HarmonyPatch(typeof(HatParent), nameof(HatParent.SetHat), typeof(HatData), typeof(int)), HarmonyPrefix]
    static bool SetHatDataPrefix(HatParent __instance, HatData hat, int color)
    {
        if (!CustomHats.TryGetView(hat, out _)) return true;
        ShowCustom(__instance, hat, color);
        return false;
    }

    [HarmonyPatch(typeof(HatParent), nameof(HatParent.SetHat), typeof(int)), HarmonyPrefix]
    static bool SetHatColorPrefix(HatParent __instance, int color)
    {
        if (!CustomHats.TryGetView(__instance, out _)) return true;
        __instance.viewAsset = null;
        __instance.PopulateFromViewData();
        __instance.SetMaterialColor(color);
        return false;
    }

    [HarmonyPatch(typeof(HatParent), nameof(HatParent.SetIdleAnim)), HarmonyPrefix]
    static bool SetIdleAnimPrefix(HatParent __instance, int colorId)
    {
        if (!CustomHats.TryGetView(__instance, out _)) return true;
        __instance.viewAsset = null;
        __instance.PopulateFromViewData();
        __instance.SetMaterialColor(colorId);
        return false;
    }

    [HarmonyPatch(typeof(HatParent), nameof(HatParent.SetFloorAnim)), HarmonyPrefix]
    static bool SetFloorAnimPrefix(HatParent __instance)
    {
        if (!CustomHats.TryGetView(__instance, out var view)) return true;
        __instance.BackLayer.enabled = false;
        __instance.FrontLayer.enabled = true;
        __instance.FrontLayer.sprite = view.FloorImage;
        return false;
    }

    [HarmonyPatch(typeof(HatParent), nameof(HatParent.SetClimbAnim)), HarmonyPrefix]
    static bool SetClimbAnimPrefix(HatParent __instance)
    {
        if (!CustomHats.TryGetView(__instance, out var view)) return true;
        if (!__instance.options.ShowForClimb) return false;
        __instance.BackLayer.enabled = false;
        __instance.FrontLayer.enabled = view.ClimbImage != null;
        __instance.FrontLayer.sprite = view.ClimbImage;
        return false;
    }

    [HarmonyPatch(typeof(HatParent), nameof(HatParent.PopulateFromViewData)), HarmonyPrefix]
    static bool PopulateFromViewDataPrefix(HatParent __instance)
    {
        if (!CustomHats.TryGetView(__instance, out var view)) return true;
        __instance.UpdateMaterial();
        var sync = __instance.SpriteSyncNode ? __instance.SpriteSyncNode : __instance.GetComponent<SpriteAnimNodeSync>();
        if (sync) sync.NodeId = __instance.Hat.NoBounce ? 1 : 0;
        if (__instance.Hat.InFront)
        {
            __instance.BackLayer.enabled = false;
            __instance.FrontLayer.enabled = true;
            __instance.FrontLayer.sprite = view.MainImage;
        }
        else if (view.BackImage)
        {
            __instance.BackLayer.enabled = true;
            __instance.FrontLayer.enabled = true;
            __instance.BackLayer.sprite = view.BackImage;
            __instance.FrontLayer.sprite = view.MainImage;
        }
        else
        {
            __instance.BackLayer.enabled = true;
            __instance.FrontLayer.enabled = false;
            __instance.FrontLayer.sprite = null;
            __instance.BackLayer.sprite = view.MainImage;
        }
        if (__instance.HideHat())
        {
            __instance.FrontLayer.enabled = false;
            __instance.BackLayer.enabled = false;
        }
        return false;
    }

    [HarmonyPatch(typeof(HatParent), nameof(HatParent.UpdateMaterial)), HarmonyPrefix]
    static bool UpdateMaterialPrefix(HatParent __instance)
    {
        if (!CustomHats.TryGetView(__instance, out var view)) return true;
        // 本体の HatParent.UpdateMaterial と同じ決まり。チャットの吹き出しなどの枠の中では、はみ出した分を隠す材質を使う
        var shader = CustomHats.MaterialFor(__instance.matProperties.MaskType, view.MatchPlayerColor);
        __instance.FrontLayer.sharedMaterial = shader;
        if (__instance.BackLayer) __instance.BackLayer.sharedMaterial = shader;
        var props = __instance.matProperties;
        PlayerMaterial.SetColors(props.ColorId, __instance.FrontLayer);
        if (__instance.BackLayer) PlayerMaterial.SetColors(props.ColorId, __instance.BackLayer);
        __instance.FrontLayer.material.SetInt(PlayerMaterial.MaskLayer, props.MaskLayer);
        if (__instance.BackLayer) __instance.BackLayer.material.SetInt(PlayerMaterial.MaskLayer, props.MaskLayer);
        var mask = props.MaskType switch
        {
            PlayerMaterial.MaskType.SimpleUI => SpriteMaskInteraction.VisibleInsideMask,
            PlayerMaterial.MaskType.Exile => SpriteMaskInteraction.VisibleOutsideMask,
            _ => SpriteMaskInteraction.None,
        };
        __instance.FrontLayer.maskInteraction = mask;
        if (__instance.BackLayer) __instance.BackLayer.maskInteraction = mask;
        if (props.MaskLayer <= 0)
        {
            PlayerMaterial.SetMaskLayerBasedOnLocalPlayer(__instance.FrontLayer, props.IsLocalPlayer);
            if (__instance.BackLayer) PlayerMaterial.SetMaskLayerBasedOnLocalPlayer(__instance.BackLayer, props.IsLocalPlayer);
        }
        return false;
    }

    [HarmonyPatch(typeof(HatParent), nameof(HatParent.LateUpdate)), HarmonyPrefix]
    static bool LateUpdatePrefix(HatParent __instance)
    {
        if (!CustomHats.TryGetView(__instance, out var view)) return true;
        if (!__instance.Parent) return false;
        var front = __instance.FrontLayer.sprite;
        if (front != view.ClimbImage && front != view.FloorImage)
        {
            if ((__instance.Hat.InFront || view.BackImage) && view.LeftMainImage)
                __instance.FrontLayer.sprite = __instance.Parent.flipX ? view.LeftMainImage : view.MainImage;
            if (view.BackImage && view.LeftBackImage)
                __instance.BackLayer.sprite = __instance.Parent.flipX ? view.LeftBackImage : view.BackImage;
            else if (!view.BackImage && !__instance.Hat.InFront && view.LeftMainImage)
                __instance.BackLayer.sprite = __instance.Parent.flipX ? view.LeftMainImage : view.MainImage;
        }
        return false;
    }
}
