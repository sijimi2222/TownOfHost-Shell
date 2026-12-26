using System.Collections.Generic;
using System.Linq;
using AmongUs.GameOptions;
using Hazel;
using TownOfHost.Modules;
using TownOfHost.Roles.Core;
using TownOfHost.Roles.Core.Interfaces;
using UnityEngine;

namespace TownOfHost.Roles.Impostor;

public sealed class Destroyer : RoleBase, IKiller
{
    public static readonly SimpleRoleInfo RoleInfo =
        SimpleRoleInfo.Create(
            typeof(Destroyer),
            player => new Destroyer(player),
            CustomRoles.Destroyer,
            () => RoleTypes.Impostor,
            CustomRoleTypes.Impostor,
            39991,
            SetupOptionItem,
            "Ds",
            "#ff1919",
            (0, 8),
            from: From.NebulaontheShip
        );

    // ===== 設定 =====

    static OptionItem OptKillCooldown;
    static OptionItem OptShowKillFlash;
    
    static OptionItem OptCrushTime;
    static OverrideKilldistance KillDistanceOption;

    // ===== 押し潰し中の状態 =====

    private PlayerControl crushTarget;
    private float destroyerOldSpeed;
    private float targetOldSpeed;
    private bool isCrushing;
    private int crushGeneration;
    private readonly List<GameObject> crushMarks = new();
    private readonly List<DestroyerCrushMark> marks = new();
    private Vector2 crushPosition;
    

    public Destroyer(PlayerControl player)
        : base(RoleInfo, player)
    {
        CustomRoleManager.MarkOthers.Add(GetMarkOthers);
        CustomRoleManager.OnFixedUpdateOthers.Add(CleanupInvalidCrush);
    }

    public float CalculateKillCooldown()
    {
        return OptKillCooldown.GetFloat();
    }

    public bool CanUseSabotageButton() => true;

    

    
        public void OnCheckMurderAsKiller(MurderInfo info)
    {
        if (isCrushing || GameStates.CalledMeeting || !GameStates.IsInTask)
        {
            info.DoKill = false;
            return;
        }

        if (!Is(info.AttemptKiller) || info.IsSuicide)
            return;

        info.DoKill = false;

        var (_, target) = info.AttemptTuple;

        if (target == null)
            return;

        LockPlayers(target);
        int generation = crushGeneration;

        

        _ = new LateTask(() =>
        {
            if (!isCrushing || generation != crushGeneration)
                return;

            if (!CanContinueCrush())
            {
                UnlockPlayers();
                return;
            }

            var target = crushTarget;

            // キルする前に固定を解除する
            UnlockPlayers();

            // 押し潰し成功
            Player.RpcMurderPlayerV2(target);

            // 押し潰された人の色でマークを置く
            var markPos = target.GetTruePosition();
            byte markColorId = (byte)target.Data.DefaultOutfit.ColorId;
            // キルと同時に通報された時は、会議に残ってしまうので置かない
            if (GameStates.IsInTask && !GameStates.CalledMeeting) marks.Add(new DestroyerCrushMark(markPos, markColorId));

            // 全員にキルフラッシュ
            if (OptShowKillFlash.GetBool())
            {
                Utils.AllPlayerKillFlash();
            }

            CreateCrushMark(target);

            if (ReportDeadBodyPatch.IgnoreBodyids != null)
                ReportDeadBodyPatch.IgnoreBodyids[target.PlayerId] = true;

            

        },
OptCrushTime.GetFloat(),
"Destroyer.Crush");
    }
    private void SendCrushRpc(bool crushing, byte targetId)
    {
        using var sender = CreateSender();
        sender.Writer.Write(crushing);
        sender.Writer.Write(targetId);
    }

    public override bool GetTemporaryName(
    ref string name,
    ref bool NoMarker,
    bool isForMeeting,
    PlayerControl seer,
    PlayerControl seen = null)
    {
        seen ??= seer;

        if (isForMeeting)
            return false;

        if (!isCrushing || !CanContinueCrush())
            return false;

        if (seen.PlayerId != crushTarget.PlayerId)
            return false;

        string destroyerColor =
            "#" + ColorUtility.ToHtmlStringRGB(
                Palette.PlayerColors[Player.Data.DefaultOutfit.ColorId]);

        name =
            $"<line-height=1200%>\n" +
            $"<size=500%><color={destroyerColor}>■</color></size>\n" +
            $"</line-height>" +
            name;

        NoMarker = true;
        return true;
    }

    public static string GetMarkOthers(
    PlayerControl seer,
    PlayerControl seen = null,
    bool isForMeeting = false)
    {
        seen ??= seer;

        if (isForMeeting)
            return "";

        var destroyer = PlayerCatch.AllPlayerControls
            .FirstOrDefault(p => p.GetRoleClass() is Destroyer d && d.isCrushing && d.CanContinueCrush() && d.crushTarget?.PlayerId == seen.PlayerId);

        if (destroyer == null)
            return "";

        string color =
            "#" + ColorUtility.ToHtmlStringRGB(
                Palette.PlayerColors[destroyer.Data.DefaultOutfit.ColorId]);

        return $"<color={color}>■</color>";
    }

    
    
    private void LockPlayers(PlayerControl target)
    {
        if (target == null)
            return;

        crushTarget = target;
        isCrushing = true;
        crushGeneration++;
        crushPosition = target.GetTruePosition();

        
        if (Main.AllPlayerSpeed.TryGetValue(Player.PlayerId, out var mySpeed))
            destroyerOldSpeed = mySpeed;
        else
            destroyerOldSpeed = Main.RealOptionsData.GetFloat(FloatOptionNames.PlayerSpeedMod);

        if (Main.AllPlayerSpeed.TryGetValue(target.PlayerId, out var tSpeed))
            targetOldSpeed = tSpeed;
        else
            targetOldSpeed = Main.RealOptionsData.GetFloat(FloatOptionNames.PlayerSpeedMod);

        Main.AllPlayerSpeed[Player.PlayerId] = 0.0001f;
        Main.AllPlayerSpeed[target.PlayerId] = 0.0001f;

        Player.MarkDirtySettings();
        target.MarkDirtySettings();
        SendCrushRpc(true, target.PlayerId);
        UtilsOption.MarkEveryoneDirtySettings();
        UtilsNotifyRoles.NotifyRoles();
    }

    private void CreateCrushMark(PlayerControl target)
    {
        

        if (target == null)
            return;

        try
        {
            var obj = new GameObject($"DestroyerCrushMark_{target.PlayerId}");
            obj.transform.position = new Vector3(
                crushPosition.x,
                crushPosition.y,
                1000f
            );
            obj.layer = 5;

            var sr = obj.AddComponent<SpriteRenderer>();

            var tex = new Texture2D(8, 8);
            var pixels = new Color[64];

            var playerColor =
                Palette.PlayerColors[target.Data.DefaultOutfit.ColorId];

            for (int i = 0; i < pixels.Length; i++)
                pixels[i] = playerColor;

            tex.SetPixels(pixels);
            tex.Apply();

            sr.sprite = Sprite.Create(
                tex,
                new Rect(0, 0, 8, 8),
                new Vector2(0.5f, 0.5f),
                100f
            );

            obj.transform.localScale = Vector3.one * 0.25f;

            crushMarks.Add(obj);
        }
        catch (System.Exception e)
        {
            Logger.Error(e.ToString(), "Destroyer.CrushMark");
        }
    }

    private void ClearCrushMarks()
    {
        foreach (var obj in crushMarks)
        {
            if (obj != null)
                UnityEngine.Object.Destroy(obj);
        }

        crushMarks.Clear();
    }

    // 会議が始まる前に跡を消す。跡はダミーのプレイヤーなので、残したまま会議に入ると
    // MOD を入れていない人の会議画面が開かなくなる (ヴァンパイアの血痕と同じ)。
    // クライアントモードの跡はただの絵なので、会議の後もそのまま残す
    private void RemoveMarks() => marks.RemoveAll(mark => mark.RemoveBody());

    public override void OnMurderPlayerAsTarget(MurderInfo info)
    {
        if (isCrushing)
            UnlockPlayers();
    }

    public override void OnReportDeadBody(PlayerControl reporter, NetworkedPlayerInfo target)
    {
        RemoveMarks();
        // Release both players before the meeting settings and names are sent.
        UnlockPlayers();
    }

    public override void OnStartMeeting()
    {
        RemoveMarks();
        ClearCrushMarks();

        if (isCrushing)
            UnlockPlayers();
    }

    private bool CanContinueCrush() => GameStates.IsInTask && !GameStates.CalledMeeting
        && Player != null && Player.Data != null && !Player.Data.Disconnected && Player.IsAlive()
        && crushTarget != null && crushTarget.Data != null && !crushTarget.Data.Disconnected && crushTarget.IsAlive();

    public static bool HasCrushNameColor(PlayerControl target, bool isMeeting) => !isMeeting
        && GameStates.IsInTask && !GameStates.CalledMeeting
        && CustomRoleManager.AllActiveRoles.Values.OfType<Destroyer>().Any(role =>
            role.isCrushing && role.CanContinueCrush()
            && (role.Player == target || role.crushTarget == target));

    public override void ReceiveRPC(MessageReader reader)
    {
        isCrushing = reader.ReadBoolean();
        byte targetId = reader.ReadByte();
        crushTarget = isCrushing ? PlayerCatch.GetPlayerById(targetId) : null;
    }

    private void CleanupInvalidCrush(PlayerControl player)
    {
        if (AmongUsClient.Instance.AmHost && isCrushing && !CanContinueCrush())
            UnlockPlayers();
    }

    public override void OnDestroy()
    {
        RemoveMarks();
        CustomRoleManager.OnFixedUpdateOthers.Remove(CleanupInvalidCrush);
        UnlockPlayers();
        ClearCrushMarks();
    }

    private void UnlockPlayers()
    {
        if (!isCrushing) return;
        var target = crushTarget;
        isCrushing = false;
        crushTarget = null;
        crushGeneration++; // Invalidate delayed work belonging to this crush.

        if (AmongUsClient.Instance == null || !AmongUsClient.Instance.AmHost) return;
        if (Player != null)
        {
            Main.AllPlayerSpeed[Player.PlayerId] = destroyerOldSpeed;
            if (GameStates.InGame) Player.MarkDirtySettings();
        }
        if (target != null)
        {
            Main.AllPlayerSpeed[target.PlayerId] = targetOldSpeed;
            if (GameStates.InGame) target.MarkDirtySettings();
        }
        if (GameStates.InGame && !GameStates.IsEnded && Player != null)
        {
            SendCrushRpc(false, target != null ? target.PlayerId : byte.MaxValue);
            if (GameStates.IsInTask && !GameStates.CalledMeeting)
                UtilsNotifyRoles.NotifyRoles(NoCache: true);
        }
    }
    // This cooldown stops at its bounds; other numeric options retain their wrap behavior.
    private sealed class DestroyerCooldownRule : FloatValueRule
    {
        public DestroyerCooldownRule() : base(20f, 50f, 1f) { }
        public override int RepeatIndex(int value)
            => System.Math.Clamp(value, 0, (int)((MaxValue - MinValue) / Step));
    }
    private static void SetupOptionItem()
    {
        OptKillCooldown = FloatOptionItem.Create(
    RoleInfo,
    10,
    GeneralOption.KillCooldown,
    new DestroyerCooldownRule(),
    40f,
    false
).SetValueFormat(OptionFormat.Seconds)
 .SetOptionName(() => "キルクール");

        OptShowKillFlash = BooleanOptionItem.Create(
    RoleInfo,
    11,
    GeneralOption.TaskAwakening,
    true,
    false
).SetOptionName(() => "押し潰しが成功した場合キルフラッシュを鳴らす");

        OverrideKilldistance.Create(RoleInfo, 12);

        OptCrushTime = FloatOptionItem.Create(
    RoleInfo,
    13,
    GeneralOption.TaskAwakening,
    new(3f, 15f, 1f),
    5f,
    false
).SetValueFormat(OptionFormat.Seconds)
 .SetOptionName(() => "押し潰すのに必要な時間");


    }

    private sealed class DestroyerCrushMark : CustomNetObject
    {
        private readonly Vector2 _pos;
        private readonly byte _colorId;

        public DestroyerCrushMark(Vector2 position, byte colorId)
        {
            _pos = position;
            _colorId = colorId;
            CreateNetObject(position);
        }

        /// <summary>ダミーの体で出している跡だけ消す。消したら true</summary>
        public bool RemoveBody()
        {
            if (Drawn) return false;
            Despawn();
            return true;
        }

        protected override bool ClientDrawn => true;

        protected override void OnDrawn() => DrawAt(new(ClientArt.Crush, 1.5f, Color: ClientLook.Player(_colorId)), _pos);

        protected override void OnCreated()
        {
            if (PlayerControl == null)
                return;

            PlayerControl.RpcSetColor(_colorId);
            PlayerControl.RawSetColor(_colorId);

            try
            {
                PlayerControl.cosmetics.currentBodySprite.BodySprite.color = Color.clear;
            }
            catch { }

            PlayerControl.cosmetics.colorBlindText.color = Color.clear;

            PlayerControl.RpcSetHat("");
            PlayerControl.RpcSetSkin("");
            PlayerControl.RpcSetVisor("");
            PlayerControl.RpcSetPet("");

            string markColor =
    "#" + ColorUtility.ToHtmlStringRGB(Palette.PlayerColors[_colorId]);

            SetName(
    $"<voffset=-3.5em><size=720%><color={markColor}>●</color></size></voffset>"
);
            SnapToPosition(_pos);


        }
    }
}
