using HarmonyLib;
using UnityEngine;
using TownOfHost.Modules;

namespace TownOfHost.Patches
{
    [HarmonyPatch(typeof(LobbyBehaviour), nameof(LobbyBehaviour.Update))]
    public static class AutoStartPatch
    {
        private static float timer = 0f;
        private static int lastPlayerCount = 0;
        /// <summary>タイマーを数えている部屋。部屋が変わったら(作り直し・入り直し)0から数え直す</summary>
        private static int lastGameId = 0;
        /// <summary>最後に人数が変わった時刻(入ってきた直後の人は色などの準備がまだなので、少し待つ)</summary>
        private static float lastCountChangedAt = 0f;
        /// <summary>入ってきてから自動スタートしてよくなるまでの秒数</summary>
        private const float JoinSettleSeconds = 5f;
        /// <summary>Among Usで試合を始められる最少人数</summary>
        private const int MinPlayers = 4;
        /// <summary>自動スタートまでの残りを全員のチャットに知らせる秒数 (大きい順)</summary>
        private static readonly int[] NoticeMarks = { 60, 30, 10 };
        /// <summary>前のフレームの残り秒数 (お知らせの秒数をまたいだかを見る)</summary>
        private static float previousRemaining = float.MaxValue;

        /// <summary>最後に知らせた、足りない人数。出入りのたびに何度も出さないよう、間も空ける</summary>
        private static int toldMissing;
        private static float toldMissingAt = float.MinValue;
        private const float MissingNoticeInterval = 30f;

        /// <summary>GMがOFFで止まっていることを、もう知らせた部屋</summary>
        private static int gmToldGameId;
        private static float gmOffSeconds;

        /// <summary>「GMがONの時だけ」の設定で止まっていることを、部屋ごとに1回、ホストだけに知らせる</summary>
        private static void TellGmOff()
        {
            if (!GameStates.IsLobby || !Options.OptionAutoStartSetting.GetBool() || !Options.OptionAutoStartGM.GetBool()
                || Options.EnableGM.GetBool() || PlayerControl.LocalPlayer == null)
            {
                gmOffSeconds = 0f;
                return;
            }
            var gameId = AmongUsClient.Instance.GameId;
            if (gameId == gmToldGameId || (gmOffSeconds += Time.deltaTime) < 10f) return;
            gmToldGameId = gameId;
            Utils.SendMessage("GMがOFFなので、自動スタートは止まっています。GMをONにすると動きます。", PlayerControl.LocalPlayer.PlayerId, "<#00c1ff>【自動スタート】</color>");
        }

        public static void Postfix()

        {
            if (!AmongUsClient.Instance.AmHost) return;

            TellGmOff();
            if (!Options.OptionAutoStartSetting.GetBool()

                || (Options.OptionAutoStartGM.GetBool() && !Options.EnableGM.GetBool())
                || !GameStates.IsLobby)
            {
                // 自動スタートを使わない間は数えない(後でONにした時に古い時間から始まらないように)
                timer = 0f;
                lastPlayerCount = 0;
                previousRemaining = float.MaxValue;
                return;
            }

            // 部屋が変わったら0から数え直す。
            // (以前は前の部屋の時間が残っていて、作り直した部屋で人が入ってきた直後に試合が始まり、
            //  準備のできていない人がいるせいで開始処理が壊れ、未導入の人がまとめて落ちていた)
            var gameId = AmongUsClient.Instance.GameId;
            if (gameId != lastGameId)
            {
                lastGameId = gameId;
                timer = 0f;
                lastPlayerCount = 0;
                lastCountChangedAt = Time.time;
                previousRemaining = float.MaxValue;
                toldMissing = 0;
            }
            int playerCount = PlayerControl.AllPlayerControls.Count;

            if (Options.OptionAutoStartLimitAnotherSetting.GetBool() && lastPlayerCount != 15 && playerCount == 15)
            {
                float limit15 = Options.OptionAutoStartLimitAnother.GetFloat();
                if (timer > limit15 - 20f)
                    timer = limit15 - 20f;
            }
            if (playerCount != lastPlayerCount) lastCountChangedAt = Time.time;
            lastPlayerCount = playerCount;

            timer += Time.deltaTime;

            float limit = (Options.OptionAutoStartLimitAnotherSetting.GetBool() && playerCount == 15)
                ? Options.OptionAutoStartLimitAnother.GetFloat()
                : Options.OptionAutoStartLimit.GetFloat();

            AnnounceRemaining(limit - timer, MinPlayers - playerCount);

            if (timer < limit) return;
            // 時間になっても、全員の準備ができるまでは待つ(タイマーはそのままなので、準備ができたらすぐ始まる)
            if (!IsReadyToStart(playerCount)) return;

            timer = 0f;
            previousRemaining = float.MaxValue;

            // 自動スタート前にモデレーター名プレフィックスを除去（暗転防止）
            Moderator.StripModeratorDisplayNamesForGame();

            _ = new LateTask(() =>
            {
                var gsm = DestroyableSingleton<GameStartManager>.Instance;
                if (gsm == null || !GameStates.IsLobby) return;
                if (!IsReadyToStart(PlayerControl.AllPlayerControls.Count)) return;
                gsm.countDownTimer = 0.1f;
                gsm.startState = GameStartManager.StartingStates.Countdown;
            }, 0.15f, "AutoStart.DelayedStart", true);
        }

        /// <summary>
        /// 残りが60秒・30秒・10秒になった時に、全員のチャットに「自動スタートまで残り○秒」を1回ずつ出す。
        /// 15人になって残りが一気に縮んだ時など、一度に複数またいだ時は1回だけ、本当の残り秒数で出す
        /// </summary>
        private static void AnnounceRemaining(float remaining, int missing)
        {
            try
            {
                int crossed = -1;
                foreach (var mark in NoticeMarks)
                    if (previousRemaining > mark && remaining <= mark && remaining > 0f) crossed = mark;
                previousRemaining = remaining;
                if (missing > 0)
                {
                    // 人数が足りない間は時間になっても始まらないので、残り時間ではなく理由を知らせる
                    if (remaining > NoticeMarks[0] || missing == toldMissing || Time.time - toldMissingAt < MissingNoticeInterval) return;
                    toldMissing = missing;
                    toldMissingAt = Time.time;
                    Utils.SendMessage($"あと{missing}人そろったら自動スタートします。（{MinPlayers}人から始められます）", byte.MaxValue, "<#00c1ff>【自動スタート】</color>");
                    return;
                }
                toldMissing = 0;
                if (crossed >= 0)
                    Utils.SendMessage($"自動スタートまで残り{System.Math.Min(crossed, Mathf.CeilToInt(remaining))}秒です。", byte.MaxValue, "<#00c1ff>【自動スタート】</color>");
            }
            catch (System.Exception e)
            {
                Logger.Warn($"自動スタートの残り時間のお知らせに失敗: {e.Message}", "AutoStart");
            }
        }

        /// <summary>試合を始めても壊れない状態か(人数が足りている・入ってきたばかりの人がいない・全員の色が決まっている)</summary>
        private static bool IsReadyToStart(int playerCount)
        {
            if (playerCount < MinPlayers) return false;
            if (Time.time - lastCountChangedAt < JoinSettleSeconds) return false;
            var gsm = DestroyableSingleton<GameStartManager>.Instance;
            if (gsm != null && gsm.startState != GameStartManager.StartingStates.NotStarting) return false; // もう開始中
            foreach (var pc in PlayerControl.AllPlayerControls)
            {
                if (pc == null || pc.Data == null || pc.Data.Disconnected) return false;
                if (pc.Data.DefaultOutfit == null || pc.Data.DefaultOutfit.ColorId < 0) return false;
            }
            return true;
        }
    }
}
