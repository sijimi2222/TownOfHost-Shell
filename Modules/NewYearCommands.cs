using TownOfHost.Roles.Core;
using TownOfHost.Roles.Crewmate;
using TownOfHost.Roles.Neutral;
using static TownOfHost.Translator;

namespace TownOfHost.Modules;

// お正月の役の命令: /cmd 開ける・捨てる・年賀状・かるた
// 打った文は、ほかの人には見せない (MODの無い人の「/cmd …」は、公式サーバーではホストにだけ届く)
public static class NewYearCommands
{
    /// <summary>自分で打った時。true ならふつうのチャットには流さない</summary>
    public static bool TryHandleLocal(string text)
    {
        if (NewYearRules.Parse(text, out _) == NewYearCommand.None) return false;
        if (AmongUsClient.Instance.AmHost) TryHandle(PlayerControl.LocalPlayer, text);
        else ChatCommands.RequestCommandProcessingFromHost("/cmd " + string.Join(" ", NewYearRules.Words(text)));
        return true;
    }

    /// <summary>ホストが受け取った時</summary>
    public static bool TryHandle(PlayerControl player, string text)
    {
        var command = NewYearRules.Parse(text, out var args);
        if (command == NewYearCommand.None) return false;
        if (!AmongUsClient.Instance.AmHost || player == null) return true;
        if (!NewYearRole.Talking) Utils.SendMessage(GetString("NewYearOnlyMeeting"), player.PlayerId);
        else if (!player.IsAlive()) Utils.SendMessage(GetString("NewYearDead"), player.PlayerId);
        else if (command is NewYearCommand.Open or NewYearCommand.Discard) LuckyBag.Choose(player, command == NewYearCommand.Open);
        else if (command == NewYearCommand.Card && player.GetRoleClass() is Nengajo nengajo) nengajo.Send(args);
        else if (command == NewYearCommand.Karuta && player.GetRoleClass() is KarutaMaster karuta) karuta.Take(args);
        else Utils.SendMessage(GetString("NewYearWrongRole"), player.PlayerId);
        return true;
    }
}
