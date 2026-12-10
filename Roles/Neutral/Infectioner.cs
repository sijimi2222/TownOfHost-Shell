using System.Collections.Generic;
using System.Linq;
using AmongUs.GameOptions;
using Hazel;
using TownOfHost.Modules;
using TownOfHost.Roles.Core;
using TownOfHost.Roles.Core.Interfaces;

namespace TownOfHost.Roles.Neutral;

/// <summary>
/// インフェクショナー (TownOfHost_Zero から移植)
/// ・会議で自分が投票した相手を感染させる(設定回数まで)
/// ・会議が始まった時点の感染者が投票した相手にも感染が広がる(同じ会議の中で連鎖はしない)
/// ・感染状況の可視化がオンなら、感染者にはインフェクショナーにだけ見えるマークがつく
/// ・自分以外の生存者が全員感染したら単独勝利(勝利優先度は SoloWinOption)。追加勝利にもできる
/// </summary>
public sealed class Infectioner : RoleBase, IAdditionalWinner
{
    public static readonly SimpleRoleInfo RoleInfo =
        SimpleRoleInfo.Create(
            typeof(Infectioner),
            player => new Infectioner(player),
            CustomRoles.Infectioner,
            () => RoleTypes.Crewmate,
            CustomRoleTypes.Neutral,
            1002000,
            SetupOptionItem,
            "inf",
            "#8fbc3f",
            (0, -13),
            from: From.TownOfHost_Zero,
            isNewRole: true
        );
    public Infectioner(PlayerControl player)
    : base(
        RoleInfo,
        player,
        () => HasTask.False
    )
    {
        remainingInfects = OptionInfectCount.GetInt();
        visualize = OptionVisualize.GetBool();
        additionalWin = OptionAdditionalWin.GetBool();
        infected.Clear();
    }

    private static OptionItem OptionInfectCount;
    private static OptionItem OptionVisualize;
    private static OptionItem OptionAdditionalWin;
    private enum OptionName
    {
        InfectionerInfectCount,
        InfectionerVisualize,
        InfectionerAdditionalWin,
    }

    private int remainingInfects;
    private bool visualize;
    private bool additionalWin;
    /// <summary>感染している人 (全インフェクショナーで共通)</summary>
    private static readonly HashSet<byte> infected = new();

    private static void SetupOptionItem()
    {
        OptionInfectCount = IntegerOptionItem.Create(RoleInfo, 10, OptionName.InfectionerInfectCount, new(1, 15, 1), 2, false)
            .SetValueFormat(OptionFormat.Times);
        // 勝利優先度 (ほかの勝利と同時になった時、優先度の高い方が勝つ。通常の陣営勝利は 0)。追加勝利の時は使わない
        SoloWinOption.Create(RoleInfo, 11, show: () => OptionAdditionalWin?.GetBool() != true, defo: 15);
        OptionVisualize = BooleanOptionItem.Create(RoleInfo, 12, OptionName.InfectionerVisualize, true, false);
        OptionAdditionalWin = BooleanOptionItem.Create(RoleInfo, 13, OptionName.InfectionerAdditionalWin, false, false);
    }

    public static bool IsInfected(byte playerId) => infected.Contains(playerId);

    /// <summary>
    /// 会議の終わりに、その会議の投票で感染を広げる (MeetingVoteManager.EndMeeting から呼ぶ)。
    /// 会議が始まった時点の感染者の票だけを数える (同じ会議の中で連鎖はしない)
    /// </summary>
    public static void OnMeetingEnd(IReadOnlyDictionary<byte, MeetingVoteManager.VoteData> votes)
    {
        if (!AmongUsClient.Instance.AmHost || votes == null) return;
        var infectioners = CustomRoleManager.AllActiveRoles.Values.OfType<Infectioner>().ToList();
        if (infectioners.Count == 0) return;

        var infectedAtStart = new HashSet<byte>(infected);
        var changed = new HashSet<Infectioner>();
        var newlyInfected = new List<byte>();
        foreach (var vote in votes.Values)
        {
            var target = vote.VotedFor;
            if (target is MeetingVoteManager.Skip or MeetingVoteManager.NoVote) continue;
            if (PlayerState.GetByPlayerId(vote.Voter)?.IsDead != false) continue;
            var targetPc = PlayerCatch.GetPlayerById(target);
            if (targetPc == null) continue;

            var voterInfectioner = infectioners.FirstOrDefault(r => r.Player.PlayerId == vote.Voter);
            if (voterInfectioner != null)
            {
                // インフェクショナー自身の投票: 回数が残っていて、まだ感染していない相手なら感染させる
                if (target == vote.Voter || targetPc.Is(CustomRoles.Infectioner) || infected.Contains(target)) continue;
                if (voterInfectioner.remainingInfects <= 0) continue;
                voterInfectioner.remainingInfects--;
                changed.Add(voterInfectioner);
                infected.Add(target);
                newlyInfected.Add(target);
                Logger.Info($"{voterInfectioner.Player.GetNameWithRole().RemoveHtmlTags()} が {targetPc.GetNameWithRole().RemoveHtmlTags()} を感染させた (残り{voterInfectioner.remainingInfects}回)", nameof(Infectioner));
            }
            else if (infectedAtStart.Contains(vote.Voter))
            {
                // 感染者の投票: 投票先にも感染が広がる
                if (targetPc.Is(CustomRoles.Infectioner) || infected.Contains(target)) continue;
                infected.Add(target);
                newlyInfected.Add(target);
                Logger.Info($"感染者 {PlayerCatch.GetPlayerById(vote.Voter)?.GetNameWithRole().RemoveHtmlTags()} の投票で {targetPc.GetNameWithRole().RemoveHtmlTags()} に感染した", nameof(Infectioner));
            }
        }
        if (newlyInfected.Count == 0) return;
        // MOD 入りのインフェクショナーの画面にも、残り回数と感染者を反映する
        foreach (var role in infectioners) role.SendRPC(newlyInfected);
    }

    private void SendRPC(List<byte> newlyInfected)
    {
        using var sender = CreateSender();
        sender.Writer.Write(remainingInfects);
        sender.Writer.Write(newlyInfected.Count);
        foreach (var id in newlyInfected) sender.Writer.Write(id);
    }

    public override void ReceiveRPC(MessageReader reader)
    {
        remainingInfects = reader.ReadInt32();
        var count = reader.ReadInt32();
        for (var i = 0; i < count; i++) infected.Add(reader.ReadByte());
    }

    /// <summary>このインフェクショナーの勝利条件: 自分が生きていて、自分以外の生存者が全員感染している</summary>
    private bool IsWinConditionMet()
    {
        if (!Player.IsAlive()) return false;
        var others = PlayerCatch.AllAlivePlayerControls.Where(pc => !pc.Is(CustomRoles.Infectioner)).ToList();
        return others.Count > 0 && others.All(pc => infected.Contains(pc.PlayerId));
    }

    public override void OnFixedUpdate(PlayerControl player)
    {
        if (!AmongUsClient.Instance.AmHost || additionalWin) return;
        if (!GameStates.IsInTask || ExileController.Instance != null) return;
        if (CustomWinnerHolder.WinnerTeam != CustomWinner.Default) return;
        if (!IsWinConditionMet()) return;

        Logger.Info($"{Player.GetNameWithRole().RemoveHtmlTags()} 以外の生存者が全員感染したので単独勝利", nameof(Infectioner));
        SetSoloWinners();
    }

    private static bool SetSoloWinners()
    {
        var won = false;
        foreach (var role in CustomRoleManager.AllActiveRoles.Values.OfType<Infectioner>().Where(r => !r.additionalWin && r.IsWinConditionMet()))
        {
            if (!CustomWinnerHolder.ResetAndSetAndChWinner(CustomWinner.Infectioner, role.Player.PlayerId)) continue;
            CustomWinnerHolder.NeutralWinnerIds.Add(role.Player.PlayerId);
            won = true;
        }
        return won;
    }

    /// <summary>
    /// ほかの勝利でゲームが終わる時に呼ぶ (CheckGameEndPatch)。インフェクショナーの勝利条件も満たしていれば、
    /// 勝利優先度を比べてインフェクショナーの単独勝利に置き換える
    /// </summary>
    public static bool CheckWinOnGameEnd()
    {
        if (CustomWinnerHolder.WinnerTeam is CustomWinner.Infectioner or CustomWinner.Draw or CustomWinner.None or CustomWinner.Default) return false;
        if (!CustomRoleManager.AllActiveRoles.Values.OfType<Infectioner>().Any(r => !r.additionalWin && r.IsWinConditionMet())) return false;
        var before = CustomWinnerHolder.WinnerTeam;
        if (!SetSoloWinners()) return false;
        Logger.Info($"{before} の勝利と同時に感染が完了していたので、勝利優先度でインフェクショナーが勝利", nameof(Infectioner));
        return true;
    }

    // 追加勝利にする がオンの時: ゲーム終了時に条件を満たしていれば追加勝利
    public bool CheckWin(ref CustomRoles winnerRole)
        => additionalWin && IsWinConditionMet();

    public override bool NotifyRolesCheckOtherName => true;

    public override string GetMark(PlayerControl seer, PlayerControl seen = null, bool isForMeeting = false)
    {
        seen ??= seer;
        if (!visualize || seer != Player || seen == seer) return "";
        return infected.Contains(seen.PlayerId) ? Utils.ColorString(RoleInfo.RoleColor, "◆") : "";
    }

    public override string GetProgressText(bool comms = false, bool gamelog = false)
        => Utils.ColorString(remainingInfects > 0 ? RoleInfo.RoleColor : UnityEngine.Color.gray, $"({remainingInfects})");
}
