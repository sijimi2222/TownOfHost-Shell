using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using TownOfHost.Roles.Core;

namespace TownOfHost.Modules;

/// <summary>
/// ローカルの部屋で、1人でも個人メッセージなどを試せるようにするダミー。「/cmd bot」で出す。
/// TestBotManager の隠すボットと違い、村人として試合と会議に出て、個人メッセージに返事をする。オンラインの部屋では出せない
/// </summary>
[HarmonyPatch]
internal static class PracticeDummy
{
    private static readonly List<PlayerControl> dummies = new();
    private static readonly Dictionary<byte, CustomRoles> teams = new(); // 部屋主と同じ陣営にするダミー
    private static readonly System.Random random = new();

    internal static int Count
    {
        get
        {
            dummies.RemoveAll(pc => pc == null);
            return dummies.Count;
        }
    }

    internal static bool Any => AmongUsClient.Instance != null && AmongUsClient.Instance.AmHost && GameStates.IsLocalGame && Count > 0;

    private static bool Is(PlayerControl pc) => pc != null && Any && dummies.Any(dummy => dummy.PlayerId == pc.PlayerId);

    /// <summary>「/cmd bot 名前」「/cmd bot 人数」「/cmd bot 人数 インポスター」。結果の知らせを返す</summary>
    internal static string Spawn(string text)
    {
        var (count, name, team) = PracticeDummyText.Parse(text);
        CustomRoles role = team switch { "Impostor" => CustomRoles.Impostor, "Jackal" => CustomRoles.Jackal, _ => CustomRoles.NotAssigned };
        int made = 0;
        for (; made < count && Count < PracticeDummyText.Max; made++)
        {
            var dummy = TestBotManager.Spawn(name ?? $"ダミー{Count + 1}", practice: true);
            if (dummy == null) break;
            dummies.Add(dummy);
            if (role == CustomRoles.NotAssigned) teams.Remove(dummy.PlayerId);
            else
            {
                foreach (var id in teams.Keys.ToArray()) teams[id] = role; // 陣営は1つだけ。後から出した方に合わせる
                teams[dummy.PlayerId] = role;
            }
            if (made != 0) continue;
            byte first = dummy.PlayerId;
            _ = new LateTask(() => Greet(first), 2.5f, "PracticeDummy.Greet", true);
        }
        if (made == 0) return "ダミーを出せませんでした。部屋がいっぱいかもしれません。";
        string side = role == CustomRoles.NotAssigned ? "" : $"\n次の試合は、部屋主とこのダミーが{UtilsRoleText.GetRoleName(role).RemoveHtmlTags()}になります。";
        return $"ダミーを{made}人出しました。個人メッセージを送ると返事をします。{side}\nダミーがいる間は、試合が勝手に終わりません。\n消す時は /cmd botclear";
    }

    internal static int Clear()
    {
        int count = Count;
        foreach (var dummy in dummies.ToArray()) TestBotManager.Remove(dummy);
        Forget();
        return count;
    }

    internal static void Forget()
    {
        dummies.Clear();
        teams.Clear();
    }

    /// <summary>役を配る時の、このダミーの役。いつもはただの村人</summary>
    internal static CustomRoles RoleOf(PlayerControl dummy) => Is(dummy) && teams.TryGetValue(dummy.PlayerId, out var role) ? role : CustomRoles.Crewmate;

    /// <summary>陣営の決まったダミーがいる時、部屋主も同じ役にする。役の指定 (FixedRoleAssign) を使う時は true</summary>
    internal static bool FixHost()
    {
        if (!Any) return false;
        var mate = dummies.FirstOrDefault(dummy => teams.ContainsKey(dummy.PlayerId));
        if (mate == null) return false;
        FixedRoleAssign.Clear(); // デバッグ用の指定は、デバッグモードの時だけの物
        FixedRoleAssign.Set(PlayerControl.LocalPlayer, teams[mate.PlayerId]);
        return true;
    }

    /// <summary>陣営チャットに送った時。同じ陣営のダミーの1人が返事をする</summary>
    internal static void AnswerGroup(CustomRoles group, string message)
    {
        if (!Any) return;
        string reply = PracticeDummyText.Reply(message, random.Next());
        int pick = random.Next();
        _ = new LateTask(() =>
        {
            if (!Any || !GameStates.IsMeeting || PlayerControl.LocalPlayer == null) return;
            var mates = dummies.Where(dummy => teams.TryGetValue(dummy.PlayerId, out var role) && role == group && dummy.IsAlive()).ToArray();
            if (mates.Length == 0) return;
            var color = UtilsRoleText.GetRoleColor(group);
            var mark = group == CustomRoles.Impostor ? "★" : "Φ"; // 前からある /sc の見た目
            Utils.SendMessage(reply.Mark(color), PlayerControl.LocalPlayer.PlayerId, Utils.ColorString(color, $"{mark}{mates[pick % mates.Length].GetPlayerColor()}{mark}"));
        }, 1.8f, "PracticeDummy.AnswerGroup", true);
    }

    /// <summary>個人メッセージがダミーに届いた時。少し待ってから返事をする</summary>
    internal static void Answer(PlayerControl from, PlayerControl to, string message)
    {
        if (from == null || from.isDummy || !Is(to)) return;
        byte dummy = to.PlayerId, person = from.PlayerId;
        string reply = PracticeDummyText.Reply(message, random.Next());
        _ = new LateTask(() => Say(dummy, person, reply), 1.8f, "PracticeDummy.Answer", true);
    }

    private static void Greet(byte dummy)
    {
        if (PlayerControl.LocalPlayer != null) Say(dummy, PlayerControl.LocalPlayer.PlayerId, PracticeDummyText.Greeting(random.Next()));
    }

    private static void Say(byte dummy, byte person, string text)
    {
        if (!Any || Options.OptionGameChatHideChat?.GetBool() != true || !(GameStates.IsLobby || GameStates.IsMeeting)) return;
        PlayerControl from = PlayerCatch.GetPlayerById(dummy), to = PlayerCatch.GetPlayerById(person);
        if (!Is(from) || to == null || to.Data == null || to.Data.Disconnected) return;
        if (GameStates.IsMeeting && (!from.IsAlive() || !to.IsAlive())) return;
        SecretChat.Deliver(from, to, text);
    }

    // 会議では、生きているダミーの誰か1人が先に話しかける
    [HarmonyPatch(typeof(MeetingHud), nameof(MeetingHud.Start)), HarmonyPostfix]
    private static void MeetingStartPostfix()
    {
        if (!Any) return;
        _ = new LateTask(() =>
        {
            if (!Any || !GameStates.IsMeeting) return;
            var alive = dummies.Where(dummy => dummy.IsAlive()).ToArray();
            if (alive.Length > 0) Greet(alive[random.Next(alive.Length)].PlayerId);
        }, 6f, "PracticeDummy.Meeting", true);
    }
}
