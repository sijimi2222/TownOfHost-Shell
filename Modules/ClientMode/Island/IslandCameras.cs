using System;
using HarmonyLib;
using UnityEngine;

namespace TownOfHost.Modules.Island;

// 監視カメラ。スケルドの4台をそのまま使い、付いている所と映す所だけを温泉街に合わせる。
// 誰かが見ている間に赤く光るのも、停電や通信も、元のゲームの仕組みのまま。
internal static class IslandCameras
{
    /// <summary>4台のカメラの絵を、決めた壁へ動かして見えるようにする</summary>
    internal static void Place(ShipStatus ship)
    {
        int index = 0;
        foreach (var room in ship.AllRooms)
        {
            if (room == null || room.survCamera == null) continue;
            var body = room.survCamera;
            if (index >= IslandMap.Cameras.Length) { body.gameObject.SetActive(false); continue; }
            Vector2 at = IslandMap.Cameras[index++].At;
            body.transform.position = new Vector3(at.x, at.y, body.transform.position.z);
            foreach (var renderer in body.GetComponentsInChildren<SpriteRenderer>(true)) renderer.enabled = true;
        }
        Logger.Info($"監視カメラ {index} 台を置きました", "Island");
    }

    /// <summary>画面を開いている間、映す場所を温泉街に合わせる。画面の順番は部屋の順番と同じ</summary>
    internal static void Aim(SurveillanceMinigame game)
    {
        if (!IslandStage.Active || game.textures == null) return;
        foreach (var camera in game.GetComponentsInChildren<Camera>(true))
        {
            if (camera == null || camera.targetTexture == null) continue;
            for (int i = 0; i < game.textures.Length && i < IslandMap.Cameras.Length; i++)
            {
                if (game.textures[i] == null || game.textures[i].Pointer != camera.targetTexture.Pointer) continue;
                Vector2 look = IslandMap.Cameras[i].Look;
                camera.transform.position = new Vector3(look.x, look.y, -20f);
                camera.nearClipPlane = 0.1f;
                camera.farClipPlane = 60f; // 床まで写す
            }
        }
    }
}

[HarmonyPatch(typeof(SurveillanceMinigame), nameof(SurveillanceMinigame.Update))]
internal static class IslandCameraPatch
{
    private static bool failed;
    public static void Prefix(SurveillanceMinigame __instance)
    {
        if (failed || !IslandStage.Active) return;
        try { IslandCameras.Aim(__instance); }
        catch (Exception e) { failed = true; Logger.Exception(e, "Island"); }
    }
}
