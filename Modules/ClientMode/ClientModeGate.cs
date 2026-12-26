using System.Collections.Generic;

namespace TownOfHost.Modules;

// クライアントモードの部屋で、Shell の返事がない人をどうするかの判定だけ (tests/ClientMode.Tests で確かめる)。
// 返事は通信の都合で遅れたり届かなかったりするので、何度か聞き直してから退出させる。
internal sealed class ClientModeGate
{
    internal enum Act { None, Ask, Kick }

    internal const float AskInterval = 5f;
    internal const float KickAfter = 20f;

    private readonly Dictionary<int, (float Since, float NextAsk)> waiting = new();

    internal Act Check(int clientId, bool ready, float now)
    {
        if (ready) { waiting.Remove(clientId); return Act.None; }
        if (!waiting.TryGetValue(clientId, out var state) || now < state.Since)
        {
            waiting[clientId] = (now, now + AskInterval);
            return Act.None;
        }
        if (now - state.Since >= KickAfter) { waiting.Remove(clientId); return Act.Kick; }
        if (now < state.NextAsk) return Act.None;
        waiting[clientId] = (state.Since, now + AskInterval);
        return Act.Ask;
    }

    internal void Clear() => waiting.Clear();
}
