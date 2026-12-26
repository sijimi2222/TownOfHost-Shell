using System.Collections.Generic;
using System.Linq;
using System.Text;
using AmongUs.GameOptions;
using Hazel;
using UnityEngine;
using TownOfHost.Modules;
using TownOfHost.Patches;
using TownOfHost.Roles.Core;
using TownOfHost.Roles.Core.Interfaces;
using TownOfHost.Roles.Crewmate;

namespace TownOfHost.Roles.Neutral;

// スノーボーラー(Shellオリジナル): タスクをするたびに雪玉を1個もらい、ばれないように他の人へ当てていく。
// 同じ人への1回目は足止め、2回目でキル。ジャッカルと同じく、生き残って人数で上回れば単独勝利。
// タスクとボタンは同時に持てないため、ペットボタンで「タスクモード」と「雪玉モード」を切り替える。
// 当て方は設定で選ぶ: キルボタンで近くの人に当てる / ファントムボタンで雪玉を投げる。
public sealed class Snowballer : RoleBase, ILNKiller, IUsePhantomButton
{
    public static readonly SimpleRoleInfo RoleInfo =
        SimpleRoleInfo.Create(
            typeof(Snowballer),
            player => new Snowballer(player),
            CustomRoles.Snowballer,
            () => RoleTypes.Crewmate,
            CustomRoleTypes.Neutral,
            1002200,
            SetupOptionItem,
            "snb",
            "#9fd8ff",
            (0, -15),
            true,
            countType: CountTypes.Snowballer,
            from: From.TownOfHost_Shell,
            isNewRole: true
        );

    public Snowballer(PlayerControl player) : base(RoleInfo, player, () => HasTask.ForRecompute)
    {
        taskMode = true;
        snowballs = 0;
        facing = 1f;
    }

    static OptionItem OptionStyle, OptionCooldown, OptionMaxSnowballs, OptionFreezeTime, OptionMeetingMark, OptionThrowSpeed;
    enum OptionName
    {
        SnowballerStyle, SnowballerCooldown, SnowballerMaxSnowballs, SnowballerFreezeTime,
        SnowballerMeetingMark, SnowballerThrowSpeed
    }
    // 設定の選択肢(翻訳キー)。並び順は保存値なので変えない
    enum ThrowStyle { SnowballerStyleTouch, SnowballerStyleThrow }

    static void SetupOptionItem()
    {
        OptionStyle = StringOptionItem.Create(RoleInfo, 10, OptionName.SnowballerStyle, EnumHelper.GetAllNames<ThrowStyle>(), 0, false);
        OptionCooldown = FloatOptionItem.Create(RoleInfo, 11, OptionName.SnowballerCooldown, new(0f, 60f, 2.5f), 15f, false)
            .SetValueFormat(OptionFormat.Seconds);
        OptionMaxSnowballs = IntegerOptionItem.Create(RoleInfo, 12, OptionName.SnowballerMaxSnowballs, new(1, 5, 1), 3, false)
            .SetValueFormat(OptionFormat.Pieces);
        OptionFreezeTime = FloatOptionItem.Create(RoleInfo, 13, OptionName.SnowballerFreezeTime, new(1f, 10f, 0.5f), 4f, false)
            .SetValueFormat(OptionFormat.Seconds);
        OptionMeetingMark = BooleanOptionItem.Create(RoleInfo, 14, OptionName.SnowballerMeetingMark, true, false);
        OptionThrowSpeed = FloatOptionItem.Create(RoleInfo, 15, OptionName.SnowballerThrowSpeed, new(2f, 20f, 0.5f), 12f, false)
            .SetValueFormat(OptionFormat.Multiplier);
        // 勝利優先度。無いと勝利条件を満たしても勝者が決まらず、毎フレーム判定が止まってサボタージュでも試合が終わらない
        SoloWinOption.Create(RoleInfo, 16, defo: 15);
        OverrideTasksData.Create(RoleInfo, 20);
    }

    /// <summary>1回当てられた(次に当てられたらキルされる)人</summary>
    public static readonly HashSet<byte> HitOnce = new();
    // 足止め中の人の、足止め前の速さ。足止めが重なっても元の速さに戻せるようにする
    static readonly Dictionary<byte, float> FrozenSpeed = new();
    static readonly Dictionary<byte, int> FreezeToken = new();
    // 凍った人の名前の上に出すメッセージ
    static readonly Dictionary<byte, FreezeLabel> FrozenLabels = new();

    static void ClearFreezeLabels()
    {
        foreach (var label in FrozenLabels.Values) label.Despawn();
        FrozenLabels.Clear();
    }
    const string Mark = "<#9fd8ff>＊</color>";

    bool taskMode;
    int snowballs;
    float facing; // 右: +1 / 左: -1
    Vector2? lastPosition;
    SnowballShot shot;
    // 狙っている間(Novaと同じ: 1回目で構え、歩こうとした向きへ照準が回り、2回目で投げる)
    bool aiming;
    float aimAngle;
    float aimTarget;
    float aimUntil;
    float ignoreAimUntil;
    Vector2 aimHome;
    Vector2 lastAimPos;
    float savedSpeed = -1f;
    const float AimSpeed = 0.15f;
    const float AimDeadZone = 0.01f;
    const float AimLeash = 0.25f;
    const float AimTurnSpeed = 270f;
    const float AimMaxTime = 6f; // 構えたまま押さなかったら自動で投げる
    // Novaのビームと同じ射程(マップの端から端まで、壁は抜ける)
    static float ThrowRange => Main.NormalOptions?.MapId == (byte)MapNames.Airship ? 70f : 50f;

    static bool ThrowsByButton => OptionStyle.GetValue() == (int)ThrowStyle.SnowballerStyleThrow;
    static int MaxSnowballs => OptionMaxSnowballs.GetInt();

    public override void Add()
    {
        taskMode = true;
        snowballs = 0;
        HitOnce.Clear();
        FrozenSpeed.Clear();
        FreezeToken.Clear();
        FrozenLabels.Clear();
        PetActionManager.Register(Player.PlayerId, OnPetUsed);
        CustomRoleManager.MarkOthers.Add(GetMarkOthers);
    }

    public override void OnDestroy()
    {
        PetActionManager.Unregister(Player.PlayerId);
        CustomRoleManager.MarkOthers.Remove(GetMarkOthers);
        StopShot();
        ClearFreezeLabels();
    }

    // ===== モード切り替え(ペットボタン) =====

    void OnPetUsed()
    {
        if (!AmongUsClient.Instance.AmHost || !Player.IsAlive()) return;
        if (!GameStates.IsInTask || GameStates.CalledMeeting || GameStates.IsMeeting) return;
        SetMode(!taskMode);
    }

    void SetMode(bool toTask)
    {
        taskMode = toTask;
        StopShot(); // 構えている途中・飛んでいる雪玉は消す
        var clientId = Player.GetClientId();
        if (Player.IsAlive() && clientId != -1)
        {
            var throwRole = ThrowsByButton ? RoleTypes.Phantom : RoleTypes.Impostor;
            foreach (var pc in PlayerCatch.AllAlivePlayerControls)
            {
                var role = pc.GetCustomRole();
                // 雪玉モードの間、本人の画面ではインポスターを仲間に見せない
                if (role.IsImpostor())
                    SetRoleForSelf(pc, toTask ? role.GetRoleTypes() : RoleTypes.Scientist, clientId);
                if (Is(pc))
                    SetRoleForSelf(pc, toTask ? RoleTypes.Crewmate : throwRole, clientId);
            }
        }
        Player.MarkDirtySettings();
        if (!toTask)
        {
            if (ThrowsByButton)
                _ = new LateTask(() =>
                {
                    if (Player.IsAlive() && !taskMode) Player.RpcResetAbilityCooldown(Sync: true);
                }, 0.1f, "Snowballer.ThrowModeReset", true);
            else Player.SetKillCooldown(OptionCooldown.GetFloat(), delay: true);
        }
        UpdateLocalHud();
        SendRPC();
        UtilsNotifyRoles.NotifyRoles(OnlyMeName: true, SpecifySeer: Player);
    }

    void SetRoleForSelf(PlayerControl target, RoleTypes role, int clientId)
    {
        if (target == PlayerControl.LocalPlayer && Is(PlayerControl.LocalPlayer))
        {
            RoleManager.Instance.SetRole(PlayerControl.LocalPlayer, role);
            return;
        }
        target.RpcSetRoleDesync(role, clientId);
    }

    void UpdateLocalHud()
    {
        if (!Is(PlayerControl.LocalPlayer) || !HudManager.InstanceExists) return;
        var hud = HudManager.Instance;
        hud.SetHudActive(true);
        hud.KillButton.ToggleVisible(Player.CanUseKillButton());
        hud.ImpostorVentButton.ToggleVisible(Player.CanUseImpostorVentButton());
        hud.SabotageButton.ToggleVisible(Player.CanUseSabotageButton());
        CustomButtonHud.BottonHud();
    }

    public override bool CanTask() => taskMode;

    public override bool OnCompleteTask(uint taskid)
    {
        if (!AmongUsClient.Instance.AmHost || !Player.IsAlive()) return true;
        if (snowballs < MaxSnowballs)
        {
            snowballs++;
            SendRPC();
            UtilsNotifyRoles.NotifyRoles(OnlyMeName: true, SpecifySeer: Player);
        }
        return true;
    }

    public override void ApplyGameOptions(IGameOptions opt)
    {
        opt.SetVision(false);
        AURoleOptions.PhantomCooldown = OptionCooldown.GetFloat();
    }

    // ===== 当て方A: キルボタンで近くの人に当てる =====

    public float CalculateKillCooldown() => OptionCooldown.GetFloat();
    public bool CanUseKillButton() => Player.IsAlive() && !taskMode && !ThrowsByButton && snowballs > 0;
    public bool CanUseSabotageButton() => false;
    public bool CanUseImpostorVentButton() => false;

    public void OnCheckMurderAsKiller(MurderInfo info)
    {
        if (info.IsSuicide) return;
        var (killer, target) = info.AttemptTuple;
        if (taskMode || ThrowsByButton || snowballs <= 0)
        {
            info.DoKill = false;
            return;
        }
        snowballs--;
        if (HitOnce.Contains(target.PlayerId))
        {
            // 2回目: そのままキルする(死因は OnMurderPlayerAsKiller で雪玉にする)
            Logger.Info($"{target.GetNameWithRole().RemoveHtmlTags()} に2回目の雪玉", nameof(Snowballer));
            SendRPC();
            return;
        }
        info.DoKill = false;
        FirstHit(target);
        killer.SetKillCooldown();
    }

    public void OnMurderPlayerAsKiller(MurderInfo info)
    {
        var target = info.AttemptTarget;
        if (info.IsSuicide || target == null || target.IsAlive()) return;
        var state = PlayerState.GetByPlayerId(target.PlayerId);
        if (state != null) state.DeathReason = CustomDeathReason.Snowball;
        HitOnce.Remove(target.PlayerId);
        SendRPC();
    }

    // ===== 当て方B: ファントムボタンで雪玉を投げる =====

    public override bool CanUseAbilityButton() => Player.IsAlive() && !taskMode && ThrowsByButton && snowballs > 0;
    bool IUsePhantomButton.IsPhantomRole => !taskMode && ThrowsByButton;

    void IUsePhantomButton.OnClick(ref bool AdjustKillCooldown, ref bool? ResetCooldown)
    {
        AdjustKillCooldown = true;
        // 構えている間にもう一度押せるように、構えた時はクールダウンを入れない
        ResetCooldown = false;
        if (!AmongUsClient.Instance.AmHost || !Player.IsAlive() || taskMode || !ThrowsByButton || snowballs <= 0) return;
        if (aiming)
        {
            if (Throw()) ResetCooldown = true;
            return;
        }
        if (shot is { IsRunning: true }) return; // 1個ずつ
        if (Player.inVent || Player.onLadder || Player.inMovingPlat) return;
        StartAim();
    }

    void StartAim()
    {
        aiming = true;
        aimAngle = aimTarget = facing > 0f ? 0f : 180f;
        aimHome = Player.transform.position;
        lastAimPos = aimHome;
        ignoreAimUntil = 0f;
        aimUntil = Time.time + AimMaxTime;
        SetSpeed(AimSpeed);
        var foot = Player.GetTruePosition();
        var body = (Vector2)Player.transform.position - foot;
        shot = new SnowballShot(foot, body, AimDir, OptionThrowSpeed.GetFloat(), ThrowRange);
        Logger.Info($"{Player.GetNameWithRole().RemoveHtmlTags()} が雪玉を構えた", nameof(Snowballer));
    }

    Vector2 AimDir => new(Mathf.Cos(aimAngle * Mathf.Deg2Rad), Mathf.Sin(aimAngle * Mathf.Deg2Rad));

    // 投げる。雪玉の見た目がまだできていなければ投げない(もう一度押してもらう)
    bool Throw()
    {
        if (shot == null || !shot.Ready) return false;
        if (ClientAim.TryGet(Player, out var aim)) aimAngle = aimTarget = ClientAim.Degrees(aim);
        aiming = false;
        RestoreSpeed();
        snowballs--;
        shot.Launch(AimDir);
        Logger.Info($"{Player.GetNameWithRole().RemoveHtmlTags()} が雪玉を投げた 角度={Mathf.RoundToInt(aimAngle)} 残り{snowballs}個", nameof(Snowballer));
        SendRPC();
        UtilsNotifyRoles.NotifyRoles(OnlyMeName: true, SpecifySeer: Player);
        return true;
    }

    // 歩こうとした向きを読み、照準をその向きへ回す。はじめの場所から離れすぎたら戻す(Novaと同じ)
    void ReadAim()
    {
        var pos = (Vector2)Player.transform.position;
        if (Time.time < ignoreAimUntil)
        {
            lastAimPos = pos;
            return;
        }
        var delta = pos - lastAimPos;
        if (delta.magnitude >= AimDeadZone)
        {
            lastAimPos = pos;
            aimTarget = Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg;
            aimAngle = Mathf.DeltaAngle(0f, Mathf.MoveTowardsAngle(aimAngle, aimTarget, AimTurnSpeed * Time.fixedDeltaTime));
        }
        if (Vector2.Distance(pos, aimHome) > AimLeash)
        {
            Player.RpcSnapToForced(aimHome);
            lastAimPos = aimHome;
            ignoreAimUntil = Time.time + 0.25f;
        }
    }

    // 構えている間はほぼ止める(歩こうとした向きだけ読めるくらい)
    void SetSpeed(float speed)
    {
        if (savedSpeed < 0f) savedSpeed = Main.AllPlayerSpeed.TryGetValue(Player.PlayerId, out var old) ? old : 1f;
        Main.AllPlayerSpeed[Player.PlayerId] = speed;
        Player.MarkDirtySettings();
    }

    void RestoreSpeed()
    {
        if (savedSpeed < 0f) return;
        var restore = savedSpeed;
        savedSpeed = -1f;
        // 構えている間に足止めされていたら、足止めの方で戻すので触らない
        if (FrozenSpeed.ContainsKey(Player.PlayerId))
        {
            FrozenSpeed[Player.PlayerId] = restore;
            return;
        }
        Main.AllPlayerSpeed[Player.PlayerId] = restore;
        Player.MarkDirtySettings();
    }

    public override void OnFixedUpdate(PlayerControl player)
    {
        if (!AmongUsClient.Instance.AmHost || player.PlayerId != Player.PlayerId) return;

        // 最後に歩いた左右の向きを覚える(上下だけの移動や停止中は前の向きのまま)
        var now = Player.GetTruePosition();
        if (lastPosition is Vector2 last)
        {
            var dx = now.x - last.x;
            if (Mathf.Abs(dx) > 0.01f) facing = Mathf.Sign(dx);
        }
        lastPosition = now;

        if (shot == null) return;
        if (!GameStates.IsInTask || GameStates.IsMeeting || GameStates.CalledMeeting || ExileController.Instance != null || !Player.IsAlive())
        {
            StopShot();
            return;
        }
        if (aiming)
        {
            ReadAim();
            // クライアントモード: 歩く代わりに、マウスや指の向きへすぐ向ける
            ClientAim.Want(Player, AimStyle.Guide);
            if (ClientAim.TryGet(Player, out var aim)) aimAngle = aimTarget = ClientAim.Degrees(aim);
            shot.Aim(Player.GetTruePosition(), AimDir);
            if (Time.time >= aimUntil && shot.Ready) Throw();
        }
        if (!shot.Tick(Time.fixedDeltaTime))
        {
            StopShot();
            return;
        }
        if (!shot.IsFlying) return;
        foreach (var pc in PlayerCatch.AllAlivePlayerControls.ToArray())
        {
            if (pc == null || pc.PlayerId == Player.PlayerId || pc.inVent) continue;
            if (!shot.Hits(pc.GetTruePosition())) continue;
            StopShot();
            ThrowHit(pc);
            return;
        }
    }

    void ThrowHit(PlayerControl target)
    {
        if (!HitOnce.Contains(target.PlayerId))
        {
            FirstHit(target);
            return;
        }
        Logger.Info($"{target.GetNameWithRole().RemoveHtmlTags()} に2回目の雪玉", nameof(Snowballer));
        CustomRoleManager.OnCheckMurder(Player, target, target, target, true, true, 2, CustomDeathReason.Snowball);
        if (!target.IsAlive()) HitOnce.Remove(target.PlayerId);
        SendRPC();
        UtilsNotifyRoles.NotifyRoles(SpecifySeer: Player);
    }

    void StopShot()
    {
        // 構えている途中でやめた時は、雪玉は減らさずに速さだけ戻す
        if (aiming)
        {
            aiming = false;
            RestoreSpeed();
        }
        if (shot == null) return;
        shot.Remove();
        shot = null;
    }

    // ===== 1回目: 足止め =====

    void FirstHit(PlayerControl target)
    {
        HitOnce.Add(target.PlayerId);
        Freeze(target, OptionFreezeTime.GetFloat());
        Logger.Info($"{target.GetNameWithRole().RemoveHtmlTags()} に雪玉が当たった(足止め)", nameof(Snowballer));
        SendRPC();
        UtilsNotifyRoles.NotifyRoles(SpecifySeer: Player);
    }

    static void Freeze(PlayerControl target, float seconds)
    {
        var id = target.PlayerId;
        if (!FrozenSpeed.ContainsKey(id) && Main.AllPlayerSpeed.TryGetValue(id, out var speed))
            FrozenSpeed[id] = speed;
        Main.AllPlayerSpeed[id] = Main.MinSpeed;
        target.MarkDirtySettings();
        if (!FrozenLabels.ContainsKey(id)) FrozenLabels[id] = new FreezeLabel(target.transform.position);
        var token = FreezeToken.TryGetValue(id, out var t) ? t + 1 : 1;
        FreezeToken[id] = token;
        _ = new LateTask(() =>
        {
            // 足止めが重なったら、最後の足止めの終わりにだけ戻す
            if (!FreezeToken.TryGetValue(id, out var current) || current != token) return;
            FreezeToken.Remove(id);
            if (FrozenSpeed.Remove(id, out var original)) Main.AllPlayerSpeed[id] = original;
            if (FrozenLabels.Remove(id, out var label)) label.Despawn();
            var pc = PlayerCatch.GetPlayerById(id);
            if (pc != null) pc.MarkDirtySettings();
        }, seconds, "Snowballer.Unfreeze", true);
    }

    // ===== 会議 =====

    public override void OnReportDeadBody(PlayerControl reporter, NetworkedPlayerInfo target)
    {
        StopShot();
        if (AmongUsClient.Instance.AmHost && Player.IsAlive() && !taskMode) SetMode(true);
    }

    public override void OnStartMeeting()
    {
        StopShot();
        ClearFreezeLabels();
    }

    // 雪玉モードのまま死ぬと幽霊の役職がおかしくなるため、タスクモードに戻してクルーのゴーストにする
    public override void OnDead(PlayerControl player)
    {
        if (!AmongUsClient.Instance.AmHost || !Is(player)) return;
        StopShot();
        if (taskMode) return;
        taskMode = true;
        SendRPC();
        CrewModeSwitchGhost.RestoreTaskGhost(Player);
    }

    /// <summary>
    /// 1回当てられた人のマーク。スノーボーラー本人には常に、会議中は(設定がONなら)全員に見える。
    /// </summary>
    public static string GetMarkOthers(PlayerControl seer, PlayerControl seen = null, bool isForMeeting = false)
    {
        seen ??= seer;
        if (seen == null || !HitOnce.Contains(seen.PlayerId) || !seen.IsAlive()) return "";
        if (isForMeeting) return OptionMeetingMark.GetBool() ? Mark : "";
        return seer.GetRoleClass() is Snowballer ? Mark : "";
    }

    // ===== 表示 =====

    public override string GetProgressText(bool comms = false, bool GameLog = false)
    {
        var text = Utils.ColorString(snowballs > 0 ? RoleInfo.RoleColor : Color.gray, $"({snowballs}/{MaxSnowballs})");
        if (GameStates.CalledMeeting || GameLog || !Player.IsAlive()) return text;
        return text + Utils.ColorString(Color.yellow, $" [{GetString(taskMode ? "SnowballerModeTask" : "SnowballerModeThrow")}]");
    }

    public override string GetLowerText(PlayerControl seer, PlayerControl seen = null, bool isForMeeting = false, bool isForHud = false)
    {
        seen ??= seer;
        if (!Is(seer) || seer.PlayerId != seen.PlayerId || !Player.IsAlive() || isForMeeting) return "";
        var size = isForHud ? "" : "<size=60%>";
        return $"{size}{Utils.ColorString(RoleInfo.RoleColor, GetString(taskMode ? "SnowballerHintTask" : "SnowballerHintThrow"))}";
    }

    public bool OverrideKillButtonText(out string text)
    {
        text = GetString("SnowballerKillButton");
        return true;
    }

    public override string GetAbilityButtonText() => GetString("SnowballerAbilityButton");

    void SendRPC()
    {
        using var sender = CreateSender();
        sender.Writer.Write(taskMode);
        sender.Writer.Write(snowballs);
        sender.Writer.Write(HitOnce.Count);
        foreach (var id in HitOnce) sender.Writer.Write(id);
    }

    public override void ReceiveRPC(MessageReader reader)
    {
        taskMode = reader.ReadBoolean();
        snowballs = reader.ReadInt32();
        var count = reader.ReadInt32();
        HitOnce.Clear();
        for (var i = 0; i < count; i++) HitOnce.Add(reader.ReadByte());
    }
}

/// <summary>
/// 雪玉1個。構えている間は手元(狙った向き)に浮かび、投げると狙った向きへまっすぐ飛ぶ。
/// Novaのビームと同じく壁は抜け、マップの端から端まで飛ぶ。
/// </summary>
public sealed class SnowballShot
{
    // 非ホストへは確実に届く送り方(Reliable の SnapTo)で、0.1秒ごとに位置を送る(列車と同じ)
    const float SendInterval = 0.1f;
    const float HitRadius = 0.6f;
    const float HoldDistance = 0.8f; // 構えている間、体からどれだけ前に浮かべるか

    readonly float speed;
    readonly float range;
    readonly Vector2 body; // 足元から見た体の中心(絵は体の高さに出す)
    readonly SnowballTile tile;
    Vector2 foot;          // 当たり判定は足元の高さで行う
    Vector2 dir;
    float traveled;
    float sendTimer;

    public bool IsRunning { get; private set; } = true;
    public bool Held { get; private set; } = true;
    public bool Ready => IsRunning && tile.Created;
    public bool IsFlying => Ready && !Held;

    public SnowballShot(Vector2 ownerFoot, Vector2 body, Vector2 dir, float speed, float range)
    {
        this.body = body;
        this.speed = speed;
        this.range = range;
        this.dir = dir.normalized;
        foot = ownerFoot + this.dir * HoldDistance;
        tile = new SnowballTile(foot + body);
    }

    /// <summary>構えている間: 手元の、狙った向きに浮かべる</summary>
    public void Aim(Vector2 ownerFoot, Vector2 dir)
    {
        if (!Held) return;
        this.dir = dir.normalized;
        foot = ownerFoot + this.dir * HoldDistance;
    }

    public void Launch(Vector2 dir)
    {
        this.dir = dir.normalized;
        Held = false;
        tile.Fly();
        traveled = 0f;
        sendTimer = 0f;
    }

    /// <summary>1フレーム進める。飛び終わった・続けられないなら false。</summary>
    public bool Tick(float deltaTime)
    {
        if (!IsRunning || tile.Failed) return false;
        if (!tile.Created) return true; // 生成待ち
        if (!Held)
        {
            var step = speed * deltaTime;
            foot += dir * step;
            traveled += step;
            if (traveled >= range) return false;
        }
        sendTimer -= deltaTime;
        var send = sendTimer <= 0f;
        if (send) sendTimer = SendInterval;
        tile.Place(foot + body, send);
        return true;
    }

    public bool Hits(Vector2 point) => (point - foot).sqrMagnitude <= HitRadius * HitRadius;

    public void Remove()
    {
        IsRunning = false;
        tile.Despawn();
    }
}

/// <summary>凍った人の名前の上に出すメッセージ(見えないダミーの名前欄を使う。MODが無い人にも見える)。</summary>
public sealed class FreezeLabel : CustomNetObject
{
    // 凍った人の体の中心から見た、メッセージの中心の高さ(名前のさらに上)
    const float Above = 1.3f;
    readonly Vector2 center;

    public FreezeLabel(Vector2 playerPosition)
    {
        center = playerPosition + new Vector2(0f, Above);
        CreateNetObject(new Vector2(50f, 50f));
    }

    protected override bool ClientDrawn => true;

    // 氷は凍った人に重ね、文字はホストモードと同じ高さに出す
    protected override void OnDrawn() => DrawAt(new(ClientArt.Ice, 1.25f), center - new Vector2(0f, Above));

    protected override void OnCreated()
    {
        try { PlayerControl.cosmetics.currentBodySprite.BodySprite.color = Color.clear; } catch { }
        try { PlayerControl.cosmetics.colorBlindText.color = Color.clear; } catch { }

        var label = $"<size=85%><#9fd8ff>{Translator.GetString("SnowballerFrozenText")}</color></size>";
        SetName(NameArtLift.Wrap(label));
        var offset = new Vector2(0f, 0.45f);
        try
        {
            if (NameArtLift.TryMeasureOffset(PlayerControl, NameArtLift.ArtLines(label), out var o, out _)) offset = o;
        }
        catch (System.Exception e)
        {
            Logger.Warn($"凍ったメッセージの位置を測れませんでした: {e.GetType().Name}", nameof(Snowballer));
        }
        SnapToPosition(center - offset);
    }
}

/// <summary>雪玉の見た目(名前欄に色付きの■を並べたドット絵)。列車の車両と同じ作り。</summary>
public sealed class SnowballTile : CustomNetObject
{
    const float FallbackCell = 0.12f;

    // . 透明 / W 白 / S 薄い水色 / s 水色のふち
    static readonly Dictionary<char, string> Colors = new() { ['W'] = "#fff", ['S'] = "#dff", ['s'] = "#9cd" };
    static readonly string[] Art =
    {
        "..sss..",
        ".sWWWs.",
        "sWWWWSs",
        "sWWWWSs",
        "sWWWSSs",
        ".sSSSs.",
        "..sss..",
    };
    const string Header = "<size=90%><line-height=0.8em><mspace=0.8em>";
    const string Footer = "</mspace></line-height></size>";

    Vector2 offset; // ダミーの位置から見た、絵の中心のずれ
    Vector2 pendingCenter;

    public bool Created { get; private set; }

    public bool Failed { get; private set; }

    bool flying;

    /// <summary>投げた後か (クライアントモードで、転がって見えるようにする)</summary>
    public void Fly() => flying = true;

    public SnowballTile(Vector2 center)
    {
        pendingCenter = center;
        offset = new Vector2(0f, Art.Length * FallbackCell * 0.5f + 0.35f);
        CreateNetObject(new Vector2(50f, 50f));
    }

    protected override void OnCreated()
    {
        // SetAppearance は呼ばない(ダミーにホストの服を着せると、非ホストに体が見えてしまう)。
        try { PlayerControl.cosmetics.currentBodySprite.BodySprite.color = Color.clear; } catch { }
        try { PlayerControl.cosmetics.colorBlindText.color = Color.clear; } catch { }
        SetName(NameArtLift.Wrap(Render()));
        Measure();
        Created = true;
        SnapToPosition(pendingCenter - offset);
    }

    protected override void OnCreateFailed()
    {
        Failed = true;
    }

    protected override bool ClientDrawn => true;

    protected override void OnDrawn() => Created = true;

    public void Place(Vector2 center, bool send)
    {
        pendingCenter = center;

        if (!Created) return;

        if (Drawn)
        {
            if (send) DrawAt(new(ClientArt.Snowball, Art.Length * 90f * NameArtLift.CellPerPercent, Flag: flying), center);
            return;
        }
        Position = center - offset;
        if (send) SnapToPosition(Position);
    }

    void Measure()
    {
        try
        {
            if (NameArtLift.TryMeasureOffset(PlayerControl, Art.Length, out var o, out _)) offset = o;
        }
        catch (System.Exception e)
        {
            Logger.Warn($"雪玉の位置を測れませんでした: {e.GetType().Name}", nameof(Snowballer));
        }
    }

    static string Render()
    {
        var sb = new StringBuilder(Header);
        for (var i = 0; i < Art.Length; i++)
        {
            char? current = null;
            foreach (var c in Art[i])
            {
                if (current != c)
                {
                    sb.Append(c == '.' ? "<#0000>" : $"<{Colors[c]}>");
                    current = c;
                }
                sb.Append(c == '.' ? '.' : '■');
            }
            if (i < Art.Length - 1) sb.Append('\n');
        }
        return sb.Append(Footer).ToString();
    }
}
