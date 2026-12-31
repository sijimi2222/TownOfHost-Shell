using System.Linq;
using AmongUs.GameOptions;
using Hazel;
using TownOfHost.Modules;
using TownOfHost.Roles.Core;
using TownOfHost.Roles.Crewmate;

namespace TownOfHost.Roles.Neutral;

// かるた名人: 会議中に /cmd かるた 番号 役職名 で、その人の役を当てると札が1枚取れる。決められた枚数で単独勝利
// ・当てても相手は死なず、相手にも知らされない
// ・外すとお手つき。その会議の残りと、次の会議は札が取れない
public sealed class KarutaMaster : NewYearRole
{
    public static readonly SimpleRoleInfo RoleInfo =
        SimpleRoleInfo.Create(
            typeof(KarutaMaster),
            player => new KarutaMaster(player),
            CustomRoles.KarutaMaster,
            () => RoleTypes.Crewmate,
            CustomRoleTypes.Neutral,
            1004700,
            SetupOptionItem,
            "karuta",
            "#3f9e6b",
            (0, -36),
            introSound: () => GetIntroSound(RoleTypes.Crewmate),
            from: From.TownOfHost_Shell,
            isNewRole: true
        );
    public KarutaMaster(PlayerControl player) : base(RoleInfo, player, () => HasTask.False) { }

    // ニュートラルの役ごとに並ぶほかの設定で使う番号。連番に混ぜると、後ろの設定の保存値がずれる
    internal const int SheriffOptionId = 1004790;
    internal const int SwitchSheriffOptionId = 1004791;

    static OptionItem OptionNeed, OptionPerMeeting, OptionRest;
    enum OptionName { KarutaMasterNeed, KarutaMasterPerMeeting, KarutaMasterRest }
    static void SetupOptionItem()
    {
        SoloWinOption.Create(RoleInfo, 9, defo: 15);
        OptionNeed = IntegerOptionItem.Create(RoleInfo, 10, OptionName.KarutaMasterNeed, new(1, 14, 1), 3, false);
        OptionPerMeeting = IntegerOptionItem.Create(RoleInfo, 11, OptionName.KarutaMasterPerMeeting, new(1, 14, 1), 1, false);
        OptionRest = IntegerOptionItem.Create(RoleInfo, 12, OptionName.KarutaMasterRest, new(0, 5, 1), 1, false).SetValueFormat(OptionFormat.Times);
    }

    readonly KarutaState state = new();
    int cards; // MODを入れた参加者の画面に出す枚数
    bool won;

    void Tell(string text) => Utils.SendMessage(text, Player.PlayerId, $"<color={RoleInfo.RoleColorCode}>{GetString("KarutaMaster")}</color>");

    public override void OnStartMeeting()
    {
        if (!AmongUsClient.Instance.AmHost) return;
        state.BeginMeeting(OptionRest.GetInt());
        _ = new LateTask(() =>
        {
            if (Talking && Present(Player) && Player.IsAlive()) Tell(GetString(state.Rest > 0 ? "KarutaMasterResting" : "KarutaMasterUsage"));
        }, 3f, "KarutaMaster.Guide", true);
    }

    internal void Take(string[] args)
    {
        if (args.Length < 2) { Tell(GetString("KarutaMasterUsage")); return; }
        if (state.Failed || state.Rest > 0) { Tell(GetString("KarutaMasterResting")); return; }
        if (!state.CanTry(OptionPerMeeting.GetInt())) { Tell(GetString("KarutaMasterNoMore")); return; }
        var target = Find(args[0]);
        if (target == null || target == Player || !target.IsAlive()) { Tell(GetString("NewYearNoTarget")); return; }
        if (state.Taken.Contains(target.PlayerId)) { Tell(GetString("KarutaMasterTaken")); return; }
        if (!UtilsRoleInfo.GetRoleByInputName(string.Concat(args.Skip(1)), out var role, true) || !role.IsMainRole()) { Tell(GetString("KarutaMasterNoRole")); return; }

        var name = UtilsName.GetPlayerColor(target, true);
        var roleName = UtilsRoleText.GetRoleColorAndtext(role);
        if (!Matches(target, role))
        {
            state.Failed = true;
            Tell(string.Format(GetString("KarutaMasterMiss"), name, roleName));
            UtilsGameLog.AddGameLog("KarutaMaster", string.Format(GetString("KarutaMasterLogMiss"), UtilsName.GetPlayerColor(Player, true), name, roleName));
            return;
        }
        state.Take(target.PlayerId);
        cards = state.Taken.Count;
        SyncState();
        Tell(string.Format(GetString("KarutaMasterHit"), name, roleName, cards, OptionNeed.GetInt()));
        UtilsGameLog.AddGameLog("KarutaMaster", string.Format(GetString("KarutaMasterLogHit"), UtilsName.GetPlayerColor(Player, true), name, roleName));
        if (cards >= OptionNeed.GetInt()) Win();
    }

    // ゲッサーの当たりと同じ考え方
    static bool Matches(PlayerControl target, CustomRoles role)
        => MagicalGirl.IsMatchedGuess(target, role) || target.GetCustomRole() == role
            || role is CustomRoles.SatsumatoImo && target.GetCustomRole() is CustomRoles.SatsumatoImoC or CustomRoles.SatsumatoImoM;

    void Win()
    {
        if (won || !Player.IsAlive() || CustomWinnerHolder.WinnerTeam != CustomWinner.Default) return;
        if (!CustomWinnerHolder.ResetAndSetAndChWinner(CustomWinner.KarutaMaster, Player.PlayerId, AddWin: false)) return;
        won = true;
        CustomWinnerHolder.NeutralWinnerIds.Add(Player.PlayerId);
        if (GameManager.Instance != null) GameManager.Instance.LogicFlow.CheckEndCriteria();
    }

    protected override void WriteState(MessageWriter writer) => writer.WritePacked(cards);
    protected override void ReadState(MessageReader reader) => cards = reader.ReadPackedInt32();
    public override string GetProgressText(bool comms = false, bool GameLog = false) => Utils.ColorString(RoleInfo.RoleColor, $"({cards}/{OptionNeed.GetInt()})");
}
