using System;

namespace TownOfHost.Modules;

// Game-independent reducer for the owner's explicitly enabled local notification bridge.
internal sealed class NextMatchState
{
    private bool playing;
    private bool awaitingLobby;
    private long endedAt;
    internal long Round { get; private set; }
    internal long ReadyRound { get; private set; }
    internal long ReadyAt { get; private set; }

    internal void Observe(string state, long now)
    {
        if (awaitingLobby && now - endedAt > 120) awaitingLobby = false;
        if (state == "InGame")
        {
            if (!playing) { Round++; playing = true; awaitingLobby = false; }
        }
        else if (state == "Ended")
        {
            if (playing) { awaitingLobby = true; endedAt = now; playing = false; }
        }
        else if (state == "Lobby")
        {
            // A disconnect/start cancellation is not a completed match.
            playing = false;
            if (awaitingLobby) { ReadyRound = Round; ReadyAt = now; awaitingLobby = false; }
        }
        else if (state == "Guest")
        {
            playing = false; awaitingLobby = false;
        }
        else
        {
            playing = false; // Preserve a confirmed end briefly for automatic room recreation.
        }
    }
}
