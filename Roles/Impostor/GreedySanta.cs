using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using AmongUs.GameOptions;
using UnityEngine;
using TownOfHost.Modules;
using TownOfHost.Roles.Core;
using TownOfHost.Roles.Core.Interfaces;

namespace TownOfHost.Roles.Impostor;

// 欲張りサンタ(Shellオリジナル):
// ・ファントムボタン1回目で網を構える(足が遅くなり、網は歩いた向きの斜め後ろに引く。網は周りにも見える)。構えている間は溜めが進み、届く距離が伸びる
// ・ファントムボタン2回目で、向いている方へ網を振る(構えたまま一定時間たつと自動で振る)。振った範囲にいた人を「全員」袋に詰める
// ・袋の中の人はマップの外に隠され、周りからは中身の分からない袋を担いでいるようにしか見えない。中の人数が多いほど足が遅くなる
// ・担いでいる間に、ほかの人(仲間のインポスター以外)が触れると袋が破れて、中の人は全員その場に出てきて助かる
// ・もう一度ファントムボタンを押すと袋を下ろし、中の人全員をその場でキルする。担げる時間を過ぎると強制的に下ろしてキルする
// 網と袋は名前欄の文字で描いた絵(全員に見える)。網は角度ごとに描き、名前の上限(800バイト)に収まるよう行で分けて最大4枚に載せる。
// ホスト側の服・名前・ペットの値は書き換えない(SetName と SnapTo だけを使う)。
public sealed class GreedySanta : RoleBase, IImpostor, IUsePhantomButton
{
    public static readonly SimpleRoleInfo RoleInfo =
        SimpleRoleInfo.Create(
            typeof(GreedySanta),
            player => new GreedySanta(player),
            CustomRoles.GreedySanta,
            () => RoleTypes.Phantom,
            CustomRoleTypes.Impostor,
            1003000,
            SetupOptionItem,
            "gsn",
            "#c8102e",
            OptionSort: (0, -22),
            from: From.TownOfHost_Shell,
            isNewRole: true
        );

    public GreedySanta(PlayerControl player) : base(RoleInfo, player)
    {
        context = new RoleAbilityContext(this);
    }

    static OptionItem OptionKillCooldown, OptionNetCooldown, OptionMinRange, OptionMaxRange, OptionChargeTime, OptionChargeSpeed,
        OptionCarryTime, OptionSlowPerPerson, OptionRescueRadius, OptionNetSize, OptionCanKill, OptionCanVent;
    enum OptionName
    {
        GreedySantaNetCooldown, GreedySantaMinRange, GreedySantaMaxRange, GreedySantaChargeTime, GreedySantaChargeSpeed,
        GreedySantaCarryTime, GreedySantaSlowPerPerson, GreedySantaRescueRadius, GreedySantaNetSize, GreedySantaCanKill
    }

    static void SetupOptionItem()
    {
        OptionKillCooldown = FloatOptionItem.Create(RoleInfo, 10, GeneralOption.KillCooldown, new(0f, 180f, 0.5f), 30f, false)
            .SetValueFormat(OptionFormat.Seconds);
        OptionNetCooldown = FloatOptionItem.Create(RoleInfo, 11, OptionName.GreedySantaNetCooldown, new(2.5f, 180f, 2.5f), 30f, false)
            .SetValueFormat(OptionFormat.Seconds);
        OptionMinRange = FloatOptionItem.Create(RoleInfo, 12, OptionName.GreedySantaMinRange, new(0.5f, 4f, 0.25f), 1.25f, false)
            .SetValueFormat(OptionFormat.Multiplier);
        OptionMaxRange = FloatOptionItem.Create(RoleInfo, 13, OptionName.GreedySantaMaxRange, new(0.5f, 6f, 0.25f), 2.75f, false)
            .SetValueFormat(OptionFormat.Multiplier);
        OptionChargeTime = FloatOptionItem.Create(RoleInfo, 14, OptionName.GreedySantaChargeTime, new(0.5f, 5f, 0.25f), 1.5f, false)
            .SetValueFormat(OptionFormat.Seconds);
        OptionChargeSpeed = FloatOptionItem.Create(RoleInfo, 15, OptionName.GreedySantaChargeSpeed, new(0.1f, 1f, 0.05f), 0.5f, false)
            .SetValueFormat(OptionFormat.Multiplier);
        OptionCarryTime = FloatOptionItem.Create(RoleInfo, 16, OptionName.GreedySantaCarryTime, new(5f, 60f, 1f), 20f, false)
            .SetValueFormat(OptionFormat.Seconds);
        // 1人につき、普段の速さからこの割合だけ遅くなる(いちばん遅くても普段の30%)
        OptionSlowPerPerson = FloatOptionItem.Create(RoleInfo, 17, OptionName.GreedySantaSlowPerPerson, new(0f, 0.5f, 0.05f), 0.2f, false)
            .SetValueFormat(OptionFormat.Multiplier);
        OptionRescueRadius = FloatOptionItem.Create(RoleInfo, 18, OptionName.GreedySantaRescueRadius, new(0.25f, 3f, 0.25f), 0.75f, false)
            .SetValueFormat(OptionFormat.Multiplier);
        OptionNetSize = FloatOptionItem.Create(RoleInfo, 19, OptionName.GreedySantaNetSize, new(0.5f, 2f, 0.05f), 1f, false)
            .SetValueFormat(OptionFormat.Multiplier);
        OptionCanKill = BooleanOptionItem.Create(RoleInfo, 20, OptionName.GreedySantaCanKill, true, false);
        OptionCanVent = BooleanOptionItem.Create(RoleInfo, 21, GeneralOption.CanVent, true, false);
    }

    readonly RoleAbilityContext context;
    bool disposed;
    bool CanAct => !disposed && context.CanAct;

    // 向き(最後に歩いた向き)
    Vector2 facing = Vector2.right;
    Vector2? lastPos;

    // 構え
    bool charging;
    float chargeStart;
    bool chargeFull;
    const float AutoSwingSeconds = 6f;

    // 振り
    bool swinging;
    float swingStart;
    float swingAngle;
    int swingFrame = -1;
    const int SwingFrames = 6;
    const float SwingFrameTime = 0.05f;
    const float SwingArc = 140f;
    const float SwingHold = 0.15f;

    // 袋の中の人
    readonly List<byte> captives = new();
    float carryUntil;
    float hideTimer;
    const float HideInterval = 0.5f;
    static readonly Vector2 HidePosition = new(-60f, 60f);   // 袋の中の人を隠す場所(マップの外)

    // 足の速さ(構えている間と、担いでいる間)
    float savedSpeed = -1f, forcedSpeed = -1f;

    // 見た目(全員に見える)。網は行で分けて最大4枚、袋は1枚目を使う。会議で消えるので試合に戻るたびに作り直す
    const int MaxTiles = 4;
    const float PoolSpawnDelay = 3f;
    const float SendInterval = 0.1f;
    readonly List<SantaTile> tiles = new();
    float poolSpawnAt = -1f;
    bool PoolReady => tiles.Count == MaxTiles && tiles.All(t => t.Created);
    string shownKey = "";
    Vector2 shownAt;
    float nextSendAt;

    static float ChargeTime => OptionChargeTime.GetFloat();
    float ChargeRatio => charging ? Mathf.Clamp01((Time.time - chargeStart) / ChargeTime) : 0f;
    static float RangeFor(float ratio) => Mathf.Lerp(OptionMinRange.GetFloat(), Mathf.Max(OptionMinRange.GetFloat(), OptionMaxRange.GetFloat()), ratio);

    public float CalculateKillCooldown() => OptionKillCooldown.GetFloat();
    public bool CanUseKillButton() => Player.IsAlive() && OptionCanKill.GetBool();
    public bool CanUseImpostorVentButton() => OptionCanVent.GetBool();
    public override bool OnEnterVent(PlayerPhysics physics, int ventId) => OptionCanVent.GetBool() && !charging && !swinging && captives.Count == 0;
    public override void ApplyGameOptions(IGameOptions opt) => AURoleOptions.PhantomCooldown = OptionNetCooldown.GetFloat();
    public override bool CanUseAbilityButton() => Player.IsAlive();
    bool IUsePhantomButton.IsPhantomRole => true;
    bool IUsePhantomButton.IsresetAfterKill => false;
    public override string GetAbilityButtonText()
        => GetString(captives.Count > 0 ? "GreedySantaDropButton" : charging ? "GreedySantaSwingButton" : "GreedySantaReadyButton");

    public override void OnDestroy()
    {
        StopCharge();
        ReleaseAll(false);
        RemovePool();
        disposed = true;
    }

    // ===== ファントムボタン: 構える → 振る → (捕まえたら)下ろす =====

    void IUsePhantomButton.OnClick(ref bool AdjustKillCooldown, ref bool? ResetCooldown)
    {
        AdjustKillCooldown = false;
        // 構えた時・捕まえた時はクールダウンを入れない(すぐにもう一度押せるように)
        ResetCooldown = false;
        if (AmongUsClient.Instance?.AmHost != true || !CanAct || swinging) return;
        if (!GameStates.IsInTask || GameStates.IsMeeting || GameStates.CalledMeeting) return;
        if (captives.Count > 0)
        {
            ResetCooldown = true;
            DropAndKill();
            return;
        }
        if (charging)
        {
            ResetCooldown = !Swing();
            return;
        }
        if (Player.inVent || OnLadder() || !PoolReady) return;
        charging = true;
        chargeStart = Time.time;
        chargeFull = false;
        SetSpeed(OptionChargeSpeed.GetFloat());
        Logger.Info($"{Player.GetNameWithRole().RemoveHtmlTags()} が網を構えた", nameof(GreedySanta));
        UtilsNotifyRoles.NotifyRoles(OnlyMeName: true, SpecifySeer: Player);
    }

    bool OnLadder() => Player.onLadder || Player.inMovingPlat
        || Player.MyPhysics == null || Player.MyPhysics.Animations.IsPlayingAnyLadderAnimation();

    /// <summary>網を振る。1人でも捕まえたら true</summary>
    bool Swing()
    {
        var ratio = ChargeRatio;
        StopCharge();
        var origin = Player.GetTruePosition();
        var range = RangeFor(ratio);
        var dir = facing.sqrMagnitude > 0.0001f ? facing.normalized : Vector2.right;
        var halfArc = SwingArc * 0.5f;

        var caught = PlayerCatch.AllAlivePlayerControls
            .Where(t => t != null && !Is(t) && t.IsAlive() && !t.inVent)
            .Where(t => !Player.IsTeammate(t) || SuddenDeathMode.NowSuddenDeathMode)
            .Select(t => (pc: t, offset: t.GetTruePosition() - origin))
            .Where(x => x.offset.magnitude <= range && x.offset.magnitude > 0.01f && Vector2.Angle(dir, x.offset) <= halfArc)
            .Where(x => !PhysicsHelpers.AnyNonTriggersBetween(origin, x.offset.normalized, x.offset.magnitude, Constants.ShipOnlyMask))
            .Select(x => x.pc)
            .ToList();

        Logger.Info($"{Player.GetNameWithRole().RemoveHtmlTags()} が網を振った 溜め={ratio:0.00} 距離={range:0.00} 捕まえた={caught.Count}人", nameof(GreedySanta));
        StartSwing(Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg);
        if (caught.Count == 0) return false;
        foreach (var pc in caught)
        {
            captives.Add(pc.PlayerId);
            pc.RpcSnapToForced(HideSpot(captives.Count - 1));
        }
        carryUntil = Time.time + OptionCarryTime.GetFloat();
        hideTimer = HideInterval;
        UpdateCarrySpeed();
        UtilsNotifyRoles.NotifyRoles(OnlyMeName: true, SpecifySeer: Player);
        return true;
    }

    /// <summary>ファントムボタン以外(自動で振った時)。捕まえられなかった時だけ、ここで待ち時間を入れる</summary>
    void SwingByItself()
    {
        if (!Swing()) Player.RpcResetAbilityCooldown();
    }

    void StopCharge()
    {
        if (!charging) return;
        charging = false;
        chargeFull = false;
        RestoreSpeed();
        if (!swinging) HideNet();
    }

    static Vector2 HideSpot(int index) => HidePosition + new Vector2(index * 3f, 0f);

    /// <summary>袋を下ろして、中の人全員をその場でキルする</summary>
    void DropAndKill()
    {
        var here = (Vector2)Player.transform.position;
        var victims = TakeCaptives();
        RestoreSpeed();
        Logger.Info($"{Player.GetNameWithRole().RemoveHtmlTags()} が袋を下ろした {victims.Count}人", nameof(GreedySanta));
        // 体を下ろした場所へ戻してから、少し待ってキルする(死体がその場に残るように)
        for (var i = 0; i < victims.Count; i++)
            victims[i].RpcSnapToForced(here + Spread(i, victims.Count));
        _ = new LateTask(() =>
        {
            if (!context.IsCurrent) return;
            foreach (var victim in victims)
            {
                if (victim == null || !victim.IsAlive()) continue;
                var killer = Player.IsAlive() ? Player : victim;
                CustomRoleManager.OnCheckMurder(killer, victim, victim, victim, true, deathReason: CustomDeathReason.Kill);
            }
            if (Player.IsAlive())
                _ = new LateTask(() => { if (Player.IsAlive()) Player.RpcSnapToForced(here); }, 0.12f, "GreedySantaRestorePosition", true);
        }, 0.25f, "GreedySantaDropKill", true);
        UtilsNotifyRoles.NotifyRoles(OnlyMeName: true, SpecifySeer: Player);
    }

    /// <summary>袋を破って、中の人全員をその場に出す(助かる)。atCarrier が false の時は体を戻さない(会議など)</summary>
    void ReleaseAll(bool atCarrier)
    {
        if (captives.Count == 0) return;
        var here = (Vector2)Player.transform.position;
        var freed = TakeCaptives();
        RestoreSpeed();
        if (atCarrier)
        {
            for (var i = 0; i < freed.Count; i++)
                if (freed[i] != null && freed[i].IsAlive()) freed[i].RpcSnapToForced(here + Spread(i, freed.Count));
        }
        if (!disposed && Player != null) UtilsNotifyRoles.NotifyRoles(OnlyMeName: true, SpecifySeer: Player);
    }

    List<PlayerControl> TakeCaptives()
    {
        var list = captives.Select(id => PlayerCatch.GetPlayerById(id)).Where(pc => pc != null && pc.Data != null && !pc.Data.Disconnected).ToList();
        captives.Clear();
        return list;
    }

    // 何人かを出す時に、少しずつずらす
    static Vector2 Spread(int index, int count)
    {
        if (count <= 1) return Vector2.zero;
        var angle = Mathf.PI * 2f * index / count;
        return new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * 0.35f;
    }

    void UpdateCarrySpeed()
    {
        if (captives.Count == 0) { RestoreSpeed(); return; }
        SetSpeed(Mathf.Max(0.3f, 1f - OptionSlowPerPerson.GetFloat() * captives.Count));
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
        // 遅くしている間にほかの役職が速さを変えていたら、そちらを優先する
        if (Main.AllPlayerSpeed.TryGetValue(Player.PlayerId, out var now) && Mathf.Abs(now - forcedSpeed) < 0.0001f)
        {
            Main.AllPlayerSpeed[Player.PlayerId] = savedSpeed;
            Player.MarkDirtySettings();
        }
        savedSpeed = forcedSpeed = -1f;
    }

    void TrackFacing()
    {
        var pos = Player.GetTruePosition();
        if (lastPos is Vector2 last)
        {
            var d = pos - last;
            // 瞬間移動は向きに入れない
            if (d.magnitude > 0.004f && d.magnitude < 1f) facing = d.normalized;
        }
        else if (facing == Vector2.right && Player.cosmetics.FlipX) facing = Vector2.left;
        lastPos = pos;
    }

    // ===== 毎フレーム =====

    public override void OnFixedUpdate(PlayerControl player)
    {
        if (!context.IsCurrent || !Is(player)) return;
        if (!CanAct)
        {
            StopCharge();
            swinging = false;
            // 担いだまま死んだ・試合が止まった時は、中の人をその場に出す
            if (captives.Count > 0) ReleaseAll(Player.IsAlive() || GameStates.IsInTask);
            if (!Player.IsAlive()) RemovePool();
            return;
        }
        EnsurePool();
        TrackFacing();
        if (captives.Count > 0) UpdateCarrying();

        if (swinging)
        {
            UpdateSwing();
            return;
        }
        if (charging)
        {
            if (Player.inVent || !GameStates.IsInTask)
            {
                StopCharge();
                return;
            }
            if (Time.time - chargeStart >= AutoSwingSeconds)
            {
                SwingByItself();
                return;
            }
            if (!chargeFull && ChargeRatio >= 1f)
            {
                chargeFull = true;
                UtilsNotifyRoles.NotifyRoles(OnlyMeName: true, SpecifySeer: Player);
            }
            // 構え: 網は向きの斜め後ろに引いておく
            var a = Mathf.Atan2(facing.y, facing.x) * Mathf.Rad2Deg + (facing.x >= 0f ? 70f : -70f);
            ShowNet(a, chargeFull);
            return;
        }
        if (captives.Count > 0) ShowSack();
    }

    void UpdateCarrying()
    {
        // いなくなった人(切断・ほかの理由で死亡)は袋から外す
        var before = captives.Count;
        captives.RemoveAll(id => PlayerCatch.GetPlayerById(id) is not PlayerControl pc || pc.Data == null || pc.Data.Disconnected || !pc.IsAlive());
        if (captives.Count == 0)
        {
            RestoreSpeed();
            if (!swinging) HideNet();
            UtilsNotifyRoles.NotifyRoles(OnlyMeName: true, SpecifySeer: Player);
            return;
        }
        if (captives.Count != before) UpdateCarrySpeed();

        // ほかの人(仲間のインポスター以外)が触れたら袋が破れる
        var here = Player.GetTruePosition();
        var rescuer = PlayerCatch.AllAlivePlayerControls
            .FirstOrDefault(t => t != null && !Is(t) && t.IsAlive() && !t.inVent && !captives.Contains(t.PlayerId)
                && (!Player.IsTeammate(t) || SuddenDeathMode.NowSuddenDeathMode)
                && Vector2.Distance(t.GetTruePosition(), here) <= OptionRescueRadius.GetFloat());
        if (rescuer != null)
        {
            Logger.Info($"{rescuer.GetNameWithRole().RemoveHtmlTags()} が袋を破って {captives.Count}人を助けた", nameof(GreedySanta));
            ReleaseAll(true);
            if (!swinging) HideNet();
            Player.RpcResetAbilityCooldown();
            return;
        }
        if (Time.time >= carryUntil)
        {
            Logger.Info("担げる時間を過ぎたので、袋を下ろした", nameof(GreedySanta));
            DropAndKill();
            if (!swinging) HideNet();
            Player.RpcResetAbilityCooldown();
            return;
        }
        // 袋の中の人が、隠し場所から歩いて出ないように戻し続ける
        hideTimer -= Time.fixedDeltaTime;
        if (hideTimer > 0f) return;
        hideTimer = HideInterval;
        for (var i = 0; i < captives.Count; i++)
        {
            var pc = PlayerCatch.GetPlayerById(captives[i]);
            if (pc == null) continue;
            var spot = HideSpot(i);
            if (Vector2.Distance(pc.GetTruePosition(), spot) > 1f) pc.RpcSnapToForced(spot);
        }
    }

    void StartSwing(float centerAngle)
    {
        swinging = true;
        swingStart = Time.time;
        swingAngle = centerAngle;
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
            HideNet();
            return;
        }
        if (frame == swingFrame) return;
        swingFrame = frame;
        // 左右どちらを向いていても、体の外側から内側へ振り下ろす向きにする
        var sign = Mathf.Cos(swingAngle * Mathf.Deg2Rad) >= 0f ? -1f : 1f;
        var from = swingAngle - sign * SwingArc * 0.5f;
        var a = from + sign * SwingArc * (frame / (float)SwingFrames);
        ShowNet(a, false, force: true);
    }

    // ===== 網と袋の表示 =====

    void ShowNet(float angle, bool full, bool force = false)
    {
        if (!PoolReady) return;
        const int step = 5;
        var q = ((Mathf.RoundToInt(angle / step) * step) % 360 + 360) % 360;
        var key = $"net:{q}:{full}";
        var home = (Vector2)Player.transform.position;
        if (!force && key == shownKey && (Time.time < nextSendAt || Vector2.Distance(home, shownAt) < 0.05f)) return;
        if (!force && Time.time < nextSendAt) return;
        nextSendAt = Time.time + SendInterval;

        if (tiles[0].DrawHeld(new(ClientArt.Net, NetArt.Length(OptionNetSize.GetFloat()), q, full ? 0xffd24au : 0xd6213bu, Flag: full), Player, NetArt.Cell(OptionNetSize.GetFloat())))
        {
            shownKey = key;
            shownAt = home;
            return;
        }
        var art = NetArt.Get(q, full, OptionNetSize.GetFloat());
        var dirUnit = (Vector2)(Quaternion.Euler(0f, 0f, q) * Vector3.right);
        var hand = home + new Vector2(0f, -0.1f);
        for (var i = 0; i < tiles.Count; i++)
        {
            if (i >= art.Chunks.Count)
            {
                if (key != shownKey) tiles[i].Hide();
                continue;
            }
            var chunk = art.Chunks[i];
            tiles[i].ShowCell(chunk.Text, hand, dirUnit * art.CenterCells, chunk.CenterCells, chunk.WidthCells);
        }
        if (art.Chunks.Count > tiles.Count)
            Logger.Warn($"網の絵が {art.Chunks.Count}枚に分かれました(載せられるのは{tiles.Count}枚)", nameof(GreedySanta));
        shownKey = key;
        shownAt = home;
    }

    void ShowSack()
    {
        if (!PoolReady) return;
        if (shownKey != "sack")
        {
            for (var i = 1; i < tiles.Count; i++) tiles[i].Hide();
            shownKey = "sack";
        }
        if (Time.time < nextSendAt) return;
        nextSendAt = Time.time + SendInterval;
        // 袋は背中側(歩いている向きと反対)に担ぐ
        var side = facing.x < -0.1f ? 0.45f : facing.x > 0.1f ? -0.45f : 0f;
        var body = (Vector2)Player.transform.position - Player.GetTruePosition();
        if (tiles[0].DrawOn(new(ClientArt.Sack, 0.75f), Player, new Vector2(side, 0.55f) - body)) return;
        tiles[0].ShowSack(Player.GetTruePosition() + new Vector2(side, 0.55f));
    }

    void HideNet()
    {
        shownKey = "";
        foreach (var t in tiles) t.Hide();
    }

    void EnsurePool()
    {
        if (tiles.Count == MaxTiles && tiles.All(t => !t.Failed)) return;
        if (tiles.Count > 0) RemovePool();
        if (poolSpawnAt < 0f) { poolSpawnAt = Time.time + PoolSpawnDelay; return; }
        if (Time.time < poolSpawnAt) return;
        poolSpawnAt = -1f;
        for (var i = 0; i < MaxTiles; i++) tiles.Add(new SantaTile());
    }

    void RemovePool()
    {
        foreach (var t in tiles) t.Despawn();
        tiles.Clear();
        poolSpawnAt = -1f;
        shownKey = "";
    }

    // 会議では、袋の中の人は助かる(会議の場所へ全員集まるので、体は戻さない)
    void ClearForMeeting()
    {
        StopCharge();
        swinging = false;
        ReleaseAll(false);
        RemovePool();
    }

    public override void OnReportDeadBody(PlayerControl reporter, NetworkedPlayerInfo target) => ClearForMeeting();
    public override void OnStartMeeting() => ClearForMeeting();

    public override string GetLowerText(PlayerControl seer, PlayerControl seen = null, bool isForMeeting = false, bool isForHud = false)
    {
        seen ??= seer;
        if (isForMeeting || !Is(seer) || !Is(seen) || !Player.IsAlive()) return "";
        if (!PoolReady) return Utils.ColorString(Color.gray, GetString("GreedySantaPreparing"));
        if (captives.Count > 0)
            return Utils.ColorString(RoleInfo.RoleColor, string.Format(GetString("GreedySantaCarrying"), captives.Count));
        if (charging) return Utils.ColorString(RoleInfo.RoleColor, GetString(chargeFull ? "GreedySantaChargeFull" : "GreedySantaCharging"));
        return "";
    }
}

/// <summary>欲張りサンタの網と袋を載せる見た目用オブジェクト(全員に見える)</summary>
public sealed class SantaTile : CustomNetObject
{
    static readonly Vector2 ParkPosition = new(50f, 50f);
    string art = "";
    Vector2 offset = new(0f, 0.5f);
    float cellWorld = -1f;
    float sackSize = -1f;   // 袋の大きさ(%)。初めて描いた時に実際の幅から合わせる
    Vector2 lastSentPos = new(float.NaN, float.NaN);

    public bool Created { get; private set; }
    public bool Failed { get; private set; }
    /// <summary>1マスの大きさ(ワールド座標)。まだ測っていない時は -1</summary>
    public float CellWorld => cellWorld;

    public SantaTile() => CreateNetObject(ParkPosition);

    protected override bool ClientDrawn => true;
    protected override void OnDrawn() => Created = true;

    /// <summary>クライアントモードの絵を who の手元に出す。cell は1マスの大きさ(当たる範囲をホストモードと合わせるため)</summary>
    public bool DrawHeld(ClientLook look, PlayerControl who, float cell)
    {
        if (!Drawn) return false;
        cellWorld = cell;
        return DrawOn(look, who, new Vector2(0f, -0.1f));
    }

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

    // ホストの画面に残るホスト自身の帽子・ペットなどを消す(通信はしない・服の値は書き換えない)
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

    /// <summary>網の一部を置く。hand から gridCells(マス)先が網全体の中心、centerCells はこの部分の中心(全体の中心からのマス数)</summary>
    public void ShowCell(string text, Vector2 hand, Vector2 gridCells, Vector2 centerCells, int widthCells)
    {
        if (!Created) return;
        if (text != art)
        {
            art = text;
            HideCosmetics(); // 帽子などは後から読み込まれて表示されることがあるので、絵を変えるたびに消し直す
            SetName(NameArtLift.Wrap(text));
            var width = Measure(NameArtLift.ArtLines(text));
            if (width > 0f && widthCells > 0) cellWorld = width / widthCells;
        }
        var cell = cellWorld > 0f ? cellWorld : 0.06f;
        Send(hand + (gridCells + centerCells) * cell - offset);
    }

    public void ShowSack(Vector2 center)
    {
        if (!Created) return;
        var text = NetArt.Sack(sackSize > 0f ? sackSize : 100f);
        if (text != art)
        {
            art = text;
            HideCosmetics();
            SetName(NameArtLift.Wrap(text));
            var drawn = Measure(NameArtLift.ArtLines(text));
            // 初めて描いた時だけ、実際の横幅から大きさを合わせ直す
            if (sackSize < 0f && drawn > 0f)
            {
                const float SackWidth = 0.7f;
                sackSize = Mathf.Clamp(100f * SackWidth / drawn, 20f, 600f);
                art = NetArt.Sack(sackSize);
                SetName(NameArtLift.Wrap(art));
                Measure(NameArtLift.ArtLines(art));
            }
        }
        Send(center - offset);
    }

    void Send(Vector2 target)
    {
        if (!float.IsNaN(lastSentPos.x) && (target - lastSentPos).sqrMagnitude <= 0.0004f) return;
        lastSentPos = target;
        SnapToPosition(target);
    }

    public void Hide()
    {
        if (Drawn) { EndDraw(); return; }
        if (!Created || art == "") return;
        art = "";
        SetName("");
        lastSentPos = ParkPosition;
        SnapToPosition(ParkPosition);
    }

    // 文字は体から離れた所に出る(MODなしの人に体を見せないため。NameArtLift)ので、絵の行だけを測る
    float Measure(int artLines)
    {
        try
        {
            if (!NameArtLift.TryMeasureOffset(PlayerControl, artLines, out var o, out var size) || size.x <= 0f) return -1f;
            offset = o;
            return size.x;
        }
        catch { return -1f; }
    }
}

/// <summary>網と袋のドット絵。網は角度ごとに描いて、名前の上限に収まるよう行で分ける</summary>
public static class NetArt
{
    public sealed class Chunk
    {
        public string Text;
        public Vector2 CenterCells; // 網全体の中心からのずれ(マス、上が+)
        public int WidthCells;
    }
    public sealed class Rendered
    {
        public List<Chunk> Chunks = new();
        public float CenterCells; // 手元から網の中心までの距離(マス)
    }

    // o:縁 t:柄 r:輪 R:輪(溜め完了) m:網目
    static readonly Dictionary<char, string> Colors = new()
    {
        ['o'] = "#111", ['t'] = "#8a5a2b", ['r'] = "#d6213b", ['R'] = "#ffd24a", ['m'] = "#ffffffcc",
    };
    const int N = 24;           // マス数
    const int ByteLimit = 760;  // 名前の上限(800)から、体を離す空行(NameArtLift、30バイト)と余裕を引いた値
    const float Span = 1.04f;   // マス目の範囲(網の長さ 1 に対して)
    const float HoopCenter = 0.74f, HoopRadius = 0.24f, Rim = 0.035f;

    static readonly Dictionary<string, Rendered> Cache = new();

    public static Rendered Get(int angle, bool full, float size)
    {
        var key = $"{angle}:{full}:{size:0.00}";
        if (Cache.TryGetValue(key, out var r)) return r;
        if (Cache.Count > 300) Cache.Clear();
        r = Render(angle, full, size);
        Cache[key] = r;
        return r;
    }

    // 網の形。u: 柄の端(0)から輪の先(1)へ、v: 横方向
    static char Sample(float u, float v, float outline, bool full)
    {
        var d = Mathf.Sqrt((u - HoopCenter) * (u - HoopCenter) + v * v);
        if (Mathf.Abs(d - HoopRadius) <= Rim) return full ? 'R' : 'r';
        if (d < HoopRadius) return 'm';
        if (u < -0.02f || u > HoopCenter - HoopRadius + 0.02f) return '.';
        const float half = 0.035f;
        if (Mathf.Abs(v) > half + outline) return '.';
        if (Mathf.Abs(v) > half) return 'o';
        return 't';
    }

    /// <summary>クライアントモードの大きさ: 1マスと、手元から輪の先までの長さ(ワールド)</summary>
    public static float Cell(float size) => Mathf.RoundToInt(1450f * size / N) * NameArtLift.CellPerPercent;
    public static float Length(float size) => N / Span * Cell(size);

    static Rendered Render(int angle, bool full, float size)
    {
        var rad = angle * Mathf.Deg2Rad;
        float c = Mathf.Cos(rad), s = Mathf.Sin(rad);
        var outline = 0.8f / N;
        var grid = new char[N, N];
        for (var y = 0; y < N; y++)
            for (var x = 0; x < N; x++)
            {
                var px = ((x + 0.5f) / N - 0.5f) * Span;
                var py = -(((y + 0.5f) / N - 0.5f) * Span);
                grid[y, x] = Sample(px * c + py * s + 0.49f, -px * s + py * c, outline, full);
            }

        int minX = N, maxX = -1, minY = N, maxY = -1;
        for (var y = 0; y < N; y++)
            for (var x = 0; x < N; x++)
            {
                if (grid[y, x] == '.') continue;
                minX = Math.Min(minX, x);
                maxX = Math.Max(maxX, x);
                minY = Math.Min(minY, y);
                maxY = Math.Max(maxY, y);
            }
        var result = new Rendered { CenterCells = 0.49f * N / Span };
        if (maxY < 0) return result;

        // 1マスの大きさ(剣士の刀と同じ決め方。設定の「網の大きさ」で変えられる)
        var sizePercent = Mathf.RoundToInt(1450f * size / N);
        var header = $"<size={sizePercent}%><line-height=0.8em><mspace=0.8em>";
        const string footer = "</mspace></line-height></size>";
        var baseBytes = Encoding.UTF8.GetByteCount(header + footer);

        // 行の長さをそろえる(中央寄せで行がずれないように、右端まで透明マスで埋める)
        var width = maxX - minX + 1;
        var lines = new List<string>();
        for (var y = minY; y <= maxY; y++)
        {
            var sb = new StringBuilder();
            char? current = null;
            for (var x = minX; x <= maxX; x++)
            {
                var k = grid[y, x];
                if (current != k)
                {
                    sb.Append(k == '.' ? "<#0000>" : $"<{Colors[k]}>");
                    current = k;
                }
                sb.Append(k switch { '.' => '.', 'm' => '+', _ => '■' });
            }
            lines.Add(sb.ToString());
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
            var text = header + string.Join("\n", lines.Skip(start).Take(count)) + footer;
            var rowTop = minY + start;
            var cx = minX + width * 0.5f - N * 0.5f;
            var cy = -(rowTop + count * 0.5f - N * 0.5f);
            result.Chunks.Add(new Chunk { Text = text, CenterCells = new Vector2(cx, cy), WidthCells = width });
            if (Encoding.UTF8.GetByteCount(text) > NetworkSafety.NameByteLimit)
                Logger.Warn($"網の絵が名前の上限を超えています: {Encoding.UTF8.GetByteCount(text)}バイト", nameof(GreedySanta));
            start += count;
        }
        return result;
    }

    // 袋: 白い袋に赤いひも
    static readonly string[] SackRows =
    {
        "..rr..",
        "..rr..",
        ".wwww.",
        "wwwwww",
        "wwwwww",
        "wwwwww",
        ".wwww.",
    };

    // 名前は800バイトまでなので、同じ色が続くところは色の指定を1回にまとめる
    public static string Sack(float size)
    {
        var sb = new StringBuilder($"<size={Mathf.RoundToInt(size)}%><line-height=0.8em><mspace=0.8em>");
        for (var y = 0; y < SackRows.Length; y++)
        {
            if (y > 0) sb.Append('\n');
            var row = SackRows[y];
            var x = 0;
            while (x < row.Length)
            {
                var c = row[x];
                var end = x;
                while (end < row.Length && row[end] == c) end++;
                var run = end - x;
                if (c == '.') sb.Append("<#0000>").Append('.', run).Append("</color>");
                else sb.Append(c == 'r' ? "<#d6213b>" : "<#f4ecd8>").Append('■', run).Append("</color>");
                x = end;
            }
        }
        return sb.Append("</mspace></line-height></size>").ToString();
    }
}
