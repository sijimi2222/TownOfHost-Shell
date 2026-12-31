using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Unity.IL2CPP.Utils.Collections;
using HarmonyLib;
using Innersloth.Assets;
using UnityEngine;

namespace TownOfHost.Modules;

// オリジナルのバイザー (2026-12-27 から)。仕組みは CustomHats と同じで、MOD を入れた人同士でだけ見える。
// 公式のバイザーには触らない。帽子とは別の Harmony で当てるので、片方が失敗してももう片方は動く。
// 足すときは Resources/Cosmetics/Visors に 300x375 の PNG を置いて、Defs に1行足す。
public static class CustomVisors
{
    // Left: 左を向いたときの絵 (反転して表示されるので、文字だけ先に裏返しておく)
    sealed record VisorDef(string Id, string Name, string Resource, string Left = null);

    static readonly VisorDef[] Defs =
    {
        new("tohs_visor_hanetsuki", "羽根つきの墨", "hanetsuki.png"),
        new("tohs_visor_glasses2027", "2027メガネ", "glasses2027.png", Left: "glasses2027_left.png"),
        new("tohs_visor_nobirumochi", "のびるおもち", "nobirumochi.png"),
        new("tohs_visor_daruma", "だるま", "daruma.png"),
        new("tohs_visor_daikichi", "おみくじ 大吉", "daikichi.png", Left: "daikichi_left.png"),
        new("tohs_visor_kyo", "おみくじ 凶", "kyo.png", Left: "kyo_left.png"),
    };

    const string ResourcePrefix = "TownOfHost.Resources.Cosmetics.Visors.";
    static readonly Dictionary<string, VisorViewData> viewData = new();
    static readonly Dictionary<string, string> names = new();
    static bool enabled;
    static bool registered;
    static Harmony harmony;

    public static void Apply()
    {
        harmony = new Harmony(Main.PluginGuid + ".customvisors");
        try
        {
            harmony.PatchAll(typeof(CustomVisorPatches));
            enabled = true;
        }
        catch (Exception ex)
        {
            Logger.Error($"オリジナルのバイザーを無効にしました: {ex}", "CustomVisors");
            try { harmony.UnpatchSelf(); } catch { }
        }
    }

    internal static void Register(HatManager manager)
    {
        if (!enabled || registered || manager == null || manager.allVisors == null) return;
        registered = true;
        try
        {
            var list = manager.allVisors.ToList();
            foreach (var def in Defs)
            {
                if (list.Any(v => v != null && v.ProductId == def.Id)) continue;
                var sprite = CustomHats.LoadSprite(ResourcePrefix + def.Resource);
                if (sprite == null) continue;
                var view = ScriptableObject.CreateInstance<VisorViewData>();
                view.IdleFrame = sprite;
                view.FloorFrame = sprite;
                if (def.Left != null) view.LeftIdleFrame = CustomHats.LoadSprite(ResourcePrefix + def.Left);
                view.hideFlags |= HideFlags.HideAndDontSave | HideFlags.DontUnloadUnusedAsset;
                var visor = ScriptableObject.CreateInstance<VisorData>();
                visor.name = def.Name;
                visor.ProductId = def.Id;
                visor.ChipOffset = new Vector2(0f, 0.2f);
                visor.Free = true;
                visor.displayOrder = 99;
                visor.hideFlags |= HideFlags.HideAndDontSave | HideFlags.DontUnloadUnusedAsset;
                viewData[def.Id] = view;
                names[def.Id] = def.Name;
                list.Add(visor);
            }
            manager.allVisors = list.ToArray();
            Logger.Info($"オリジナルのバイザーを {viewData.Count} 個追加しました", "CustomVisors");
        }
        catch (Exception ex)
        {
            Logger.Error($"オリジナルのバイザーを追加できませんでした: {ex}", "CustomVisors");
        }
    }

    internal static bool TryGetView(string id, out VisorViewData view)
    {
        view = null;
        return id != null && viewData.TryGetValue(id, out view);
    }
    internal static bool TryGetView(VisorData visor, out VisorViewData view)
    {
        view = null;
        return visor != null && TryGetView(visor.ProductId, out view);
    }
    internal static bool TryGetView(VisorLayer layer, out VisorViewData view)
    {
        view = null;
        return layer != null && TryGetView(layer.visorData, out view);
    }
    internal static bool IsCustom(string id) => id != null && viewData.ContainsKey(id);
    internal static bool IsCustom(ColorChip chip) => chip != null && (IsCustom(chip.ProductId) || chip.Tag?.TryCast<CosmeticData>() is { } item && IsCustom(item.ProductId));
    internal static string GetName(string id) => id != null && names.TryGetValue(id, out var n) ? n : null;
}

// CustomVisors.Apply から別の Harmony で当てる (クラスに [HarmonyPatch] を付けないので、main の PatchAll には拾われない)
public static class CustomVisorPatches
{
    [HarmonyPatch(typeof(VisorsTab), nameof(VisorsTab.OnEnable)), HarmonyPostfix]
    static void VisorsTabOpenPostfix(VisorsTab __instance) => CosmeticSections.Build(__instance, "CosmeticVisor", CustomVisors.IsCustom);

    [HarmonyPatch(typeof(VisorsTab), nameof(VisorsTab.Update)), HarmonyPostfix]
    static void VisorsTabUpdatePostfix(VisorsTab __instance) => CosmeticSections.Tick(__instance);

    [HarmonyPatch(typeof(HatManager), nameof(HatManager.GetVisorById)), HarmonyPrefix]
    static void GetVisorByIdPrefix(HatManager __instance) => CustomVisors.Register(__instance);

    [HarmonyPatch(typeof(HatManager), nameof(HatManager.GetUnlockedVisors)), HarmonyPrefix]
    static void GetUnlockedVisorsPrefix(HatManager __instance) => CustomVisors.Register(__instance);

    [HarmonyPatch(typeof(HatManager), nameof(HatManager.CheckValidCosmetic)), HarmonyPrefix]
    static void CheckValidCosmeticPrefix(HatManager __instance) => CustomVisors.Register(__instance);

    [HarmonyPatch(typeof(CosmeticsCache), nameof(CosmeticsCache.GetVisor)), HarmonyPrefix]
    static bool CacheGetVisorPrefix(string id, ref VisorViewData __result)
    {
        if (!CustomVisors.TryGetView(id, out var view)) return true;
        __result = view;
        return false;
    }

    [HarmonyPatch(typeof(CosmeticsCache), nameof(CosmeticsCache.CoAddVisor)), HarmonyPrefix]
    static bool CacheCoAddVisorPrefix(string visorId, ref Il2CppSystem.Collections.IEnumerator __result)
    {
        if (!CustomVisors.IsCustom(visorId)) return true;
        __result = CustomHats.Empty().WrapToIl2Cpp();
        return false;
    }

    [HarmonyPatch(typeof(CosmeticData), nameof(CosmeticData.GetItemName)), HarmonyPostfix]
    static void GetItemNamePostfix(CosmeticData __instance, ref string __result)
    {
        var name = CustomVisors.GetName(__instance.ProductId);
        if (name != null) __result = name;
    }

    [HarmonyPatch(typeof(CosmeticData), nameof(CosmeticData.SetPreview)), HarmonyPrefix]
    static bool SetPreviewPrefix(CosmeticData __instance, SpriteRenderer renderer)
    {
        if (!CustomVisors.TryGetView(__instance.ProductId, out var view)) return true;
        if (renderer != null) renderer.sprite = view.IdleFrame;
        return false;
    }

    [HarmonyPatch(typeof(VisorData), nameof(VisorData.CoLoadIcon)), HarmonyPrefix]
    static bool CoLoadIconPrefix(VisorData __instance, Il2CppSystem.Action<Sprite, AddressableAsset> onLoaded, ref Il2CppSystem.Collections.IEnumerator __result)
    {
        if (!CustomVisors.TryGetView(__instance, out var view)) return true;
        onLoaded?.Invoke(view.IdleFrame, null);
        __result = CustomHats.Empty().WrapToIl2Cpp();
        return false;
    }

    [HarmonyPatch(typeof(VisorLayer), nameof(VisorLayer.IsLoaded), MethodType.Getter), HarmonyPostfix]
    static void IsLoadedPostfix(VisorLayer __instance, ref bool __result)
    {
        if (!__result && CustomVisors.TryGetView(__instance, out _)) __result = true;
    }

    static void ShowFrame(VisorLayer layer, VisorViewData view, bool flip)
    {
        if (layer.Image == null) return;
        layer.Image.flipX = flip;
        layer.Image.sprite = flip && view.LeftIdleFrame ? view.LeftIdleFrame : view.IdleFrame;
    }

    static void ShowCustom(VisorLayer layer, VisorData visor, int color)
    {
        try { layer.UnloadAsset(); } catch { }
        layer.visorData = visor;
        layer.viewAsset = null;
        layer.SetMaterialColor(color); // 色を覚えて、元の素材とマスクを当て直す
        layer.PopulateFromViewData();
    }

    [HarmonyPatch(typeof(VisorLayer), nameof(VisorLayer.SetVisor), typeof(string), typeof(int)), HarmonyPrefix]
    static bool SetVisorByIdPrefix(VisorLayer __instance, string visorId, int colorId)
    {
        if (!HatManager.InstanceExists) return true;
        CustomVisors.Register(HatManager.Instance);
        if (!CustomVisors.IsCustom(visorId)) return true;
        var visor = HatManager.Instance.GetVisorById(visorId);
        if (visor == null) return true;
        ShowCustom(__instance, visor, colorId);
        return false;
    }

    [HarmonyPatch(typeof(VisorLayer), nameof(VisorLayer.SetVisor), typeof(VisorData), typeof(int)), HarmonyPrefix]
    static bool SetVisorDataPrefix(VisorLayer __instance, VisorData data, int color)
    {
        if (!CustomVisors.TryGetView(data, out _)) return true;
        ShowCustom(__instance, data, color);
        return false;
    }

    [HarmonyPatch(typeof(VisorLayer), nameof(VisorLayer.PopulateFromViewData)), HarmonyPrefix]
    static bool PopulateFromViewDataPrefix(VisorLayer __instance)
    {
        if (!CustomVisors.TryGetView(__instance, out var view)) return true;
        __instance.UpdateMaterial();
        var position = __instance.transform.localPosition;
        __instance.transform.localPosition = new Vector3(position.x, position.y, __instance.DesiredLocalZPosition);
        if (__instance.Image != null) ShowFrame(__instance, view, __instance.Image.flipX);
        return false;
    }

    [HarmonyPatch(typeof(VisorLayer), nameof(VisorLayer.SetFlipX)), HarmonyPrefix]
    static bool SetFlipXPrefix(VisorLayer __instance, bool flipX)
    {
        if (!CustomVisors.TryGetView(__instance, out var view)) return true;
        ShowFrame(__instance, view, flipX);
        return false;
    }

    [HarmonyPatch(typeof(VisorLayer), nameof(VisorLayer.SetFloorAnim)), HarmonyPrefix]
    static bool SetFloorAnimPrefix(VisorLayer __instance)
    {
        if (!CustomVisors.TryGetView(__instance, out var view)) return true;
        if (__instance.Image != null) __instance.Image.sprite = view.FloorFrame;
        return false;
    }

    // はしごでは後ろ姿になるので、顔に着ける物は見せない
    [HarmonyPatch(typeof(VisorLayer), nameof(VisorLayer.SetClimbAnim)), HarmonyPrefix]
    static bool SetClimbAnimPrefix(VisorLayer __instance)
    {
        if (!CustomVisors.TryGetView(__instance, out var view)) return true;
        if (__instance.Image != null) __instance.Image.sprite = view.ClimbFrame;
        return false;
    }
}
