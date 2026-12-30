using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using TownOfHost.Roles.Core;
using TownOfHost.Roles.Neutral;

namespace TownOfHost.Modules;

// ホストモードの陣営チャット (2026-12-29 ユーザー指示)。個人秘匿モードの「だれに送る？」に、自分が入っているグループを並べる。
// ・だれがどのグループかは、クライアントモードのスマホと同じ決まり (Circles) でホストが決め、MOD を入れた本人にだけ知らせる
//   (参加者の MOD に自分で考えさせると、まだ自分の役に気付いていない人などに正体が見えてしまう)
// ・文は、前からある /sc /lc /tc /cc /fc /rj で送る。だれに届くか・どう見えるかは今までと同じ
internal static partial class PhoneChat
{
    private static PhoneThread[] side = Array.Empty<PhoneThread>();
    private static bool sideFailed;

    /// <summary>ホストモードの会議で、今自分が送れるグループ</summary>
    internal static IReadOnlyList<PhoneThread> SideGroups => !Shown && GameStates.IsMeeting ? side : Array.Empty<PhoneThread>();

    private static bool ServingSide => AmongUsClient.Instance != null && AmongUsClient.Instance.AmHost && !ClientMode.Active
        && GameStates.IsMeeting && !GameStates.ExiledAnimate && CanTalk(MeetingHud.Instance);

    internal static string NameOf(PhoneThread thread) => UtilsRoleText.GetRoleName((CustomRoles)thread.Role).RemoveHtmlTags();

    /// <summary>グループに送る命令</summary>
    internal static string KindOf(CustomRoles role) => role switch
    {
        CustomRoles.Twins or CustomRoles.Triplets => "tc",
        CustomRoles.Connecting => "cc",
        CustomRoles.Freeter => "fc",
        CustomRoles.Romeo => "rj",
        _ => role.IsLovers() ? "lc" : "sc"
    };

    /// <summary>会議中、毎フレーム。送れるグループが変わった人にだけ、1人ずつ間を空けて知らせる</summary>
    internal static void SideTick()
    {
        if (sideFailed || !ServingSide || Time.time < nextCheck) return;
        nextCheck = Time.time + 1f;
        try
        {
            var circles = Circles();
            foreach (var viewer in PlayerCatch.AllPlayerControls)
            {
                if (!Present(viewer) || viewer.isDummy) continue;
                bool local = viewer == PlayerControl.LocalPlayer;
                if (!local && !viewer.IsModClient()) continue;
                var groups = !viewer.IsAlive() || Monika.IsTrashed(viewer) ? Array.Empty<PhoneThread>()
                    : circles.Where(circle => !circle.Blocked && circle.Speakers.Contains(viewer.PlayerId)).Select(circle => circle.Thread).ToArray();
                var signature = string.Join(";", groups.Select(thread => $"{thread.Role},{thread.Key}"));
                if (sent.TryGetValue(viewer.PlayerId, out var before) ? before == signature : signature == "") continue;
                sent[viewer.PlayerId] = signature;
                if (local) { side = groups; continue; }
                Send(viewer, writer =>
                {
                    writer.Write((byte)Op.Groups);
                    writer.Write((byte)groups.Length);
                    foreach (var thread in groups) Write(writer, thread);
                });
                nextCheck = Time.time + 0.3f;
                return;
            }
        }
        catch (Exception e)
        {
            // 会議は止めない。一覧にグループが出なくなるだけで、/sc などは今までどおり使える
            sideFailed = true;
            side = Array.Empty<PhoneThread>();
            Logger.Exception(e, "PhoneChat.Side");
        }
    }
}
