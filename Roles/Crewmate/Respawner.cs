using System.Collections.Generic;
using System.Linq;
using AmongUs.GameOptions;
using Hazel;
using TownOfHost.Attributes;
using TownOfHost.Modules;
using TownOfHost.Patches;
using TownOfHost.Roles.Core;
using UnityEngine;

namespace TownOfHost.Roles.Crewmate;

public sealed class Respawner : RoleBase
{
    public static readonly SimpleRoleInfo RoleInfo = SimpleRoleInfo.Create(
        typeof(Respawner), player => new Respawner(player), CustomRoles.Respawner,
        () => RoleTypes.Engineer, CustomRoleTypes.Crewmate, 1003400, SetupOptionItem,
        "rsp", "#50DFC4", (0, -4), introSound: () => GetIntroSound(RoleTypes.Crewmate),
        from: From.TownOfHost_Shell, isNewRole: true);

    enum OptionName
    {
        RespawnerTasks, RespawnerUses, RespawnerTime, RespawnerRange, RespawnerRole,
        RespawnerSlowTime, RespawnerSpeed, RespawnerDimTime, RespawnerVision
    }
    static OptionItem tasks, uses, duration, range, resultRole, slowTime, speedPercent, dimTime, visionPercent;

    static void SetupOptionItem()
    {
        tasks = IntegerOptionItem.Create(RoleInfo, 10, OptionName.RespawnerTasks, new(0, 255, 1), 5, false);
        uses = IntegerOptionItem.Create(RoleInfo, 11, OptionName.RespawnerUses, new(1, 99, 1), 1, false);
        duration = FloatOptionItem.Create(RoleInfo, 12, OptionName.RespawnerTime, new(0f, 180f, 0.5f), 3f, false)
            .SetValueFormat(OptionFormat.Seconds);
        range = FloatOptionItem.Create(RoleInfo, 13, OptionName.RespawnerRange, new(0.25f, 10f, 0.25f), 1f, false);
        resultRole = StringOptionItem.Create(RoleInfo, 14, OptionName.RespawnerRole,
            new[] { "Emptiness", "Opportunist", "Crewmate", "RespawnerOriginal" }, 0, false);
        slowTime = FloatOptionItem.Create(RoleInfo, 15, OptionName.RespawnerSlowTime, new(0f, 180f, 0.5f), 5f, false)
            .SetValueFormat(OptionFormat.Seconds);
        speedPercent = IntegerOptionItem.Create(RoleInfo, 16, OptionName.RespawnerSpeed, new(0, 100, 1), 25, false)
            .SetValueFormat(OptionFormat.Percent);
        dimTime = FloatOptionItem.Create(RoleInfo, 17, OptionName.RespawnerDimTime, new(0f, 180f, 0.5f), 5f, false)
            .SetValueFormat(OptionFormat.Seconds);
        visionPercent = IntegerOptionItem.Create(RoleInfo, 18, OptionName.RespawnerVision, new(0, 100, 1), 25, false)
            .SetValueFormat(OptionFormat.Percent);
    }

    const byte None = byte.MaxValue;
    bool reviveMode;
    int remaining;
    byte pending = None;
    DeadBody body;
    PlayerControl victim;
    float finishAt;
    bool refresh;
    float announcementUntil;

    public Respawner(PlayerControl player) : base(RoleInfo, player, () => HasTask.True)
    {
        remaining = uses.GetInt();
    }

    public override void Add()
    {
        PetActionManager.Register(Player.PlayerId, OnPet);
        CustomRoleManager.MarkOthers.Add(Notice);
    }

    public override void OnDestroy()
    {
        PetActionManager.Unregister(Player.PlayerId);
        CustomRoleManager.MarkOthers.Remove(Notice);
    }

    void OnPet()
    {
        if (!AmongUsClient.Instance.AmHost || !Player.IsAlive() || !GameStates.IsInTask || GameStates.CalledMeeting) return;
        if (remaining <= 0) return;
        reviveMode = !reviveMode;
        ClearAttempt();
        Sync();
    }

    static DeadBody FindBody(byte id) => Object.FindObjectsOfType<DeadBody>()
        .FirstOrDefault(b => b != null && b.ParentId == id && b.gameObject.activeInHierarchy);

    bool CanContinue() => Player.IsAlive() && !Player.inVent && victim != null && victim.Data != null
        && !victim.Data.Disconnected && victim.Data.IsDead && victim.PlayerId == pending
        && body != null && body.gameObject.activeInHierarchy && body.ParentId == pending
        && !DeadBodyEraser.IsUnreportable(pending) && !Madmate.MadCleaner.IsCleaned(pending)
        && Vector2.Distance(Player.GetTruePosition(), body.TruePosition) <= range.GetFloat();

    public override bool CancelReportDeadBody(PlayerControl reporter, NetworkedPlayerInfo target, ref DontReportreson reason)
    {
        if (!AmongUsClient.Instance.AmHost || reporter != Player || !reviveMode || target == null) return false;
        reason = DontReportreson.Other;
        var found = FindBody(target.PlayerId);
        if (found == null || DeadBodyEraser.IsUnreportable(target.PlayerId) || Madmate.MadCleaner.IsCleaned(target.PlayerId)) return true;
        found.Reported = false;
        if (pending != None || remaining <= 0 || MyTaskState.CompletedTasksCount < tasks.GetInt()) return true;

        pending = target.PlayerId;
        victim = target.Object;
        body = found;
        if (!CanContinue()) ClearAttempt();
        else
        {
            // Report hooks enumerate active roles. Even instant revivals must wait until that loop ends.
            finishAt = Time.time + duration.GetFloat();
            refresh = true;
        }
        return true;
    }

    public override void OnFixedUpdate(PlayerControl player)
    {
        if (!AmongUsClient.Instance.AmHost || pending == None) return;
        if (!CanContinue())
        {
            ClearAttempt();
            Sync();
        }
        else if (Time.time >= finishAt) Complete();
        else if (refresh) Sync();
    }

    void ClearAttempt()
    {
        pending = None;
        victim = null;
        body = null;
        refresh = false;
    }

    void Cancel()
    {
        if (pending == None) return;
        ClearAttempt();
        if (AmongUsClient.Instance.AmHost) Sync();
    }

    public override void OnReportDeadBody(PlayerControl reporter, NetworkedPlayerInfo target) => Cancel();
    public override void OnStartMeeting() => Cancel();
    public override void OnMurderPlayerAsTarget(MurderInfo info) => Cancel();

    void Complete()
    {
        var revived = victim;
        var id = pending;
        var state = PlayerState.GetByPlayerId(id);
        if (state == null) { Cancel(); return; }
        var role = resultRole.GetValue() switch
        {
            0 => CustomRoles.Emptiness,
            1 => CustomRoles.Opportunist,
            2 => CustomRoles.Crewmate,
            _ => state.MainRole
        };
        var corpse = body;
        ClearAttempt();
        remaining--;
        if (remaining == 0) reviveMode = false;
        Raise(revived, state, corpse, role, true);
        StartPenalty(revived);
        Sync(id);
    }

    /// <summary>死体の場所で生き返らせて役を変える (ホストだけ)。闇飼いも使う</summary>
    internal static void Raise(PlayerControl revived, PlayerState state, DeadBody corpse, CustomRoles role, bool? log)
    {
        var position = corpse.TruePosition;
        corpse.Reported = true;
        Object.Destroy(corpse.gameObject);
        deadAtMeeting.Remove(revived.PlayerId);
        revivedIds.Add(revived.PlayerId);
        revived.Revive();
        revived.Data.IsDead = false;
        ResetDeath(state);
        revived.RpcSetCustomRole(role, true, log, restoreBaseRole: true);
        RPC.RpcSyncAllNetworkedPlayer(sendOption: SendOption.Reliable);
        revived.RpcSnapToForced(position);
    }

    /// <summary>生き返った人の死体と死んだ記録を、参加者の画面でも消す</summary>
    internal static void HearRaise(byte id)
    {
        deadAtMeeting.Remove(id);
        var corpse = FindBody(id);
        if (corpse != null) Object.Destroy(corpse.gameObject);
        var state = PlayerState.GetByPlayerId(id);
        if (state != null) ResetDeath(state);
    }

    static void ResetDeath(PlayerState state)
    {
        state.IsDead = false;
        state.DeathReason = CustomDeathReason.etc;
        state.DeadDay = -1;
        state.GhostRole = CustomRoles.NotAssigned;
        state.RealKiller = (System.DateTime.MinValue, None);
    }

    void Sync(byte revived = None)
    {
        refresh = false;
        using (var sender = CreateSender())
        {
            sender.Writer.Write(reviveMode);
            sender.Writer.Write((byte)remaining);
            sender.Writer.Write(pending);
            sender.Writer.Write(revived);
        }
        if (revived != None)
        {
            announcementUntil = Time.time + 5f;
            new LateTask(() => UtilsNotifyRoles.NotifyRoles(NoCache: true), 5.1f, "RespawnerNotice", true);
        }
        UtilsNotifyRoles.NotifyRoles(NoCache: true);
    }

    public override void ReceiveRPC(MessageReader reader)
    {
        if (AmongUsClient.Instance.AmHost) return;
        reviveMode = reader.ReadBoolean();
        remaining = reader.ReadByte();
        pending = reader.ReadByte();
        var id = reader.ReadByte();
        if (id == None) return;
        HearRaise(id);
        announcementUntil = Time.time + 5f;
    }

    string Notice(PlayerControl seer, PlayerControl seen, bool meeting)
    {
        if (meeting || seer == null || (seen != null && seer != seen)) return "";
        if (pending != None && seer.PlayerId == pending) return GetString("RespawnerPending");
        return Time.time < announcementUntil ? GetString("RespawnerSuccess") : "";
    }

    public override string GetLowerText(PlayerControl seer, PlayerControl seen = null, bool isForMeeting = false, bool isForHud = false)
    {
        if (isForMeeting || seer != Player || (seen != null && seen != Player) || !Player.IsAlive()) return "";
        var key = pending != None ? "RespawnerWorking" : reviveMode ? "RespawnerRevive" : "RespawnerReport";
        var needed = Mathf.Max(0, tasks.GetInt() - MyTaskState.CompletedTasksCount);
        return $"{GetString(key)} ×{remaining}" + (needed > 0 ? $" / {GetString("RespawnerNeed")} {needed}" : "");
    }

    sealed class Penalty { public bool Slow, Dim; }
    static readonly Dictionary<byte, Penalty> penalties = new();

    static readonly HashSet<byte> revivedIds = new();
    static readonly HashSet<byte> deadAtMeeting = new();

    internal static void OnMeetingOpened()
    {
        deadAtMeeting.Clear();
        foreach (var pc in PlayerCatch.AllPlayerControls)
            if (pc != null && pc.Data != null && pc.Data.IsDead) deadAtMeeting.Add(pc.PlayerId);
    }

    // A meeting removes the corpses. Earlier ghosts can then use the normal visibility options.
    internal static bool HideGhostRoles(PlayerControl viewer)
    {
        if (viewer == null || viewer.IsAlive() || deadAtMeeting.Contains(viewer.PlayerId)
            || viewer.Is(CustomRoles.GM) || viewer.IsGhostRole() || !GameStates.InGame) return false;
        foreach (var role in CustomRoleManager.AllActiveRoles.Values)
            if (role is Respawner rescuer && rescuer.remaining > 0 && rescuer.Player != null
                && rescuer.Player.IsAlive() || role is Impostor.Yamikai { MayRevive: true }) return true;
        return false;
    }
    internal static bool IsOldBody(NetworkedPlayerInfo target) =>
        target != null && !target.IsDead && revivedIds.Contains(target.PlayerId);

    [GameModuleInitializer]
    public static void Init()
    {
        penalties.Clear();
        revivedIds.Clear();
        deadAtMeeting.Clear();
    }

    static void StartPenalty(PlayerControl player)
    {
        var id = player.PlayerId;
        var effect = penalties[id] = new Penalty();
        effect.Slow = slowTime.GetFloat() > 0;
        effect.Dim = dimTime.GetFloat() > 0;
        player.MarkDirtySettings();
        if (effect.Slow) new LateTask(() => End(true), slowTime.GetFloat(), "RespawnerSpeed", true);
        if (effect.Dim) new LateTask(() => End(false), dimTime.GetFloat(), "RespawnerVision", true);

        void End(bool speed)
        {
            if (!penalties.TryGetValue(id, out var current) || current != effect) return;
            if (speed) effect.Slow = false;
            else effect.Dim = false;
            if (!effect.Slow && !effect.Dim) penalties.Remove(id);
            if (player != null) player.MarkDirtySettings();
        }
    }

    internal static void ApplyPenalty(PlayerControl player, IGameOptions opt, ref float speed)
    {
        if (!penalties.TryGetValue(player.PlayerId, out var effect)) return;
        if (effect.Slow) speed *= speedPercent.GetInt() / 100f;
        if (!effect.Dim) return;
        float factor = visionPercent.GetInt() / 100f;
        opt.SetFloat(FloatOptionNames.CrewLightMod, opt.GetFloat(FloatOptionNames.CrewLightMod) * factor);
        opt.SetFloat(FloatOptionNames.ImpostorLightMod, opt.GetFloat(FloatOptionNames.ImpostorLightMod) * factor);
    }
}
