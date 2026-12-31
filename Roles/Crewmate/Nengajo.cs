using System.Collections.Generic;
using System.Linq;
using AmongUs.GameOptions;
using Hazel;
using TownOfHost.Modules;
using TownOfHost.Roles.Core;

namespace TownOfHost.Roles.Crewmate;

// 年賀状屋: 会議中に /cmd 年賀状 番号 文 で、差出人の名前を出さずに1人だけに文を送る
// ・送った相手が次の会議までにキルされると、キルした人の陣営が分かる
public sealed class Nengajo : NewYearRole
{
    public static readonly SimpleRoleInfo RoleInfo =
        SimpleRoleInfo.Create(
            typeof(Nengajo),
            player => new Nengajo(player),
            CustomRoles.Nengajo,
            () => RoleTypes.Crewmate,
            CustomRoleTypes.Crewmate,
            1004600,
            SetupOptionItem,
            "nenga",
            "#e8635a",
            (0, -35),
            introSound: () => GetIntroSound(RoleTypes.Crewmate),
            from: From.TownOfHost_Shell,
            isNewRole: true
        );
    public Nengajo(PlayerControl player) : base(RoleInfo, player) => left = OptionTotal.GetInt();

    static OptionItem OptionPerMeeting, OptionTotal, OptionTellKiller;
    enum OptionName { NengajoPerMeeting, NengajoTotal, NengajoTellKiller }
    static void SetupOptionItem()
    {
        OptionPerMeeting = IntegerOptionItem.Create(RoleInfo, 10, OptionName.NengajoPerMeeting, new(1, 15, 1), 1, false).SetValueFormat(OptionFormat.Times);
        OptionTotal = IntegerOptionItem.Create(RoleInfo, 11, OptionName.NengajoTotal, new(1, 99, 1), 3, false).SetValueFormat(OptionFormat.Times);
        OptionTellKiller = BooleanOptionItem.Create(RoleInfo, 12, OptionName.NengajoTellKiller, true, false);
    }

    int left, sentNow;
    readonly HashSet<byte> sentTo = new();

    void Tell(byte id, string text) => Utils.SendMessage(text, id, $"<color={RoleInfo.RoleColorCode}>{GetString("NengajoTitle")}</color>");

    internal void Send(string[] args)
    {
        var me = Player.PlayerId;
        if (args.Length < 2) { Tell(me, GetString("NengajoUsage")); return; }
        if (left <= 0 || sentNow >= OptionPerMeeting.GetInt()) { Tell(me, GetString("NengajoNoUses")); return; }
        var target = Find(args[0]);
        if (target == null || target.PlayerId == me || !target.IsAlive()) { Tell(me, GetString("NewYearNoTarget")); return; }
        var text = string.Join(" ", args.Skip(1)).RemoveHtmlTags().Trim();
        if (text == "") { Tell(me, GetString("NengajoUsage")); return; }
        left--;
        sentNow++;
        sentTo.Add(target.PlayerId);
        SyncState();
        Tell(target.PlayerId, text);
        Tell(me, string.Format(GetString("NengajoSent"), UtilsName.GetPlayerColor(target, true), left));
    }

    public override void OnStartMeeting()
    {
        if (!AmongUsClient.Instance.AmHost) return;
        sentNow = 0;
        var killed = sentTo.Select(PlayerCatch.GetPlayerById).Where(pc => pc != null && !pc.IsAlive()).ToArray();
        sentTo.Clear();
        if (!Player.IsAlive()) return;
        var lines = new List<string>();
        foreach (var target in killed)
        {
            var killer = target.GetRealKiller();
            if (!OptionTellKiller.GetBool() || killer == null || killer == target || PlayerState.GetByPlayerId(target.PlayerId).DeathReason == CustomDeathReason.Vote) continue;
            lines.Add(string.Format(GetString("NengajoKiller"), UtilsName.GetPlayerColor(target, true), GetString(killer.GetCustomRole().GetCustomRoleTypes() switch
            {
                CustomRoleTypes.Impostor or CustomRoleTypes.Madmate => "NengajoImpostor",
                CustomRoleTypes.Neutral => "NengajoNeutral",
                _ => "NengajoCrew"
            })));
        }
        _ = new LateTask(() =>
        {
            if (!Talking || !Present(Player) || !Player.IsAlive()) return;
            if (lines.Count > 0) Tell(Player.PlayerId, string.Join("\n", lines));
            if (left > 0) Tell(Player.PlayerId, GetString("NengajoUsage"));
        }, 3f, "Nengajo.Killer", true);
    }

    protected override void WriteState(MessageWriter writer) => writer.WritePacked(left);
    protected override void ReadState(MessageReader reader) => left = reader.ReadPackedInt32();
    public override string GetProgressText(bool comms = false, bool GameLog = false) => Utils.ColorString(RoleInfo.RoleColor, $"({left})");
}
