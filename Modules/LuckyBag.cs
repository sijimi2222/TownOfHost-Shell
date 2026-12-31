using System;
using System.Collections.Generic;
using System.Linq;
using TownOfHost.Roles.Core;
using static TownOfHost.Translator;

namespace TownOfHost.Modules;

// 福袋の中身と、開けるか捨てるかの受け付け (ホストだけ)。ナイス福袋屋とイビル福袋屋で共通
// ・受け取った人には、どちらの福袋でもまったく同じ文が届く
// ・中身が決まるのは会議が終わってから。選ばなければ捨てたことになる
public static class LuckyBag
{
    sealed class Bag
    {
        public LuckyBagRole Giver;
        public bool? Open;
    }
    static readonly Dictionary<byte, Bag> bags = new();
    const float EffectDelay = 5f, NoticeSeconds = 12f;
    internal const string Color = "#ff5a3c";

    // 効果が目に見えて、どの陣営がもらっても困らない属性だけ
    static readonly CustomRoles[] Good = { CustomRoles.Speeding, CustomRoles.Lighting, CustomRoles.Seeing, CustomRoles.Autopsy, CustomRoles.Tiebreaker, CustomRoles.PlusVote, CustomRoles.Watching };
    static readonly CustomRoles[] Bad = { CustomRoles.NonReport, CustomRoles.Water, CustomRoles.Clumsy, CustomRoles.Slacker, CustomRoles.Sunglasses, CustomRoles.Notvoter, CustomRoles.Transparent, CustomRoles.Elector };

    [Attributes.GameModuleInitializer]
    public static void Reset() => bags.Clear();

    internal static bool Has(byte id) => bags.ContainsKey(id);
    internal static void Give(LuckyBagRole giver, byte id) => bags[id] = new Bag { Giver = giver };

    /// <summary>会議の始め</summary>
    public static void MeetingOpened()
    {
        if (!AmongUsClient.Instance.AmHost || bags.Count == 0) return;
        foreach (var id in bags.Keys.Where(id => !Living(PlayerCatch.GetPlayerById(id))).ToArray()) bags.Remove(id);
        foreach (var id in bags.Keys.ToArray())
            _ = new LateTask(() =>
            {
                if (NewYearRole.Talking && bags.ContainsKey(id) && Living(PlayerCatch.GetPlayerById(id))) Tell(id, GetString("LuckyBagArrived"));
            }, 3f, "LuckyBag.Arrived", true);
    }

    internal static void Choose(PlayerControl player, bool open)
    {
        if (!bags.TryGetValue(player.PlayerId, out var bag)) { Tell(player.PlayerId, GetString("LuckyBagNone")); return; }
        if (bag.Open != null) { Tell(player.PlayerId, GetString("LuckyBagAlready")); return; }
        bag.Open = open;
        Tell(player.PlayerId, GetString(open ? "LuckyBagOpened" : "LuckyBagDiscarded"));
        TellGiver(bag, player, open);
    }

    /// <summary>会議が終わって、追放された人が決まった後</summary>
    public static void MeetingEnded()
    {
        if (!AmongUsClient.Instance.AmHost) return;
        // 渡した相手が会議の前に死んでいても、配った印は会議のたびに消す
        foreach (var giver in CustomRoleManager.AllActiveRoles.Values.OfType<LuckyBagRole>().ToArray()) giver.BagsEnded();
        if (bags.Count == 0) return;
        var ended = bags.ToArray();
        bags.Clear();
        if (CustomWinnerHolder.WinnerTeam != CustomWinner.Default) return;
        foreach (var (id, bag) in ended)
        {
            var player = PlayerCatch.GetPlayerById(id);
            if (!Living(player) || Main.AfterMeetingDeathPlayers.ContainsKey(id)) continue;
            if (bag.Open == null) TellGiver(bag, player, false);
            if (bag.Open == true) Apply(player, bag.Giver);
        }
    }

    static void Apply(PlayerControl player, LuckyBagRole giver)
    {
        var id = player.PlayerId;
        var result = giver.Draw();
        Logger.Info($"{player.Data.GetLogPlayerName()} の福袋: {result}", "LuckyBag");
        if (result == LuckyBagResult.Bomb)
        {
            player.SetRealKiller(giver.Player);
            MeetingHudPatch.TryAddAfterMeetingDeathPlayers(CustomDeathReason.LuckyBag, id);
            giver.BagKilled();
            Log(GetString("LuckyBagBomb"));
            return;
        }
        // 会議明けの役の付け直しが終わってから付ける
        _ = new LateTask(() =>
        {
            if (!GameStates.InGame || GameStates.IsEnded || CustomWinnerHolder.WinnerTeam != CustomWinner.Default || !Living(player)) return;
            string text;
            var state = PlayerState.GetByPlayerId(id);
            var addon = result == LuckyBagResult.Great ? CustomRoles.NotAssigned : Pick(player, result == LuckyBagResult.Good ? Good : Bad);
            if (addon != CustomRoles.NotAssigned)
            {
                player.RpcSetCustomRole(addon);
                player.MarkDirtySettings();
                text = string.Format(GetString(result == LuckyBagResult.Good ? "LuckyBagGood" : "LuckyBagBad"), UtilsRoleText.GetRoleColorAndtext(addon));
            }
            else if (result == LuckyBagResult.Bad) text = GetString("LuckyBagEmpty");
            else
            {
                // 大当たり。付けられる属性が残っていない当たりも、これにする
                state.HaveGuard.TryGetValue(1, out var guards);
                state.HaveGuard[1] = guards + 1;
                text = GetString("LuckyBagGreat");
            }
            Log(text);
            giver.Notify(id, text, Color, NoticeSeconds);
            Tell(id, text); // 次の会議でも読み返せるように
        }, EffectDelay, "LuckyBag.Apply", true);

        void Log(string text) => UtilsGameLog.AddGameLog("LuckyBag", $"{UtilsName.GetPlayerColor(player, true)}: {text}");
    }

    static CustomRoles Pick(PlayerControl player, CustomRoles[] list)
    {
        var free = list.Where(role => !player.GetCustomSubRoles().Contains(role) && CustomRolesHelper.CanHaveSubRole(player.GetCustomRole(), role)).ToArray();
        return free.Length == 0 ? CustomRoles.NotAssigned : free[IRandom.Instance.Next(free.Length)];
    }

    static bool Living(PlayerControl pc) => NewYearRole.Present(pc) && pc.IsAlive();
    static void Tell(byte id, string text) => Utils.SendMessage(text, id, $"<color={Color}>{GetString("LuckyBagTitle")}</color>");
    static void TellGiver(Bag bag, PlayerControl player, bool open)
    {
        if (NewYearRole.Present(bag.Giver.Player))
            Tell(bag.Giver.Player.PlayerId, string.Format(GetString(open ? "LuckyBagHeOpened" : "LuckyBagHeDiscarded"), UtilsName.GetPlayerColor(player, true)));
    }
}
