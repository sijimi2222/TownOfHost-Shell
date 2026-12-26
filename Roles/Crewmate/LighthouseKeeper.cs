using System.Collections.Generic;
using System.Linq;
using AmongUs.GameOptions;
using Hazel;
using UnityEngine;
using TownOfHost.Modules;
using TownOfHost.Patches;
using TownOfHost.Roles.Core;
using TownOfHost.Roles.Core.Interfaces;
using TownOfHost.Roles.Impostor;

namespace TownOfHost.Roles.Crewmate;

// 灯台守(Shellオリジナル): タスクを決めた数こなすごとに灯台が1つ増える(最大数まで)。
// ペットボタンでその場に灯台を建てると、光の帯がゆっくり回る。帯に入った人の名前の横に、灯台守にだけ
// 「キルできる人 ◆赤 / キルできない人 ◇白」の印が数秒だけ出る。シェリフなどキルできるクルーも赤なので決めつけられない。
// 見た目は火薬師と同じ見た目用オブジェクト(FireworkTile: SetName と SnapTo だけ)を使う。
public sealed class LighthouseKeeper : RoleBase
{
    public static readonly SimpleRoleInfo RoleInfo =
        SimpleRoleInfo.Create(
            typeof(LighthouseKeeper),
            player => new LighthouseKeeper(player),
            CustomRoles.LighthouseKeeper,
            () => RoleTypes.Crewmate,
            CustomRoleTypes.Crewmate,
            1002500,
            SetupOptionItem,
            "lhk",
            "#f5d76e",
            (0, -2),
            introSound: () => GetIntroSound(RoleTypes.Crewmate),
            from: From.TownOfHost_Shell,
            isNewRole: true
        );

    public LighthouseKeeper(PlayerControl player) : base(RoleInfo, player, () => HasTask.True)
    {
        context = new RoleAbilityContext(this);
        stock = Mathf.Min(OptionStartCount.GetInt(), OptionMaxCount.GetInt());
    }

    static OptionItem OptionTasksPerLight, OptionMaxCount, OptionStartCount, OptionDuration, OptionTurnSeconds, OptionBeamWidth, OptionRange, OptionMarkSeconds, OptionCooldown;
    enum OptionName
    {
        LighthouseKeeperTasksPerLight, LighthouseKeeperMaxCount, LighthouseKeeperStartCount, LighthouseKeeperDuration,
        LighthouseKeeperTurnSeconds, LighthouseKeeperBeamWidth, LighthouseKeeperRange, LighthouseKeeperMarkSeconds, LighthouseKeeperCooldown
    }

    static void SetupOptionItem()
    {
        OptionTasksPerLight = IntegerOptionItem.Create(RoleInfo, 10, OptionName.LighthouseKeeperTasksPerLight, new(1, 5, 1), 3, false)
            .SetValueFormat(OptionFormat.Pieces);
        OptionMaxCount = IntegerOptionItem.Create(RoleInfo, 11, OptionName.LighthouseKeeperMaxCount, new(1, 5, 1), 3, false)
            .SetValueFormat(OptionFormat.Pieces);
        OptionStartCount = IntegerOptionItem.Create(RoleInfo, 12, OptionName.LighthouseKeeperStartCount, new(0, 5, 1), 0, false)
            .SetValueFormat(OptionFormat.Pieces);
        OptionDuration = FloatOptionItem.Create(RoleInfo, 13, OptionName.LighthouseKeeperDuration, new(5f, 60f, 2.5f), 15f, false)
            .SetValueFormat(OptionFormat.Seconds);
        OptionTurnSeconds = FloatOptionItem.Create(RoleInfo, 14, OptionName.LighthouseKeeperTurnSeconds, new(4f, 30f, 1f), 12f, false)
            .SetValueFormat(OptionFormat.Seconds);
        // 光の帯の太さ(帯の中心から片側の角度)
        OptionBeamWidth = FloatOptionItem.Create(RoleInfo, 15, OptionName.LighthouseKeeperBeamWidth, new(3f, 30f, 1f), 8f, false);
        OptionRange = FloatOptionItem.Create(RoleInfo, 16, OptionName.LighthouseKeeperRange, new(2f, 10f, 0.5f), 5f, false)
            .SetValueFormat(OptionFormat.Multiplier);
        OptionMarkSeconds = FloatOptionItem.Create(RoleInfo, 17, OptionName.LighthouseKeeperMarkSeconds, new(1f, 30f, 1f), 5f, false)
            .SetValueFormat(OptionFormat.Seconds);
        OptionCooldown = FloatOptionItem.Create(RoleInfo, 18, OptionName.LighthouseKeeperCooldown, new(0f, 60f, 2.5f), 10f, false)
            .SetValueFormat(OptionFormat.Seconds);
    }

    readonly RoleAbilityContext context;
    bool disposed;
    bool CanAct => !disposed && context.CanAct;
    int stock;          // 持っている灯台の数
    int taskProgress;   // 次の灯台までにこなしたタスク数
    float cooldownUntil;

    // 見た目(灯台1つ＋光の点 BeamDots 個)。灯台を持っている間だけ作り、会議で消えるので試合に戻るたびに作り直す
    const int BeamDots = 4;
    const float PoolSpawnDelay = 3f;
    const float SendInterval = 0.15f;
    FireworkTile tower;
    readonly List<FireworkTile> dots = new();
    float poolSpawnAt = -1f;

    // 建っている灯台
    bool lit;
    Vector2 center;
    float litTime;
    float sendTimer;

    // 印: PlayerId → (キルできるか, 消える時刻)
    readonly Dictionary<byte, (bool killer, float until)> marks = new();

    public override void Add() => PetActionManager.Register(Player.PlayerId, OnPet);
    public override void OnDestroy()
    {
        PetActionManager.Unregister(Player.PlayerId);
        RemovePool();
        disposed = true;
    }

    bool PoolReady => tower is { Created: true } && dots.Count == BeamDots && dots.All(d => d.Created);

    public override bool OnCompleteTask(uint taskid)
    {
        if (!AmongUsClient.Instance.AmHost || !Player.IsAlive()) return true;
        // 上限まで持っている間は数えない
        if (stock >= OptionMaxCount.GetInt()) { taskProgress = 0; return true; }
        taskProgress++;
        if (taskProgress >= OptionTasksPerLight.GetInt())
        {
            taskProgress = 0;
            stock++;
            Logger.Info($"{Player.GetNameWithRole().RemoveHtmlTags()} の灯台が増えた ({stock}/{OptionMaxCount.GetInt()})", nameof(LighthouseKeeper));
        }
        SendRPC();
        UtilsNotifyRoles.NotifyRoles(OnlyMeName: true, SpecifySeer: Player);
        return true;
    }

    void OnPet()
    {
        if (!CanAct || lit || stock <= 0 || Time.time < cooldownUntil) return;
        if (!PoolReady)
        {
            Logger.Info("灯台の準備がまだできていないため建てません", nameof(LighthouseKeeper));
            return;
        }
        stock--;
        lit = true;
        litTime = 0f;
        sendTimer = 0f;
        center = Player.GetTruePosition();
        if (!tower.DrawAt(LighthouseArt.TowerLook, center + new Vector2(0f, 0.5f)))
            tower.Show(LighthouseArt.Tower, center + new Vector2(0f, 0.3f));
        Logger.Info($"{Player.GetNameWithRole().RemoveHtmlTags()} が灯台を建てた 残り{stock}", nameof(LighthouseKeeper));
        SendRPC();
        UtilsNotifyRoles.NotifyRoles(OnlyMeName: true, SpecifySeer: Player);
    }

    public override void OnFixedUpdate(PlayerControl player)
    {
        if (!context.IsCurrent || !Is(player)) return;
        if (!CanAct)
        {
            StopLight();
            if (!Player.IsAlive()) RemovePool();
            return;
        }
        EnsurePool();
        ExpireMarks();
        if (!lit) return;
        if (!PoolReady) { StopLight(); return; }
        litTime += Time.fixedDeltaTime;
        if (litTime >= OptionDuration.GetFloat()) { StopLight(); return; }

        var angle = litTime / OptionTurnSeconds.GetFloat() * 360f;
        Sweep(angle);
        sendTimer -= Time.fixedDeltaTime;
        if (sendTimer > 0f) return;
        sendTimer = SendInterval;
        var dir = Dir(angle);
        var range = OptionRange.GetFloat();
        // クライアントモードでは、点を並べずに光の帯1枚にする。幅は当たる範囲と同じ
        if (dots[0].DrawAt(new(ClientArt.Light, range, angle, 0xfff3a0, Mathf.RoundToInt(OptionBeamWidth.GetFloat())), center)) return;
        for (var i = 0; i < dots.Count; i++)
            dots[i].Show(LighthouseArt.Beam, center + dir * (range * (i + 1) / dots.Count));
    }

    static Vector2 Dir(float deg)
    {
        var a = deg * Mathf.Deg2Rad;
        return new Vector2(Mathf.Cos(a), Mathf.Sin(a));
    }

    // 光の帯に入った人に印を付ける(灯台守にだけ見える)
    void Sweep(float angle)
    {
        var range = OptionRange.GetFloat();
        var half = OptionBeamWidth.GetFloat();
        var until = Time.time + OptionMarkSeconds.GetFloat();
        var changed = false;
        foreach (var pc in PlayerCatch.AllAlivePlayerControls)
        {
            if (pc == null || Is(pc) || pc.inVent) continue;
            var d = pc.GetTruePosition() - center;
            if (d.magnitude > range || d.sqrMagnitude < 0.0001f) continue;
            var a = Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg;
            if (Mathf.Abs(Mathf.DeltaAngle(a, angle)) > half) continue;
            var killer = CanKill(pc);
            if (!marks.TryGetValue(pc.PlayerId, out var old) || old.killer != killer) changed = true;
            marks[pc.PlayerId] = (killer, until);
        }
        if (changed) UtilsNotifyRoles.NotifyRoles(SpecifySeer: Player);
    }

    // キルボタンを持っている役職か (インポスター・シェリフなどのキルできるクルー・キルできるニュートラル)
    static bool CanKill(PlayerControl pc)
    {
        try { return (pc.GetRoleClass() as IKiller)?.CanUseKillButton() ?? pc.GetCustomRole().IsImpostor(); }
        catch { return pc.GetCustomRole().IsImpostor(); }
    }

    void ExpireMarks()
    {
        if (marks.Count == 0) return;
        var now = Time.time;
        var gone = marks.Where(m => m.Value.until <= now).Select(m => m.Key).ToList();
        if (gone.Count == 0) return;
        foreach (var id in gone) marks.Remove(id);
        UtilsNotifyRoles.NotifyRoles(SpecifySeer: Player);
    }

    void StopLight()
    {
        if (!lit) return;
        lit = false;
        cooldownUntil = Time.time + OptionCooldown.GetFloat();
        tower?.Hide();
        foreach (var d in dots) d.Hide();
    }

    void EnsurePool()
    {
        if (tower != null && !tower.Failed && dots.All(d => !d.Failed)) return;
        if (tower != null) RemovePool();
        if (stock <= 0) { poolSpawnAt = -1f; return; } // 灯台を持っていない間は作らない
        if (poolSpawnAt < 0f) { poolSpawnAt = Time.time + PoolSpawnDelay; return; }
        if (Time.time < poolSpawnAt) return;
        poolSpawnAt = -1f;
        tower = new FireworkTile();
        for (var i = 0; i < BeamDots; i++) dots.Add(new FireworkTile());
    }

    void RemovePool()
    {
        lit = false;
        tower?.Despawn();
        tower = null;
        foreach (var d in dots) d.Despawn();
        dots.Clear();
        poolSpawnAt = -1f;
    }

    public override void OnStartMeeting()
    {
        RemovePool();
        marks.Clear();
    }
    public override void OnReportDeadBody(PlayerControl reporter, NetworkedPlayerInfo target)
    {
        RemovePool();
        marks.Clear();
    }

    public override string GetMark(PlayerControl seer, PlayerControl seen = null, bool isForMeeting = false)
    {
        seen ??= seer;
        if (isForMeeting || !Is(seer) || Is(seen) || !marks.TryGetValue(seen.PlayerId, out var m)) return "";
        return m.killer ? Utils.ColorString(new Color32(255, 90, 90, 255), "◆") : Utils.ColorString(Color.white, "◇");
    }

    public override string GetProgressText(bool comms = false, bool GameLog = false)
    {
        var max = OptionMaxCount.GetInt();
        var text = Utils.ColorString(stock > 0 ? RoleInfo.RoleColor : Color.gray, $"[{GetString("LighthouseKeeperShort")} {stock}/{max}]");
        if (stock < max) text += Utils.ColorString(Color.gray, $"({string.Format(GetString("LighthouseKeeperTasksLeft"), OptionTasksPerLight.GetInt() - taskProgress)})");
        return text;
    }

    public override string GetLowerText(PlayerControl seer, PlayerControl seen = null, bool isForMeeting = false, bool isForHud = false)
    {
        seen ??= seer;
        if (isForMeeting || !Is(seer) || !Is(seen) || !Player.IsAlive() || stock <= 0 || lit) return "";
        return Utils.ColorString(RoleInfo.RoleColor, GetString(PoolReady ? "LighthouseKeeperReady" : "LighthouseKeeperPreparing"));
    }

    void SendRPC()
    {
        if (!context.IsCurrent) return;
        using var sender = CreateSender();
        sender.Writer.Write(stock);
        sender.Writer.Write(taskProgress);
    }
    public override void ReceiveRPC(MessageReader reader)
    {
        stock = reader.ReadInt32();
        taskProgress = reader.ReadInt32();
    }
}

/// <summary>灯台の絵(名前欄に出す文字)</summary>
public static class LighthouseArt
{
    public const string Tower = "<size=80%><line-height=0.75em><#fff3a0>▲</color>\n<#eeeeee>█</color>\n<#e24b4a>█</color>\n<#eeeeee>█</color>\n<#e24b4a>█</color></line-height></size>";
    public const string Beam = "<size=170%><#fff3a0>●</color></size>";
    public static readonly ClientLook TowerLook = new(ClientArt.Tower, 1.3f, Color: 0xfff3a0);
}
