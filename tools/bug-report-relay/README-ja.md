# Shellのゲーム内バグ報告

ロビーの赤いBUGボタンから件名と本文を入力し、「バグを報告する」でDiscordの「バグ報告」フォーラムに新しい投稿を作ります。既存のShell バグ修正Botの認証を中継側に設定すれば、同じBot名義で投稿できます。Botの監視・自動修正機能は現在の方針どおりBot投稿を処理対象から外します。

「試合ログの添付」は初期状態でオフです。送信前にオン・オフ、投稿後に添付あり・なしが表示されます。オンの場合だけ、直近の試合の開始・会議・終了、Shellの警告やエラーのソースファイル名と行番号を添付します。添付にはチャット、部屋コード、フレンドコード、アカウント情報、元の `LogOutput.log` やログ本文を含めません。診断記録はメモリで160行まで保持し、次の試合で入れ替わります。ゲームを再起動すると消えます。

会議・チャットの診断では、固定されたイベント名、状態フラグ・カウンター、例外の型名も受け付けます。受付側は形式を限定し、チャット本文や任意のログ本文は受け付けません。160行の状態記録と最大文字数の日本語入力を併送できるよう、診断欄は24KiB、リクエスト全体は40KiBまでです。診断項目を追加するときは、ゲーム側と受付側の形式をそろえてテストしてください。

## テスト導入

1. `wrangler.jsonc` に運用者が確認したDiscordサーバーIDを設定します。既存フォーラムIDは `1560956581838069901` です。タグ必須のフォーラムでは実際のタグIDを指定します。中継はDiscordから取得したフォーラムの名前・種類・サーバー・IDを投稿前に確認します。
2. 中継用のHTTPSルートを設定します。Botにフォーラムを表示・投稿できる権限を与え、添付を有効にする場合はファイル添付権限も確認します。トークンはWorkerのSecret `DISCORD_BOT_TOKEN` に設定します。トークンはゲーム設定、DLL、Git、チャットに入れないでください。 [Discordのフォーラム投稿API](https://docs.discord.com/developers/resources/channel#start-thread-in-forum-or-media-channel) · [WorkersのSecret](https://developers.cloudflare.com/workers/configuration/secrets/)
3. Botの資格情報と異なるランダムな受付キーをWorkerのSecret `REPORT_ACCESS_KEY` に設定します。初回は配布範囲を絞った試験用です。キーを公開DLLや公開ZIPに配布せず、試験者のローカル設定にのみ入れます。受付はIP単位と全体でレート制限します。 [Workersのレート制限](https://developers.cloudflare.com/workers/runtime-apis/bindings/rate-limit/)
4. DLL導入後にBUGボタンを一度開くと、BepInExのShell設定ファイルに `[Bug Reports]` が作られます。ゲームを閉じて `EndpointUrl` に `https://<運用ホスト>/v1/bug-reports`、`AccessKey` に試験用受付キーを設定します。
5. 認められた試験フォーラムで、架空の件名・本文を添付オフ／オンの各1件で送信し、一操作につき1スレッド、Bot名義、本文、添付、タグを確認します。結果を確認できない場合は、自動再送せずDiscord上で既存投稿を照合します。

## ゲーム内の要望（/cmd req）

誰でもチャットで `/cmd req` と送ると、ホストのゲームが種類（1：役職の提案、2：機能の要望、3：その他）・件名・本文を順に聞き、同じ中継の `/v1/requests` からDiscordの要望チャンネルへ投稿します。受付キー・Botトークン・レート制限はバグ報告と共用です（レート制限のキーは `req:` を付けて分けています）。

- 送り先は `wrangler.jsonc` の `DISCORD_REQUEST_CHANNEL_ID` と `DISCORD_REQUEST_GUILD_ID` です。フォーラム（新しい投稿を作成）とテキストチャンネル（メッセージを投稿）の両方に対応します。タグ必須の場合は `DISCORD_REQUEST_TAG_ID` に既存のタグIDを指定します。今回は既存の「検討」です。タグは投稿前に送り先の available_tags に存在するか確認し、リクエスト本文からタグを選ばせません。BotにそのチャンネルのView Channelと投稿の権限が必要です。
- 公開投稿にはゲーム内の名前と、毎回ランダムに変わる受付番号だけを載せます。照合ID（フレンドコードのSHA-256）はWorkerに紐付くSQLiteのDurable Objectへ非公開保存します。原文のフレンドコード・PUIDは送らず、ホストPCの `TOHhm_DATA/request_senders.csv` にだけ記録します。これにより、別の人がホストの試合からの要望も照合できます。
- Shellサーバーのゲーム内要望スレッド内で、sijimi本人がDiscordの `/照合` を使うと照合IDを本人限定で表示します。Bot側は本人・サーバー・フォーラム・Bot自身の投稿を検査。中継側も本人IDと短時間有効のHMAC署名を検査し、公開受付キーだけでは読めません。失敗時の公開返信はありません。既存Botトークンをメモリ内で署名に使用し、新たなSecretは作りません。`REQUEST_LOOKUP_OWNER_ID` と `REQUEST_IDENTITIES` bindingが必要です。照合IDをAIの資料へ渡しません。
- `durable_objects` とSQLite migrationは `wrangler.jsonc` に含めています。初回だけストレージを作り、更新時も既存namespaceを保持します。無料プラン対応ですが、無料枠の上限があります。既存投稿の照合IDはBotの非公開legacy記録へ退避してから公開行だけを削除しています。本文・件名・タグは変えません。
- 日本語を標準のSystem.Text.Jsonでエスケープした場合でも送れるよう、リクエスト全体は16KiBまで受け付けます（各欄の文字数制限は維持）。
- リポジトリの `wrangler.jsonc` はバグ報告側のサーバー/タグが空欄、workers.dev無効のひな形です。そのまま `npx wrangler deploy` を実行せず、稼働中の投稿先・公開設定・レート制限を維持した運用設定を使ってください。今回のお手元での反映は[準備済みの手順](../../../../player-request-relay-ready-20261211/START-HERE-ja.md)を参照。`Deploy-Requests.ps1` は検証済みファイルを公式スクリプト更新APIで反映し、`keep_bindings: ["secret_text"]`で既存Secretを維持します。Wranglerの履歴取得APIでは403となるため、同じ既存認証による従来の更新方法を使います。準備段階ではdry-run/読み取り確認のみで、実際の反映は本人が実行します。更新前のWorkerは `/v1/requests` を知らないため、ゲーム側には「ホストの受付先が要望に対応していません」と表示されます。

照合ID非公開版の反映は[専用手順](../../../../player-request-privacy-20261211/START-HERE-ja.md)の `Deploy-Privacy.ps1` で、2026-12-11に本人が実行して完了しました。3モジュール・非公開namespace・既存設定維持、両受付READY、照合認証の確認済みです。以前の2モジュール版の反映手順とは別です。ゲームの送信形式は変わらず、非公開保存の動作にはDLLの更新は不要です（確認文の表示修正は次回ビルドから）。

ローカル試験は `node --test worker.test.mjs requests.test.mjs request-identities.test.mjs` で実行します。Discord通信はテスト内の代替処理を使用します。
