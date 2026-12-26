using System.Collections.Generic;
using System.Linq;
using System.Text;
using AmongUs.GameOptions;
using UnityEngine;
using TownOfHost.Modules;
using TownOfHost.Roles.Core;
using TownOfHost.Roles.Core.Interfaces;

namespace TownOfHost.Roles.Impostor;

// バブルボマー(Shellオリジナル):
// ・ファントムボタンで、歩いた向きにシャボン玉をまっすぐ飛ばす(ゆっくり。見ていればよけられる)。壁か一定の距離で消える
// ・誰かに当たると、その人を閉じ込めて「誘拐」する(全員にキルフラッシュとメッセージ)。泡は壁に跳ね返りながらランダムに進み、中の人も一緒に運ばれる
// ・爆発する前に、ほかの人が泡に触れれば泡が割れて助かる。間に合わなければ爆発し、中の人と、そのとき近くにいた人(バブルボマー自身も)が死ぬ
// 泡は名前欄の文字で描いた絵(全員に見える)。ホスト側の服・名前・ペットの値は書き換えない(SetName と SnapTo だけを使う)。
public sealed class BubbleBomber : RoleBase, IImpostor, IUsePhantomButton
{
    public static readonly SimpleRoleInfo RoleInfo =
        SimpleRoleInfo.Create(
            typeof(BubbleBomber),
            player => new BubbleBomber(player),
            CustomRoles.BubbleBomber,
            () => RoleTypes.Phantom,
            CustomRoleTypes.Impostor,
            1002900,
            SetupOptionItem,
            "bbm",
            "#7fd3ff",
            OptionSort: (0, -21),
            from: From.TownOfHost_Shell,
            isNewRole: true
        );

    public BubbleBomber(PlayerControl player) : base(RoleInfo, player)
    {
        context = new RoleAbilityContext(this);
    }

    static OptionItem OptionKillCooldown, OptionBubbleCooldown, OptionShotSpeed, OptionShotRange, OptionFuseTime, OptionDriftSpeed,
        OptionBlastRadius, OptionRescueRadius, OptionCanVent;
    enum OptionName
    {
        BubbleBomberCooldown, BubbleBomberShotSpeed, BubbleBomberShotRange, BubbleBomberFuseTime, BubbleBomberDriftSpeed,
        BubbleBomberBlastRadius, BubbleBomberRescueRadius
    }

    static void SetupOptionItem()
    {
        OptionKillCooldown = FloatOptionItem.Create(RoleInfo, 10, GeneralOption.KillCooldown, new(0f, 180f, 0.5f), 30f, false)
            .SetValueFormat(OptionFormat.Seconds);
        OptionBubbleCooldown = FloatOptionItem.Create(RoleInfo, 11, OptionName.BubbleBomberCooldown, new(2.5f, 180f, 2.5f), 30f, false)
            .SetValueFormat(OptionFormat.Seconds);
        OptionShotSpeed = FloatOptionItem.Create(RoleInfo, 12, OptionName.BubbleBomberShotSpeed, new(0.5f, 6f, 0.25f), 2f, false)
            .SetValueFormat(OptionFormat.Multiplier);
        OptionShotRange = FloatOptionItem.Create(RoleInfo, 13, OptionName.BubbleBomberShotRange, new(2f, 20f, 0.5f), 8f, false)
            .SetValueFormat(OptionFormat.Multiplier);
        OptionFuseTime = FloatOptionItem.Create(RoleInfo, 14, OptionName.BubbleBomberFuseTime, new(3f, 30f, 1f), 10f, false)
            .SetValueFormat(OptionFormat.Seconds);
        OptionDriftSpeed = FloatOptionItem.Create(RoleInfo, 15, OptionName.BubbleBomberDriftSpeed, new(0.25f, 4f, 0.25f), 1f, false)
            .SetValueFormat(OptionFormat.Multiplier);
        OptionBlastRadius = FloatOptionItem.Create(RoleInfo, 16, OptionName.BubbleBomberBlastRadius, new(0.5f, 5f, 0.25f), 1.5f, false)
            .SetValueFormat(OptionFormat.Multiplier);
        OptionRescueRadius = FloatOptionItem.Create(RoleInfo, 17, OptionName.BubbleBomberRescueRadius, new(0.25f, 3f, 0.25f), 0.75f, false)
            .SetValueFormat(OptionFormat.Multiplier);
        OptionCanVent = BooleanOptionItem.Create(RoleInfo, 18, GeneralOption.CanVent, true, false);
    }

    readonly RoleAbilityContext context;
    bool disposed;
    bool CanAct => !disposed && context.CanAct;

    public float CalculateKillCooldown() => OptionKillCooldown.GetFloat();
    public bool CanUseKillButton() => Player.IsAlive();
    public bool CanUseImpostorVentButton() => OptionCanVent.GetBool();
    public override void ApplyGameOptions(IGameOptions opt) => AURoleOptions.PhantomCooldown = OptionBubbleCooldown.GetFloat();
    public override bool CanUseAbilityButton() => Player.IsAlive();
    bool IUsePhantomButton.IsPhantomRole => true;
    bool IUsePhantomButton.IsresetAfterKill => false;
    public override string GetAbilityButtonText() => GetString("BubbleBomberButton");

    // 向き(最後に歩いた向き)
    Vector2 facing = Vector2.right;
    Vector2? lastPos;

    // 泡
    enum State { None, Flying, Captured }
    State state = State.None;
    Vector2 bubblePos;      // 泡の中心(足元の位置で持つ。壁や当たりの判定もこの位置で行う)
    Vector2 bubbleDir;
    float traveled;
    byte victimId = byte.MaxValue;
    Vector2 victimBodyOffset;
    float explodeAt;
    float sendTimer;

    // 見た目(全員に見える)。会議で消えるので試合に戻るたびに作り直す
    const float PoolSpawnDelay = 3f;
    const float SendInterval = 0.15f;
    const float HitRadius = 0.55f;
    const float WallMargin = 0.3f;
    BubbleTile tile;
    float poolSpawnAt = -1f;

    public override void OnDestroy()
    {
        Release(false);
        RemovePool();
        disposed = true;
    }

    // ===== 発射 =====

    void IUsePhantomButton.OnClick(ref bool AdjustKillCooldown, ref bool? ResetCooldown)
    {
        AdjustKillCooldown = false;
        ResetCooldown = false;
        if (AmongUsClient.Instance?.AmHost != true || !CanAct) return;
        if (!GameStates.IsInTask || GameStates.IsMeeting || GameStates.CalledMeeting) return;
        // 泡は一度に1つまで。見た目の準備ができていない時も撃たない
        if (state != State.None || tile is not { Created: true } || Player.inVent) return;
        if (ClientAim.TryGet(Player, out var aim)) facing = aim;
        var dir = facing.sqrMagnitude > 0.0001f ? facing.normalized : Vector2.right;
        state = State.Flying;
        bubblePos = Player.GetTruePosition() + dir * 0.6f;
        bubbleDir = dir;
        traveled = 0f;
        sendTimer = 0f;
        ResetCooldown = true;
        Logger.Info($"{Player.GetNameWithRole().RemoveHtmlTags()} がシャボン玉を飛ばした", nameof(BubbleBomber));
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
        else if (Player.cosmetics.FlipX) facing = Vector2.left;
        lastPos = pos;
        if (state == State.None && tile is { Created: true }) ClientAim.Want(Player, AimStyle.Guide);
        if (ClientAim.TryGet(Player, out var aim)) facing = aim;
    }

    // ===== 毎フレーム =====

    public override void OnFixedUpdate(PlayerControl player)
    {
        if (!context.IsCurrent || !Is(player)) return;
        var inTask = GameStates.InGame && GameStates.IsInTask && !GameStates.IsMeeting && !GameStates.CalledMeeting && !GameStates.IsEnded
            && CustomWinnerHolder.WinnerTeam == CustomWinner.Default;
        if (!inTask)
        {
            Release(false);
            return;
        }
        // 撃てる時だけ見た目を用意する。撃ったあとにバブルボマーが死んでも、出ている泡は最後まで動かす
        if (CanAct) { EnsurePool(); TrackFacing(); }
        switch (state)
        {
            case State.Flying: UpdateFlying(Time.fixedDeltaTime); break;
            case State.Captured: UpdateCaptured(Time.fixedDeltaTime); break;
        }
    }

    void UpdateFlying(float dt)
    {
        var step = OptionShotSpeed.GetFloat() * dt;
        // 壁に当たったら割れる(外れ)
        if (PhysicsHelpers.AnyNonTriggersBetween(bubblePos, bubbleDir, step + WallMargin, Constants.ShipOnlyMask))
        {
            Miss();
            return;
        }
        bubblePos += bubbleDir * step;
        traveled += step;
        var hit = PlayerCatch.AllAlivePlayerControls
            .Where(t => t != null && !Is(t) && t.IsAlive() && !t.inVent)
            .Where(t => !Player.IsTeammate(t) || SuddenDeathMode.NowSuddenDeathMode)
            .Select(t => (pc: t, d: Vector2.Distance(t.GetTruePosition(), bubblePos)))
            .Where(x => x.d <= HitRadius)
            .OrderBy(x => x.d)
            .Select(x => x.pc)
            .FirstOrDefault();
        if (hit != null)
        {
            Capture(hit);
            return;
        }
        if (traveled >= OptionShotRange.GetFloat())
        {
            Miss();
            return;
        }
        Send(-1);
    }

    void Miss()
    {
        Logger.Info("シャボン玉は誰にも当たらずに割れた", nameof(BubbleBomber));
        state = State.None;
        tile?.Hide();
    }

    void Capture(PlayerControl target)
    {
        state = State.Captured;
        victimId = target.PlayerId;
        bubblePos = target.GetTruePosition();
        victimBodyOffset = (Vector2)target.transform.position - bubblePos;
        bubbleDir = RandomDirection();
        explodeAt = Time.time + OptionFuseTime.GetFloat();
        sendTimer = 0f;
        Logger.Info($"{target.GetNameWithRole().RemoveHtmlTags()} がシャボン玉に誘拐された", nameof(BubbleBomber));
        Utils.AllPlayerKillFlash();
        Utils.SendMessage(GetString("BubbleBomberKidnapped"), byte.MaxValue, Utils.ColorString(RoleInfo.RoleColor, GetString("BubbleBomberTitle")));
        Send(Mathf.CeilToInt(OptionFuseTime.GetFloat()));
    }

    void UpdateCaptured(float dt)
    {
        var victim = PlayerCatch.GetPlayerById(victimId);
        if (victim == null || !victim.IsAlive() || victim.Data == null || victim.Data.Disconnected)
        {
            Release(false);
            return;
        }
        // ほかの人が泡に触れたら割れて助かる(バブルボマーと、その仲間のインポスターは割れない)
        var rescuer = PlayerCatch.AllAlivePlayerControls
            .FirstOrDefault(t => t != null && t.PlayerId != victimId && !Is(t) && t.IsAlive() && !t.inVent
                && (!Player.IsTeammate(t) || SuddenDeathMode.NowSuddenDeathMode)
                && Vector2.Distance(t.GetTruePosition(), bubblePos) <= OptionRescueRadius.GetFloat());
        if (rescuer != null)
        {
            Logger.Info($"{rescuer.GetNameWithRole().RemoveHtmlTags()} がシャボン玉を割って {victim.GetNameWithRole().RemoveHtmlTags()} を助けた", nameof(BubbleBomber));
            Release(true);
            return;
        }
        if (Time.time >= explodeAt)
        {
            Explode();
            return;
        }
        // 壁に跳ね返りながらランダムに進む
        var step = OptionDriftSpeed.GetFloat() * dt;
        if (PhysicsHelpers.AnyNonTriggersBetween(bubblePos, bubbleDir, step + WallMargin, Constants.ShipOnlyMask))
            bubbleDir = BounceDirection();
        else
            bubblePos += bubbleDir * step;
        var left = Mathf.CeilToInt(explodeAt - Time.time);
        if (Send(left)) victim.RpcSnapToForced(bubblePos + victimBodyOffset);
    }

    Vector2 RandomDirection()
    {
        var angle = Random.Range(0f, Mathf.PI * 2f);
        return new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
    }

    // 壁に当たった時の新しい向き。壁の無い向きを何回か探し、見つからなければ反対向き
    Vector2 BounceDirection()
    {
        for (var i = 0; i < 12; i++)
        {
            var dir = RandomDirection();
            if (Vector2.Dot(dir, bubbleDir) > 0.3f) continue;
            if (!PhysicsHelpers.AnyNonTriggersBetween(bubblePos, dir, 0.8f, Constants.ShipOnlyMask)) return dir;
        }
        return -bubbleDir;
    }

    void Explode()
    {
        var center = bubblePos;
        var radius = OptionBlastRadius.GetFloat();
        var victim = PlayerCatch.GetPlayerById(victimId);
        state = State.None;
        victimId = byte.MaxValue;
        tile?.Hide();
        // 中の人と、近くにいた人(バブルボマー自身・仲間も含む)。バブルボマー自身は最後に倒す
        var targets = PlayerCatch.AllAlivePlayerControls
            .Where(t => t != null && t.IsAlive() && !t.inVent)
            .Where(t => t == victim || Vector2.Distance(t.GetTruePosition(), center) <= radius)
            .OrderBy(t => Is(t) ? 1 : 0)
            .ToList();
        Logger.Info($"シャボン玉が爆発 巻き込み={targets.Count}人", nameof(BubbleBomber));
        var home = (Vector2)Player.transform.position;
        var killedOthers = false;
        foreach (var target in targets)
        {
            if (!target.IsAlive()) continue;
            if (Is(target))
            {
                CustomRoleManager.OnCheckMurder(Player, Player, Player, Player, true, deathReason: CustomDeathReason.Bombed);
                continue;
            }
            // バブルボマーが死んでいる時は、巻き込まれた人自身の死として扱う
            var killer = Player.IsAlive() ? Player : target;
            CustomRoleManager.OnCheckMurder(killer, target, target, target, true, deathReason: CustomDeathReason.Bombed);
            if (killer == Player) killedOthers = true;
        }
        // キルの動きで体が相手の所へ動くことがあるので、元の場所へ戻す
        if (killedOthers)
            _ = new LateTask(() => { if (Player.IsAlive()) Player.RpcSnapToForced(home); }, 0.12f, "BubbleBomberRestorePosition", true);
    }

    /// <summary>泡を消す。rescued のときは、助かったことを全員に知らせる</summary>
    void Release(bool rescued)
    {
        if (state == State.None) return;
        state = State.None;
        victimId = byte.MaxValue;
        tile?.Hide();
        if (rescued)
            Utils.SendMessage(GetString("BubbleBomberRescued"), byte.MaxValue, Utils.ColorString(RoleInfo.RoleColor, GetString("BubbleBomberTitle")));
    }

    /// <summary>泡の見た目を送る(送る間隔の時だけ)。送った時は true</summary>
    bool Send(int count)
    {
        sendTimer -= Time.fixedDeltaTime;
        if (sendTimer > 0f) return false;
        sendTimer = SendInterval;
        tile?.Show(bubblePos, count);
        return true;
    }

    void EnsurePool()
    {
        if (tile != null && !tile.Failed) return;
        if (tile != null) RemovePool();
        if (poolSpawnAt < 0f) { poolSpawnAt = Time.time + PoolSpawnDelay; return; }
        if (Time.time < poolSpawnAt) return;
        poolSpawnAt = -1f;
        tile = new BubbleTile();
    }

    void RemovePool()
    {
        tile?.Despawn();
        tile = null;
        poolSpawnAt = -1f;
    }

    public override void OnStartMeeting()
    {
        Release(false);
        RemovePool();
    }
    public override void OnReportDeadBody(PlayerControl reporter, NetworkedPlayerInfo target)
    {
        Release(false);
        RemovePool();
    }

    public override string GetLowerText(PlayerControl seer, PlayerControl seen = null, bool isForMeeting = false, bool isForHud = false)
    {
        seen ??= seer;
        if (isForMeeting || !Is(seer) || !Is(seen) || !Player.IsAlive()) return "";
        if (tile is not { Created: true }) return Utils.ColorString(Color.gray, GetString("BubbleBomberPreparing"));
        return "";
    }
}

/// <summary>シャボン玉の見た目(全員に見える)。丸い泡と、誘拐中は真ん中に爆発までの秒数</summary>
public sealed class BubbleTile : CustomNetObject
{
    static readonly Vector2 ParkPosition = new(50f, 50f);
    const int Grid = 11;
    const float TargetWidth = 1.3f;   // 泡の直径(ワールド)
    string art = "";
    Vector2 offset = new(0f, 0.5f);
    float sizePercent = 100f;
    bool calibrated;
    Vector2 lastSentPos = new(float.NaN, float.NaN);

    public bool Created { get; private set; }
    public bool Failed { get; private set; }

    public BubbleTile() => CreateNetObject(ParkPosition);

    protected override bool ClientDrawn => true;
    protected override void OnDrawn() => Created = true;

    protected override void OnCreated()
    {
        try { PlayerControl.cosmetics.currentBodySprite.BodySprite.color = Color.clear; } catch { }
        try { PlayerControl.cosmetics.colorBlindText.color = Color.clear; } catch { }
        HideCosmetics();
        SetName("");
        Created = true;
        SnapToPosition(ParkPosition);
    }

    protected override void OnCreateFailed() => Failed = true;

    // ホストの画面に残るホスト自身の帽子・ペットなどを消す(通信はしない)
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

    /// <summary>center(足元の位置)を中心に泡を出す。count が 0 以上なら真ん中に数字を出す</summary>
    public void Show(Vector2 center, int count)
    {
        if (!Created) return;
        if (DrawAt(new(ClientArt.Bubble, TargetWidth, Number: count), center + new Vector2(0f, 0.35f))) return;
        var text = Render(count, sizePercent);
        if (text != art)
        {
            art = text;
            HideCosmetics();
            SetName(NameArtLift.Wrap(text));
            var width = Measure();
            // 最初の1回だけ、実際に描かれた横幅から大きさを合わせ直す
            if (!calibrated && width > 0f)
            {
                calibrated = true;
                sizePercent = Mathf.Clamp(sizePercent * TargetWidth / width, 20f, 600f);
                art = Render(count, sizePercent);
                SetName(NameArtLift.Wrap(art));
                Measure();
            }
            lastSentPos = new(float.NaN, float.NaN);
        }
        // 足元より少し上(体の真ん中あたり)に泡を出す
        var target = center + new Vector2(0f, 0.35f) - offset;
        if ((target - lastSentPos).sqrMagnitude > 0.0004f || float.IsNaN(lastSentPos.x))
        {
            lastSentPos = target;
            SnapToPosition(target);
        }
    }

    public void Hide()
    {
        if (!Created) return;
        if (Drawn) { EndDraw(); return; }
        if (art != "") { art = ""; SetName(""); }
        lastSentPos = ParkPosition;
        SnapToPosition(ParkPosition);
    }

    float Measure()
    {
        try
        {
            // 文字は体から離れた所に出る(NameArtLift)ので、泡の行だけを測る
            if (!NameArtLift.TryMeasureOffset(PlayerControl, Grid, out var o, out var size) || size.x <= 0f) return -1f;
            offset = o;
            return size.x;
        }
        catch { return -1f; }
    }

    // 丸い輪(■を等幅で並べる)。数字は真ん中の行に白で入れる
    static string Render(int count, float sizePercent)
    {
        var r = (Grid - 1) / 2f;
        var number = count >= 0 ? count.ToString() : "";
        var numberStart = Grid / 2 - (number.Length - 1) / 2 - (number.Length > 1 ? 0 : 0);
        var sb = new StringBuilder();
        sb.Append($"<size={Mathf.RoundToInt(sizePercent)}%><line-height=0.8em><mspace=0.8em><#9fe3ffcc>");
        for (var y = 0; y < Grid; y++)
        {
            if (y > 0) sb.Append('\n');
            for (var x = 0; x < Grid; x++)
            {
                if (y == Grid / 2 && number.Length > 0 && x >= numberStart && x < numberStart + number.Length)
                {
                    sb.Append("<#ffffff>").Append(number[x - numberStart]).Append("</color>");
                    continue;
                }
                var d = Mathf.Sqrt((x - r) * (x - r) + (y - r) * (y - r));
                // 輪と、左上に小さな光
                var ring = Mathf.Abs(d - r) < 0.55f;
                var shine = (x == 3 && y == 2) || (x == 2 && y == 3);
                sb.Append(ring ? '■' : shine ? '■' : ' ');
            }
        }
        sb.Append("</color></mspace></line-height></size>");
        return sb.ToString();
    }
}
