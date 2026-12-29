using System.Linq;
using AmongUs.GameOptions;
using Hazel;
using UnityEngine;
using TownOfHost.Modules;
using TownOfHost.Roles.Core;
using TownOfHost.Roles.Core.Interfaces;
using TownOfHost.Roles.Impostor;

namespace TownOfHost.Roles.Neutral;

// 爆弾回し屋(Shellオリジナル): キルボタンで近くの人に時限爆弾を渡す。
// 爆弾を持っている人は、ほかの人に触れると爆弾が移る(EHR のホットポテトを参考: 一番近い人へ・直前の持ち主には返せない・1秒に1回まで・持っている人は足が速い)。
// 爆弾回し屋も、ほかの人と同じように爆弾をもらい、爆発に巻き込まれる(自分が死んだ分は人数に入れず、死んだら勝てない)。
// 残り秒数が0になると、その時の持ち主が死ぬ。自分の爆弾で設定人数が死んだら単独勝利。
// 爆弾の上の残り秒数は、全員に見える見た目用オブジェクト(火薬師の FireworkTile: SetName と SnapTo だけ)で出す。
public sealed class BombPasser : RoleBase, IKiller
{
    public static readonly SimpleRoleInfo RoleInfo =
        SimpleRoleInfo.Create(
            typeof(BombPasser),
            player => new BombPasser(player),
            CustomRoles.BombPasser,
            () => RoleTypes.Impostor,
            CustomRoleTypes.Neutral,
            1002600,
            SetupOptionItem,
            "bps",
            "#ff6b3d",
            (0, -18),
            true,
            countType: CountTypes.Crew,
            from: From.TownOfHost_Shell,
            isNewRole: true
        );

    public BombPasser(PlayerControl player) : base(RoleInfo, player, () => HasTask.False)
    {
        context = new RoleAbilityContext(this);
        killCount = 0;
    }

    static OptionItem OptionCooldown, OptionFuse, OptionWinKills, OptionPassRange, OptionHolderSpeed, OptionBlastRadius;
    enum OptionName { BombPasserCooldown, BombPasserFuse, BombPasserWinKills, BombPasserPassRange, BombPasserHolderSpeed, BombPasserBlastRadius }

    static void SetupOptionItem()
    {
        OptionCooldown = FloatOptionItem.Create(RoleInfo, 10, OptionName.BombPasserCooldown, new(0f, 120f, 2.5f), 30f, false)
            .SetValueFormat(OptionFormat.Seconds);
        OptionFuse = FloatOptionItem.Create(RoleInfo, 11, OptionName.BombPasserFuse, new(5f, 90f, 1f), 20f, false)
            .SetValueFormat(OptionFormat.Seconds);
        OptionWinKills = IntegerOptionItem.Create(RoleInfo, 12, OptionName.BombPasserWinKills, new(1, 14, 1), 3, false)
            .SetValueFormat(OptionFormat.Players);
        OptionPassRange = FloatOptionItem.Create(RoleInfo, 13, OptionName.BombPasserPassRange, new(0.25f, 3f, 0.25f), 1f, false)
            .SetValueFormat(OptionFormat.Multiplier);
        OptionHolderSpeed = FloatOptionItem.Create(RoleInfo, 14, OptionName.BombPasserHolderSpeed, new(0.5f, 3f, 0.05f), 1.25f, false)
            .SetValueFormat(OptionFormat.Multiplier);
        // 0 で巻き込まない(持ち主だけ)
        OptionBlastRadius = FloatOptionItem.Create(RoleInfo, 15, OptionName.BombPasserBlastRadius, new(0f, 3f, 0.25f), 0f, false)
            .SetValueFormat(OptionFormat.Multiplier);
        SoloWinOption.Create(RoleInfo, 16, defo: 15);
    }

    readonly RoleAbilityContext context;
    bool disposed;
    bool CanAct => !disposed && context.CanAct;
    int killCount;
    int WinKills => OptionWinKills.GetInt();

    // 爆弾 (同時に1個)
    const byte None = byte.MaxValue;
    byte holder = None;
    byte lastHolder = None;
    float timeLeft;
    float lastPassAt;
    const float PassInterval = 1f;
    // 持ち主の、持つ前の速さ
    float savedSpeed = -1f;

    // 残り秒数の表示
    FireworkTile label;
    float labelSpawnAt = -1f;
    int shownSeconds = -1;
    float labelSendTimer;
    const float LabelSendInterval = 0.15f;
    const float LabelSpawnDelay = 3f;

    public float CalculateKillCooldown() => OptionCooldown.GetFloat();
    public bool CanUseKillButton() => Player.IsAlive() && holder == None;
    public bool CanUseSabotageButton() => false;
    public bool CanUseImpostorVentButton() => false;

    // キルボタン: 殺さずに爆弾を渡す
    public void OnCheckMurderAsKiller(MurderInfo info)
    {
        if (info.IsSuicide) return;
        info.DoKill = false;
        var (killer, target) = info.AttemptTuple;
        if (!CanAct || holder != None || target == null || !target.IsAlive()) return;
        timeLeft = OptionFuse.GetFloat();
        lastHolder = Player.PlayerId;
        GiveTo(target);
        killer.SetKillCooldown();
        Logger.Info($"{target.GetNameWithRole().RemoveHtmlTags()} に爆弾を渡した ({timeLeft}秒)", nameof(BombPasser));
    }

    void GiveTo(PlayerControl target)
    {
        RestoreSpeed();
        holder = target.PlayerId;
        lastPassAt = Time.time;
        if (savedSpeed < 0f)
            savedSpeed = Main.AllPlayerSpeed.TryGetValue(holder, out var s) ? s : Main.NormalOptions.PlayerSpeedMod;
        Main.AllPlayerSpeed[holder] = savedSpeed * OptionHolderSpeed.GetFloat();
        target.MarkDirtySettings();
        shownSeconds = -1;
        SendRPC();
    }

    void RestoreSpeed()
    {
        if (holder == None || savedSpeed < 0f) { savedSpeed = -1f; return; }
        var pc = PlayerCatch.GetPlayerById(holder);
        Main.AllPlayerSpeed[holder] = savedSpeed;
        savedSpeed = -1f;
        pc?.MarkDirtySettings();
    }

    void ClearBomb()
    {
        RestoreSpeed();
        holder = None;
        lastHolder = None;
        label?.Hide();
        shownSeconds = -1;
        SendRPC();
    }

    public override void OnFixedUpdate(PlayerControl player)
    {
        if (!context.IsCurrent || !Is(player)) return;
        if (!CanAct)
        {
            if (holder != None) ClearBomb();
            if (!Player.IsAlive()) RemoveLabel();
            return;
        }
        EnsureLabel();
        if (holder == None) return;

        var pc = PlayerCatch.GetPlayerById(holder);
        if (pc == null || pc.Data == null || pc.Data.Disconnected || !pc.IsAlive())
        {
            // 持ち主がほかの理由で死んだ・抜けた: 爆弾は消える
            ClearBomb();
            return;
        }

        timeLeft -= Time.fixedDeltaTime;
        if (timeLeft <= 0f)
        {
            Explode(pc);
            return;
        }

        TryPass(pc);
        UpdateLabel(pc);
    }

    // 触れた人へ移す(一番近い人へ・直前の持ち主には返せない(生存者が2人だけの時は返せる)・1秒に1回まで)
    void TryPass(PlayerControl from)
    {
        if (Time.time - lastPassAt < PassInterval || from.inVent) return;
        // ベントの中の人には移らないが、人数には数える(数えないと、その間だけ直前の持ち主と行き来してしまう)
        var others = PlayerCatch.AllAlivePlayerControls.Where(p => p != null && p.PlayerId != from.PlayerId).ToList();
        var allowLast = others.Count <= 1;
        var pos = from.GetTruePosition();
        var range = OptionPassRange.GetFloat();
        var to = others
            .Where(p => !p.inVent && (allowLast || p.PlayerId != lastHolder))
            .Select(p => (p, d: Vector2.Distance(pos, p.GetTruePosition())))
            .Where(t => t.d <= range)
            .OrderBy(t => t.d)
            .Select(t => t.p)
            .FirstOrDefault();
        if (to == null) return;
        Logger.Info($"爆弾が移った: {from.GetNameWithRole().RemoveHtmlTags()} → {to.GetNameWithRole().RemoveHtmlTags()} (残り{timeLeft:0.0}秒)", nameof(BombPasser));
        lastHolder = from.PlayerId;
        GiveTo(to);
    }

    void Explode(PlayerControl pc)
    {
        var center = pc.GetTruePosition();
        var radius = OptionBlastRadius.GetFloat();
        var victims = PlayerCatch.AllAlivePlayerControls
            .Where(p => p != null && (p.PlayerId == pc.PlayerId || (radius > 0f && !p.inVent && Vector2.Distance(center, p.GetTruePosition()) <= radius)))
            .OrderBy(p => Is(p)) // 爆弾回し屋が先に死ぬと、残りの人を倒せない
            .ToArray();
        Logger.Info($"爆弾が {pc.GetNameWithRole().RemoveHtmlTags()} の手で爆発 巻き込み={victims.Length - 1}人", nameof(BombPasser));
        ClearBomb();
        foreach (var v in victims)
        {
            CustomRoleManager.OnCheckMurder(Player, v, v, v, true, true, 2, CustomDeathReason.Bombed);
            if (v.IsAlive() || Is(v)) continue;
            killCount++;
        }
        SendRPC();
        UtilsNotifyRoles.NotifyRoles(OnlyMeName: true, SpecifySeer: Player);
        if (killCount >= WinKills) TryWin();
    }

    void TryWin()
    {
        if (!Player.IsAlive() || CustomWinnerHolder.WinnerTeam != CustomWinner.Default) return;
        if (!CustomWinnerHolder.ResetAndSetAndChWinner(CustomWinner.BombPasser, Player.PlayerId)) return;
        CustomWinnerHolder.NeutralWinnerIds.Add(Player.PlayerId);
        Logger.Info($"{Player.GetNameWithRole().RemoveHtmlTags()} の爆弾で{killCount}人倒れたので単独勝利", nameof(BombPasser));
    }

    /// <summary>他の陣営の勝利と同時に条件を満たしていたら、勝利優先度で判定する(CheckGameEndPatchから)。</summary>
    public static bool CheckWinOnGameEnd()
    {
        if (CustomWinnerHolder.WinnerTeam is CustomWinner.BombPasser or CustomWinner.Draw or CustomWinner.None or CustomWinner.Default) return false;
        var won = false;
        foreach (var role in CustomRoleManager.AllActiveRoles.Values.OfType<BombPasser>()
                     .Where(r => r.Player.IsAlive() && r.killCount >= r.WinKills))
        {
            if (!CustomWinnerHolder.ResetAndSetAndChWinner(CustomWinner.BombPasser, role.Player.PlayerId)) continue;
            CustomWinnerHolder.NeutralWinnerIds.Add(role.Player.PlayerId);
            won = true;
        }
        return won;
    }

    // ===== 残り秒数の表示 (全員に見える) =====

    void EnsureLabel()
    {
        if (label != null && !label.Failed) return;
        if (label != null) RemoveLabel();
        if (labelSpawnAt < 0f) { labelSpawnAt = Time.time + LabelSpawnDelay; return; }
        if (Time.time < labelSpawnAt) return;
        labelSpawnAt = -1f;
        label = new FireworkTile();
    }

    void UpdateLabel(PlayerControl pc)
    {
        if (label is not { Created: true }) return;
        var sec = Mathf.CeilToInt(timeLeft);
        labelSendTimer -= Time.fixedDeltaTime;
        if (label.DrawOn(BombArt.Look(sec), pc, BombArt.Above)) return;
        if (sec == shownSeconds && labelSendTimer > 0f) return;
        labelSendTimer = LabelSendInterval;
        var point = (Vector2)pc.transform.position + new Vector2(0f, 1.1f);
        if (sec != shownSeconds)
        {
            shownSeconds = sec;
            label.Show(BombArt.Label(sec), point);
        }
        else label.MoveTo(point);
    }

    void RemoveLabel()
    {
        label?.Despawn();
        label = null;
        labelSpawnAt = -1f;
    }

    public override void OnStartMeeting()
    {
        if (holder != None) ClearBomb();
        RemoveLabel();
    }
    public override void OnReportDeadBody(PlayerControl reporter, NetworkedPlayerInfo target)
    {
        if (holder != None) ClearBomb();
        RemoveLabel();
    }
    public override void OnDestroy()
    {
        if (holder != None) ClearBomb();
        RemoveLabel();
        disposed = true;
    }

    public override string GetProgressText(bool comms = false, bool GameLog = false)
        => Utils.ColorString(RoleInfo.RoleColor, $"({killCount}/{WinKills})");

    public override string GetLowerText(PlayerControl seer, PlayerControl seen = null, bool isForMeeting = false, bool isForHud = false)
    {
        seen ??= seer;
        if (isForMeeting || !Is(seer) || !Is(seen) || holder == None) return "";
        var pc = PlayerCatch.GetPlayerById(holder);
        return Utils.ColorString(RoleInfo.RoleColor, string.Format(GetString("BombPasserHolding"), pc?.Data?.GetLogPlayerName() ?? "?"));
    }

    void SendRPC()
    {
        if (!context.IsCurrent) return;
        using var sender = CreateSender();
        sender.Writer.Write(killCount);
        sender.Writer.Write(holder);
    }

    public override void ReceiveRPC(MessageReader reader)
    {
        killCount = reader.ReadInt32();
        holder = reader.ReadByte();
    }
}

/// <summary>爆弾の残り秒数の絵(名前欄に出す文字)</summary>
public static class BombArt
{
    // クライアントモードの絵。持っている人の上に、付いて動く
    public static readonly Vector2 Above = new(0f, 1.15f);
    public static ClientLook Look(int seconds)
        => new(ClientArt.Bomb, 0.75f, Color: seconds <= 5 ? 0xff3b3bu : seconds <= 10 ? 0xffb347u : 0xffe08au, Number: seconds);
    public static string Label(int seconds)
    {
        var color = seconds <= 5 ? "#ff3b3b" : seconds <= 10 ? "#ffb347" : "#ffe08a";
        return $"<size=130%><#333333>●</color><{color}>{seconds}</color></size>";
    }
}
