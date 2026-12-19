using System.Collections.Generic;
using Hazel;

namespace TownOfHost.Modules;

internal static class MeetingResultSender
{
    // SyncVoteResult は Shell 用。通常の参加者には本編の VotingComplete だけで足りる。
    internal static void SendModSummary(MeetingVoteManager.VoteResult result, string text)
    {
        var host = PlayerControl.LocalPlayer;
        var sent = new HashSet<int>();
        foreach (var player in PlayerCatch.AllPlayerControls)
        {
            if (player == null || player == host || player.AmOwner || player.notRealPlayer ||
                player.Data == null || player.Data.Disconnected || !player.IsModClient()) continue;
            var id = player.GetClient()?.Id ?? -1;
            // 負の宛先は全員送信になるため、切断途中なら送らない。
            if (id < 0 || id == AmongUsClient.Instance.ClientId || !sent.Add(id)) continue;
            using var sender = CustomRpcSender.Create("SyncVoteResult", SendOption.None);
            sender.StartMessage(id).StartRpc(host.NetId, (byte)CustomRPC.SyncModSystem)
                .Write((int)RPC.ModSystem.SyncVoteResult)
                .Write(result.Exiled?.PlayerId ?? byte.MaxValue)
                .Write(result.IsTie).Write(result.OverrideExiled).Write(result.OverruleNonce)
                .Write(text).EndRpc();
            sender.SendMessage();
        }
    }

    internal static void Complete(MeetingHud hud, MeetingHud.VoterState[] states, MeetingVoteManager.VoteResult result)
    {
        if (AmongUsClient.Instance.AmHost)
        {
            // 全員に同じ結果を渡す。1人ずつ同じ Reliable を連続送信しない。
            // RpcVotingComplete はホストにも実際の追放を適用するため、送信とローカル処理は分ける。
            using var sender = CustomRpcSender.Create("DeMeetingEndRpc", SendOption.Reliable);
            sender.StartMessage().StartRpc(hud.NetId, RpcCalls.VotingComplete).WritePacked(states.Length);
            foreach (var state in states) state.Serialize(sender.stream);
            sender.Write(result.Exiled == null ? byte.MaxValue : result.Exiled.PlayerId)
                .Write(result.IsTie).Write(result.OverrideExiled != byte.MaxValue)
                .Write(result.OverruleNonce).EndRpc();
            sender.SendMessage();
        }
        // 暗転対策でホスト視点だけは従来通り追放なし・同票。実際の追放は既存の後処理に任せる。
        hud.VotingComplete(states, null, true, false, 0);
    }
}
