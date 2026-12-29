using System.Collections.Generic;
using System.Linq;
using AmongUs.GameOptions;
using Hazel;
using UnityEngine;
using TownOfHost.Modules;
using TownOfHost.Roles.Core;
using TownOfHost.Roles.Core.Interfaces;
using TownOfHost.Roles.Crewmate;
using TownOfHost.Roles.Madmate;

namespace TownOfHost.Roles.Impostor;

// 闇飼い: ファントムボタンで、マップに残っている死体をマッドメイトとして復活させる
// ・決められた数だけキルすると使える。一度使えるようになったら、復活でキル数が減っても使えるまま
// ・新しい死体から、設定の人数まで。死体が無い時に押しても回数は減らない
// ・通信が一度に集中しないよう、1人ずつ少し間をあけて復活させる
public sealed class Yamikai : RoleBase, IImpostor, IUsePhantomButton
{
    public static readonly SimpleRoleInfo RoleInfo =
        SimpleRoleInfo.Create(
            typeof(Yamikai),
            player => new Yamikai(player),
            CustomRoles.Yamikai,
            () => RoleTypes.Phantom,
            CustomRoleTypes.Impostor,
            1004100,
            SetupOptionItem,
            "yamk",
            OptionSort: (0, -30),
            from: From.TownOfHost_Shell,
            isNewRole: true
        );

    public Yamikai(PlayerControl player) : base(RoleInfo, player)
    {
        context = new RoleAbilityContext(this);
        uses = OptionUses.GetInt();
        unlocked = OptionNeedKills.GetInt() <= 0;
    }

    static OptionItem OptionUses, OptionNeedKills, OptionCooldown, OptionNotify, OptionNotifyTiming, OptionMax;
    enum OptionName { YamikaiUses, YamikaiNeedKills, YamikaiNotify, YamikaiNotifyTiming, YamikaiMax }
    static readonly string[] Timings = { "YamikaiNow", "YamikaiMeeting" };

    static void SetupOptionItem()
    {
        OptionUses = IntegerOptionItem.Create(RoleInfo, 10, OptionName.YamikaiUses, new(0, 99, 1), 1, false).SetZeroNotation(OptionZeroNotation.Infinity);
        OptionNeedKills = IntegerOptionItem.Create(RoleInfo, 11, OptionName.YamikaiNeedKills, new(0, 14, 1), 2, false).SetZeroNotation(OptionZeroNotation.Hyphen);
        OptionCooldown = FloatOptionItem.Create(RoleInfo, 12, GeneralOption.Cooldown, new(0f, 180f, 0.5f), 45f, false).SetValueFormat(OptionFormat.Seconds);
        OptionNotify = BooleanOptionItem.Create(RoleInfo, 13, OptionName.YamikaiNotify, true, false);
        OptionNotifyTiming = StringOptionItem.Create(RoleInfo, 14, OptionName.YamikaiNotifyTiming, Timings, 0, false, OptionNotify);
        OptionMax = IntegerOptionItem.Create(RoleInfo, 15, OptionName.YamikaiMax, new(1, 14, 1), 2, false).SetValueFormat(OptionFormat.Players);
    }

    const byte None = byte.MaxValue;
    const float Interval = 0.25f, NoticeSeconds = 6f;

    readonly RoleAbilityContext context;
    int uses;
    bool unlocked;
    static bool Endless => OptionUses.GetInt() == 0;
    bool HasUse => Endless || uses > 0;

    // 死んだ順 (後ろほど新しい)。どの死体が新しいかを決めるため
    readonly List<byte> deaths = new();
    readonly Queue<byte> waiting = new();
    float nextAt;
    // 会議の始めに知らせる人数
    int untold;
    float noticeUntil;
    readonly Dictionary<byte, float> became = new();

    static bool TellsNow => OptionNotify.GetBool() && OptionNotifyTiming.GetValue() == 0;
    static bool TellsInMeeting => OptionNotify.GetBool() && OptionNotifyTiming.GetValue() == 1;

    /// <summary>まだ誰かを復活させられるか。死んだ直後の人に、みんなの役を見せないために使う</summary>
    internal bool MayRevive => HasUse && Player != null && Player.IsAlive() || waiting.Count > 0;

    public override void ApplyGameOptions(IGameOptions opt) => AURoleOptions.PhantomCooldown = OptionCooldown.GetFloat();
    bool IUsePhantomButton.IsPhantomRole => true;
    bool IUsePhantomButton.IsresetAfterKill => false;
    public override bool CanUseAbilityButton() => Player.IsAlive() && unlocked && HasUse;
    public override string GetAbilityButtonText() => GetString("YamikaiButton");

    public override void Add()
    {
        CustomRoleManager.OnMurderPlayerOthers.Add(HearMurder);
        CustomRoleManager.LowerOthers.Add(Notice);
    }

    public override void OnDestroy()
    {
        CustomRoleManager.OnMurderPlayerOthers.Remove(HearMurder);
        CustomRoleManager.LowerOthers.Remove(Notice);
    }

    void HearMurder(MurderInfo info)
    {
        var dead = info.AppearanceTarget;
        if (dead == null) return;
        deaths.Remove(dead.PlayerId);
        deaths.Add(dead.PlayerId);
        if (AmongUsClient.Instance.AmHost) CheckUnlock();
    }

    int Kills => MyState.GetKillCount(true);

    void CheckUnlock()
    {
        if (unlocked || Kills < OptionNeedKills.GetInt()) return;
        unlocked = true;
        Sync();
        UtilsNotifyRoles.NotifyRoles(SpecifySeer: Player);
    }

    void IUsePhantomButton.OnClick(ref bool AdjustKillCooldown, ref bool? ResetCooldown)
    {
        AdjustKillCooldown = true;
        ResetCooldown = false;
        if (!context.CanAct || waiting.Count > 0) return;
        CheckUnlock();
        if (!unlocked || !HasUse) return;
        var bodies = Object.FindObjectsOfType<DeadBody>().Where(MadCleaner.IsAvailable).Select(body => body.ParentId).Distinct();
        var chosen = YamikaiRules.Choose(bodies, deaths, OptionMax.GetInt());
        if (chosen.Count == 0) return;

        ResetCooldown = true;
        if (!Endless) uses--;
        foreach (var id in chosen) waiting.Enqueue(id);
        nextAt = Time.time + Interval; // ボタンの後片づけが済んでから
        Sync();
    }

    public override void OnFixedUpdate(PlayerControl player)
    {
        if (!AmongUsClient.Instance.AmHost) return;
        if (GameStates.IsInTask && !unlocked) CheckUnlock();
        if (waiting.Count == 0 || Time.time < nextAt) return;
        nextAt = Time.time + Interval;
        // 途中で本人が死んでも、押した時に決まった人は復活させる。会議と試合終了では止める
        if (!context.IsCurrent || !GameStates.IsInTask || GameStates.CalledMeeting || GameStates.IsEnded
            || CustomWinnerHolder.WinnerTeam != CustomWinner.Default) { waiting.Clear(); return; }
        Raise(waiting.Dequeue());
    }

    void Raise(byte id)
    {
        var target = PlayerCatch.GetPlayerById(id);
        var state = PlayerState.GetByPlayerId(id);
        var body = Object.FindObjectsOfType<DeadBody>().FirstOrDefault(body => body != null && body.ParentId == id && MadCleaner.IsAvailable(body));
        if (target == null || state == null || body == null) return;

        UtilsGameLog.AddGameLog("Yamikai", string.Format(GetString("YamikaiLog"), UtilsName.GetPlayerColor(target, true),
            UtilsName.GetPlayerColor(Player, true), UtilsRoleText.GetTrueRoleName(id)));
        Respawner.Raise(target, state, body, CustomRoles.SKMadmate, null);
        NameColorManager.Add(Player.PlayerId, id, "#ff1919");
        NameColorManager.Add(id, Player.PlayerId, "#ff1919");
        if (!Utils.RoleSendList.Contains(id)) Utils.RoleSendList.Add(id);
        PlayerCatch.SKMadmateNowCount++;
        target.MarkDirtySettings();
        untold++;
        Hear(id);
        Sync(id);
        _ = new LateTask(() => UtilsNotifyRoles.NotifyRoles(NoCache: true), NoticeSeconds + 0.1f, "YamikaiNotice", true);
        UtilsNotifyRoles.NotifyRoles(NoCache: true);
    }

    void Hear(byte id)
    {
        became[id] = Time.time + NoticeSeconds;
        if (TellsNow) noticeUntil = Time.time + NoticeSeconds;
    }

    void Sync(byte revived = None)
    {
        using var sender = CreateSender();
        sender.Writer.Write((byte)uses);
        sender.Writer.Write(unlocked);
        sender.Writer.Write(PlayerCatch.SKMadmateNowCount);
        sender.Writer.Write(revived);
    }

    public override void ReceiveRPC(MessageReader reader)
    {
        uses = reader.ReadByte();
        unlocked = reader.ReadBoolean();
        PlayerCatch.SKMadmateNowCount = reader.ReadInt32();
        var id = reader.ReadByte();
        if (id == None || AmongUsClient.Instance.AmHost) return;
        Respawner.HearRaise(id);
        Hear(id);
    }

    public override void OnReportDeadBody(PlayerControl reporter, NetworkedPlayerInfo target)
    {
        waiting.Clear();
        noticeUntil = 0f;
        became.Clear();
    }

    public override string MeetingAddMessage()
    {
        var count = untold;
        untold = 0;
        return count > 0 && TellsInMeeting ? string.Format(GetString("YamikaiRevivedMeeting"), count) : "";
    }

    string Notice(PlayerControl seer, PlayerControl seen, bool isForMeeting, bool isForHud)
    {
        if (isForMeeting || seer == null || (seen != null && seen != seer)) return "";
        var text = became.TryGetValue(seer.PlayerId, out var until) && Time.time < until ? GetString("YamikaiBecame")
            : Time.time < noticeUntil ? GetString("YamikaiRevived") : "";
        return text == "" ? "" : Utils.ColorString(Palette.ImpostorRed, isForHud ? text : $"<size=60%>{text}</size>");
    }

    public override string GetProgressText(bool comms = false, bool GameLog = false)
        => Utils.ColorString(unlocked && HasUse ? Palette.ImpostorRed : Color.gray, Endless ? "(∞)" : $"({uses})");

    public override string GetLowerText(PlayerControl seer, PlayerControl seen = null, bool isForMeeting = false, bool isForHud = false)
    {
        seen ??= seer;
        if (seen.PlayerId != seer.PlayerId || seer.PlayerId != Player.PlayerId || isForMeeting || !Player.IsAlive() || !HasUse) return "";
        var text = unlocked ? GetString("YamikaiReady")
            : string.Format(GetString("YamikaiLocked"), Mathf.Max(1, OptionNeedKills.GetInt() - Kills));
        return isForHud ? text : $"<size=50%>{text}</size>";
    }
}
