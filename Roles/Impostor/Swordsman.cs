using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using AmongUs.GameOptions;
using UnityEngine;
using TownOfHost.Modules;
using TownOfHost.Patches;
using TownOfHost.Roles.Core;
using TownOfHost.Roles.Core.Interfaces;

namespace TownOfHost.Roles.Impostor;

// 剣士(Shellオリジナル):
// ・ファントムボタン1回目で刀を構える(足が遅くなり、刀は歩いた向きを向く。刀は周りにも見える)。構えている間は溜めが進み、斬れる距離が伸びる
// ・ファントムボタン2回目で、向いている方を斬る(構えたまま一定時間たつと自動で斬る)
// ・ペットボタンで縮地(向いている方へ短く踏み込む。壁で止まる)
// ・斬ると返り血(名前の横に赤い印・全員に見える)が付き、斬った場所に刀傷が残る
// 刀は名前欄の文字で描いたドット絵(■を等幅で並べる。列車運転士と同じ書き方)。名前は800バイトまでなので、行ごとに分けて最大3枚の見た目用オブジェクトに載せる。
// ホスト側の服・名前・ペットの値は書き換えない(SetName と SnapTo だけを使う)。
public sealed class Swordsman : RoleBase, IImpostor, IUsePhantomButton
{
    public static readonly SimpleRoleInfo RoleInfo =
        SimpleRoleInfo.Create(
            typeof(Swordsman),
            player => new Swordsman(player),
            CustomRoles.Swordsman,
            () => RoleTypes.Phantom,
            CustomRoleTypes.Impostor,
            1002700,
            SetupOptionItem,
            "ken",
            "#c9d6e3",
            OptionSort: (0, -19),
            from: From.TownOfHost_Shell,
            isNewRole: true
        );

    public Swordsman(PlayerControl player) : base(RoleInfo, player)
    {
        context = new RoleAbilityContext(this);
        facing = Vector2.right;
    }

    static OptionItem OptionKillCooldown, OptionSlashCooldown, OptionMinRange, OptionMaxRange, OptionChargeTime, OptionChargeSpeed,
        OptionMaxTargets, OptionDashCooldown, OptionDashDistance, OptionBloodSeconds, OptionScarSeconds, OptionDetail, OptionSwordSize,
        OptionCanKill, OptionCanVent;
    enum OptionName
    {
        SwordsmanSlashCooldown, SwordsmanMinRange, SwordsmanMaxRange, SwordsmanChargeTime, SwordsmanChargeSpeed, SwordsmanMaxTargets,
        SwordsmanDashCooldown, SwordsmanDashDistance, SwordsmanBloodSeconds, SwordsmanScarSeconds, SwordsmanDetail, SwordsmanSwordSize,
        SwordsmanCanKill
    }
    // 刀の細かさ(マス目の数)。並び順は保存値なので変えない
    static readonly int[] DetailSizes = { 24, 28, 32 };
    static readonly string[] DetailNames = { "SwordsmanDetail24", "SwordsmanDetail28", "SwordsmanDetail32" };

    static void SetupOptionItem()
    {
        OptionKillCooldown = FloatOptionItem.Create(RoleInfo, 10, GeneralOption.KillCooldown, new(0f, 180f, 0.5f), 30f, false)
            .SetValueFormat(OptionFormat.Seconds);
        OptionSlashCooldown = FloatOptionItem.Create(RoleInfo, 11, OptionName.SwordsmanSlashCooldown, new(2.5f, 180f, 2.5f), 30f, false)
            .SetValueFormat(OptionFormat.Seconds);
        OptionMinRange = FloatOptionItem.Create(RoleInfo, 12, OptionName.SwordsmanMinRange, new(0.5f, 4f, 0.25f), 1.25f, false)
            .SetValueFormat(OptionFormat.Multiplier);
        OptionMaxRange = FloatOptionItem.Create(RoleInfo, 13, OptionName.SwordsmanMaxRange, new(0.5f, 6f, 0.25f), 2.75f, false)
            .SetValueFormat(OptionFormat.Multiplier);
        OptionChargeTime = FloatOptionItem.Create(RoleInfo, 14, OptionName.SwordsmanChargeTime, new(0.5f, 5f, 0.25f), 1.5f, false)
            .SetValueFormat(OptionFormat.Seconds);
        OptionChargeSpeed = FloatOptionItem.Create(RoleInfo, 15, OptionName.SwordsmanChargeSpeed, new(0.1f, 1f, 0.05f), 0.5f, false)
            .SetValueFormat(OptionFormat.Multiplier);
        // 0 で無制限
        OptionMaxTargets = IntegerOptionItem.Create(RoleInfo, 16, OptionName.SwordsmanMaxTargets, new(0, 15, 1), 0, false)
            .SetValueFormat(OptionFormat.Players);
        OptionDashCooldown = FloatOptionItem.Create(RoleInfo, 17, OptionName.SwordsmanDashCooldown, new(0f, 120f, 2.5f), 20f, false)
            .SetValueFormat(OptionFormat.Seconds);
        OptionDashDistance = FloatOptionItem.Create(RoleInfo, 18, OptionName.SwordsmanDashDistance, new(0.5f, 6f, 0.25f), 2.5f, false)
            .SetValueFormat(OptionFormat.Multiplier);
        // 0 で付けない
        OptionBloodSeconds = FloatOptionItem.Create(RoleInfo, 19, OptionName.SwordsmanBloodSeconds, new(0f, 30f, 1f), 5f, false)
            .SetValueFormat(OptionFormat.Seconds);
        OptionScarSeconds = FloatOptionItem.Create(RoleInfo, 20, OptionName.SwordsmanScarSeconds, new(0f, 30f, 1f), 6f, false)
            .SetValueFormat(OptionFormat.Seconds);
        OptionDetail = StringOptionItem.Create(RoleInfo, 21, OptionName.SwordsmanDetail, DetailNames, 1, false);
        OptionSwordSize = FloatOptionItem.Create(RoleInfo, 22, OptionName.SwordsmanSwordSize, new(0.5f, 2f, 0.05f), 1f, false)
            .SetValueFormat(OptionFormat.Multiplier);
        OptionCanKill = BooleanOptionItem.Create(RoleInfo, 23, OptionName.SwordsmanCanKill, true, false);
        OptionCanVent = BooleanOptionItem.Create(RoleInfo, 24, GeneralOption.CanVent, true, false);
    }

    readonly RoleAbilityContext context;
    bool disposed;
    bool CanAct => !disposed && context.CanAct;

    // 向き(最後に歩いた向き)
    Vector2 facing;
    Vector2? lastPos;

    // 構え
    bool charging;
    float chargeStart;
    bool chargeFull;
    const float AutoSlashSeconds = 6f;
    float savedSpeed = -1f, forcedSpeed = -1f;

    // 振り
    bool swinging;
    float swingStart;
    float swingAngle;     // 振りの中心の向き(度)
    float swingRange;
    int swingFrame = -1;
    const int SwingFrames = 6;
    const float SwingFrameTime = 0.05f;
    const float SwingArc = 140f;
    const float SwingHold = 0.15f;

    // 縮地
    float dashReadyAt;

    // 返り血・刀傷
    static readonly Dictionary<byte, float> BloodUntil = new();
    bool bloodShown;
    float scarUntil = -1f;

    // 見た目用オブジェクト(刀を行で分けた最大3枚＋刀傷1枚)。会議で消えるので、試合に戻るたびに少し待って作り直す
    const int MaxSwordTiles = 3;
    const float PoolSpawnDelay = 3f;
    readonly List<SwordTile> swordTiles = new();
    SwordTile scar;
    float poolSpawnAt = -1f;
    bool PoolReady => swordTiles.Count == MaxSwordTiles && swordTiles.All(t => t.Created) && scar is { Created: true };
    string shownKey = "";
    Vector2 shownAt;
    float nextSendAt;
    const float SendInterval = 0.1f;

    static float ChargeTime => OptionChargeTime.GetFloat();
    float ChargeRatio => charging ? Mathf.Clamp01((Time.time - chargeStart) / ChargeTime) : 0f;
    static float RangeFor(float ratio) => Mathf.Lerp(OptionMinRange.GetFloat(), Mathf.Max(OptionMinRange.GetFloat(), OptionMaxRange.GetFloat()), ratio);

    public float CalculateKillCooldown() => OptionKillCooldown.GetFloat();
    public bool CanUseKillButton() => Player.IsAlive() && OptionCanKill.GetBool();
    public bool CanUseImpostorVentButton() => OptionCanVent.GetBool();
    public override bool OnEnterVent(PlayerPhysics physics, int ventId) => OptionCanVent.GetBool() && !charging && !swinging;
    public override void ApplyGameOptions(IGameOptions opt) => AURoleOptions.PhantomCooldown = OptionSlashCooldown.GetFloat();
    public override bool CanUseAbilityButton() => Player.IsAlive();
    bool IUsePhantomButton.IsPhantomRole => true;
    bool IUsePhantomButton.IsresetAfterKill => false;
    public override string GetAbilityButtonText() => GetString(charging ? "SwordsmanSlashButton" : "SwordsmanReadyButton");

    public override void Add()
    {
        BloodUntil.Clear();
        PetActionManager.Register(Player.PlayerId, OnPet);
        CustomRoleManager.MarkOthers.Add(GetMarkOthers);
    }

    public override void OnDestroy()
    {
        StopCharge();
        RemovePool();
        PetActionManager.Unregister(Player.PlayerId);
        CustomRoleManager.MarkOthers.Remove(GetMarkOthers);
        BloodUntil.Remove(Player.PlayerId);
        disposed = true;
    }

    // ===== ファントムボタン: 1回目で構え、2回目で斬る =====

    void IUsePhantomButton.OnClick(ref bool AdjustKillCooldown, ref bool? ResetCooldown)
    {
        AdjustKillCooldown = false;
        // 構えている間にもう一度押せるように、構えた時はクールダウンを入れない
        ResetCooldown = false;
        if (AmongUsClient.Instance?.AmHost != true || !CanAct || swinging) return;
        if (!GameStates.IsInTask || GameStates.IsMeeting || GameStates.CalledMeeting) return;
        if (charging)
        {
            ResetCooldown = true;
            Slash();
            return;
        }
        if (Player.inVent || OnLadder()) return;
        charging = true;
        chargeStart = Time.time;
        chargeFull = false;
        SetSpeed(OptionChargeSpeed.GetFloat());
        Logger.Info($"{Player.GetNameWithRole().RemoveHtmlTags()} が刀を構えた", nameof(Swordsman));
        UtilsNotifyRoles.NotifyRoles(OnlyMeName: true, SpecifySeer: Player);
    }

    bool OnLadder() => Player.onLadder || Player.inMovingPlat
        || Player.MyPhysics == null || Player.MyPhysics.Animations.IsPlayingAnyLadderAnimation();

    void Slash()
    {
        var ratio = ChargeRatio;
        StopCharge();
        var origin = Player.GetTruePosition();
        var range = RangeFor(ratio);
        var dir = facing.sqrMagnitude > 0.0001f ? facing.normalized : Vector2.right;
        var halfArc = SwingArc * 0.5f;

        var targets = PlayerCatch.AllAlivePlayerControls
            .Where(t => t != null && !Is(t) && t.IsAlive() && !t.inVent)
            .Where(t => !Player.IsTeammate(t) || SuddenDeathMode.NowSuddenDeathMode)
            .Select(t => (pc: t, offset: t.GetTruePosition() - origin))
            .Where(x => x.offset.magnitude <= range && x.offset.magnitude > 0.01f && Vector2.Angle(dir, x.offset) <= halfArc)
            .Where(x => !PhysicsHelpers.AnyNonTriggersBetween(origin, x.offset.normalized, x.offset.magnitude, Constants.ShipOnlyMask))
            .OrderBy(x => x.offset.magnitude)
            .Select(x => x.pc)
            .ToList();
        var max = OptionMaxTargets.GetInt();
        if (max > 0 && targets.Count > max) targets = targets.Take(max).ToList();

        Logger.Info($"{Player.GetNameWithRole().RemoveHtmlTags()} が斬った 溜め={ratio:0.00} 距離={range:0.00} 当たり={targets.Count}人", nameof(Swordsman));
        var killed = new List<Vector2>();
        foreach (var target in targets)
        {
            if (!CanAct || !target.IsAlive()) continue;
            var pos = target.GetTruePosition();
            CustomRoleManager.OnCheckMurder(Player, target, target, target, true, deathReason: CustomDeathReason.Slashed);
            if (!target.IsAlive()) killed.Add(pos);
        }

        StartSwing(Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg, range);
        if (killed.Count > 0)
        {
            // キルの動きで体が相手の所へ動くことがあるので、斬った場所へ戻す
            var home = (Vector2)Player.transform.position;
            _ = new LateTask(() => { if (Player.IsAlive()) Player.RpcSnapToForced(home); }, 0.12f, "SwordsmanRestorePosition", true);
            var blood = OptionBloodSeconds.GetFloat();
            if (blood > 0f)
            {
                BloodUntil[Player.PlayerId] = Time.time + blood;
                bloodShown = true;
                UtilsNotifyRoles.NotifyRoles();
            }
            ShowScar(killed[0], Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg);
        }
    }

    void StopCharge()
    {
        if (!charging) return;
        charging = false;
        chargeFull = false;
        RestoreSpeed();
        if (!swinging) HideSword();
    }

    void SetSpeed(float rate)
    {
        if (savedSpeed < 0f) savedSpeed = Main.AllPlayerSpeed.TryGetValue(Player.PlayerId, out var now) ? now : Main.NormalOptions.PlayerSpeedMod;
        forcedSpeed = savedSpeed * rate;
        Main.AllPlayerSpeed[Player.PlayerId] = forcedSpeed;
        Player.MarkDirtySettings();
    }

    void RestoreSpeed()
    {
        if (savedSpeed < 0f) return;
        // 構えている間にほかの役職が速さを変えていたら、そちらを優先する
        if (Main.AllPlayerSpeed.TryGetValue(Player.PlayerId, out var now) && Mathf.Abs(now - forcedSpeed) < 0.0001f)
        {
            Main.AllPlayerSpeed[Player.PlayerId] = savedSpeed;
            Player.MarkDirtySettings();
        }
        savedSpeed = forcedSpeed = -1f;
    }

    // ===== ペットボタン: 縮地 =====

    void OnPet()
    {
        if (AmongUsClient.Instance?.AmHost != true || !CanAct || swinging) return;
        if (!GameStates.IsInTask || GameStates.IsMeeting || GameStates.CalledMeeting) return;
        if (Player.inVent || OnLadder() || Time.time < dashReadyAt) return;
        var dir = facing.sqrMagnitude > 0.0001f ? facing.normalized : Vector2.right;
        var from = Player.GetTruePosition();
        var distance = OptionDashDistance.GetFloat();
        const float Step = 0.1f;
        const float WallMargin = 0.3f;
        var moved = 0f;
        while (moved + Step <= distance)
        {
            if (PhysicsHelpers.AnyNonTriggersBetween(from + dir * moved, dir, Step + WallMargin, Constants.ShipOnlyMask)) break;
            moved += Step;
        }
        if (moved < Step) return;
        var bodyOffset = (Vector2)Player.transform.position - from;
        Player.RpcSnapToForced(from + dir * moved + bodyOffset);
        lastPos = null;
        dashReadyAt = Time.time + OptionDashCooldown.GetFloat();
        Logger.Info($"{Player.GetNameWithRole().RemoveHtmlTags()} が縮地 距離={moved:0.0}", nameof(Swordsman));
        // 構え中の縮地は、そのまま踏み込み斬りにする(ファントムをもう一度押さなくてよい)
        if (charging)
        {
            SlashWithCooldown();
            return;
        }
        UtilsNotifyRoles.NotifyRoles(OnlyMeName: true, SpecifySeer: Player);
    }

    /// <summary>ファントムボタン以外(踏み込み斬り・自動斬り)で斬った時。ボタンを押していないので、斬りの待ち時間をここで入れる</summary>
    void SlashWithCooldown()
    {
        Slash();
        Player.RpcResetAbilityCooldown();
    }

    // ===== 毎フレーム =====

    public override void OnFixedUpdate(PlayerControl player)
    {
        if (!context.IsCurrent || !Is(player)) return;
        if (!CanAct)
        {
            StopCharge();
            swinging = false;
            if (!Player.IsAlive()) RemovePool();
            return;
        }
        EnsurePool();
        TrackFacing();
        UpdateBlood();
        if (scarUntil > 0f && Time.time >= scarUntil)
        {
            scarUntil = -1f;
            scar?.Hide();
        }

        if (swinging)
        {
            UpdateSwing();
            return;
        }
        if (!charging) return;
        if (Player.inVent || !GameStates.IsInTask)
        {
            StopCharge();
            return;
        }
        if (Time.time - chargeStart >= AutoSlashSeconds)
        {
            SlashWithCooldown();
            return;
        }
        if (!chargeFull && ChargeRatio >= 1f)
        {
            chargeFull = true;
            UtilsNotifyRoles.NotifyRoles(OnlyMeName: true, SpecifySeer: Player);
        }
        // 構え: 刀は向きの斜め後ろに引いておく
        var a = Mathf.Atan2(facing.y, facing.x) * Mathf.Rad2Deg + (facing.x >= 0f ? 70f : -70f);
        ShowSword(a, chargeFull);
    }

    void TrackFacing()
    {
        var pos = Player.GetTruePosition();
        if (lastPos is Vector2 last)
        {
            var delta = pos - last;
            // 瞬間移動(縮地・ワープ)は向きに入れない
            if (delta.magnitude > 0.004f && delta.magnitude < 1f) facing = delta.normalized;
        }
        else if (facing == Vector2.right && Player.cosmetics.FlipX) facing = Vector2.left;
        lastPos = pos;
    }

    void StartSwing(float centerAngle, float range)
    {
        swinging = true;
        swingStart = Time.time;
        swingAngle = centerAngle;
        swingRange = range;
        swingFrame = -1;
        nextSendAt = 0f;
    }

    void UpdateSwing()
    {
        var t = Time.time - swingStart;
        var frame = Mathf.Min(SwingFrames, Mathf.FloorToInt(t / SwingFrameTime));
        if (t >= SwingFrames * SwingFrameTime + SwingHold)
        {
            swinging = false;
            HideSword();
            return;
        }
        if (frame == swingFrame) return;
        swingFrame = frame;
        // 左右どちらを向いていても、体の外側から内側へ振り下ろす向きにする
        var sign = Mathf.Cos(swingAngle * Mathf.Deg2Rad) >= 0f ? -1f : 1f;
        var from = swingAngle - sign * SwingArc * 0.5f;
        var a = from + sign * SwingArc * (frame / (float)SwingFrames);
        ShowSword(a, false, force: true);
    }

    // ===== 刀の表示 =====

    void ShowSword(float angle, bool glint, bool force = false)
    {
        if (!PoolReady) return;
        var n = DetailSizes[Math.Clamp(OptionDetail.GetValue(), 0, DetailSizes.Length - 1)];
        var step = 5;
        var q = ((Mathf.RoundToInt(angle / step) * step) % 360 + 360) % 360;
        var key = $"{n}:{q}:{glint}";
        var home = (Vector2)Player.transform.position;
        if (!force && key == shownKey && (Time.time < nextSendAt || Vector2.Distance(home, shownAt) < 0.05f)) return;
        if (!force && Time.time < nextSendAt) return;
        nextSendAt = Time.time + SendInterval;

        var art = SwordArt.Get(n, q, glint, OptionSwordSize.GetFloat());
        var dirUnit = (Vector2)(Quaternion.Euler(0f, 0f, q) * Vector3.right);
        var hand = home + new Vector2(0f, -0.1f);
        for (var i = 0; i < swordTiles.Count; i++)
        {
            if (i >= art.Chunks.Count)
            {
                if (key != shownKey) swordTiles[i].Hide();
                continue;
            }
            var chunk = art.Chunks[i];
            swordTiles[i].ShowCell(chunk.Text, hand, dirUnit * art.CenterCells, chunk.CenterCells, chunk.WidthCells);
        }
        shownKey = key;
        shownAt = home;
    }

    void HideSword()
    {
        shownKey = "";
        foreach (var t in swordTiles) t.Hide();
    }

    void ShowScar(Vector2 point, float angle)
    {
        var seconds = OptionScarSeconds.GetFloat();
        if (seconds <= 0f || scar is not { Created: true }) return;
        scar.ShowAt(SwordArt.Scar(angle), point);
        scarUntil = Time.time + seconds;
    }

    void EnsurePool()
    {
        if (swordTiles.Count == MaxSwordTiles && swordTiles.All(t => !t.Failed) && scar != null && !scar.Failed) return;
        if (swordTiles.Count > 0 || scar != null) RemovePool();
        if (poolSpawnAt < 0f) { poolSpawnAt = Time.time + PoolSpawnDelay; return; }
        if (Time.time < poolSpawnAt) return;
        poolSpawnAt = -1f;
        for (var i = 0; i < MaxSwordTiles; i++) swordTiles.Add(new SwordTile());
        scar = new SwordTile();
    }

    void RemovePool()
    {
        foreach (var t in swordTiles) t.Despawn();
        swordTiles.Clear();
        scar?.Despawn();
        scar = null;
        scarUntil = -1f;
        poolSpawnAt = -1f;
        shownKey = "";
    }

    void ClearForMeeting()
    {
        StopCharge();
        swinging = false;
        RemovePool();
        BloodUntil.Remove(Player.PlayerId);
        bloodShown = false;
    }

    public override void OnStartMeeting() => ClearForMeeting();
    public override void OnReportDeadBody(PlayerControl reporter, NetworkedPlayerInfo target) => ClearForMeeting();

    // ===== 返り血 =====

    void UpdateBlood()
    {
        if (!bloodShown) return;
        if (BloodUntil.TryGetValue(Player.PlayerId, out var until) && Time.time < until) return;
        BloodUntil.Remove(Player.PlayerId);
        bloodShown = false;
        UtilsNotifyRoles.NotifyRoles();
    }

    const string BloodMark = "<#c8102e>●</color>";

    public static string GetMarkOthers(PlayerControl seer, PlayerControl seen = null, bool isForMeeting = false)
    {
        seen ??= seer;
        if (isForMeeting || seen == null || !seen.IsAlive()) return "";
        return BloodUntil.TryGetValue(seen.PlayerId, out var until) && Time.time < until ? BloodMark : "";
    }

    // ===== 表示 =====

    public override string GetLowerText(PlayerControl seer, PlayerControl seen = null, bool isForMeeting = false, bool isForHud = false)
    {
        seen ??= seer;
        if (isForMeeting || !Is(seer) || !Is(seen) || !Player.IsAlive()) return "";
        if (!PoolReady) return Utils.ColorString(Color.gray, GetString("SwordsmanPreparing"));
        if (charging) return Utils.ColorString(RoleInfo.RoleColor, GetString(chargeFull ? "SwordsmanChargeFull" : "SwordsmanCharging"));
        return "";
    }
}

/// <summary>刀を載せる見た目用オブジェクト。描いた範囲の大きさと中心をホストの画面で測って置く</summary>
public sealed class SwordTile : CustomNetObject
{
    static readonly Vector2 ParkPosition = new(50f, 50f);
    string art = "";
    Vector2 offset = new(0f, 0.5f);
    float cellWorld = -1f;

    public bool Created { get; private set; }
    public bool Failed { get; private set; }

    public SwordTile() => CreateNetObject(ParkPosition);

    protected override void OnCreated()
    {
        // SetAppearance は呼ばない(ホストの服を書き換えて戻す処理を避ける)
        try { PlayerControl.cosmetics.currentBodySprite.BodySprite.color = Color.clear; } catch { }
        try { PlayerControl.cosmetics.colorBlindText.color = Color.clear; } catch { }
        HideCosmetics();
        SetName("");
        Created = true;
        SnapToPosition(ParkPosition);
    }

    protected override void OnCreateFailed() => Failed = true;

    // ホストの画面では、この人形がホスト自身のデータを借りているため、ホストの帽子・スキン・バイザー・ペットが
    // 刀の周りに残って見える。ホストの画面の中だけで絵を消す(通信はしない・服の値は書き換えない)。
    void HideCosmetics()
    {
        if (PlayerControl == null) return;
        try
        {
            foreach (var renderer in PlayerControl.GetComponentsInChildren<SpriteRenderer>(true)) renderer.enabled = false;
        }
        catch { }
        try
        {
            var pet = PlayerControl.cosmetics?.CurrentPet;
            if (pet != null) pet.gameObject.SetActive(false);
        }
        catch { }
    }

    /// <summary>刀の一部を置く。hand から gridCells(マス)先が刀全体の中心、centerCells はこの部分の中心(全体の中心からのマス数)</summary>
    public void ShowCell(string text, Vector2 hand, Vector2 gridCells, Vector2 centerCells, int widthCells)
    {
        if (!Created) return;
        if (text != art)
        {
            art = text;
            HideCosmetics(); // 帽子などは後から読み込まれて表示されることがあるので、絵を変えるたびに消し直す
            SetName(text);
            Measure(widthCells);
        }
        var cell = cellWorld > 0f ? cellWorld : 0.06f;
        SnapToPosition(hand + (gridCells + centerCells) * cell - offset);
    }

    public void ShowAt(string text, Vector2 point)
    {
        if (!Created) return;
        if (text != art)
        {
            art = text;
            HideCosmetics(); // 帽子などは後から読み込まれて表示されることがあるので、絵を変えるたびに消し直す
            SetName(text);
            Measure(0);
        }
        SnapToPosition(point - offset);
    }

    public void Hide()
    {
        if (!Created) return;
        if (art != "") { art = ""; SetName(""); }
        SnapToPosition(ParkPosition);
    }

    void Measure(int widthCells)
    {
        try
        {
            var text = PlayerControl?.cosmetics?.nameText;
            if (text == null) return;
            text.ForceMeshUpdate(true, true);
            var bounds = text.textBounds;
            if (bounds.size.x <= 0f) return;
            offset = (Vector2)text.transform.TransformPoint(bounds.center) - (Vector2)PlayerControl.transform.position;
            if (widthCells > 0)
                cellWorld = text.transform.TransformVector(new Vector3(bounds.size.x, 0f, 0f)).magnitude / widthCells;
        }
        catch { }
    }
}

/// <summary>刀のドット絵。角度ごとに描いて、名前の上限に収まるよう行で分ける</summary>
public static class SwordArt
{
    public sealed class Chunk
    {
        public string Text;
        public Vector2 CenterCells; // 刀全体の中心からのずれ(マス、上が+)
        public int WidthCells;
    }
    public sealed class Rendered
    {
        public List<Chunk> Chunks = new();
        public float CenterCells; // 手元から刀の中心までの距離(マス)
    }

    // o:縁 b:刀身 s:峰 h:刃文 g:鍔 G:鍔の影・柄頭 t:柄 w:柄巻
    static readonly Dictionary<char, string> Colors = new()
    {
        ['o'] = "#111", ['b'] = "#dde", ['s'] = "#89a", ['h'] = "#fff", ['g'] = "#da3", ['G'] = "#860", ['t'] = "#532", ['w'] = "#edc",
    };
    static readonly Dictionary<char, string> GlintColors = new()
    {
        ['o'] = "#111", ['b'] = "#fff", ['s'] = "#cde", ['h'] = "#fff", ['g'] = "#fd6", ['G'] = "#a82", ['t'] = "#532", ['w'] = "#edc",
    };
    const int ByteLimit = 760; // 名前の上限(800)より少し余裕を持たせる
    const float Span = 1.04f;  // マス目の範囲(刀の長さ 1 に対して)

    static readonly Dictionary<string, Rendered> Cache = new();

    public static Rendered Get(int n, int angle, bool glint, float size)
    {
        var key = $"{n}:{angle}:{glint}:{size:0.00}";
        if (Cache.TryGetValue(key, out var r)) return r;
        if (Cache.Count > 600) Cache.Clear();
        r = Render(n, angle, glint, size);
        Cache[key] = r;
        return r;
    }

    // 刀の形。u: 柄頭(0)から切先(1)へ、v: 刀身の横方向
    static char Sample(float u, float v, float outline)
    {
        if (u < -0.02f || u > 1f) return '.';
        if (u < 0.27f)
        {
            const float half = 0.05f;
            if (Mathf.Abs(v) > half + outline) return '.';
            if (Mathf.Abs(v) > half) return 'o';
            if (u < 0.04f) return 'G';
            var k = Mathf.FloorToInt(u * 40f) % 2;
            return (k == 0) == (v > 0f) ? 'w' : 't';
        }
        if (u < 0.32f)
        {
            const float half = 0.10f;
            if (Mathf.Abs(v) > half + outline) return '.';
            if (Mathf.Abs(v) > half) return 'o';
            return Mathf.Abs(v) < 0.035f ? 'G' : 'g';
        }
        const float tip = 0.88f;
        var bladeHalf = u > tip ? 0.04f * Mathf.Sqrt(Mathf.Max(0f, 1f - (u - tip) / (0.99f - tip))) : 0.04f;
        // 日本刀らしく少し反らせる
        var vv = v + 0.035f * Mathf.Pow((u - 0.32f) / 0.68f, 2f);
        if (bladeHalf <= 0.004f) return '.';
        if (Mathf.Abs(vv) > bladeHalf + outline) return '.';
        if (Mathf.Abs(vv) > bladeHalf) return 'o';
        if (vv > bladeHalf * 0.35f) return 's';
        if (Mathf.Abs(vv + bladeHalf * 0.2f) < bladeHalf * 0.25f) return 'h';
        return 'b';
    }

    static Rendered Render(int n, int angle, bool glint, float size)
    {
        var rad = angle * Mathf.Deg2Rad;
        float c = Mathf.Cos(rad), s = Mathf.Sin(rad);
        var outline = 0.8f / n;
        var grid = new char[n, n];
        for (var y = 0; y < n; y++)
            for (var x = 0; x < n; x++)
            {
                var px = ((x + 0.5f) / n - 0.5f) * Span;
                var py = -(((y + 0.5f) / n - 0.5f) * Span);
                grid[y, x] = Sample(px * c + py * s + 0.49f, -px * s + py * c, outline);
            }

        int minX = n, minY = n, maxY = -1;
        for (var y = 0; y < n; y++)
            for (var x = 0; x < n; x++)
            {
                if (grid[y, x] == '.') continue;
                minX = Math.Min(minX, x);
                minY = Math.Min(minY, y);
                maxY = Math.Max(maxY, y);
            }
        var result = new Rendered { CenterCells = 0.49f * n / Span };
        if (maxY < 0) return result;

        var colors = glint ? GlintColors : Colors;
        // 1マスの大きさは「大きさ」とマス数で決める(マスを細かくしても刀の長さは変えない)
        // 実機で大きさを見て調整する(設定の「刀の大きさ」でも変えられる)
        var sizePercent = Mathf.RoundToInt(1450f * size / n); // 2026-12-13 ユーザー指示で一回り小さく(元 1800f、約8割)
        var header = $"<size={sizePercent}%><line-height=0.8em><mspace=0.8em>";
        const string footer = "</mspace></line-height></size>";
        var baseBytes = Encoding.UTF8.GetByteCount(header + footer);

        var lines = new List<string>();
        var widths = new List<int>();
        for (var y = minY; y <= maxY; y++)
        {
            var end = n - 1;
            while (end >= minX && grid[y, end] == '.') end--;
            var sb = new StringBuilder();
            char? current = null;
            for (var x = minX; x <= end; x++)
            {
                var k = grid[y, x];
                if (current != k)
                {
                    sb.Append(k == '.' ? "<#0000>" : $"<{colors[k]}>");
                    current = k;
                }
                sb.Append(k == '.' ? '.' : '■');
            }
            lines.Add(sb.ToString());
            widths.Add(Math.Max(0, end - minX + 1));
        }

        // 行を上から詰めて、1枚が上限を超えないように分ける
        var start = 0;
        while (start < lines.Count)
        {
            var bytes = baseBytes;
            var count = 0;
            while (start + count < lines.Count)
            {
                var add = Encoding.UTF8.GetByteCount(lines[start + count]) + 1;
                if (count > 0 && bytes + add > ByteLimit) break;
                bytes += add;
                count++;
            }
            // 横幅をそろえるため、短い行は透明マスで埋めずにそのまま(左端はそろっている)
            var width = widths.Skip(start).Take(count).DefaultIfEmpty(0).Max();
            var text = header + string.Join("\n", lines.Skip(start).Take(count)) + footer;
            var rowTop = minY + start;
            var cx = minX + width * 0.5f - n * 0.5f;
            var cy = -(rowTop + count * 0.5f - n * 0.5f);
            result.Chunks.Add(new Chunk { Text = text, CenterCells = new Vector2(cx, cy), WidthCells = Math.Max(1, width) });
            if (Encoding.UTF8.GetByteCount(text) > NetworkSafety.NameByteLimit)
                Logger.Warn($"刀の絵が名前の上限を超えています: {Encoding.UTF8.GetByteCount(text)}バイト", nameof(Swordsman));
            start += count;
        }
        return result;
    }

    public static string Scar(float angle)
    {
        var deg = Mathf.RoundToInt(angle + 90f);
        return $"<size=260%><rotate={deg}><#8b0000>／</color></rotate></size>";
    }
}
