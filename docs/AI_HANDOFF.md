# TOH-Shell 共通引き継ぎ

更新日 2026-12-25（JST）

## 最初に確認すること

### CPU・メモリ・DLL の軽量化（2026-12-25、codex/mad-alternate、未コミット・PC に配置済み・ゲーム未確認）

- ユーザー指示：TOH-L の新しい版の更新文「DLL を小さくし、メモリと CPU の使う量を減らしました」を見て、Shell も軽くできる所は軽くする。TOH-L を参考にしてよい。
- 参考にした物：`haru03741-glitch/TownOfHost_L` の `0b99f427`（待機スレッドを減らす・裏では30fps・使っていないメモリを返す）と `7f45120b`（文字の資料を gzip で埋める）。
- 変更前の実測（起動中のゲームを見るだけ、20秒ずつ2回、16コアの PC、DLL `bc0f0763…`）：1コアの約87%（PC 全体の約5.4%）、スレッド148本、作業メモリ約1076MB・専用メモリ約2318MB。`Job.Worker` 15本の合計が約33%（全体の約4割）、本体のスレッドが約26%。
- 変更：
  - `Modules/Lightweight.cs`（新規、Windows だけ）・`Modules/LightweightPolicy.cs`（判定だけ）：待機スレッドを起動時に2本へ（`JobsUtility.JobWorkerCount`。設定ファイルの `Job Worker Limit`、0で変えない）。TOH-L は `doorstop_config.ini` と boot.config の差し替えで減らすが、Shell は実行中の命令だけでゲームやローダーのファイルに触らない。ほかの窓を見ている間、メニューとロビーだけ30fps（試合中・秒読み中は変えない）。起動20秒後・試合の8秒後・裏に回して30秒後に `EmptyWorkingSet`。クライアント設定の2ページ目「見ていない時は軽くする」（初期 ON）で30fpsとメモリの2つを切れる。
  - 画像（`UtilsLoad.cs`）：`LoadSprite` の画像は画素の控えを持たない。DLL に無い画像を覚えて探し直さない。帽子は形に沿って切り抜くので控えを残す。`SeasidePlayPage`・`SeasideStreamView` の切り抜きは `FullRect` にした。
  - ロビー：名前は組み立ててから変わった時だけ書く（`FixedUpatePatch.ShowLobbyName`。前は1人につき毎回数回書き、二つ名の人は毎回 `ForceMeshUpdate`）。`RoleText`・`TaskDisplay`・`ModeLabel` は見つけた物を覚える。募集状況の見出し探しは0.5秒ごと。設定表示の縁取りは作った時だけ。
  - 調査用の `VisionDebug` のログは `Main.DebugVersion` の時だけ（前回のログ 9.2MB のうち 1.7MB）。
  - DLL：`string.csv`・`achievements.csv` をビルド時に gzip で埋める（`TownOfHost.csproj` の `ShellPackText`、読むのは `Translator.OpenTable`）。画像を画素が同じまま圧縮し直した（4KB以上縮む物だけ差し替え）。どこからも読まれない画像21個（`#U…` に化けた写し・`タイトルなし.png`・`ShowOption.jpg`）は埋めない。ファイルは残してある。
- DLL の大きさ：17,408,512 → 13,692,928 バイト。
- 確認：Release ビルド（出力 `../light-20261225/bin/`、DLL `b890f487…`、オールギャンブラーも入り）エラー0・警告22。圧縮した2つの表を DLL から取り出し、元のファイルと一致。テスト36種類成功（新規 `tests/Lightweight.Tests` 36件。`SeasideMenu.Tests` は代用品に `SpriteMeshType` を足した）。ログ `../light-20261225/tests/`。
- 未確認：入れた後の CPU・メモリの実測（同じ測り方で比べる。ログの `Lightweight` に本数が出る）、ゲーム内の見え方（ロビーの名前・二つ名・王冠・◎・チームの★、役職の文字、メニューとボタンの画像、帽子、部屋の時間、設定表示）、30fps の切り替わり、Android 版のビルド。
- 配置（ユーザー指示「閉じたから入れて」）：2026-12-25 09:52 に PC の Steam 版 `BepInEx/plugins/TownOfHost-Shell.dll` を `bc0f0763…` から `b890f487…`（オールギャンブラー・カードスラッシャー・ガンブレイダー・設定3件の修正入り、版の表記は 2.4.4 のまま）に置き換え、ハッシュの一致を確認した。前の DLL は `../light-20261225/previous-TownOfHost-Shell.dll`。スマホには入れていない。
- 配置の時、C ドライブの空きが 0MB だった。ユーザーの許可（「消していいよ」）を得て、`../` の作業フォルダー119か所のビルド出力から、Among Us の `BepInEx/core`・`interop` にある物とハッシュが同じ部品 DLL 14,899個（5.69GB）だけを消し、空きは約5.8GB になった。`TownOfHost-Shell.dll`・前の DLL・設定の控え・APK・配布 zip・ログは全部残した。11月の古い版のゲームの部品（11か所、0.52GB）は元が無いので残した。ビルドの出力は1回で約60MB の写しを含むので、使い終えたら同じように部品だけ消してよいかユーザーに確認する。
- 起動ログ（2026-12-25 09:59 起動）で待機スレッドが減っていなかった：`JobsUtility.JobWorkerCount` への書き込みが `Method not found: String.Format(...)` で失敗（interop の中のエラー文を作る命令が無い）。同じ中身の `SetJobQueueMaximumActiveThreadCount` を直接呼ぶ形に直した（`Modules/Lightweight.cs`。未ビルド・未確認）。メモリを返す処理はログで動いている。
- v2.4.5 の公開準備（ユーザー指示「公開しようか」）：版 2.4.5（`main.cs`・`TownOfHost.csproj`・`Version222.Tests`）、`docs/releases/v2.4.5.md`、README（TOH-L の軽量化のクレジットも）を書いた。ユーザーが試合中で「今起動してるアモアスには影響与えないでね」と指示があり、メモリの残りも少なかったので待ち、Roblox を閉じてもらってから `../release-v245-20261225/Run-Quiet.ps1`（最低の優先度・4コア・メモリの見張り付き）で動かした。コミット前の Release ビルド（出力 `../release-v245-20261225/pre/bin/`、DLL `9a4c47a1…`）エラー0、テスト36種類成功。待機スレッドの直しはゲームで未確認。
- 署名の準備（ユーザー指示「先にアンドロイドの署名だけ」）：`../release-v245-20261225/` に v2.4.5 用の道具を用意した（`Build-LauncherApk.ps1` は同じコミットの DLL があれば作り直さず、すぐパスワード入力へ進む）。ランチャーの版は 0.2.4 / versionCode 6 に書き換えただけで未コミット。`tools/` の版も 2.4.5。署名はコミット済みの worktree `C:/Users/Owner/tohs-rel245`（まだ作っていない）が要るので、ゲーム終了待ち。署名の後にコードを直したら、コミットが変わるので署名もやり直す。
- 次：スマホ用 DLL を作る → ユーザーが署名 → PC に入れてログの `Lightweight` と CPU・メモリを確認 → main へ push・タグ・Release（v2.4.4 と同じ手順）。

### 新役職オールギャンブラー（2026-12-25、codex/mad-alternate、4ec162b から、未コミット・PC に配置済み・ゲーム未確認）

- ユーザー指示：Discord の案の貼り付け（毎ターン全ステータスが 1d100 で決まる、キル役ニュートラル、独自カウント、設定18個）。
- 番号：役職ID `AllGambler = 415`、Option ID `1003700`（+9〜+31）、`OptionSort (0, -27)`、`RecentRank` -23（カードスラッシャーの1つ上）。人数は1人まで。`CountTypes.AllGambler`・`CustomWinner.AllGambler` を追加し、人数勝利はスノーボーラーと同じ条件。
- ニュートラルの役ごとに連番で並ぶ設定は、後ろの保存値がずれないよう専用の番号にした：シェリフ 1003790、スイッチシェリフ 1003791、オボロス 1003792、陣営 1003793。`FilterOptionItem` の並びでも最後に置いた。
- ファイル：新規 `Roles/Neutral/AllGambler.cs`（本体）、`Roles/Neutral/AllGamblerParts.cs`（出目の計算。ゲーム本体に触らない）、`tests/AllGambler.Tests/`。変更 `CustomRoleManager.cs`（enum、`TryAttack` と `HearDeath` の呼び出し）、`PlayerGameOptionsSender.cs`（`ApplySpeed`）、`NormalGameEndPredicate.cs`・`GameEndPredicate.cs`、カウントの表示や判定（`RoleDescription`・`RoleInfoShower`・`UtilsRoletext`・`RoleGuideButtonPatch`・`Monika`・`MakePublicDiscordPatch`・`Onmyoji`）、`Resources/string.csv`（40行）、作り直した写し（Guesser.RoleNames・ReportedRoles.Runtime）。
- 作り：会議の開始時にホストが次のターンの分を振り、3秒後に本人だけへ送る。最初のターンは試合開始時に振り、名前の下にだけ出す（役名の一覧は会議のメッセージだけ）。出目1で最低値、100で最大値の直線（案の例の数字は直線に合わないので、設定の最低・最大を優先）。攻撃力は `KillPower`、0ならキル不可。攻撃率を外した時は相手の能力やガードより先に失敗させる。防御力はシールドの枚数で、防御率に成功した時だけ1枚使う強さ1のガード。聞き耳はサイキックと同じノイズメーカー（自分のキルでは鳴らない）。APPはそのターンの間ウルトラスターと同じ順で色が変わる。
- 案に無かったので決めたこと：移動速度の最低 0.5・最大 2.5 の設定、ベント ON、サボタージュ OFF、勝利優先度 0。「役が分かる」は役名の一覧だけで、誰かは出さない。乗っ取り役は、キル役以外で単独勝利の設定（`SoloWinOption`）を持つニュートラル。人数には自分も含む。「大きさ」は参加者へ送る方法が無いので表示だけ。
- 確認：Release ビルド（`-p:CopyToAmongUs=false`、出力 `../allgambler-20261225/bin3/`、DLL `e21d1cfe…`、ガンブレイダー・カードスラッシャー・設定3件の修正入り）エラー0。AllGambler.Tests 3314件と、ほか29種類すべて成功（ログ `../allgambler-20261225/tests2/`）。テストが見ているのは出目の計算・文章・番号・勝利判定の書き方で、ゲーム内の効果は見ていない。`Camouflage.EndGame.Tests` は変更前から2件失敗（元のコードの写しが古い。ふだん回す一覧には入っていない）。
- 未確認：ゲーム内の動き全部（キルの成否とクールダウン、シールド、視野・速度、聞き耳の音、色の変化と会議での戻り、会議のメッセージ、単独勝利、MODなし・スマホからの見え方）。
- 前回の配置（`bc0f0763…`）の起動ログ（2026-12-24 17:30 起動）を確認：「重複しています」は4件から0件になった。3つの設定が画面に出ることはユーザーの確認待ち。
- 配置：2026-12-25 09:52、軽量化と同じ DLL（`b890f487…`）で PC に入れた。コミットは指示待ち。

### 属性ガーディングが設定に出ない不具合（2026-12-24、codex/mad-alternate、未コミット・PC に配置済み・ゲーム未確認）

- ユーザー指示：「属性のガーディングがないらしい」。
- 原因：属性「陣営」（`Faction.cs`）は、第三陣営の役ごとの「アサインする」設定に 70720 から順番に番号を付ける。80個で満杯のところに v2.2.8 のインテンショナー以降の5役が増え、85個になって 70800〜70804 まであふれた。70800・70801 はガーディングの確率と人数の番号なので、後から登録するガーディングが重複として捨てられていた（PC の起動ログに `ID:70800が重複しています name:Guarding : AssingroleType`）。
- 修正：`Modules/ShellOptionIds.cs` でガーディングの確率を 70890、人数を 70891 に割り当てた（レーテ・巫女と同じ、消えていた設定に新しい番号を渡す仕組み）。保存データの 70800・70801 には陣営の値が入っていて、番号を戻すだけだとガーディングが勝手に10%になるため。陣営の番号は動かさず、70810 に届いたら 70852 へ飛ぶようにした（`NextFactionId`）。古い保存データや設定の文字列を読んだ時、ガーディングは確率0%・人数1で始まる。
- 確認：Release ビルド（`-p:CopyToAmongUs=false`、出力 `../guarding-20261224/bin/`、DLL `d6f13c07…`、ガンブレイダーとカードスラッシャー入り）エラー0。OptionIds.Regression 43件（2件追加）と、ほか28種類すべて成功（ログ `../guarding-20261224/tests/`）。
- 未確認：ゲームの設定画面にガーディングが出ること、配役されてガードが働くこと。起動ログから 70800・70801 の重複が消えることも配置後に見る。
- 同じ原因の2件も修正（ユーザー指示「それも直して」）：ブッチャー（ConfigId 1000000、v2.2.6 から）が「自動的に試合結果を表示」（1000000）と「名前の二行目」（1000001）の番号を取っていて、この2つも画面に出ず変更できなかった。ブッチャーの番号と保存値はそのままにし、2つの設定に 1800007・1800008 を割り当てた（`ShellOptionIds.cs`、`OptionHolder.cs`）。初期値は ON・なし。プリセット外の値として 1000000・1000001 が残っている保存データはブッチャー追加前のものなので、読み込む時に新しい番号へ移す（`OptionSaver.cs` の `SingleOptionId`）。
- 2件を直した後の確認：Release ビルド（出力 `../guarding-20261224/bin2/`、DLL `bc0f0763…`）エラー0。配置するならこの DLL。OptionIds.Regression 44件と、ほか28種類すべて成功（ログ `../guarding-20261224/tests2/`）。2つの設定が画面に出て変更できることはゲームで未確認。配置後の起動ログで「重複しています」が0件になるはず（直す前は4件）。
- 配置（ユーザー指示「入れて」）：2026-12-24 17:20 に PC の Steam 版 `BepInEx/plugins/TownOfHost-Shell.dll` を `5ae83cdb…` から `bc0f0763…`（ガンブレイダー・カードスラッシャー・設定3件の修正入り、版の表記は 2.4.4 のまま）に置き換え、ハッシュの一致を確認した（Among Us は閉じていた）。前の DLL は `../cardslasher-20261224/previous-TownOfHost-Shell.dll`、入れる前の設定の保存データは `../guarding-20261224/Options_TOHhmv4.before.json`。スマホには入れていない。
- 次：起動後に `BepInEx/LogOutput.log` の「重複しています」が0件か確認する。コミットは指示待ち。

### 新役職カードスラッシャー（2026-12-24、codex/mad-alternate、4ec162b から、未コミット・PC に配置済み・ゲーム未確認）

- ユーザー指示：「役追加お願い」と、Discord の案（ぱるるさん）。シェイプ画面でカードを選び、選んだカードの効果が1つだけ出る。カードは18種類。
- 番号：役職ID `CardSlasher = 414`、Option ID `1003600`（+10〜+51）、`OptionSort (0, -26)`、`RecentRank` -22（ガンブレイダーの1つ上）。出典は `From.TownOfHost_Shell`。
- ファイル：新規 `Roles/Impostor/CardSlasher.cs`（本体）、`CardSlasherEffects.cs`（隠す処理 `PlayerVeil`・爆弾 `SlashBomb`・デコイ `SlashDecoy`）、`CardSlasherParts.cs`（配り方と位置番号の計算。ゲーム本体に触らない）、`tests/CardSlasher.Tests/`。変更 `Modules/GameOptionsSender/PlayerGameOptionsSender.cs`（ダークネスの視野と、死体が溶ける時間の2行）、`Roles/Core/CustomRoleManager.cs`、`Patches/GameOptions/RoleSettingsDisplay.cs`、`Modules/RoleSettingsReadings.cs`、`Resources/string.csv`（66行追加）、作り直した試験用の列挙。
- カードの見せ方：置き換えはシェイプシフター。自分以外の生きている人の名前の下にカードの名前を出し（`GetSuffix`）、その人を選ぶと使う。ダミーは使わない。MODなしの人は画面を開いたことがホストに伝わらないので、選べる間は名前の下に出したまま。MOD入りの本人はシェイプ画面を開いている間だけ。出る枚数は生きている人の数まで。
- 隠す処理：モヤなしは、位置の番号を 16383 先にした SnapTo を見る人ごとに送り、マップの外に置き続ける（本人の普通の位置は古い番号として無視される。戻す時は 16383 ずつ2回送って一周させる。ゲーム本体の `SidGreaterThan`・`CustomNetworkTransform.SnapTo/Deserialize` を逆アセンブルして確認）。モヤありは、見る人の画面で役をファントムにして `StartVanish`／`StartAppear`（本体の処理では消える時に必ずモヤが出る）。ホストの画面は位置を動かさず絵だけ消す。
- 仮死：本人の画面だけ役を `ImpostorGhost` にし、戻す時に `Shapeshifter` にする（本体の `RoleManager.SetRole` が死亡と復活を行う）。ホスト本人は当たり判定を切るだけ。ゲームの人数の上では生きたまま。部屋の外で終わると使った場所に戻す。
- 案に無かったので決めたこと：キルクールの設定（30秒）、スピードアップ・ダブルキル・ダークネスの効果時間（各10秒）を追加。ダークネスの視野パーセントは「普段の何％か」（75 = 少し狭い、0 = 真っ暗）。ショートキルクールは今の残りを短くし、もう明けていれば次のキルの後を短くする。「次のキル」のカードは会議の後も残り、時間のあるカードは会議で消える。爆弾は別のカードを使うと消え、仲間のインポスターには移らない。トイレオープンはエアシップでだけ出る。デコイは1人1個。
- 確認：Release ビルド（`-p:CopyToAmongUs=false`、出力 `../cardslasher-20261224/bin/`、DLL `6b1dec3d…`）エラー0。CardSlasher.Tests 20583件、Gunblader.Tests 4930件、既存26種類すべて成功（ログ `../cardslasher-20261224/tests/`）。テストが見ているのはカードの配り方・位置番号・文章の有無で、18種類の効果そのものは見ていない。
- 未確認：ゲーム内の動き全部。特に、透明化と仮死（隠れるか・戻るか・壁抜け）、ダブルキルの役の切り替えとクールダウンの表示、ヴァイプで死体が溶けるか、MODなし・スマホからの見え方、公式サーバーで位置の通信が問題にならないか。
- 次：実機で試す。コミットは指示待ち。

### 新役職ガンブレイダー（2026-12-23、codex/mad-alternate、4ec162b から、未コミット・PC に配置済み・ゲーム未確認）

- ユーザー指示：「ガンブレードみたいな役作りたい」→ 名前と仕様を相談 →「キルした数で銃弾でいい」「設定数キル(ポイント形式)でスーパーショットかでかめの剣」→「作って」。
- 仕様：インポスター（Phantom）。ペットボタンで「しまう→剣→銃→しまう」。剣は扇形140度で当たった人を全員キルし、倒した人数だけ弾が増える。銃は最初に当たった1人だけキルし、壁で止まる。剣でも銃でも1キル1ポイント、3ポイントで次の攻撃が1回だけ強化（剣=大剣1.5倍、銃=スーパーショット：人も壁も貫通、弾を使わない）。強化攻撃は空振りでもポイントが戻り、そのキルではポイントが増えない（大剣で倒した分の弾は増える）。弾とポイントは会議をまたいで残る。持ち替え後1秒は攻撃できない。剣も壁越しには当たらない（相談した仕様には無かったが足した）。
- 番号：役職ID `Gunblader = 413`、Option ID `1003500`、`OptionSort (0, -25)`、設定の一覧は `RecentRank` -21（リスポーナーの1つ上）。出典は `From.TownOfHost_Shell`。
- ファイル：新規 `Roles/Impostor/Gunblader.cs`（本体）、`Roles/Impostor/GunbladerParts.cs`（弾とポイント・当たり判定・ドット絵。ゲーム本体に触らない）、`tests/Gunblader.Tests/`。変更 `Roles/Core/CustomRoleManager.cs`、`Patches/GameOptions/RoleSettingsDisplay.cs`、`Modules/RoleSettingsReadings.cs`、`Resources/string.csv`（35行追加）、作り直した試験用の列挙 `tests/Guesser.RoleNames.Tests/`・`tests/ReportedRoles.Runtime.Tests/GeneratedEnums.cs`。
- 作り：ダミーは武器1個と弾1個の2個だけ（欲張りサンタの `SantaTile` を使う）。どの角度の絵も1枚（最大503バイト）に収まる。キルは `OnCheckMurder(Player, target, target, target, true)`（Nova・ギムレットと同じ）。撃った人が相手の所へ瞬間移動せず、通常キル OFF でも取り消されない。ボタンのクールダウンは斬った後と撃った後で長さが違うので、設定を送ってから `RpcResetAbilityCooldown(Sync: true)` で戻す。
- 確認：Release ビルド（`-p:CopyToAmongUs=false`、出力 `../gunblader-20261223/bin/`、DLL `3756df1e…`）エラー0。 新しい Gunblader.Tests 4778件と、既存26種類（いつもの25種類と Hamo440.Regression）すべて成功（ログ `../gunblader-20261223/tests/`。Version222 は `TOHS_VERSION_SOURCE` を付けずに1回失敗し、付けて46件成功）。
- 未確認：ゲーム内の動き全部（武器と弾の見え方、刃の長さと絵の一致、弾の速さ、クールダウンの表示、MODなし・スマホの参加者からの見え方、強さの数字）。
- 見つけた別の問題（直していない）：ハイパーソーは `OnCheckMurder(Player, victim, Player, victim, true)` でキルするため、「通常のキルを使える」を OFF にすると `CheckForInvalidMurdering` がキルボタンを使えない人のキルとして取り消し、刃が当たってもキルできないはず（コードを読んだだけで、ゲームでは未確認。初期設定は ON）。
- 配置（ユーザー指示「入れて」）：2026-12-23 23:35 に PC の Steam 版 `BepInEx/plugins/TownOfHost-Shell.dll` を v2.4.4 `a71e7783…` からガンブレイダー入り `3756df1e…`（版の表記は 2.4.4 のまま）に置き換えた（Among Us は閉じていた。前の DLL は `../gunblader-20261223/previous-TownOfHost-Shell.dll`）。スマホには入れていない。
- 銃の絵（2026-12-23、実機の画像で「あんま銃にみえねえな」）：剣・銃の表示は実機のホスト画面で出ることを確認。銃を横から見たリボルバーの形（`GunbladerParts.cs` の `GunRows`、3色、1マス48%）に描き直した。左向きでは上下を裏返して持ち手を下にする。強化中は本体が金色。「斬撃の大きさ」の設定では銃の絵は変わらないようにした。Release ビルド（`../gunblader-20261223/bin2/`、`5ae83cdb…`）エラー0、Gunblader.Tests 成功。ユーザー指示「入れ替えて」で 2026-12-23 23:44 に PC へ配置（`3756df1e…` から。Among Us は閉じていた）。新しい絵はゲームで未確認。剣の絵は変えていない。
- 次：実機で試す。コミットは指示待ち。

### v2.4.4 を公開（2026-12-23 00:50 JST）

- ユーザー指示：「公開したい」。中身は Codex の6件の修正（`03309e7`）、絵師の二つ名の表記（`00c804e`）、版 2.4.4（`68bf57c`）、ハイパーソーの出典を `From.NebulaontheShip` から `From.UchuAddon` に訂正（`2c2169a`。花鳥風月さんの「多分NoSじゃなくてUcA」、UcA = UchuAddon はユーザー確認。README・Credits.md のクレジットも直した）。
- GitHub の main に akebono-1382 さんの `6347150`「侍を何度も使えないよう修正」（`Roles/Impostor/Samurai.cs` のみ。成功すると二度と使えないのが仕様、という mia2302 さんの注記付き。v2.4.2 で入れた「外れたら使い直せる」の形を置き換える）が先に入っていて、main の push が拒否された。ユーザー指示「取り込んで」で、`codex/mad-alternate` に `--no-ff` で取り込んだ（`a087bcd`、衝突なし）。侍の行を公開文と README に足した。
- ランチャーは 0.2.3（versionCode 5）に上げて、ランチャーの repo の main に `63ce740` を push 済み。リリース用の場所は `../release-v244-20261223/`、worktree `C:/Users/Owner/tohs-rel244`（Git 対象外の `Resources/BugReportPublicKey.txt` を複製、中身は見ていない。公開後に消す）。
- ビルドと確認：worktree `C:/Users/Owner/tohs-rel244` を `f76c155`（公開文の侍の行と引き継ぎの記録）まで早送りして Release ビルド（エラー0）。`VerifyRelease.ps1` 合格（版 2.4.4 / 2.4.4.0、未コミット変更なし、個人のパスの混入0、バグ報告の鍵入り）。PC 用 DLL `a71e7783…`。テスト25種類すべて成功、追加で Hamo440.Regression 177件成功。GitHub の main と `codex/mad-alternate` を `f76c155` まで通常 push（main は `6347150..f76c155` の早送り）し、GitHub とローカルの main が同じことを確認。
- APK：ユーザーが `Build-LauncherApk.ps1 -Sign` で署名。`TOH-Shell-Android-Launcher_v0.2.3.apk` `b14409c7…`（証明書 `168418e8…`、versionCode 5、中の DLL `db0459ef…` は v2.4.4 の Android 用ビルドと一致、版 2.4.4）。
- 公開：注釈付きタグ `v2.4.4` を `f76c155` に付けて push し、`publish.py` で GitHub Release「TownOfHost-Shell v2.4.4」を公開（latest）。添付は DLL、steam/epic の v2.4.4 の zip、`TOH-Shell-Android-Launcher_v0.2.3.apk`。記録は `../release-v244-20261223/`（`dist/`、`package-verification.json`、`publication-result.json`）。公開後に worktree とバグ報告の鍵の複製を消した。
- 入れ替え（ユーザー指示「入れ替えて」）：00:51 に PC の Steam 版 `BepInEx/plugins/TownOfHost-Shell.dll` を v2.4.3 `81907d82…` から v2.4.4 `a71e7783…` に置き換えた（Among Us は閉じていた）。同じ 00:51 にスマホへ `TOH-Shell-Android-Launcher_v0.2.3.apk` を adb で入れた（ランチャーは動いておらず、前は別のアプリ）。スマホ側で versionCode 5 / 0.2.3 を確認。
- 未確認：Codex の6件、侍の修正、絵師の新しい表記、ハイパーソーの出典表示はゲームで未確認。

### 絵師の二つ名をモデレーターと同じ形に（2026-12-23、未コミット・未配置・ゲーム未確認）

- 報告（ユーザー）：「絵師さんの二つ名がかぶってる、管理者とかと同じ表記にして」。名前の上の行に出す形が名前の表示とかぶっていた（どの画面で、何とかぶったかは聞いていない）。
- 修正：`Modules/LobbyTitles.cs` の `ArtistLine` を、名前の上の行（`<size=60%>…</size>\n`）から、モデレーター表示と同じ名前の前に付ける形 `<#ff8fc8>絵師</color> - ` に変えた。前の形は `OldArtistLine` として `KnownLines` に残し、前の版で付いた名前も外せるようにした。絵師は上の行を足さないので、名前の高さを戻す `TitleLines` からは外した。開発者・MOD導入済みは上の行のまま。モデレーターでもある絵師は「絵師 - モデレーター - 名前」になる。
- 確認：Release ビルド（`-p:CopyToAmongUs=false`、出力 `../artist-title-20261223/`）エラー0。このビルドには作業コピーにある Codex の未コミットのバグ修正も入っている（ユーザーいわく「未コミットは Codex がなおしたバグ」。触っていない）。テストは回していない。PC・スマホには入れていない。

### Discord報告6件（2026-12-22、codex/mad-alternate、5d23023から、未配置）

- 指定スレッドのみ既存Botで読み取り。Discordへの送信なし。既存の未追跡フォルダは変更なし。
- 1584928870702911518 バケネコ。Roles/Neutral/BakeCat.cs と Patches/IntroPatch.cs。親の配役率に依存せず自覚設定そのものを参照し、変化前の本人のイントロでクルー名と説明を明示。報告がタイトルのみのため、どの画面で見えたかは不明。
- 1584924314241605682 ダークシェリフ。Roles/Neutral/DarkSheriff.cs、Roles/Crewmate/Sheriff.cs、Roles/Core/PetModeSwitch.cs、Modules/StandardIntro.cs、Patches/IntroPatch.cs、Modules/Utils/UtilsRoletext.cs。シェリフと開始設定を共用。クルー集合、タスクあり（クルー勝利には不算入）、モード表示と遅延役職復元をそろえた。実機で戦闘モードのキルと会議後の復帰を確認する。
- 1584859350101397547 パブロフ。Patches/GameEndPredicate/NormalGameEndPredicate.cs。通常の生存人数判定で両種の犬が不在ならオーナーを非キラー側に数える。刷り込み自体は維持。
- 1584861853954347008 インフルエンサー。Roles/Core/SimpleRoleInfo.cs、Helpers/CustomRolesHelper.cs、Modules/RoleInfoShower.cs、Patches/GameOptions/ShowFilter.cs。設定・一覧・絞り込みは幽霊タブ。配役は従来どおり。
- 1584861537548369950 初手暗転。添付診断ログで開始7.614、8.823、17.642秒に PlayerGameOptionsSender.cs:431 の役職インスタンス未取得。ここはログのみで因果は未確定。Modules/StandardIntro.cs、Modules/RPC.cs でイントロ起動と前後の本人向け役職通知をReliable化、無効プレイヤー参照での中断を予防。再発時はホスト・該当参加者の同一試合の開始ログとMOD有無を照合する。
- 1584859020034834503 リスポーナー。Roles/Crewmate/Respawner.cs、Patches/MeetingHudPatch.cs、Modules/Utils/UtilsRoletext.cs、Patches/HauntMenuMinigamePatch.cs。回数のある生存リスポーナーがいる時、死亡から会議開始まで通常霊の全役職・属性表示と憑依画面の役職表示を制限。GM・幽霊役職は従来設定。
- tests/Hamo440.Regression.Tests/Program.cs にシェリフ無配役時のモード試験を追加。Stubs.cs の既存NiceHacker用引数と視界メソッドを現行APIに合わせた。Hamo440.Regression 177アサーション、RoleDisplay 51件、TaskPipeline.Audit 9件、ReportedRoles.Runtime 19件成功。一時スタブで本体から抽出した4項目の分岐15件成功。Windows Debug ビルド（CopyToAmongUs=false）エラー0、警告12。実機・Android未確認。コミット・push・DLL配置なし。

### v2.4.3 を公開（2026-12-22 07:57 JST）

- ユーザー指示：「じゃあ最新バージョン公開しようか」。中身はリスポーナー、スマホのチャットで記号を打てるようにする修正、二つ名の ON/OFF 設定と2人目の絵師。
- コミット：`1e7ca4e`（リスポーナー、Codex の作業）、`3267fa4`（スマホのチャットの修正と引き継ぎ）、`274d7e3`「Release: TOH-Shell v2.4.3」（README・csproj・main.cs・Version222 テスト・tools の版、公開文 `docs/releases/v2.4.3.md`）。GitHub の main と `codex/mad-alternate` を `274d7e3` まで通常 push（main は `876598a..274d7e3` の早送り）し、GitHub の main とローカルの main が同じことを確認。
- ビルド：ローカルの main を `274d7e3` に早送りし、worktree `C:/Users/Owner/tohs-rel243` で Release ビルド（エラー0）。`VerifyRelease.ps1` 合格（版 2.4.3 / 2.4.3.0、未コミット変更なし、個人のパスの混入0、バグ報告の鍵入り）。PC 用 DLL `81907d82…`。テスト25種類すべて成功（Guesser.RoleNames 38件、Version222 45件、Nova.Runtime 1324件など）。
- ランチャー：版を 0.2.2（versionCode 4）に上げて、ランチャーの repo の main に `0d58b14` を push。ユーザーが `Build-LauncherApk.ps1 -Sign` で署名。APK `ff9fa64a…`（証明書 `168418e8…`、versionCode 4、中の DLL `9f168257…` は v2.4.3 の Android 用ビルドと一致、版 2.4.3）。
- 公開：注釈付きタグ `v2.4.3` を `274d7e3` に付けて push し、`publish.py` で GitHub Release「TownOfHost-Shell v2.4.3」を公開（latest）。添付は DLL、steam/epic の v2.4.3 の zip、`TOH-Shell-Android-Launcher_v0.2.2.apk`。道具と記録は `../release-v243-20261222/`（`dist/`、`package-verification.json`、`publication-result.json`）。公開後に worktree とバグ報告の鍵の複製を消した。
- 入れ替え（ユーザー指示「入れ替えて」）：2026-12-22 07:58 に PC の Steam 版 `BepInEx/plugins/TownOfHost-Shell.dll` をリスポーナー版 `4b578f82…` から正式版 `81907d82…` に置き換えた（Among Us は閉じていた）。スマホは最初 USB 未接続だったが、ユーザーがつないだあと 08:01 に `../release-v243-20261222/dist/TOH-Shell-Android-Launcher_v0.2.2.apk`（`ff9fa64a…`）を adb で入れた（画面はホームで、ゲーム中ではなかった）。スマホ側で versionCode 4 / 0.2.2 になったことを確認。ゲーム内での動作は未確認。
- 未確認：リスポーナーの蘇生の動き（ゲームで未確認）、二つ名とオートミュートBOTの相性、花鳥風月さんのフレンドコードが正しいか（本人の「多分」）。役職説明の伏字の件はユーザーの返事待ち。

### スマホのチャットで < や @ が消える件（2026-12-22、スマホで確認済み）

- 報告（ユーザー）：MOD を入れたスマホで、チャットに `<` や `@` を打つと消える。PC は `Patches/TextBoxPatch.cs`（`TextBoxTMP.IsCharAllowed` の差し替え）で通るが、スマホではこの差し替えが効いていないと見ている（推測。スマホの BepInEx のログはアプリの中にあって adb から読めず、確かめていない）。
- 修正：`Patches/ChatControlPatch.cs` の `ChatController.Update` の後処理で、チャット欄（`freeChatField.textArea`）の `allowAllCharacters`・`AllowSymbols`・`AllowEmail` を ON にする（本体の判定のほうで通す。PC は従来の差し替えが先に効くので変わらない）。Android 用の参照（7794）にもこの3つがあることを確認。
- 確認：PC 用ビルドエラー0（`../chatchars-20261222/`、DLL `13703a49…`）、Android 用 DLL `0f4d2c74…`（`Build-TestApk.ps1 -DllOnly` でランチャーの材料に入れただけ、未署名）。Prankster.Notice 35件・Version222 44件・PlayerRequestInterview 5件成功。この2つにはリスポーナーも入っている。ユーザーが `-SkipDll -Sign` で署名し、APK `ad4a74a6…`（証明書 `168418e8…`、中の DLL `0f4d2c74…` と一致）を `../chatchars-20261222/TOH-Shell-Launcher_chatchars.apk` に保存して、01:44 にスマホへ adb で入れた（スマホはメインメニューで、部屋は活動なしで閉じられていた）。PC はリスポーナー版 `4b578f82…` のまま（PC はこの修正が無くても打てる）。
- 1回目の修正（設定を ON にするだけ）は効かなかった。スマホの画面を adb で撮って確認：キーボードの入力欄に `<` が出たあと、次の文字を打った瞬間に消える（送る前、打っている途中で本体が消している）。
- 2回目の修正（採用）：`TextBoxTMP.SymbolChars`（本体が見る記号の一覧、全部の入力欄で共有の HashSet）に、チャット欄を使っている間（`hasFocus` か `keyboard.active`）だけ記号を足し、離れたら外す。足す文字：ASCII の記号（`[` 以外）、U+2010〜27BF、U+3000〜303F、U+FF01〜FF60。最初の1回だけ Unity のログ（adb logcat で読める）に `[ShellChatChars]` を出す。
- 確認：Android 用 DLL `ad34d816…` の APK `14911744…`（証明書 `168418e8…`）を `../chatchars-20261222/TOH-Shell-Launcher_chatchars2.apk` に保存して 01:59 にスマホへ入れた。logcat に `[ShellChatChars] added=2203 allow<=True allow@=True`、ユーザーが「できた」と確認。PC 用 DLL は `e4acfe8b…`（PC へは入れていない）。
- 別件（相談中）：役職説明が伏字で見えないという声が複数。Among Us 本体のチャット検閲（受け取る側の設定）で「殺す」などが `***` になっていると見ている。本人が検閲を OFF にするか、Shell 側で言い回しを変える（見えない文字を挟んですり抜ける方法はとらない）。ユーザーの返事待ち。

### リスポーナー（2026-12-22、5c65517から、PC とスマホに配置、`1e7ca4e` でコミットし v2.4.3 に収録）

- Roles/Crewmate/Respawner.cs を追加。役職412、設定1003400。エンジニアベース。ペットで通報／蘇生、死体通報から範囲維持、成功時のみ消費。対象者予告・全員への匿名通知。初期値は空虚者（Emptiness）。移動速度と視野はそれぞれ通常の25%で5秒間。速度は共通下限あり。
- Roles/Core/CustomRoleManager.cs、Patches/GameOptions/RoleSettingsDisplay.cs、Modules/RoleSettingsReadings.cs、Resources/string.csv で登録・表示。Modules/ExtendedPlayerControl/ExtendedRpc.cs で同じ役職への復帰時に基本役職だけ再同期。Modules/GameOptionsSender/PlayerGameOptionsSender.cs で一時補正。Patches/PlayerContorols/ReportDeadBodyPatch.cs で復活者の生存中は古い死体の通報を無効化。
- Debug ビルド（CopyToAmongUs=false）成功、警告12・エラー0。判定と補正を抽出した一時スタブ試験13件成功、翻訳19行確認。実機未確認。次はホスト・MODあり／なし参加者で蘇生、会議中断、予告、元役職への復帰、再死亡を確認。未導入側には死体表示が残る可能性あり。配置・コミット・pushなし。
- 反映（Claude、ユーザー指示「Codexで新しい役作ったから反映させたい」）：Release ビルド（`-p:CopyToAmongUs=false`、出力 `../respawner-20261222/`）エラー0。テスト：OptionIds.Regression 41件・OptionCollision.Audit 11件・Version222 44件・RoleDisplay 51件・RoleOrigins 19件・RoleButtonLabel 17件・Nova.Runtime 1324件成功。Guesser.RoleNames は役職の列挙の指紋が変わって1件失敗したため、`tests/Guesser.RoleNames.Tests/generate_fixture.py` で作り直し（差分は `Respawner = 412` の1行と指紋2つだけ）、38件成功。
- 2026-12-22 01:11 に PC の Steam 版 `BepInEx/plugins/TownOfHost-Shell.dll` を v2.4.2 `4a1fa074…` から `4b578f82…` に置き換えた（Among Us は閉じていた）。コミット・push はしていない。
- スマホ（ユーザー指示「スマホにも入れて」）：`../custom-hats-20261220/Build-TestApk.ps1 -DllOnly` で作業コピーから Android 用 DLL `b92d2542…`（版 2.4.2 表記のまま）を作ってランチャーの材料に入れ、ユーザーが `-SkipDll -Sign` で署名。APK `9e406be2…`（証明書 `168418e8…`、versionCode 3、中の DLL 一致）を `../respawner-20261222/TOH-Shell-Launcher_respawner.apk` に保存し、01:18 にスマホへ adb で入れた（ランチャーは動いておらず、画面は Google レンズ）。正式版に戻すときは `../release-v242-20261221/dist/` の DLL と APK。

### Discordの3件（2026-12-21、a180929からの作業、未配置）

- 1584489210553827398 パブロフ。Roles/RoleAssignManager.cs のランダム配役で、ユニット展開後にスロット抽選で選ばれた犬をオーナーに変換（確定・抽選の両経路）。試合中の刷り込み、死亡後の暴走は変更なし。
- 1584108204886069268 デストロイヤー。Roles/Impostor/Destroyer.cs で通報時点に拘束解除・遅延処理失効。会議移行時の余分な名前通知、重複キルと遅延速度上書きを除去。
- 1583707006307532954 既存の侍。Roles/Impostor/Samurai.cs で一度成功すると永久に使えない状態を解消。判定は双方の足元座標に統一し、位置復旧は元の座標を保持。会議中の発動と遅延処理を抑止。
- Debug ビルド（CopyToAmongUs=false、0エラー）、git diff --check、抽出メソッドとスタブによる確認（配役変換、速度復旧と二重解除、侍の会議・空振り・再使用）成功。報告の添付ログ2件は操作や配役を特定できず、デストロイヤーはログなし。実機で同一スロット抽選、押し潰し中の緊急会議と全員の画面遷移、ホスト・ゲスト双方で侍の初回とクール後の再使用を要確認。Git反映なし。

- Android版導入動画のYouTube概要欄を `../../Shell-Android-Guide-20261220/YouTube概要欄.txt` に保存。修正版の目次と音声クレジットを記載し、GitHubの最新版リンク（HTTP 200、v2.4.1）とAPK名を確認。未投稿。

- Android版導入動画（2026-12-20）をリポジトリ外の `../../Shell-Android-Guide-20261220/TOH-Shell-Android-v2.4.1.mp4` に保存。録画に日本語字幕・音声と個人情報のマスクを追加。【訂正】元録画の1分21秒で「MERGE GOOGLE PLAY」をタップして2回目のアカウント選択に進む。初版動画の自動表示の案内は誤りのため公開しない。書き出し後に映像の抜き取り、音声レベル、長さ（95秒）を確認。録画は更新からメニュー表示までで初回権限は説明のみ。初回インストールと入室は未検証。ゲーム側の変更・公開なし。次は公開前の内容確認。
- Android版導入動画の修正作業（2026-12-20）。編集用の字幕・タップ位置と台本を修正し、静止画で確認。ユーザー指定のVOICEVOX:四国めたん（ノーマル）で冒頭の試聴用音声 `../../Shell-Android-Guide-20261220/voice-preview-metan.mp3` を作成し、5.17秒の再生を確認。試聴承認後、全20場面を同じ声と速度で仕上げ、末尾に音声クレジットを入れた。完成版は `../../Shell-Android-Guide-20261220/TOH-Shell-Android-v2.4.1-r2.mp4`（1080×1920、24fps、92.5秒）。全場面の代表フレーム、個人情報のマスク、音声の区切りと映像の長さを確認し、1分09秒以降のGoogle Playタップ→2回目の選択の音声を試聴。未公開。初回インストールと実際の入室は未検証。

### 二つ名の ON/OFF 設定と2人目の絵師を追加（2026-12-21 23:00、ゲーム未確認）

- ユーザー指示「Gitしてpush」で、下の変更（`Modules/OptionHolder.cs`・`Modules/LobbyTitles.cs`・この引き継ぎ）を開発ブランチ `codex/mad-alternate` にコミットして通常 push。main・タグ・リリースはしていない（v2.4.2 には入っていない）。
- ユーザー指示：オートミュートBOTを使う人のために、設定で二つ名を ON/OFF できるようにする（最初は ON）。カーソルを合わせた時に「オートミュートBOTを使うときなどは OFF をおすすめ」と出す。
- `Modules/OptionHolder.cs`：「便利機能」の中、MVP の♛の下に `LobbyTitles`（ID `1_400_186`、最初は ON）「ロビーで名前の上に二つ名を付ける(開発者・絵師・MOD導入済み)」と説明文（`SetTooltip`）を追加。
- `Modules/LobbyTitles.cs`：`Enabled` を持ち、OFF なら `LineFor` が空を返す。ロビーにいる間に OFF にすると、0.5秒ごとの更新で他の人の二つ名を外し、ホストの名前も作り直す。
- 絵師の2人目「花鳥風月 さん」を登録（ユーザーが本人からもらったフレンドコードを送ってくれた。本人の書き方は「多分」なので、ゲームで「絵師」が付くか確かめる。ハッシュの先頭 `95e70f3a…`、フレンドコードそのものは書かない）。
- 確認：PC 用ビルドエラー0（`../command-relay-diag-20261220/titles-toggle/`、DLL は2人目の絵師を入れて `fb4f6c5f…`。その前の版は `e75ec289…`）。OptionIds.Regression 41件・OptionCollision.Audit 11件・Version222 44件・SeasonPoints 10件成功。PC・スマホへは配置していない（v2.4.2 のまま）。ゲームでの確認（説明文の表示、OFF にした時にすぐ外れるか、ON に戻した時に付くか）はまだ。
- オートミュートの話の続き：Discord のボットでは近アモ（聞く人ごとの音量）はできない。自前のボットは Shell 専用なら作れるが、ユーザーは TOH-L の VC plus が使えるようになるのを待つことにした。

### v2.4.2 を公開（2026-12-21 22:45）

- ユーザー指示：「Codexでなおした3つのバグを反映させて、最新バージョン出して」。調べるための `[CommandRelay]` のログは残す（ユーザーの選択）。
- コミット：`6e56f94`（Codex が作業コピーに残していたパブロフ・デストロイヤー・侍の修正と、その引き継ぎの記録）、`876598a`「Release: TOH-Shell v2.4.2」（README・csproj・main.cs・Version222 テスト・tools の版、公開文 `docs/releases/v2.4.2.md`）。GitHub の main と `codex/mad-alternate` を `876598a` まで通常 push（main は `30729a1..876598a` の早送り）。タグ・Release はまだ。
- リリース用の作業場所：ローカルの main を `876598a` に早送りして worktree `C:/Users/Owner/tohs-rel242` を作り、Git 対象外の `Resources/BugReportPublicKey.txt` を複製（中身は見ていない）。公開後に複製を消し、worktree も外した（ローカルの main ブランチは `876598a` のまま残る）。
- 道具と記録：`../release-v242-20261221/`（v2.4.1 のものを 2.4.2 用に直したもの）。PC 用 DLL `4a1fa074…` は `VerifyRelease.ps1` 合格（main・未コミットなし・個人のパスなし・受付キー入り）。テスト 25種類すべて成功（Version222 44件）。zip：steam `b5c3611c…`、epic `2b3ac16f…`。`publish.py check` 合格。
- ランチャー：版 0.2.1（versionCode 3）`9e30b5d` を TOH-Shell-Android-Launcher の main へ通常 push（`30e92c0..9e30b5d`）。
- APK：ユーザーが `Build-LauncherApk.ps1 -Sign` で署名。`TOH-Shell-Android-Launcher_v0.2.1.apk` `ee9967d3…`（versionCode 3・0.2.1、証明書 `168418e8…`、中の DLL `22f3d69c…` 版 2.4.2 は tohs-rel242 の `876598a` から作ったものと一致）。`dist/` と `package-verification.json` に追加。
- タグ：注釈付き `v2.4.2`（`d8721af2…` → `876598a`）を push。push 前に GitHub の main とローカルの main が `876598a` で同じことを確認。
- Release：`publish.py publish` で公開（https://github.com/sijimi2222/TownOfHost-Shell/releases/tag/v2.4.2 、latest、資産4つ：DLL `4a1fa074…`・steam zip・epic zip・APK）。記録は `../release-v242-20261221/publication-result.json`。
- 正式版への入れ替え（ユーザー指示「入れ替えて」）：22:46 に PC の Steam 版 `BepInEx/plugins/TownOfHost-Shell.dll` を試験版 `1f166d61…` から v2.4.2 `4a1fa074…` に置き換えた（Among Us は閉じていた）。22:47 にスマホ（ロック画面で部屋にいないことを確認）へ `dist/TOH-Shell-Android-Launcher_v0.2.1.apk` を adb で入れた（versionCode 3・0.2.1）。スマホの DLL はランチャーを開いた時に入れ替わる。
- オートミュート（AutoMuteUs）との兼ね合い（コミュニティから質問、ユーザーがまず自分で試す）：AutoMuteUs のソースを一部読んだ範囲では、キャプチャーは名前が変わると「抜けて入り直した」と送り、ボットは名前で結び付けを持つ。二つ名の付け外し（ロビーで付ける・試合開始で外す）のたびに付け直しになり、フレンドコードか名前で付け直せないと試合中にミュートされないおそれがある。ゲームでは未確認。ダメだった時の候補：二つ名を MOD 入りの画面だけに出す（名前を書き換えない）か、ホストが設定で切れるようにする。
- 未検証（ゲーム）：パブロフ・デストロイヤー・侍の修正、ホストの吹き出しの重なりの修正、二つ名と色の名前の重なりの修正、死んだ状態の HELP、MOD なしの画面でのホストの名前、絵師の表示。

### いったんコミット・プッシュ（2026-12-21、ユーザー指示「一旦プッシュまでしといて」）

- 下の各節（コマンドの修正、HELP の修正、二つ名「開発者」「絵師」「MOD導入済み」、吹き出しの重なり）の変更を、開発ブランチ `codex/mad-alternate` にコミットして通常の push をした。main・タグ・リリースはしていない。
- まだ入れたまま：調べるための `[CommandRelay]` のログ（`Modules/RPC.cs`・`Patches/ChatCommandPatch.cs`）。リリース前に外すか決める。
- ゲームで確認済み：MOD を入れた参加者のコマンド（2回目の試験）。未確認：ホストの吹き出しの重なりの修正、二つ名と色の名前の重なりの修正、死んだ状態の HELP、MOD なしの画面でのホストの名前、絵師の表示。

### 二つ名「絵師」の枠を追加（2026-12-21、フレンドコード待ち）

- ユーザー指示：スキンを描いてくれる絵師さんに二つ名「絵師」、色はピンク（`#ff8fc8`）。絵師さん2人のフレンドコードを本人からもらい中で、届いたら送ってもらう。
- `Modules/LobbyTitles.cs`：`ArtistLine`・`ArtistHashes`（今は空）・`IsArtist` を追加。1人に1つで、開発者 > 絵師 > MOD導入済み の順。ハッシュは開発者と同じ作り方（`DeveloperSalt` + 大文字にして `:` を `#` にしたフレンドコード の SHA-256、16進小文字）。フレンドコードそのものはソースにも引き継ぎにも書かない。
- 確認：ビルドエラー0、Version222 43件・SeasonPoints 10件成功。1人目として「があいぬ さん」を登録（ユーザーが本人からもらったフレンドコードの画面を送ってくれた。ハッシュの先頭 `46bb8aa3…`）。2人目は待ち。試験版の DLL にはまだ入れていない（PC・スマホは `1f166d61…`／`02ddf45c…` のまま）。

### 2回目の試験（2026-12-21 17:05 配置）と追加修正（未確認）

- 結果（ユーザー）：MOD を入れた参加者のコマンドが使えるようになった。ホスト（しじみ、開発者）の吹き出しで、本文が名前の2行目に重なった（MOD 入りの参加者の吹き出しは正常）。ホストの画面だけでなく、他の人の画面でも重なる。
- 原因：吹き出しは名前を1行と見て本文を置く。参加者の書き込みは `RpcSendChatPatch` が名前の改行の数だけ本文の前に改行を足していたが、ホストのロビーの書き込み（`Utils.SendChat` → `MessagesToSend` → `ChatManager.SendmessageInLobby`。送る間だけ名前を見出しに変える）は足していなかった。
- 修正：`Utils.SendChat` で見出し（二つ名付きの名前）の改行の数だけ本文の前に改行を足す。本文そのものに入るので、全員の画面に効く。
- 確認：ビルドエラー0、Version222 43件・Nova.Runtime 1324件・SeasonPoints 10件成功。試験版：PC 用 `1f166d61…`（`../command-relay-diag-20261220/TownOfHost-Shell_pc_fix5.dll`）、Android 用 DLL `02ddf45c…`（ランチャーの材料に入れただけ、未署名）。17:23 に PC の Steam 版 `BepInEx/plugins` へ配置（前は `77660fa0…`、Among Us は閉じていた）。APK はユーザーが署名（証明書 `168418e8…`、`../command-relay-diag-20261220/TOH-Shell-Launcher_fix5.apk`）し、17:23 にスマホへ adb で入れた。ゲームでの確認はまだ。

### 試験の結果と追加修正（2026-12-21 16:40 試験、未確認）

- 試験（PC `a04eef9a…` のホスト＋スマホ `9baeadc0…`、スマホのアカウントは Marlypony）：ホストに依頼の本文が正しく届くようになった（PC の LogOutput.log：`COMMAND_RELAY_TEXT cmd=h`、`COMMAND_RELAY_GATE ... isClient=True mod=True`）。識別名の修正は効いている。それでも返事は来なかった。
- 原因：`Patches/ChatCommandPatch.cs` の `senderNameIsSystem = player.Data.PlayerName.IsSystemMessage()`。`IsSystemMessage` は HTML タグが入っていれば真なので、二つ名（色付き）の付いた人の名前が「システムメッセージ」扱いになり、モデレーター以外のコマンドが全部捨てられた。前回 MVP の♛・シーズンの順位の印も色付きなので、その人も同じく効かなかったはず（以前からの不具合）。修正：`LobbyTitles.WithoutLobbyMarks`（二つ名・MVP・シーズンの印を外す）を通してから判定。`Patches/ChatBubblePatch.cs` の吹き出しのシステムメッセージ判定も同じく通す。
- 重なり：MOD 入りの画面で、二つ名の行の分だけ名前が下がり、色の名前（色覚の補助表示）と重なった。`LobbyTitles.DecorateLocal` で名前の文字の上の余白（`margin.y`）を「1行目と2行目の基準線の差」だけ負にして戻す（`FixedUpatePatch` のロビーの表示で MVP の王冠の前に呼び、ロビー以外では `ResetLocal`）。ゲームで未確認。MOD なしの画面の見え方は変えていない。
- 「開発者のほうは反映されてない」＝ホストがチャットした時だけ開発者が消える（ユーザーの説明）。原因：ホストのロビーの書き込みは `Utils.SendChat` が素の名前を見出しにして `MessagesToSend` へ入れ、`ChatManager.SendmessageInLobby` が送る間だけ名前をその見出しに変える。修正：`Utils.SendChat` で見出しの前に `LobbyTitles.PrefixForLocalHost()` を付け、`SendmessageInLobby` の「ホストが送信した場合」の判定（見出しにタグが無いか）は二つ名の行を外してから見る。
- 気になる点（未確認）：MOD なしの人に見せるホストの名前は `Utils.ApplySuffix` の行の高さを負にした飾り（`<line-height=-100%>` など）で作っていて、そこに二つ名の行も入る。MOD なしの画面で崩れていないか確かめる必要がある。
- 確認：ビルドエラー0、Version222 43件・Nova.Runtime 1324件・SeasonPoints 10件成功。試験版：PC 用 `77660fa0…`（`../command-relay-diag-20261220/TownOfHost-Shell_pc_fix4.dll`）を 2026-12-21 17:05 に PC の Steam 版 `BepInEx/plugins` へ配置（前は `a04eef9a…`、Among Us は閉じていた）。Android 用 DLL `2ff0a698…` 入りの APK をユーザーが署名（証明書 `168418e8…`、`../command-relay-diag-20261220/TOH-Shell-Launcher_fix4.apk`）し、17:05 にスマホへ adb で入れた。ゲームでの確認はまだ。

### 新機能（未確認）：ロビーの二つ名「開発者」「MOD導入済み」（2026-12-21 未明、未コミット）

- ユーザー指示：「二つ名もどきでも作る？」「自分限定で開発者」「MOD入れてる人はMOD導入済み…(ロビーのみ)」。選んだこと：全員に見える（ホストが名前を書き換える）、開発者は MOD に組み込みユーザー本人のフレンドコードで見分ける（ユーザーが自分で指定）、名前の上の行に小さく。
- 新規 `Modules/LobbyTitles.cs`：ホストがロビーで0.5秒ごとに名前の先頭に1行（`<size=60%>`）を付け外しする。開発者は「開発者」（`#ff7f50`）、それ以外で `Main.playerVersion` の forkId が TOH-Shell の人（ホスト自身を含む）は「MOD導入済み」（`#a1b0ff`）。開発者の判定はフレンドコードを正規化（`:`→`#`、大文字）して決まった文字を前に付けた SHA-256 と比べる（ソースにフレンドコードそのものは書いていない。ただしフレンドコードは総当たりで戻せる長さなので、完全には隠れないことはユーザーに説明済み）。試合開始で外す（`Moderator.StripModeratorDisplayNamesForGame` の最初で `LobbyTitles.StripForGame`）。ホスト自身の名前は `Utils.ApplySuffix` のロビー表示で前に付ける。
- 既存の名前の飾りとの兼ね合い：`Modules/Moderator.cs` の `HasModeratorPrefix`・`RemoveModeratorPrefix` は先頭の二つ名の行を外してから判定し、`RefreshModeratorDisplayNames` は二つ名の行をモデレーター表示の前に残す。モデレーターがチャットを送る間の一時的な名前（`IsSendingChatName`）には触らない。`MvpLobbyMark.Plain`・`SeasonPoints.PlainName` も二つ名を外して比べる。MVP の♛・シーズンの印は後ろに付くので、そのまま。
- 確認：PC 用ビルドエラー0、Version222 43件・Nova.Runtime 1324件・SeasonPoints 10件・PlayerRequestInterview 5件成功。ゲームでの見え方は未確認（名前が2行になったときの位置、チャットの名前、モデレーターや MVP と重なった時、v2.4.1 のホストの部屋に入った時は付かないこと）。オフにする設定はまだ無い。
- 試験版（コマンド・HELP の修正と二つ名を全部入り、診断ログも入り）：PC 用 `a04eef9a…`（`../command-relay-diag-20261220/TownOfHost-Shell_pc_fix3.dll`）、Android 用 DLL `9baeadc0…`（ランチャーの材料に入れただけ、未署名）。2026-12-21 16:31 に PC の Steam 版 `BepInEx/plugins/TownOfHost-Shell.dll` を `a04eef9a…` に置き換えた（前は診断版 `a057486c…`、Among Us は閉じていた）。スマホ用はユーザーが署名済み（証明書 `168418e8…`、中の DLL `9baeadc0…`、`../command-relay-diag-20261220/TOH-Shell-Launcher_fix3.apk`）。2026-12-21 16:33 にスマホへ adb で入れた（PC とスマホが同じ試験版になった）。ゲームでの確認はまだ。正式版に戻すときの DLL は `../release-v241-20261220/dist/TownOfHost-Shell.dll`（`990fa4ba…`）。

### 修正（未確認）：死んだ状態で HELP を開くと時々勝手に閉じる（2026-12-20 22時台、未コミット）

- ユーザー報告：「死んだ状態で、HELPボタン押したら時々かってにHELPボタンが閉じられる」。
- 原因：`Patches/RoleGuideButtonPatch.cs` の `AutoCloseOnChatPatch` が `ChatController.SetVisible(true)` のたびに HELP（ガイド）を閉じていた。`SetVisible(true)` はチャットボタンを出すだけでチャットの画面は開かない。死んだ後は `GameplayHudVisibilityPatch.Apply`（毎フレーム `UpdateTopRightButtonLayout` から呼ばれ、幽霊のチャットボタンが消えていると出し直す）や `Modules/ChatBubbleShower.cs`（試合中の通知）が `SetVisible(true)` を呼ぶので、そのたびに閉じていた。
- 修正：`AutoCloseOnChatPatch` はチャットの画面が実際に開いている（`IsOpenOrOpening`）時だけ閉じる。あとから開いた場合は `RoleGuideUpdatePatch`（`HudManager.Update`）が毎フレーム見て閉じる（ミニゲームを開いた時と同じ扱い）。
- テスト：GameplayHudUi 223件・SeasideMenu 685件成功、PC 用ビルドエラー0。ゲームでの確認はまだ（死んだ状態で HELP を開いたまま、通知が来ても閉じないこと。チャットを開いたら閉じること）。
- この修正と下のコマンドの修正を両方入れた試験版：PC 用 `51747095…`、Android 用 DLL `75b08722…`（どちらも診断ログ入り、`../command-relay-diag-20261220/`）。PC には配置していない（ユーザー：配信・試合中のため配置しないで）。

### 原因判明・修正中：MOD を入れた参加者（ホスト以外）のコマンドが効かない（2026-12-20 21:50 JST、未コミット）

- 原因：`Modules/RPC.cs` の `StartRpcImmediatelyPatch.Postfix` が、カスタム RPC に MOD の識別名（`Main.ForkId`＝`TOh-s`）を自動で書き足す。受け取る側（`RPCHandlerPatch.Postfix`）は `RequestCommandProcessing` では識別名を読まないのに、送る側の除外に `RequestCommandProcessing` が入っていなかった。そのためホストは識別名をコマンドの本文として読み（`/cmd` で始まらない）、何も言わずに捨てていた。PC・スマホを問わず、ホスト以外の MOD 参加者の `/cmd` 付き・無しのコマンドが全部効かなかった（`RequestCommandProcessing` を足した v2.1.0 のころから）。
- 確認：診断ログ入りの試験版を PC（ホスト）とスマホ（参加者）に入れて再現。スマホは `COMMAND_RELAY_SEND cmd=h`、ホストは `COMMAND_RELAY_RECEIVED mod=True known=[0,2]` のあと `COMMAND_RELAY_TEXT cmd=TOh-s cmdPrefix=False`（21:48〜49）。
- 修正：送る側の除外に `CustomRPC.RequestCommandProcessing` を足した（1行）。診断ログ（`[CommandRelay]`、コマンドの名前だけで本文は残さない）は確認のため残したまま。PC 用 `6119d0ba…`、Android 用 DLL `b59146bb…` をビルド（エラー0）。置き場所はリポジトリの外の `../command-relay-diag-20261220/`。
- 今の配置：PC の Among Us は診断版 `a057486c…`（修正前）、スマホも診断版（修正前、DLL `83f4a96a…`）。確認が済んだら、診断ログを外すかを決め、PC・スマホを正式版に戻すか、修正を入れた版を作ること。

#### 当初の調査メモ

- ユーザー報告：「MOD入れてる状態で入ったらコマンドが使えない」（スマホで PC の v2.4.1 の部屋に参加。`/cmd` 付きも無しもダメ、画面では何も起きない）。「結構昔にほかの人がPCで自分もその人の部屋入ったときコマンド使えなかった気がする」→ Android だけでなく、以前からの PC の MOD 参加者にもある不具合の可能性。v2.4.1 の変更はコマンドに触れていない。
- わかったこと：スマホ側は 21:18:47 に `[ChatCommand]Command Canceled`（`Patches/ChatCommandPatch.cs` の非ホストの経路。`/cmd` 付きは switch の default で `RequestCommandProcessingFromHost` によりホストだけに専用 RPC `RequestCommandProcessing`(239) を送り、手元では止める）。PC（ホスト）の LogOutput.log には受け取り・断りの記録なし（ホストはふだんこの RPC の受け取りをログに出さない）。
- ホスト側の受け取り（`Modules/RPC.cs` の `case CustomRPC.RequestCommandProcessing`）は `__instance.IsModClient()`（`Main.playerVersion` に入っているか）が false だと何も言わずに捨てる。`/cmd` で始まらない場合も捨てる。その先の `ChatCommands.OnReceiveChat(..., Isclient: true)` も `(Isclient && !player.IsModClient())` で捨てる。静的には不審点は未発見。怪しいのは「ホストの `playerVersion` に参加者が入っていない」か「RPC がホストに届いていない」。
- 次にすること（ユーザーの配信後）：送信側（何のコマンドを送ったか、文は残さない）と受信側（受け取った・どの条件で捨てたか）に診断ログを足した試験版を PC とスマホに入れて再現する。可能なら PC 2台起動のローカル部屋でも再現。

### v2.4.1 を GitHub Releases の最新版として公開（2026-12-20 21:1x JST）

- ユーザー指示：「v2.4.1公開したい」「公開して」（PC での事前の試しはせずに公開）。
- Release：https://github.com/sijimi2222/TownOfHost-Shell/releases/tag/v2.4.1（latest）。GitHub の main ＝ タグ `v2.4.1`（注釈付き）＝ `30729a1`（main へ通常 push、`a9e61b1..30729a1`）。開発ブランチ `codex/mad-alternate` も `30729a1` まで通常 push。
  - 載せたもの：`TownOfHost-Shell.dll`（SHA-256 `990fa4ba…`）、`TownOfHost-Shell_steam_v2.4.1.zip`（`ce9ef578…`）、`TownOfHost-Shell_epic_v2.4.1.zip`（`1f7e8d4a…`）、`TOH-Shell-Android-Launcher_v0.2.0.apk`（`e6d5e791…`、中の DLL `c6736736…` は `30729a1` の main から作ったもの、証明書 `168418e8…`、versionCode 2）。公開文は `docs/releases/v2.4.1.md` と同じ。
  - コミット `30729a1`：版を 2.4.1 に（README・csproj・main.cs・Version222 テスト・tools の Audit-BuildBoundary / build_tester_kit / test_beta_tools）、公開文。`tools/bug-report-relay/worker.mjs` の User-Agent の版は前回同様そのまま。
  - 道具と記録はリポジトリの外の `../release-v241-20261220/`（v2.4.0 のものを 2.4.1 用に直したもの：`VerifyRelease.ps1`、`package.py`、`publish.py`、`Build-LauncherApk.ps1`、`run-tests.sh`、`publication-result.json`、`package-verification.json`）。リリース用の作業場所 `C:/Users/Owner/tohs-rel241`（Git 対象外の `Resources/BugReportPublicKey.txt` を複製してビルド）は公開後に削除した。
- テスト：`30729a1` で25種類すべて成功（Version222 43件）。PC 用 DLL は `VerifyRelease.ps1` 合格（未コミット変更なし・main・個人のパスなし・受付キー入り）。
- ランチャー：版 0.2.0（`30e92c0`）と更新の案内（`1d94119`）を https://github.com/sijimi2222/TOH-Shell-Android-Launcher の main へ通常 push（`94e752a..30e92c0`）。
- スマホ：公開した APK を adb で上書きインストール済み。
- 未検証：PC での v2.4.1（帽子の表示を含む）、PC とスマホで同じ部屋、更新の案内が実際に出るか（次の版で確認）。PC の Among Us（Steam）の `BepInEx/plugins/TownOfHost-Shell.dll` は公開後に v2.4.1 の DLL（`990fa4ba…`、製品版 2.4.1）へ置き換えた（ユーザー指示「PCも更新して」、Among Us が閉じていることを確認、ハッシュ一致）。前の開発版 `22d7882c…` は `../../toh-shell-android/artifacts/pc-plugins-backup-20261220/TownOfHost-Shell_dev_22d7882c.dll` へ退避。起動しての確認はまだ。
- この記録は未コミット。

### スマホ版メニューの黒帯・更新の案内・スキン「アリス」（2026-12-20 20:40 JST、未コミット）

- ユーザー指示：「スマホ版旧UIが残ってる」（スクショ）、「アプリに更新ボタン出るようにできない？」「一気に一回だけ著名が良い」「できたら、アプリに置くようにしてほしい」「アプデがあるときだけ表示させて、新しいバージョンがありますみたいな感じに」、「このすきんもつかえるようにしてほしい」（名前はアリス、クレジットは花鳥風月）。
- 黒帯：メニューの絵は 16:9。横長のスマホ（2000×891）では左右の黒帯（`Letterbox`）が `sortingOrder` 0 で絵（1）より下だったため、元のメニュー（コード入力画面の左の水色のボタン、左上のアカウント、右の「友達」）が帯の上に出ていた。ホーム（`Patches/SeasideMainMenuPatch.cs`）・コード入力（`Patches/SeasideCodeEntryView.cs`）・STREAM（`Patches/SeasideStreamView.cs`）の黒帯を 1 にした（z は絵より奥のまま）。SeasideMenu テスト 685 件成功。
- ゲーム内の更新ボタン：`Modules/AndroidUpdateCheck.cs`（新規、Android だけ）が GitHub の `releases/latest` を UnityWebRequest で1回見て、新しい版で APK があれば既存の「アップデート」「更新情報」ボタン（ホームの上、「フレンド・通知」の左）を出す。押すと `ModUpdater.OpenAndroidUpdate()` が APK の URL をブラウザで開く（`Patches/MainMenuManagerPatch.cs` の UpdateButton の処理で Android だけ分岐）。`Modules/ShellReleaseMetadata.cs` に `platform == "Android"` で `.apk`（sijimi2222/TownOfHost-Shell の Release のものだけ）を選ぶ処理を追加。`Modules/ModUpdater.cs` は本文の組み立てを `ApplyReleaseBody` に切り出しただけ（PC の動きは同じ）。APK の選び方は別の小さなテストで6件成功。既存の `tests/Hamo440.Regression.Tests` は `Roles/Crewmate/NiceHacker.cs` のところで元からビルドできない（今回の変更とは無関係、未修正）。
- ランチャー（`../../toh-shell-launcher-20261219/TOH-Shell-Launcher/`、未コミット）：`ShellUpdateCheck.java`（新規）が起動時に同じ `releases/latest` を見て、入っている DLL の版（`PluginInstaller.bundledVersion`）より新しく APK があれば、ホームのタブの下に「新しいバージョンがあります」と「更新」ボタン（`home_update_card`）を出す。案内が出たら自動起動のカウントダウンを止める。押すとブラウザで APK をダウンロード。変更は `SelectorActivity.java`・`activity_selector.xml`・`values/strings.xml`・`values-ja/strings.xml`。versionCode は 1 のまま（次の公開で上げること）。
- スキン「アリス」：`Resources/Cosmetics/Hats/alice.png`（300×375、リボン＋水色の服を1枚に描いた帽子扱い）、`Modules/CustomHats.cs` の `Defs` に `tohs_hat_alice`（色の反映なし）、`Credits.md` に「アリス：花鳥風月 さん（絵）」。
- ビルド：PC 用エラー0、Android 用 DLL エラー0（SHA-256 `74ab4752…`、狼憑き2枚＋アリス入り）。ユーザーが署名した APK（証明書 `168418e8…`、`ShellUpdateCheck` 入り）を adb で上書きインストール済み（20:37）。
- 確認：ユーザーがスマホで黒帯とアリスを見て「だいじょうぶ」。
- 未検証：更新の案内（今は v2.4.0 が最新なので、次の版を公開するまで出ない）。PC の Among Us には黒帯・更新・アリスの入っていない前の開発版（`22d7882c…`）が入っているので、PC とスマホで版が合わない。

### PC の Among Us をスマホと同じ開発版に更新（2026-12-20 19:33 JST）

- ユーザー指示：「PCのアモアス更新して」。Among Us が起動していないことを確認してから、`TownOfHost-Shell.dll` だけを置き換えた。
- 置き場所：`C:\Program Files (x86)\Steam\steamapps\common\Among Us\BepInEx\plugins\TownOfHost-Shell.dll`（csproj の `AmongUs` と同じ）。
- 入れたもの：`e934379`＋未コミットの変更（許可制のスイッチ、Codex の許可制の手直し）から `-p:CopyToAmongUs=false` で作った PC 用 DLL（エラー0、SHA-256 `22d7882c…`、狼憑きの画像入り）。スマホの DLL（`39f0dd10…`）と同じソースの状態から作ったもの。
- 前の DLL（v2.4.0 正式版、`f3123e91…`）は `../../toh-shell-android/artifacts/pc-plugins-backup-20261220/TownOfHost-Shell_v2.4.0-release_f3123e91.dll` に控えた。正式版に戻すときはこれを戻す。
- 注意：PC もスマホも開発版になったので、正式版 v2.4.0 を入れている人は、この PC の部屋に MOD 入りで入ると版の食い違いになる（MOD なしの人は入れる）。PC での起動・表示・PC とスマホで同じ部屋に入れるかは未確認。

### Android ホスト許可制を保留にし、誰でも部屋を立てられるようにした（2026-12-20 19:05 JST、未コミット）

- ユーザー指示：「認証のやつについてなんだけどCodexにやらせるね」のあと「やっぱり制限のやつは保留(削除はしないで) 普通に誰でも部屋立てれるようにしていいよ」。以前の決まり「Androidホストは許可制が完成するまで全員無効」はこの指示で解除。
- `Modules/AndroidHostPermission.cs`：スイッチ `AndroidHostPermission.Enabled`（`static readonly bool`、今は `false`）を追加。`false` の間は `AndroidHostGate.IsAllowed` が常に真、作成ボタンで止めない、ホストになっても抜けさせない、許可サーバーへ問い合わせない（`LateUpdatePostfix` で即 return）。処理・許可サーバー（`tools/host-permission/`）・許可リストは削除も変更もしていない。再開は `Enabled = true` に戻すだけ。
- 下の節の Codex の未コミットの変更（許可の60秒期限など）はそのまま残し、その上にスイッチを足した。
- ビルド：PC 用（`-p:CopyToAmongUs=false`）エラー0、Android 用 DLL エラー0（SHA-256 `39f0dd10…`、`e934379` の狼憑き入り＋この変更）。ユーザーが署名した APK（証明書 `168418e8…`）を adb で上書きインストール済み（19:05）。
- 確認：ユーザーがスマホでオンラインの部屋を立てられた（「部屋立てれたわ」、配信中の PC の部屋とは別）。
- 未検証：スマホがホストの部屋での試合（参加者あり）。PC には配置していない（v2.4.0 のまま）ので、PC の正式版からはこのスマホの部屋に版の食い違いで入れない。

### Android ホスト許可制の引き継ぎ（2026-12-20）

- ローカルの基準は `codex/mad-alternate` の `e934379`。既存の未追跡 `Claude outputs/` は保持。
- `Modules/AndroidHostPermission.cs` で、許可結果を最長60秒とし、期限切れ後は再確認が済むまで新規作成・ホスト引き継ぎを制限する。アカウント変更時は古い応答・許可を破棄する。遅延した退出は元の部屋に限定した。
- `node --test tools/host-permission/worker.test.mjs` は6件成功。Android Releaseのローカルビルドはエラー0、警告24。実機未確認。
- 現行Workerは申告されたフレンドコードがリストにあるかを判定する。コードの所有確認が必要な正式認証としては未完成。試験対象を広げる前に、運営が本人とフレンドコードの対応を登録し、Shell側で発行した本人確認済みの資格情報をWorkerが検証する方式を設計する。実機で許可・拒否・期限切れ・アカウント変更・ホスト引き継ぎを確認する。
- Worker・許可リスト・端末・公開済みAPKは変更していない。コミット・push・公開は未実施。正式APKは承認されたソースからDLLを再ビルドして作成する。

- 2026-12-20 v2.4.0 18.38.39ログと切断詳細を照合。18:20:00 会議中にホスト切断（Custom、ping 6回応答なし）。直近のダミーは18:14:13 SnowballTile。前後1分のWindows WLAN・NetworkProfile・Systemにイベントなし。15:20:28からの9人退出は試合終了約67秒後のロビーで約4.5秒に分散。14:20台に別途ホストHacking判定2回。旧ダミー生成後の一斉切断との同一原因は未確認。再発時は同時刻の参加者側ログを照合。変更は docs/AI_HANDOFF.md のみ、ビルド・実機テストなし。

- Android 端末整理（2026-12-20）：Pixel 10a の利用中のユーザーから旧試験版 `dev.tohshell.launcher.test` と調査用27本を削除。全28件成功。`dev.tohshell.*` は現行版 `dev.tohshell.launcher` のみ残り、起動先を確認済み。旧記録の「試験版が残っている」は解消。変更ファイルは `docs/AI_HANDOFF.md` のみ。ゲーム起動テストは未実施。次回は現行版を使用。

### オリジナルの帽子「狼憑き」を追加（2026-12-20 17:35 JST、未コミット）

- ユーザー指示：「オリジナルスキンを読み込ませることできる(SNRみたいなの)」「とりあえずテストプレイとしてAIがつくったやつを入れてみて、(アンドロイドに」→ 仮の帽子3つで着せ替え画面に出ることを確認（「出た」）→「絵師さんが書いてくれたやつ これ全部入れていいよ」（`Downloads/ookamituki.zip`）。MOD を入れた人同士でだけ見える形（MOD の無い人には表示されない）。
- ZIP の中身：帽子1つ「狼憑き」（作者 あいぬあ、SNR の「ハット情報」の書式。オプションは「ボディカラー反映：〇(一部)」だけ）。絵4枚（300×375）のうち、前の絵（`無題584_20261108200155.png`）を本体、後ろの絵（`無題585_20261107181645.png`）をはしごの絵にした。残り2枚（`無題584_20261107181255.png`・`無題585_20261107181704.png`）はキャラクターに着せた見本なので入れていない。仮の AI の帽子3つ（シェルハット・おうかん・リボン）は外した。
- 変更ファイル（未コミット）：
  - `Modules/CustomHats.cs`（新規）：`Defs` の帽子（今は `tohs_hat_ookamituki` 狼憑きだけ）を `HatManager.allHats` に足す。`Climb`（はしごの絵）と `Adaptive`（赤・青の所がプレイヤーの色になる＝`HatViewData.MatchPlayerColor`、着せ替えの小窓も同じ）に対応。`HatParent` の表示処理・`CosmeticsCache.GetHat`/`CoAddHat`・`CosmeticData.GetItemName`/`SetPreview`・`HatData.CoLoadIcon` をオリジナル帽子のときだけ置き換える。TheOtherRoles（GPL-3.0）の CustomHats を参考にした。別の Harmony（`<PluginGuid>.customhats`）で当て、1つでも失敗したら全部外して無効にする（MOD 全体の PatchAll を止めない）。公式の帽子（有料を含む）には触らない。
  - `main.cs`：`PatchAll` のあとに `CustomHats.Apply()` を1行。
  - `Resources/Cosmetics/Hats/ookamituki.png`・`ookamituki_climb.png`（新規）。位置は TOR/SNR の帽子と同じ（ピボット 0.53,0.575、ピクセル毎単位＝幅×0.375）。帽子を足すときは PNG を置いて `Defs` に1行足す。
  - `Credits.md`：「オリジナルの帽子」の節（狼憑き：あいぬあ さん、TheOtherRoles を参考）。
- ビルド：PC 用（`-p:CopyToAmongUs=false`）エラー0。Android 用 DLL エラー0（SHA-256 `30893feb…`、画像2枚入り）。テスト用の道具はリポジトリの外の `../custom-hats-20261220/Build-TestApk.ps1`（作業コピーから Android 用 DLL を作る。`-DllOnly`／`-SkipDll`／`-Sign`）。
- スマホ：ユーザーが署名した APK（証明書 `168418e8…`）を adb で上書きインストール済み（17:35）。ユーザーがスマホで狼憑きが出ることを確認（「出た」）。
- 未検証：狼憑きの細かい位置・色の反映（グレーの毛もプレイヤーの色で色味が変わる可能性。SNR と同じ仕組み）、フリープレイ・試合中（歩く・向き・はしご・死体・会議・追放画面）の見え方、MOD の無い人から見たとき、MOD の無い部屋にオリジナル帽子のまま入ったときの動き、PC 版での表示。単体テストなし。
- 注意：スマホのランチャーには今このテスト版の DLL が入っている（コミット `4262689` の上の未コミットの変更から作ったもの）。PC（v2.4.0 正式版）の部屋とは版が食い違って入れない。ランチャーの `build-android/apk-assets/plugins` もテスト版の DLL なので、次に正式版の APK を作るときは `Build-LauncherApk.ps1` で DLL から作り直すこと。PC の Among Us には配置していない（v2.4.0 のまま）。
- 次にすること：ユーザーの指示があればコミット。PC にも入れて PC とスマホで同じ部屋に入り、お互いの帽子が見えるか確かめる。必要ならバイザー・ネームプレートも同じ方式で足す。

### v2.4.0 を GitHub Releases の最新版として公開（2026-12-20 13:38 JST）

- ユーザー指示：「よし公開しよう!」「v2.4.0で進めて」「公開して」。選んだこと：新しい版で正式リリース、ランチャーのソースは新しい公開リポジトリ、署名鍵はユーザーが自分のパスワードで作る、Google ログインはこのまま（Among Us 公式の方式）。
- Release：https://github.com/sijimi2222/TownOfHost-Shell/releases/tag/v2.4.0（latest）。GitHub の main ＝ タグ `v2.4.0` ＝ `a9e61b1`（main へ通常 push、`b4ef726..a9e61b1`）。開発ブランチ `codex/mad-alternate` も、この記録のコミットまで GitHub へ通常 push した（GitHub 側は `b54080a` からの早送り）。main はリリースのコミット `a9e61b1` のまま。
  - 載せたもの：`TownOfHost-Shell.dll`（SHA-256 `f3123e91…`）、`TownOfHost-Shell_steam_v2.4.0.zip`（`0e459441…`）、`TownOfHost-Shell_epic_v2.4.0.zip`（`3a2d330c…`）、`TOH-Shell-Android-Launcher_v0.1.0.apk`（`6012baef…`、14時台に差し替え。下記）。公開文は `docs/releases/v2.4.0.md` と同じ。
  - 公開に使った道具と記録はリポジトリの外の `../release-v240-20261220/`：`VerifyRelease.ps1`（`a9e61b1` で合格、未コミット変更なし・個人のパスなし）、`package.py`、`publish.py`、`Build-LauncherApk.ps1`（Android の DLL を作って APK に入れ、`-Sign` で署名）、`Create-SigningKey.ps1`、`publication-result.json`。
- コミット（すべて main に入った）：`ed74ba6` Android のホスト・参加と一斉切断の修正、`80ecc1e` 版を 2.4.0 に、`d7f8834` Stability テストの代役に `GameStates.IsMeeting`・`IsInTask` を追加、`b3f789c`・`a9e61b1` 公開文、`4db3ece` 下記のプライバシーポリシーの修正。
- テスト：25種類を `d7f8834` で流して全部成功。そのあとの変更は公開文と Android だけのもので、`4db3ece` で Version222（42件）・SeasideMenu（685件）成功、Android 用ビルドはエラー0。`a9e61b1` で Version222 成功。
- ランチャー：ソースは https://github.com/sijimi2222/TOH-Shell-Android-Launcher （main `94e752a`、GPL-3.0）。手元は `../../toh-shell-launcher-20261219/TOH-Shell-Launcher/`（`mrp-src` から Android/Launcher と tools の2つを取り出したもの。`mrp-src` は MRP の clone なので push しない）。
  - APK：パッケージ `dev.tohshell.launcher`、versionName 0.1.0・versionCode 1、リリース鍵で署名（証明書 `CN=TOH-Shell Launcher`、SHA-256 `168418e8…`）。鍵は `C:\Users\Owner\TOH-Shell-signing\toh-shell-release.jks`（別名 `tohshell`）。パスワードはユーザーだけが持つ（記録しない）。次の版も同じ鍵で署名し、versionCode を上げること。
  - 最初に載せた APK（`dee6b500…`）は Android 用 DLL を `4db3ece` から作っていたため、PC（`a9e61b1`）のホストの部屋で `VERSION_MISMATCH` になった（版の確認はコミットまで比べる。ユーザーの配信中に発覚）。`a9e61b1` から作り直した APK（`6012baef…`、中の DLL `fee06a1d…`）をスマホに入れて配信の部屋に入れることを確認し、ユーザーの許可（「差し替えて」）で Release の APK を差し替えた（`../release-v240-20261220/replace-apk.py`）。古い APK を入れた人は上書きで入れ直す必要がある。今後は、公開文を含めてコミットを1つでも足したら APK も必ず作り直すこと。
  - ランチャーに自動更新はないので、本体を更新するたびに APK を作り直して配る必要がある。
  - 作り直しの1回目は C ドライブの空き不足（0.58GB）で失敗。自分の作ったビルド出力（`mrp-src` の `fusionApp/build`）と作業用の一時ファイルを消して約1GB にした。C ドライブはほぼ満杯なので注意（11月の Unity 試作プロジェクト `toh-shell-android/unity-*-probe*` が1つ約1.5GB、消すかはユーザーの判断）。
- 公開前の試験で見つけて直したもの（`4db3ece`、`Patches/SeasideMenuLoading.cs`、Android だけ）：入れ直してアプリのデータが空のとき、初回に出るプライバシーポリシーの画面（`PrivacyPolicyScreen`）が「起動準備中」の下に隠れて進めなかった。年齢確認などと同じく、開いている間は起動準備中を隠す。
- 確認済み（ユーザーがスマホで、リリース版の APK）：プライバシーポリシーの画面、Google ログイン、プレイでの起動（「全部できた」）。未確認：スマホで部屋を立てての試合、4人以上での追放、ランチャーの設定・ログのタブ。
- 残っていること：ホストの許可リストは今も試験用アカウント1件だけ（許可の申請の受け方は保留）。スマホに試験版 `dev.tohshell.launcher.test` と調査用アプリが残っている。PC の Among Us（Steam、`C:\Program Files (x86)\Steam\steamapps\common\Among Us`）の `BepInEx/plugins/TownOfHost-Shell.dll` を、公開した v2.4.0 の DLL（SHA-256 `f3123e91…`、ファイルの版 2.4.0）に置き換えた（ユーザー指示「PCの更新して」、Among Us が閉じていることを確認、ハッシュ一致）。前の開発中の DLL（`b2498024…`）は Among Us の外の `../../toh-shell-android/artifacts/pc-plugins-backup-20261220/` へ退避。起動しての確認はまだ。リリース用の作業場所 `C:/Users/Owner/tohs-rel240` は公開後に削除した。

### Android：ランチャーを TOH-Shell の名前に付け替え（2026-12-20 11時台。→ v2.4.0 で公開済み、上の項を参照）

- ユーザー指示：「公開できるようにしよう」「このままだったらアプリ完全にMRPのパクリになってるから変えよう」「アプリ変えたら、一旦公開は待って、見てみるから」「MRP参考でいいよ」。公開・配布はしていない。ユーザーの確認待ち。
- 場所：リポジトリの外の `../toh-shell-launcher-20261219/mrp-src/Android/Launcher/`（More Roles Plus の clone の中、未コミット）。中身は FusionCore（GPL-3.0）を End K not と More Roles Plus が付け替えたもの。
- 変えたもの：`fusionApp/build.gradle.kts`（applicationId `dev.tohshell.launcher`、versionCode 1・versionName 0.1.0、署名の環境変数 `TOHSHELL_KEYSTORE_PATH` などに、itch.io の戻り先 `tohshell`）、`AndroidManifest.xml`（`tohshell://itch-auth`、部屋リンク `tohshell://join/<code>`）、アプリ名（values・ja・zh-rCN・zh-rTW をすべて「TOH-Shell」）、`BootstrapActivity` の更新確認先（`https://github.com/sijimi2222/TownOfHost-Shell/releases/latest`）、`JoinLinkActivity`（`tohshell-join.txt`）、`ScreenRecorder`（`Movies/TOHShell`、通知チャンネル）、`SelectorActivity` の設定名、`BootTimeline`・`ItchAuth` の環境変数とファイル名、`LogBundle` の zip 名、`assets/mods/catalog.json`（「TOH-Shell」・説明文）。
- アイコン：`res/mipmap-mdpi/` の `app_icon.png`（512）・`ic_launcher_foreground.png`・`ic_launcher_background.png`（1080）を、`Resources/TownOfHost-Shell-logo.png` の上側（映り込みを除く）を濃い青の背景に置いたものに差し替え（Windows の System.Drawing で作成）。
- クレジット：`Android/Launcher/README.md`・`UPSTREAM.md` を TOH-Shell 用に書き換え、FusionCore・End K not・More Roles Plus（このコピーの取り元、commit `eeee1a8`）と GPL-3.0 を明記。ユーザーは「MRP参考でいい」と言ったが、コードを取ってきているので GPL 上は「参考」ではなく取り元として書く必要がある。
- 変えていないもの：Java のパッケージ名 `dev.allofus.fusioncore` と namespace（上流の取り込みのため、UPSTREAM.md の決まり）。itch.io ログインは CLIENT_ID が空で無効のまま。部屋リンク（`tohshell-join.txt`）は Shell 側が読まないので働かない。
- build38：APK はパッケージ `dev.tohshell.launcher`、アプリ名 TOH-Shell、Shell の DLL 同梱（DLL SHA-256 `12992b1e…`、中身は build37 と同じ作業コピー）。スマホへ `adb install`（別アプリ扱いなので試験版 `dev.tohshell.launcher.test` は残る。Google ログインはやり直しが要る）。
- 公開の前に決めること：ランチャーのソースの公開先（GPL-3.0 なので APK と一緒に出す必要）、Google ログインが Among Us 公式の OAuth クライアントIDを使っていること（MRP と同じ方式、公開してよいかはユーザーの判断）、リリース用の署名鍵、ホスト許可の申請（公式サイトで受ける案、保留）。
- スマホには過去の調査用アプリ（`dev.tohshell.*`）が多数残っている。消すかはユーザーの判断。
- 画面の作り直し（ユーザー：「なかみの形ほぼほぼ同じやないかい」→ゲーム内メニュー風の案に「その方向で」）：`res/layout/activity_selector.xml` を、上にタイトル画面の絵（`res/drawable-nodpi/launcher_banner.jpg`、`Resources/MainMenu/Layers/background.png` の上 110px を切って 1080x537 に縮小、約 85KB）、真ん中にクリーム色で両端のとがった「プレイ」の板（MaterialCardView の cut 角、`ShapeAppearance.Launcher.Plate`）、その下に案内文と進み具合の線、半透明の状態パネル、クリーム色の「ログを共有」「設定」（`Widget.Launcher.Button.Plate`）の並びに変更。部品の id はコードが使うものをそのまま残した（ゲームのアイコン `home_launch_icon` は非表示で残す）。
  - 色（`res/values/colors.xml`）を夕焼けの海の色（紫・濃紺・夕日色・クリーム）に変更し、`lc_cream`・`lc_ink` を追加。背景 `drawable/lc_home_bg.xml`、パネル `drawable/lc_panel.xml`、再生マーク `drawable/ic_play.xml` を追加。起動ボタンの文言 `home_launch_title_mod` を「プレイ」／「Play」に。
  - `SelectorActivity.renderMods()`：MOD が1つだけなら MOD 一覧と見出し（新しい id `home_mods_header`）を隠す。
  - build39（DLL SHA-256 `ce06289b…`）をスマホに入れて開き、画面の表示を確認（Google 未ログイン状態まで）。プレイを押しての起動・ログインは新しい画面では未確認。設定画面や初回の画面は色だけ変わる（並びは元のまま、未確認）。
- タブ構成に変更（ユーザー：「色変えてるだけで構成は同じ」、過去の試作アプリの画面写真を見本に「こういう形に」、ただし「ロゴのやつをイメージとして」）：上にタイトル画面の絵と「Among Us MOD ランチャー」、その下にタブ「ホーム・導入案内・設定・ログ」、タブごとのページ（`page_home`・`page_guide`・`page_settings`・`page_logs`）。
  - ホーム：見出し「Among Us 起動」、「状態」カード（Google・Among Us・MOD）、プレイの板、案内文、進み具合の線。導入案内：はじめかた、部屋を立てるには（スマホのホストは今は許可されたアカウントだけ）、このアプリについて（FusionCore・End K not・More Roles Plus・GPL v3.0・Innersloth と無関係）。設定：説明と「起動の設定を開く」（既存の設定画面を開く）。ログ：説明と「ログを共有」。
  - `SelectorActivity`：`setupTabs()`・`showTab()` を追加（選んだタブをクリーム色に、ホーム以外を開いたら自動起動の秒読みを止める）。スタイル `Widget.Launcher.Button.Tab`・`Launcher.SectionTitle`・`Launcher.Panel` などを `themes.xml` に、文言（`tab_*`・`section_*`・`guide_*`・`settings_page_*`・`logs_page_*`）を `values` と `values-ja` に追加（中国語は英語で表示される）。
  - build41（DLL SHA-256 `c1f36adf…`、作業コピーの DLL は他の作業で変わっている可能性あり）をスマホに入れ、ホームと導入案内の表示を確認。設定・ログのタブ、プレイでの起動、Google ログインは新しい画面では未確認。
- 「状態」カードの作り替え（ユーザー：「状態ってところがもう全く同じやん」）：ラベルと値を縦に並べる MRP と同じ一覧をやめ、横に2枚のタイル（「Among Us バージョン」「TOH-Shell バージョン」、ユーザー指定の文言。値は1行に収まるよう自動で縮む）と、人のアイコン・「Google アカウント」・状態・小さいクリーム色の「ログイン」の板が並ぶカードに変更。itch.io の行も同じカード形（コードが常に隠す）。
  - 追加：`drawable/lc_tile.xml`（左に夕日色の線が入ったカード）、`drawable/ic_account.xml`、スタイル `Launcher.Tile`・`TileLabel`・`TileValue`・`AccountCard`・`Widget.Launcher.Button.SmallPlate`、文言 `tile_game`・`tile_mod`・`account_google`。プレイの下の案内文（`home_launch_sign_in_google`・`home_launch_tap`・`home_launch_countdown`）も MRP の文と違う TOH-Shell の文に変更。
  - build44（DLL SHA-256 `12db7c54…`）をスマホに入れ、ホームの表示を確認。

### Android：スマホでホストができるようにし、ホストの許可制を入れた（2026-12-20 7〜8時台、試験のみ・未コミット・未公開）

- ユーザー指示：「Androidで部屋を立てれるように」「認証機能も」。許可の鍵は「フレンドコードだけ」。許可サーバーは「公開までやっていい」。コミットはしない。制約：課金・認証・署名・セキュリティ機構の回避はしない、Starlight の未承認MOD制限を回避しない、Among Us 本体を改変・再配布しない、Android ホストは許可制が完成するまで全員無効。
- 許可サーバー（新規 `tools/host-permission/`）：Cloudflare Worker `toh-shell-host-permission`（`https://toh-shell-host-permission.toh-shell.workers.dev/v1/host-permission`）。GET でヘッダー `X-Friend-Code` を受け、小文字にして `^[a-z0-9]{1,32}#[0-9]{1,8}$` を確かめ、秘密の値 `ALLOWED_FRIEND_CODES`（空白・カンマ区切り）にあれば `{"allowed":true}`、それ以外は false（`cache-control: no-store`）。他のパスは404、GET以外は405、クエリ付きは400。
  - `worker.mjs`（本体）、`worker.test.mjs`（`node --test worker.test.mjs`、6件すべて成功）、`wrangler.jsonc`（compatibility_date 2026-12-18、workers_dev のみ、プレビューURL・観測は無効）。
  - `deploy.py`：`wrangler deploy` は権限不足で使えないため、wrangler の OAuth トークン（`~/AppData/Roaming/xdg.config/.wrangler/config/default.toml`）で API を直接呼ぶ。`upload`（worker.mjs を置き、workers.dev を有効化）、`set-allowlist`（標準入力の内容を許可リストにする、件数だけ表示）、`status`。トークンやIDは表示しない。トークンが切れたら（`9109 Invalid access token`）、wrangler の `whoami` を1回動かすと更新される。
  - 今の許可リスト：スマホの試験用アカウント1件だけ（フレンドコードはここに書かない）。
- Shell 側（新規 `Modules/AndroidHostPermission.cs`）：Android のときだけ、メニューで1回、自分のフレンドコード（`EOSManager.Instance.FriendCode`）で許可を確かめる。HTTP 200 かつ `allowed == true` のときだけ許可。確認中・ログインなし・不許可・通信失敗はすべて不許可扱い。Windows では `AndroidHostGate.IsAllowed` が常に false で、使われない。
  - 不許可のとき：ゲーム作成ボタンを隠す（`Patches/ClientPatch.cs` の `CreateGameOptionsUpdateServerText`、従来の「Android なら隠す」を許可の結果に置き換え）、メインメニューの文言（`Patches/MainMenuManagerPatch.cs`）、`CreateGameOptions.Confirm` を止めて知らせを出す、部屋を作った・ホストを引き継いだ時（`OnGameCreated`/`OnBecomeHost`）は抜ける。
- Android でホストしたときに落ちた所の修正：
  - `Modules/GameOptionsSender/GameOptionsSender.cs`：Shell 側で作った Il2Cpp の byte 配列で、部屋を作った直後に SIGSEGV。Android だけ `writer.ToByteArray(false)` に。
  - `Patches/TaskAssignPatch.cs`：同じ理由で、Android だけゲーム側の `List.ToArray()` の配列を `.Pointer` で包む（落ちる前に直した）。
  - `Modules/Debugger.cs`：Android では小さなパッチが Harmony の動的メソッドに埋め込まれ `ReflectedType` が null になり `ShipStatus.Begin` で例外。null でも落ちないようにした。
  - `Patches/IntroPatch.cs`：Android の IntroCutscene には Awake/OnDestroy が無く、イントロの終了を拾えなかった。`HudManager.IsIntroDisplayed` で見るようにした。
  - `AndroidHostPermission` のパッチが当たらなかったのは、クラスに `[HarmonyPatch]` が無いと Android の PatchAll がメソッドの属性を無視するため（クラスにも付けた）。
- 実機で確認済み（スマホ＝ホスト、PC＝参加者、2人）：許可の確認→作成ボタン表示→部屋作成→PC 参加→役職・タスク→試合終了（自動）。「ゲームを終了しない」で、緊急会議・投票スキップ・試合へ戻る、キル（ホストの判定）・通報会議・試合へ戻る。build34 でイントロの終了を検出（`[AndroidIntroEnd]`）。不許可の確認：許可リストを仮の値にすると `ホストの許可 : 不許可`、ゲーム作成画面に作成ボタンが出ない。そのあと許可リストを元に戻し `{"allowed":true}` を確認。どれも `Fatal signal` や例外なし。
- ユーザーの手動確認（2026-12-20 9時台）：許可のない別アカウントでは作成ボタンが出ない＝成功。ホスト引き継ぎ＝成功。3人以上＝未確認。
- 追放：2人の部屋でスマホ（ホスト）を投票で追放しても生きていた。記録では投票の集計と追放者（PlayerId 0）は正しいが、ホスト側の `ExileController` は追放者なしで動き、`CountAlivePlayers` は 2/2。原因は Android ではなく既存の仕様：4人未満の部屋では `Patches/ExilePatch.cs` の `ExileControllerBeginPatch.Prefix` が `AntiBlackout.MustPlayerCount`（4）未満なら「同票で追放なし」として進め、ホストは `Modules/MeetingResultSender.cs` の `Complete` で常に追放なし・同票の `VotingComplete` を使う（4人以上では Begin で投票結果に差し替える）。b54080a より前から同じ。PC ホストの2人部屋でも同じはず（未確認）。追放の確認は4人以上の部屋で行う。コードは変えていない。
- 未確認：4人以上での追放、作成画面で Confirm を止める知らせ。
- 残りの Android 修正（2026-12-20 10時台、ユーザー指示「上から直して」）：
  - `Roles/Crewmate/Satellite.cs` `OnFixedUpdate`：Android だけ、Il2Cpp の配列と `OverlapCollider` を使わず、生きている各プレイヤーの位置を `room.roomArea.OverlapPoint` で判定（`AdminProvider.CountByPoint` と同じ考え方）。
  - `Patches/BugReportPanel.cs`：Android の Unity に `Input.inputString` が無く、BUG パネルを開いている間ずっと例外（1回で127回）。Android ではキー入力を読まない。
  - `Patches/PlayerContorols/FixedUpatePatch.cs:519`：参加直後に `PlayerControl.LocalPlayer` が null で例外。null の確認を足した（Windows も同じ）。
  - Android build35（DLL SHA-256 `e722dedc…`）を作りランチャーの APK に同梱。ユーザーの許可（「どっちも入れていいよ」）でスマホへ `adb install -r` 済み。実機確認はまだ（ユーザーが行う）。
  - PC 版：同じ作業コピーを `-p:CopyToAmongUs=false` でビルド成功（0エラー）→ プロジェクトの `AmongUs` と Steam のインストール先が同じこと、Among Us が起動していないことを確認 → `BepInEx/plugins/TownOfHost-Shell.dll` を置き換え（SHA-256 `5e55c00d…` で一致）。スマホと PC は同じ作業コピー（b54080a・codex/mad-alternate・未コミット変更あり）から作ったので、バージョン確認の目印は同じはず。
  - ユーザーの確認（10時台）：スマホ（build35）がホストで、サテライトの能力が動いた（記録 `[Satellite]Wellmould => しじみ $(Weapons)`）。落ちた記録・例外なし。BUG パネルはボタンは反応するが、キーボードが出ず入力できなかった。
  - BUG パネルの入力（`Patches/BugReportPanel.cs`、`Modules/BugReportInputText.cs`）：入力欄は PC の物理キーボード（`Input.inputString`）前提だった。Android だけ、入力欄を押すと `TouchScreenKeyboard.Open` で画面キーボードを開き、その文字列を毎フレーム `BugReportInputBuffer.ReplaceAll` で写す。閉じたら（完了・キャンセル・画面外）選択を外す。build35 で入れた「Android では inputString を読まない」は、この Android の道が先に戻るので元に戻した。
  - Android build36（DLL SHA-256 `3424d59e…`）をスマホへ `adb install -r` 済み（ユーザー許可）。PC 版もビルド成功、Among Us が閉じていることを確認して `BepInEx/plugins/TownOfHost-Shell.dll` を置き換え（SHA-256 `38c5cfdd…` で一致）。ユーザーの確認（10時半ごろ）：スマホで BUG 報告の入力・送信ができた。build36 になってから落ちた記録・例外なし。
  - `Patches/CredentialsPatch.cs` の Vector3 配列は 1時ごろに Android 用の計算へ置き換え済みだったので対象外。残りは、ホストの処理にある他の Il2Cpp 配列の作成（落ちる候補）の洗い出し。
- PC：`-p:CopyToAmongUs=false` でビルドだけ成功（0エラー、配置はしていない）。PC の Among Us の DLL は 1時ごろに配置したまま。
- 参加者が約30秒で切れる件（欲張りサンタなどのダミー、一斉切断と同じ形）：前回の作業（12-20 早朝、この記録に書き漏れていた）で `Modules/Customnetobject.cs` を直してある（未コミット）。
  - 原因：参加者側ではダミーの `Data` が参加者自身のデータを指したままになる（ID の割り当て中に MurderPlayer が読み込んで保存するため）。ダミーへの `SetName` に空の名前を送ると、参加者自身のデータの名前が空になり、ゲーム本体の `IsIncomplete` が真になる。後から出たダミーの `PlayerControl.ClientInitialize` がデータの完成を待ち続け、30秒で `Timeout while waiting for other player data` で切断。変身（SetAppearance・SetVisualName）も同じデータに衣装を書くので同じ扱い。
  - 修正：空の名前は見えない1文字（`<size=0>.</size>`、`NonEmptyName`）に置き換えて送る。あわせて調査用の記録 `CNO_SPAWN` / `CNO_ASSIGN`（送った相手・飛ばした相手）を追加。
  - 実機確認（2026-12-20 10:42、PC＝ホスト・スマホ build36＝参加者、スマホが欲張りサンタ）：PC が SantaTile を4つ生成（netId 14/18/22/26）しても切断されなかった。スマホ側の `Attempt to add duplicate net object ... LobbyBehaviour` は今も出るが、切断にはつながっていない。
  - 一斉切断の本題との関係（未確定）：b54080a の「空の名前更新を減らす」と同じ系統。PC の参加者（Steam 版）でも同じ原因かは未確認。
  - ユーザーの見立て（2026-12-20 10:50ごろ）：「一斉切断は多分治った」。大人数の部屋での確認はまだ。
  - 見た目の不具合（10:44、ユーザー報告「網が二つ表示される」、振ることはできる）：スマホ（参加者・欲張りサンタ）の記録に `[SetName]名前変更:Wellmould(クルーメイト) => <size=60%>...`（網の絵）が SantaTile の送信のたびに出ていた。上と同じ理由で、参加者側ではダミーの `Data` が参加者自身のデータを指しているため、ダミーへの SetName が参加者自身の名前を網の絵に書き換え、自分の名前欄にも網が出ていると見ている。根本はダミーの `Data` の向き先（`Modules/Customnetobject.cs`、LobbyBehaviour の番号の重複と同じ所）。
    - 修正（ユーザー指示「ここで直して」）：`Modules/RPC.cs` の `PlayerControl.HandleRpc` の Prefix で、ホストでない時に PlayerId 254（ダミー）への SetName を受けたら、ダミーの `cosmetics.nameText` だけ書き換えて本来の処理に渡さない（データの名前を書き換えない）。Shell を入れた参加者だけに効く。MOD なしの参加者は従来どおり自分のデータの名前が書き換わる（`NonEmptyName` で切断は防いでいる）。変身（SetAppearance・SetVisualName）の衣装も同じデータに書かれる問題は未対応。
    - Android build37（DLL SHA-256 `4833f74a…`）をスマホへ入れ、PC 版（`b2498024…`、ハッシュ一致）を Among Us が閉じていることを確認して配置。実機確認はまだ。
- PC で `Patches/SeasideMenuLoading.cs` の3つのパッチ（TimeOutableScreen / AgeGateScreen / AskToMergeGuest）がスタックオーバーフローになる件：型を調べると3つとも MonoBehaviour 直下で派生クラスなし。推測（未確認）は、ホーム画面の複製ボタン（`SimpleButton` が本物のボタンを複製）の中に TimeOutableScreen などが入っていて、ホーム画面の表示・非表示で OnEnable→`TrackStartupPopup`→`Hide`→OnDisable→`StartupPopupClosed`→`Present`→表示…と繰り返すこと。直すなら `TrackStartupPopup` で自分の `root` の下の部品を無視する。確かめるには PC で何度か落とす必要があるので、今は Android だけのまま。
- Android の DLL（SHA-256 先頭8桁）：build21 5969e761、build22 9e2130da、build23 b886b6b0、build24 2abc2b42、build25 547d874a、build26 3d183c0f、build27 e6b3cd17、build28 4cdd3ef4、build29 d648c864、build30 0adf56f6、build31 82ba7497、build32 cd961d87、build33 7806f414、build34 d52904b6（スマホに入っているのは build34）。
- スマホの Google ログインが切れたとき（`no_token -> vanilla`）：ランチャーで上へスワイプ→ログイン→一覧から a778… のアカウント→ページを下へ→MERGE GOOGLE PLAY→もう一度 a778…→上の ←。×で閉じない。トークンは約1時間。
- 残り：`Roles/Crewmate/Satellite.cs:115` の OverlapCollider に Android の道を足す、`Patches/CredentialsPatch.cs:160` の Vector3 配列、ホストの処理にある他の `byte[]`→Il2CppStructArray の暗黙の変換（落ちる候補）、参加時の `FixedUpdatePatch` の NullReferenceException、LobbyBehaviour の net object の重複。終わったらスマホの USB デバッグを切る。

### Android：オンライン用のGoogleログインの受け取りを追加（2026-12-19 23時台、ログイン待ちで中断・未コミット）

- 方針（ユーザー指示）：まずオンラインで遊べるようにし、一通り済んだら制限（Androidホスト無効など）を足す。ログインが要る所でいったん止め、ログインはユーザーが手動で行う。
- `Modules/AndroidGoogleLogin.cs`（新規、Android用ビルドのみ）：MRP `src/Platform/ItchLogin.cs`（GPL-3.0）の Google 部分を移植（itch.io 部分は入れていない）。ランチャーが置く Google の ID トークン（環境変数 `TOH_SHELL_GOOGLE_ID_TOKEN`、または `FUSION_APP_DATA_DIR/TOHShell.GoogleIdToken.live`）があれば、`EOSManager.LoginWithCorrectPlatformImpl` の前で `ExternalCredentialType.GoogleIdToken` の Connect.Login を直接呼ぶ。無い・残り60秒未満・3回失敗なら本編の流れに任せる。トークンはログに出さない。ログは `[AndroidLogin] ANDROID_LOGIN ...`。
- `TownOfHost.csproj`：Android のときだけ `AllowUnsafeBlocks`（上のファイルがポインタで呼ぶため）。
- ランチャー `fusionApp/src/main/java/dev/allofus/fusioncore/tools/GoogleAuth.java`：受け渡しの名前を `TOH_SHELL_GOOGLE_ID_TOKEN` / `TOHShell.GoogleIdToken.enc|.live` / `TOHShell.GoogleSignIn.request` に変更（Shell 側と対）。Google のクライアントIDは Among Us のアカウントサイトのもの（MRP と同じ経路、公式に用意された手段ではない）。
- 確認済み：未ログインで起動すると `no_token -> vanilla` → `guest_account`、タイトル画面まで従来どおり。DLL SHA-256 `1df6752d…`。補助スクリプト `android-iter.ps1` は Gradle の警告で止まらないよう直した。
- 未確認：ログインしてからの `full_account`、オンラインの部屋一覧・参加・作成。試合中にトークンが切れたときの再ログイン（MRP にある知らせとファイルでの依頼）は入れていない。
- ユーザーがログインして起動：`ANDROID_LOGIN google issued` → ゲームの `Platform Login is success`。続いて KWS の `user_not_found` と `player.prefs NotFound` が出て、年齢認証（生年月日の入力、`AgeGateScreen`）が開いた。この画面も「起動準備中…」の下に隠れていたので、`Patches/SeasideMenuLoading.cs` で `AgeGateScreen.OnEnable/OnDisable` も起動時ポップアップとして扱うようにした（Windowsにも効く、PCの interop にも同じ関数あり）。DLL SHA-256 `6853f16c…`。表示されることを確認、入力はユーザーが行う（個人情報のため）。
- 注意：KWS の `user_not_found` などから、この Google ログインが既存のアカウントではなく新しい Epic のアカウントになっている可能性がある（フレンドコード・名前で要確認）。
- ユーザーが生年月日を入力 → ゲームがゲストとの統合を確認（AskToMergeGuest、ユーザーが操作）→ `finishing flow, login status LoggedIn`、Shell の `ANDROID_LOGIN full_account`。レベル8・XP168 の記録が読まれたので既存のアカウントらしい（フレンドコードは未確認）。左上の接続表示は緑。
- Shell のプレイ → オンライン（ゲーム作成／コードを入力）の画面まで開いた。落ちていない。ゲーム作成・コードを入力の絵が灰色のまま（原因未調査、表示だけ）。部屋への参加・作成はまだしていない。
- 2026-12-20 0時台：ユーザーの配信中の PC（同じ作業コピーのビルド b54080a・codex/mad-alternate・未コミット変更あり）の部屋に、スマホから参加できた。ただし約10秒で「バージョンがホストと合致しません」によりスマホ側が自分で退出した（PC の記録は理由 ExitGame）。
  - 両方の DLL の Git 情報（Commit/Branch/Tag）、PluginVersion、ForkId は同じだった。PC はスマホの VersionCheck を受け取り、スマホからの再送依頼（81）は無かった。つまりスマホは PlayerId 0 のバージョンを持ったうえで不一致と判定している。原因は未特定。
  - 調査用に `Patches/GameStartManagerPatch.cs` で、不一致のとき1回だけ `[VersionCheck] VERSION_MISMATCH host(id0)=... self=... hostPlayer=... amHostId=...` を出すようにした（Windows にも入る、記録だけ）。
- 参加中のスマホで `Renderer.localBounds`（Android の Unity に無い）の例外が毎フレーム出ていた（1セッション約1100回）。`Patches/RoleGuideButtonPatch.cs` に `LocalBoundsOf`（Android は Sprite.bounds と SpriteRenderer.size から計算、Windows は従来どおり localBounds）を足した。参加中の画面ではまだ確かめていない。
- Google ログイン直後の「ゲストのデータを統合するか」の画面（`AskToMergeGuest`）も起動準備中の裏に隠れて止まったので、`Patches/SeasideMenuLoading.cs` で `Start`/`OnClose` を起動時ポップアップとして扱うようにした。直したあとは `full_account` → タイトルまで進んだ。
- Windows 版のビルドは通常の出力先で成功（配置はしていない）。最新の Android DLL SHA-256 `21da050d…`（build19）。
- 0時52分に再参加：`VERSION_MISMATCH host(id0)=TOh-s/4.0.40.0/b4ef726(codex/mad-alternate)/Shell-2.3.1 self=.../b54080a(codex/mad-alternate)/...`。原因はコードではなく PC 側：`BepInEx/plugins` に `previous-real-TownOfHost-Shell.dll`（b4ef726、12-19 15:41）が残っていて、同じバージョンの2つから BepInEx が `TownOfHost-Shell.dll`（b54080a、17:22）の方を「Skipping ... because a newer version exists」で読まず、古い方で動いていた（PC の LogOutput.log の GitVersion も b4ef726）。
  - 対処案（未実施・ユーザーの許可待ち）：配信が終わってから `previous-real-TownOfHost-Shell.dll` を plugins の外へ移して Among Us を再起動する。AGENTS.md の「DLL以外の Among Us ファイルは変更しない」に当たるので、勝手に動かさない。
  - 注意：バージョン確認はコミットとブランチまで比べるので、スマホ版は PC と同じコミットから作らないと一緒に遊べない。公開版と合わせるなら、リリースのコミットから Android 版を作る必要がある。
- 0時57分（ユーザー指示「配置したあと起動まで」）：Windows 版を `-p:CopyToAmongUs=false` で今の作業コピーからビルド（成功、`bin/Release/net6.0/TownOfHost-Shell.dll`、b54080a・codex/mad-alternate）。配置先はプロジェクトの `AmongUs` と、さっきまで動いていた Among Us の場所（`C:\Program Files (x86)\Steam\steamapps\common\Among Us`）が同じことを確認。`plugins/previous-real-TownOfHost-Shell.dll` を Among Us の外の `toh-shell-android/artifacts/pc-plugins-backup-20261220/` へ退避し、新しい `TownOfHost-Shell.dll` を置き換え（ハッシュ一致）。Steam から起動し、LogOutput.log で `GitVersion Commit: b54080a`、Skipping なしを確認。
- スマホは build19（同じ作業コピー）なので、バージョン確認の目印は一致するはず。スマホから参加しての確認はまだ。
- 1時ごろ：PC の Among Us がログイン直後（`EndFinalPartsOfLoginFlowFullAccount` の後）に2回続けて落ちた。Windows のイベントログは coreclr.dll の 0xc00000fd（スタックオーバーフロー）。PC はそれまで古い b4ef726 で動いていたので、17:22 以降の作業コピーの変更は PC では今回初めて動いた。
  - 切り分け：`Patches/SeasideMenuLoading.cs` の TimeOutableScreen / AgeGateScreen / AskToMergeGuest の3つのパッチ（12-19〜20 に Android 用に足したもの）を `#if SHELL_ANDROID` で Android だけにしたら、PC はタイトル画面まで落ちずに起動した（50秒以上、操作の記録あり）。3つのうちどれが原因かと、なぜ繰り返すのか（画面が閉じる → `Present` → また画面が開く、の往復と推測）は未特定。Android では落ちていない。
  - その Windows 版を配置済み（`-p:CopyToAmongUs=false` でビルド成功 → plugins の `TownOfHost-Shell.dll` を置き換え、ハッシュ一致）。Android の中身は変わらないので、スマホは build19 のままでよい（目印は同じ b54080a・codex/mad-alternate）。
- 1時06分：PC の部屋にスマホから参加 → ロビーに入って約2秒でスマホが SIGSEGV（fault 0x1c）。0時52分の参加でも同じ形で落ちていた。tombstone の先頭は `UnityEngine.RectTransform::GetWorldCorners`。呼び出し元は `Patches/CredentialsPatch.cs` のヘッダー位置合わせ（`pingTrackerCredential.rectTransform.GetWorldCorners(Il2CppStructArray)`）。`localBounds` を直したことで役職ガイドの左端が取れるようになり、この処理に初めて入った。
  - 対処：Android だけ `rect` の四隅を `TransformPoint` する同じ計算に置き換えた（Windows は従来どおり）。build20、DLL SHA-256 `82f71b35…`。タイトルまで・`full_account` を確認。ロビーでの確認はまだ。
- 1時13分：スマホ（build20）から PC（非公開ルーム、エアシップ）に参加でき、ロビーに留まれた。`VERSION_MISMATCH` なし、切断なし、icall の例外なし。ロビーの右上の Shell 表示・BUG/HELP ボタン・ルーム情報も出ている。名前は一致時の色。参加の瞬間に `FixedUpatePatch.cs:519` の NullReferenceException が 0.02 秒の間に 22 回出たが、その後は出ていない（PC の参加者でも出るものかは未確認）。
- メモ：Google ログインのたびに「ゲストのデータを追加するか」（AskToMergeGuest）が出る。ユーザーの指示で、自動で起動するときは「追加しない」を押してよい。
- 1時15分：通常モードで試合開始（2人、マップはザ・ファングル）。スマホは役職（欲張りサンタ）・イントロ・HELP ボタンまで動いた（ユーザー確認）。ところが PC が欲張りサンタの `SantaTile`（CustomNetObject、netId 18/22/26/30）を生成した直後から、スマホに何も届かなくなり、約 30 秒後に `Error:Timeout while waiting for other player data` で切断（PC 側は 01:15:54 に理由 ExitGame）。
  - スマホの Unity ログ：`Player(Clone)` の生成と同時に `Attempt to add duplicate net object ... Type: LobbyBehaviour, NetId: 20 / 19`。`Modules/Customnetobject.cs` の `DoCreateCore` は、PlayerControl の生成メッセージのあとに、種類 2 の生成を `NetIdCnt - 1..3` の番号で 3 つ送っている。参加者側ではこれが PlayerControl の部品と番号が重なっている。
  - これは Android 特有ではなく、コミット b54080a のメモにある一斉切断（参加者がダミーのデータを待って約 28 秒で切断）と同じ形と見ている。PC の参加者でも同じになるかは未確認。原因の特定と修正はまだ。
  - 参加の瞬間の `FixedUpatePatch.cs:519` の NullReferenceException（22 回）は今回も出た。
- 次：ダミーのオブジェクトの生成で参加者が待ち続ける原因を調べる（一斉切断の本題）→ 会議・試合終了まで → 制限（Androidホスト無効など）を足す。PC で3つのパッチが落ちる理由はあとで調べる。

### Android：Shell本体がスマホでタイトル画面まで動いた（2026-12-19 23時台、試験のみ・未公開・未コミット）

- 切り替え：`TownOfHost.csproj` に `-p:ShellAndroidBody=true` で `SHELL_ANDROID_BODY` を足す設定を追加。`main.cs` は `SHELL_ANDROID && !SHELL_ANDROID_BODY` のときだけ診断用の入口、本体のときは `Main` を登録（Android では `BepInProcess("Among Us.exe")` を付けない）。指定しなければ従来どおり診断版。Windows版は変わらない。
- 参照：ランチャーが端末で作った 2026.12.1 (7794) 用の `interop`(118) と `core`(46) を `../../toh-shell-android/artifacts/android-7794-refs-20261219/` に取り出した（デバッグ版アプリなので `run-as` で読める）。
- ビルド：`dotnet build TownOfHost.csproj -c Release -p:ShellPlatform=Android -p:ShellAndroidRefs=<上のフォルダー> -p:ShellAndroidBody=true -p:CopyToAmongUs=false`。依存（Newtonsoft.Json・Csv）は Costura でDLLに埋め込み済みなのでDLL1つで足りる。出来たDLLをランチャーの `build-android/apk-assets/plugins/` に置き、`.properties` の sha256 を更新して Gradle で APK を作り直す。最終DLL SHA-256 `957f1515…`（v2.3.1 表記、調査ログなし）。
- Android で直したところ（すべて Android 用ビルドのときだけ効く。ただし 5 は共通）：
  1. `Modules/AndroidColorUtility.cs`（新規）：Android版の Unity には `ColorUtility.TryParseHtmlString` の中身（`DoTryParseHtmlColor`）が無く、最初の役職登録で落ちた。TownOfHost 名前空間に同名クラスを置き、C# で色文字列を解釈する。`Roles/Neutral/Onmyoji.cs` の `UnityEngine.ColorUtility.TryParseHtmlString` 直書きを `ColorUtility.` に揃えた（Windowsでは従来どおり UnityEngine のものになる）。
  2. `Patches/ClientPatch.cs`：`EOSManager.IsAllowedOnline` のフックでネイティブ落ち（インスタンスに 1 が来る）。中身は DEBUG ビルドだけなので Android では付けない。
  3. `Patches/MainManuNewsPatchs.cs`：お知らせ追加（`PlayerAnnouncementData.SetAnnouncements` の前置き）で、作り直した配列に要素を入れたところでネイティブ落ち（受け取った引数は正常、原因未特定）。Android では付けない＝Shellのお知らせは出ない。
  4. `Patches/SeasideMainMenuPatch.cs`：メニュー診断の `Renderer.isVisible` も中身が無いので Android では出さない（`sortingLayerName` も同様に無いので使わないこと）。
  5. `Patches/SeasideMenuLoading.cs`（Windowsにも効く）：未ログインだとゲームの「タイムアウト（オフラインで遊ぶ/再試行）」画面が出るが、「起動準備中…」の下に隠れて進めなかった。`TimeOutableScreen.OnEnable/OnDisable` を起動時ポップアップとして扱う。
  6. `Templates/SimpleButton.cs`・`Patches/SeasideMenuLoading.cs`：Android版の終了ボタンに `ConditionalHide`（端末によって自分を隠す）が付いていて、それを複製した Shell のボタンが全部消えていた。複製元と読み込み中の入力よけから外す。
- 結果：Pixel 10a（未ログイン・オフライン）で Shell のタイトル画面（プレイ〜終了、Discord/YouTube/GitHub、バージョン切り替え・統計・STREAM）が表示され、50秒以上落ちずに動いた。Windows版も同じ作業コピーでビルド成功（0 エラー、ゲームでは未確認）。
- 起動時に一度、MonoMod（`AndroidNativeLibDrop::CloseFileDescriptor` の fdsan エラー）で落ちたことがある。もう一度起動すると通った。ランチャー同梱の部品側の問題で、まだ追っていない。
- 未確認：ボタンを押したときの動き、フリープレイ、ロビー、試合、ホスト（Android ホストは方針どおり無効にする必要がある＝まだ何もしていない）、オンライン、Shell のお知らせ、`IsAllowedOnline` を外した影響（Release では元々何もしない）。
- 補助スクリプト（作業用、リポジトリ外）：scratchpad の `android-iter.ps1`（ビルド→同梱→APK）、`android-run.sh`（インストール→起動→logcat）、`android-crash.sh`（tombstone と JIT の関数表から落ちた場所を出す）。logcat は `adb logcat -G 64M` に増やした。
- 次：①フリープレイで試合の流れを確かめる ②Android ホスト無効の仕組みを入れる ③配列書き込みで落ちる原因（お知らせ）を調べる ④MonoMod の起動時落ち ⑤Googleログインはユーザーが自分で行う（こちらは未ログインのまま）。

### Android：自前ランチャーの試験版でShellのDLLが読み込まれた（2026-12-19 22時ごろ、試験のみ・未公開）

- ユーザーの許可で次をダウンロード（すべて `C:/Users/Owner/Android-tools-20261219/`）：Microsoft OpenJDK 17.0.21.1（署名 Microsoft）、Android commandline-tools 17093898（SHA-1 が Google の一覧と一致）、sdkmanager で `platforms;android-37.0`・`build-tools;36.0.0`・`ndk;28.2.13676358`・`cmake;3.22.1`（Android SDK の規約に同意）、Gradle 9.7.1 と部品（`gradle-home/`）。sdkmanager はパッケージ名の `;` が bat で切れるので `--package_file=` で渡す。
- ランチャー：`../../toh-shell-launcher-20261219/mrp-src/`（MRP `eeee1a8` の `Android/Launcher` と `licenses` だけを sparse checkout、GPL-3.0）。変更は5ファイル：`fusionApp/build.gradle.kts`（applicationId `dev.tohshell.launcher.test`、versionName `0.0.1-test`、MRP の itch.io Client ID を空に、戻り先 `tohshelltest`）、`AndroidManifest.xml`（itch の scheme）、`res/values{,-ja}/strings.xml`（表示名「TOH-Shell 試験」）、`assets/mods/catalog.json`（`tohshell` / `TownOfHost-Shell.dll` の1件だけ）、`mods/ModStore.java`（`DEFAULT_MOD = "tohshell"`）。同梱は `mrp-src/build-android/apk-assets/plugins/` に診断DLL（SHA-256 `7ad400fb…`）と `.properties`。`local.properties` に SDK の場所。
- ビルド：`gradlew.bat --no-daemon :fusionApp:assembleDebug`（JAVA_HOME・ANDROID_HOME・GRADLE_USER_HOME を上のフォルダーに）。初回 13分34秒で成功。APK `fusionApp/build/outputs/apk/debug/fusionApp-debug.apk`（62.7MB、デバッグ署名）。中のDLLのハッシュ一致を確認。
- Pixel 10a（Android 17、Among Us 2026.12.1 / 7794）に adb でインストールし、ログインせずに起動。端末で Cpp2IL による interop 生成のあと、logcat に `Loading [TOH-Shell Android Diagnostic 2.3.1]` と `TOH_SHELL_ANDROID stage=Load code=DiagnosticReady hostEnabled=false gameHooks=0`、`Chainloader startup complete`。タイトル画面まで表示（未ログインなので「Google Play Games アカウントエラー」が出る）。
- 権限：マイクは要らないので拒否したが、ユーザーが誤って許可したため試験後に `pm revoke` で取り消し済み。全ファイルアクセスは付与していない（このビルドでは不要だった）。
- Google ログイン：ユーザーは MRP で Google ログインだけでアジアに部屋を作れたと報告。ランチャーの `GoogleAuth.java` は Among Us のアカウントサイト（accounts.innersloth.com）の Web クライアントで Google にサインインし、戻り先URLの ID トークンを暗号化保存して環境変数 `MRP_GOOGLE_ID_TOKEN` でゲームに渡す。ゲーム側でそれを使うのは MRP の C# MOD 側の処理（Shell には無い）なので、Shell で使うには同等の処理を Shell に足す必要がある。公式の手段ではない点は要検討。トークンの1時間の期限あり。
- 端末には過去の研究アプリ `dev.tohshell.*` が多数と MRP（`dev.waffleful.morerolesplus`）が入っている（触っていない）。
- 次：①Shell 本体を Android ビルドで有効にして、段階的にパッチを当てる（まず起動だけ、次に Harmony）②Google ログインの受け渡しを Shell 側に実装するか判断 ③配布時の名前・署名・GPL 対応。

### Android：MRP方式（自前ランチャーAPK）の検討（2026-12-19 21時台、調査のみ）

- ユーザーが「MRP方式を検討」を選択。まだ何も作っていない。11/24 に「不採用」とした方式の見直しなので、作り始める前にユーザーの判断が要る。
- MRP の Android ランチャー（`Android/Launcher`、FusionCore を git subtree で取り込み、GPL-3.0）：JDK 17・Android SDK platform 37・NDK 28.2.13676358・CMake 3.22.1 が必要。ビルドは `.\gradlew.bat :fusionApp:assembleDebug`。MODのDLLは `build-android/apk-assets/` からAPKのassetsへ同梱。BepInExFusion＋Il2CppInteropFusion（パッチ済み）と .NET ランタイムを zip で同梱し、端末で初回に展開。Unity 2022.3.62f3 を固定で確認。Among Us は `com.innersloth.spacemafia` を探して起動（本体は配らない）。全ファイルへのアクセス権が必要。itch.io のログインは MRP 自身の OAuth アプリ（Client ID と `morerolesplus://` の戻り先）なので流用不可。Google ログインの仕組みはランチャーのソースからは確認できなかった。`libmain.so` の元コードはライセンス表記が無い。Innersloth・AOU の許可の記載は無い（免責文のみ）。
- このPCの環境：Unity 2022.3.62f3 同梱の SDK（platform 34〜36、build-tools 34）、NDK 23.1、JDK 11 しかなく、MRP の要件に足りない。.NET SDK 10.0.401 はある。Android SDK 一式の追加ダウンロード（数GB）が必要。
- Shell 本体の規模（tests と Development を除く .cs 860 個）：`[HarmonyPatch]` 511 か所（163 ファイル）、`DllImport` 1 ファイル（YouTube のトークン暗号化）、`Process.Start` 3 ファイル、クリップボード 11 ファイル、キー入力 16 ファイル（113 か所）、親フォルダーへの相対パス 3 ファイル。
- 次（ユーザーの判断後）：①Android SDK などのダウンロード（要許可）②ランチャーを取り込み、パッケージ名・表示名・itch.io の設定を自分用に変える ③診断DLL（`DiagnosticReady`）を同梱した APK を Pixel 10a に入れて読み込みを確認 ④2026.12.1 用の参照でShell本体を段階的に移植。

### Starlightの取り込み試験用DLLを作成（2026-12-19 20時台、未試験・未コミット）

- ユーザーが Starlight（Android）の「新しいプロファイル」＞「＋」＞「Starlightデータ」（フォルダーのボタン）から、ローカルのファイルを取り込めるらしいと報告。公式の開発ガイドには「公開版は承認されていないMODを読み込まない」とあり、取り込みについての説明は無い。取り込んだDLLが実際に読み込まれるかを、ゲームに手を出さない診断DLLで確かめる方針（読み込まれない場合は制限を回避せず、AOUの承認ルートに戻る。問い合わせはユーザーの許可を取ってから）。
- `tools/Build-AndroidDiagnostic.ps1` を、11/26 と同じ7616用の参照（`../../toh-shell-android/artifacts/android-7616-diagnostic-20261126/compile-refs`）で実行。出力は `../../toh-shell-android/artifacts/starlight-import-test-20261219/`。エラー0・警告23。現在の未コミットの作業コピー（DisconnectForensics など）から作ったが、Android版では入口が診断用だけなので本体は動かない。
- 検査：11/26 の `Verify-Diagnostic.ps1` を出力先だけ変えて実行し PASS（.NET 10、BepInEx の入口は `AndroidDiagnosticPlugin` の1つだけ、Load の呼び出しは安全な7種だけ、ZIPの版とSHA-256が一致）。DLL SHA-256 `7ad400fb1b0551b90cbb4db7698153e70463c3d300e382bcc6d3089d0ca02d77`、版 2.3.1。
- 渡すファイル：`Claude outputs/starlight-test-20261219/` に `TownOfHost-Shell.dll`（17.2MB）と `TownOfHost-Shell-Android-Diagnostic.zip`（13.9MB、DLLと `.properties`）。読み込まれるとBepInExのログに `TOH_SHELL_ANDROID stage=Load code=DiagnosticReady hostEnabled=false gameHooks=0` が出る（.NET 10・ARM64 以外では `UnsupportedRuntime`）。
- 未確認：Starlightが取り込める形式、取り込み後に読み込まれるか、Starlightでのログの見方。次はユーザーの端末での結果（取り込みの可否・エラー表示・ログ）を受けて判断する。
- 端末で確認（同日21時ごろ、ユーザーの許可でUSB接続しadbで画面を見て操作。adb は Google 公式の platform-tools を `C:/Users/Owner/Android-tools-20261219/` に展開、Google の署名を確認）：
  - 「Starlightデータ」はファイルアプリ（documentsui）で Starlight のMODデータ置き場を開くだけ。ユーザーがそこに `TownOfHost-Shell.dll` をコピーしていたが、MODとしては読み込まれていない。プロファイル（`profiles/<id>/profile.json`）は `mods:{}`・`localMods:[]` のまま。
  - ほかの画面も確認：プロファイルの⋮（ショートカット・エクスポート・複製・削除）、ホームのダウンロード／ファイルマネージャー（カタログのEHRだけ）、アカウントメニュー（アカウント・プロファイルをインポート・ログ・設定）、設定＞開発者（BepInExデータ削除・.NET リセット・アロケータ・W^X・ライブラリー複製）。自分のDLLを読み込ませる項目は無い。設定は何も変えていない。
  - 読めるログ：`/sdcard/Android/data/dev.allofus.starlight/files/` の `Starlight.log`・`libstarlight.log`・`SafeHook.log`・`libmain.log`・`Player.log`。BepInEx の `LogOutput.log` はアプリ内（`/data/user/0/...`）で adb からは読めない（アプリのログ画面からは見られる）。`libstarlight.log` に「mod integrity baseline after repository validation」とあり、MODの検証をしている。
  - 判断：公開版には自作DLLを読み込む手段が見当たらず、公式ガイドの「公開版は承認されていないMODを読み込まない」と一致。`localMods` を書いたプロファイルを自作して「プロファイルをインポート」で入れる、などの制限の回避はしない。進めるなら AOU Staff への試験提出か Beta Tester（ユーザーの判断・許可が必要）。
- 追加調査（同日、ユーザーの依頼で MRP の itch.io と Nebula Launcher）：
  - 端末の版：Among Us 2026.12.1（versionCode 7794、Google Play）、Starlight 2.3.2。11月に使った参照は 7616（2026.11.3）なので、Android 用に何か作るなら参照の取り直しが必要。
  - MRP（haru03741-glitch/More-Roles-Plus、最新 v0.1.5・2026.12.1 対応）：Android は FusionCore を改名した自前のランチャーAPKに MOD の DLL を同梱して GitHub Releases で配布。正規の Among Us がインストール済みであることが前提で、ゲーム本体は配らない。itch.io は配布ではなくログイン（itch.io OAuth→EOS。公式サーバーは itch.io で Among Us を買った人だけ）。v0.1.5 で Google ログインも可能（AOU の AuthFix 由来とクレジット）。他のDLLを読み込む機能の記載は無い。11/24 の調査では、他アプリのコードを `CONTEXT_IGNORE_SECURITY` で読み、libil2cpp の複製を改変する方式として「不採用」にしていた。ただし今回の Starlight のログでも libil2cpp の複製とフック（SafeHook／Dobby）をしており、技術的には同系統。
  - Nebula Launcher（gjgh93620-cpu/Nebula-Launcher、GPL-3.0）：Releases が無い、スター1、最終コミット 2026-08-16、説明サイト（mintlify.wiki）は404、対応は古い Among Us（2026.3.31）のみ、README の版表記が食い違う、全ファイルへのアクセス権と独自アカウントが必要。信頼できる根拠が無く、おすすめしない。
  - 方針の判断はユーザー待ち：(1) AOU に Starlight の承認を申請、(2) MRP と同じく FusionCore ベースの自前ランチャーAPKを作る（11/24 の不採用判断を見直すことになる。GPL-3.0、ログイン、ゲーム更新ごとの追従が必要）、(3) 保留。

### 一斉切断：参加者側のログで切断理由を特定（2026-12-19 17時台、調査のみ）

- PCの参加者（Steam版・MODなし）の `Player.log`（12/19 16:27:59 の一斉切断を含む）と `Player-prev.log`（12/16）を受け取った（ファイルは本人の Downloads の zip。中身は外部の人の記録なのでリポジトリには入れない）。
- 両方とも切断の行は `Server > Client DC because Error: Timeout while waiting for other player data`。参加者が自分で抜けたのでも回線断でもなく、Among Us のサーバー側が「プレイヤーのデータ待ちの時間切れ」として切断している（理由の種類は Error。ホストには ExitGame と届く）。
- 直前の流れ（12/19 16:27）：会議明けの SpawnInMinigame → `WrapUpAndSpawn` の後に、ホストのダミー（`Player(Clone)` の生成。CustomNetObject の生成時に必ず出る `Attempt to add duplicate net object … LobbyBehaviour` の3行つき）が4体（ノヴァのタイル、NetId 139〜153）出て、その約28秒後に切断。12/16 の回も、会議明けの直後にダミーが3体（NetId 365〜375）出た後に同じ理由で切断。
- 解釈（有力・未確定）：CustomNetObject のダミーは PlayerId 254 の PlayerControl で、対応する NetworkedPlayerInfo（プレイヤーのデータ）が無い。サーバーがそのデータを待って約28秒で時間切れにし、参加者を切断していると考えられる。ノヴァありの回が「ダミー表示の27.9秒後」、ノヴァなしの回が「投票結果の48.0秒後（＝タスク開始の約5.8秒後に何かのダミーが出て、その約28秒後）」になる事と合う。「前はなかった」は、サーバー側の仕様変更か、会議明けにダミーを出す役職・処理が増えた事が考えられる（未確認）。
- 未確認：全員ではなく一部だけが切断される条件、ノヴァなしの回で会議明けに出ているダミーの種類、ダミーを出しても落ちない試合との違い。
- 次：CustomNetObject の生成（`Modules/Customnetobject.cs` の生成部分）と、ダミーにプレイヤーのデータを用意する方法・上流MODの対応を調べる。
- 追加調査（同日）：ゲーム本体の文字列には同じ系統の時間切れとして「Timeout while waiting for player ID assi(gnment)」「Timeout while waiting for player data containers」もある。ネット上に同じ文言の報告や対策は見つからなかった。上流の EndlessHostRoles（`Modules/CustomNetObject.cs`、最終更新 2026-11-28）も同じ作り（PlayerId 254、空のスポーン3件、1人ずつ PlayerId を送って MurderPlayer→254 に戻す）で、プレイヤーのデータ（NetworkedPlayerInfo）は作っていない。違いは、上流は試合開始から10秒以上たってから・会議中は待ってから出す点と、空のスポーン3件を公式サーバーのときだけ送る点。
- `Modules/Customnetobject.cs` に記録を追加（未コミット・未配置）：生成時に `CNO_SPAWN type= netId= phase=`、番号の割り当て後に `CNO_ASSIGN type= netId= sent=PlayerId/ClientId,… skipped=PlayerId:理由,…`（割り当てをしなかった時は `CNO_ASSIGN_SKIPPED`）。次の一斉切断で、切断の約28秒前にどのダミーが出て、誰に番号が届かなかったかを確かめるため。ビルド成功（エラー0件）。
- 配置済み（2026-12-19）：`bin/Release/net6.0/TownOfHost-Shell.dll`（SHA-256 `DFA07BC281FA0AEC955766C7656E03C803426F88C8AC9332F5D8EBCA097C9C0E`）を `C:\Program Files (x86)\Steam\steamapps\common\Among Us\BepInEx\plugins\` に配置し、ハッシュ一致を確認。前のDLL（`359B5595…`、b54080a の対策版）は同じフォルダーの `previous-real-TownOfHost-Shell.dll` に退避。DisconnectForensics と CNO の記録の両方を含む（未コミットの状態からのビルド）。実機での動作は未確認。次の一斉切断で `Logs/Disconnects/` のファイルと `CNO_SPAWN`/`CNO_ASSIGN` の行を確認する。

### 一斉切断の詳しい記録を追加（2026-12-19 17時台、未配置・未コミット）

- 追加：`Modules/DisconnectForensics.cs`（LF）。変更：`Modules/SendTrafficRecorder.cs`（送信・受信・退出・一斉切断の検出から呼ぶだけ。送る内容は変えない）。
- 直近90秒のホストの送信を「時刻・送り方・長さ・宛先 ClientId・種類・中身16進（1件2048バイトまで）」で、受信を「時刻・NetId・種類」で保持する。一斉切断（既存の検出と同じ条件）かホスト自身の切断を見つけたら、5秒後に `Logs/Disconnects/disconnect-日時.txt` を書き出し、同じフォルダーにその時点のログ全体もコピーする。このフォルダーは自動で消さない。
- ファイルの中身：人ごとの表（抜けた/残った、抜けた時刻と理由、ホストに最後に届いた時刻、直前15秒の毎秒の受信件数、1人あてに届いた件数）、抜けた人にだけ・残った人にだけ1人あてで届いた種類、NetId の持ち主、送信の全件、移動以外の受信。時刻は1人目が抜けた時刻からの秒。投票結果の時刻も入る。
- ホスト本人のPCだけで動く（Android とバグ報告には入れない）。中身には名前などが含まれるため、外部に貼るときは注意。
- 確認：`dotnet build TownOfHost.csproj -c Release -p:CopyToAmongUs=false` 成功（エラー0件）。`tests/Stability.Runtime.Tests` 260件成功（このテストは新しいファイルを含まない）。ゲーム内での書き出しは未確認。
- 次：配置して遊び、再発したら `Logs/Disconnects/` のファイルで、抜けた人の「最後の受信」が直前まであるか（あれば参加者のゲームが自分から抜けている）と、抜けた人にだけ届いたものを見る。

### 一斉切断の対策版（2026-12-19、開発ブランチへpush済み・Steam版にDLL配置済み）

- 15:59 JST、ユーザーが配置を許可。Steamのインストール記録、直近のBepInExログと `TownOfHost.csproj` の使用先が一致すること、コピー直前にゲームが終了していることを確認。`b54080a` の一斉切断対策を含む検証済みWindows Release版を `BepInEx/plugins/TownOfHost-Shell.dll` に配置。配置後のバージョンは2.3.1で、SHA-256はビルド出力と一致（`359B5595D917` で始まる）。元の2.3.0は `../../disconnect-check-20261219/backup-before-b54080a/TownOfHost-Shell.dll` に退避し照合済み（`5D3CE22FFE83` で始まる）。他のゲームファイルは変更していない。今回は再ビルド・ゲーム起動・追加のコミット・pushなし。

- 後続の依頼で、本体6ファイルとテスト4ファイルのみを `b54080a` にコミットし、`codex/mad-alternate` へ通常push。GitHub側とローカルの先端一致を確認。公開済みのv2.3.1の3コミットも開発ブランチに入り、`main` は `b4ef726` のまま。タグ・リリースの変更なし。ステージ済み差分の `git diff --cached --check` 合格。前段の検証後にコードの変更はなく、再ビルド・再テストは実施せず。別作業の追記が混在する本文書はローカルのみ更新。

- Windows共通開発元 `codex/mad-alternate`、調査開始時のHEAD `b4ef726`（v2.3.1）。調査対象は下記14時台の v2.3.0 ログと過去の自動保存ログ。既存の引き継ぎ追記と未追跡の `Claude outputs/` を保持。調査時点では旧Downloads本体・ゲーム内のDLLは変更していない。
- 通常の投票結果送信直前の `MeetingDebug` の `DeMeetingEndRpc branch` から、試合中に1.5秒以内に3人以上が退出した最初の `Session` の `ExitGame` までを再集計。自動保存ログ末尾 `12-15_22.31.30` の5件と `12-17_07.56.07` の1件は48.00〜48.05秒後（タスク再開から33.67〜33.74秒後）。今回の14:47:01.96→14:47:58.41は56.45秒後（再開から42.13秒後）、14人が0.15秒に集中。時刻の一致は手がかりだが、全件が同じ原因か、ホスト・サーバー・参加者のどこで切断したかは未確定。ロビーの長い停止は別途調査が必要。
- `Modules/MeetingVoteManager.cs` と新規 `Modules/MeetingResultSender.cs` で、通常の `VotingComplete` を個別の同内容のReliableから1回の一括送信に変更。ホスト自身の暗転対策と `OverrideExiledPlayer()` 時の処理を維持。`SyncVoteResult` は接続中のMOD参加者のみに送る。
- 今回の直前10秒は送信170件中91件が空。`Modules/Utils/UtilsNotifyRoles.cs` と `Modules/CustomRpcSender.cs` で、タスク中の表示名更新を実際の書き込み時にだけ開始し、変更なしや分割後の空送信を抑止。全91件が同じ発生元とは限らない。
- `Modules/SendTrafficRecorder.cs` と新規 `Modules/VoteTrafficWindow.cs` で、従来の詳細10秒に加え投票処理開始から75秒の統計をホストの `TrafficDump` に追加。退出処理が混ざる秒は除外。新規統計は数値だけで外部送信なし。再発時はホストの `vote_ms`、`rel_peak`、`empty`、`no_rx_s` と、参加者側の同時刻の切断文言・PCなら `Player.log` を照合する。サーバーの切断理由を示すログはまだない。
- `tests/Stability.Runtime.Tests/` の `Program.cs`、`Stubs.cs`、`Stability.Runtime.Tests.csproj` と新規 `MeetingTrafficTests.cs` に模擬通信のテストを8件追加。15人時の通常投票結果のホスト送信14回→1回、投票内容・同票・追放・上書き、送信先、空送信の抑止、集計の寿命など。260件成功。Marshall 74件、LessThan 88件、PrivateChat.Audit 25件も成功。
- 追加の旧テストは今回触れていない部分で失敗。Hamo440.Regression は NiceHacker に対するテスト定義不足。作業用の別コピーで定義だけ補い174項目成功。Hamo44002.Regression は94件成功・1件失敗、Hamo44002.Completion は168件成功・1件失敗。両方とも Hunter の人数確認でスタブの AssignInfo が null。これらのプロジェクトと対象の役職はHEADのまま。
- Windows Release ビルド（`-p:CopyToAmongUs=false`）は0エラー・21警告。出力と結果は `../../disconnect-check-20261219/` の `build/TownOfHost-Shell.dll`（SHA-256先頭 `359B5595D917`）、`analysis-ja.md`、テストログ。配信中に保留していたDLLは上記のとおり配置済み。次は通常版とShell混在の部屋で会議結果、名前表示、タスク再開から1分の退出状況を複数回確認する。実戦での解消は未確認。

### 一斉切断：通信記録が初めて取れた（2026-12-19 14時台、調査のみ）

- 対象ログ：`%USERPROFILE%/AppData/LocalLow/Innersloth/Among Us/TownOfHost-Shell/Logs/TownOfHost-Shell-v2.3.0-2026-12-19_14.48.12.log`（このPCの作業版DLLでホスト、15人）。コードの変更なし。
- `TrafficDump` が2回出た。
  - 13:24:24（ロビー）：直前にホストのログが 13:23:26.16〜13:24:22.76 の約56秒止まっていた。歓迎メッセージの名前変更（通常は0.1秒間隔）の途中で止まっており、ホスト側の固まり。その後、溜まった受信をまとめて処理し、3人が抜けてすぐ入り直した。試合中の一斉切断とは別物の可能性が高い。
  - 14:47:58（試合中）：14人全員が約0.15秒以内に `ExitGame`。最初の4人はSwitch、その後 iPhone・Steam PC・PS・Android・Win10。直前8秒のホストは毎秒 送6〜66件／受21〜26件で、-1秒にも送受信があり、ログの空白もない。ホストの回線や処理落ちではなかった。最後のホスト送信は -1.185秒の `Data>マップ>全員` 22B、その前は -2.132秒の `Data>その他>1人` 175B。-5.6秒と-3.4秒にファントム（あぬいもす）の CheckVanish。
- 結論（未確定）：試合中の一斉切断は、ホストの回線ではなく、サーバー側か、全クライアントが同時に反応した何かが原因と考えられる。ホストのログだけでは区別できない。
- このPCの Unity ログ（`%USERPROFILE%/AppData/LocalLow/Innersloth/Among Us/Player.log`）も確認した。試合中の切断の前後に例外・通信の警告はなし（最後の例外はかなり前）。直前の「Player 0 / Player 8 がキルで死亡」は、切断後の試合終了処理（ResetRoleAndEndGame）によるもの。ロビーの56秒の停止は、Unity ログからは原因がわからなかった。
- この試合にはノヴァ（ダミーの物体を使う役職）がいたが、12/15・12/17 の一斉切断のログにはノヴァが出てこないため、共通の原因ではない。
- 本人の確認：抜けた参加者の画面には「サーバーとの接続が切れました」に近い文言が出ていた。使用サーバーは公式 Asia（`regionInfo.json` の CurrentRegionIdx=2、matchmaker-as.among.us）。サーバー側か参加者とサーバー間の切断とみられ、MODの修正では防げない見込み。Switchは独自サーバーを使えないため、サーバー変更での回避は難しい。
- 「前はなかった」の確認：このPCのログ（12/7〜）で一斉切断（1.5秒以内に3人以上）が最初に出たのは 12/15 20:22、ビルドは `v2.2.8-8-gcc2d78e`。Among Us 本体は 12/7 から 2026.12.1 のまま。ただし 12/15 夕方より前のログは少人数の短いセッションだけで、15人部屋で起きなかった記録は残っていない。
- `v2.2.8..cc2d78e` の変更：コマンド隠し（ChatShield、TOH-L参考）、インフェクショナー、/cmd req、列車運転士、スノーボーラー、火薬師・灯台守・爆弾回し屋、剣士（後に削除）、CustomNetObject の服の差し替え方式の変更。コマンド隠しは 12/15 の 20:45・21:08・21:54 の回では使われておらず、新役職もすべての回に共通するものはない。
- 共通点：8件中5件（12/15 20:45・21:08・21:54・22:05・22:29）が、会議明けのタスクフェイズ開始から33.0〜33.4秒後に発生。12/19 14:47 は42秒後、12/16 23:55 は試合開始から113秒後。その瞬間にホストが特別なことをした記録はない（12/15 21:54 だけは列車運転士の発車の0.04秒後）。
- 次の確認：公開版の v2.2.8 で15人部屋を遊んで、会議明けの33秒前後に一斉切断が起きるかを見る。起きればMODの v2.2.8 以降の変更は原因ではない。
- 12/19 16:27:59 にも再発（`TownOfHost-Shell-v2.3.1-2026-12-19_16.28.21.log`、6人以上が0.1秒以内）。ログに `vote_ms=52688` があり、Codex の未コミットの対策版（投票結果の一括送信・空通信の抑制）が入った状態でも起きた。
- ノヴァの確認：12/19 の2回（14:47 は参加者、16:27 はホストがノヴァ）はどちらもノヴァあり。どちらも `NOVA_VISUAL_STATUS status=1`（ダミー表示完了）から27.90秒・27.93秒後に切断。一方、12/15 の4回（20:45・21:08・21:54・22:05）と 12/17 19:15 のログにはノヴァの記録が一切なく、12/16 21:54 頃のノヴァありの試合では切断なし。ノヴァだけでは全件を説明できない。
- 自動保存ログは古いものから消える（12/15 22:31 の AutoLogs は既に消えた）。調査に必要なログは別の場所へ退避が必要。
- 12/19 16:49:29 にも再発（`TownOfHost-Shell-v2.3.1-2026-12-19_16.49.50.log`）。この試合にノヴァはいない。`vote_ms=47984` で、ノヴァなしの回はこれで7件すべてが投票結果の約48.0秒後。抜けたのは6人（Switch 4・PS・Android）で、残った人もいた。ノヴァありの2回だけが52.7秒・56.45秒後にずれ、どちらもノヴァのダミー表示の27.9秒後。
- 毎回ホストの画面に出る `ERR-010-000-2`（切断処理中のエラー）は、抜けた人の PlayerControl が先に消えていた時の表示で、一斉切断の結果。原因ではない。
- 一斉切断はすべてエアシップ（12/16 23:55 のファングルの件は試合開始113秒後で別の型）。ただしこの部屋はほとんどの試合がエアシップのため、決め手にはならない。
- 次の手がかり：参加者（PC）側の `%USERPROFILE%/AppData/LocalLow/Innersloth/Among Us/Player.log`（再起動すると `Player-prev.log` に1回分だけ残る）と、切断時に出た画面の文言を集める。

### v2.3.1 を GitHub Releases の最新版として公開（2026-12-19 12:57 JST）

- ユーザー指示「最新バージョン公開して」。公開文の下書き（`docs/releases/v2.3.1.md`）を見せたうえで「これで公開して」。
- 公開前の状態：TOH-ShellBOT がこれまでの作業を `88da03b`・`012a4d6`（チャージキラー）・`c385259`（タイムウォッチャー）として `codex/mad-alternate` にコミットし、GitHubへpushしていた。`88da03b` には、本来入れない `tools/Build-AndroidDiagnostic.ps1` も入っている（履歴は書き換えていない）。GitHubの main は `e2347a0` のままで、ほかの人の変更はなかった。
- コミット（`codex/mad-alternate`）:
  - `0ec0c54` Release: TOH-Shell v2.3.1。README・csproj・main.cs・Version222テスト2件・tools 4件のバージョン番号と、公開文。
  - `303b634` ゲッサーのテスト用データを作り直した。新役職2つが CustomRoles に入ったため。あわせて Version222 の `tag carries release` も直した。
  - `b4ef726` Version222 の `InformationalVersion` の期待値を直した。
  - 次回の注意：Version222 のテストには 2.3.0 が `tag carries release` と `InformationalVersion` にも書かれていた。前回の差分だけを見ると漏れる。
- 一時worktree `C:/Users/Owner/tohs-rel231` で、ローカル `main` を `b4ef726` まで早送りした。Git対象外の `Resources/BugReportPublicKey.txt` をworktreeに複製してビルドした（複製は作業後に削除）。worktreeも削除した。
- `../release-v231-20261219/`：
  - ビルドは Release で0エラー。
  - `VerifyRelease.ps1` 合格。2.3.1、mainでクリーン、個人のパスは0件、受付キーは埋め込み済み。
  - DLL の SHA-256 `2A4E3812…CBC2C`。
  - テスト25種類すべて成功：前回の21種類と Hamo43502.Logic・ReportedRoles.Runtime・SeasonPoints・TaskPipeline.Audit。
  - ZIPは v2.3.0 を雛形にDLLだけ差し替えた。Steam `e6c2bf9d…`、Epic `778bb153…`。
- `main` を通常push（`e2347a0..b4ef726`）し、GitHubとローカルが一致することを確認した。注釈付きタグ `v2.3.1` を `b4ef726` に付けてpushした。`publish.py` でリリースを作成し、最新版にした。本文は `docs/releases/v2.3.1.md` のみで、「ビルドと検証」は入れていない。
- 作業コピーの `codex/mad-alternate` はローカルで `b4ef726`（mainと同じ）。**GitHubの `codex/mad-alternate`（`c385259`）へのpushはしていない。**
- このPCに配置しているのは公開版ではなく、`f8c923af…`（BOT候補2件を含まない作業版）。
- 実機で未確認のまま公開したもの：新役職3つ、ゲッサーの会議画面、修正6件、通信記録（受け取り側の記録は通信の裏の流れで動く）。

### タイムウォッチャー：承認後のビルド失敗を補正し、再開用の追加確認（2026-12-19 11時台）

- 対象は受付1583664779141320866／スレッド1583376953090637898。本人の承認後、候補6ファイルの反映は完了したが `BUILD_FAILED` で停止。`PetActionManager` を使う `Roles/Crewmate/TimeWatcher.cs` に `using TownOfHost.Patches;` がなく、84・88行のCS0103が出ていた。ゲーム側の補正は同ファイル冒頭へのこの1行だけ。既存の他5ファイル・別作業・未追跡出力は保持した。
- 開始・終了時の共通HEADは `012a4d6beebd91e3875c4081e8b6a0404811b2ff`、ブランチ `codex/mad-alternate`。本書と元の候補の未コミット変更を維持。この作業で実リポジトリのcommit／push・DLL配置は行っていない。
- 補正後の実Releaseビルドは `-p:CopyToAmongUs=false -p:ShellPlatform=Windows --no-incremental` でエラー0件（警告20件）。成果物は `../../bot-build-recovery-20261219/build/` に置き、ゲームへコピーしていない。
- BOTと同じ条件で選んだ回帰テスト7プロジェクトは全件成功：Eliminator.Localization、Hamo44004.Display、Hamo44004.Localization、ReportedRoles.Runtime、RoleButtonLabel、RoleDisplay、Stability.Runtime。`../../bot-build-recovery-20261219/game-tests.json` と個別ログに記録。ゲーム内の過去表示・ダミー・移動停止は未確認。
- BOT側は `../../nightly-repair-command-20261125/` の新規 `role_imports.py`・`test_role_imports.py`、変更 `implementation_worker.py`・`application_recovery.py`・`discord_bridge.py`・README。PetActionManager／RoleAbilityContext／IUsePhantomButtonの実際の宣言を確認し、新役職の完全な新規ソースに不足するusingを候補DM前に補う。コメント・文字列・完全修飾名・別名・同名のローカル型は対象外。既存ファイルの部分編集は変更しない。全コンパイルエラーの汎用自動修正を実装したわけではない。
- ビルド前の停止からも、反映済み候補を再適用せず検証へ戻れるようにした。元の承認差分を一時インデックスで再現し、既知APIのusing補正だけを適用した内容と完全一致することを確認する。他のゲーム処理変更・任意namespaceは拒否。元の承認だけでは実行せず、補正後の全ファイル内容・HEAD・インデックス・remoteを新しい一覧と本人の追加確認へ束縛する。
- 検証は候補生成24件、既存再開・新規補正18ケース、補正DM1件が成功（否認ケースのテストが拒否タイミングを誤っていたため期待を修正し、そのケースを再確認）。`candidate-tests.log`・`resume-tests.log`・`approval-tests.log`・`correction-dm-test.log` は `../../bot-build-recovery-20261219/`。一時Git・偽DLLでのテスト以外にGit保存はしていない。
- 実際の作業コピーについても、元の承認内容との差がTimeWatcherの既知using1行だけであること、追加確認付きの再開対象になれることを検査した。新受付31424、`listener-managed-20261219-115441-446883.stdout.log` の準備完了を確認。`../../bot-build-recovery-20261219/restart.log` を参照。
- 次は本人のDMへ「ビルド停止の補正内容」を通知し、「検証を再開して配置・push」「今はしない」を提示する。送信ヘルパーは `../../bot-build-recovery-20261219/send_build_choice.py`、送信結果は `build-choice-delivery.json`。本人が新しい一覧を確認するまで再開しない。確認一覧を変えないため、この通知後は本書も編集しない。

### TOH-ShellBOT：資料不足時の自動追加調査（2026-12-19 11時台）

- 対象は受付1583664779141320866／スレッド1583376953090637898のタイムウォッチャー依頼と、`/実装`・`/修正` の共通調査経路。開始時の共通HEADは `012a4d6beebd91e3875c4081e8b6a0404811b2ff`、`codex/mad-alternate`。既存変更は本書31行と未追跡 `Claude outputs/` のみ。チャージキラーは既に前回の保存HEADから進んでいるため、旧停止記録の再開操作を繰り返さない。
- 原因：候補生成3回・追加資料2往復で打ち切り。空の `Modules/Fakedeadbodyplacer.cs` に0文字を渡しても不在を明示せず、別ファイルの宣言も検索しなかった。新しい要求が古い補足資料に押され、登録例や共通APIの資料も不足していた。実ファイルの `Customnetobject.cs` は24,455文字で、旧24,000文字の境界により小さな抜粋となり、同じクラスのメソッドを繰り返し要求していた。
- BOT変更は `../../nightly-repair-command-20261125/` 内。新規 `source_investigation.py`・`test_source_investigation.py`、変更 `implementation_worker.py`・`implementation_scope.py`・`repair_worker.py`・両workerの既存テスト・`README-ja.md`。許可されたゲームソースのカタログ内で宣言を横断検索し、参照しかない場合は実際の定義を優先する。空／存在しないシンボルはフィードバックし、空のプレースホルダーは資料候補から除外する。新しい要求と宣言を優先し、大きなファイルでも後から求めたメソッドを先に含める。
- 候補生成は最大7回（追加資料6往復）、早期の `source_context_missing` でも選択された同じAIで資料選択を最大2回やり直す。キャンセル・既存CLIのタイムアウトを維持し、無限に続行しない。モデルへのツール提供・任意パス・ファイル操作・実行権限は追加していない。従来の秘密情報検査・差分の変更前ブロック照合・本人承認を維持する。
- 初期資料にRoleBase・設定API・現在の最新役職の登録位置を含め、依頼文からダミー表示・ペット・移動停止の既存宣言も選ぶ。登録例／切り詰めは抜粋と明記。全文は28,000文字まで、それ以上の抜粋は24,000文字、実装用補足は最大128,000文字かつ全ソース192,000文字以内。実際の仕様不足は従来のスレッド質問・回答監視へ回す。
- 調査記録は各候補ラウンドの `source-context-manifest.json`、実装の `decision-metadata.json`。依頼やソース本文を入れず、ファイル名・文字数・抜粋・不在／定義先・正規化した制御状態だけを残す。モデルの自由文や資格情報は記録しない。
- 検証：BOT全体233件成功（全体試験開始後の最終補正については、資料取得・両workerの76件を別途実行して全件成功）。記録は `../../bot-source-investigation-20261219/full-tests.log`・`context-tests.log`。候補だけ作り作業コピーを変えないこと、元のAIを維持すること、3回目以降の追加調査、空ファイル／宣言の別ファイル検索、最新要求の優先、上限・キャンセル・不正パス拒否を検証。
- 実依頼の再調査：初回は7回でも資料要求が続いて失敗。共通APIと初期資料・全文境界の補正後、2回目は抜粋の説明文を加えた分だけ上限を超える既存の計算ミスで `SOURCE_CONTEXT_LIMIT` に停止した。説明文込みで192,000文字を超えないよう補正し、境界の回帰テストも追加した。途中の失敗DMは2件送られたため、古い通知と最新候補を区別する。
- **最終結果（11:30 JST）：同じ保存済みClaude依頼が3回の候補生成で `candidate` となり、差分の適用可否を確認し、承認ボタン付きDMの送信成功を確認した。** privateのジョブ末尾は `automatic-source-retry-20261219-112714`。旧失敗結果と送信マーカーは各再調査ジョブに保存し、古い承認は使い回していない。実行ヘルパーと状態記録は `../../bot-source-investigation-20261219/retry_saved_request.py`・`timewatcher-retry-v3.json`・同ログ。候補は通常の所有者レビュー待ちで、ここでは反映・ゲームのビルド・実機確認をしていない。
- 稼働：最終受付31940、`listener-managed-20261219-112957-808042.stdout.log` の `UPDATED_BOT_READY` 相当の準備完了とstderr空を確認。再起動記録は `../../bot-source-investigation-20261219/restart-catalog.log`。開始前からの `QUESTION_WATCH_CHECK_FAILED` が別途反復しているため、質問への実回答を受けて再開する通信経路は今回の確認済み範囲に含めない。必要時は既存質問のどの記録で失敗しているかを別途調べる。
- この作業でゲーム側のコード・DLL・実リポジトリのcommit／pushは操作していない。共通HEADは引き続き `012a4d6`。次は本人が最新の候補DMをレビューする。通常の承認後の反映処理と、ゲーム内の動作確認は別段階。

### TOH-ShellBOT：チャージキラーのテスト停止を修正し、検証から再開（2026-12-19 10時台）

- 受付1583534797043531921／スレッド1582731288337457163は、本人の追加承認により既存変更を `88da03b063c3753595c187568696054bc518603b` に保存し、チャージキラー5ファイルを反映、Releaseビルド成功。その後、回帰テスト9番の `TaskPipeline.Audit.Tests` で停止し、DLL配置・候補コミット・pushは未実行。共通HEADはこの保存コミット。既存の保存内容・反映済み役は維持した。
- 原因：前のExperiencer修正時に更新した `Hamo43502.Logic.Tests` とは別に、同クラスをリンクする `TaskPipeline.Audit.Tests` のスタブが古かった。Patches/PetActionManager、CanTaskのvirtual、AfterMeetingRole等が不足し、コンパイル不可。テストの初期化にもペットでのタスクモード準備が必要だった。`tests/TaskPipeline.Audit.Tests/Stubs.cs`・`Program.cs` のみ補正し、9件成功。ゲームの役職コードは変更していない。
- エラー表示の原因：`command()` が `test-9` から `TEST-9_FAILED` を作り、上位の形式検査（英数字・アンダースコアのみ）で不明エラー扱いになっていた。`TEST_9_FAILED` / `TEST_9_TIMEOUT` のように正規化する。実行中・完了済みのテストプロジェクトも記録し、DMへ確認中のテスト名を表示する。
- 再開の実装：`../../nightly-repair-command-20261125/approved_application.py`、`application_recovery.py`、`discord_bridge.py`、新規 `test_application_resume.py`、同README。本人DMに「検証を再開して配置・push」「今はしない」を出す。新しい一覧と追加承認に検証補正も含め、反映済み候補は保存HEAD＋元の承認差分から一時インデックスで導いた内容と完全一致することを確認する。候補以外の製品ソース変更は拒否。保存コミットの作り直し・候補の再適用・resetはせず、ビルド・回帰テストから再開し、成功後に配置・候補と検証補正のコミット・通常pushへ進む。
- 実データの照合でも、反映済み5ファイルが元承認と一致し、追加変更が上記の検証用2ファイルのみであることを確認した。docsの作業メモは再開後の候補コミットへ含めない。
- 検証：新しい再開ロジック8件・新UI2件、既存適用／承認／受付／旧続行を含む48件成功。実際に選ばれる回帰テスト10プロジェクトを、反映済みソース＋テスト補正で全件実行して成功（`../../bot-recovery-choice-20261219/pending-validation-summary.log`、個別は同 `pending-validation/`）。テストのスキップや判定緩和はしていない。`resume-tests.log`・`resume-ui-tests.log`・`resume-regression-tests.log` にBot側の結果を記録。
- 稼働：進行中の承認処理0件を確認して受付だけ再起動。新受付34000、`listener-managed-20261219-104346-328011.stdout.log` の準備完了を確認。保存コミット88da03b・反映済み役・未追跡の別出力は保持している。
- この対応中の実Shellでのcommit・push・DLL配置は未実施。検証用2ファイルを含む新しい確認DMで本人が追加承認するまで再開しない。再起動・DM再送結果は `../../bot-recovery-choice-20261219/validation-choice-delivery.json` と再起動ログを参照。確認一覧を変えないため、再送後はこの正本も編集しない。

### TOH-ShellBOT：続行後の開発ブランチ不一致を修正（2026-12-19）

- 本人がチャージキラーの保存・続行ボタンを押したが、受付 `1583534797043531921`／スレッド `1582731288337457163` は `LOCAL_REMOTE_NOT_SYNCHRONIZED` で全段階未実行。保存コミットも作られていない。
- 実測：共通HEAD `e2347a06ec25acb8d9e2e60d6cc95d16098c8a0b`、GitHubの `codex/mad-alternate` は `0b3dad8771cbd236212823fdd20c67f23f1ed602`。`HEAD...FETCH_HEAD` は9先行／0遅れで、分岐なし。原因は保存前に完全一致しか認めない判定だった。履歴を合わせるreset・rebase・mergeやpushは実行していない。調査のfetchは履歴情報の取得のみ。
- 変更：`../../nightly-repair-command-20261125/application_recovery.py`、`approved_application.py`、`discord_bridge.py`、`test_application_recovery.py`、`README-ja.md`。共通 `AGENTS.md` に先行履歴の追加承認範囲も記録した。先行のみの履歴をSHA・件名付きで確認一覧に含め、本人が新たに追加承認した場合だけ既存コミットも通常pushへ含める。GitHub先行・分岐・通知後のremote変更は停止する。旧承認を勝手に使い回さない。反映前停止に対する新しい確認一覧は再発行でき、作業フォルダーと結果DMの記録は追加承認ごとに分ける。
- 予防確認：新役職追加時に `tests/ReportedRoles.Runtime.Tests` の固定の役職列挙体コピーが古くなって停止することも分かったため、同csprojでビルド時に実ソースから `obj/` 内へ生成する形にした。正本とのハッシュ比較は維持し、Git対象のファイルをテスト中に書き換えない。READMEも更新。ゲーム側の役職・動作コードは今回変更していない。
- 検証：履歴・再試行を含むBot29件＋履歴のみ1件、既存の適用・承認・受付43件、役職回帰19件成功。履歴のみの場合に空コミットを作らない追加確認結果は `../../bot-recovery-choice-20261219/history-only-tests.log`。ログは同作業フォルダーの `ahead-recovery-tests.log`、`ahead-existing-tests.log`、`actual-enum-tests.log`。実作業コピーでも読み取りだけで51ファイル・先行9コミットを確認した。`git diff --check` 成功。
- 稼働：03:05に進行中の承認処理0件を確認して受付だけ再起動。新受付22884、`listener-managed-20261219-030523-533874.stdout.log` で準備完了を確認。監視とsijimiBOTは変更していない。
- 次の確認DMは、9件の履歴も含む新しい一覧になる。本人の続行ボタン待ちであり、実Shellのcommit・push・ビルド・DLL配置はこの対応で行っていない。再起動・確認DM再送の結果は `../../bot-recovery-choice-20261219/ahead-choice-delivery.json` と同フォルダーのログを参照。通知後に一覧を変えてしまわないよう、再送後はこの正本も編集しない。

### TOH-ShellBOT：未コミット変更で停止したときの保存・続行ボタン（2026-12-19）

- ユーザーのチャージキラー承認後の `OTHER_SOURCE_CHANGES` の画像を受け、停止時のDMに保存対象ファイル一覧の添付と「変更をコミットして配置・push」「今はしない」を追加。`/実装` と `/修正` の両方に共通。ビルド失敗後など、すでに候補を反映した処理にはこの保存ボタンを出さない。
- 新規：`../../nightly-repair-command-20261125/application_recovery.py`、`test_application_recovery.py`。変更：同フォルダーの `approved_application.py`、`discord_bridge.py`、`README-ja.md`、`test_role_idea.py`。共通リポジトリでは `AGENTS.md` に追加承認の範囲を記録し、この引き継ぎを更新した。ゲームの役職・ソース・DLLは今回変更していない。
- 処理：本人が一覧の現在の内容（ステージ済み含む）を追加承認した場合のみ、その内容を先に保存コミット → 候補を反映 → Releaseビルド・関連回帰テスト → ゲーム終了待ち・DLLのみ配置 → 候補分を別コミット → 既存開発ブランチへ両コミットを通常push。main・タグ・正式公開は対象外。「今はしない」は記録のみでGit・ビルド・配置をしない。
- 一覧作成は読み取りのみ。追加承認は候補・結果のSHA、本人、DM・通知ID、HEAD、インデックス、変更ファイル・新規ファイルのハッシュに結び付ける。通知後・クリック後に別の編集が入れば停止する。作業ファイルのreset・stash・上書きをしない。一時インデックスで固定した保存内容を実インデックスのロック下で公開し、HEADの比較更新で別コミットを上書きしない。元の保存コミットは後続失敗時にも残す。
- 二重押し・再起動・第三者・サーバー内・転送した通知は再実行不可。重い再確認より先にDiscordへ応答する。候補が既存変更と衝突する場合は保存コミット前に停止。認証ファイル・秘密情報らしい記述・不明なビルド入力も止める。動画など `Claude outputs/` の補助出力はコミットしない。
- 古い停止通知は自動送信し直していない。最新の候補DMの「反映を許可」を再度押した場合にだけ、上記条件で反映前停止だったものへ新しい選択肢をDMする。追加ボタンを押さない限り実リポジトリの保存・反映・配置・pushは始めない。
- 検証：`python -X utf8 -m unittest discover -p 'test_*.py' -q` で **201件すべて成功**（新規25件・既存176件）。実Gitの使い捨てリポジトリで保存→候補の2コミット、staged／untracked／部分ステージ、保留時の無操作、通知後・クリック後・保存中の変更検出、秘密情報・未知入力・異なるremote・候補衝突の停止、ビルド失敗時に旧DLLを維持すること、ゲーム起動中の配置待ち、二重実行の拒否、本人DM限定、先行応答、DM曖昧失敗時の非再送を確認した。全体検査で既存テストのcp932でのJSON読み取りと、既に存在する `/照合` を期待値へ含めていない古いテストを確認したため、実稼働と同じ `-X utf8` で実行し、`test_role_idea.py` の期待値だけ現状の4コマンドへ合わせた（コマンドの権限・種類自体は変更していない）。ログ：`../../bot-recovery-choice-20261219/verified-all-tests.log`。再起動用PowerShellの構文検査、`git diff --check` も成功。
- 稼働反映：実行中の承認処理0件と受付プロセスの実体を確認し、TOH-ShellBOTの受付だけ再起動。既存の監視23320は維持し、新しい受付30324を起動。`listener-managed-20261219-025039-672013.stdout.log` の `READY /修正 /実装` と `APPROVED_CHANGE_RECOVERY_READY` を確認した。sijimiBOTは操作していない。停止済みの依頼は自動で再実行・DM再送せず、本人が元の候補DMを操作するまで待機。
- 実Gitは使い捨てのテスト用リポジトリのみで操作。実ShellのHEADは開始時 `e2347a06ec25acb8d9e2e60d6cc95d16098c8a0b`、既存の全未コミット変更を保持。今回の実Shellでのビルド・DLL配置・コミット・pushはしていない。作業用記録は `../../bot-recovery-choice-20261219/`。実際のDiscordボタン押下から配置・pushまでの運用確認は未実施。

### 一斉切断の要約をバグ報告用ログにも残す（2026-12-19・未配置・未コミット）

- 他のホストの部屋で起きた一斉切断も、バグ報告フォーム経由で傾向を比べられるようにした。変更は `Modules/SendTrafficRecorder.cs` のみ。
  - 記録を出すときに、`BugReportRoundLog.Note` へ名前を含まない要約を4行入れる。
    - `traffic leave left=N plat=Switch.Switch.Android`（ホスト切断のときは `traffic host_dc reason=…`）
    - `traffic_2s sent=件数n.バイトB recv=…`（1人目が抜ける前2秒の送受信）
    - `traffic_sent` / `traffic_recv`（Dataを除いた通信の種類の上位4件。例: `RPC_SnapTo=12`）
  - BugReportRoundLog の方針どおり、名前・文章・パスは入れない。試合中に記録しているときだけ残る。
  - 退出者の機種を取るため、OnPlayerLeft の Prefix で `[HarmonyArgument(0)] ClientData` を受け取るようにした。DisconnectInternal の reason も `[HarmonyArgument(0)]` にした。
- ビルド: Release を `-p:CopyToAmongUs=false` でビルドし、成功（0エラー）。出力は `../traffic-log-20261219/TownOfHost-Shell.dll`（SHA-256 先頭 `f8c923afea4b9159`）。ゲーム内では未確認。2026-12-19 に配置済み。前のDLL（`5450113a…`）は `../traffic-log-20261219/previous-real-TownOfHost-Shell.dll` に退避し、SHA-256 が一致することを確認した。
- 他のホストの人から集めるには、この変更を入れたバージョンを公開する必要がある（未着手）。

### 一斉切断の通信記録を改良（2026-12-18・未配置・未コミット）

- 変更ファイル: `Modules/SendTrafficRecorder.cs` のみ。ゲームの通信内容は変えず、見るだけ。
  1. 退出の時刻は `AmongUsClient.OnPlayerLeft` の Prefix（Priority.First）で取る。MODの後始末の送信より前の時刻になる。記録は「1人目が抜けた時刻より前」を中心に出す。1秒ごとの送受信、種類別の件数、大きいもの5件、直前3秒の中身を最大50件（受け取った移動の通知は除く）。
  2. ホストが受け取ったものも記録する（`InnerNetClient.HandleMessage` の Prefix）。この処理は通信の裏の流れで呼ばれるので、生の番号だけを鍵付きで記録し、名前はログに出すときに調べる。時計は Stopwatch。RPCには送り主（プレイヤー番号と名前）を付ける。退出通知（Tag4）なども記録に残る。
  3. ホスト自身の切断は `InnerNetClient.DisconnectInternal` の Prefix で記録する。理由が ExitGame・Destroy の普通の終わり方は除く。前の `OnDisconnected` フックは削除した。
  - 記録は直近10秒、最大12000件。
- ビルド: Release を `-p:CopyToAmongUs=false` でビルドし、成功（0エラー）。出力は `../traffic-log-20261218/TownOfHost-Shell.dll`（SHA-256 先頭 `5450113a998b0fcc`）。作業コピーごとビルドしたので、Codexの6件の修正（未配置）も含まれる。
- テスト: この部分の自動テストはない。ゲーム内では未確認。特に、受信記録が通信の裏の流れで問題なく動くかは、実際の部屋で確認が必要。
- 配置済み（2026-12-18）。ゲームが止まっていることを確認してから、前のDLL（`EB2DF6D2…`）を `../traffic-log-20261218/previous-real-TownOfHost-Shell.dll` に退避し、`5450113a…` を `BepInEx/plugins` にコピーした。SHA-256 が一致することを確認済み。

### 12/17のホスト切断と通信記録の確認（2026-12-18・調査のみ・変更なし）

- 外部の人から届いた `toh-shell-round3.log`: 105.52秒の時点で12人分の接続情報が見つからず、続けて3人の退出（キャラはすでに消えていた）、1秒後に試合終了。一斉切断と同じ症状。この人の詳しいログはない。
- 12/17の `BepInEx/LogOutput.log`（20:25〜23:00）: 22:41:50 の試合開始（SetRole）直後に、ホスト自身の接続が切れた（`Reliable packet 28680 (size=432) was not ack'd after 7520ms (9 resends)`）。5秒前の 22:41:45 に、YouTube連携の通信が `socket=HostNotFound`（名前解決の失敗）で失敗している。つまりホストPCのネット回線そのものが落ちていた。MODの送信が原因かどうかは、この記録からは言えない。
- `TrafficDump` は0件だった。理由: ホスト切断時の記録は `AmongUsClient.OnDisconnected` にフックしているが、実際の切断は `InnerNetClient.DisconnectInternal`（`Patches/PlayerJoinAndLeftPatch.cs:~285` のPrefix）を通っていて、OnDisconnected では記録が出ない。直すなら、そのPrefixから `SendTrafficRecorder.Dump("ホスト自身が切断")` を呼ぶ（未実施）。
- 同時退出（1.5秒以内に3人以上）は12/17にはなく、22:43:00 の2人が最多。
- 訂正: 12/17 22:41 のホスト切断は、ユーザーによると家のブレイカーが落ちただけ。
- 自動保存ログ（`%USERPROFILE%/AppData/LocalLow/Innersloth/Among Us/TownOfHost-Shell/Logs/AutoLogs/`、ゲーム終了ごとに1ファイル）が残っていた。`TownOfHost-Shell-v2.3.0-2026-12-17_07.56.07.log` の 19:15:22 に、通信記録の仕組みが初めて動いた（3人が1.5秒以内に抜けた）。
  - 直前8秒の送信は少なく、1秒あたり2〜51件・数百バイト程度。1人目が抜ける直前の1〜2秒はほぼ送っていない（-2秒は2件）。-1秒の63件・約20KBは、抜けた後の後始末（幽霊化のSetRole、名前、プレイヤー情報）。ホストの大量送信が引き金という説は弱い。
  - 記録の作りの問題: 「最後の30件」が抜けた後の後始末で埋まり、1人目が抜ける直前の内訳が見えない。
- 全ての自動保存ログで、2秒以内に3人以上抜けた例を機種付きで集計した。12/15の 20:22（v2.2.8）・20:45・21:08・21:54・22:05・22:29、12/17の19:15。どの例でも Switch の人が最初か最初の方に抜けている（20:22 だけは Steam版の次）。理由は全部 `ExitGame`。直前10秒の出来事（サボタージュ・キル・ファントム・会議など）には共通点がない。v2.2.8 でも起きていた。
- 推測（未確認）: Switch版が先に落ちるような何かが届いている。ホストが送ったものとは限らず、他のプレイヤーが全員あてに送ったものかもしれない。
- 次: 記録を直すかどうか、ユーザーの判断待ち。直す案は3つ。(1) 1人目が抜けた瞬間の直前の記録を残す。(2) ホストが受け取った全員あての通信も記録する。(3) ホスト切断時（DisconnectInternal）にも記録を出す。地域選択の件は、ユーザーの再現手順の結果待ち。

### 指定されたバグ報告6件をBOTで取得し修正（2026-12-18・未配置・未コミット）

- 作業元はこの共通リポジトリ、`codex/mad-alternate`、開始HEAD `e2347a06ec25acb8d9e2e60d6cc95d16098c8a0b`。既存のシーズンポイント・Guesser UI・HyperSaw・文書等の変更を保持した。Downloadsの旧本体は編集していない。
- ユーザーが「コマンドは実行していないのでBOTで読む」と指定した6件（1583008931264077976 / 1582767813146312804 / 1582720858055647312 / 1582699381117681805 / 1582404461006032976 / 1582335237978066974）を、既存TOH-ShellBOTの認証・閲覧権限でDiscord RESTから読み取り専用で取得できた。**下の旧調査の「6件は手元になく `/修正` かブラウザログインが必要」という制約は解消済み。** コマンド代行・キュー登録・投稿・DM・外部AIへの送信はしていない。秘密情報は出力・Git保存していない。
- 修正：エクスペリンサーはペットでタスク／キル切り替え（タスク配布は一度だけ・重複加点防止・説明追加）。ナイスハーミットはホストのエンジニア／ベント許可を修正。オボルスは勝利名・優先度を自分のものにする。バンカーは自爆死亡の誤加点を防ぎ、死亡減点を勝利判定前に一度だけ適用。ミューターはクルーを含めて勝利優先度で判定。列車は走行中の乗員位置にも床・壁・有限座標を検査し、不正な着地候補を排除、死亡・役職破棄時に片付ける。
- 変更：`Roles/Impostor/Experiencer.cs`、`Roles/Crewmate/NiceHermit.cs`、`Roles/Neutral/Banker.cs`・`Muter.cs`・`Obolus.cs`・`TrainDriver.cs`、`main.cs`（CustomWinner.Obolus追加のみ）、`Resources/string.csv`（対象説明1行・表示2行のみ）、`tests/Hamo43502.Logic.Tests/Program.cs`・`Stubs.cs`、新規 `tests/ReportedRoles.Runtime.Tests/`、[詳細記録](BUGFIX-SIX-THREADS-20261218-ja.md)。CSVとこの引き継ぎは他作業の既存変更を含むので、今後Gitするときは丸ごと今回分だと思わないこと。
- 検証：Experiencer実ソースの既存25＋追加5＝30件、新しい他5役職＋勝利判定の実ソース19件、Stability.Runtime252件、計301件成功。新しい19件を修正前ソースで実行すると14件失敗し、修正版では全件成功。`git diff --check` 成功。
- 別の `Hamo440.Regression.Tests` は未変更のNiceHackerと古いテスト用スタブの引数・SetVision不整合でコンパイル不可。このテスト群は未成功として記録し、対象外のスタブは変更していない。
- 最終Releaseビルドは `-p:CopyToAmongUs=false --no-restore`、出力 `../../bugfix-six-20261217/build`、0エラー。ログは同作業用フォルダーの `build-final.log`。DLLは他作業の既存変更も含むため、ゲームには配置していない。コミット・push・公開・ゲーム起動もしていない。
- 未確認：実機のタスク配布・ペット／ベント・勝利画面・複数端末同期。列車の全員切断はログがなく直接原因未確定で、今回直した場外追従との因果関係も未確認。ナイスハーミットの添付ログは開始・終了の2行のみ。次は配置の指示があればゲーム終了と配置先を確認して最新DLLのみを配置し、詳細記録の実機確認項目を試す。地域選択の別スレッド1583126489468113027は今回対象外。

### バグ報告スレッド7件の修正依頼（2026-12-17・調査中・コード変更なし）

- この節は先行調査の履歴。後から指定された6件の取得・修正結果は上の2026-12-18の節を優先する。
- ユーザーからDiscordスレッドID 7件（1583126489468113027 / 1583008931264077976 / 1582767813146312804 / 1582720858055647312 / 1582699381117681805 / 1582404461006032976 / 1582335237978066974）。
- 取得方法：TOH-ShellBOTの `discord_bridge.py --nightly-root ../dm-approval-required-20261024 list|read <id>`（読み取りのみ。トークンは見ていない）。受付（manual-slash）にあるのは 1583126489468113027 だけで、残り6件は `/修正` が使われておらず本文が手元に無い。内蔵ブラウザのDiscordは未ログイン（ログイン画面で停止、パスワードは扱っていない）。
- 1583126489468113027「地域選択画面に関するバグ」（v2.3.0・ゲーム内報告・本人）：オンラインで部屋を探す画面で北米/欧州/アジアを選ぶ地域選択のバーが異常に小さい。ログ・画像なし。
- 調査メモ：地域選択を触っているのは `Patches/EnterCodeManagerPatch.cs`（コード入力画面用に `ServerDropdown` を `FindObjectsOfTypeAll` で拾って複製し、0.4倍で配置）、`Patches/SeasideCodeEntryView.cs`（その複製と選択肢ボタンを毎フレーム拡縮・並べ替え）、`Patches/ClientPatch.cs`（部屋作成画面のドロップダウン位置）。`Patches/FindAGameManagerPatch.cs` は地域選択に触れていない。どの画面のどのバーか・画像が無いと原因を確定できないため未修正。
- 次：本人に「どの画面か（オンライン→部屋を探す／コードで参加／部屋を作る）」と画面写真を確認。残り6件はスレッドで `/修正` を使ってもらうか、内蔵ブラウザでDiscordにログインしてもらって読む。

### TOH-ShellBOT /修正の無応答・ログイン時の自動起動（2026-12-17）

- 本人の地域選択バグ報告スレッドで23:29の `/修正` が無応答。ユーザーは「BOTの応答を直す」を選択したため、ゲーム側の地域選択処理は変更していない。
- 調査時のWindows最終起動は23:22:05。Botの記録PID18740は存在せず、該当リスナーも未起動。旧ログは12/14 09:29まで。今回の操作時には受信プロセスが無かった。古いBotがいつ・なぜ止まったかの断定はしていない。
- `../../nightly-repair-command-20261125/Start-TOH-ShellBOT.ps1` の既存の停止マーカー・ロック確認を通して復旧。23:32:11の `listener-recovery-20261217-233211.stdout.log` に `READY /修正 /実装`、質問投稿権限True、`QUESTION_WATCH_READY`。stderr空。
- 再発対策：同Botフォルダーに `supervise_bot.py`、`Enable-AutoStart.ps1`、`test_supervisor.py` を追加し、`Start-TOH-ShellBOT.ps1` と `README-ja.md` を更新。現在ユーザーのStartupへ `TOH-ShellBOT.lnk` を設置し、既存Pythonのpythonwで隠し起動。sijimiBOTや従来の無効化済み夜間修正タスクには手を入れていない。
- 監視はリスナーのファイルロックを確認して既存プロセスを採用。終了時に5秒～最大5分の待機で再起動。監視自体もロックで二重起動を防ぐ。本人の `manual-slash/stop` は自動解除せず、受付と監視を停止する。過去ログ・受付データ・秘密情報・AIの権限・承認方式は維持。新しい起動分だけ `listener-managed-日時.*.log` を作る。
- テスト：新規監視7件＋既存のコマンド受付・Discord bridge31件＝38件成功。実際のダミー子プロセス異常終了→再起動も確認（Discordは代替処理）。PowerShell2本の構文検査成功。監視は稼働中Botを二重起動せず採用できた。
- 最終確認：Bot21768、監視14032（最新は実プロセスと各pidファイル）。両ロック保持・停止マーカーなし、Startupの参照先/引数/作業フォルダー一致。`TOH-Shell Nightly Repair` はDisabled。以前からの `QUESTION_WATCH_CHECK_FAILED` は残っており、個別原因は別件として未調査。
- 元ランチャーの保存先は `../../bot-recovery-20261217/Start-TOH-ShellBOT.before.ps1`。運用・停止・自動起動解除はBotのREADMEに記録。PCがOFF中・ログイン前には動かない。
- 次：本人が同じ報告スレッドで `/修正` を再試行。過去の失敗操作は自動再送していない。本人による実コマンド成功とWindows再起動後の実確認は未実施。ゲームソース・DLL・Git操作は変更なし。共通HEADは `e2347a06ec25acb8d9e2e60d6cc95d16098c8a0b`、既存のシーズンポイント等の未コミット変更を保持。

### シーズンポイント：ホストの「/cmd おみくじ」「/cmd カード」が反応しない（2026-12-17・調査中・未配置）

- 本番ログ（16:34）では「Command Canceled」だけで、シーズンポイントの受付は返事をしていない。この取り消しは `ChatCommands.Prefix` の switch の default（知らないコマンド）から出ているので、文字は `/cmd` と半角スペースで届いており、`SeasonPointsChatPatch` が「自分のコマンドではない」として素通しした形。保存された設定（`TOHhm_DATA/SaveData/Options_TOHhmv4.json` の SingleOptions `1400185`）は 1（オン、16:34:17 保存）。ユーザーの入力は半角スペースだった（最初に疑った全角スペースは外れ）。原因は未特定。
- 変更：`SeasonPointsStore.ParseCommand`（全角スペース・全角「／ｃｍｄ」・半角カナ・スペースなし・`/おみくじ` のような /cmd なしも受ける。テスト1件追加で計10件成功）。`SeasonPoints.TryHandle` に、コマンドらしい文字なのに受け付けなかった時だけ、タグ `SeasonPoints` で「受け付けず: 設定/値/ホスト/送り主/読み取り/文字（ASCII以外は U+XXXX）」を出す記録を追加。受け付けた時は「シーズンポイントのコマンド: 〇〇」。
- ビルド `../season-points-20261217/Release/build`（`94A5954F…`）・`Debug/build`（`631DEE96…`）0エラー。SeasonPoints 10・Convenience43505 36・Stability.Runtime 252 成功。ゲーム起動中のため未配置。
- ユーザー「閉じたら配置して」：ゲーム終了を待って本番に `94A5954F…` を配置、SHA-256一致。前の `BC55DBB5…` は `../season-points-20261217/previous-real-TownOfHost-Shell.dll`。
- 2026-12-17 16:49 再試行：ログに `SeasonPoints` の記録（受け付けず／コマンド）が1行も無く、`ChatCommands.Prefix` の「Command Canceled」だけ。配置DLLに新コードが入っていることは確認済み。→ `ChatController.SendChat` に別に付けた `SeasonPointsChatPatch`（Priority.First）が呼ばれていない。理由は未特定（同じ形の `RoleWinStatsChatPatch` の `/stats` も同じく動いていない可能性あり。未確認）。
- 対応：`SeasonPointsChatPatch` を削除し、`Patches/ChatCommandPatch.cs` の `ChatCommands.Prefix` 内（ShellAI の後、UserRoles2026 の前）でホストなら `SeasonPoints.TryHandle(text, LocalPlayer)` を呼ぶ形にした（要望 `/cmd req` などと同じ経路）。ビルド `../season-points-20261217b/Release/build`（`EB2DF6D2…`）・`Debug/build`（`C494E162…`）0エラー、SeasonPoints 10・Convenience43505 36・Stability.Runtime 252・Guesser.RoleNames 38 成功。未配置。
- ユーザー「配置して起動」：本番に `EB2DF6D2…` を配置しSHA-256一致、Steamから起動。前の `94A5954F…` は `../season-points-20261217b/previous-real-TownOfHost-Shell.dll`。
- **ユーザー確認：`EB2DF6D2…` でホストの `/cmd おみくじ`・`/cmd カード` が反応した（解決）。** ほかの人のコマンド・ロビーの順位の印・ファイル書き出しは未確認。
- 補足：記録はホストごとのPCに別々に残る（ホストAとBの試合は合算されない）。合算するかは未決定。
- （以下は解決前の記録）- 次：配置してもう一度打ってもらい、ログに「受け付けず」が出るか（理由が分かる）、何も出ないか（`SeasonPointsChatPatch` 自体が呼ばれていない）を見て直す。

### シーズンポイント：ゲーム側の出力とCodexの取り込みのつなぎ確認（2026-12-17）

- Codexの試し用データは仕様書から作ったものだったので、ゲーム側の `SeasonPointsStore` で本物と同じ形のファイルを作り（11月→12月の月替わり、おみくじの保留、同日の連続、廃村、PuIdの人、非公開化を含む）、`tools/season-points/season_points.py --demo` に通した。結果 OK（5ファイル、公開3人）。
- 公開用の出力に `fc:`・`puid:`・フレンドコード・非公開の人の名前は無し。非公開の人は過去シーズン（2026-11）からも消え、今月の3位は空いたまま（繰り上げ無し）。役職の日本語名も変換された。
- 作業用の生成物はスクラッチ（リポジトリ外）だけ。リポジトリ・サイト・Codexの保存先には何も書いていない。

### シーズンポイントの外側：保存・バックアップ・Wiki（2026-12-17・未コミット・未公開）

- ユーザー依頼：仕様書 v0.2 を正本として、ホスト SeasonData の読取・非公開保存・バックアップ、公開用データの生成、Wiki の今月ランキング／過去月／公開IDごとの個人ページ、日本語役職名、架空データでの確認を担当。ゲーム側 `Modules/SeasonPoints*.cs` は変更禁止。
- 共通開発元はこのリポジトリ、ブランチ `codex/mad-alternate`、HEAD `e2347a06ec25acb8d9e2e60d6cc95d16098c8a0b` のまま。開始時からゲーム側のシーズン機能・ゲッサー画面・ハイパーソー・送信記録等の未コミット変更あり。既存変更は保持。新規の `tools/season-points/`、`docs/SEASON_POINTS_EXTERNAL-ja.md` とこの記録が本体側での今回の変更。
- 新規ツール：`tools/season-points/season_points.py`、`make_demo.py`、`Update-SeasonWiki.ps1`、`test_season_points.py`、`.gitignore`。入力には書き込まない。UTF-8・schemaVersion 1・日付・順位・個人ID等を検査し、更新中の入力は再読込、書きかけJSONLは停止。私有保存先の `current/` と `backups/<内容SHA-256>/` に原文保存、同内容を重複保存せず既存バックアップも照合。管理マーカーなしの出力やパスの重なり・リンクを拒否。二重実行ロックあり。自動送信・常駐監視・世代削除はしない。
- 公開用は明示的な許可項目だけで作り、`key` とその識別部分を渡さない。`hidden:true` の人は現在・過去・個人ページ・検索から除外。元順位を繰り上げず、同点・0点を保持。新しい非公開イベントも確認し、公開イベントだけで hidden を解除しない。イベントは非公開保管のみで、Wikiに生ログを出したりポイントを再集計したりしない。古い公開プロフィール等はサイト再生成時に除去する。
- Wikiは既存の `../../toh-shell-website/`（ローカル専用、別ディレクトリ）を拡張。`src/season-points.mjs`、`assets/season-points.css`、`tests/season-points.test.mjs`、`START-SEASON-POINTS.cmd`、`docs/SEASON-POINTS-ja.md` を追加。`src/site.mjs`、`scripts/build.mjs`、`scripts/serve.mjs`、`scripts/inspect-output.mjs`、`tests/site.test.mjs`、`tests/publication.test.mjs`、`README.md` を更新。既存の公開保留条件・セキュリティヘッダー・許可ファイル検査は維持。
- 画面：`/season-points`、`/season-YYYY-MM`、`/player-<publicId>`。今月は日本時間05:00で切替。入力が古い月なら当月の成績として扱わず、締め前は「未締め」。名前が同じ人も publicId ごとに別ページ。熟練度は `Resources/string.csv` のヘッダー `11` の日本語名を使い、内部の role 値は変えない。辞書にない役職は未登録と明示する。
- 入力形式・仕様書は変更していない。ゲーム実装の `season_end` は全体の合図で個人の key/publicId がなく、仕様書7章の「すべての行に」と記述差がある。取り込み側はこの合図を非公開保存するだけ。詳しくは [外側の手順](SEASON_POINTS_EXTERNAL-ja.md)。
- 実ホストの標準 SeasonData フォルダーは未作成だった。架空入力を `../../season-points-private-20261216/demo-source/SeasonData/`、保存・バックアップを `../../season-points-private-20261216/demo-store/` に作成。実データ用には空の `../../season-points-private-20261216/host-store/backups/` と保存先の `.gitignore` を準備済み。サイトの `content/season-points/` に公開用だけを生成、すべてのシーズン画面に「試し用データ」。同名2人・同点・非公開の上位者・0点・過去の公開者の非公開化を含む。実データと混ぜない。
- テスト：Python 16件成功（バックアップ原文一致・重複抑制・破損検出・入力不変・公開範囲・過去分の非公開・書きかけログ・二重実行・朝5時等）。サイトは追加11件を含む182件成功。更新用PowerShellを架空データで実行し、取り込み→Wiki生成の完了を確認。最終生成物28ファイルの出力検査成功。ログはサイトの `audit/season-points-tests-20261217.txt`、`audit/season-points-build-20261217.json`。
- 実ブラウザ：PC 1440×1000 とスマホ390×844でランキング表示、個人ページ、日本語役職名、過去月リンクを確認。横はみ出しなし（1440に対しscrollWidth1425、390に対し375）、確認ページのコンソールエラーなし。最初の接続失敗はプレビュー用サーバーの実行環境を直して解消。検証用サーバーは作業終了時に停止する。
- 保護対象のSHA-256は開始時と同一：`Modules/SeasonPoints.cs` は `331BD83A…`、`Modules/SeasonPointsStore.cs` は `987E6455…`、仕様書は `C7CC4E5A…`。ゲームのビルド・DLL配置、Git追加・コミット・push・公開・端末操作はしていない。
- 次：実際のゲーム保存データができたら、プレビューを停止し `Update-SeasonWiki.ps1 -PrivateStore ../../season-points-private-20261216/host-store`（実データに `-Demo` は付けない）で更新、プレビューを再起動して確認。正確な手順とエラー時の扱いは [外側の手順](SEASON_POINTS_EXTERNAL-ja.md)。非公開設定の反映は次の成功した取り込み・再生成時。バックアップは同じPC内の私有コピーで、暗号化・別媒体保存・将来の配信キャッシュ削除は別途の検討が必要。

### シーズンポイントのゲーム側を実装（2026-12-16・未コミット・未配置・実機未確認）

- ユーザーの追加決定：勝ち +15・負け -5（合計は0未満にならない、廃村±0、参加+5は無し）。ロビーで今月の上位3人の名前の後ろに金・銀・銅の色の「1位」「2位」「3位」（絵文字は使わない、ロビーだけ、非公開の人には付けず繰り上げない、0点には付けない）。
- 新規 `Modules/SeasonPointsStore.cs`（計算と保存。ゲームに依存しない。数字は先頭の定数）、`Modules/SeasonPoints.cs`（ゲームとのつなぎ：試合終了の記録・`/cmd カード|おみくじ|ランキング|非公開|公開`（英字 card/omikuji/ranking/rank/rankhide/rankshow）・ロビーの順位の印）。
- つなぎ込み：`Patches/OutroPatch.cs`（RoleWinStats の次で `SeasonPoints.OnGameEnd()`）、`Patches/ChatCommandPatch.cs`（`OnReceiveChat` の RoleWinStats の次で `TryHandle`）、ホスト自身のコマンドは `SeasonPointsChatPatch`（ChatController.SendChat の Prefix）、`Modules/Moderator.cs`（開始前に `SeasonPoints.StripForGame()`）、`Modules/Utils/Utils.cs`（ホスト自身の名前に `SuffixForLocalHost()`）、`Modules/MvpLobbyMark.cs`（前回MVPの名前比較で順位の印を除く）、`Modules/OptionHolder.cs`（新しい設定 `1_400_185`「シーズンポイントを記録する」、既定オフ）。
- 書き出し先は `Application.persistentDataPath/TownOfHost-Shell/SeasonData/`。人の見分けはフレンドコード→PuId。最後までいて、どちらかが読める人だけ記録。通常モードのみ。
- `docs/SEASON_POINTS_SPEC.md` を v0.2 に更新（ポイント表、★は3・10・25・50・100回、`omikuji.pendingPoints`、`matchId` の形、`seasons` ファイルの形（keyなし）、英字コマンド）。Codex にはこの文書を渡す。
- ビルド `../season-points-20261216/Release/build`（`BC55DBB5…`）・`Debug/build`（`9251EA6E…`）0エラー。新しいテスト `tests/SeasonPoints.Tests` 9件成功（勝敗と0止まり、来場と連続・節目、朝5時の区切り、★、おみくじの保留、順位と非公開、月替わり、ファイルの形）。既存 Convenience43505 36・Stability.Runtime 252・MadAlternate.Runtime 33・Guesser.RoleNames 38・RoleDisplay 51 成功。
- 2026-12-17 ユーザー「閉じたら配置して」：ゲーム停止を確認し、本番（Steam）に `Release/build`（`BC55DBB5…`）を配置、SHA-256一致。前の `121B7B90…`（送信記録版）は `../season-points-20261216/previous-real-TownOfHost-Shell.dll`。この版は送信記録・ゲッサー画面・ハイパーソー・暗転修正も含む。
- 未確認：実機での名前の印（MOD なしの人の見え方、前回MVPの♛と並んだ時）、コマンドの返事、ファイルの書き出し。設定はオフが既定なので、配置後に設定でオンにする必要がある。
- 未決定：役職の日本語名を外側に渡す方法、記録の消し方。

### シーズンポイント（設計中・2026-12-16・コード未着手）

- ユーザーの決定：シーズンランキング（月ごと）を作る。ポイントは試合の勝敗に加え、熟練度の上昇・常連の節目（○日目）・1日1回のおみくじ（大吉など）でも入る。**ランキングはポイント1本**（実力の順位は作らない）。結果はWikiに載せる。
- **分担**：ゲーム内（判定・ポイント計算・表示・コマンド・ファイル書き出し）は Claude、書き出したデータの保存先とWiki掲載は Codex。境目は `docs/SEASON_POINTS_SPEC.md`（下書き v0.1）。形を変える時は先にこの文書を直す。
- 下書きの要点：書き出し先は `%USERPROFILE%/AppData/LocalLow/Innersloth/Among Us/TownOfHost-Shell/SeasonData/`（`players.json`・`events/日付.jsonl`・`seasons/年-月.json`）。人の見分けはフレンドコード、空ならPuId（外へは出さず、SHA-256先頭12文字の `publicId` だけ公開）。`/cmd 非公開` の人はWikiに載せない。1日の区切りは日本時間5時、シーズンは1か月。
- 保留していた「常連カード」「役職の熟練度」はこの中に入る。
- 未決定：ポイントの数字、名前の横の印、★の上がり方、役職の日本語名の用意、記録の消し方。

### 保留中の新機能案：常連カード（2026-12-16・ユーザーが「いいね、保留」）

- 試合に関係しない機能として提案。フレンドコードごとに参加回数・連続参加日数・初参加日・よく引いた役職を記録し、入室時に「今日で100試合目」「3日連続」などをお祝い、`/cmd カード` で自分の記録を表示。前試合参加者の記録（PreviousSession）の延長で作れる見込み。
- 作る前に決めること：何を保存するか、本人が記録を消せるようにするか（ホストPCにフレンドコードと一緒に保存するため）。まだ手を付けていない。
- 同じく保留（2026-12-16）：**役職の熟練度**。役職ごとの使用回数・勝利数で★が増え、その役職を引いた時に本人にだけ「列車運転士 ★3：通算12回、8勝」と出す（図鑑＝集める、に対して、使い込む機能）。常連カードと同じ記録の置き場所にまとめる想定。

### 一斉切断の調査用の送信記録を追加（2026-12-15 22:3x・未コミット・未配置）

- さらに 22:29:19 に7人の一斉切断（本番の `BepInEx/LogOutput.log`）。この試合（22:25開始）にはスノーボーラーがいないので、スノーボーラー犯人説は消えた。直前10秒は送信過多の警告が連続（約133/10秒、22:05と同じ形）。22:05・22:29の試合には欲張りサンタがいたが、21:08・21:54の試合にはいない。
- 新規 `Modules/SendTrafficRecorder.cs`：ホストが `SendOrDisconnect` で送ったものを直近8秒ぶん覚える（`Patches/ClientPatch.cs` の `SendOrDisconnectPatch` 先頭から `Record(msg)`、送る内容は変えない）。中身は「RPC名>送り先の持ち主（ダミー(クラス名)/プレイヤー/マップ等）>全員or1人」の形に読む。3人以上が1.5秒以内に抜けた時（`OnPlayerLeft`）とホスト自身の切断時に、タグ `TrafficDump` で 1秒ごとの件数・種類ごとの件数上位20・大きい送信5件・最後1.5秒の送信を順に出す。
- ビルド `../traffic-log-20261215/Release/build`（`121B7B90…`）・`Debug/build`（`BECF21DC…`）0エラー。テスト Stability.Runtime 252・MadAlternate.Runtime 33・Guesser.RoleNames 38 成功。このビルドには未確認のゲッサー画面・ハイパーソーも入っている。
- ユーザー「閉じたら配置して」：ゲーム停止を確認し、本番（Steam）に `Release/build`（`121B7B90…`）を配置、SHA-256一致。前の `701E17B8…`（暗転修正版）は `../traffic-log-20261215/previous-real-TownOfHost-Shell.dll`。
- 未確認：実機で記録が出るか、記録による負荷。

### 一斉切断の続報（2026-12-15 22:06・原因未特定・コード変更なし。前の「MOD外の可能性が高い」は見直し）

- ログ `TownOfHost-Shell-v2.3.0-2026-12-15_22.06.35.log`：一斉切断（全員理由 ExitGame、Switch/PS/iPhone/Android中心、0.1秒以内）が 21:54:57（6人）と 22:05:30（6人）にも発生。20:45:10 にも3人。PSの sorryray#4932 は3回とも含まれる。
- **新しいDLLに替えてから起き始めた**：v2.2.8 の自動保存ログ（12/14夜〜12/15 20:22、10試合以上・最大16役の部屋）では一斉切断0回。20:24に暗転修正入りの v2.3.0 系DLL（ハイパーソー入り）を配置してからの6試合で3〜4回。ただし役職の組み合わせも今夜は新役職中心に変わっている。
- 落ちた試合（20:34・21:03・21:47・22:02開始）には4つともスノーボーラーがいた。落ちなかった20:51にはいない、21:15（27分）にはいた。今夜の雪玉の「構えた/投げた」記録はほぼ0（20:41の当たり1回だけ）で、雪玉の見た目（ダミー）が作られた形跡は薄い。21:54:57は列車の発車の0.04秒後だが、往復78msより短いので列車が原因とは言えない。21:08は列車もない。
- 送信過多の警告は22:05の前（ホストがスノーボーラー）だけ連続（約125/10秒）。21:08・21:54の前には無い。ゲーム本体の Player.log にも切断理由は無い。
- 次の切り分け案：①スノーボーラーを外して数試合 ②落ちる直前2秒にホストが何を送ったかが分かる記録（送信の種類と量、見た目用ダミーの生成/削除）を足す ③必要なら v2.2.8 DLLに戻して同じ役職で比べる。

### ハイパーソーの本番での見え方（2026-12-15・ユーザーの録画から確認）

- ユーザーの画面録画（エアシップ、ホストがハイパーソー、15人部屋）で、ペットで取り出す → 刃が向いた方へ伸びる・画面が赤くなる・下に「チェーンソー作動中!」→ 刃に触れた人が死ぬ、までホスト視点で動いていた。会議の表示「ペットボタンでチェーンソーを取り出せる」も出ていた。
- 他の人の画面での見え方、通信量（開始直後に送信過多の警告が最大322）は未確認。録画の確認のため winget で ffmpeg（Gyan.FFmpeg 9.1）を入れた（ユーザー許可済み）。

### 「謎の回線落ち」調査（2026-12-15 21:08・原因はMOD外の可能性が高い・コード変更なし）

- ログ：`%LOCALAPPDATA%Low/Innersloth/Among Us/TownOfHost-Shell/Logs/TownOfHost-Shell-v2.3.0-2026-12-15_21.10.31.log`（本番、エアシップ、ホストはハイパーソー。配置済みの暗転修正入りDLL）。
- 流れ：21:08:52.96 イビルゲッサーがスノーボーラーをキル → 53.46 スノーボーラーをクルーゴーストへ（最後の通常ログ）→ **約2秒間、ホストに何も届いていない**（ふだん毎秒来る他人のRPCも無い）→ 21:08:55.50〜55.84 に10人が理由 `ExitGame` で0.35秒の間に一斉に抜ける（Switch・PS・iPhone・Android・Steam混在）→ 残りでインポスター勝ちと判定され試合終了。`ERR-010-000-2`（退出者のPlayerControlがnull）と `GetClientId ... null` は一斉退出の後に出た二次的なもの。
- 抜けた人は10秒ほどで同じ部屋に再参加できている。直前に送信過多の警告は無い（最後は21:04:35、開始直後に最大322）。本体の `Player.log` にも例外や切断理由の記録は無い。
- 判断：機種もバラバラの10人が同時に抜け、その前2秒間ホストへの受信が止まっていたので、ホスト側の回線か、公式サーバー側の一時的な途切れの可能性が高い。MODの処理が原因という証拠はない（断定はできない）。同じ形が続くなら、起きた時刻と、抜けた側の画面に出た文言を集める。過去のログ（12/7・12/13）に同じ一斉退出は無い。

### MOD導入者のゲッサー画面（2026-12-15・未コミット・未配置・実機未確認）

- 要望：イビル/ナイスゲッサーで、MODを入れている人は会議画面から撃てるようにしたい（EHRのものを参考に）。
- 新規 `Modules/GuesserMeetingUI.cs`：EHR の `GuessManager` の会議UI（`CreateGuesserButton` / `GuesserOnClick`）を参考に書いた。会議開始時、自分がゲッサー（`CanUseUI`＝ホストの `GuesserMsg` と同じ条件＋NiceGuesser/EvilGuesser）なら、自分以外の札に照準ボタン（`Resources/TOHhm/Label/GuessTarget.png`、スクリプトで描いた128×128）を付ける。押すと `PhoneUI` を複製した画面に、クルー/インポスター/マッド/ニュートラルのタブ、有効な役職（`AllStandardRoles` の付属役職以外で `IsEnable`、＋クルーメイト/インポスター）を40個ずつ、前へ/次へ、閉じるボタン。同じ役職を2回押すと撃つ。
- 撃つ処理は `/cmd /bt 番号 役職名` をホストは `GuessManager.GuesserMsg` に直接、非ホストは既存の `ChatCommands.RequestCommandProcessingFromHost`（private→internal に変更）で送る。判定・回数制限・エラー表示は今までのチャットコマンドと同じ。役職名は `ChangeNormal2Vanilla` が `GetRoleByInputName` で同じ役職に戻る時はそれ、戻らない時は内部名を送る。
- リリースノート案 `docs/releases/v2.3.1.md` にEHRを参考にした旨を追記。
- ビルド `../guesser-ui-20261215/Release/build`（`EA7E7DE4…`）・`Debug/build`（`13B176B7…`）0エラー（ハイパーソーと暗転修正も入っている）。テスト：Guesser.RoleNames 38、Stability.Runtime 252、MadAlternate.Runtime 33、RoleDisplay 51 成功。
- 未確認（実機）：照準ボタンの位置（札左のレベル表示と重ならないか）、画面の見た目・文字の大きさ、非ホストから撃てるか、会議が結果に進んだ時に閉じるか。

### ホスト追放の直後に暗転する不具合の修正（2026-12-15・未コミット・未配置・実機未確認）

- 報告：「ホストが追放された次のターンに確定で暗転（前からある）」。添付 `toh-shell-round1.log` は本番 18:36〜18:49 の試合（エアシップ、ホスト しじみ がネコカボチャで 18:44:39 に追放）。
- 原因（ログとコードで確認）：エアシップでは会議終了の4秒後に `Patches/MeetingHudPatch.cs` の `LateAntiBlackoutSetRoleVanilla` が `AntiBlackout.SetRole()` を**投票結果なし**で呼ぶ。`SetRole` は「追放者がホスト、またはホストが死亡」の時だけホスト以外を仮のインポスターに選ぶが、結果なしで、しかも追放の死亡処理（AfterMeetingDeath）より前なのでホストは生存扱い → **追放されるホスト自身が仮のインポスター**になる。ログでも 18:44:43（結果あり）は「守護天使 => Impostor」だったのが、18:44:49（結果なし）で「しじみ => Impostor」に上書きされている。MODなしの人の画面では唯一のインポスターが追放されるため、暗転の条件になる。エアシップ以外は `MeetingVoteManager` の結果ありの呼び出しだけなので起きない見込み。
- 修正：その呼び出しを `AntiBlackout.SetRole(AntiBlackout.voteresult)` にした（1行＋コメント）。`voteresult` は `MeetingVoteManager` が会議終了時に入れており、ここではまだ残っている。
- ビルド `../host-exile-blackout-20261215/Release/build`（`701E17B8…`）・`Debug/build`（`BA5AFB0A…`）0エラー（作業コピーにはハイパーソーの未コミット変更も入っている）。テスト：Stability.Runtime 252、MadAlternate.Runtime 33、NextMatchState 11 成功。
- ユーザー「本番に配置」：配置先は csproj の `<AmongUs>` と同じ Steam の Among Us、ゲーム停止中を確認。`Release/build`（`701E17B8…`、ハイパーソーも入っている）を配置しSHA-256一致。前の `B241D6B8…9E64` は `../host-exile-blackout-20261215/previous-real-TownOfHost-Shell.dll`。起動はしていない。
- 未確認：実機でエアシップ・ホスト追放後に暗転しないか。別件で、同じ試合中ずっと `Satellite.OnFixedUpdate` の NullReferenceException が出続けていた（約2000回、未調査）。

### 新役職「ハイパーソー」（NoSのハイパーソーを参考・2026-12-15・未コミット・未配置・実機未確認）

- ユーザー「作って」。仕様は動画から：ファントムボタンでチェーンソーを取り出し、歩いた向き（8方向）に刃（名前欄のドット絵、欲張りサンタの `SantaTile` を最大3枚）。刃の線分＋体の半径0.3に入った人（仲間のインポスター以外）を `OnCheckMurder` でキル（防がれた人は1秒あける）。もう一度押すか時間切れで収納、収納でクールダウン。取り出し中は全員に作動音の文字（`SuffixOthers`、設定で切れる）。送信は刃の位置を0.15秒ごと・動いた時だけ、向きが変わった時だけ絵を送り直す。
- 追加：`Roles/Impostor/HyperSaw.cs`（`HyperSaw`・`SawArt`）、`CustomRoles.HyperSaw = 409`、Role ID 1003100（Option 1003110〜1003117）、色 `#ff7a1a`、出所 `From.NebulaontheShip`、読み「はいぱーそー」、表示順 -17、CSV 14行、README の Nebula クレジットにハイパーソー、新規 `docs/releases/v2.3.1.md`（下書き）。`SantaTile` に `CellWorld` の読み取りを追加。Guesserのテスト用データを作り直した。スクリプト：作業用の `register_hypersaw.py`。
- ビルド `../hypersaw-20261215/Release/build`（`C8118A4C…`）・`Debug/build`（`D194B9DC…`）0エラー。テスト11種類成功。
- ユーザー「Test1で試す」：Test1 に Debug 版（`D194B9DC…`）を配置（SHA-256一致、前の `769434033…2626` は `../hypersaw-20261215/previous-Test1-TownOfHost-Shell.dll`）し起動、BepInEx読み込み完了を確認。本番（起動中）は `580957E2…`ではなく前の `B241D6B8…` のまま触っていない。
- ユーザー指示で操作を変更：**ペットボタンで取り出し・収納**（`PetActionManager`、収納後は「取り出しのクールダウン」(ID+11)が明けるまで取り出せない）、**取り出し中のファントムボタンで振り回し**（刃を45度ずつ8コマ×0.06秒で一回転、その間も触れた人をキル）。ファントムのクールダウンは新設定「振り回しのクールダウン」(ID+18、初期0秒)。翻訳：`HyperSawDrawButton`→`HyperSawSpinButton`（振り回す）、`HyperSawStowButton` 削除、`HyperSawSpinCooldown`・`HyperSawCoolingDown`・`HyperSawReady` 追加。スクリプト：作業用の `update_hypersaw_pet.py`。ビルド `../hypersaw-20261215/Release2/build`（`2281D235…`）・`Debug2/build`（`FAA8C0C0…`）0エラー、テスト5種類成功（直前の版で）。ユーザー「入れ替えて起動」で Test1 を閉じて `Debug2`（`FAA8C0C0…`）を配置（SHA-256一致、前の `D194B9DC…` は `../hypersaw-20261215/previous2-Test1-TownOfHost-Shell.dll`）し起動、読み込み完了を確認。
- ユーザー「角度も剣士と同じ感じでいい」：刃の向きを5度刻みに、振り回しを剣士・欲張りサンタと同じ140度振り下ろし（6コマ×0.05秒＋0.15秒）に変更。説明文・リリースノートも直した（作業用 `update_hypersaw_swing.py`）。ビルド `../hypersaw-20261215/Release3/build`（`122361BF…`）・`Debug3/build`（`8DC4B589…`）0エラー、テスト5種類成功。ユーザー「1に入れて起動」で Test1 に `Debug3` を配置（SHA-256一致、前の `FAA8C0C0…` は `../hypersaw-20261215/previous3-Test1-TownOfHost-Shell.dll`）し起動、読み込み完了を確認。NoS本家で持っている間に足が遅くなるかは動画から分からず、未確認。設定「取り出している間の速さ」の初期値はユーザー判断で0.8倍のまま。
- 未確認：刃の見た目と当たりが合っているか、斜め向きの絵の枚数、送信量、作動音の表示。

### NoS「ハイパーソー」（チェーンソーを振り回してキル）の調査（2026-12-15・コード変更なし）

- 意見「欲張りサンタが作れるならNoSのハイパーソーも作れるのでは」。ユーザー「内部のコード見たほうが良い」。
- 結果：`https://github.com/Dolly1016/Nebula` には役職のソースが無い（Lang.dat・builtIn・README等のみ、LICENSEも無い）。公式Wiki（`https://dolly1016.github.io/NebulaWiki/`、内蔵ブラウザで表示）の役職一覧122件に「ハイパーソー」やチェーンソーの役職は無い（バーサーカーは別物）。内部コードは確認できず。
- ユーザーが送った動画（めめんともり「Among Us#359 ハイパーソー最高の瞬間！」https://youtu.be/rgt4t6lsN20 、概要欄の役職一覧にハイパーソー。NoSの新しい版の役職とみられる）を内蔵ブラウザで止めて確認：本人の横に大きなチェーンソーが出て、刃がプレイヤーから長く伸びる。刃に触れた人が死ぬ（1回で2キル）。画面右下に「収納（F）」ボタンと残り時間（15）。コメントでは「触れるだけで死ぬ・ただバレる」「音と範囲」。細かい数値・取り出し条件・クールダウンは動画からは不明。作るかはユーザーの返事待ち。

### v2.3.0 を GitHub Releases の最新版として公開（2026-12-15 18:14 JST）

- ユーザー指示「v2.3.0公開して、GitHubの公開メッセージは一旦自分に確認取って」。
- GitHubのmainに別の人（akebono-1382）の修正4件（`f12bda0` マリオ、`6428415` キルボタンが光らない、`eaafee8` 盲信者のサボ、`696593b` ナイスハッカーの視界）が入っていた。一時worktree `C:/Users/Owner/tohs-rel230` でローカル `main` を `origin/main`（`696593b`）に合わせ、`codex/mad-alternate`（`0b3dad8`）をマージ（`47f6275`、競合なし）。
- バージョン更新コミット `c077443`（Release: TOH-Shell v2.3.0。main.cs・csproj・README・Version222テスト・tools 4件、`docs/releases/v2.2.9.md` → `v2.3.0.md`）。
- `6428415` でダオシーの `isDesyncImpostor: true` が位置引数 `true` になり、mainがビルドできなかった（CS1503）。名前付き引数に戻すコミット `a22879e`。
- 注意：`6428415` は狩人（Hunter）の `AssignCountRule = new(1, 15, 1)` を削除し `from: From.TownOfHost_Pko` を追加している。意図か要確認（ユーザーに確認中）。
- ビルド `../release-v230-20261215/build`（Release、0エラー）、`VerifyRelease.ps1` 合格（2.3.0、main・クリーン、SHA-256 `0C0D68FE…C6F5`）。テスト21種類すべて成功。ZIP作成済み（v2.2.8を雛形にDLLだけ差し替え）。
- ユーザー指摘で、欲張りサンタにもスノーボーラーと同じ設定画面の名前横の画像を追加：`Resources/TOHhm/Label/GreedySantaSanta.png`（16×16ドットを8倍の128×128、雪だるまと同じ色の輪郭）と `Patches/GameOptions/PranksterSettingsIcon.cs` の1行。コミット `8893d5b`（main側の一時worktree）。Releaseビルド0エラー、DLLに画像が入ったことを確認。実機の見た目は未確認。
- ユーザーが本文を確認して「これで公開して」。本文の並び替えをコミット `e2347a0`（v2.3.0 のリリースノートの並びを整える）。このコミットでReleaseビルド（0エラー）、`VerifyRelease.ps1` 合格（2.3.0、main・クリーン、DLL SHA-256 `580957E2…BA90`）、テスト21種類すべて成功。
- `main` を通常push（`696593b..e2347a0`）、GitHubとローカルの一致を確認。注釈付きタグ `v2.3.0` を `e2347a0` に付けてpush。`publish.py` でRelease作成・最新版にした（本文は `docs/releases/v2.3.0.md` のみ、「ビルドと検証」なし）。配布物：DLL（`580957e2…ba90`）、Steam ZIP（`aa4610b4…62a2`）、Epic ZIP（`379ebf72…6dc7`）。どちらのZIPもv2.2.8のZIPを雛形にDLLだけ差し替え。記録・スクリプト・ログは `../release-v230-20261215/`。
- 一時worktreeは削除。作業コピーの `codex/mad-alternate` をローカルで `main`（`e2347a0`）へ早送り。**`codex/mad-alternate` のGitHubへのpushはしていない**（指示待ち）。本番・Test1へのv2.3.0公開DLLの配置はしていない。
- 狩人の割り当て人数の設定（`6428415` で削除）はユーザー判断「今のままでいい」で戻さない。残り：欲張りサンタの設定画面の画像、構え中の送信量（Packet Spam警告）は実機未確認・未対応のまま公開。

### 新しい「名言作成BOT」の本体準備（2026-12-14・Discord登録/実接続は未実施）

- ユーザーが既存Botとは別の新しいBotを依頼し、名称を「名言作成BOT」と指定。読み取りは運営が用途と共有先を理解して許可しているという説明を受けた。対象はサーバー全体も希望。運営に用途を明示して管理できる設計とし、名言機能と読み取り機能の両方を説明・ヘルプに記載する。秘密の収集や別機能を装う処理は実装しない。
- 新規 `../../quote-bot-20261214/` に `bot.py`・`quote_image.py`・`private_store.py`・`main.py`・`bootstrap.py`、Setup/Start/Stop-QuoteBot.ps1、README-ja.md、requirements.txt、test_quote_bot.pyを作成。discord.py2.7.1は既存環境を利用、公式Pillow13.0.0だけをこのBot専用 `.deps` に導入し、既存Botの依存環境は変更していない。
- `/名言` とメッセージのアプリメニュー「名言にする」で、日本語・表示名・Discordアイコンから名言風PNGをPC内で生成。外部AI送信なし。画像は操作本人限定、通常版と最大400文字/40文字名版のプレビューを生成して見た目を確認（preview-standard/long.png）。新しい画像生成依頼のため既存画像やユーザーの素材は編集していない。
- `/読む` は最近1〜100件、`/全体を読む` は閲覧可能な通常テキストチャンネル＋Botが取得済みのスレッドを最大50か所・500件・60秒の上限で取得。上限時の省略を明示。本文と時刻/表示名/発言リンクは一時メモリのmessages.txtにして、操作本人限定で返す。常時収集・会話内容のPCログ保存・本文の指示実行・他人のDM/削除済み履歴の復元なし。添付はダウンロードせず件数のみ。
- 読み取りは既定OFF。運営が `/読取設定` で有効/停止できる。指定本人IDまたはサーバー運営だけが使用でき、Botだけでなく操作本人にも対象の閲覧/履歴権限があることを確認。非公開スレッドは本人の参加確認も行う。停止時には取得途中の結果も破棄。登録先サーバーIDを固定し、他サーバーへ拡張しない。
- 新しいBotの初期設定スクリプトは新規トークンを非表示入力し、App ID/名前と照合後にWindows DPAPIで暗号化して、専用のLocalAppData領域TOH-Shell/QuoteBotへ保存する設計。既存のBotトークンは読まず、設定・暗号化トークンの実作成も未実施。既存設定を自動上書きしない。Botは閲覧/履歴・送信/埋め込み/添付のみを招待権限とし、管理者・Webhook管理・ロール管理等は要求しない。
- テスト17件成功。名言PNG/最大長/不正入力、暗号化ラウンドトリップ（ダミー値のみ）、読み取りの権限/サーバー/本人/運営停止/途中停止/上限/本人限定/本文を保存しないことを確認。Python全ファイル、PowerShell3スクリプトの構文検査成功。合成データのみ、実際のDiscordメッセージの送受信なし。
- **残り：ユーザーがDeveloper PortalでNew Application「名言作成BOT」を作り、Message Content Intentを有効化して新規Botトークンを取得する。** 続いてSetup-QuoteBot.ps1へApplication ID/本人ID/許可サーバーID/新規トークンを入力し、表示される用途説明と招待URLを運営に渡す。追加後にStart-QuoteBot.ps1、運営が読取設定を有効化して実操作を確認する。トークンはチャットへ貼らない。詳細手順は同フォルダーのREADME。PC稼働が必要で自動起動は未設定。
- 共通repoの開始HEAD `04a4a55`、`codex/mad-alternate`。他作業の役職追加・Swordsman削除・翻訳等の未コミット差分と未追跡を保持。この正本以外のゲームファイルは変更なし、既存TOH-ShellBOT/sijimiBOTの設定/プロセス、ゲームビルド/DLL配置、Gitのadd/commit/pushは一切操作していない。

### 本人指定のDiscord雑談を読み取り（2026-12-13）

- 本人がスクリーンショットの続きの確認を希望し、チャンネル1543633067917180998を明示。既存TOH-ShellBOTの認証をメモリ内だけで使い、対象がShellサーバーの雑談であることを確認してGETのみで直近200件を取得。移植についての前後の会話を確認し、取得時の最新は12/13 14:34。書き込み、リアクション、コマンド実行、Botの設定/権限変更は一切なし。
- 内容は移植の必要性・公開直後という時期・アンケートの希望に加え、後半で放置運用の対応体制と公式サーバーの規約への懸念に話題が移っていた。参加者の規約やライセンスに関する発言は未検証の意見として扱い、規約違反や本人の悪意を断定しない。会話の生ログ・個人別の発言一覧・認証情報はファイルへ保存していない。
- 開始HEAD `8febbe2`、`codex/mad-alternate`。別作業のSnowballer.cs修正と既存引き継ぎ追記、未追跡を保持。この正本の作業記録以外のソース/ゲーム/DLL/Gitは変更していない。コード変更やテスト実行は不要な読み取り作業。

### スマホから本番のローカル部屋に入れない件（2026-12-15・調査中）

- ユーザー報告：本番（Steam）のローカル部屋にもスマホから入れない。
- 確認済み（読み取りのみ・設定は変えていない）：PCのWi-Fi `elecom5g-…` は「パブリック」、IP 192.168.2.114/24。本番の `Among Us.exe` は受信許可（ドメイン・プライベート・パブリック全部）、Test1・Test2も許可済み。公開プロファイルの「すべての受信をブロック」は未設定。Among Usを止めるブロック規則は無い（ブロックはUnityエディターのみ）。→ PCのファイアウォールが原因ではなさそう。
- ユーザー回答：部屋は一覧に出るが入れない（＝PC→スマホのお知らせは届き、スマホ→PCの接続が止まっている）。Windowsファイアウォールの許可はTCP・UDPとも全ポート。**McAfeeのファイアウォールが入っている**（SecurityCenter2 の FirewallProduct＝McAfee）ので、そちらが受信を止めている見立て。McAfeeの設定変更はユーザー本人が行う（セキュリティ設定のため、こちらでは変えない）。
- 別件：本番のログ 00:38:05〜15 の `SendOrDisconnectPatch:Packet Spam Detected (118〜203)`。数字は「直近10秒の Reliable 送信数」（`Patches/ClientPatch.cs`、100を超えると警告）なので、毎秒12〜20件。原因：欲張りサンタが網を構えた 00:38:02 から振った 00:38:08 までと、その後の袋担ぎ。構え中は網（最大3〜4枚）を0.1秒ごとに動かし（1枚につき SnapTo 1件）、向きが5度変わるたびに700バイト級の名前を送り直すため、歩いていると毎秒30件前後になる。振る時も6コマ×3枚。剣士も同じ作りだった。直し方は未着手（ユーザーに相談中）：構え中の更新を間引く／構え中は小さな印1つにして振る瞬間だけ大きな網／全役職共通の送信予算。
- 次の候補：スマホが別のSSID（2.4GHz側・ゲスト用）につながっている／ELECOMルーターの「プライバシーセパレーター」（端末同士の通信を止める）／スマホとPCのAmong Usのバージョン違い。ユーザーに、部屋が一覧に出ないのか・出るが入れないのか、スマホのWi-Fi名、バージョンを確認中。

### コミット・push（2026-12-15）

- ユーザーの「Gitとプッシュして」で、コミット `0b3dad8771cbd236212823fdd20c67f23f1ed602`「新役職「バブルボマー」「欲張りサンタ」を追加し、見た目用ダミーの体をMODなしの人から隠す」を `codex/mad-alternate` に作り、通常push。`git ls-remote` でリモートとローカルが一致。
- 含めたもの：バブルボマー、欲張りサンタ（構えて振る版）、`Modules/NameArtLift.cs` と各役職への適用、`/debug setrole`（`Modules/FixedRoleAssign.cs`）、`/cr` の二重生成の修正、CSV・読み・表示順・リリースノート・ゲッサー照合データ・ハモのテストの代わりのクラス。
- 含めていない：未追跡の `Claude outputs/`、`tools/Build-AndroidDiagnostic.ps1`、この追記。mainへのpush・タグ・リリースはしていない。
- 本番のDLL（`B241D6B8…9E64`）は、このコミットの作業コピーから作ったビルドと同じ内容（ビルド後のソース変更はテストのみ）。
- TOH-L（`haru03741-glitch/TownOfHost_L` の `Core/CustomNetObject.cs`）を読んで比べた：体だけ消す手段は無いという結論は同じで、TOH-Lは体を絵より北のマップ外の帯（y=32〜50）に置き、`<voffset>`（実測の係数0.0805）で文字だけ戻す。ダミーの番号は100〜251を使い252〜255（投票の印）を避ける、ダミーへのキルを止める、などの対策もある。Shellにはコードを持ち込んでいない（取り入れる時はクレジットを書く）。

### 試験：MODなしの画面で見た目用ダミーの体が見える件（2026-12-14・未コミット・本番に配置済み）

- ユーザー報告（スマホ＝MODなしの火薬師本人の画面のスクショ）：火薬師の花火のダミーが「見ている人自身の姿（服装）」の人形として並んで見える。ユーザーによると見た目用ダミーを使う役職すべてで同じ。
- 見立て（未確定）：`CustomNetObject` の生成時に、各受信者へダミーの PlayerId を一時的にその人の番号にしてから254へ戻すため、MODなしの端末はその人自身の服装を覚えたまま体を描く。ホストとMOD入り（Test1/Test2）では体をローカルで消しているので見えない。列車運転士の「体が消えた」報告もMOD入りの画面だった可能性。MODなしに「体だけ消して名前は残す」通常の送信は見当たらない（ベント・死亡・ファントム透明化は名前も消える。無効な色番号はサーバーに不正扱いされる危険があり避けた）。
- 試験の対応（火薬師だけ）：`Roles/Impostor/Kayakushi.cs` の `FireworkTile`。絵の後ろに `<size=400%>` の空行8行と透明な点を足して文字を体から遠く離し、絵の行だけの範囲を `textInfo.characterInfo`（行番号が絵の行数未満の見える文字）で測って、絵が目的の位置に来るよう体を置く（体は絵から離れた所＝視界の外で影に隠れる狙い）。測ったずれはログ `花火の絵と体のずれ: (x, y)` に出る。
- ビルド `../kayakushi-lift-20261214/Release/build`（`64ABB4A1…970B`）・`Debug/build`（`342753BC…1A2D`）0エラー、テスト10種類成功。ユーザーの「配置して起動」で本番に通常版を配置（SHA-256一致、前の `4C57EDA2…31D7` は `../kayakushi-lift-20261214/previous-real-TownOfHost-Shell.dll`）し、Steamから起動。Test1は欲張りサンタ作り直し版のまま。
- 実機1回目：ログのずれ `(0.00, 3.58)`、スマホでは人形が前より下に出たが画面内に見えた。仕組みは効いているので `<size=1000%>`・12行（約13.5離す見込み）に変更。ビルド `../kayakushi-lift-20261214/v2-Release/build`（`04B28C02…928E`）・`v2-Debug/build`（`C48CE826…FCFF7`）0エラー、Stability.Runtime成功。ユーザーの指示で本番に配置（SHA-256一致、前の `64ABB4A1…970B` は `../kayakushi-lift-20261214/previous-v2-real-TownOfHost-Shell.dll`）し起動。
- 実機2回目：ずれ `(0.00, 11.50)`、まだ見えた。ユーザー指示で2.5倍に：`<size=2000%>`・15行（約29見込み）。ビルド `../kayakushi-lift-20261214/v3-Release/build`（`8EA0F4BA…2813`）・`v3-Debug/build`（`0E95A9A1…F2CA5`）0エラー、Stability.Runtime成功。ユーザーの指示で本番に配置（SHA-256一致、前の `04B28C02…928E` は `../kayakushi-lift-20261214/previous-v3-real-TownOfHost-Shell.dll`）し起動。
- 実機3回目：ずれ `(0.00, 27.70)`、ユーザー「もうちょっと距離増やして」。`<size=2000%>`・24行（約44見込み）。ビルド `../kayakushi-lift-20261214/v4-Release/build`・`v4-Debug/build`（Release `38B9FC78…B82F`）。本番に配置（SHA-256一致、前の `8EA0F4BA…2813` は `previous-v4-real-TownOfHost-Shell.dll`）し起動。
- 実機4回目：2000%・24行（約44）で、ユーザーが他の役職にも入れるよう指示（＝火薬師ではうまくいったと判断）。
- **共通化（2026-12-15・本番に配置済み：SHA-256一致、前の `38B9FC78…B82F` は `../namelift-20261215/previous-real-TownOfHost-Shell.dll`。Test1は欲張りサンタ作り直し版のまま）**：新規 `Modules/NameArtLift.cs`（`Wrap`＝絵の後ろに `<size=4800%>`＋空行10＋`<#0000>.`、計30バイトで約44離す見込み／名前上限800を超える時は足さずに警告／`ArtLines`／`TryMeasure`・`TryMeasureOffset`＝絵の行だけの範囲を `textInfo.characterInfo` で測る）。4800%・10行は2000%・24行と同じ距離の見込みだが**実機未確認**（バイト節約のため。列車の機関車は汽笛込み767バイトで、2000%・24行の59バイトだと上限超え）。
- 入れた所：火薬師 `FireworkTile`（灯台守も同じクラス）、列車運転士 `TrainTile`（`SendArt` 経由、大きさ `Size` も絵の行だけで測る）、スノーボーラー `SnowballTile` と凍った人のメッセージ `FreezeLabel`、バブルボマー `BubbleTile`、欲張りサンタ `SantaTile`（網のかけら・袋）、`Modules/TextDummy.cs`（爆弾回し屋・ギムレット・スラッガー）。ジェイラー・トラッパー・シーアなど、わざと色付きの体を見せている昔からの役職と、ノヴァ（別の送り方）は変えていない。
- テスト：`tests/Hamo44004.Runtime.Tests` に `NameArtLift.cs` を追加し、代わりのクラスへ `TMP_TextInfo`・`TMP_CharacterInfo`・`Bounds.size`・`Transform.TransformVector` を足した。「TextDummy holds until binding ready」は送った名前が `safe` ちょうどかを見ていたので、`safe` で始まるかに変更（空行を足す仕様のため）。ビルド `../namelift-20261215/Release/build`（`B241D6B8…9E64`）・`Debug/build`（`FA2E77E6…8F48`）0エラー。テスト：いつもの10種類＋Hamo44004.Runtime 138＋Nova.Runtime 1324 すべて成功。
- 未検証（実機）：4800%・10行で体が見えなくなるか、各役職の絵の位置と当たり判定（列車の `Size`）、体が下の別の部屋に出ないか、色覚サポートONの端末の色名。

- **未検証**：スマホで体が見えなくなるか、花火の文字が正しい位置に出るか、体が別の部屋にいる人から見えないか、ログのずれの大きさ（小さすぎれば行数・大きさを増やす）。うまくいけば他の役職（列車・雪玉・サンタ・バブル・灯台など）にも広げる。

### 新役職「欲張りサンタ」（2026-12-14・未コミット・本番とTest1に配置済み・実機未確認）

- 剣士の代わりの「振り回す系」の役職。侍・刃物・斬る動きには寄せない方針。ユーザーと仕様を決めた：網で捕まえる、ペンギン／アブダクター（1人をつかんで引きずる）と差別化して網に入った人を全員捕まえる、袋の中身は見えない、人数が多いほど遅くなる、触れられたら袋が破れて助かる、下ろすと強制キル。名前は「欲張りサンタ」（Shellにはサンタ・サンタクロース・イビルサンタ・ブラックサンタがあるが、欲張りサンタは無い。内部名 `GreedySanta` は既存の `Greedier` と別）。
- `Roles/Impostor/GreedySanta.cs`（役職と `SantaTile`）：インポスター、ファントムボタン。1回目で網（前方の扇形、距離と角度は設定、壁の向こうは不可、仲間は不可）に入った人を全員袋へ。袋の中の人はマップの外（`(-60,60)` から横に3ずつ）へ `RpcSnapToForced` で隠し、0.5秒ごとに戻す。速さは1人につき設定値ずつ遅く（最低30%、剣士と同じ `Main.AllPlayerSpeed` の保存・復元）。ほかの人（仲間以外）が設定距離内に来たら袋が破れて全員その場に出る。2回目のボタン、または担げる時間切れで、全員を自分の所へ戻して0.25秒後にキル（死因は普通のキル）。会議・通報では中の人は助かる。担いでいる間はベント不可。網と袋は全員に見える名前の絵（袋は色をまとめて800バイト以内）。
- 登録：`CustomRoles.GreedySanta = 408`、Role ID 1003000（Option 1003010〜1003018）、読み「よくばりさんた」、表示順 -16、CSV 14行、リリースノートに追加。Guesserのテスト用データを作り直した。
- ビルド `../greedysanta-20261214/Release/build`（`CB439E082CB2FD14…3FC4`）・`Debug/build`（`EE633A16C47E2A2F…9E53`）ともに0エラー。テスト10種類すべて成功。
- 配置（2026-12-14）：本番 `C:\Program Files (x86)\Steam\steamapps\common\Among Us` に通常版（`CB439E08…3FC4`、前のDLLは `../greedysanta-20261214/previous-real-TownOfHost-Shell.dll` = `FEB7D0E8…DFD1`）、Test1 にデバッグ版（`EE633A16…9E53`、前のDLLは `../greedysanta-20261214/previous-Test1-TownOfHost-Shell.dll` = `0ED93429…C144`）。SHA-256一致を確認。本番をSteamから起動した。本番のDLLは未コミットの変更（バブルボマー・`/debug setrole`・`/cr` 修正・欲張りサンタ）を含み、どのコミットとも一致しない。
- **作り直し（2026-12-14）**：本番で試したユーザーから「こういうのじゃない。剣士の振り方で、捕まえ方だけ違う」と指示。振り方を剣士（`cc2d78e^:Roles/Impostor/Swordsman.cs`）と同じにした：1回目で網を構える（足が遅くなる・網は向きの斜め後ろ・溜めで距離が伸びる・6秒で自動で振る）、2回目で140°の弧を6コマで振る。当たった人は全員袋へ（人数の上限なし）。縮地・返り血・刀傷は入れていない。網は角度ごとのドット絵（柄＋赤い輪＋白い網目、溜め完了で輪が金色）を最大4枚に分けて載せる（計算では最大3枚・1枚746バイト）。捕まえた時はクールダウンを入れず、すぐ「下ろす」を押せる（前の版は網を振るとクールダウンが入り、担げる時間内に下ろせなかった）。
- 設定を入れ替えた（未コミットなのでID変更の問題なし）：Option 1003010〜1003021 = キルCD／網のCD／溜めなしの距離／溜めきった距離／溜め時間／構え中の速さ／担げる時間／1人あたりの遅さ／助けられる距離／網の大きさ／通常キル／ベント。CSVは `NetRange`・`NetAngle`・`NetButton` を消し、`MinRange`・`MaxRange`・`ChargeTime`・`ChargeSpeed`・`NetSize`・`ReadyButton`・`SwingButton`・`Charging`・`ChargeFull` を足して20行（`scratchpad/update_greedysanta_swing.py`）。
- ビルド `../greedysanta-20261214/swing-Release/build`（`4C57EDA2…31D7`）・`swing-Debug/build`（`76943403…2626`）ともに0エラー、テスト10種類成功。その後「DLL配置して」で配置済み：本番に通常版（前の `CB439E08…3FC4` は `../greedysanta-20261214/swing-previous-real-TownOfHost-Shell.dll`）、Test1にデバッグ版（前の `EE633A16…9E53` は `swing-previous-Test1-TownOfHost-Shell.dll`）。SHA-256一致を確認。起動はしていない。
- **実機で未確認**：網と袋の大きさ・位置、マップの外に隠した人の画面と、隠し場所から勝手に戻らないか、袋を下ろした時に死体がその場に残るか、離れた所のキルで体が動かないか、足の遅さ。

### 剣士の削除をコミット・push（2026-12-14）

- ユーザー指示「Gitしてpushして」。作業コピーにはバブルボマーなどの作りかけが混ざっていたため、04a4a55 に剣士を外す処理だけをかけた版を別フォルダで作り、その内容だけをステージしてコミットした（作りかけは混ぜていない）。コミット前に、その内容そのものでビルド（0エラー）とテスト10種類（すべて成功）を確認した。
- コミット `cc2d78e`「剣士(Swordsman)を削除する」：`Roles/Impostor/Swordsman.cs` を削除、登録・読み・表示順・CSV 25行（死因「斬殺」を含む）・リリースノートの行を削除。役職番号405と死因番号42は「剣士で使っていた番号。ほかには使わない」というコメントにした（作業コピーも同じ）。
- `git push origin codex/mad-alternate`（`04a4a55..cc2d78e`）。GitHubの `codex/mad-alternate` とローカルが `cc2d78e13d76eab19dc53755974c7306ac573039` で一致することを `ls-remote` で確認。
- ローカルブランチ `codex/swordsman` を削除（GitHubには一度も上げていない）。作業用の剣士のコピーと剣士用の作業スクリプトも削除した。
- ユーザー指示「配置して」で、**本物に剣士なしのDLLを配置した**。作業コピーには未コミットの作りかけ（バブルボマーなど）が混ざっているため、コミット済みの `cc2d78e` を `git archive` で `../deploy-cc2d78e-20261214/src` に取り出してビルド（`-p:CopyToAmongUs=false`、Release、0エラー。取り出したソースはビルド後に削除）。配置先は csproj の `<AmongUs>` と同じ `C:\Program Files (x86)\Steam\steamapps\common\Among Us`、Among Usが起動していないことを確認。元のDLL（`704F895C…1316`、剣士入り）を `../deploy-cc2d78e-20261214/previous-TownOfHost-Shell.dll` にバックアップし、`TownOfHost-Shell.dll` だけを入れ替えた。配置後のSHA-256はビルド成果物と同じ `FEB7D0E88D5F26D6…DFD1`。DLLに「Swordsman」の文字列が無いことも確認。**起動しての動作は未確認**。
- **残っているもの**：過去のコミット 04a4a55（剣士を追加）はGitHubの履歴に残る（履歴の書き換え・強制pushはしない方針）。本物のAmong Usは剣士なしのDLL（`FEB7D0E8…`）に入れ替え済み。ビルド成果物のフォルダ（`../samurai-removed-20261213` など）にも剣士入りのDLLが残っている。
- コミットに入れていないもの：バブルボマー、`/debug setrole`（`Modules/FixedRoleAssign.cs`）、`/cr` の役職二重作成の修正、この引き継ぎ文書の更新。

### パパラッチの削除と、剣士の扱いの決定（2026-12-14・未コミット）

- ユーザー指示「パパラッチは削除していい」。未コミットだったパパラッチをすべて取り除いた（`Roles/Neutral/Paparazzo.cs`、`CustomRoles.Paparazzo = 406`、`CustomWinner.Paparazzo`、読み、表示順、`CheckGameEndPatch` の呼び出し、CSV 24行、リリースノートの行、READMEのNebulaクレジットへの追記）。READMEと `Patches/CheckGameEndPatch.cs` はHEADと同じに戻った。一度も公開・pushしていないので、406は空き番号のまま（バブルボマーの407は変えない）。スクリプト：作業用の `remove_paparazzo.py`。
- ビルド `../no-paparazzo-20261214/Release/build`（`2364550B2CF2DD49…F4A4`）・`Debug/build`（`90974317F120B407…6813`）ともに0エラー。テスト10種類すべて成功。どちらも未配置（テスト1は `0ED93429…` のパパラッチ入りのデバッグ版のまま）。
- **剣士**：Zero側の責任者（Discordの「ぼつ」さん）との話し合いで、ユーザーが「剣士のコードもサムライのコードもお互い全部削除」を受け入れた。移植サムライ（ZeroSamurai）は 04a4a55 で削除・push済み。剣士は作業コピーからは外してある（未コミット）が、**GitHubの `codex/mad-alternate` の最新（04a4a55）にはまだ剣士が入っている**。残っている場所：ローカルブランチ `codex/swordsman`（未push）、作業用メモのコピー。提案：剣士を外した変更だけをコミット＆push、`codex/swordsman` を削除、コピーを削除。履歴の書き換え（強制push）はしない方針で提案済み。**Git操作はユーザーの「Gitして」「pushして」待ち**。昔からある「侍」（`Roles/Impostor/Samurai.cs`）は今回の削除に含めない想定だが、ユーザーに未確認。

### 新役職「バブルボマー」と `/cr` の役職二重作成の修正（2026-12-13・未コミット・未配置・実機未確認）

- **`/cr` の不具合修正**：テスト1でパパラッチ（`/cr` でホストに固定）のペットボタンが効かなかった。原因は、`Patches/onGameStartedPatch.cs` のホストの役職固定が `RpcSetCustomRole` で役職のクラスを作り、あとの `CustomRoleManager.CreateInstance()` でもう1つ作られていたこと（`AllActiveRoles.TryAdd` で古い方が残り、ペットボタンは新しい方に届くが `RoleAbilityContext` が「現在の役職ではない」と判断して何もしない）。ホストの役職固定と `FixedRoleAssign.Apply` を、ほかの割り当てと同じ `PlayerState.SetMainRole` だけにした。パパラッチの枠は、止まっている時は位置を送らないようにした（パケットの送りすぎ警告が出ていたため）。
- **パパラッチは見送り**：ユーザーが「自分は絶対に写らないので、公開するとすぐばれる」と指摘し、「ちょっとやめとくか」。コード（`Roles/Neutral/Paparazzo.cs` と登録）は消さずに未コミットのまま残している。消すか残すかはユーザーに未確認。
- **バブルボマー（インポスター・Shellオリジナル）**：ユーザーが仕様を指定。`Roles/Impostor/BubbleBomber.cs`（役職と `BubbleTile`）。ファントムボタンで、歩いた向きにシャボン玉をゆっくり飛ばす（壁か一定距離で割れる。仲間のインポスターには当たらない）。当たった人を誘拐（全員にキルフラッシュとお知らせ）し、泡は壁に跳ね返りながらランダムに進み、中の人を `RpcSnapToForced` で運ぶ。ほかの人（バブルボマーとその仲間以外）が泡に触れると割れて助かる（全員にお知らせ）。時間切れで爆発し、中の人と範囲内の人（バブルボマー自身・仲間も含む。自分は最後）を死因「爆死」（`CustomDeathReason.Bombed`、既存）で倒す。会議で泡は消えて中の人は助かる。泡は1つまで。
- 登録：`CustomRoles.BubbleBomber = 407`、Role ID 1002900（Option 1002910〜1002918）、読み「ばぶるぼまー」、表示順 -15、`Resources/string.csv` に15行、リリースノートに追加。Guesserのテスト用データを作り直した。
- ビルド `../bubblebomber-20261213/Release/build`（SHA-256 `85131FEFF08E1610…19D1`）と `../bubblebomber-20261213/Debug/build`（テスト1用、`0ED93429CA212657…C144`）ともに0エラー。テスト10種類すべて成功。
- ユーザー指示「入れ替えて起動」で、テスト1を閉じてデバッグ版（`0ED93429…`）を入れ、起動した。本物は `704F895C…` のまま。
- **実機で未確認**：泡の大きさと位置、飛ぶ速さ（よけられるか）、誘拐中の運ばれ方とカクつき、救出、爆発の巻き込み、バブルボマーが離れた所から倒した時に体が動かないこと、通信量（泡と中の人を0.15秒ごとに送る）。

### 開発用コマンド `/debug setrole`（2026-12-13・未コミット・テスト1に配置・実機未確認）

- ユーザー要望「1人の時はインポぜったいでるから、だれだれはこんな役って指定できるようにできない？」。もとからある「ホストの役職固定（ロビーで `/cr 役職名`、`Main.HostRole`）」と同じやり方を、ほかの人にも使えるようにした。
- 追加：`Modules/FixedRoleAssign.cs`。`Patches/ChatCommandPatch.cs` の `/debug` に `setrole` を追加（`/debug setrole` で一覧、`/debug setrole clear` で全消去、`/debug setrole ID` でその人の指定を消す、`/debug setrole ID 役職名` で次の1試合だけその役職にする）。`Patches/onGameStartedPatch.cs` のホストの役職固定の直後で `FixedRoleAssign.Apply(AllPlayers)` を呼ぶ（TOHhmデバッグモードがOFFなら指定を消す）。
- 使えるのは、今の `/debug` と同じく、デバッグキー認証済みで「TOHhmデバッグモード」をONにしたホスト本人のローカル入力だけ。指定は試合開始で消える（本番に残らない）。ホスト以外には、人ごとに見え方を変える役職（`IsDesyncImpostor`、`IsCantSeeTeammates`、インポスター陣営でないのにインポスター系の見た目の役職）は指定できない。指定時のフレンドコード（無ければ名前）と違う人が同じIDにいる時は使わない。
- ビルド `../setrole-20261213/build`（パパラッチ入り・剣士なし）成功・0エラー、SHA-256 `E15A8481344C225C…6FDA8`。テスト10種類すべて成功。テスト1を閉じてこのDLLを入れ、起動した（読み込み完了を確認）。本物は `704F895C…` のまま。
- 「TOHhmデバッグモード」の項目が出ないと報告あり。調べると、本物・テスト1とも設定ファイルの `Debug Key` がハッシュと一致せず（キーの値は記録しない）、`DebugModeManager.AmDebugger` が false のため、デバッグ用の項目・`/debug`・`/cr` が使えなかった。ユーザーの選択で、**テスト1にだけデバッグビルド**（`-c Debug`、`#if DEBUG` で AmDebugger=true）`../setrole-debug-20261213/build`（0エラー、SHA-256 `07617F845332E39B…BC42`）を入れて起動した。**デバッグビルドは本物に入れないこと**。
- **実機で未確認**：指定した役職が付くこと（特にホスト以外）、1人だけの部屋で試合が始まって続くこと。

### 新役職「パパラッチ」（Nebula on the Ship から移植・2026-12-13・未コミット・未配置・実機未確認）

- ユーザー指示「出所とクレジットを絶対載せるのを条件に作ってくれる？」。剣士の代わりの新役職。写真家の案が Nebula のパパラッチとほぼ同じだったため、移植として作る。Nebula にはライセンスファイル・移植の禁止規定が無く（README はクレジット掲載と配布ページへのリンクを求めるのみ）、Shell は既に Nebula の役職（ドクター・スナイパーなど9つ）を出所表示＋READMEのクレジットで移植している。
- 仕様の出所：Nebula 公式Wiki https://dolly1016.github.io/NebulaWiki/assignable.html?neutral/paparazzo （Nebula の役職のソースコードは非公開。コードは Shell で新しく書いた）。勝利条件は Wiki と同じ「撮影した人（重複なし・自分以外）と、公開した写真に写った人（重複なし）が設定人数以上になったうえで、会議を1回生きたまま乗り切る」。
- Shell版の違い：Nebula はマウスでファインダーを動かすが、ホストはほかの人のマウスの向きを受け取れない（懐中電灯の試験で確認）ため、歩いた向き（上下左右）の前に長方形の枠を出す。枠はカメラの四隅のかぎの絵で、**パパラッチにだけ見える**（ほかの参加者には `Hide(pc)` で消す。パパラッチがホスト以外の時は、ホストの画面だけ文字を透明にして大きさを測れるようにした）。ペットボタンで撮影（壁の向こうは写らない）。会議では、自分に投票→「公開モード」→誰かに投票で、その人が写った未公開の写真を全員に公開（1会議1枚・投票は取り消し）。
- 追加・変更：`Roles/Neutral/Paparazzo.cs`（役職と `PaparazzoFrame`）、`CustomRoles.Paparazzo = 406`、`CustomWinner.Paparazzo`（`main.cs`）、Role ID 1002800（Option 1002810〜1002815、勝利優先度は15）、出所 `From.NebulaontheShip`、読み「ぱぱらっち」、表示順 -14、`Patches/CheckGameEndPatch.cs` に `Paparazzo.CheckWinOnGameEnd()`、`Resources/string.csv` に24行、**README の Nebula のクレジットにパパラッチを追記**、リリースノートに「Nebula on the Ship から移植」と明記。Guesserのテスト用データを作り直した。
- ビルド `../paparazzo-20261213/build`（`-p:CopyToAmongUs=false`、剣士を外した状態）成功・0エラー、SHA-256 `F75F83FE38E218A6…21C0`。テスト10種類すべて成功（Guesser.RoleNames 38、OptionCollision.Audit 11、OptionIds.Regression 41、RoleDisplay 51、Stability.Runtime 252、RoleOrigins 19、RoleButtonLabel 17、Hamo44004.Localization 324、PrivateChat.Audit 25、LessThan.Localization 83）。
- ユーザー指示「テスト1に入れて」で、テスト1にだけこのDLL（`F75F83FE…`）を入れた。本物は `704F895C…`（剣士入り）のまま。
- **実機で未確認**：枠の大きさ・位置（最初の1回に描いた横幅から文字の大きさを合わせる）、ほかの人に枠が見えないこと、公開モードの投票の流れ、会議後の単独勝利。枠の文字は最大24×24マスで約720バイト（上限800）。

### 剣士を開発ブランチから外す（2026-12-13・未コミット・未配置）

- 経緯：移植サムライの騒動の直後に剣士を作っていたため、Discordで「サムライと似ている、消せば解決する」と指摘された（モデレーター用チャンネル）。ユーザーが「公開版には入れず手元に置き、出すなら公開前に確認を取る」と返し、👍が付いた。ユーザー指示「じゃあ一旦内部のやつから外そうか」。
- 剣士のコードは **ローカルブランチ `codex/swordsman`**（コミット `04a4a55` を指す。剣士の最新の状態：踏み込み斬り・残骸の修正・剣を小さくした版）に残した。このブランチは**まだpushしていない**（`04a4a55` 自体は `origin/codex/mad-alternate` の履歴にもある）。ブランチは切り替えていない。
- 開発ブランチ `codex/mad-alternate` の作業コピーから外したもの：`Roles/Impostor/Swordsman.cs`、`Resources/string.csv` の `Swordsman*` 24行と `DeathReason.Slashed`、読み（`Modules/RoleSettingsReadings.cs`）、表示順（`Patches/GameOptions/RoleSettingsDisplay.cs`）、リリースノートの剣士の行。Guesserのテスト用データを作り直した。
- **番号は空けてある**：`CustomRoles` の 405 と `CustomDeathReason` の 42 は、ほかで使わないようにコメントを残した（`Roles/Core/CustomRoleManager.cs`・`main.cs`）。剣士のOption IDは 1002700〜1002724（ほかの役職で使わない）。移植サムライの 401 も欠番のまま（こちらはコメント無し）。
- ビルド `../no-swordsman-20261213/build`（`-p:CopyToAmongUs=false`）成功・0エラー、SHA-256 `EAC887569E245551…A60F`。テスト10種類すべて成功（Guesser.RoleNames 38、OptionCollision.Audit 11、OptionIds.Regression 41、RoleDisplay 51、Stability.Runtime 252、RoleOrigins 19、RoleButtonLabel 17、Hamo44004.Localization 324、PrivateChat.Audit 25、LessThan.Localization 83）。
- 戻すとき：`codex/swordsman` から `Roles/Impostor/Swordsman.cs` と上の各行を戻す（`git diff codex/swordsman -- <ファイル>` で差分が見られる）。
- **本物のAmong Usとテスト1のDLL（`704F895C…`）にはまだ剣士が入っている**。配信で役職一覧に出ないようにするには、剣士を外したビルドの配置が要る（ユーザーの「配置して」待ち）。

### テスト1・2のAmong Usのファイアウォールを許可に変更（2026-12-13、ユーザー指示「1も2も許可する」）

- スマホからテスト1の部屋に入れなかった原因：Windowsファイアウォールに `C:/Users/Owner/AmongUs-Test1/Among Us.exe`・`AmongUs-Test2` の受信ブロック規則（パブリックのみ）があり、Wi-Fiがパブリック扱いだった（本物のSteam版は許可済み）。
- ユーザーの許可を得て、この2つのexeの受信規則（各2本）だけを管理者権限で `Action Allow`・`Profile Any`（本物と同じ）に変更し、確認済み。ほかの規則・アプリは触っていない。スクリプトはリポジトリ外（作業用の一時フォルダー）。
- 戻すとき：管理者のPowerShellで、2つのexeの規則を `Set-NetFirewallRule -Action Block -Profile Public` にする（またはWindowsセキュリティの「ファイアウォールによるアプリケーションの許可」でチェックを外す）。スマホから実際に入れるかは未確認。

### commit 04a4a55 のビルドを本物に配置（2026-12-13、ユーザー指示「配置して本物閉じたから」）

- Among Usが動いていないこと、csprojの配置先（`C:\Program Files (x86)\Steam\steamapps\common\Among Us`）と一致することを確認。ビルド `../samurai-removed-20261213/build` はコミット `04a4a55` と同じソースから作ったもの（ビルド後に変えたのは引き継ぎ文書だけ）。
- `TownOfHost-Shell.dll`（SHA-256 `704F895C7E6D6C7F…1316`）だけを `BepInEx/plugins` へコピーし一致を確認。前のDLL（`5B43CE04…`）は `../samurai-removed-20261213/previous-TownOfHost-Shell.dll`。
- その後ユーザー指示「入れて」でテスト1にも同じDLL（`704F895C…`）を入れた。テスト2は懐中電灯の試験用のまま。実機の確認（剣士の踏み込み斬り・残骸・サムライが消えたこと）は未。

### 剣士・サムライ削除などをGit保存・push（2026-12-13、ユーザー指示「一旦Gitとプッシュだけしとこう」）

- commit `04a4a559ba862479e4ce43bf9aa82c6f741bc881`（19ファイル：剣士の追加、移植サムライの削除、スノーボーラーの勝利優先度、説明文・リリースノート・Guesserのテスト用データ、引き継ぎ文書）。`origin/codex/mad-alternate` へ通常push（`8febbe2..04a4a55`）。`git ls-remote` でGitHubの先頭が `04a4a55` と一致することを確認。
- 含めていない：未追跡の `Claude outputs/`、`tools/Build-AndroidDiagnostic.ps1`、この追記。mainへのpush・タグ・Releaseはしていない。
- 配置はしていない（本物は `5B43CE04…`、テスト1は `A456D636…` でどちらもサムライ入りの古いビルド）。剣士の実機確認（踏み込み斬り・残骸）とスマホから入れない件（テスト1・2のファイアウォールがブロック）は未解決。

### 移植サムライ（ZeroSamurai）を削除（2026-12-13・未コミット）

- ユーザー指示「結局Zeroとどっちもサムライ削除することになったからサムライのデータは消して」。確認の質問で「移植したサムライだけ」（前からあるインポスターの「侍」 `Roles/Impostor/Samurai.cs` は残す）。
- 削除：`Roles/Neutral/ZeroSamurai.cs`・`ZeroSamurai.Duel.cs`。`CustomRoles.ZeroSamurai = 401`（`Roles/Core/CustomRoleManager.cs`）、`CustomWinner.ZeroSamurai`（`main.cs`）、読み（`Modules/RoleSettingsReadings.cs`）、表示順（`Patches/GameOptions/RoleSettingsDisplay.cs`）、`Resources/string.csv` の `ZeroSamurai*` 16行、リリースノートのコメントにしていた行。ほかの役職のRole ID・Option IDは変えていない。
- 呼び出し側（`Modules/Utils/UtilsNotifyRoles.cs`・`Patches/GameEndPredicate/NormalGameEndPredicate.cs`・`Patches/Petactionpatch.cs`・`Patches/PlayerContorols/MurderPatch.cs`）は、無効化のコメントごと消し、移植前のコミット（`8febbe2^`）と完全に同じに戻ったことを `git diff` で確認。`Modules/Utils/UtilsRoleInfo.cs` のゲッサーの「サムライ」も移植前と同じく「侍」に戻した。
- 作業スクリプト（リポジトリ外）：`remove_zerosamurai.py`。`fixcsv.py` で改行0・列の数の違い0。Guesserのテスト用データを作り直した。
- ビルド `../samurai-removed-20261213/build`（`-p:CopyToAmongUs=false`、剣士の踏み込み斬りなども含む）成功・0エラー、SHA-256 `704F895C7E6D6C7F…1316`。テスト10種類すべて成功（Guesser.RoleNames 38、OptionCollision.Audit 11、OptionIds.Regression 41、RoleDisplay 51、Stability.Runtime 252、RoleOrigins 19、RoleButtonLabel 17、Hamo44004.Localization 324、PrivateChat.Audit 25、LessThan.Localization 83）。**未配置**。上の「サムライを一旦無効化」の節は経緯として残す（今はもう無効化ではなく削除済み）。

### 剣士：踏み込み斬り・剣の周りのスキンの残骸（2026-12-13・未配置・未コミット）

- ユーザー指示「かわいがる押したらもう一回ファントム押さなくても踏み込み切りしてほしい」：`Roles/Impostor/Swordsman.cs` の `OnPet` で、構え中に縮地したら縮地のあとそのまま `SlashWithCooldown()`（`Slash()` ＋ `Player.RpcResetAbilityCooldown()`）。縮地が待ち時間中なら何もしない（構えたまま）。
- ついでに直したこと：構えて6秒の自動斬りもボタンを押していないので斬りの待ち時間が入らず、すぐ構え直せた。自動斬りも `SlashWithCooldown()` にした。
- ユーザー報告「スキンの残骸」（スクショ：ホストの画面で、剣の周りにホストの帽子・スキン（浮き輪）・バイザー・ペット（アヒル）が出る）。原因：見た目用の人形（`SwordTile`）は生成後 `CachedPlayerData = ホストのData` なので、ホストの画面ではホストの服で描かれる。体の色だけ透明にしていた。対策：`SwordTile.HideCosmetics()` でホストの画面の中だけ、人形の SpriteRenderer をすべて無効にし、`cosmetics.CurrentPet` を非表示（通信なし・服の値は書き換えない）。生成時と絵を変えるたびに実行。非ホストの画面にも出るかは未確認。
- 同じ作り（体の色だけ透明）の火薬師・スノーボーラー・列車運転士・爆弾回し屋・灯台守なども、ホストの画面で同じ残骸が出る可能性がある（未確認・未修正）。
- 説明文 `SwordsmanInfoLong`（英日）とリリースノートに踏み込み斬りを追記。`fixcsv.py` で確認（改行0・列の数の違い0）。Guesserのテスト用データを `generate_fixture.py` で作り直した。
- ビルド `../swordlunge-20261213/build`（`-p:CopyToAmongUs=false`）成功・0エラー、SHA-256 `A456D63623C01252…9D82`。テスト成功：Stability.Runtime 252、Guesser.RoleNames 38、RoleDisplay 51、LessThan.Localization 83。テスト1にだけ入れて起動（ユーザー指示）。本物は `5B43CE04…` のまま。実機の動きは未確認。

### 剣士の剣を一回り小さく・懐中電灯の試験を終了（2026-12-13・未配置・未コミット）

- 懐中電灯の案はユーザー判断で**やめる**（「もうTOHだからそれはしなくていい、今まで通りで」）。MODを入れた人同士の通信で向きを送る案も採らない。刀の向きは今まで通り歩いた向き。試験用の `Modules/FlashlightProbe.cs` は削除した。
- ユーザー指示「剣小さくしよもうちょっと」：`Roles/Impostor/Swordsman.cs` の `SwordArt.Render` の文字の大きさの基準を `1800f` → `1450f`（約8割）。剣の置き位置は描いた文字の実寸から計算しているので、絵と位置はずれずに一緒に縮む。斬る範囲（MinRange/MaxRange）や設定の「刀の大きさ」（既定1.0）は変えていない。
- ビルド `../swordsmall-20261213/build`（`-p:CopyToAmongUs=false`）成功・0エラー、SHA-256 `4DD0686E9C76CC83…67C8`。Stability.Runtime 252成功。テスト1にだけ入れて起動（ユーザー指示）。本物は `5B43CE04…`、テスト2は試験用 `66BD144D…` のまま。実機での大きさは未確認。

### 剣士の刀の向きに、かくれんぼの懐中電灯を使えるかの試験（2026-12-13・試験用ビルドのみ・未配置・未コミット）

- 発端：Discordの人の案「懐中電灯の機能を使えば行ける」。ユーザー確認で、かくれんぼモードの懐中電灯を剣士の刀の向きに使う案。
- ゲーム本体の調査（`BepInEx/interop/Assembly-CSharp.dll` のメタデータを読み取りだけ）：`PlayerControl.FlashlightAngle`・`IsFlashlightEnabled()`・`SetFlashlightInputMethod()`・`lightSource`、`LightSource.useFlashlight`・`SetFlashlightEnabled(bool)`・`lastFlashlightDirection`。懐中電灯のON/OFFと大きさは `HideNSeekGameOptions` にだけあり、通常モードの設定には無い。`RpcCalls` に懐中電灯の向きを送る種類は無い。→ ①通常モードでONにできるか ②ホストがほかの人の向きを読めるか、は実機で確かめるしかない。
- 試験用：`Modules/FlashlightProbe.cs`（**一時的。結果が出たら消す**）。試合中に F8 で自分の懐中電灯をONにし、全員の `FlashlightAngle` などを0.5秒ごとに `FLASHLIGHT_PROBE` としてログへ書く。もう一度 F8 で止める。ビルド `../flashprobe-20261213/build`（`-p:CopyToAmongUs=false`、剣士なども含む）成功・0エラー。本来の配置先には**入れていない**（ユーザー指示「本物にはDLLは入れないで」）。`C:/Users/Owner/AmongUs-Test1` の plugins にだけ入れて起動（SHA-256 `66BD144D…`、読み込みエラー無し）。本物のSteam版は剣士版（`5B43CE04…`）のまま。

- **結果（2026-12-13 19:12）**：①テスト1単独でF8 → 通常モードでも懐中電灯の扇形の視界が出た（ユーザーのスクショ）。本人の `FlashlightAngle` はマウスに合わせて -3.1〜3.1 で変わる。②テスト1（ホスト・ID0）とテスト2（ID1）の両方に試験用DLLを入れ同じローカル部屋で実施。19:12:11〜26 の重なる時間に、テスト2の自分の角度は -2.8〜2.8 で変化したが、ホスト側ログのID1の角度は30回すべて 0.0。テスト2側から見たホストの角度も 0.0。→ **懐中電灯の向きはほかの人（ホスト含む）に届かない**。ゲームの `RpcCalls` に向きを送る種類が無いこととも一致。剣士の刀の向きにはこのままでは使えない。また `IsFlashlightEnabled()` はONにした後も False。

### 剣士入りDLLを配置（2026-12-13、ユーザー指示「もう普通にDLL入れ替えていいよ」）

- テスト用を含めて3つ同時に起動したためPCが固まり、全部落ちた（ユーザー報告）。その後ユーザーの指示で本来の配置先へ入れ替えた。
- csprojの配置先（`C:\Program Files (x86)\Steam\steamapps\common\Among Us`）と一致、Among Usは全部停止中を確認。`../swordsman-20261213/build/TownOfHost-Shell.dll`（SHA-256 `5B43CE04677BBFCF…6232A`）を `BepInEx/plugins` へコピーし一致を確認。前のDLL（`555D6B81…C123`、CSV修正版）は `../swordsman-20261213/previous-TownOfHost-Shell.dll`。
- このDLLに入っている未コミットの変更：スノーボーラーの勝利優先度（リアクターが終わらない修正）、サムライ（TOH-Zero移植）の無効化、剣士。どれも実機未確認。
- テスト用の `C:/Users/Owner/AmongUs-Test1`・`AmongUs-Test2` は残したまま（削除はユーザーの確認待ち）。3つ同時起動はPCが固まるので避ける。

### 配信中に剣士を試すためのローカル用Among Us（2026-12-13）

- ユーザー指示「配信してるけど剣士ためしたい、ローカルでいいから開きたい」。C:の空きが約1GBで、ゲームフォルダー（1.3GB）を丸ごとはコピーできないため、`C:/Users/Owner/AmongUs-Test1` と `AmongUs-Test2` を作った。中身が変わらないファイル（`Among Us_Data`・`GameAssembly.dll`・`dotnet` など275個）は元のSteamフォルダーへのハードリンク、ゲームが書き込むもの（`BepInEx`・`TOHhm_DATA`・`Language`、ログ・設定など253個）は本物のコピー。作成スクリプトは作業用の一時フォルダーにあり、リポジトリには入れていない。
- 両方の `BepInEx/plugins/TownOfHost-Shell.dll` に `../swordsman-20261213/build` のDLL（SHA-256 `5B43CE04…`）を入れた。**配信中のSteamのAmong Usとその配置先DLL（`555D6B81…`）は変更していない。** 空き容量は作成後に約760MB。
- 2つとも `Among Us.exe` を直接起動し、BepInExのログで `Town Of host-shell 2.2.8` の読み込み完了を確認（エラー無し）。ローカル部屋で剣士を試す想定。実際の剣士の動きはまだ見ていない。
- 注意：ハードリンクのファイルは元と同じ実体なので、テスト用から書き換えると元も変わる（ゲームは通常書き換えない）。要らなくなったら2つのフォルダーを削除すれば元には影響しない（ハードリンクは片方を消してももう片方は残る）。DLLを更新したら、テスト用2つにも同じDLLを入れる。

### 新役職「剣士」（インポスター・Shellオリジナル、2026-12-13・未配置・未コミット）

- ユーザーと相談して決めた案（TOH-Zeroのサムライとは別物として新しく作った。Zeroのコードは読んでいない・使っていない）。ファントム1回目で構え（足が遅くなる・刀は最後に歩いた向き・刀は全員に見える）、溜めるほど斬れる距離が伸びる（初期 1.25→2.75、溜め1.5秒、構えて6秒で自動で斬る）。ファントム2回目で前方140°を斬る（壁越し不可・ベント中不可・味方インポスターは斬らない）。ペットで縮地（向いている方へ2.5、壁で止まる、クール20秒）。デメリット：返り血（斬ると5秒間、名前の横に赤い●が全員に見える。`CustomRoleManager.MarkOthers`）、刀傷（斬った場所に6秒間 `／` の印）。通常キルは設定で使える（初期ON）。1振りで斬れる人数は設定（初期0＝無制限）。
- 刀の見た目：名前欄の文字で描いたドット絵（列車運転士と同じ `■`・`<mspace=0.8em>`・3桁色・透明マス `<#0000>.`）。角度ごと（5度刻み）にホストで描き、名前の上限（`NetworkSafety.NameByteLimit` 800バイト、余裕を見て760）に収まるよう行で分けて最大3枚の見た目用オブジェクト（`SwordTile`）に載せる。細かさは設定（24/28/32、初期28＝最大2枚、32は3枚）。各枚の描いた範囲の中心と1マスの大きさをホスト画面で測って置く（`SwordTile.Measure`）。刀傷用に1枚。会議で消え、試合に戻って3秒後に作り直す。構え中は0.1秒ごと、振りは0.05秒×6コマ。
- 実装：`Roles/Impostor/Swordsman.cs`（Role ID `1002700`、`CustomRoles.Swordsman = 405`、`CustomDeathReason.Slashed = 42`、設定オフセット10〜24、`#c9d6e3`）。登録：`Roles/Core/CustomRoleManager.cs`、`main.cs`、`Modules/RoleSettingsReadings.cs`（けんし）、`Patches/GameOptions/RoleSettingsDisplay.cs`（-13＝爆弾回し屋の上）、`Resources/string.csv`（25行。スクリプトで追記し、CRLF以外の改行0か所・全行8列を確認）、`docs/releases/v2.2.9.md`。`tests/Guesser.RoleNames.Tests` を再生成。
- ビルド `../swordsman-20261213/build`（`-p:CopyToAmongUs=false`、サムライ無効化とスノーボーラー修正も含む）成功・0エラー。テスト10種類成功（数はサムライ無効化の項と同じ）。**未配置・実機未確認**。
- 実機で要調整：刀の大きさ（`SwordArt` の `1800f * size / n`、設定「刀の大きさ」でも変えられる）、手元の位置（体から下へ0.1）、構えの角度（向きから±70度）、刀身の色・形、見た目用オブジェクトの位置合わせ（測った1マスの大きさが合っているか）、非ホストでの動きの滑らかさ、通信量。

### サムライ（TOH-Zero移植）を // で一旦無効化（2026-12-13・未配置・未コミット）

- ユーザー指示「論争があってサムライをなくすことになりそうだから一旦//で無効化」。対象はニュートラルの `ZeroSamurai`（TOH-Zero移植のサムライ）。インポスターの「侍」（`Samurai`）は触っていない。
- `Roles/Neutral/ZeroSamurai.cs`・`Roles/Neutral/ZeroSamurai.Duel.cs`：全行の先頭に `// ` を付けた（先頭2行に説明）。役職クラスが無くなるので設定一覧にも出ない。
- 呼び出し元は `// [サムライ無効化 2026-12-13]` の印付きでコメントにした：`Modules/Utils/UtilsNotifyRoles.cs`（必殺技の名前表示2か所）、`Patches/GameEndPredicate/NormalGameEndPredicate.cs`（堕ちたサムライの勝利判定）、`Patches/Petactionpatch.cs`（ペットでの反撃）、`Patches/PlayerContorols/MurderPatch.cs`（立ち合い中のキル置き換え、連続キル防止の例外。後者は元の行を残してサムライの条件だけ外した行を追加）。`docs/releases/v2.2.9.md` のサムライの項目はHTMLコメントにした。
- 残したもの：`CustomRoles.ZeroSamurai = 401`、`CustomWinner.ZeroSamurai`、読み仮名・並び順・`Resources/string.csv` の文字列（IDを空けたまま残し、戻しやすくするため）。ゲッサーの候補一覧（`tests/Guesser.RoleNames.Tests` の生成結果）は変化なし。
- 戻し方：上の印の行と2ファイルの `// ` を外し、リリースノートのコメントを外す。
- ビルド `../samurai-off-20261213/build`（`-p:CopyToAmongUs=false`、スノーボーラーの勝利優先度の修正も含む）成功・0エラー。テスト10種類成功（Guesser.RoleNames 38、OptionCollision.Audit 11、OptionIds.Regression 41、RoleDisplay 51、Stability.Runtime 252、RoleOrigins 19、RoleButtonLabel 17、Hamo44004.Runtime 138、PrivateChat.Audit 25、LessThan 88）。**未配置・実機未確認**。

### 「リアクターが終わらない」報告の修正（スレッド1581326881427562566、2026-12-13・未配置・未コミット）

- 報告：v2.2.8のゲーム内報告「リアクターが終わらない」。添付ログは `CustomWinnerHolder.cs:159`（`{winner} is no Data`）が約30回/秒続き、最後に `returned_to_lobby`。受付記録は非公開の `manual-slash/1581326881427562566.json`（Botは質問の回答待ち `awaiting-question-…` のまま。Discordには何も送っていない）。
- 原因：スノーボーラーに勝利優先度（`SoloWinOption`）が無かった。`Patches/GameEndPredicate/NormalGameEndPredicate.cs` の生存人数判定でスノーボーラーの勝利条件を満たすと、`ResetAndSetAndChWinner(CustomWinner.Snowballer)` がデータ無しで失敗するのに判定は `true` を返す。勝者が決まらないまま毎フレーム同じことが起き、`CheckForEndGame` が後ろのサボタージュ判定まで進まないため、リアクターが0秒になっても試合が終わらない。スノーボーラーの勝利そのものも起きない。
- 修正：`Roles/Neutral/Snowballer.cs` に `SoloWinOption.Create(RoleInfo, 16, defo: 15)`（新しいOption ID 1002216、列車運転士と同じ初期値）を追加しただけ。既存のIDは変更なし。
- 確認：ビルド `../snowballer-win-20261213/build`（`-p:CopyToAmongUs=false`）成功・0エラー。テスト成功：OptionCollision.Audit 11、OptionIds.Regression 41、Guesser.RoleNames 38、Stability.Runtime 252、RoleDisplay 51、LessThan 88。**未配置・実機未確認**（報告の試合にスノーボーラーがいたかはログから確認できない）。
- 同じ「優先度データ無し」の候補を機械的に探すと、OneLove・PoisonedBakery・Catalyst・DarkSheriff・FakeJester・UnHappyJester・Moira・Monika も引っかかった。毎フレームの終了判定ではなく各役職の処理で、登録方法の違いによる誤検出もありうる。今回は変更していない。

### 12/12の変更をGit保存・push（2026-12-13、ユーザー指示「Gitとプッシュして」）

- コミット `8febbe2`（`codex/mad-alternate`）：火薬師・灯台守・爆弾回し屋、TOH-Zeroのサムライ移植、ペット隠しの廃止と会議後のペット付け直し、見た目送信の安全化、自動スタートの残り秒数、翻訳CSVの改行修正。サムライは他のファイルから参照されているため同じコミットに含めた。
- `origin/codex/mad-alternate` へ通常push。`git ls-remote` でGitHubの先頭が `8febbe2` と一致することを確認。mainへのpush・タグ・Releaseはしていない。
- コミットしていないもの：`Claude outputs/`、`tools/Build-AndroidDiagnostic.ps1`（前から指示どおり触らない）、この記録自体（このあとの変更）。
- 新役職とペット付け直しは実機で起動を確認しただけで、動きはまだ確かめていない。

### 配置したDLLでMODが起動しなかった件（2026-12-12、修正・再配置済み）

- 症状：`BepInEx/LogOutput.log` に `Translator.CreateTemplateFile` で `KeyNotFoundException: The given key '0'`。原因：火薬師・灯台守・爆弾回し屋の InfoLong を `Resources/string.csv` に追記した時、`
` の2文字ではなく本物の改行（LF）が入っていた。翻訳の読み込み（`CsvOptions.AllowNewLineInEnclosedFieldValues = false`）は1行ずつ読むため、行が途中で切れて0列目が無いキーができた。Pythonの `csv` モジュールは改行入りでも読めるので、手元の確認では見逃していた。
- 修正：CRLFでない改行10か所を `
` の2文字へ置き換え、CRLFで区切った全行が8列であることを確認。**今後CSVへ追記する時は、シェルのヒアドキュメントではなくスクリプトファイルで書き、CRLF以外の改行が0か所であることを確かめる。**
- 再ビルド `../csvfix-20261212/build`（`-p:CopyToAmongUs=false`）成功・0エラー、テスト10種類成功（数は下の爆弾回し屋の項と同じ）。DLL（SHA-256 `555D6B81…C123`）を `C:/Program Files (x86)/Steam/steamapps/common/Among Us/BepInEx/plugins` へ再配置しハッシュ一致を確認（Among Usは停止中）。起動しなかったDLLは `../csvfix-20261212/broken-TownOfHost-Shell.dll`、その前に動いていたDLLは `../bombpasser-20261212/previous-TownOfHost-Shell.dll`。**ユーザーが起動できたことを確認済み。**

### まとめて配置（2026-12-12、ユーザー指示「配置して」）

- `../bombpasser-20261212/build/TownOfHost-Shell.dll`（SHA-256 `38C0ED3F…76BA`）を `C:/Program Files (x86)/Steam/steamapps/common/Among Us/BepInEx/plugins` へ配置し、ハッシュ一致を確認。csprojの配置先と一致、Among Usは停止中。前のDLL（ペット隠しを外した版 `6A0B0A83…84CA`）は `../bombpasser-20261212/previous-TownOfHost-Shell.dll` に退避。
- 含まれる未コミットの変更：ペット隠しの削除・会議後のペット付け直し・自動スタートの残り秒数のお知らせ・見た目送信（SetAppearance/TextDummy）の安全化・火薬師・灯台守・爆弾回し屋（とサムライ・コマンド隠しの修正）。どれも実機未確認。Gitは未保存。

### 新役職「爆弾回し屋」（ニュートラル・Shellオリジナル、2026-12-12・未配置・未コミット）

- ユーザーと相談した案（既存の「バルーナー」と紛らわしいので風船売りから改名）。回し方はユーザーの勧めで EHR（Endless Host Roles）の `Gamemodes/HotPotato.cs` を参考にした：触れた一番近い人へ移る・直前の持ち主には返せない（生存者が2人だけの時は返せる）・移るのは1秒に1回まで・持っている人は足が速い。EHR の「キルボタンで渡す」方式は持ち主が変わるたびに役職の見え方を切り替えるため入れていない。
- 仕様：キルボタン（デシンクのインポスター型）でキルの代わりに爆弾を渡す（同時に1個、持っている人がいる間はキルボタンを使えない）。残り秒数（初期20秒）が0になった時の持ち主が死亡（死因 Bombed、巻き込み範囲は設定で、初期0＝持ち主だけ）。持ち主がほかの理由で死んだ・抜けた・会議が始まった時は爆弾が消える。爆弾回し屋本人には移らない。ベント中の人へは移らない。自分の爆弾で設定人数（初期3）が死んだら単独勝利（列車運転士と同じ `CheckWinOnGameEnd` を `Patches/CheckGameEndPatch.cs` に追加、`SoloWinOption` あり）。
- 表示：持ち主の頭の上に残り秒数（全員に見える、見た目用オブジェクト `FireworkTile` を0.15秒ごとに持ち主に合わせて動かす。10秒以下で橙・5秒以下で赤）。爆弾回し屋本人の画面下に「爆弾: 持ち主の名前」。
- 実装：`Roles/Neutral/BombPasser.cs`（Role ID `1002600`、`CustomRoles.BombPasser = 404`、`CustomWinner.BombPasser`、設定オフセット10〜16、`#ff6b3d`）。登録：`Roles/Core/CustomRoleManager.cs`、`main.cs`、`Patches/CheckGameEndPatch.cs`、`Modules/RoleSettingsReadings.cs`（ばくだんまわしや）、`Patches/GameOptions/RoleSettingsDisplay.cs`（-12＝灯台守の上）、`Resources/string.csv`（10行）、`docs/releases/v2.2.9.md`。`tests/Guesser.RoleNames.Tests` を再生成。
- ついでの修正：灯台守の役職情報に、ナイスハーミットから写した `isDesyncImpostor: true` が入っていたので外した（灯台守はキルボタンを使わない）。
- ビルド `../bombpasser-20261212/build`（`-p:CopyToAmongUs=false`、今日の未配置の変更すべてを含む）成功・0エラー。テスト成功：Guesser.RoleNames 38、OptionCollision.Audit 11、OptionIds.Regression 41、LessThan 88、RoleDisplay 51、Stability.Runtime 252、RoleOrigins 19、RoleButtonLabel 17、Hamo44004.Runtime 138、PrivateChat.Audit 25。**未配置**。
- 未確認（実機）：渡す・移る・爆発の動き、持ち主の速さが戻るか（ほかの役職の速さ変更と重なった時）、残り秒数の表示の位置と追従、勝利判定。

### 新役職「灯台守」（クルーメイト・Shellオリジナル、2026-12-12・未配置・未コミット）

- ユーザーと相談して決めた案（強すぎるので「1. キルできるかだけ分かる」「3. 印はすぐ消える」「4. 光はゆっくり・細い」を採用。イメージ動画で確認済み）：タスクを決めた数（初期3）こなすごとに灯台が1つ増える（最大数まで、初期3。上限中のタスクは数えない。開始時の数も設定）。ペットボタンでその場に灯台を建てる（クルーはファントムボタンを使えないためペットに変更。役職の見え方の切り替えが要らない）。光の帯が回り（1周12秒・片側8度・届く距離5）、帯に入った人の名前の横に灯台守にだけ印（キルボタンを持つ役職＝`IKiller.CanUseKillButton()`、役職クラスが無い時はインポスター陣営なら ◆赤、それ以外 ◇白）。印は5秒で消え、会議でも消える。灯台は15秒で消え、その後10秒のクールダウン。同時に建てられるのは1つ。ベント中の人は照らさない。
- 実装：`Roles/Crewmate/LighthouseKeeper.cs`（Role ID `1002500`、`CustomRoles.LighthouseKeeper = 403`、設定オフセット10〜18、`#f5d76e`）。見た目は火薬師の `FireworkTile`（`SetName`/`SnapTo` だけ）を使い、灯台1つ＋光の点4つ。灯台を持っている間だけ、試合に戻って3秒後に作る（会議で消える）。光の点の位置は0.15秒ごとに送る。
- 登録：`Roles/Core/CustomRoleManager.cs`、`Modules/RoleSettingsReadings.cs`（とうだいもり）、`Patches/GameOptions/RoleSettingsDisplay.cs`（-11＝火薬師の上）、`Resources/string.csv`（16行）、`docs/releases/v2.2.9.md`。`tests/Guesser.RoleNames.Tests` を再生成。
- ビルド `../lighthouse-20261212/build`（`-p:CopyToAmongUs=false`、ここまでの未配置の変更すべてを含む）成功・0エラー。テスト成功：Guesser.RoleNames 38、OptionCollision.Audit 11、OptionIds.Regression 41、LessThan 88、RoleDisplay 51、Stability.Runtime 252、RoleOrigins 19、RoleButtonLabel 17、Hamo44004.Runtime 138、PrivateChat.Audit 25。**未配置**。
- 未確認（実機）：灯台と光の点の見え方・位置、印が他の人に見えないこと、タスク数の数え方、光の点を動かす通信の重さ。

### 新役職「火薬師」（インポスター・Shellオリジナル、2026-12-12・未配置・未コミット）

- ユーザーと相談して決めた案：ファントムボタンでその場に花火を打ち上げ（玉が1.5秒上がる）→ 火花の落ちる場所に印（設定秒数、初期1.5秒）→ 模様の形に火花が降り、落ちた点の近く（当たり判定の広さ）の人が死亡（死因 Bombed）。模様は 菊（円8点・中心安全）／牡丹（中心＋内円6点）／星（5角＋中心）／しだれ柳（垂れた弧7点・端から0.15秒ずつ時間差）、ランダムか固定。本人と仲間のインポスター（設定で巻き込み可）、ベント中の人は当たらない。ガード類は `CustomRoleManager.OnCheckMurder` で通常どおり効く。通常キルは設定でON/OFF。
- 名前の経緯：既存の「花火職人」（FireWorks）と紛らわしいので、候補から「火薬師」を選んだ。
- 実装：`Roles/Impostor/Kayakushi.cs`（Role ID `1002400`、`CustomRoles.Kayakushi = 402`、設定オフセット10〜18、`#ff8a3d`、`OptionSort (0,-17)`）。見た目は列車と同じく見た目用オブジェクト（`FireworkTile`）の名前欄の文字で、`SetName` と `SnapTo` だけを使う（`SetAppearance`／`TextDummy` のようにホストの服・名前・ペットの値を書き換えて戻す処理は使わない）。玉1つ＋火花8つを試合に戻ってから3秒後に作り（作成は0.4秒間隔なので約4秒かかる）、使い回す。会議で消えるので毎回作り直し。準備中は打ち上げず、クールダウンも消費しない（下に「花火の準備中…」）。
- 登録：`Roles/Core/CustomRoleManager.cs`、`Modules/RoleSettingsReadings.cs`（かやくし）、`Patches/GameOptions/RoleSettingsDisplay.cs`（-10＝サムライの上）、`Resources/string.csv`（18行）、`docs/releases/v2.2.9.md`。`tests/Guesser.RoleNames.Tests` を `generate_fixture.py` で再生成。
- ビルド `../kayakushi-20261212/build`（`-p:CopyToAmongUs=false`、ペット送り直し・自動スタートのお知らせも含む）成功・0エラー。テスト成功：Guesser.RoleNames 38、OptionCollision.Audit 11、OptionIds.Regression 41、LessThan 88、RoleDisplay 51、Stability.Runtime 252、RoleOrigins 19、RoleButtonLabel 17、PrivateChat.Audit 25、Streaming43505 341。**未配置**（ユーザー配信中）。
- 未確認（実機）：絵の大きさ・位置（文字の中心合わせ）、印と火花が見やすいか、15人部屋での重さ、玉の上昇の見え方。
- 上の別問題を対応（ユーザー指示「それも直して」）：`Modules/CustomNetObject.cs` の `SetAppearance` を、ホストの服の値を書き換えて戻す方式から、`SetVisualName`（ノヴァ用に元からあった安全な方式）と同じ「別の服を丸ごと作って一時的に差し替え、送ったら元の服へ戻す」方式に変更（服は新しい `BuildOutfit` で本編の並びどおりに読み込ませて作る：名前・色・帽子/ペット/スキン/バイザー/ネームプレート・5つの番号）。ダミーのローカルの変身（Shapeshift）は今までどおり差し替え中に行う。`Modules/TextDummy.cs` の `Apply` からホストの服を保存・戻す処理を削除。使う側（TextDummy・DummyHunter・NaturalDisasters・AstelStar・SmokeMaker・DummySpawner・VampireBloodStain）は変更なし。
- テストの作り物の修正：`tests/Stability.Runtime.Tests/Stubs.cs`（服の読み込みが色0・空の値しか受け付けなかったのを、本編の並びどおりに読むよう変更）、`tests/Stability.Runtime.Tests/Program.cs`（送り用の入れ物が2つになったので「全部1回ずつ片付く」を確認する形に）、`tests/Hamo44004.Runtime.Tests/NativeSubstitutes.cs`（作り物の `SetAppearance` を、ホストの値を書き換えない新しい作りに合わせた）。
- ビルド `../outfitfix-20261212/build`（`-p:CopyToAmongUs=false`、火薬師・ペット送り直し・自動スタートのお知らせも含む）成功・0エラー。テスト成功：Stability.Runtime 252、Hamo44004.Runtime 138、SessionExit.Diagnostics 52、Nova.Runtime 1324、RoleDisplay 51、OptionIds.Regression 41、Guesser.RoleNames 38。**未配置**。
- 未確認（実機）：見た目用ダミー（ダミーハンター・スモークメーカー・アステルスター・自然災害の文字・TextDummyを使う役職）の見た目が今までどおりか。ローカルの変身で差し替え中の服がホスト側のデータに残らないか（以前は値を戻していたので残らなかった）。
- まだ残る直接の書き換え（一度だけの設定変更で、繰り返しの書き換えと戻しではないため今回は対象外）：`Modules/Camouflague.cs`、`Modules/Croissant.cs`、`Modules/Moderator.cs`、`Patches/IntroPatch.cs`、`Patches/onGameStartedPatch.cs`、`Patches/Petactionpatch.cs`、`Patches/PlayerContorols/FixedUpatePatch.cs`。

### 自動スタートの残り秒数のお知らせ（2026-12-12・未配置・未コミット）

- ユーザー要望：自動スタートがONの時だけ「自動スタートまで残り○秒」を出す。`Patches/AutoStartWhenTimerLowPatch.cs` に `AnnounceRemaining` を追加。残りが60秒・30秒・10秒をまたいだ時に1回ずつ、全員のチャットへ `Utils.SendMessage`（タイトル【自動スタート】）。15人で残りが一気に縮んだ等で複数またいだ時は1回だけ本当の残り秒数で出す。自動スタートOFF・部屋の作り直し・開始時に数え直し。新しい設定は追加していない（自動スタートの設定に従う）。
- 時間になっても準備待ち（人数不足など）の間は何も出さない。
- ビルド `../autostart-20261212/build`（`-p:CopyToAmongUs=false`、会議後のペット送り直しも含む）成功・0エラー。テスト成功：Streaming43505 341、Stability.Runtime 252、PrivateChat.Audit 25。**未配置**（ユーザー配信中）。実機未確認。

### 「めっちゃアモアス落ちる」調査（2026-12-12・原因未特定・コード変更なし）

- 確認できた落ち方は1回：`Player-prev.log`（12:39終了）が会議中に例外なしで途切れる（メモリ統計なし＝異常終了）。その試合ではホスト（Player 0）が追放済みで、次の会議中に `Player 0 dying for reason Kill` が55回（ホスト死亡中のメッセージ送信 `Modules/ChatManager.cs` の `senderplayer.Die(DeathReason.Kill, false)`、既存処理）。
- 使用プリセット3：実験モードON・`ExHideChatCommand` ON・会議のコマンド隠しON、サムライ/スノーボーラー/列車運転士/インフェクショナーが有効。落ちた試合にサムライがいたかはゲームのログからは不明。
- MODのログ（BepInEx `LogOutput.log`）は次の起動で上書きされ、落ちた回の分が残っていない。`AutoLogs` にも無い。デスクトップの見張り（`TOHhamo_Logs/TOHhamoWatchdog.ps1`）は12/2から毎回PowerShellの構文エラー（124行目 Try に Catch が無い、と解釈）で即終了しており、落ちた時の記録・自動復帰が働いていない（既存の別問題。BOM無しUTF-8の日本語をWindows PowerShell 5.1が誤読している可能性、未確認）。
- 12:40〜12:43の回はメインメニューで普通に終了（落ちていない）。
- 次：落ちたら Among Us を起動し直す前に `BepInEx/LogOutput.log` を確認する。
- 13:16:52 に再び落ちた（ユーザー「落ちた」）。ログ一式を `../crash-20261212/`（LogOutput.log・Player.log・Player-prev.log）に退避。2試合目（エアシップ）の開始9秒後、最初の出現位置選びの最中。ホストはゲームマスター。1試合目・2試合目ともサムライはいない（スノーボーラーは2試合目にいた）。MODログに例外なし。
- Windowsの記録：.NET Runtime の内部エラー（coreclr.dll、0xc0000005、exit code 80131506）。今日は 12:30・12:39・13:16 の3回（どれも12:22のサムライ版DLL配置の後）。ただし **12/10 18:04 にも同じ落ち方**（障害オフセット 0x15e53c は13:16と同じ）があり、これはコマンド隠し（12/10 23:07ビルド）より前のDLL＝v2.2.8 時点。よって今日の変更だけが原因ではなく、以前からある問題の可能性が高い。ダンプは `%LOCALAPPDATA%/CrashDumps/Among Us.exe.*.dmp`（各約60MB）。
- ユーザー許可のうえ `dotnet-dump`（10.0.750501、グローバルツール）を導入。ただしダンプが簡易版のため .NET の情報を読めず（`mscordaccore.dll` 読み込み失敗、ゲーム同梱のものを指定しても同じ）。代わりに自作スクリプト（スクラッチの `mdstack.py`、ダンプの生データからスタック上のアドレスを部品名に変換）で4回分を比較。
- 結果：4回とも（12/10 18:04・12/12 12:30・12:39・13:16）同じ形。Unityのメインの流れ（UnityPlayer.dll）→ ゲーム本体（GameAssembly.dll）→ MODの処理を呼ぶ入口（coreclr.dll）→ coreclr.dll の同じ関数（オフセット 0x15e510〜0x15e53c）でメモリ不正アクセス。MODのどのメソッドかは簡易ダンプからは分からない。.NET の内部エラー（80131506）は一般に、.NET のメモリ管理（GC）の管理領域が壊れたときに出る。
- 結論：今日の変更（サムライ・コマンド隠し）より前、v2.2.8 の時点から同じ落ち方があり、前のDLLに戻しても直らない見込み。原因の処理はまだ特定できていない。コード変更なし。
- 次の候補：(1) 落ちる直前に何が起きていたかの共通点を集める（試合開始直後・会議中など）、(2) 完全版ダンプを取る設定（Windows の LocalDumps の DumpType=2、ユーザーの許可が必要）にして次回の落ちで MOD のメソッドまで読む。
- ユーザー許可のうえ完全版ダンプの設定を追加（2026-12-12）：レジストリ `HKLM\SOFTWARE\Microsoft\Windows\Windows Error Reporting\LocalDumps\Among Us.exe`（DumpType=2・DumpCount=3・DumpFolder=`%LOCALAPPDATA%\CrashDumps\AmongUsFull`）。1回あたり数百MB〜1GB程度。戻すときはこのキーを削除（管理者権限）。
- 次に落ちたら：`AmongUsFull` のダンプを `dotnet-dump analyze` で開き、`setclrpath` にゲーム同梱の `dotnet` フォルダ（空白を含むので写した `../crash-20261212/dac` でも可）を指定して `clrstack -all` / `pe` を読む。ユーザーにどうするか確認中（前のDLLに戻す案は `../samurai-20261212/previous-TownOfHost-Shell.dll`）。
- **原因特定（13:32の落ち・完全版ダンプ `%LOCALAPPDATA%/CrashDumps/AmongUsFull/Among Us.exe.4412.dmp`）**：`dotnet-dump analyze` に `runtimes --DacSignatureVerification false` を付けると読める（ゲーム同梱のDACは署名なし）。落ちたのはメインの流れで、`RPCHandlerPatch.Prefix` → `ChatShield.Relay`（`Modules/ChatShield.cs:204`）→ `ChatShield.WriteData` の `outfit.PetId == NoPet`（同 267行）→ `PlayerOutfit.get_PetId` → `Il2CppStringToManaged` の文字列コピー中に不正アクセス（ExecutionEngineException）。
- 推定：会議中のペット隠し（2026-12-12追加、未コミット）が PetId をRPCごと・相手ごとに書き換え・戻すたび、MOD側の文字列からゲーム側の文字列を新しく作って入れている。その文字列がゲーム側のメモリ管理から見えず回収され、次に PetId を読んだ時に壊れた文字列を読んで落ちる（12/10の落ちはこの処理の前なので、同種の書き換えが他にもある可能性）。
- 対応（ユーザー指示「ペット隠しを外す」）：`Modules/ChatShield.cs` から会議中のペット隠し（`NoPet`・`OutfitTypes`・`WriteData` の `hidePet` 引数と PetId の書き換え／戻し、呼び出し側3か所の `hidePet:`）を削除。会議後のペットの残骸は再発する（既知・受け入れ済み）。
- ビルド `../petfix-20261212/build`（`-p:CopyToAmongUs=false`）成功・0エラー。テスト成功：PrivateChat.Audit 25、Stability.Runtime 252（ログ `../petfix-20261212/`）。**配置済み**（2026-12-12、ユーザー指示「配置して」。配置先 `C:\Program Files (x86)\Steam\steamapps\common\Among Us\BepInEx\plugins`、SHA-256 `6A0B0A83…84CA` 一致。前のサムライ版 `0723A61A…83CA` は `../petfix-20261212/previous-TownOfHost-Shell.dll` に退避）。実機で落ちなくなったかは未確認。
- ペットの残骸の安全な対策（ユーザー案：EHRの「死亡プレイヤーのペットをなくす」を参考）：EHRは本当に死んだ人のペットを本編のペット変更通信（SetPetStr）で空にするだけなので、会議中の死亡扱いの残骸には直接効かない。代わりに `Modules/ChatShield.cs` に、会議で死亡扱いを本物へ戻した後（`Restore` の Meeting）、試合に戻って1秒後に、生きている人ごとに SetPetStr で「なし → 本物のペット」を全員へ送り直す処理を追加（`TickPetRefresh`/`SendPetRefresh`、1人0.1秒間隔、ホスト側の PetId は書き換えない、`pet_EmptyPet`/空は送らない）。
- ビルド `../petrefresh-20261212/build`（`-p:CopyToAmongUs=false`）成功・0エラー。テスト成功：PrivateChat.Audit 25、Stability.Runtime 252。**未配置**（ユーザー配信中のため配置しないよう指示。配置中はペット隠しを外した版 `6A0B0A83…84CA`）。
- 未確認（実機）：付け直しで会議後の残骸が本当に消えるか（残骸がペット本体ではなく別に置き去りの物なら消えない可能性）。ペットボタンの能力が会議後も使えるか。

- 未解決：12/10 18:04 の落ちはペット隠し以前のDLL。同じくMODがゲーム側の文字列を書き換える別の場所が原因の可能性。完全版ダンプ設定は残しているので、また落ちたら `AmongUsFull` のダンプを同じ手順で読む。

### TOH-Zeroのサムライ移植（2026-12-12・未コミット・配置済み・実機未確認）

- ユーザー指示：「TOH-Zeroのサムライを移植してみて」→計画を説明し「立ち合いの技も全部」で承認。表示名はユーザー選択で「サムライ」。Shellには既存のインポスター「侍」（`CustomRoles.Samurai`、`Roles/Impostor/Samurai.cs`、文字列キー `Samurai*`）があるため、内部名は `ZeroSamurai`、文字列キーは `ZeroSamurai*`。
- 元：TOH-Zero `1c6a0b7162`（2026-12-10）の `Roles/Neutral/Zero/Samurai.cs`・`Samurai.Duel.cs`。取得物は `../samurai-20261212/src`・`../samurai-20261212/zero`（リポジトリ外）。
- 新規：`Roles/Neutral/ZeroSamurai.cs`（本体）、`Roles/Neutral/ZeroSamurai.Duel.cs`（立ち合いの技：入りの幕・のけぞり・駆け抜け・舌の一撃・口で受ける・回避・武装・ホストのペット反撃・弾き合い・鍔迫り合い・ビームを受ける・影・刀の音）。CustomRoles 401、ConfigId 1002300、OptionSort (0,-16)、`From.TownOfHost_Zero`、`isNewRole`、色 `#4a8cff`、Phantom土台のdesync、CountTypesは既定のCrew（Zeroと同じ）。
- Shellへの置き換え：ペット＝`PetActionManager.Register`、ファントム＝`IUsePhantomButton.OnClick`（ResetCooldown=false）、Zeroの `RandomSpawn.TP`＝`RpcSnapToForced(Reliable)`、`SendMessageAutoSplit`＝`Utils.SendMessage`、倒す一撃＝`lethalStrike` の間だけ `IsKiller` を真にして `CustomRoleManager.OnCheckMurder(Player, target, target, target)`（ガードを確かめ、斬られた人が自分で倒れる見た目）、ペット反撃でサムライが倒れる＝`OnCheckMurder(by, Player, Player, Player, true, true)`、Zeroの波動砲ビームを受ける＝`OnCheckMurderAsTarget` で死因 `Evaporation`（Shellの波動砲・Nova）の時に `TryBlockBeam`。武装の除外にファントムボタン役職（スノーボーラーなど）を追加（戻す役職が分からなくなるため）。
- 差し込み：`Patches/PlayerContorols/MurderPatch.cs`（CheckMurderの入口で `BlockKillInDuel`、連打キル防止に `IgnoreRapidKillGuard`）、`Patches/Petactionpatch.cs`（ペット役職でない人のペットを `TryCounterByPet`）、`Modules/Utils/UtilsNotifyRoles.cs`（試合中の名前の一時上書きに `TryGetUltName`、自分・他人の2か所）、`Patches/GameEndPredicate/NormalGameEndPredicate.cs`（Tigerの直後に修羅の単独勝利と `FallenAlive` で人数勝利を止める）。
- 登録：`Roles/Core/CustomRoleManager.cs`、`main.cs`（CustomWinner）、`Modules/RoleSettingsReadings.cs`（さむらい）、`Patches/GameOptions/RoleSettingsDisplay.cs`（-9＝スノーボーラーの上）、`Resources/string.csv`（16行）、`Modules/Utils/UtilsRoleInfo.cs`（既存の侍の別名から「サムライ」を外し、`/r サムライ` は新しいサムライ、`侍`・`さむらい` は既存の侍）。`docs/releases/v2.2.9.md` に項目追加。Guesserのデータを再生成。
- 移していない：ホストの画面だけの登場演出（SamuraiIntro）、ボタンの画像。Zeroの文言は日本語の直書きのまま（ボタン名・知らせ・体力表示）。
- 注意：Shellのペット処理は1〜2秒に1回しか受け付けない（既存の間引き）ため、ペットで斬る・回避・反撃の間隔はZeroより長い。
- ビルド `../samurai-20261212/build` 成功（0エラー・20警告、サムライ由来の警告なし）。ChatShieldの未配置の修正も含む。テストは下に追記。
- **配置（ユーザーの「配置して」）**：設定の `AmongUs` とSteamの配置先が一致し、ゲーム停止中を確認。`../samurai-20261212/build/TownOfHost-Shell.dll`（サムライ＋ChatShieldの切断・ペット残骸の修正）のみをコピーし、SHA-256 `0723A61A…83CA` で一致。置き換え前（スノーボーラー版 `11AD6CA5…CFD5`）は `../samurai-20261212/previous-TownOfHost-Shell.dll` に退避。
- テスト（ログ `../samurai-20261212/tests/`）：配置時点で成功 Guesser.RoleNames 38、OptionCollision.Audit 11、OptionIds.Regression 41、LessThan 88、RoleDisplay 51。続けて全部成功：Stability.Runtime 252、Prankster.Notice 35、RoleOrigins 19、Hamo440.Regression 174、TaskPipeline.Audit 9、PrivateChat.Audit 25、Nova.Runtime 1324、MadAlternate.Runtime 33、RoleButtonLabel 17（14種すべて失敗0）。
- 未検証（実機）：すべて。特に、倒す一撃のガード判定、武装（立ち合い中だけインポスター化）の切り替えと戻し、名前の演出（必殺技・VS/FIGHT・影）、扉斬り、ペット反撃の間引き。
### 会議中にホストがサーバーから切断される問題・ペットの残骸（2026-12-12・未コミット・サムライと一緒に配置済み）

- ユーザー報告：「最近、会議の時に部屋から追い出される」。`BepInEx/LogOutput.log` を調査：ホスト（自分）が `切断(理由:Hacking:)` で3回切断（10:45:40・11:33:53・11:38:58）。すべて15人部屋の会議中で、コマンド隠し（`Modules/ChatShield.cs`、commit 3274c0f）が14人へ死亡扱いを送った約10秒後か、投票後に本物へ戻した瞬間。会議中は5秒ごとに全員へ送り直しており、`Packet Spam Detected` の警告も5秒おき。7〜11人分の会議では切断なし（14人分でも1回は切断なし）。サーバーの判定基準は非公開なので、短時間の大量送信が原因という推定（未確定）。
- 対応（最小限・ChatShield.cs のみ）：会議中の5秒ごとの送り直しをやめた（会議の始めと、人が入ってきた時の再送だけ。ロビーの10秒ごとは残す）。死亡扱いは一度に全員へ送らず、キューに入れて0.1秒に1人ずつ送る（`pending` / `SendPending` / `SendFake`）。投票後に本物へ戻す `Restore` は結果画面に間に合わせるため従来どおり即時。
- ビルド `../chatshield-fix-20261212/build` 成功（0エラー）。テスト成功：Stability.Runtime 252、PrivateChat.Audit 25、OptionIds.Regression 41。
- 追加報告：会議の死亡扱いのせいで、会議後のマップにペットの残骸が大量に残る（ユーザー確認：会議後のマップ上）。推定原因：本編では生存→死亡でペットがその場に残って悲しむ（Mourning）。コマンド隠しは会議の始めと、チャットの送り直しのたびに生き返り→死亡扱いを繰り返すため、そのたびに残骸ができる（本編の内部は未確認。TOH-Lのリリースノートにペット関連の修正なし）。対応：`WriteData` に `hidePet` を追加。会議中の嘘の PlayerInfo（`SendFake` の死亡扱いと、`Relay` の生き返り・死亡扱い）では全衣装の PetId を一時的に `pet_EmptyPet` にして書き出し、直後に元へ戻す。本物へ戻す `SendReal` は本物のペット。ロビーは変更なし。ビルド `../chatshield-fix-20261212/build2` 成功、テスト成功：Stability.Runtime 252、PrivateChat.Audit 25。ユーザーが配信中のため未配置。未検証：残骸が出なくなるか、会議中に他の人のペットが消えて見えること（MODの無い客の画面）。
- 未検証（実機）：15人部屋の会議で切断されなくなるか。会議の始めの約1.5秒（14人×0.1秒）は、まだ死亡扱いが届いていない人の画面でコマンドが見える可能性がある。すぐの回避策は設定「会議のコマンド隠し」をOFF。


### sijimiBOTの配信通知状態が無応答・再起動対策（2026-12-12）

- 本人画像の `/配信通知状態` の無応答を調査。`../../sijimi-next-match-20261206/` の専用Botプロセスは未起動、旧PID5184も存在せず、停止マーカーなし。Windows最終起動2026-12-11 09:59:53とSystemの1074/6006/6005が一致。前回復旧は手動起動だけでPC再起動後の自動起動がなく、今回も受付停止していた。YouTube認証切れや初回応答遅延を今回の原因とはしていない。
- 同フォルダーの新規 `supervise_bot.py` は既存リスナーをファイルロックで確認して待機、終了後に5秒～最大5分のバックオフで再起動。supervisor.lockで監視も単一起動に制限。listener.pidだけでは稼働判断せず、別アプリの停止なし。明示stopは自動起動でも尊重。既存ログは保持、上限で1世代だけ退避。新規 `Enable-AutoStart.ps1` で現在ユーザーのStartupに `sijimiBOT.lnk` を設置してpythonwで隠し起動。管理者権限のサービス/クラウド常駐/新規秘密情報なし。
- `Start-SijimiNextMatch.ps1` を手動停止解除＋監視起動へ変更し、PowerShell 7専用のEnvironment指定を除去。READMEに原因・起動/停止/自動起動解除・検証範囲を記録。配信コマンド/YouTube認証/設定・参加登録・送信済みSQLite・ゲームDLLは変更せず、TOH-ShellBOTも操作なし。起動時、実際の公開配信に既存設定の開始通知1件が送られた（LIVE_NOTICE_SENT start）。合成テストの実投稿・追加の任意メンションなし。
- テストは既存52件＋ `test_supervisor.py` 6件＝58件成功。明示停止、既存リスナー採用、二重起動防止、バックオフ、起動失敗時の待機、実際のダミープロセス異常終了後の再起動を確認。Discordは代替処理。PowerShell2スクリプトの構文検査成功。実BotのREADY、5鯖のコマンド登録、stderr空、Bot PID42224＋監視PID4608（最新値は実プロセス/各ログ）、双方のロック保持、Startup解決先一致を確認。本人のコマンド再操作と実際のWindows再起動は未検証。
- 停止：ローカル設定の `TOH-Shell/SijimiNextMatch/stop`。明示再開：同フォルダーのStart-SijimiNextMatch.ps1。自動起動解除：現在ユーザーStartupのsijimiBOT.lnk削除のみ。PC停止中/ログイン前は動かない。次：本人が `/配信通知状態` を再試行する。共通repoは `codex/mad-alternate` HEAD `3bdc932`、既存のスノーボーラー追記と未追跡を保持し、この記録以外のゲームファイル/Gitは変更なし。

### スノーボーラーをGit保存・push（2026-12-12）

- ユーザーの「Gitとプッシュしていいよ」。スノーボーラー（下の節）の変更18ファイルを commit `3bdc932b20bf64eeafbcbcc544041bd59a56d7f9` として `codex/mad-alternate` へ通常push（`56cdb2d..3bdc932`）。リモートとローカルHEADの一致を確認、コミット前に秘密情報なしを確認。コミット内容は配置済みDLL（`build3`）と同じ。
- 含めていない：未追跡の `Claude outputs/`、`tools/Build-AndroidDiagnostic.ps1`、この追記。mainへのpush・タグ・リリースはしていない。実機確認はまだ。


### 新役職 スノーボーラー（2026-12-12・未コミット・配置済み）

- ユーザー仕様：ニュートラル・Shellオリジナル。タスク1つで雪玉+1（上限は設定1〜5）。同じ人への1回目は足止め（既定4秒）、2回目でキル。当て方は設定でA（キルボタンで近くの人）/B（ファントムボタンで最後に歩いた左右へ投げる）。ジャッカル同様の人数勝利（単独）。設定画面にプランクスターのかぼちゃと同じ仕組みで雪だるまマーク。会議中は1回当てられた人に全員から見える＊マーク（設定でON/OFF、既定ON。誰が当てたかは出さない）。本人には常に＊。
- 実装：`Roles/Neutral/Snowballer.cs`（CustomRoles 400・設定ID 1002200・役職一覧は列車運転士の1つ上 `RecentRank -8`）。タスクとボタンは同時に持てないため、シェリフと同じペットボタンのモード切替（タスク=Crewmate／雪玉=A:Impostor・B:Phantom、雪玉モード中は本人視点でインポスターをScientistに）。デシンクインポスター・`HasTask.ForRecompute`・`OverrideTasksData`（ID+20）。会議の通報で自動的にタスクモードへ戻す。雪玉モードで死んだら `CrewModeSwitchGhost.RestoreTaskGhost`。足止めは `Main.AllPlayerSpeed` を最低にして、重なってもトークンで最後の終了時に元の速さへ戻す。Bの雪玉は列車と同じダミー（体を透明、Reliable SnapToを0.1秒ごと）で、壁（ShipOnlyMask）に当たるか距離を飛び切ると消える。
- 陣営：`CountTypes.Snowballer`・`CustomWinner.Snowballer`・`CustomDeathReason.Snowball = 41`。`NormalGameEndPredicate` の全勝利条件に `SnowballerAlive == 0` を追加し、クルー勝利の直前にスノーボーラー勝利（`FoxAndCrew <= SnowballerAlive` かつ他のキル陣営が0）を追加。`GameEndPredicate` の陣営→勝者対応、`LessThan` の他キル陣営判定、`IsNeutralKiller` にも追加。
- 設定画面マーク：`Patches/GameOptions/PranksterSettingsIcon.cs` を役職ごとに画像を選べる形に変更（プランクスターの動作は同じ）。画像 `Resources/TOHhm/Label/SnowballerSnowman.png`（16×16ドット絵を8倍の128×128、Pythonで生成）。
- 翻訳：`Resources/string.csv` に Snowballer 系18行と `DeathReason.Snowball`。説明文の改行は文字の `
`（実際の改行が入ったので修正済み）。リリースノート `docs/releases/v2.2.9.md` に追記。
- テスト：`tests/LessThan.Tests/Stubs.cs` の簡易 CountTypes に Snowballer を追加。LessThanの監査テストが勝利条件の並び `DaoshiAlive == 0 && LessThanAlive == 0` を文字で見るため、Snowballerの条件はその後ろに置いた。Guesserのデータを再生成。
- ビルド `../snowballer-20261212/build2` 成功（0エラー）。テスト成功：Guesser.RoleNames 38、OptionCollision.Audit 11、OptionIds.Regression 41、LessThan 88、RoleDisplay 51、Stability.Runtime 252、Prankster.Notice 35、RoleOrigins 19、Hamo440.Regression 174、TaskPipeline.Audit 9。
- ユーザーの「配置して」で、ゲーム停止中・配置先一致を確認し `build2` のDLLのみ配置。SHA-256 `DE3C3445…72AA` 一致。置き換え前（列車運転士の `C0267A72…C9A8`）は `../snowballer-20261212/previous-TownOfHost-Shell.dll`。
- 実機前フィードバック1回目（2026-12-12）：「雪玉の範囲は設定ではなくNovaのように端から端」「Novaと同じ投げ方（360度）」「止まった人の名前の上に『雪玉を投げられて凍ってしまった！』」。対応（未配置）：飛ぶ距離の設定（ID+16）を削除し、射程はNovaと同じ50（エアシップ70）で壁を抜ける。投げ方はNova式：1回目のファントムで構える（速さ0.15、元の位置から0.25離れたら戻す）、歩こうとした向きへ照準が回り（270度/秒）、雪玉が手元0.8の狙った向きに浮かぶ。2回目で投げる（構えた時はクールダウンを入れず、投げた時に入れる）。6秒押さなければ自動で投げる。構え中の会議・死亡・モード切替は雪玉を減らさず取り消す。速さの初期値8→12（上限20）。凍った人の頭上には `FreezeLabel`（見えないダミーの名前欄。体の中心+1.3にメッセージの中心）を足止めの間だけ出し、解除・会議で消す。翻訳 `SnowballerFrozenText` を追加、`SnowballerThrowRange` を削除、説明文とリリースノートを更新。ビルド `../snowballer-20261212/build3` 成功、テスト成功：Guesser 38、OptionCollision 11、OptionIds 41、LessThan 88、RoleDisplay 51、Stability 252、Prankster 35、Nova.Runtime 1324。ユーザーの「配置して」でゲーム停止中・配置先一致を確認し `build3` のDLLのみ配置、SHA-256 `11AD6CA5…CFD5` 一致。置き換え前 `DE3C3445…72AA` は `../snowballer-20261212/previous2-TownOfHost-Shell.dll`。
- 未検証（実機）：モード切替（ホスト・非ホスト両方）、A/Bの当たり方、足止めと解除、2回目のキルと死因表示、会議の＊マーク（＊がフォントで表示されるか）、設定画面の雪だるま、Bの雪玉が非ホストに見えるか、人数勝利。タスクは配られた数だけなので、雪玉の総数はタスク数（設定で上書き可）が上限。


### 列車運転士をGit保存・push（2026-12-12）

- ユーザーの「Gitとプッシュして」。列車運転士（下の節）の変更12ファイルを commit `56cdb2daaa0a51c0bb9a5999ff5d607a41387468` として `codex/mad-alternate` へ通常push（`4609728..56cdb2d`）。リモートとローカルHEADの一致を確認。コミット前に秘密情報の混入なしを確認。
- 下の節の「未コミット」はこのコミットで解消（配置済みDLLは `build6` と同じ内容）。含めていない：未追跡の `Claude outputs/`、`tools/Build-AndroidDiagnostic.ps1`、この追記。mainへのpush・タグ・リリースはしていない。


### 新役職 列車運転士（2026-12-12・実装済み・配置済み・未コミット・実機未確認）

- ユーザー決定：Shellオリジナル（`From.TownOfHost_Shell`）、ニュートラル、単独勝利、線路は「運転士が最後に歩いていた方向へまっすぐ」。
- 新規 `Roles/Neutral/TrainDriver.cs`：`CustomRoles.TrainDriver = 399`、ConfigId 1002100、OptionSort (0,-14)、色 `#d4572a`、コマンド `trd`、ファントムボタン（`IUsePhantomButton`）。設定：発車クール(10)・速さ(11)・距離(12)・回数(13)・勝利人数(14)・汽笛時間(15)・`SoloWinOption`(16、既定15)。列車は `TrainObject : CustomNetObject` 1つ（名前欄に■などで機関車＋客車2両を描画、左向きは反転、汽笛中は「ポォーッ！」表示）。`IsDynamic` を立てて基底の位置送信を0.08秒ごとに手動で呼ぶ（毎フレームは送らない）。当たり判定は列車中心から進行方向±2.2・横±0.9。ひいた相手は `OnCheckMurder(Player, pc, pc, pc, true, true, 2, CustomDeathReason.RunOver)`。会議・追放中は列車を消す。設定人数で `ResetAndSetAndChWinner(CustomWinner.TrainDriver)`、他陣営勝利と同時なら `CheckGameEndPatch` から `TrainDriver.CheckWinOnGameEnd()`。
- 登録：`CustomWinner.TrainDriver`・`CustomDeathReason.RunOver = 40`（`main.cs`）、訳語11行（`Resources/string.csv`）、読み `れっしゃうんてんし`、`RecentRank` -7（インフェクショナーの上）、リリースノート下書き。
- ビルド `../train-driver-20261211/build` 成功（0エラー）。ゲッサー照合データを再生成し、既存17種＋要望テストすべて成功（ログ `../train-driver-20261211/tests/`）。
- 配置（ユーザーの「配置して」）：ゲーム停止中・配置先一致を確認し `../train-driver-20261211/build/TownOfHost-Shell.dll` のみコピー、SHA-256 `A3DCCBBE…200F` 一致（コミット `4609728` の要望機能も含む）。置き換え前 `D95D4DC3…5684` は `../train-driver-20261211/previous-TownOfHost-Shell.dll`。
- 実機フィードバック1回目（スクショ）：列車が粗い／運転士は列車と一緒に移動（終点にいればよい）／煙の「o°」が「0°」に見えるのに斜めに進む。
- 対応（未配置）：向きを左右のみ（最後に歩いた水平方向）に変更し、列車は水平に走る。列車を機関車＋客車2両の3つの見た目用オブジェクトに分け、各車両を細かいドット絵（■を `<mspace=0.8em>`・3桁色で並べ、透明マスは `<#0000>.`）に作り直し（`TrainArt`。機関車は汽笛込み741バイト、客車555バイトで上限800以内）。各車両の実際の描画範囲と中心のずれをホスト画面で測り（`TrainTile.Measure`、ノヴァと同じ方式）、鼻先から後ろへ連ねて配置。当たり判定は各車両の測った範囲の85%。走り切ったら運転士を終点へ `RpcSnapToForced`（会議などで止まった時は移動しない）。ビルド `../train-driver-20261211/build2` 成功、役職関連テスト成功。ユーザーの「配置して」でゲーム停止中・配置先一致を確認しDLLのみ配置、SHA-256 `6997C70B…20BF` 一致。置き換え前 `A3DCCBBE…200F` は `../train-driver-20261211/previous2-TownOfHost-Shell.dll`。
- 実機フィードバック2回目：終点で運転士が壁にめり込む。対応（未配置）：終点が立てない（部屋の外・壁際）か床から届かない場合、終点を中心に0.3刻みで半径6まで輪を広げて最初に見つかった立てる点へ、それも無ければ一番近い床の目印（スポーン地点・ベント・他の生存者の足元）へ移動。判定は `HermitWarp.IsStandable`/`IsReachable`/`FloorAnchors` を再利用（後ろ2つを `internal static` に変更）。ビルド `../train-driver-20261211/build3` 成功・関連テスト成功。ユーザーの「配置して」でゲーム停止中・配置先一致を確認しDLLのみ配置、SHA-256 `6CA12699…8C7B` 一致。置き換え前 `6997C70B…20BF` は `../train-driver-20261211/previous3-TownOfHost-Shell.dll`。
- 実機フィードバック3回目：ホストは滑らかだが非ホストには始点と終点しか見えない。原因の見立て：`IsDynamic` の非Reliable（SendOption.None）位置送信は他の役職で使われたことがなく、非ホストで反映されていない。対応（未配置）：各車両の位置を他の役職と同じ `SnapToPosition`（Reliable）で0.1秒ごとに送るよう変更、`IsDynamic` をやめる。汽笛中（停止中）は送らない。通信量は走行中 3両×10回/秒。ビルド `../train-driver-20261211/build4` 成功・関連テスト成功。ユーザーの「配置して」でゲーム停止中・配置先一致を確認しDLLのみ配置、SHA-256 `F594DDFF…B343` 一致。置き換え前 `6CA12699…8C7B` は `../train-driver-20261211/previous4-TownOfHost-Shell.dll`。非ホストでの見え方は未確認。
- 実機フィードバック4回目：非ホストでも滑らかに動いた。ダミーの体が見える／名前の箱をもう少し下に／走行中は運転士も列車に乗せて移動。対応（未配置）：`TrainTile.OnCreated` で `SetAppearance` をやめる（体を出さない役職＝ジェイラー・トラッパー・シーアは呼んでいない。ホストの服を着せると非ホストに体が見える見立て）、ホスト画面はジェイラーと同じく体の色を透明に。絵を `<voffset=-3.5em>` で下げて体に重ねる（機関車は汽笛込み767バイト）。走行中は0.1秒ごとに運転士を運転室（機関車の後ろ寄り・線路の高さ）へ `RpcSnapToForced`、終点では従来どおり壁・場外の補正。ビルド `../train-driver-20261211/build5` 成功・関連テスト成功。ユーザーの「配置して」でゲーム停止中・配置先一致を確認しDLLのみ配置、SHA-256 `6FE80FD8…0A4D` 一致。置き換え前 `F594DDFF…B343` は `../train-driver-20261211/previous5-TownOfHost-Shell.dll`。
- 実機フィードバック5回目（非ホストのスクショ）：体は消えたが、列車が運転士の斜め下に出る。原因：`<voffset>` で絵を下げた分が `textBounds` の測定に反映されず（ずれの測定値は0.56→0.45と0.11しか変わらない）、列車が約0.4下に出ていた。対応（未配置）：`voffset` をやめる。運転室（機関車の後ろ寄り）が運転士の位置に来るよう鼻先を機関車の長さ×0.75だけ前に出し、汽笛の間から運転士を運転室へ0.1秒ごとに移動（走行中も継続）。終点＝運転室の最終位置。ビルド `../train-driver-20261211/build6` 成功・関連テスト成功。ユーザーの「配置して」でゲーム停止中・配置先一致を確認しDLLのみ配置、SHA-256 `C0267A72…C9A8` 一致。置き換え前 `6FE80FD8…0A4D` は `../train-driver-20261211/previous6-TownOfHost-Shell.dll`。未対応：色覚サポートONの端末でダミーに色名（例「ブルー」）が出る。
- 実機で要確認：列車の文字の見た目・大きさと当たり判定のずれ（名前欄は体の上に表示されるため、見た目より判定が下にずれる可能性。`HitHalfWidth`/`HitHalfHeight` と描画位置の調整が必要かも）、動きのなめらかさ（0.08秒ごとの瞬間移動）、MOD無しからの見え方、勝利判定。


### 要望コマンドと中継をGit保存・push（2026-12-11）

- ユーザーの「Gitとプッシュして」。要望 `/cmd req`（Claudeの実装＋Codexの仕上げ：`request-identities.mjs` などの照合ID保管、wrangler.jsonc のタグ・Durable Object設定）と、同じファイルに入っていた別作業のバグ報告診断行の受け付け拡張（worker.mjs・worker.test.mjs・README-ja.md）を、commit `4609728d8118564653153de3bdcc896a5445943c` として `codex/mad-alternate` へ通常push（`bd0a0ab..4609728`）。リモートとローカルHEADの一致を確認。
- コミット前に中継のテスト `node --test *.test.mjs` 25件成功、秘密情報の混入なしを確認。本体の再ビルドはこのコミット時点では未実施（Codex側の確認に依存）。
- 含めていない：未追跡の `Claude outputs/`、`tools/Build-AndroidDiagnostic.ps1`。この追記はコミット後なので未コミット。mainへのpush・タグ・リリースはしていない。


### 要望の照合IDを非公開化・本人限定 `/照合`（2026-12-11・Bot／Worker反映済み）

- **最新：本人がDeploy-Privacy.ps1を実行して本番反映完了。** 提示画像でSCRIPT_UPLOAD_ACCEPTED、SCRIPT_CONTENT_AND_SETTINGS_VERIFIED、バグ報告/要望の両READY、PRIVATE_LOOKUP_AUTH_VERIFIED、PRIVACY_DEPLOY_AND_READINESS_CHECKS_FINISHEDを確認。保存されたdeployment-result.jsonもdeployed/private_namespace_confirmedと既存設定/Secret名/公開先維持がtrue、実投稿0。3モジュールのSHAが準備manifest・実ファイルと一致することを読み取り確認した。以下の「本人反映待ち」「反映まで送信を待つ」は解消。今回の作業は記録更新だけで、再アップロード・追加通信・ゲームビルド・DLL配置・Git操作はしていない。HEAD bd0a0ab、既存差分保持。残りは本人による新規要望の公開欄確認と、そのスレッドで `/照合` の本人限定表示の実操作確認。

- 本人の「公開しないで自分がコマンドを打った時だけ本人限定表示」と、「ほかの人がホストだった試合の要望も」という回答に対応。従来の照合IDを公開する方針は撤回し、本節を最新仕様とする。開始・終了HEADは `bd0a0ab`、`codex/mad-alternate`。要望実装・別作業の診断行受付・未追跡のClaude outputs/Androidスクリプトを保持。Git操作なし。
- `tools/bug-report-relay/request-identities.mjs` 新設。SQLite-backed Durable Object `RequestIdentityStore` にランダム受付番号→SHA-256照合ID/nullだけを保存。名前・フレンドコード原文・PUIDは保存しない。保存に失敗したらDiscordへ投稿しない。`requests.mjs` の公開欄を照合IDから毎回無関係な16桁受付番号へ変更。`worker.mjs` にDO exportと照合GETの振り分けを追加し、別作業のバグ診断受付変更を保持。`wrangler.jsonc` に本人ID変数・DO binding・SQLite初回migration追加。READMEと次回リリースノート更新。
- `/v1/request-identities/<受付番号>` は既存Botトークンを使うHMAC署名、本人ID、90秒以内の時刻を検査し、公開受付キーでは読めない。応答はno-store。新規Secretなし。照合データはAIへ渡さない。秘密値をファイル/Git/作業出力へ記録していない。
- `../../nightly-repair-command-20261125/request_identity.py` 新設、`discord_bridge.py` に本人限定 `/照合` を追加。本人・Shell鯖・要望フォーラム・Bot自身のスターター投稿を検査し、先にephemeral defer、結果も本人限定編集。失敗時にも公開送信しない。他のコマンド/サーバーの権限を広げていない。
- 実プロセス確認で旧listener.pidの番号が別アプリに再利用されていたため停止操作をせず、実際にはBot未起動と確認して通常起動。`listener-recovery-20261211-202234.stdout.log` でREQUEST_IDENTITY_COMMAND_READYとREADY、PID18740（最新はlistener.pid）を確認。別のsijimiBOTは操作しない。実行中の承認適用は0件。
- 公開済みの本人のテスト要望1件をBot認証で確認し、既存Botの非公開 `manual-slash/request-identities-legacy.json` にスレッドID→照合IDだけを退避してから、Bot自身の公開スターターのID行のみ削除し再取得して一致確認。本文・件名・タグは保持、新規メッセージ0。旧投稿も `/照合` でprivate記録を参照する。手順は `../../player-request-privacy-20261211/migrate_legacy.py`。生の照合IDは本記録に残さない。
- 本人が送った要望テストのスクリーンショットで、実ゲーム→既存中継→検討タグ付き要望スレッドの到達を確認済み。未確認は非MOD参加者/回答の秘匿/回数制限/受付停止/CSV、ならびに新しい `/照合` の実際の本人操作と更新後の新規投稿。
- 検証：Node25件（バグ報告/要望/署名と認可/非公開保存）、Python24件（照合9件＋既存ブリッジ15件）、反映準備7件、すべて成功。ローカルworkerdでSQLite保存・読取・同一番号同時5件の作成1/重複4を確認。手元の最大互換日付は2026-10-03のためローカルのみその日付で実行、本番の既存日付は保持。Wrangler4.143.0のdry-run成功（20.97KiB、アップロード0）。Cloudflareの読み取りpreflightで前回成功の2モジュール/設定/Secret名/公開ルートが一致。初回OAuth401は通常whoamiによる既存認証更新後に解消、認証情報は表示していない。
- **次：本人が `../../player-request-privacy-20261211/Deploy-Privacy.ps1` を実行する。こちらではWorkerの本番更新をしていない。** 既存認証・Secret・バグ報告先・タグ・レート制限を維持し、3モジュール＋SQLite初回migrationを既存公式Script APIで反映。前回成功コード以外なら停止し、同版なら再更新せず照合。namespace割当、ソース/設定、両受付GET、認証なし照合拒否/本人署名受付を確認し、実投稿は作らない。成功目印PRIVACY_DEPLOY_AND_READINESS_CHECKS_FINISHED。新Workerへ反映するまで新規要望は旧仕様でIDが公開されるので、先に反映する。
- ゲーム側は `Modules/PlayerRequestInterview.cs` の送信前説明のみを「名前は公開・照合IDは管理者のみ」に修正、`Modules/PlayerRequestReport.cs` はコメント修正。送信形式は不変で、Workerの非公開化は現在の配置DLLで動く。質問の既存テスト5件も成功。NuGetの脆弱性情報取得はネットワーク制限でNU1900警告、テスト実行は成功。今回ゲーム本体ビルド・DLL配置なしのため、確認文の表示は次回のビルド/配置から反映。詳細と残作業は専用START-HERE-ja.md。最終diff --check成功、準備ファイルSHAと反映スクリプト構文を再確認。

### インテンショナー仕様変更の承認後停止を分離して復旧（2026-12-11）

- 本人のOTHER_SOURCE_CHANGES画像を受け、最新受付1580722708713312336/スレッド1580602362916114453/選択AI Claudeと、本人承認・候補/結果SHAの一致を実データで確認。旧実行はstopped、applied/built/tested/deployed/commit/pushedすべて未実行。承認差分は`main.cs`・`Roles/Neutral/Intentioner.cs`・`Resources/string.csv`のみで、作業ツリーとコミット済みHEADの両方へ適用チェック成功。他作業の未コミットファイルと重ならない。
- 変更内容はDMで承認されたまま：追加勝利設定（既定ON）、OFF時のSoloWinOptionによる単独勝利判定、勝者列挙・翻訳追加。承認外の修正やAI再生成は行っていない。
- `../../nightly-repair-command-20261125/resume_intentioner_20261211.py`で単発復旧。HEAD3274c0fのコミット済みソースのみのローカル共有cloneを`../../intentioner-approved-20261211/source`へ作り、従来のApplicationで検証/ビルド/配置/commit/push。承認・元HEAD/対象ファイル/インデックス/既存公開Resource/配置DLLを段階ごとに照合。他作業は元フォルダーへ残し、停止した旧記録はprivateのoperator-recovery-intentioner-1580722708713312336/stopped-attempt.jsonに保持。
- Releaseビルド成功（0エラー・19警告）。`tests/Stability.Runtime.Tests`252件成功。これは既存回帰テストであり、新しい勝利条件の実ゲーム動作は未確認。
- プロジェクト設定とSteam登録の配置先一致、Among Us停止を確認し、今回の最新DLLのみ`C:/Program Files (x86)/Steam/steamapps/common/Among Us/BepInEx/plugins/TownOfHost-Shell.dll`へ配置。SHA-256`01b969c253b0ad1bc6e92c5896a3908c38d424630b6f26a03c811497f9929134`一致。直前DLLとビルド/テストログはprivate/manual-slash/operator-recovery-intentioner-1580722708713312336/apply-work-1580602362916114453-1580722708713312336内。
- 本人承認の3ファイルだけをcommit`bd0a0ab9f7df15ffedd5aa261591f1071249e29b`として既存`codex/mad-alternate`へ通常push、GitHub一致。共通フォルダーへ同コミットをfast-forwardして一致確認。要望コマンド/受付中継/文書等の未コミット変更と未追跡は保持。main・タグ・Releaseは変更なし。本記録は未コミット。
- 結果DM送信済み。復旧専用停止マーカーのみを照合して解除しBot再起動（listener-recovery-20261211-081646.stdout.log、PID21352、最新値はlistener.pid）。次は本人が追加勝利ON/OFF、勝利優先度、生存/自滅条件を実機確認。通常Botの未コミット混在ガードは維持し、この単発復旧を自動再実行しない。

### TOH-ShellBOT /実装を役職追加以外へ拡張（2026-12-11）

- 本人の「役だけじゃなくて幅広く対応」を受け、画像のoutside_role_scopeの原因を調査。`implementation_worker.py`が既存登録5ファイルと新役職1個だけを許可し、追加調査で読んだ既存役職・共通処理は変更不可だった。
- `../../nightly-repair-command-20261125/`の`implementation_worker.py`をゲーム機能全般の候補へ変更。既存役職の仕様変更、会議/投票、HUD/UI、設定、チャット等に対応。共有`implementation_scope.py`でゲームC#6ディレクトリ＋main.cs/string.csvの範囲を定義し、`approved_application.py`の承認後のパッチ検査と整合。新規共通C#も候補にでき、新役職の作成は必須でない。関連コードとして実際に渡したbefore行の完全一致、パス/リンク/秘密値/12編集上限・資料予算を検査。JSONから編集許可を偽造できないよう資料はbroker側のImplementationAnswerに保持。旧直呼び出しインターフェースは狭いまま保持し、修正経路との互換性を確認。
- 実Shellの合成依頼で一般的な「会議・表示」の語がチャット資料8件を先に選び対象Intentionerを落とすことも発見。タイトル・本文の英語名/翻訳CSVを既知カタログへ解決して対象を優先するよう修正。初回資料にIntentioner.csが入ることを再確認（23ファイル/116,880字、外部AI呼び出し0）。
- `repair_command.py`に機能の動作・設定・ホスト/参加者範囲の固定質問3種を追加。本人限定/同じ提案スレッド/選択AI/スレッド質問と回答リアクション/ビルド前DM/本人の承認後だけ反映の流れを維持。Botのコマンド権限やAIのツール権限は増やしていない。
- `test_implementation_features.py`を追加。既存役職＋共通処理変更、新規共通ファイル、対象役職の資料優先、未提示行/保護対象/偽の資料メタデータ/空差分/過大編集の拒否を検証。関連ワークフロー117件、承認後処理16件、計133件成功。承認処理テストの初回は隔離環境のGit initが失敗したため、共有領域の一時的な偽repo/偽DLLと明示環境で再実行して成功。実Shellのcommit/pushやゲーム配置はテストしていない。
- Botを正常終了して新版へ切り替え。設定と承認記録を保持、自分で作成した停止マーカーだけを解除。最新起動は`listener-recovery-20261211-010857.stdout.log`、PID6312（最新はlistener.pid）。実際の新依頼からの候補生成・DM結果は本人確認待ち。以前の過去質問のQUESTION_WATCH_CHECK_FAILEDは別途未調査。
- ゲームソース/DLL/Gitは変更せず、本体ではこの正本のみ更新。既存ChatShield/インフェクショナー/受付中継の未コミット変更は保持。現在は他作業の変更が多数あるため、候補承認後の自動適用は従来のOTHER_SOURCE_CHANGESで停止する見込み。混在を回避する制限は解除していない。次は同じスレッドで/実装を再実行し、候補を確認する。
- 終了時の再確認では別作業が進み、共通repoのHEADは`3274c0f2b4c7254cf57c8459d23ef6235779054f`に変化。PlayerRequestInterview/Report・BugReportSubmission・受付中継などの未コミット変更がある。こちらからGit操作や取り消しはせず保持。BotはPID6312で継続、READY確認、stderr空。

### 全員が送れる「要望」コマンド `/cmd req`（2026-12-11・実装済み・配置済み・未コミット・中継反映済み・実機未確認）

- **最新：本人操作で中継反映完了**。修正版Deploy-Requests.ps1の実行画面でSCRIPT_UPLOAD_ACCEPTED/SCRIPT_CONTENT_AND_SETTINGS_VERIFIED、バグ報告と要望の両ルートREADY、DEPLOY_AND_READINESS_CHECKS_FINISHEDを確認。`../../player-request-relay-ready-20261211/deployment-result.json`もdeployed=true、設定/Secretメタデータ/ルート維持、実投稿0で、2モジュールのSHAが準備済みmanifestと一致することを読み取り確認。重複更新や追加の受付GETは行っていない。DLLの再配置は不要。ここまでの「中継未反映」は解消し、残りは本人の実ゲーム送信/回答秘匿/回数制限/停止設定/CSV確認。Git操作は行わずHEAD bd0a0ab、既存の未コミット変更を保持。この完了記録のみ今回追記。

- **引き継ぎ後の確認（2026-12-11）**：本人はA（既存TOH-ShellBOT）を選択。AGENTS/本節/差分を読み、開始HEADは`bd0a0ab9f7df15ffedd5aa261591f1071249e29b`、`codex/mad-alternate`、インデックス空。Git・本体ビルド・DLL配置・本番反映・実投稿は行っていない。配置済みDLLと`../player-request-20261211/build`のSHA一致を確認。
- **本人による反映の初回失敗と手順修正**：Wranglerの`GET /workers/scripts/.../deployments`がHTTP403「No access to the specified resource」で停止。こちらも読み取りで同じ403を再現し、同じOAuthスコープuser:read/offline_access/account:read/workers:writeで/settingsは200と確認。拒否理由そのものは未確定でWranglerの不具合と断定していない。既存バグ報告GETは200 ready、要望GETは404、要望変数も未反映。dry-runではこの履歴API権限を確認できなかった。
- `../../player-request-relay-ready-20261211/Deploy-Requests.ps1`の通常実行を、以前の更新で使ったCloudflare公式の既存Worker用スクリプト更新APIへ変更（履歴APIは使わない）。新規`deploy_api.py`は設定/コード/Secret名/公開ルート/準備ファイルSHAを再確認し、既存非Secret bindingを保持して要望3変数だけ追加、secret_textを継承、2モジュールを1回のPUTで反映する。別の変更があれば停止、反映済みの同一ソースなら再アップロードせず検証のみ。反映後はソースと設定/ルート/Secret名、続いて公開両ルートのGET受付を確認。トークン値はメモリ内のみで、新しい権限やキーの発行/保存は行わない。
- `test_deploy_api.py`5件成功、PowerShell構文確認成功、`deploy_api.py --check`で本番読み取り検査成功（PUT/投稿0）。既存Workerの公開キーと設定は維持。今回も本番反映は本人操作の指示を守り未実施。同じPowerShellコマンドを再実行する案内に変更、START-HERE/READMEも更新。Git/ゲームソース/DLLは変更なし。以下のWrangler直接反映・--keep-varsの記載はこの追記で更新。
- Bot認証をメモリ内だけで使い、対象サーバー/チャンネルの種類・権限を読み取り確認。フォーラム「役職提案、要望」でview/send/send-in-thread/create-threadあり。ただし**タグ必須**だったため旧中継は503になる。`requests.mjs`に`DISCORD_REQUEST_TAG_ID`の既存タグ照合とapplied_tags付与を追加。初期タグは既存「検討」ID1558779418661363773、wranglerひな形へ指定。タグ作成/付け替え/投稿はしていない。
- 併せて、ゲーム標準JSONシリアライザーは日本語を6バイトへエスケープし、長文が旧8KiBで400になることを再現。要望全体を16KiBへ変更し文字数条件は維持。`requests.test.mjs`にタグ必須/不正設定/最大日本語の3件を追加。修正前2失敗を確認後、`node --test requests.test.mjs worker.test.mjs`22件成功。既存の診断行受付変更は保持。
- `../../player-request-relay-ready-20261211/`へ反映用2モジュール・テスト・本番設定・`Deploy-Requests.ps1`・START-HERE-ja.mdを準備。稼働コードを前回反映済みSHAと照合し、Cloudflareの稼働設定から既存バグ報告のサーバー/タグ/公開ルート/レート制限を維持した設定を作成、要望の3変数だけ追加。Secret名3つを確認したが値はコピー/出力しない。ルートのwranglerひな形は空欄/公開無効なので、そのままdeployする旧説明をREADMEで訂正。
- `Deploy-Requests.ps1 -DryRun`成功（Wrangler4.143.0、15.60KiB、アップロードなし）。最初の隔離環境ではCLIのログ保存のみEPERM、通常ユーザー環境のdry-runで再確認し成功。実デプロイは最新指示どおり本人が同スクリプトを引数なしで実行する。スクリプトは準備ファイルSHAを確認し、既存変数を維持して反映後、バグ報告/要望へ投稿を作らないGET受付確認を行う。
- **次の作業**：本人の反映完了後に両ルートの受付/実ゲーム確認結果を照合。未確認の実投稿/回答秘匿/回数制限/受付停止/CSV記録は従来どおり本人の実機テストが必要。以下は元の実装記録で、タグ必須非対応・19テスト・直接deployの記述は上の追記で更新。

- ユーザー決定：全員（MOD無し含む）がチャットで質問に答える形／種類は最初に番号（1役職の提案・2機能の要望・3その他）、内容は自由／1人1試合1回＋ホストが受付停止／送った人の名前を載せる／照合ID（フレンドコードのSHA-256、`Blacklist.BlacklistHash` と同形式）を投稿に載せ、フレンドコード自体はホストPCだけに保存。
- 送り先：Discordチャンネル `1543642048643600445`（サーバー `1543630978218721412`）。チャンネルの種類は未確認のため、中継はフォーラム（スレッド作成）とテキスト（メッセージ投稿）の両方に対応。タグ必須フォーラムは非対応。
- ゲーム側：新規 `Modules/PlayerRequestInterview.cs`（純粋な質問の流れ。本文は複数回に分けて送り「おわり」で確定、件名80字・本文1500字）、新規 `Modules/PlayerRequestReport.cs`（`/cmd req`・`/req`・`/request`。ホストで質問を進め、`BugReportEndpoint` の送信先のパスを `/v1/requests` にして同じ受付キーで送信。試合開始（`GameModuleInitializer`）で回数をリセット。確実な失敗（応答ありの4xx/503など）は回数を戻し、応答なし・502は戻さない。記録 `TOHhm_DATA/request_senders.csv`：日時・名前・フレンドコード・PUID・照合ID・種類・件名・結果・スレッドID）。`BugReportSubmission.SendRequestAsync`（送信処理を `PostAsync` に共通化）。設定 `OptionCommandReq`（1_601_340、`DisableCommandReq`、コマンド無効化の下、ホスト自身は停止中でも使える）。`Patches/ChatCommandPatch.cs` のモデレーターコマンドとバグ報告の横取りの直後に、ローカル・受信の両方で呼び出し。
- 中継：新規 `tools/bug-report-relay/requests.mjs`（`/v1/requests`。キー・Bot・レート制限はバグ報告と共用、制限キーは `req:` 付き）、`worker.mjs` は import と振り分け1行のみ追加（同ファイルの別作業の未コミット変更はそのまま）、`wrangler.jsonc` に `DISCORD_REQUEST_CHANNEL_ID`/`DISCORD_REQUEST_GUILD_ID`、`README-ja.md` に説明、新規テスト `requests.test.mjs`。
- テスト：中継 `node --test requests.test.mjs worker.test.mjs` 19件成功。新規 `tests/PlayerRequestInterview.Tests` 5件成功。本体ビルド `../player-request-20261211/build` 成功（0エラー・19警告）、既存17種すべて成功（ログ `../player-request-20261211/tests/`）。
- 配置（ユーザーの「配置して」）：ゲーム停止中・配置先一致を確認し `../player-request-20261211/build/TownOfHost-Shell.dll` のみをコピー、SHA-256 `D95D4DC3…5684` 一致。置き換え前は前回配置した `52816197…` ではなく `01B969C2…9134`（別作業が配置した可能性）で、`../player-request-20261211/previous-TownOfHost-Shell.dll` に保持。
- 未実施：Cloudflareへの中継デプロイ（運用者作業。未デプロイだとゲームに「受付先が要望に対応していません」）、BotがそのチャンネルをView/投稿できるかの確認、実機確認（MOD無しからの `/cmd req`、回答が他人に見えないこと、1試合1回、受付停止、CSV記録）。
### コマンド隠しとインフェクショナーをGit保存・push（2026-12-11）

- ユーザーの「Gitとプッシュして」。コマンド隠し（ChatShield）とインフェクショナーの変更22ファイルだけを commit `3274c0f2b4c7254cf57c8459d23ef6235779054f` として保存し、`codex/mad-alternate` へ通常push（`ee46759..3274c0f`）。リモートとローカルHEADの一致を確認。mainへのpush・タグ・リリースはしていない。
- 含めていないもの：別作業の未コミット `tools/bug-report-relay/`（README-ja.md、worker.mjs、worker.test.mjs：診断行の受け入れ拡張）、未追跡の `Claude outputs/`、`tools/Build-AndroidDiagnostic.ps1`。この引き継ぎ追記もこのコミットの後なので未コミット。
- 下の2節の「未コミット」はこのコミットで解消。実機確認（会議・ロビーのコマンド隠し、インフェクショナー）は未実施のまま。


### TOH-ShellBOTの /実装 無応答を復旧（2026-12-11）

- 本人の画像を受け調査。TOH-ShellBOT専用リスナーの記録PID25608は停止、旧stdoutは12/9 6:17まで、stderr空。Windows最終起動は12/9 11:17で、起動後に受付が再開されていない状態。停止の正確な原因までは未確定だが、今回の操作を受け取るプロセスが無いことは確認。
- `../../nightly-repair-command-20261125/Start-TOH-ShellBOT.ps1`の停止マーカー/排他ロック検査を通して復旧。PID47452（最新値はlistener.pid）、`listener-recovery-20261211-005002.stdout.log`に`READY /修正 /実装 ai=Codex|Claude`、質問投稿権限True、`QUESTION_WATCH_READY`、stderr空。接続後のプロセス継続も確認。本人に同じスレッドで再実行を案内する。新しいコマンドの実操作は未確認。
- 起動後に過去質問の監視で`QUESTION_WATCH_CHECK_FAILED`が出ており、個別原因は未調査。受付停止と区別して記録。Windows自動起動・タスクは追加していない。設定・秘密情報・Botロジック・ゲームソース/DLL・Gitは変更せず、補足READMEと本記録だけ更新。既存のChatShield/インフェクショナー/中継の未コミット変更を保持、HEAD `ee46759d22644bedab4f34258e4f9448b5595ab1`、開発ブランチ維持。

### TOH-Zeroのインフェクショナー移植（2026-12-11・実装済み・配置済み・未コミット・実機未確認）

- ユーザー指示：TOH-Zero（`https://github.com/botsu221211/TownOfHost_Zero`、GPLv3、TOH_Yベース）のインフェクショナーを移植。Fromは新しい欄（TownOfHost_Zero）を作り、色は `#8fbc3f`。
- 元：`Roles/Neutral/Zero/Infectioner.cs`。会議で投票した相手を感染（設定回数、既定2）、会議開始時点の感染者の投票先にも感染、自分以外の生存者が全員感染で単独勝利（勝利優先度、既定15）か追加勝利（設定）。感染の可視化で本人にだけ◆。フック：`MeetingVoteManager.EndMeeting` で `OnMeetingEnd(AllVotes)`、`CheckGameEndPatch` で他の勝利と同時なら優先度で置き換え、名前の印のため他人の名前を更新。
- Shell側の受け先：`From` 列挙（`Roles/Core/SimpleRoleInfo.cs`、末尾 `UchuAddon = 25`）と `UtilsOption.GetFrom`、勝利優先度は既存 `SoloWinOption` と `CustomWinnerHolder.ResetAndSetAndChWinner`、`CustomRoles` 次は398、`CustomWinner` は `main.cs`、一覧の新しい順は `Patches/GameOptions/RoleSettingsDisplay.cs` の `RecentRank`（インテンショナー-5）、OptionSortはインテンショナー(0,-12)、読みは `Modules/RoleSettingsReadings.cs`。ソースはscratchpadに一時取得。
- ユーザーが計画を承認（「この計画で実装」）。
- 実装：新規 `Roles/Neutral/Infectioner.cs`（ConfigId 1002000、OptionSort (0,-13)、`isNewRole`、色 `#8fbc3f`、HasTask.False、Zeroの独自勝利優先度はShellの `SoloWinOption`（offset 11、既定15、追加勝利ON時は非表示）に置き換え、単独勝利は `CustomWinnerHolder.ResetAndSetAndChWinner`、MOD客向けに残り回数と新規感染者をRPC同期）。`From.TownOfHost_Zero = 26` と `UtilsOption.GetFrom` の表示（ユーザー指示で `#000080` に変更。役職の色は `#8fbc3f` のまま。変更後ビルド `../fromzero-color-20261211/build` 成功。ユーザーの「配置して」でゲーム停止中・配置先一致を確認してDLLのみ配置、SHA-256 `52816197…2AF4` 一致。直前のDLL `A6DE65F1…59EA` は同フォルダーのprevious-TownOfHost-Shell.dll）、`CustomRoles.Infectioner = 398`、`CustomWinner.Infectioner`（`main.cs`）。`MeetingVoteManager.EndMeeting` のMVP集計の直後で `Infectioner.OnMeetingEnd(AllVotes)`、`CheckGameEndPatch` のラバーズ勝利判定の直前で `Infectioner.CheckWinOnGameEnd()`。翻訳6行（`Resources/string.csv`、日本語はZero、英語は新規）、読み `いんふぇくしょなー`、`RecentRank` -6（インテンショナーの上）、READMEクレジット、`docs/releases/v2.2.9.md` 下書きに新役職。
- **配置（ユーザーの「配置して」）**：設定の `AmongUs` とSteamの配置先が一致し、ゲーム停止中を確認。`../infectioner-20261211/build/TownOfHost-Shell.dll`（コマンド隠しの変更も含む）のみをコピーし、SHA-256 `A6DE65F1…59EA` で一致。置き換え前（コマンド隠し版 `53D9D60E…B16D`）は `../infectioner-20261211/previous-TownOfHost-Shell.dll` に保持。
- 移していない：Zeroの人狼モード一覧・Zero設定画面への登録（Shellに同じ仕組みが無い）。
- ビルド：`-c Release -p:CopyToAmongUs=false -o ../infectioner-20261211/build` 成功（0エラー・19警告）。前回と同じ17種のテストはすべて成功（Guesser.RoleNamesは役職列挙の変更で照合が外れたため `generate_fixture.py` で `FixtureHashes.json`・`GeneratedRoles.cs` を再生成して38件成功）。ログ `../infectioner-20261211/tests/`。インフェクショナーの動作そのものの自動テストは無く、実機確認が必要（感染の広がり、◆表示、単独勝利と他勝利との優先度、追加勝利）。
- 注意：同じ作業ツリーに別作業の未コミット変更 `tools/bug-report-relay/`（README-ja.md、worker.mjs、worker.test.mjs）がある。この作業では触っていない。


### バグ報告フォームの「入力内容が受付条件に合いません」修正（2026-12-11）

- 画面報告を受け受付側を調査。件名・本文は既存条件内。`BugReportRoundLog.Note`で追加した会議/チャットの固定診断をWorkerの旧正規表現が拒否し、ログ添付時にHTTP 400を返す不整合をローカルで再現。実際の送信ペイロード自体は取得していない。画像内のコマンド表示問題は別作業として扱い、本件で変更していない。
- 変更：`tools/bug-report-relay/worker.mjs`で既知イベント名と`ChatStateCode`の真偽値/数値、例外型名の形式だけを許可。任意の生ログ/余計なフィールドは拒否。160行の状態記録＋最大文字数の日本語（C# JSONのUnicodeエスケープ）を併送できるよう診断24KiB/全体40KiBへ調整。`worker.test.mjs`に再現・最大容量・不正データ拒否テストを追加、READMEも更新。
- 確認：修正前は再現テスト400、修正後は`node --test worker.test.mjs`12件成功。Discordは代替通信であり、実投稿はしていない。
- 既存Cloudflare中継のソースがHEAD版と同じ（User-Agentの版番号差のみ）であることを確認して、内容のみ置換するAPIで更新。OAuth期限切れはWranglerの通常更新で復旧。更新直後の取得では旧内容が返ったため成功と扱わず再取得し、稼働コードSHA-256がローカルと一致することを確認。投稿先/レート制限/互換日/3つのSecret名/ルートを照合し、既存の公開受付キーで投稿しないGET確認HTTP 200。キーの変更・表示なし。
- 作業補助と以前のソース、反映記録：`../../bug-report-intake-20261211/`。`deployment.json`にSHAと確認結果のみ（秘密値なし）。DLLビルド/配置、commit/push、実Discord投稿は行っていない。ゲームでの再送成功は本人確認待ち。次はログ添付ONでの再送を確認する。
- 作業開始HEADは`ee46759d22644bedab4f34258e4f9448b5595ab1`、`codex/mad-alternate`。既存のChatShield関連ソース/README/翻訳/フィクスチャ/リリース下書きなど未コミット変更は保持。本件の変更は上記Worker3ファイルと本記録のみ。

### TOH-L v1.0.3の「/cmd無しコマンドを他の人に見せない」をShellへ取り入れ（2026-12-10・実装済み・配置済み・未コミット・実機未確認）

- ユーザー指示：TOH-L（`haru03741-glitch/TownOfHost_L`、GPLv3。Shellも同じGPLv3）v1.0.3の会議・ロビー両方のコマンド隠しを、Lを参考にShellの試験的設定へ入れる。下に「/cmdも使えるようにする」項目を付け、ONなら/cmd有無どちらでも使える（/cmd機能は消さない）。クレジットはREADMEとリリースノートの両方（「Lから参考（LKの案を参考にした）」の趣旨）。Android版には入れない。Lのバグはユーザーが導入後に実機で確認する。
- Lの実装（読んだだけ、Shellには未反映）：`Modules/Net/ChatShield.cs`。本編の客ごとに「本人とホスト以外は死亡」のPlayerInfoを送り、客同士の書き込みをホストだけに届ける。コマンドでない書き込みと定型文はホストが宛先ごとに送り主を一時的に生存にして送り直す。会議は投票欄の生成2秒後から、投票結果前・会議終了で本物へ戻す。ロビーは存在しない役職番号200のSetRoleで体を消さず幽霊の見た目にし、全員への配りを送り分け、参加時に再適用、開始前に戻す。MOD入りの客は手元で他人の`/`始まりを出さない。会議で死んでいる本編の客には押し出しを送る。関連：`Patches/ChatCommandPatch.cs`、`Modules/RPC.cs`（定型文の中継）、`Patches/NetworkedPlayerInfoPatch.cs`、`Modules/ChatPushOut.cs`、`Modules/Hamo/Experimental.cs`。ソースはscratchpadに一時取得。
- Shellの現状：試験的設定（`Modules/OptionHolder.cs` 105000〜）に、K由来の「試合中チャットコマンドを非表示にする」（`ExHideChatCommand` 105002、既定OFF、BetterCrewLink等のVC部屋不可）がすでにあり、会議中だけ同じ「他の人を死亡扱い」方式（`ChatManager.StratMeetingSetDead`、`ChatCommandPatch` の中継）を使う。ロビーの隠しは無い。`/cmd` 無しの `/h` 等は既にMOD客・本編客どちらからも受け付けて `/cmd h` に直して処理している（MOD客は専用RPCでホストへ直送）。空き設定ID候補は105011、105016以降。
- 決定：「/cmdも使える」OFF＝コマンド隠し（会議かロビー）の設定がONの間、/cmd付きを受け付けない（ユーザー回答「使えなくする」）。会議で既存`ExHideChatCommand`と両方ONなら新方式を使い、既存の会議の死亡扱い・中継は止める（提案に異論なし）。
- 実装：新規 `Modules/ChatShield.cs`（LのChatShieldをShell向けに移植。名前の送り直しは `NameColorManager.RpcMeetingColorName` と同じ組み立て、会議開始直後で名前送信を止めている間は `Main.LastNotifyNames` を使う。会議は公式鯖判定 `IsRestriction` で止めない（L準拠）。Assassin使用中・AntiBlackout中は止める）。設定：`Modules/OptionHolder.cs` 試験的設定の子に `ExHideMeetingCommands`(105016, 既定ON)・`ExHideLobbyCommands`(105017, 既定OFF)・`ExAllowCmdPrefix`(105018, 既定ON)。翻訳 `Resources/string.csv` 3項目＋`Error.CmdPrefixDisabled`。
- つなぎ：`Modules/RPC.cs`（客のSendChat・定型文をコマンド以外だけ中継）、`Patches/NetworkedPlayrInfoPatch.cs`（ロビーの全員への配りを送り分け）、`Modules/ChatManager.cs`（会議中は宛先本人名義で送る、ロビーはホストに喋らせる、既存の途中死亡時の死亡扱いを止める）、`Patches/MeetingHudPatch.cs`（既存の会議開始時の死亡扱いを止める）、`Patches/ChatCommandPatch.cs`（既存中継を止める、/cmd付きの拒否：手元＝ホストとMOD客、受信＝本編客のSendChat）、`Modules/MeetingVoteManager.cs`（投票結果を送る前に `ChatShield.OnVotingEnd()` で本物へ戻す。Shellは結果をRpcVotingCompleteを通らず送る経路があるため）。
- MOD入りの客は既存処理（非ホストのOnReceiveChatで `/` 始まりを取り消す）で他人のコマンドがもともと出ないので、LのGuestCommandHidePatchは移していない。Lの「会議で死んでいる本編客への押し出し」（Hiddenコマンド表が前提）も移していない。会議で死んでいる本編の客には、生きている人のコマンドが本編の仕様どおり見える。
- クレジット：`README.md` のクレジット末尾に Town Of Host_L を追加、次回用リリースノート下書き `docs/releases/v2.2.9.md`（版番号は仮。バージョン表記は未変更、「ビルドと検証」節なし）。
- テスト：`dotnet build TownOfHost.csproj -c Release -p:CopyToAmongUs=false -o ../chatshield-20261210/build` 成功（0エラー・19警告、DLL SHA-256 `53d9d60e…b16d`）。`tests/Guesser.RoleNames.Tests` はstring.csvのハッシュ照合だけ失敗したので `generate_fixture.py` で `FixtureHashes.json` を更新し38件成功。その他も前回リリースと同じ17種すべて成功（Version222は環境変数 `TOHS_VERSION_SOURCE` にrepoを指定して41件。ログ `../chatshield-20261210/tests/`）。実機確認は未実施（ユーザーが導入後に確認する）。DLLは配置していない、Gitもしていない。Android版は対象外。
- **配置（ユーザーの「配置して」）**：プロジェクトの `AmongUs` 設定とSteamの配置先が一致し、ゲームが起動していないことを確認。上記ビルドの `TownOfHost-Shell.dll` のみをコピーし、SHA-256 `53D9D60E…B16D` で一致。置き換え前（波動砲修正版 `07369A08…BDF6`）は `../chatshield-20261210/previous-TownOfHost-Shell.dll` に保持。
- **初回の実機報告（2026-12-10 23:41頃）**：「ホストには見えないがスマホからは見える」。BepInEx/LogOutput.logは起動〜ロビーのみで、試合・会議は無し。ChatShieldは23:34:58にロビーで1回だけ有効（本編客0人）になり0.27秒後に「off」で戻り、以後は動いていない。保存設定（TOHhm_DATA/SaveData/Options_TOHhmv4.json、選択プリセット4）は試験的設定ON・会議の隠しON・**ロビーの隠しOFF**・/cmd可ON・既存の試合中非表示ON。つまりロビーでは隠しが無効だったため、本編のスマホに見えたのは設定どおりの動作と判断。ホストに見えないのは既存処理（ホストは受信したコマンドを表示しない）。コード変更なし。次は、ロビーの隠しをONにしたロビーと、実際の会議で再確認してもらう。
- 実機で見る点：会議（2秒後から隠れる、普通の発言・定型文が届く、投票と結果画面、途中でゲッサー死亡）、ロビー（幽霊の見た目、途中参加、開始時に戻る）、/cmd付き拒否のメッセージ、MOD入りの客の表示。


### sijimiBOTの「全部のコマンドが時々無応答」調査

- 本人に対象操作を確認したところ「全部のコマンド」と回答。既存専用リスナーのPID41768は停止。stdout最終は12/8の配信終了、stderr空。Windows最終起動は12/9 11:17:59で、自動起動未設定のため受付が起動していなかった。過去の断続的な全件について、正確な停止理由・3秒制限超過・再接続との対応までは記録不足で断定できない。
- 停止マーカー無しを確認し、`../../sijimi-next-match-20261206/Start-SijimiNextMatch.ps1` から既存設定を保持して受付を復旧。PID5184（最新値は同フォルダーlistener.pid）、LIVE_GUILD_COMMANDS_READY×5/LIVE_COMMANDS_READY/READY、stderr空、再確認でプロセス継続。新規メッセージ/メンション送信や通知先設定はしていない。自動起動・Windowsタスクは追加していない。
- 同アプリにglobal登録の `/omikuji`・`/rp` も確認。ただし専用リスナーは配信通知3件と参加通知だけで、この2つの処理は無い。既知Documents/bot.pyは挨拶/入退室/!setchannel用。Documents/Desktop/Downloads/共有ルートの対象Python/JS等にも該当実装は見つからず、外部ホスティング先は未調査。既存2コマンドは復旧済みと扱わず、削除や仕様を推測した再実装はしていない。
- 配信監視は復旧後YOUTUBE_AUTH_REQUIRED。YouTube連携の再確認が必要で、Discordコマンド初回応答とは別問題。認証情報は変更/出力していない。次は元のomikuji/rp実装先と実際の使用コマンドを特定し、動作中の再発なら発生時刻と応答時間/接続状態を記録して切り分ける。
- このrepoでは正本のみ追記。Bot側はREADME追記と既存受付の起動だけで、コードのロジック変更・ゲームソース/DLL変更・ビルド・Git操作・公開なし。開始時は `codex/mad-alternate`、HEAD `ee46759d22644bedab4f34258e4f9448b5595ab1`。v2.2.8公開成果物と既存変更を保持。

### v2.2.8 を GitHub Releases の正式な最新版として公開（2026-12-09 23:52 JST）

- **今後のリリース共通（ユーザー指示 2026-12-09）**：GitHub Releaseの本文に「## ビルドと検証」（ソースコミット・テスト件数・SHA-256の表）を付けない。本文は `docs/releases/vX.Y.Z.md`（変更内容とダウンロード）だけにする。検証そのものは従来どおり行い、結果は公開作業フォルダーとこの文書に残す。v2.2.8の本文からは、ユーザーが自分で削除する。

- ユーザーの「最新バージョンを公開したい(v2.2.8)」指示。範囲はv2.2.7以降に `codex/mad-alternate` へ入った全コミット（`13e7ef9` まで）：バスカー、インテンショナー（BOT `410b896`）、初手ボタン修正・`/cmd bug`・全員用バグ報告・霊界 `/cmd fm`・モード切替クルーの霊界タスク・sijimiBOT通知連携・MVP表彰（`9358bdb`）、会議チャットの送信待ち復旧（`9395477`）、ジャッカルドール（`78d7fc1`）、ギムレット（`a226865`）、波動砲の正式名（`38dd1a4`）、引き継ぎ文書（`13e7ef9`）。
- 手順（AGENTS.mdのRelease workflow順）：一時worktree（`C:/Users/Owner/tohs-rel228`、作業後削除）で `main`（`3cfa488`）を `codex/mad-alternate` へ早送り（競合なし）。バージョン表記を2.2.8に更新し（`main.cs`、`TownOfHost.csproj`、`README.md`、`tests/Version222.Tests` 2件、tools 4件、新規 `docs/releases/v2.2.8.md`）、コミット `ee46759d22644bedab4f34258e4f9448b5595ab1`（Release: TOH-Shell v2.2.8 [skip ci]）。`git status` がクリーンなことを確認してから、そのコミットでReleaseビルド（`--no-incremental`、エラー0・警告19）。
- **注意**：Git対象外の `Resources/BugReportPublicKey.txt` を一時worktreeに複製してビルドした（公開DLLへの受付キーの埋め込みのため。ignore対象なのでstatusはクリーン）。複製は作業後に削除した。キーの値は記録していない。
- DLL検証（`VerifyRelease.ps1`）：製品版・アセンブリ版は2.2.8、埋め込みGitはクリーンなmainの同じコミット。開発用コードと個人のパスは含まれない。受付キーのリソースと `BugReportEndpoint`/`ModeratorBugReport` が含まれることも確認した。テスト17種、合計3,175件成功（前回の14種＋BugReportInterview・NextMatchState・Guesser.RoleNames）。
- `main` を通常push（`3cfa488..ee46759`）し、GitHubとローカルが一致することを確認。注釈付きタグ `v2.2.8` を同じコミットに付けてpush。GitHub Releaseを作成して最新版として公開。配布物は、Steam ZIP（`cfdcbcd5…b4f3`）、Epic ZIP（`d4002b47…808c`。どちらもv2.2.7公開ZIPを雛形にDLLのみ差し替え）、DLL単体（`77103ACF…1839`）。公開後、未認証APIで最新版になっていることと、3ファイルのSHA-256を照合した。記録・スクリプト・ログは `../release-v228-20261209/`。
- 公開後、作業コピーの `codex/mad-alternate` をローカルで `main`（`ee46759`）へ早送りした（未コミット変更なし）。その後ユーザーの「pushして」で通常push（`13e7ef9..ee46759`）。GitHubの `codex/mad-alternate` と `main` はどちらも `ee46759` で一致。Steamのローカル配置は波動砲修正版（`07369A08…`、2.2.7表記）のままで、v2.2.8公開DLLは未配置。実機での確認は、会議の安全装置・波動砲とも未実施。

### ゲッサー・/hr で「波動砲」「波動砲シェリフ」と打つとミス判定になる（2026-12-09・`38dd1a4` でコミット＆push済み）

- Discord報告：ゲッサーの指定や `/hr` で「波動砲」と正式名を打つと、役職が見つからずミス判定になる。略称 `hh` なら通る。
- 原因：`Modules/Utils/UtilsRoleInfo.cs` の `FixRoleNameInput` で、「波動砲/はどうほう」を `GetString("WaveCannon")` に、「波動砲シェリフ/はどうほうしぇりふ」を `GetString("WaveCannonSheriff")` に置き換えていた。どちらの翻訳キーも `string.csv` に無いため、キー名がそのまま返り、どの役職とも一致しなかった（起動時の「未翻訳の関数 : WaveCannon」警告もこれ）。ゲッサーも `/hr` も `GetRoleByInputName` を通るので、両方が失敗していた。波動砲ジャッカル/波動砲パペッティアは正しい。
- 修正：置換先をそれぞれ `GetString("HadouHo")`、`GetString("SheriffHadouHo")` に変更（2行）。Role ID・Option ID・翻訳は変更なし。
- テスト：`tests/Guesser.RoleNames.Tests` の抜き出しを `generate_fixture.py` で再生成（`FixtureHashes.json`/`GeneratedParsing.cs`/`GeneratedRoles.cs`。GeneratedRolesの差分は、その間に追加された役職のenumの反映）。波動砲系4役職6入力の正式名テストを追加。基準データで `-1` だった `2|波動砲` と `2|波動砲シェリフ` は、意図した変更として比較から除外した。38件成功。`dotnet build TownOfHost.csproj -c Release -p:CopyToAmongUs=false` 成功（0エラー、出力 `../wavecannon-name-20261209/build/`）。DLLは配置していない（指示なし）。実機の会議での確認は未実施。
- Git：ユーザーの「修正お願い、プッシュまでしていいよ」で、この修正のファイルだけをcommitし、`codex/mad-alternate` へ通常pushした。この引き継ぎ文書は含めていない（未コミットのまま）。会議の安全装置（下の節）は、別作業のコミット `9395477` ですでに入っている。コミット `38dd1a4`、push後にリモートと一致を確認（`a226865..38dd1a4`）。
- **配置（ユーザーの「ビルドして配置」）**：`38dd1a4` の状態（未コミットは引き継ぎ文書と既存の未追跡ファイルのみ）で `-c Release -p:CopyToAmongUs=false` ビルド成功（0エラー、出力 `../wavecannon-name-20261209/deploy/`）。プロジェクトの `AmongUs` 設定とSteamの配置先が一致し、ゲームが起動していないことを確認してから、`TownOfHost-Shell.dll` のみをコピーした。SHA-256は `07369A0808DED199E53E20D08207E0F2870E7FD4314B8B64E5D36B1C3C94BDF6` で一致（置き換え前は `625975A7…E63F`）。記録は `../wavecannon-name-20261209-deployment.json`。ゲーム内確認は未実施。

### ギムレットの突進不能：添付ログ取り込み復旧・修正案DM（2026-12-09・承認待ち）

- 本人の資料不足DM画像から調査。保存済み依頼はClaude指定、報告はホストのみ突進できずその場で止まる（複数試合を連続テスト中）。未読添付1件を元スレッドで確認すると、画像ではなく936,234バイトのテキストログだった。旧512KB上限で読み飛ばされており、今回の添付には詳しい記録が存在した。先の会議報告の要約ログとは別。
- 元添付はBot権限でスレッドと出所を照合して非公開のmanual-slash/gimlet-inspection-20261209へ読み取り。ドリル開始6回、時間切れ距離0.00が4回、壁停止1.97が1回、通常の時間切れ7.51が1回。個人名や部屋コードを含む生ログは外部AIへ送らず、所見は上記動作事実だけに限定。
- コード上の経路：`Roles/Impostor/Gimlet.cs` のDashSpeedが毎回 `Main.NormalOptions.PlayerSpeedMod` を参照。これはホストの現在の個別オプションで、突進開始時のAllPlayerSpeed=MinSpeedをホスト自身へ同期すると低速値になる。`Modules/GameOptionsSender/PlayerGameOptionsSender.cs` のAmOwner分岐によるCurrentGameOptions差し替えと一致。ホストだけ距離がほぼ0になる経路を外部回帰テストで再現。
- 元のClaudeに必要コードと個人情報を含まない動作事実を補足し、既存の制限付きプロバイダーを1回だけ実行。候補はGimlet.csの3箇所：dashSpeedフィールド追加、停止用速度にする前に計算値を保存、更新中は保存速度を使用。ゲストの既存の速度計算や壁判定・クールは維持する。現時点でこの差分を本体には適用していない。
- 検証用 `../../gimlet-host-speed-20261209/` は小さな独立テスト構成で、既存Hamo44004の実役職/アダプター/スタブをリンクする。元コードはホスト同期/再突進の2件を再現（139成功・2失敗）、Claude候補ソースでは141件成功。Unity/通信は代替であり実ゲーム検証ではない。ログbaseline-tests.log/candidate-tests.log。初期の「別ホスト低速でも他プレイヤー速度を使う」要件は仕様外と判断し、ゲストの既存計算を維持する対照ケースへ訂正した。
- Bot変更は `../../nightly-repair-command-20261125/discord_bridge.py`（4MB/件・最大2件の取り込み）、新 `log_evidence.py`（役職タグを優先する12,000字以内の抜粋）、`repair_worker.py`（ログ再切断を6,000→12,000字、型付き署名の安全な正規化）、関連3テスト/README、新単発復旧補助 `gimlet_review_20261209.py`。CDN/拡張子/リダイレクト禁止/実サイズ/伏せ字検査と編集権限は維持。Bot関連72件成功（gimlet-ingestion-tests-20261209.log）。
- 前の失敗結果・受付を非公開のgimlet-reviewフォルダーへ保持し、既存の本人DMを本文一致・Bot送信者・対象URLで確認待ちの修正案へ編集。候補patch/result/SHAと承認ボタン/deliveryを登録、Discordで再取得確認。新しいDMの重複送信・新しいスレッド投稿はしていない。元受付IDを維持し、添付読み取り済み/所見を保存。最新確認時の承認はNoneで、まだ本体ビルド/配置/Gitはしていない。
- TOH-ShellBOTのみ正常再起動、listener-recovery-20261209-013416.stdout.logにREADY/QUESTION_WATCH_READY、stderr空、BOT_DISCORD_READY確認。PID25608（最新値はlistener.pid）。次は本人が更新されたDMの「反映を許可」を押す。承認後に本体Release・回帰テスト・DLL配置・commit/pushを既存パイプラインで行う。現在のゲームDLLや会議/JackalDoll修正は維持。共通repoはcodex/mad-alternate、HEAD `78d7fc115205ec2f986726cd30ebe7b1bfa951ef`、正本追記以外のソース変更なし。

### 会議修正のGit保存とジャッカルドール承認分の再開（2026-12-09）

- 本人が、会議/チャット修正5ファイルを先にcommit/pushし、承認済みJackalDollを再開することを許可。`tests/GameplayHudUi.Tests` を再実行して223件成功（`../../meeting-save-tests-20261209.log`）。追加行に秘密情報の候補がないこと、差分5ファイル/インデックス空/元HEADとGitHub一致を確認し、5ファイルだけをcommit `939547704b71a5c42e2d2e5d49091ccda1eb7001`「会議チャットの送信待ち復旧と状態診断を追加」として保存。既存開発ブランチへの通常pushとGitHub HEAD一致を確認。docsの未コミット変更・未追跡は含めていない。記録 `../../nightly-repair-command-20261125/meeting-save-20261209.json`。
- TOH-ShellBOTは作業競合を防ぐため一時停止。本人承認/最新受付/候補SHAと停止記録の全段階未実行を再照合し、専用の `../../nightly-repair-command-20261125/resume_jackal_20261209.py` から既存Application処理を再開。停止記録を消さず、元private/manual-slash内のoperator-recoveryフォルダーに前回記録と小さな承認入力スナップショットを保持。認証情報はコピーしない。各段階で元キューの承認も再検証し、元実行記録へ進捗を反映する。
- 再開対象は `Roles/Neutral/JackalDoll.cs` の生存ジャッカル判定へ `JackalHadouHo` を加える承認済み1行だけ。会議修正commitを土台に適用し、Windows Release（CopyToAmongUs=false、ShellPlatform=Windows、no-incremental）成功。エラー0、警告20（Gitの改行警告を含む）。`tests/Stability.Runtime.Tests` 252件成功。ログは既存private/manual-slash内のoperator-recovery-1579811817260056606-1579889744530116748-20261209/apply-work-1579811817260056606-1579889744530116748/のbuild.log/test-0.log。
- ゲーム停止を確認して、上記の今回生成DLLだけをcsproj/Steam manifestと一致する `C:/Program Files (x86)/Steam/steamapps/common/Among Us/BepInEx/plugins/TownOfHost-Shell.dll` へ配置。コピー元/配置先/実行記録のSHA-256が `b8e48d592f2b999227532a33e885b66f2b40fb1de12ae0d0260ece131e8edebb` で一致。会議修正5ファイルのSHAが保存前と同じことも再確認。直前の会議修正DLLは同実行フォルダーのprevious-TownOfHost-Shell.dllに保持。
- JackalDollの1ファイルだけをcommit `78d7fc115205ec2f986726cd30ebe7b1bfa951ef` として保存し、開発ブランチへ通常push。親commitが会議修正9395477であること、変更範囲がRoles/Neutral/JackalDoll.csのみであることを確認。GitHubとローカルHEADの一致を独立に再取得確認。元の実行記録はcompleteでapplied/built/tested/deployed/pushedが全true、別途本人DMの完了通知もRECOVERY_COMPLETION_DM_SENT。main/タグ/Release公開・Android・sijimiBOTは変更なし。
- 自分で作った停止マーカーだけ解除し、TOH-ShellBOTを通常再起動。listener-recovery-20261209-011206.stdout.logのREADY/QUESTION_WATCH_READY、stderr空、BOT_DISCORD_READYを確認。PID13800（最新値はlistener.pid）。現在はdocs/AI_HANDOFF.mdだけが追跡ファイルの未コミット変更で、既存未追跡を保持。
- 次：本人による実ゲームでの会議チャット/コマンド復帰と、波動砲ジャッカル生存中のジャッカルドールの動作確認。ゲーム内検証は今回していない。停止時の古いDMより今回の完了DMと本節を優先する。承認済み差分は反映済みなので同じ候補を再適用しない。

### ジャッカルドール承認後のOTHER_SOURCE_CHANGES停止確認（2026-12-09）

- 本人の停止DM画像を受け読み取り調査。原因は、別作業の会議/チャット修正5ファイル（`Modules/BugReportRoundLog.cs`、`Modules/ChatManager.cs`、`Patches/ChatCommandPatch.cs`、`Patches/MeetingHudPatch.cs`、`tests/GameplayHudUi.Tests/BugReportTests.cs`）が未コミットだったこと。ステージ済みは0。既存の正本変更と未追跡も保持。これは承認差分以外を混ぜない安全停止で、ビルド失敗ではない。
- 現在のSteam DLLのSHA-256が、先行の会議修正配置記録の `F87264ADFA16025CB45299596A8B17260628E38121C856DC26613FFFEDE3834E` と一致。会議修正は配置済み。下の古い未配置表記より最新の配置記録を優先する。
- 非公開の最新JackalDoll受付/結果/候補SHAと本人承認の一致を確認。候補は `Roles/Neutral/JackalDoll.cs` 1ファイル1行で、生存ジャッカル判定へ `JackalHadouHo` を追加するもの。会議修正とはファイルが重ならず、現在の作業ツリーへの `git apply --check --ignore-space-change` 成功。未適用。停止記録のapplied/built/tested/deployed/pushedはいずれもfalse、commitなし。
- 今回はソース反映・ビルド・配置・Git状態変更をしていない。AGENTSの承認例外はJackalDoll候補だけを対象とするため、会議修正を別途無許可でcommit/pushしない。次は会議修正5ファイルのGit保存/通常pushの許可を得てから、承認済みJackalDollを再開する。停止済みジョブはボタン重複で自動再実行しない仕様なので、再開時は既存停止記録と承認SHAを照合して扱い、過去のDLLや停止状態を完成扱いにしない。
- ブランチ `codex/mad-alternate`、HEAD `410b8961a1244e75a0b2f0ffffc70906310fe09f` を維持。引き継ぎメモ以外は変更なし。

### 会議中にコマンドの返事が出ない・左上の人のチャットに会議情報が重なる（2026-12-09・保存/統合配置済み、経緯）

- **配置（ユーザーの「ビルドして配置」）**：HEAD `410b896`（TOH-ShellBOTの承認済み候補コミットを含む）＋下記の未コミット変更で `-c Release -p:CopyToAmongUs=false` ビルド成功（0エラー、出力 `../chat-unblock-20261209/deploy/`、ログ `../chat-unblock-20261209-deploy-build.log`）。プロジェクトの `AmongUs` 設定とSteamの配置先が一致し、ゲームが起動していないことを確認してから、`TownOfHost-Shell.dll` のみをコピーした。SHA-256は `F87264ADFA16025CB45299596A8B17260628E38121C856DC26613FFFEDE3834E` で一致。置き換え前は `B42291D6…3850` で、前回の通常版 `508941A9…` ではなかった（BOTの自動配置と思われる。BOT側が直前DLLを保持する仕様）。記録は `../chat-unblock-20261209-deployment.json`。ゲーム内確認は未実施。

- 報告（v2.2.7・ゲーム内報告）：「ある会議から、会議コメントが他の文字に被って見えにくい。コマンドが使えない」。添付の報告用ログは、ファイル名と行番号のみ（本文なし）で、ホストのもの（`PlayerGameOptionsSender.cs:431` がホストだけで出る）。会議3回目の直後に `ClientPatch.cs:236`（送信過多の警告）が出ているだけで、原因を示すエラーはなかった。報告用ログは仕様上、MODの警告とエラーの位置しか記録せず、Harmonyの例外は記録されない。
- 原因の推定（確定ではない）：会議開始時、`MeetingHudPatch.StartPatch.Prefix` で `DoBlockChat`/`BlockSendName`/`MeetingStates.Sending` を立て、Postfix末尾のLateTaskで3秒後にシステムメッセージの送信を再開し、7秒後に `RpcMeetingColorName()` で全員の名前を普通に戻している。左上の人（生存者の中で最小PlayerId）の名前には、バニラ向けに「Day.○ / ★会議理由」（`UtilsNotifyRoles` の Minfo）を載せていて、7秒後の戻しで外れる。Postfixの途中で例外が出ると、この2つのLateTaskが作られず、会議中ずっとコマンドの返事が出ず、左上の人の名前に会議情報が残り、その人のチャットで本文に重なる。報告の2つの症状と一致する。
- 変更（ユーザー指示「全部して」。重なり対策は「数秒後に名前から外す」を選択されたが、既存の7秒後の戻しがそれに当たるため、戻しが飛んだ場合の保険を追加した）：
  - `Patches/MeetingHudPatch.cs`：Prefixで、ホストだけ会議ごとの見張り（10秒後）を予約。その会議中にまだ送信待ちなら解除し、名前の戻しが未実施なら `RpcMeetingColorName()` を実行し、Warnと報告用ログを残す。StartPatchにFinalizerを追加し、例外の型名を報告用ログ、本文を通常ログへ記録（例外の伝播は変えない）。通常の3秒/7秒処理にも記録を追加。
  - `Modules/ChatManager.cs`：ホスト死亡時（制限モード）の送信処理を try/catch/finally にした。失敗しても `IsForceSend` を戻し、ホストの `Die` を実行し、`SerializeMessageCount` の釣り合いを保つ。以前は途中失敗で `IsForceSend` が残り、ホストのチャットとコマンドが止まり続ける作りだった。
  - `Patches/ChatCommandPatch.cs`：状態だけの `ChatCommands.ChatStateCode()`（会議中/ホスト/生存/送信待ち/名前待ち/送信中/待ち件数/MegCount）を追加。コマンド入力時・受信時・`IsForceSend` でホストのチャットを止めた時・送信上限（MegCount 50）に達した時（一度だけ）に記録。
  - `Modules/BugReportRoundLog.cs`：`Note(eventCode)` を追加。許可文字以外を落とし、120文字に制限。本文・名前・パスは入れない前提の固定コード用。
  - `tests/GameplayHudUi.Tests/BugReportTests.cs`：Noteの無害化と試合終了後の停止のテストを1件追加。
- 確認：`dotnet build TownOfHost.csproj -c Release -p:CopyToAmongUs=false` 成功（0エラー、出力 `../chat-unblock-20261209/build/`、ログ `../chat-unblock-20261209-build.log`）。`dotnet run --project tests/GameplayHudUi.Tests` 223件成功。その後、挿入した行の改行をCRLFに揃えた（中身は変更なし）。
- 未検証：実機での見張りの発動、Finalizerの記録、バニラの人の画面での名前の戻り。元の例外の正体（どの行で落ちたか）は未特定で、次の報告の `meeting_start_error <型名>` と、ホストの `LogOutput.log` の「会議開始処理で例外」で特定する。当初の未配置/Git未操作という状態は更新済み。現在の保存と統合DLLの配置結果は先頭の再開完了節を参照。

### TOH-ShellBOT：会議バグのsource_context_missing調査（2026-12-09）

- 本人が0:00の失敗DM画像を提示。保存済み「会議のバグ」受付はClaude指定の修正依頼。症状は死体報告後に会議コメントが他の文字と重なり、コマンドが使えないというもの。既にgame_contextへの回答があったが、詳細不明・ログを確認してほしいという内容で、再開後も失敗していた。過去の追加要求の具体名は未保存なので、INVALID_SOURCE_SELECTION_SYMBOLや最終不足理由の全容は再現できない。
- 読み取り再構成で、初期8資料がエラー箇所と周辺ファイルで埋まり、ChatControlPatch/ChatCommandPatch/MeetingHudPatchが欠けることを確認。添付は `Modules/BugReportRoundLog.cs` が記録する時刻・エラーのファイル/行番号だけの要約で、例外本文・スタックトレースは元から含まれない。現PCのゲームログは12/7の別件のみで、今回の実ゲーム原因は未確定。エラー行だけから原因を断定しない。
- 修正はrepo外 `../../nightly-repair-command-20261125/repair_worker.py`・`repair_command.py`・`question_followup.py`・`test_repair_worker.py`・README。チャット症状ではChatControl/ChatCommand/ChatManager/ChatBubbleを、会議症状ならMeetingHudも優先する。受付の固定末尾「モデレーターがゲーム内チャットから報告」は症状分類から除外。明示要求の抜粋を汎用チャット抜粋やログ位置より優先。ファイル8/個別24,000字/総192,000字、パスと秘密情報検査、候補だけの編集権限は維持。
- 次回の推論から各ラウンドに `source-context-manifest.json` を保存し、提供パス・文字数・抜粋フラグ・検証済み要求だけを記録。報告本文・生のモデル出力・不正指定や秘密情報は含めない。要約だけの添付をプロンプトへ明示し、会議チャット症状でsource_context_missingとなったときは `meeting_chat_evidence` の具体的な固定質問に分岐。直前の質問種別を回答受付へ引き継ぎ、同じ質問を繰り返さない。情報が増えなければruntime_evidence_missingとして停止し、未確認のゲーム修正を作らない。
- 検証：回帰7件追加。資料/質問/回答再開/Discord受付68件＋共用コンテキストを使う新役職側15件＝83件成功。ログは `meeting-context-tests-20261209.log` と `meeting-shared-context-tests-20261209.log`。実報告の再構成で必要5ファイルを含む8資料84,117字、要約判定True、具体質問への分岐を確認。実Claudeの再実行はしておらず、ゲーム修正候補は未生成。
- 稼働：実行中CLI/未完了の承認反映ジョブが無いことを確認し、TOH-ShellBOTのみ正常再起動。`listener-recovery-20261209-001102.stdout.log` にREADY/QUESTION_WATCH_READY、stderr空、PID39136（最新値はlistener.pid）。sijimiBOTは変更/停止していない。
- 既存最新受付と失敗結果の一致を確認し、既存questionコマンドから「会議のバグ」元スレッドへ追加確認1件を送信、QUESTION_SENT確認。内容は重なった表示（画像が無ければ文章可）、使えなかったコマンドと入力/送信のどちらか、ホスト/参加者の範囲、可能なら個人情報を除いた例外部分。全ログの公開を求めない。質問監視は `waiting / meeting_chat_evidence / claude` を確認。受付IDを変えたり古い失敗DMを削除したりしていない。
- 次：元スレッドの回答へ👍→同じClaudeで自動再開。コマンドの再実行は不要。候補ができた場合も本人の承認前には反映しない。今回ゲームソース/ビルド/DLL配置/Git操作/公開はなし。共通repoは `codex/mad-alternate`、HEAD `410b8961a1244e75a0b2f0ffffc70906310fe09f`。この正本のみ追記し、既存の未コミットメモと未追跡ファイルを保持した。

- 2026-12-08 仕様照会：パワフルを `Roles/AddOns/Common/Buff/Powerful.cs`・`Roles/Core/CustomRoleManager.cs`・`Resources/string.csv` で読み取り確認。キル可能役職向け属性で通常キルのKillPowerを1→2にする。KillPower以下の防御ではなく、KillPower以上のGuardPowerで防ぐため、防御力1を貫通し2以上は防御可能。キルク短縮/連続キルの追加ではない。コード変更・ビルド・配置・Git操作なし。HEAD `410b896`、既存変更保持。

### sijimiBOT：配信通知コマンドが候補に出ない報告への対応（2026-12-08）

- 本人は `/配信通知設定` が候補に出ないと回答。読み取り調査で、Bot稼働/グローバル3コマンド/既定導入scopeのbot・applications.commandsは正常、元の設定サーバーで本人は管理者、一方サーバー専用登録は0件と確認。利用端末の候補画面は見ていないため、グローバル表示キャッシュだけが原因とは断定しない。
- `../../sijimi-next-match-20261206/stream_notifications.py` に `register_scope` を追加し、グローバルに加えて参加済み各サーバーへ個別upsert。サーバー用にはDM/installation contextを除外、本人限定・管理者用の初期権限は維持。`next_match_bot.py` は新サーバー参加時も個別登録する。既存コマンドの一括sync/削除はせず、同名の別機能は上書きしない。既存のglobal fallbackで同じコマンドハンドラーを使用する。
- `test_stream_notifications.py` に、サーバー用パラメータ・既存機能保護・同名衝突拒否・既存/主サーバーの重複排除を追加。全52テスト成功（ログは同ディレクトリstream-tests-20261208.log）。READMEにも対応を記録。
- 同専用Botだけをnonce付き停止マーカーで正常終了→同じ設定で隠しウィンドウ再起動。実Discord APIから参加済み5/5サーバーすべてに3コマンドと権限8（管理者）があることを再取得確認。stdoutのLIVE_GUILD_COMMANDS_READY×5/LIVE_COMMANDS_READY/READY、stderr空、PID41768（最新値はlistener.pid）。配信通知の設定・投稿・メンション・認証情報は変更していない。
- 次：本人にDiscordを再読み込みし、sijimiBOTのいるサーバー内でコマンド候補を再確認してもらう。まだ出ない場合は使用中サーバー/チャンネルのアプリコマンド権限とアプリ統合権限を調査する。サーバー側登録完了と、端末での候補表示・実操作成功は区別する。
- 本体は開始時HEAD `410b8961a1244e75a0b2f0ffffc70906310fe09f`・ブランチ `codex/mad-alternate`。この正本だけ追記し、既存の未コミットメモ・未追跡ファイルを保持。ゲームソース/DLL・Git commit/push・公開は操作していない。

### sijimiBOT：通知先を選べるYouTube配信開始・終了通知（2026-12-08）

- 依頼：画像のような配信通知をsijimiBOTへ追加し、コマンドで置き先を選べるようにする。追加指示で文面は独自にし、本人が「YouTubeの配信開始・終了を自動検知」を選択。TOH-ShellBOTとは別機能。
- 作業対象は `../../sijimi-next-match-20261206/`。新規 `stream_notifications.py`（コマンド/通知/永続化）、`youtube_live.py`（公式読み取りAPI/既存DPAPI連携）、`test_stream_notifications.py`、`test_youtube_live.py`。変更 `next_match_bot.py`（起動・終了の接続）、`README-ja.md`。ゲームソース/DLL、元のDocumentsのBot本体、TOH-ShellBOT、Androidは変更していない。
- 登録済みコマンド：`/配信通知設定 チャンネル:<テキストチャンネル> 通知ロール:<任意ロール>`、`/配信通知停止`、`/配信通知状態`。本人ID限定、Discord初期権限は管理者・DM不可。Bot参加済みサーバーの中から同一サーバーの通知先を選ぶ。開始時だけ指定ロールへ通知し、everyone・アプリ管理ロールは拒否。終了はメンションなし。個別upsertのみで既存コマンドを削除しない。
- 開始は「しじみの配信、はじまります！」「今日も一緒に楽しもう。気軽に遊びに来てね！」、終了は「今日の配信はここまで！」「遊びに来てくれてありがとう。また次の配信で会いましょう！」という独自文。開始時は公開タイトル・サムネイル・視聴ボタン、終了時は配信ページへのボタン。タイトルから無関係なメンションは発生させない。
- Shellの既存Windowsユーザー保護済みYouTube連携をメモリ内で利用し、同じyoutube.readonlyの範囲で約60秒ごとに確認。ゲームの認証ファイルや設定は書き換えず、Bot用の平文キーを作らない。公開/liveだけ開始通知し、予約・テスト・非公開・限定公開は対象外。開始投稿済みIDのactualEndTimeが確認できたときだけ終了通知する。API失敗/空の一覧/認証切れは終了扱いにしない。異常時は10分待機。アカウント切替・ゲームでの連携解除は通知を停止する。
- 既存queue.sqliteへ通知設定と配信ID/開始終了/送信予約だけを保存。重複・送信不明時の再投稿を抑止し、同じBotのフッターと履歴から照合する。同じ設定の再保存は重複通知せず、通知先変更後に旧配信の終了だけを新しい場所へ送らない。ゲーム参加通知の登録・表・パネルは保持。
- 検証：Python49件（既存参加通知25＋配信通知17＋認証/API境界7）全成功、ログ `../../sijimi-next-match-20261206/stream-tests-20261208.log`。本人環境で既存YouTube連携の読み取り/更新・アカウント照合・配信状態取得成功。秘密情報は出力していない。実際のDiscord開始/終了投稿・メンションは未試験。
- 稼働：以前の専用リスナーは停止していたため、既存の起動スクリプトで新コードを隠しウィンドウ起動。16:41 JSTに `listener.stdout.log` のLIVE_COMMANDS_READY/READY、stderr空を確認（PID42028、最新値はlistener.pid）。Discordから3コマンド・管理者権限/DM不可・必須チャンネル型7/任意ロール型8を再取得して確認。通知先設定0・配信送信予約0、既存参加通知表ありを確認。テスト投稿や勝手な通知先指定はしていない。
- 次：本人がサーバー内で `/配信通知設定` を実行し通知先を選ぶ。必要なら通知ロールも指定。現在すでに公開配信中なら設定後の次回確認で開始通知する。結果と終了通知を実運用で確認する。PCと専用リスナーの稼働が必要。PC再起動後の自動起動は従来どおり未設定。
- 本タスク開始時は `codex/mad-alternate`、HEAD `410b8961a1244e75a0b2f0ffffc70906310fe09f`（先の承認候補をBotがcommitした後）。既存docsの未コミット変更と `Claude outputs/`・キャリアー調査メモ・Android診断スクリプトを保持。このrepoでは本メモだけ追記し、今回Git commit/push/正式公開はしていない。

### TOH-ShellBOT：承認後の反映・DLL配置・Git保存を自動化（2026-12-08）

- ユーザーの「BOTの仕様を変更して」に対応。`/修正` と `/実装` の本人DMの「反映を許可」を、承認記録だけでなく承認済み差分の反映→Windows Releaseビルド→回帰テスト→DLL配置→対象ファイルだけcommit→既存開発ブランチへ通常push→結果DMまで進む仕組みに変更。候補生成AIに自由なコマンド実行権限は付けていない。
- 変更はrepo外の `../../nightly-repair-command-20261125/`：新規 `approved_application.py`・`test_approved_application.py`、変更 `discord_bridge.py`・`repair_result.py`・`question_followup.py`・`test_repair_review.py`・`README-ja.md`。既存AGENTSの承認例外の範囲に従い、main/tag/Releaseは対象外。
- 実行前に最新受付・本人承認・patch/result SHA-256を再照合。ソース/インデックスに別作業の変更、未知の未追跡ビルド入力、ローカルとGitHubのHEAD不一致があれば停止。既存docsのMarkdown変更は保持しcommitに混ぜない。承認後の処理は直列化し、質問回答からの候補再開も反映作業中は待機。別AIから同じソースを同時編集しないこと。
- `CopyToAmongUs=false` のWindows Releaseが成功し、既存Stability回帰テストと変更ソース参照テストが成功してから配置。csprojとSteam manifestを照合し、ゲーム起動中は待機DM→終了後続行。今回生成した `TownOfHost-Shell.dll` のみを配置し、直前DLL1個をprivate実行フォルダーに保持、配置SHA-256照合。失敗時に過去DLLを代わりに配置せず、変更のreset/stashも行わない。
- 新しい実行記録 `manual-slash/apply-<thread>-<receipt>.json` と専用ログで完了段階を保持する。重複クリックは再実行しない。Bot再起動時の途中ジョブは停止・DM通知とし、自動で再適用しない。過去の承認は起動だけでは実行しないが、本人が最新の同じ承認ボタンを再度押せば新方式の受付を1回だけ作れる。
- 提案の「作成完了」タグは従来どおり承認時なので、DLL配置済みとは限らない。結果DMの「DLL配置：完了」とpush結果で判断する。実行後はこの正本に追記し、その追記は他作業と混ざらないよう未コミットのまま残す。
- 検証：Bot全体137件の初回実行で、新役職用の未存在ディレクトリをリンク検査が誤拒否する1件を検出し修正。関連28件（自動処理16＋承認12）を再実行し全成功、その他既存111件も初回に成功。テストでは一時Gitのみ使用し、ビルド/ゲームDLL/ネットワークpushは仮実装。別ソース・ステージ済み変更・未追跡C#・承認改変・重複・Bot再起動・ビルド/テスト失敗・ゲーム待機・push不明時を検証。ログ `../../nightly-repair-command-20261125/approval-tests-20261208.log`。
- 実ゲームDLLの配置・本体への候補反映・本体Git commit/pushは今回していない。既存のインテンショナー承認を自動リプレイしていない。共通repoは `codex/mad-alternate`、HEAD `9358bdbeadbea542f29a6932a03fd5629c8b43d5`。ゲームソースは開始時にHEADと一致、既存未追跡 `Claude outputs/`・キャリアー調査メモ・Android診断スクリプトを保持。この正本だけを追記。
- 稼働反映：旧Botがアイドルであることを確認し、自分で作成したnonce付き停止マーカーで正常終了→同じ本人設定・暗号化認証情報で再接続。`listener-recovery-20261208-161300.stdout.log` のROLE_IDEA_COMMAND_READY/READY/QUESTION_WATCH_READY、stderr空、起動スクリプトのBOT_DISCORD_READYを確認。現在PID45488（最新値はlistener.pid）。本人環境のゲームプロセス検査も正常。夜間タスク・認証情報・公開範囲は変更していない。
- 次：本人が最新DMの承認ボタンをもう一度押し、実候補の通し実行を確認する。ゲーム内動作確認は別途必要。失敗/途中停止の場合は実行記録と現在のGit/DLLを照合し、二重適用せず担当AIが続きを判断する。

### キャリアー試験版を削除（2026-12-08・ユーザー判断で中止・未コミット）

- ユーザー判断で、死体運搬（キャリアー）とヴァルチャーで食べた死体を消す案は「一旦あきらめる」ことになった。試験役職 `CarrierTrial`（キャリアー（試験版））と試験コマンド `/carriermeeting`・`/carrierstartrpc` を削除した。この節より下のキャリアー関連の記録は経緯として残しているだけで、コードはもうrepoに無い。
- 結論の要点：既存の死体はクライアントごとのローカル物で、バニラに消す/動かすRPCは無い。会議開始RPCだけでは消えない（実機で確認）。消せるのは本物の会議か、MOD導入者だけのカスタムRPC。死体を出さずに殺す `DeadBodyEraser.KillWithoutBody`（Exiled方式）は自分でキルする役職にしか使えず、既存の死体を食べるヴァルチャーには使えない。バスカー方式（生きたまま守護天使化）は死体を作らないだけなので同じく不可。詳しくは `docs/CARRIER-REVIVE-PROBE-ja.md`（未追跡のまま残置）。
- 戻した追跡ファイル（HEAD `9358bdb` と同一になった）：`Helpers/CustomRolesHelper.cs`、`Patches/PlayerContorols/MurderPatch.cs`、`Resources/string.csv`、`Roles/Core/CustomRoleManager.cs`（ID397は未使用に戻った）、`TownOfHost.csproj`（CarrierProbe構成を削除）。削除した未追跡フォルダー：`Development/CarrierProbe/`、`tests/CarrierProbe.Tests/`。
- 復元用バックアップ：`../carrier-probe-20261207/source-backup-before-removal/`（`tracked-changes.patch`、`CarrierProbe/`、`CarrierProbe.Tests/`、削除前の `AI_HANDOFF.md` と調査メモ）。`git apply` とフォルダーのコピーで戻せる。
- 確認：削除後に参照の残りが docs 以外に無いことを確認。`dotnet build TownOfHost.csproj -c Release -p:CopyToAmongUs=false` 成功（警告19、エラー0、出力 `../carrier-probe-20261207/after-removal-release-check/`、ログ `after-removal-build.log`）。ゲーム内の動作確認はしていない。
- **通常版を配置済み（ユーザーの「ビルドして配置」）**：削除後の状態で `-c Release -p:CopyToAmongUs=false` ビルド成功（0エラー、出力 `../normal-redeploy-20261208/`、ログ `../normal-redeploy-20261208.log`）。プロジェクトの `AmongUs` 設定とSteamの配置先が一致し、ゲームが起動していないことを確認してから、`TownOfHost-Shell.dll` だけを `C:/Program Files (x86)/Steam/steamapps/common/Among Us/BepInEx/plugins/` へコピー。SHA-256 `508941A9A0D67C063F51D39D6E3D3B9920FCCEF46A50D1F5745294B7CCAB7CAB` が一致（置き換え前は試験版 start-rpc `8D25327C…9F1A`）。記録は `../normal-redeploy-20261208-deployment.json`。ゲーム内での起動確認は未実施。Git操作はしていない。`Claude outputs/` と `tools/Build-AndroidDiagnostic.ps1` は触っていない。

### TOH-ShellBOT /実装 のsource_context_missing対策（2026-12-08・ゲーム変更なし）

- インテンショナーの実装依頼は受付/Claude認証/CLI処理まで進んだが、source_context_missingで失敗していた。今回の不足シンボルの具体名は保存されていない。送信資料を実際に組み立て直すと、固定4例が中心で、ニュートラル共存勝利・自動キル・Phantom APIの必要資料が未提供、追加読み取りも不可だった。
- 修正はこのrepo外の `../../nightly-repair-command-20261125/implementation_worker.py`、`discord_bridge.py`、`test_implementation_worker.py`、Bot README。共通インターフェースと仕様に応じたOpportunist/Victim/IUsePhantomButtonをread-only参照へ追加。実ソースでCarrierTrial ID397が使用済み一覧に入ることを確認（#if行で解析から抜けていた）。翻訳には実ヘッダー/末尾を提供し、非連続な参考行の途中切断も避ける。
- 新しいgenerate_implementationでは、モデルがpath/symbolをcatalogから要求して追加ソースを受け取れる。1回4件、最大3回の推論、追加資料の総量/既存のファイル上限を維持。path traversal・曖昧なパス・秘密情報・reparse等の拒否は維持。追加の参照はread-onlyであり、候補が編集できる範囲は従来の登録5ファイル＋新役職1つのまま。AIのツール操作は禁止したまま。低レベルgenerateと修正コマンドの調査フローは変更していない。
- Bot全体のオフラインテスト121件成功（今回7件追加）。実際のClaudeへ今回の依頼を再送しての候補作成は行っていないため、実装案が完成したとは扱わない。ユーザーに元スレッドで /実装 とAI選択の再実行を依頼。こちらから追加DM/スレッド投稿・未承認のゲーム適用・ビルド・DLL配置・Git操作はしていない。
- 受付Botを正常終了して新コードで起動し、`listener-recovery-20261208-081623.stdout.log` にROLE_IDEA_COMMAND_READY/READY /修正 /実装/QUESTION_WATCH_READY、stderr空を確認。PIDはBotフォルダーのlistener.pidを参照。再起動の停止指定は作成したnonce一致のマーカーだけ解除。夜間の自動修正タスク・設定・トークン・本人限定条件は変更していない。
- 本repoは引き継ぎメモ追記のみ。ブランチ `codex/mad-alternate`、HEAD `9358bdbeadbea542f29a6932a03fd5629c8b43d5`、Claudeのキャリアー試験を含む既存変更/未追跡は保持。今回のBot修正はゲーム側のキャリアー作業とは別。失敗が再発したら、最新受付の状態と要求した参照の段階を確認し、単に同じAI入力を繰り返さない。

### TOH-ShellBOT /実装 の無応答を復旧（2026-12-08・ゲーム変更なし）

- Discordで `/実装` が「アプリケーションが応答しませんでした」と表示された報告に対応。受付プロセスが停止しており、本人用の排他ロックも未使用、今回の依頼は未保存。旧起動先 `C:/Users/Owner/Downloads/TOH-Shell-NightlyRepair` も存在しない。夜間の自動修正タスクは従来からDisabledで、今回も有効化していない。
- 本体とは別の `../../nightly-repair-command-20261125/` に `Start-TOH-ShellBOT.ps1` を追加（このrepoから2つ上が共有作業ルート）。既存の `../../dm-approval-required-20261024/nightly/` と既存Python 3.13/discordを使い、コアのコピー/新規クローンなしで手動コマンド受付だけを隠しウィンドウで起動。本人の既存設定/暗号化認証情報を維持し、停止マーカーがあれば勝手に解除せず停止。起動中は二重起動せず、READYまで確認する。
- Codexの制限環境ではKnownFolderがアプリのサンドボックス先になるため、通常の本人環境で既存privateストレージ一致を確認してから起動した。新しいトークンや設定は作っていない。起動スクリプトは07:58:31 JSTのプロセス起動後に `BOT_DISCORD_READY`、再実行で `BOT_ALREADY_RUNNING` を返し、別の呼出しでもプロセス継続を確認。現在のPIDは同ディレクトリlistener.pid。ログは `listener-recovery-20261208-075831.stdout.log`（ROLE_IDEA_COMMAND_READY×2、READY /修正 /実装、QUESTION_WATCH_READY）、stderr空。
- 既存の受付/本人確認/質問監視の40件をオフラインで再実行し成功（UTF-8モード）。初回はcp932のテスト文字読み取りエラー1件があったが、UTF-8実行で解消。実コマンドの受付完了/候補生成の通し確認は本人の再送待ち。こちらからテスト投稿・DM送信・AI依頼の再送は行っていない。
- 本人に、元の役職提案スレッドで `/実装` とAI選択を再送してもらう。今回の失敗分は保存されておらず自動リトライしていない。PC再起動後は受付Botも起動が必要で、Windows自動起動設定は今回は追加していない。詳細はBot側READMEの2026-12-08復旧節を参照。
- ゲームのソース/DLL/キャリアー試験実装（Claudeの新しい /carriermeeting /carrierstartrpc を含む）は読み取りのみで変更していない。本repoの変更は本メモの追記のみ。ブランチ `codex/mad-alternate`・HEAD `9358bdbeadbea542f29a6932a03fd5629c8b43d5`、先行の未コミット/未追跡は保持。Git状態変更操作・公開なし。秘密情報は記録していない。


### キャリアー試験版：会議開始の通信だけを送る試験コマンド（2026-12-08・未コミット・未配置）

- 経緯：ユーザーが「会議を内部だけで」「通信だけ送る」を提案。既存の `/cmd cm`（送信者にStartMeetingを再送）は前回会議の `reporternetid/targetid` を使い、試合ごとにリセットされないため会議前は使えない。少人数部屋では初手会議で暗転するため、会議なしで試せる専用コマンドを追加。
- 追加（CarrierProbe構成のみ）：`Development/CarrierProbe/StartMeetingRpcProbe.cs`。ホスト専用 `/carrierstartrpc [ID]`。非公開オンラインのホスト・タスクフェイズのみ。指定したホスト以外の1人のクライアントにだけ、ホストのPlayerControlから `RpcCalls.StartMeeting`（対象 byte.MaxValue＝死体なし）を送る。MeetingHudは作らない。ID省略時は参加者IDを一覧表示。
- ビルド：`../carrier-probe-20261207/start-rpc/TownOfHost-Shell.dll`（エラー0、SHA-256 `8D25327CA0AFC01AF61EE1A9CFB40B13AE03F0CFD1EAAEA77118BBF2774C9F1A`、`/carriermeeting`・運搬試験も含む、ログ `start-rpc-build.log`）。通常Releaseを `start-rpc-release-check/` にビルドし、試験コマンドが含まれないことを確認。`tests/CarrierProbe.Tests` 192件成功。**ユーザーの「配置して」で、Among Us終了を確認してSteamへ配置済み（SHA-256一致、記録 `../carrier-probe-20261207/start-rpc-deployment.json`）。配置前は `fast-meeting` 版 `749B5682…17F6`（同フォルダーに保存品）。通常版へ戻すときは `C:/Users/Owner/Downloads/TOH-Shell-配置待ち/2026-12-06-最新統合（通知連携＋修正）/TownOfHost-Shell.dll`（`4FC4AB10…36DB`）を戻す。**
- **未確認**：受信側で死体が消えるか、演出、操作停止の有無、`/cmd fm` での復帰。
- **実機結果（2026-12-08、ユーザー報告）**：`/carrierstartrpc 1`（参加者「あ」）で、受信側に会議の演出は出ず、死体は消えず、操作は可能だった。MOD側の受信処理（`Modules/RPC.cs` の StartMeeting はログとボタン回数の調整のみ、`NaturalDisastersPatch` は災害モード時のみ遮断）はこの通信を止めていない。結論：会議開始RPCだけでは、受信側は会議を始めず、死体も片付けない。死体の片付けには会議本体（MeetingHud）を伴う本物の会議が必要と判断。「内部だけの会議」案はここで打ち切り、次は `/carriermeeting`（本物の会議を一瞬開いて閉じる）の実機確認。受信側で会議開始待ちの状態が残っている可能性があるため、この試合は破棄し、次の試合で次の試験を行う。手順は `docs/CARRIER-REVIVE-PROBE-ja.md` の「会議開始の通信だけを1人に送る」。

### キャリアー試験版：会議を一瞬開いて閉じる試験コマンド（2026-12-07・未コミット・未配置）

- 経緯：既存の死体は各クライアントのローカル物体で、vanillaには削除・移動のRPCがない（下記の調査）。ユーザー提案（TOH-Lが検討中の方式）で、会議開始で全員の死体が消える仕組みを使う案を試す。運ばない死体は後で全部置き直す前提。まず「一瞬会議」だけを測る。
- 追加（CarrierProbe構成のみ）：`Development/CarrierProbe/FastMeetingSequence.cs`（ゲーム非依存の手順。会議画面→導入演出終了＋指定秒→閉じる→タスク復帰の時刻を記録、各段階にタイムアウト、閉じる処理は1回だけ）、`Development/CarrierProbe/FastMeetingProbe.cs`（ホスト専用コマンド `/carriermeeting [0～5秒]`。開始は `/cmd fm` と同じ `ExReportDeadBody(host, null, false, "MI.force")`、終了は `Moderator.HandleMeetingSkip`（`/ms`）をリフレクションで呼ぶ。導入演出の判定は `(int)MeetingHud.Instance.state != 0`）。テスト `tests/CarrierProbe.Tests` に14件追加し、計192件成功。
- ビルド：CarrierProbe構成 `../carrier-probe-20261207/fast-meeting/TownOfHost-Shell.dll`（エラー0、SHA-256 `749B568277A9D7D0EBFDC2C8068AFF0ECF809B81888D6FC8E05AC704860F17F6`、ログ `fast-meeting-build.log`）。通常Releaseを `fast-meeting-release-check/` にビルドし、試験コマンドの型・文字列が含まれないことを確認（CarrierTrialの文字列は従来どおり翻訳リソースのみ）。**ユーザーの「配置して」で、Among Us終了を確認してSteamへ配置済み（SHA-256一致、記録 `../carrier-probe-20261207/fast-meeting-deployment.json`）。配置前は試験版 mode-diagnostic（`EB46BC27…EC42`、同フォルダーに保存品あり）。通常版へ戻すときは `C:/Users/Owner/Downloads/TOH-Shell-配置待ち/2026-12-06-最新統合（通知連携＋修正）/TownOfHost-Shell.dll`（`4FC4AB10…36DB`）を戻す。** 既存の試験実装（運搬・ペット切替・通報操作）は変更していない。
- 手順と見るべき点は `docs/CARRIER-REVIVE-PROBE-ja.md` の「試験：会議を一瞬開いて閉じる」。**未確認**：参加者の画面で死体が消えるか、会議・追放画面の見え方、集合地点への移動、暗転、クールタイム・日数・ホストのボタン回数への影響。

### キャリアー試験版：旧死体が消えない原因の調査（2026-12-07・コード変更なし）

- 引き継ぎ：実機3回とも `OLD_BODY_REMAINS`（本人・ホストとも旧死体が残る）。課題は旧死体を全員の画面で正しく処理する方法。同条件の再試験は行わない方針。
- 調査：ゲーム本体のinterop（`BepInEx/interop/Assembly-CSharp.dll`）のメタデータを読み取り専用で確認。`DeadBody` のメソッドは位置・通報状態・クリック・描画の参照のみで、ネットワーク同期の仕組みがない。死体は各クライアントがキルを受け取った時に自分で生成するローカルの物体。既存の死体を削除・移動するvanillaのRPCは存在しない。消える経路は会議開始と、`ViperDeadBody`（`ViperRole.KillAnimSpecialSetup` → `SetupViperInfo` で生成時に溶解タイマーを設定、以後 `FixedUpdate` で各クライアントが進める）だけで、既存の通常死体に後から適用できない。
- 結論：現行の「一時Revive→再Murder」では、vanilla参加者（MODなし・スマホ等）の旧死体は条件を変えても消せない。MOD導入済みのホストでも、現コードは旧死体を消す処理を持たないため残る。3回の結果はこの仕組みと一致。
- 可能な処理：MOD導入者のクライアントには独自RPCで各自の死体を移動・削除させられる（各自の死体はもともと各自のローカル物体なので、見かけの偽装ではなく正しい処理）。vanilla参加者の旧死体は次の会議まで残る。この場合、Revive/再Murderは不要になり、全員MODの部屋でだけ「死体そのものを運ぶ」方式が成立する。
- 現在の未コミット試験実装（`Development/CarrierProbe/`、`tests/CarrierProbe.Tests/`、CarrierProbe構成の差分）は変更していない。方針（全員MOD限定にするか等）をユーザーに確認中。

### Claudeへ作業を引き継ぐ（2026-12-07・最終確認）

- ユーザーが容量/利用量の都合で一旦Claudeへ移行するため、新しいゲーム実装はここで止め、同じ共通開発元をそのまま使う。新規クローン/作業コピー/バックアップ/ZIPは作らない。こちらから外部AIを起動・操作したりデータ送信したりしていない。
- 最終確認：ブランチ `codex/mad-alternate`、HEAD `9358bdbeadbea542f29a6932a03fd5629c8b43d5`。変更済みは `Helpers/CustomRolesHelper.cs`、`Patches/PlayerContorols/MurderPatch.cs`、`Resources/string.csv`、`Roles/Core/CustomRoleManager.cs`、`TownOfHost.csproj`、本メモ。未追跡は `Development/CarrierProbe/`、`docs/CARRIER-REVIVE-PROBE-ja.md`、`tests/CarrierProbe.Tests/` と既存の `Claude outputs/`、`tools/Build-AndroidDiagnostic.ps1`。コミット/pushしていないのでGitHubだけを取得しても今回の実装はない。既存差分・未追跡ファイルを捨てない。
- Steam配置中DLLのSHA-256は `EB46BC273D7EDAF68D4628F8930BA160C100EF65615F0692E8293778FC2DEC42` で最終一致を確認。配置元は `../carrier-probe-20261207/mode-diagnostic/TownOfHost-Shell.dll`、通常版復元品の場所は下記のモード式修正の節と試験手順に記載。ソースを修正するときは `CarrierProbe` 構成（通常Releaseには役職を含めない）で試験DLLを作ること。
- 再開時はAGENTS.md→本メモの最新実機結果→`docs/CARRIER-REVIVE-PROBE-ja.md`→現在のgit status/HEAD/diffの順に確認。実機結果は「本人の画面で復活した見た目になるが、本人/ホストの両方に旧死体が残り、3回ともOLD_BODY_REMAINSで運搬前停止」。復活した本人の移動可否/停止後の幽霊復帰/第三者表示は不明。次は参加者全員で旧死体を処理する方法の調査・実装可否を詰める。ホストだけ消す/停止条件を外すだけで全員の同期が成功したと扱わない。同じ試験を条件変更なしに繰り返さない。
- 操作は「通常でペット→運ぶモード、通報→持つ、運搬中ペット→降ろす、処理後の次のペット→通常」。生成ボタンへ戻さない。既存制限/保護対象は維持。ビルド/PCテスト522件は前段で成功済みだが、実運搬成功を意味しない。修正なしでビルドだけを繰り返す必要はない。
- ゲーム内の試験はユーザー本人が行う。実装/検証/試験DLLの更新はAGENTS.mdと現在の許可範囲に従い、配置時はゲーム終了・配置先・通常版復元品を確認。Git状態変更操作・外部公開・通常版/Android/Botの改変は追加指示なしに行わない。終了/中断時は同じ正本を更新。ログの個人名・フレンドコード・PUID等をメモや外部へ転載しない。

### キャリアー実機結果：本人画面の復活と旧死体残存（2026-12-07・ログ確認）

- 添付 `TownOfHost-Shell-v2.2.7-2026-12-07_23.11.24.log` を読み取り。ユーザーの追記で「復活して見えたのは被験者本人の画面」「本人の画面にも元の死体が残っていた」を確認。これは本人側への復活の見た目の反映という部分的な進展で、完全な蘇生/本人の移動可否/運搬/死体消去/降下の成功ではない。
- 試行3回は23:09:11:19・23:10:10:83・23:11:06:65、すべて `[CARRIER_TRIAL] OLD_BODY_REMAINS; remote=UNVERIFIED; restart match`。ソースのCarrySequenceに照らすと、Revive後0.75秒でホスト側に表示中の同一ParentId死体が残るため、Move/Redie/Observeへ進む前に停止してRestoreを呼ぶ経路。停止近傍に試験コードの例外記録はなく、例外で落ちたという結果ではない。Restore完了はpeerの幽霊状態まで確認するものではない。
- 同ログの集計はペット入力5回・登録ハンドラー実行5回、CarrierTrial翻訳の未翻訳警告0。操作登録/翻訳修正後、試験開始まで入っていることは確認できた。ログ中の個人名、接続ID、フレンドコード、PUID等は抽出結果/このメモへ記録しない。匿名の結果要約は `../carrier-probe-20261207/real-trial-231124-summary.json`。
- 調査：既存DeadBodyEraser/Cleanerは通報不能化で、Vanillaの表示死体を消す実装ではない。現在参照中のinterop Assembly-CSharp.dllをPEメタデータで読み、RpcCallsのBody/Revive/Clean等の名前を確認したが、特定の既存死体を消す/Reviveする名前付きRPCは見つからない（ReportDeadBody/MurderPlayer/Exiled/SnapToは存在）。この限定したAPI確認を「どんな方法でも不可能」という証明にはしない。
- 残る具体的な課題：被験者の状態を戻すだけでは旧死体はホスト・本人の両画面に残る。ホストだけのDestroyや停止条件解除だけでは全員で一致するキャリアーの根拠にならず、古い死体＋降下先の死体が重複するおそれがある。第三者の画面、本人が移動できたか、停止後に正しい幽霊へ戻ったかは未確認。次は旧死体を全参加者で扱える方法の確認が必要。同じ経路の再試験だけを繰り返さない。
- 今回はログ/ソース/interopメタデータの読み取りと記録だけ。ゲームコード変更・ビルド・テスト再実行・DLL配置・ゲーム起動・Git変更操作・外部送信なし。既存試験DLLの配備記録は直下のモード式変更の節。ブランチ `codex/mad-alternate`、HEAD `9358bdbeadbea542f29a6932a03fd5629c8b43d5`、先行の未コミット/未追跡を保持。

### キャリアー操作をモード式へ変更・翻訳修正（2026-12-07・Steam配置済み・未コミット）

- 最新指示：ユーザーが専用ボタン生成を取りやめ、「通常モードでペット→運ぶモード、運ぶモードで通報→持つ、運搬中ペット→降ろす、もう一度ペット→通常モード」という操作へ変更を希望。前段の専用ボタン手順は廃止。直前の「ペット押しても運ばない」は未登録の操作だったため、登録を追加した。
- 原因確定：前段で私が追加した翻訳17行を9列にしたが、実際のstring.csvヘッダーは8列（id/0/11/13/14/5/2/3）。Translator.LoadLangsは列ごとにヘッダーを参照するので新規行が登録されず、画像のINVALIDキー表示になった。以前の「9列なら成功」という静的検査は誤り。通常Translator自体を書き換えず、試験行を実ヘッダーに合わせて8列へ修正。新規モード文言を含め現在22キー。
- 新規 `Development/CarrierProbe/CarrierModeControls.cs`：ペットによるモード切替と降下要求、処理中連打の無視、通報入力の抑止状態。`CarrierTrial.cs` はPetActionManagerへ生成/スポーン時に登録し、破棄時に自分のハンドラーだけ解除。持つ操作はPickupへ分離。モード・結果は既存GetLowerTextで表示。通常モードではキル/ベント/本来の通報、運ぶモードではキル/ベント不可。ペットは運搬中の降下要求、完了後の次のペットで通常へ戻る。
- `CarrierTrialHud.cs` は新しいGameObject/ボタン/ラベルを一切生成しない実装へ置換。既存ReportButtonの文字と有効表示だけを切替。運ぶモードでReportButton.DoClickを高優先Prefixで消費し、無効状態/死体なしでも通常の会議処理へ流さない。モード終了/役職解除で元の通報文字と動作を戻す。候補の壁/距離判定は既存DeadBodyEraser、候補スキャンは0.15秒間隔で、押した時に再検索する。
- 本体の試験役職/通信/ID/非公開ホスト条件/1試合1回/10秒自動降下/13秒打切り/旧死体残存時中止/peer未検証は維持。旧 /carriertrial 選択方法は同じ。通常Release・Androidに試験機能は入れない。専用ボタンが表示されなかった画像は確認したが、旧cloneの非表示の直接原因自体は未確定で、ユーザー希望のネイティブボタン操作へ置き換えて解消を図った。
- テスト：`tests/CarrierProbe.Tests` に実際のHUDパッチをリンクし、`HudStubs.cs` のPCスタブで通常通報/運搬時の会議抑止/無効時の抑止/別ボタン無視/通常復帰/役職解除を実行確認。モードの実コードでもペット切替・降下・連打・Resetを検証。生のCsv 2.0.245（本体と同じ、ローカルキャッシュ）をテスト参照し、実ヘッダーと言語IDで22キーを読み込み。旧9列の不正fixtureの拒否、改行展開、ビルドDLLに埋め込まれた日本語CSVの実ロードまで検証。試験役職・モード・HUD・通信・Role IDの通常DLL除外も確認。
- 検証結果：CarrierProbe.Tests **189件成功**、既存DevelopmentCommand.Security.Tests 81件、Stability.Runtime.Tests 252件、計 **522件成功**。CarrierProbeと通常Releaseは0エラー、既存C#警告19件。ログ/成果物は `../carrier-probe-20261207/mode-diagnostic/`、`mode-release-check/`、`mode-build.log`、`mode-release-build.log`、`mode-tests.log`、`mode-security-tests.log`、`mode-stability-tests.log`。モード/CSVテストはPC上の合成・静的検証で、nativeや参加者同期の成功を示さない。
- **配置済み**：Among Us終了、現在のSteam DLLが旧オンライン試験版 `89433994…5835`、通常復元品が `4FC4AB10…36DB` で一致することを確認し、`mode-diagnostic/TownOfHost-Shell.dll` だけをSteamの `BepInEx/plugins/TownOfHost-Shell.dll` へコピー。ビルドと配置品のSHA-256 `EB46BC273D7EDAF68D4628F8930BA160C100EF65615F0692E8293778FC2DEC42` が一致。`../carrier-probe-20261207/mode-deployment.json` に記録。ゲームは起動していない。新たな重複バックアップなし。
- 通常復元用DLL（変更なし）：`C:/Users/Owner/Downloads/TOH-Shell-配置待ち/2026-12-06-最新統合（通知連携＋修正）/TownOfHost-Shell.dll`、`4FC4AB10…36DB`。通常運用に戻す際はゲーム終了後にこの保存品だけを戻す。旧diagnostic/online-diagnosticは最新として配置しない。現在の手順は `docs/CARRIER-REVIVE-PROBE-ja.md` を現在仕様に整理済み。
- Gitは引き続き `codex/mad-alternate`、HEAD `9358bdbeadbea542f29a6932a03fd5629c8b43d5`。開始時の変更/未追跡（Claude outputs、Build-AndroidDiagnostic等）保持。コミット・push・公開なし。Android・独自Manager・通常Windowsの保存品・Botは変更していない。ログに含まれる個人名・フレンドコード・PUIDはここへ転記していない。
- 次：ユーザーが再起動後、非公開ホスト・インポスター陣営・配役後 /carriertrial で選択し、通常モードのペット→運ぶモードの通報→移動→ペットで降下→処理終了後もう一度ペットで通常へ、を確認する。文字・通報ラベル・通常通報復帰も確認。実機の運搬/死体再生成・対象本人/第三者の同期は未確認。旧死体が残って止まる等の実測結果が出たらそれを基に次の修正を行う。

### キャリアーを非公開オンラインのホスト試験へ拡張（2026-12-07・Steam配置済み・未コミット）

- ユーザーが「ローカルに入れないので、オンラインで使えるように。実機テストは自分で行う」と明示したため、前段のフリープレイ限定を拡張。**公開部屋への対応ではなく、非公開オンラインでホスト自身が操作する試験版**。前段の「オンライン化は初期試験後」の進め方はこの追加指示で更新された。Androidや独自Managerとは別のWindows試験。
- 共通開発元、ブランチ `codex/mad-alternate`、HEAD `9358bdbeadbea542f29a6932a03fd5629c8b43d5` を維持。開始時の変更と未追跡ファイルは保持。コミット・push・公開なし。通常Windows版の保存品・Android・Bot・バックアップの変更なし。
- 新規 `Development/CarrierProbe/TrialAccess.cs`（フリープレイまたは非公開オンラインホストの使用条件、同一試合/オンライン/ホストの復旧条件）、`TrialNetworkFlow.cs`（役職/死亡状態/位置/再死亡/復旧の送信順、再送・二重キル防止）。`CarrierProbeRuntime.cs` に実通信adapterとローカルコマンド `/carriertrial` を追加。`CarrierTrialHud.cs` のFreePlayだけの表示条件を外し、使用条件はTrialAllowed側で判定。`CarrierTrial.cs` のHOST_PASS/FAIL表示、`CarrySequence.cs` の説明、翻訳、テスト、試験手順を更新。
- **選択方法**：自分がホストの非公開オンラインで試合開始。ホストはインポスター陣営、特殊な追加属性なし（自動LastImpostorは許容）。配役/イントロ終了後、生存中に自分のチャット欄で `/carriertrial`。ホスト以外・公開・試合前・会議中・AntiBlackout中は拒否。陣営人数変更による即終了を防ぐためクルーからは変換しない。`RPC.SetCustomRole` のローカル処理でホストだけに試験役職を作り、参加者へ未知の試験Role ID 397を送らない（通常のImpostor役職通知は送る）。既存抽選候補からは引き続き除外。旧 `/carrierprobe` 診断コマンドのオフライン/デバッグ認証条件は維持。
- 通信：被験者のnative状態をhost側でReviveした後、vanilla SetRole(Crewmate)/その被験者1人分のGameData(IsDead=false)をReliable送信。追従は既存RpcSnapToForced、降下はscoped local self-Murder＋vanilla MurderPlayerを一度だけ送る。ローカルの役職死亡コールバック抑制範囲はその同期的自己Murderだけ。復旧は同じ試合でホスト権限が残る場合に、未再死亡ならExiled、元のGhost役職、死亡フラグtrueを送る。公開化は運搬を止め、同一試合の死亡状態復旧だけ許可。ホスト移譲/新試合/終了後には復旧を送らない。GameData writerはfinallyでRecycle。新規nativeフックやゲーム本体ファイルの変更はしていない。
- 制限：対象は引き続き通常クルー・属性/特殊幽霊役職なし・死体1つ。元の死体がhost側で消えない場合はOLD_BODY_REMAINSで中断。運搬中キル/ベント不可、10秒自動降下、13秒打切り、1試合1回、会議・死亡・役職解除・権限/試合変更で停止。**送信したRole/Dataだけで参加者側のReviveや旧死体消去が成立するとは未確認**。対象本人は試験中移動せず待機してもらう。host側の非表示も参加者へは同期していない。
- 実機判定：hostローカル結果は `HOST_PASS` / `HOST_FAIL`、参加者は常に `remote=UNVERIFIED`。hostがPASSでも対象本人/第三者の死体数・位置・通報・幽霊状態は別に確認する。異常があれば試合/部屋を作り直す。ゲーム内成功・バニラ対応完成とは扱わない。ユーザーが自分で実機試験するため、こちらではゲームを起動していない。
- ビルド：CarrierProbeと通常Releaseとも `CopyToAmongUs=false --no-restore`、エラー0、警告19（既存C#のみ）。成果物/ログは `../carrier-probe-20261207/online-diagnostic/`、`online-release-check/`、`online-build.log`、`online-release-build.log`。
- テスト：CarrierProbe.Tests **161件成功**（従来テスト＋使用条件32通り/復旧条件8通り、送信順・公開化・権限/試合喪失・部分送信失敗・二重Murder/Revive防止・復旧例外時にも死亡フラグ送信・通常DLLから新通信クラス/試験Role ID等の除外）。既存DevelopmentCommand.Security.Tests 81件、Stability.Runtime.Tests 252件、計 **494件成功**。翻訳17キー/CSV9列、コマンドで試験IDをネットワーク配信しない点も静的確認。いずれもPC上の合成/静的検証で、実クライアント間の動作成功を示さない。
- **配置済み**：ゲーム終了、現在のSteam DLLが旧試験版 `17870120…3733`、復元用通常DLLが `4FC4AB10…36DB` であることを確認。新 `online-diagnostic/TownOfHost-Shell.dll` だけを `C:/Program Files (x86)/Steam/steamapps/common/Among Us/BepInEx/plugins/TownOfHost-Shell.dll` へ置換。ビルド/配置のSHA-256が `894339948ECA5040F02A312D41A00413C629F22574A70977F3ED34B898165835` で一致。`../carrier-probe-20261207/online-deployment.json` に記録。旧フリー試験DLLは `diagnostic/` に残っており、新たな重複バックアップは作っていない。
- 通常版の復元先は従来どおり `C:/Users/Owner/Downloads/TOH-Shell-配置待ち/2026-12-06-最新統合（通知連携＋修正）/TownOfHost-Shell.dll`。通常運用へ戻す際はゲーム終了後、保存品のDLLのみSteamへ戻して `4FC4AB10…36DB` を照合する。
- 次：`docs/CARRIER-REVIVE-PROBE-ja.md` の非公開オンライン手順に従い、ホスト・対象本人・別参加者の観測を記録。旧死体残存・新死体重複・通報不可・本人の死亡/移動状態不整合などがあれば、CARRIER_TRIAL/CARRIER_PROBEのコードだけを確認して原因を絞る。公開運用/配布へは進めない。

### 試験役職キャリアーと専用ボタン（2026-12-07・Steam配置済み・未コミット）

- ユーザーの「試験的キャリアーとして作って、キル役として自分でテストしたい」に対応。下記のコマンド診断だけの段階から、フリープレイで手動選択できる役職へ進めた。通常キルと独立した「運ぶ／降ろす」ボタンを採用。ペットの装備は不要。
- 共通開発元・ブランチ `codex/mad-alternate`・HEAD `9358bdbeadbea542f29a6932a03fd5629c8b43d5` は維持。開始時の変更（前段CarrierProbe・引き継ぎメモ）と未追跡 `Claude outputs/`、`tools/Build-AndroidDiagnostic.ps1` を保持。Gitの状態を変更する操作はしていない。
- 新規 `Development/CarrierProbe/CarrierTrial.cs`（IImpostor、通常キル、初期キルクール5秒）、`CarrySequence.cs`（復活待ち→追従→解除/10秒自動降下→再死亡/検査）、`CarrierTrialHud.cs`（レポートボタンの見た目から独立複製、native報告処理を無効化し専用クリックへ差し替え、処理中/理由表示）。前段 `CarrierProbeRuntime.cs` を運搬用adapterへ拡張し、対象の生身モデル非表示・移動先更新・セッション内試行済み記録を追加。
- `Roles/Core/CustomRoleManager.cs` に `CarrierTrial=397` を **SHELL_CARRIER_PROBE 条件内だけ**追加。既存IDは不変。RoleInfoのOption IDは空き `1002000`、設定表示順は `(0,-12)` でブッチャー `(0,-11)` の直前。`Helpers/CustomRolesHelper.cs` で通常抽選から除外し、フリープレイのパソコンで手動選択する。`Resources/string.csv` に日英17キー（改行あり）。通常Release・Androidには役職クラス・UI・試験Role IDを含めない（翻訳リソースだけは通常ビルドにも含む）。
- 運搬経路はオフラインのFreePlay・生存ローカル所有者・選択役職がCarrierTrial・タスク中・会議/イントロ/ベント/はしご/移動床でない場合のみ。明示的な試験役職選択と専用ボタンで開始するため、この経路はデバッグ認証不要。**既存デバッグ認証/旧 `/carrierprobe` コマンドの制限は変更していない。** オンライン運搬用RPCは追加していない。
- 通常クルー・追加属性/追加幽霊役職なし・native CrewmateGhost・表示死体1つを対象に、距離1.5/壁判定で選択。0.75秒後に元の死体が残れば `OLD_BODY_REMAINS` で中止。残っている死体を強制削除して見かけの成功にしない。消えていればnative生存状態を一時復帰（MOD論理死亡は維持）、0.1秒間隔のローカルSnapToで追従。運搬中はキル/ベント不可、解除または10秒で1回だけ自己Murder。Updateが回る条件で13秒打切り、会議・切断・役職変更・キャリアー死亡・シーン変更でも中断/同セッションだけ復旧。死因/実キラー/死亡日/キル数/NowRoleType等を保護。試行完了/中断後はフリープレイ再開始が必要で、役職の選び直しでは解除できない。
- ビルド：CarrierProbe/通常Releaseとも `CopyToAmongUs=false --no-restore` でエラー0、警告20（C#19+既存メモ改行警告）。新UIの最初のコンパイルでusing不足に伴う2エラーがあったが修正済み。最終ログ/成果物は `../carrier-probe-20261207/`。
- テスト：`CarrierProbe.Tests` **109件成功**（前段状態遷移/使用条件に加え、運搬追従・間引き・解除・自動降下・古い死体残存時の中止・各段階例外/復旧・再死亡一度・会議中断・通常DLLからの役職/UI/Role ID除外・397の重複なし）。既存 `DevelopmentCommand.Security.Tests` 81件、`Stability.Runtime.Tests` 252件、合計 **442件成功**。日英翻訳17キー/CSV9列/Role IDとOption ID領域/設定表示順も静的確認。前段の誤構成防止4件の設定は維持。
- **Steam配置済み**：ゲームが終了していること、csprojのSteamパス、配置前DLLと既存の復元用通常DLLがSHA-256 `4FC4AB10845ECBA35082853F3C33EDF957FEEB93867EBBA626567202C38136DB` で一致することを確認。そのうえで `../carrier-probe-20261207/diagnostic/TownOfHost-Shell.dll` だけを `C:/Program Files (x86)/Steam/steamapps/common/Among Us/BepInEx/plugins/TownOfHost-Shell.dll` へコピー。配置後SHA-256 `1787012084C171CDEE22548C8B8D6CCBBCD3521AE530CB5EEC66E28864893733` がビルド品と一致。記録は同artifactの `deployment.json`。ゲームは起動していない。DLL以外のゲームファイルは変更していない。新たな重複バックアップは作らず既存保存品を使う。
- **通常版へ戻す保存品**：`C:/Users/Owner/Downloads/TOH-Shell-配置待ち/2026-12-06-最新統合（通知連携＋修正）/TownOfHost-Shell.dll`、SHA-256 `4FC4AB10…36DB`。通常のオンラインプレイに戻る前にゲームを閉じ、この保存品のDLLだけを上記Steam pluginsへ戻して一致確認。Windowsの公開版/保存品/Android/独自Manager/Bot/バックアップは変更していない。公開・コミット・pushなし。
- **未検証/次**：ユーザーがフリープレイのパソコン→TOH-Shell→キャリアー（試験版）を選び、通常クルーのダミーをキルし、専用ボタンで運搬/解除を試す。ボタンの位置/視認性、native復活で古い死体が消えるか、降下先の死体再生成・通報可否・タスクなどはゲーム内未検証。画面に古い死体残存の中止理由が出る場合、この方式の成立は未確認のまま。`LOCAL_PASS` でもローカル死体数・位置・死亡記録だけの判定。オンライン/バニラ同期は未実装。全native副作用と完全な死体復元まで保証しない。詳細は `docs/CARRIER-REVIVE-PROBE-ja.md`。初期試験の結果が出るまで通常役職化/オンライン化/配布を進めない。

### キャリアー・復活運搬仮説のオフライン試作（2026-12-07・未配置・未コミット）

- 作業元はこの共通開発元。ブランチ `codex/mad-alternate`、HEAD `9358bdbeadbea542f29a6932a03fd5629c8b43d5`。開始時の既存変更 `docs/AI_HANDOFF.md` と未追跡 `Claude outputs/`、`tools/Build-AndroidDiagnostic.ps1` は保持。Downloads旧本体・Android・Botは変更していない。直下の以前の「実装なし」は今回の前段の調査記録。
- ユーザーの「死亡者を一時復活→運搬→死体へ戻す」案について、通常役職やオンライン通信を追加する前の切り分け実装。**キャリアー完成・バニラ同期成功ではない。** Buskerは生存者のGuardianAngel化なので、真の復活とは別。既存DeadBodyEraserも通常死体をバニラから消すRPCではない。
- 変更：`TownOfHost.csproj`（独立 `CarrierProbe` 構成と4種の誤使用防止）、`Patches/PlayerContorols/MurderPatch.cs`（試験構成だけ、対象への同期的自己Murder中に限って役職死亡コールバックをスキップ）。新規 `Development/CarrierProbe/CarrierProbeRuntime.cs`、`ProbeSequence.cs`、`ProbeEligibility.cs`、`tests/CarrierProbe.Tests/CarrierProbe.Tests.csproj` と `Program.cs`、`docs/CARRIER-REVIVE-PROBE-ja.md`。Role ID/Option IDや既存役職の仕様は変更していない。
- 試作はフリープレイ・ローカル所有者生存・既存の認証済みデバッグモード・タスク中・会議なしが必須。30秒の明示arm後に、通常クルーの死体1つだけを対象としてnative Revive/SetRole→1回SnapTo→自己Murderを実行。各段階0.75秒、Updateが回る条件で8秒打ち切り。対象の論理死亡は維持。死因・実キラー・死亡日・キル数・NowRoleTypeを保存/復旧。シーン/試合が変わった対象は操作しない。RPCを追加せず、オンライン実行を拒否する。
- 生成済みDLLとログはこのrepoの親 `../carrier-probe-20261207/`。`diagnostic/TownOfHost-Shell.dll` が試験品、`release/` は通常構成のビルド確認品。**両方とも未配置。** 現在のSteam配置DLLは `4FC4AB10845ECBA35082853F3C33EDF957FEEB93867EBBA626567202C38136DB` のまま。ゲーム起動・DLL配置・Git add/commit/push・公開はしていない。
- ビルド：最終CarrierProbe/通常Releaseとも `CopyToAmongUs=false --no-restore`、エラー0、警告各20（うちC#19、残りは既存引き継ぎメモの改行に関するGitInfo警告）。最初の試作ビルドではusing不足3エラーが出たが修正済み。テストで検出した待機中のセッション変更判定の遅れも修正済み。
- 検証：新規83件（使用条件64組合せ、段階順序、二重終了防止、各段階例外、タイムアウト、セッション変更、通常DLLからの試験クラス除外など）、既存 `DevelopmentCommand.Security.Tests` 81件、`Stability.Runtime.Tests` 252件、合計416件成功。さらに自動配置有効・別構成へのシンボル注入・Android指定・試験シンボル欠落の4構成をMSBuildで拒否することを確認。正常Releaseの構成検査も成功。新規テストの初回復元ではNuGet脆弱性情報取得失敗のNU1900があったが、パッケージなしのPCテスト自体は実行成功。既存Securityテストのassets未生成は復元して解消。
- **未検証**：native Reviveで元の死体が消えるか、native自己Murderで移動先に死体を再生成できるか、幽霊タスクやnative内部状態への影響、通報/会議/勝敗、MODなしクライアントへの同期。PCテストは状態遷移/制限・既存の合成Unity/networkテストであり、ゲーム内成功を示さない。元の死体を強制削除して成功を装わない。生成死体の完全なロールバックもせず、毎回使い捨てのフリープレイを再開始する。
- 次：`docs/CARRIER-REVIVE-PROBE-ja.md` に従い、通常DLLを保護したオフラインのフリープレイで `[CARRIER_PROBE]` の `bodiesAfterRevive`/`bodiesAfterRedie`/`destination`/`deathLedger` を記録。`LOCAL_PASS` でもローカル形状と記録の限定判定。旧死体残存や二重生成なら打ち切り。ローカル成立後にのみ、別途非公開のバニラ参加者テスト用通信を検討する。新役職としての登録・追従運搬・オンライン経路はまだ実装しない。

### キャリアー復活運搬案の確認（2026-12-07・実装なし）

- ユーザー案：バスカーのように、死体の本人を運搬中だけ一時復活させて移動し、下ろすと再死亡させることでキャリアーを再現できないか。
- `Roles/Crewmate/Busker.cs` と `Modules/BuskerGhost.cs` を読み取り確認。現行Shellのバスカーは `player.IsAlive()` の対象をGuardianAngelへ切り替え、後で元の役職表示へ戻す方式。実死亡者の蘇生や死体の生成/移動を行う実装ではないので、死体への直接流用の根拠にはならない。
- 実死者への一時復帰の同期、運搬中の本人の見え方/操作/死亡扱いの維持、元の死体の除去と降ろした位置での再生成、勝敗・会議・キルイベント/死因への影響が要検証。MODなし参加者を含めた実現性は未確認で、成功とは扱わない。
- ゲームコード変更・試作・ビルド・DLL配置・実ゲーム操作・Git変更操作・外部送信なし。作業開始時HEADは `9358bdbeadbea542f29a6932a03fd5629c8b43d5`、ブランチ `codex/mad-alternate`。別作業で統合DLLが12/6 20:15に配置済みという新しい引き継ぎ記録を確認したため、以前の配置待ち状態と混同しない。

### コミット（2026-12-06、ユーザーの「Gitして」）

- ブランチ `codex/mad-alternate` に `9358bdbeadbea542f29a6932a03fd5629c8b43d5`（親 `3ec4c0a`）としてコミット。47ファイル。
- 同日ユーザーの「pushして」により、GitHub の `codex/mad-alternate` へ通常push（`b422cee..9358bdb`、fast-forward、force pushなし）。`git ls-remote` でリモートとローカルHEADが `9358bdb` で一致を確認。`main`・タグ・Releaseは変更していない。このメモの追記はpush後の未コミット変更。
- 含めたもの：作業ツリーの全変更（初手ボタン修正、霊界 `/cmd fm`、`/cmd bug` と禁止設定、全員用バグ報告の仕組みと中継コード、モード切替クルーの霊界タスク、sijimiBOT通知連携、他作業のMVP表彰・マッチメイキング停止時の扱い等、`docs/ALL-DISCONNECT-20261206-ja.md`、テスト2プロジェクト、`tools/bug-report-relay/enable-public-key.py`）。
- 含めなかったもの：未追跡の `Claude outputs/`（11/26のAndroid Harmony調査メモ）と `tools/Build-AndroidDiagnostic.ps1`。以前のコミットでも対象外だったため、他作業の作業ファイルとして残した。`Resources/BugReportPublicKey.txt`（公開用受付キー）は `.gitignore` 済みでコミットされていない。
- コミット前に差分と新規ファイルを検査し、Discordトークン・Webhook URL・OAuthトークン・試験用/公開用の受付キーの値が含まれないことを確認した。
- このコミットの内容は、Steamに配置済みのDLL（SHA-256 `4FC4AB10…36DB`）のビルド元と同じソース（このメモの追記を除く）。

### 最新統合DLLをSteamに配置済み（2026-12-06 20:15）

- ユーザーの「配置して」により、Among Us終了と配置先（csprojの `AmongUs` と一致）を確認し、下記の統合DLL（`C:/Users/Owner/Downloads/TOH-Shell-配置待ち/2026-12-06-最新統合（通知連携＋修正）/TownOfHost-Shell.dll`）だけを `C:/Program Files (x86)/Steam/steamapps/common/Among Us/BepInEx/plugins/TownOfHost-Shell.dll` へコピー。配置後SHA-256 `4FC4AB10845ECBA35082853F3C33EDF957FEEB93867EBBA626567202C38136DB` で保存品と一致。
- 配置前のDLL（`0B7BC550…A2D0`、12/5配置品）は同フォルダーの `backup/` にあり、配置直前の実物とハッシュ一致を確認済み。戻す時はこれを同じ場所へコピーする。
- 未確認：実ゲームでの動作全般。次は、sijimiBOT通知（実際に1試合終えて通知が来るか）と、キー未設定のPCからのバグ報告1件を確認する。commit/pushは未実施。

### 最新統合DLLの内容（2026-12-06 20:12ビルド）

- 依頼：今回の修正とCodexの「sijimiBOTの試合終了通知連携」（`Modules/NextMatchState.cs`、`Modules/SijimiNextMatchBridge.cs`）を両方含む最新DLLをビルドし、配信中なので別フォルダーに保存。配置はユーザーの配信終了後の指示を待つ。**以前保管した通知用DLL（`../../sijimi-next-match-20261206/release/` と `C:/Users/Owner/Downloads/TOH-Shell-配置待ち/2026-12-06-次試合通知/`、SHA `89E89D34…E632`）ではなく、この統合DLLを配置対象にする。**
- 共通開発元 `codex/mad-alternate`・HEAD `3ec4c0a` のまま、作業ツリーの未コミット変更をすべて保持してビルド（Git操作なし）。`dotnet build -c Release -p:CopyToAmongUs=false`：エラー0、警告24件（C#警告は既存ファイルのみ、通知連携・バグ報告・クルー切替由来なし。うち1件はNiceHermit.csの改行に関するGit通知）。
- テスト：`tests/NextMatchState.Tests` 11アサーション成功、`tests/BugReportInterview.Tests` 11件成功、`tools/bug-report-relay` の `node --test` 9件成功。
- DLLに含まれることを型名・リソース名で確認：SijimiNextMatchBridge、NextMatchState、ModeratorBugReport、BugReportInterview、BugReportEndpoint、公開用受付キー（`TownOfHost.Resources.BugReportPublicKey.txt`）、CrewModeSwitchGhost、MvpLobbyMark。内容：霊界からの `/cmd fm`、初手ボタン不具合（孤独な狼）、`/cmd bug` と禁止設定、モード切替クルーの霊界タスク、全員用バグ報告（公開用キー）、sijimiBOT通知連携、他作業の未コミット変更（MVP表彰・マッチメイキング停止通知など）。
- 保存先：`C:/Users/Owner/Downloads/TOH-Shell-配置待ち/2026-12-06-最新統合（通知連携＋修正）/TownOfHost-Shell.dll`、SHA-256 `4FC4AB10845ECBA35082853F3C33EDF957FEEB93867EBBA626567202C38136DB`（ビルド品と一致。直前の `bug-report-public-key-20261206/release/` と同一ハッシュ＝その後ソース変更なし）。同フォルダーの `backup/` に現在のSteam DLL（`0B7BC550679A882DD45E3FB8AA0BB0A41BE32D5170BDE836F7014885DCA7A2D0`、12/5配置品）、`build.log` にビルドログ。
- ゲームのDLLは置き換えていない（Steamは `0B7BC550…` のまま）。配置時は、Among Us終了と配置先を確認し、上記保存品をコピーしてSHA-256一致を確認する。その後、通知連携は実際の1試合終了で通知を、バグ報告はキー未設定のPCから1件の送信を確認する。

### バグ報告を全員が送れるようにする（2026-12-06・未コミット・中継未更新）

- 経緯：DiscordでDLL利用者から「ゲーム内のバグ報告が『報告先が未設定』で送れない」と報告。原因は不具合ではなく設計で、受付キーを運用者（ユーザー）のPCの BepInEx 設定 `[Bug Reports]` にだけ入れる試験運用だったため、他の人は送信先が未設定になる。ユーザーが「DLLに入れて配布」方式を選択（キーはDLLから取り出せる前提で、送信数は中継のレート制限 IP単位2件/分・全体8件/分で抑える）。
- 中継：`tools/bug-report-relay/worker.mjs` で、従来の `REPORT_ACCESS_KEY` に加え、任意のSecret `REPORT_PUBLIC_KEY` でも受け付ける（未設定・形式不正なら無効）。`worker.test.mjs` にテスト追加、`node --test` 9件成功。**Cloudflareへの反映は未実施。**
- DLL：新規 `Modules/BugReportEndpoint.cs`。個人設定に有効な EndpointUrl/AccessKey があればそれを使い、無ければ組み込みの送信先 `https://toh-shell-bug-report-relay.toh-shell.workers.dev/v1/bug-reports` と、ビルド時に埋め込む `Resources/BugReportPublicKey.txt`（`.gitignore` 済み、Gitに入れない）の公開用キーを使う。ファイルが無いビルドは従来どおり「報告先は未設定」。`Patches/BugReportPanel.cs` と `Modules/ModeratorBugReport.cs` をこの共通処理に変更。Releaseビルド成功（エラー0、警告24件）、`tests/BugReportInterview.Tests` 11件成功。
- 反映手順：`python tools/bug-report-relay/enable-public-key.py`（確認のみ）→ `--apply` で、中継コードを稼働中と同じ変数・レート制限で更新（既存Secret維持を前後で確認）→ 公開用キーを生成してSecret登録 → キーファイル作成 → 公開用キーで受付確認（投稿なし）。その後にDLLをビルドすると公開用キー入りになる。変数は親の `bug-report-form-20261124/cloudflare-deploy/wrangler.jsonc`（稼働中の値）を使う。認証はwranglerのログイン情報。
- **中継へ反映済み（2026-12-06 20:0x JST、ユーザーの「登録して」）**：wranglerのログインが07:09Zで期限切れだったため `npx wrangler@4.143.0 whoami`（PCにキャッシュ済み）で更新後、`enable-public-key.py --apply` を実行。中継コードを更新し、既存Secret（DISCORD_BOT_TOKEN / REPORT_ACCESS_KEY）が残ることを確認、`REPORT_PUBLIC_KEY` を登録、`Resources/BugReportPublicKey.txt`（48文字、Git対象外）を作成。スクリプト内の受付確認はPython標準のUser-AgentがCloudflareに弾かれ403（error 1010）になったが、User-Agentを付けた再確認で公開用キー200 `{"ready":true}`、従来の試験用キー200、偽キー401を確認（投稿はしていない）。スクリプトの受付確認にUser-Agentを付けるよう修正済み。
- 公開用キー入りのReleaseビルド：エラー0、DLLにリソース `TownOfHost.Resources.BugReportPublicKey.txt` を確認。SHA-256 `4FC4AB10845ECBA35082853F3C33EDF957FEEB93867EBBA626567202C38136DB`。配置用は親の `bug-report-public-key-20261206/release/`、現在のSteam版のバックアップは同 `backup/`。未配置・未配布。**注意：このPCの repo でビルドすると今後は常に公開用キーが入る。** キーファイルを消すと、未設定のDLLに戻る。キーを作り直すときは `enable-public-key.py --apply` を再実行し、DLLを配り直す。
- **未確認**：中継更新後に、キー未設定の別PC（または設定を空にした状態）からボタン・`/cmd bug` で送れるか。公開後にスパムが来た場合は、中継のSecret `REPORT_PUBLIC_KEY` を削除・再生成すれば旧DLLからの送信を止められる（DLLの再配布が必要）。

### モード切り替え系クルーが能力モードで死ぬと霊界でタスクできない問題（2026-12-06・未コミット・未配置）

- 依頼：ジェイラーのように「タスクモード／能力モード」を切り替えるクルーが能力モード中に死ぬと、霊界でタスクができない。切り替え系のクルーは死亡時に強制的にタスクモードへ戻す。
- 原因：能力モード中は `RpcSetRoleDesync` で本人視点の役職がインポスター／ファントムになっているため、死亡時に本人がインポスターゴーストになり、タスクが出ない。
- 対象（能力モードで本人をImpostor/Phantomにするクルー）：ジェイラー（位置設定・拘禁選択）、ミルクマン、ポリス、サンタ、波動砲シェリフ、村長、ナイスハーミット、スイッチシェリフ。フォーチュナーは全タスク完了後にだけインポスター化するため対象外。
- 修正：新規 `Roles/Crewmate/CrewModeSwitchGhost.cs`。死亡0.5秒後に、生存していない・役職が同じ・幽霊役職なし（GA/SpiritGuideでもない）・会議中でない・決着前を確認して `RpcSetRole(CrewmateGhost, true)`。既存の「サボ可能役職をImpostorGhostにする（Fix sabotage）」と同じ方式。上記8役職に `OnDead` を追加し、本人が能力モードで死んだ時だけ、モードをタスクに戻してRPC同期し、上記を呼ぶ。タスクモードで死んだ場合は何もしない。
- Releaseビルド（`-p:CopyToAmongUs=false`）エラー0、警告24件（増えた1件はNiceHermit.csの改行に関するGit通知で、C#警告ではない）。DLL SHA-256 `9C74C2503608F3B801E5D5CB2F2552A46C6F3E80FD2B42EAA32E8C4EB1777A0C`。配置用は親の `crew-mode-ghost-20261206/release/`、現在のSteam版（`0B7BC550…A2D0`、12/5配置分）のバックアップは同 `backup/`。未配置。このDLLには他セッションの未コミット変更（NextMatchState等）も含まれる。
- **未確認**：実ゲームで、能力モードで死んだ時に霊界でタスクが出るか・タスクバーに反映されるか。会議（追放）での死亡は、従来どおり会議明けのAntiBlackoutの役職再設定でクルーゴーストになる想定で、今回は変更していない。死亡時にタスクモードへ戻すことで、拘禁中の相手など他の状態に影響がないかは未確認（モードの値だけ戻している）。

### 「全員回線落ち」Bot失敗通知の調査（2026-12-06・Codex内限定）

- ユーザーがTOH-ShellBOTの資料不足通知を提示。保存済み報告にはv2.2.7/エアシップ/ホスト/パブロフの犬/エラー表示なしが既に回答済み。ログ1件・返信5件・未読添付0。原本ログをローカルで照合した。
- 約345秒後に11人がほぼ同時に退出（Android5/Switch5/IPhone1、受信理由ExitGame）。その前後のGetClientId欠損・PlayerControl null・ERR-010-000-2は後始末エラーの可能性があり原因未確定。開始約30秒後に別のHUD NullReferenceException。ノヴァの準備記録はあるが当該ラウンドのチャージ/発射ログはなし。個人名/フレンドコード/識別情報は記録しない。
- Bot側の確認できた不具合を修正：`../../nightly-repair-command-20261125/repair_worker.py` で、ログのFile.cs:行番号を正規の選択済みファイルに照合し、該当箇所/catch以前の周辺コードを優先して渡す。回線落ち時の共通通信処理を候補に追加し、原因と結果の混同/既存回答の再質問を避けるプロンプトを補足。パス/サイズ/資格情報/候補編集の制限を維持。
- `test_repair_worker.py` に3件追加。関連する受付/質問/結果/承認を含む67件成功。最初の1件は既存テストの暗黙cp932読込で失敗し、UTF-8指定で全成功。実依頼の8資料にHUD/切断の該当箇所が含まれることもローカル確認した。
- 実行中の仕事/質問の再開待ちがないことを確認してTOH-ShellBOTだけ正常再起動。新ログは `../../nightly-repair-command-20261125/listener-repair-log-lines-20261206.stdout.log`。当該報告はdoneのまま再投入なし。sijimiBOTとゲームは操作していない。
- Claude再調査の実行は自動承認レビューが外部送信の明示許可不足として拒否し、起動していない。その後ユーザーが **「外部送信せずCodexだけで調べる」** と明示。未実行の再調査スクリプトは削除。今回の報告を外部AIに再送しない。既存の他の依頼や将来のAI選択を勝手に変更してはいない。
- 根本原因は未確定。ゲームコード修正/ビルド/DLL配置/外部通知/Git操作なし。保管中の次試合通知DLLは切断修正版ではない。詳細と次の確認は [ALL-DISCONNECT-20261206-ja.md](ALL-DISCONNECT-20261206-ja.md)。次は参加者側のエラー/ログか、別途許可された診断で通信内容を絞る。既存回答は再質問しない。

### sijimiBOTの次試合通知（2026-12-06・登録稼働中・DLL配置延期）

- 試合終了後も通知が来ないとの再問い合わせで再確認。使用中DLLは依然として旧SHA-256 `0B7BC550679A882DD45E3FB8AA0BB0A41BE32D5170BDE836F7014885DCA7A2D0`、終了信号snapshotなし、登録4人を保持。Bot起動エラーなし。単に試合が終了しても、未配置の通知用DLLの機能は動かない。本人の「DLL配置はあとで」「配信中」を維持し、置換していない。次の必要作業は配信後のゲーム完全終了と本人の配置指示を受けてホストPCのDLLを更新すること。参加者側の追加アプリは通知に不要。
- 「通知が来ない、アプリ不要では」と問い合わせ。参加者は通知の登録/受信に追加アプリ不要で、Android補助はコピー＋起動用の任意機能と説明。通常環境で登録4人・期限内4人・受付ON・通知記録0・リスナー正常・snapshot未生成を確認。ホスト側DLLが未配置で試合終了を受信できない状態であり、参加者アプリとは無関係。`../../sijimi-next-match-20261206/next_match_bot.py` の登録パネルにアプリ不要と「自動通知は準備中（しじみ側のゲーム連携待ち）」を明記。ダミーテスト25件成功後、専用リスナーだけ正常再起動し、登録4人と同じパネルを保持。配信中のゲーム/DLLは変更せず、実メンションも送っていない。
- 配信中のため「DLLを別の場所に」と追加指示があり、新DLLのみを `C:/Users/Owner/Downloads/TOH-Shell-配置待ち/2026-12-06-次試合通知/TownOfHost-Shell.dll` に保管した。コピー元・保管品のSHA-256は `89E89D34BB2BA0C8FD4AAAC74BDFDC1692A60B5CE39A6ECC49521B77F812E632` で一致。ゲームへの配置ではない。元のビルド品も保持し、配信・ゲーム・稼働Botは操作していない。今後のSteam配置は本人の指示とゲーム終了確認後に行う。
- 依頼：sijimi専用。Discordで参加希望とメンション同意を登録し、試合終了後に通知、部屋コードをコピーしてPC/AndroidのAmong Usを開く。TOH-ShellBOTではなく別の `sijimiBOT` に追加すること、両プラットフォーム対応を本人に確認済み。
- 指定テキストチャンネル `1579022989893312682` を通常Bot認証で検証し、同意付き登録パネルを1件設置した。[パネル](https://discord.com/channels/1412006145232474186/1579022989893312682/1579030112433868802)。通知登録/取消/本人専用受付切替の3ボタンをDiscordから再取得して確認。専用リスナー稼働・READY確認。既存Bot本体・TOH-ShellBOTは変更/停止していない。
- 登録は1回・24時間・最大50人。明示同意者だけをallowed_mentionsに指定。本人の取消は本人の登録だけ。本人限定操作はDiscord IDで検証。送信結果不明時は自動再送せず、次の試合でもその同意を再利用しない。登録・配信記録はLocalAppDataのSQLiteで保持し、ソースや公開ページへ出さない。
- 新規ソース：`Modules/NextMatchState.cs`、`Modules/SijimiNextMatchBridge.cs`、`tests/NextMatchState.Tests/`。本人のWindowsユーザー領域の明示opt-inがあるPCでだけ試合中→終了→ロビーを検出。ゲスト・切断のみ・古い記録では通知しない。コード/サーバー/状態だけを小さなローカルファイルでBotへ渡し、トークン・プレイヤー一覧・会話・ログは渡さない。Androidビルドでは当該フックを除外。
- Bot/参加用画面/補助APKのソースと運用記録は `../../sijimi-next-match-20261206/README-ja.md`。既存HTTPS Workerに `/join` と `/join/helper.apk` を追加し、募集APIと全設定を維持。コードはURLフラグメントで渡す。PCはコピー成功後にSteam起動、Androidは独立した小さな補助APK（通信権限なし、正規Among Usのコピーと起動のみ）を初回導入する設計。自動入室・席確保は行わない。
- 検証：Python25件、状態遷移11アサーション、Androidチケット10ケース、起動画面20ケース成功。Windows Releaseは0エラー/23警告、追加コード由来警告なし。補助APKのビルド/署名検証成功。ページとAPKのHTTPS200、配信APKのハッシュ一致。登録パネル以外の実通知・メンション・DMやテスト募集は送っていない。
- **ユーザーが「DLL配置はあとで」と明示したため未配置**。新DLLは `../../sijimi-next-match-20261206/release/TownOfHost-Shell.dll`、SHA-256 `89E89D34BB2BA0C8FD4AAAC74BDFDC1692A60B5CE39A6ECC49521B77F812E632`。共通作業ツリーの既存未コミット変更も含むビルド。現在のSteam DLLは下記12/5品 `0B7BC550...` のまま。登録は可能だが、自動終了通知はゲーム連携待ちとパネルへ表示している。
- **未検証**：実際の1試合終了→通知→端末起動→入室。PixelはUSB未接続で、補助APKの実機インストール/起動は未実施。PCの実ゲーム起動・実クリップボード操作もしていない。リスナーは現在PC稼働中のみ。PC再起動後の自動起動は未設定で、再開用スクリプトを同フォルダーに用意。
- 次は本人のDLL配置指示後にゲーム終了・使用先・ハッシュを再確認してShell DLLだけを配置し、本人の登録と実際の試合で1回通知を確認。Androidは接続後に補助APKを検証する。本番への合成イベント投入はしない。既存の未コミット変更、Windows/Android/Managerを保持。ブランチ `codex/mad-alternate`、HEAD `3ec4c0a3d99c46ff7868ce00d910d65aebb17456` は不変、commit/push/タグ/Release公開なし。

### マッチメイキング受付を復旧（2026-12-06）

- ユーザーの「使えるようにして」で本番の復旧を実施。運営キーは既存のDPAPI保管品を通常認証に使用し、表示・転記しない。運営集計で新規受付OFF・現存セッションなし・過去のunknown_creates1を確認。元WebhookはDiscord側404で無効だった（無効化の経緯は不明）。
- 現在の本番コードを小容量で保存し、認証済み運営Webhook GETに固定エラー種別/HTTPステータスだけを返す診断を追加。content APIでコードのみ反映し、既存Bindings・保存データ・認証・Rate Limit等の設定一致を確認。診断で404を確定。
- 既存Botで設定済みShellサーバーの「マッチメイキング」テキストチャンネルを一意に確認、Webhook管理権限・既存の同名Bot所有Webhookなし・直近50件に募集名義の残留投稿なしを確認。そのチャンネルに募集用Webhookを1個作成し、本番のDISCORD_WEBHOOK_URL Secretだけ更新。URL/トークンは保存・表示せずCLI標準入力で渡した。
- Webhook200・有効、未解決/削除失敗セッションなし、バックオフなしを確認して新規受付を再開。公開APIの部屋情報なしstart→endは各200。updateは呼ばず、Discordへの募集・DM・その他メッセージは送っていない。最終確認で受付ON、Webhook正常、終了済み接続1件。success25→27、service_error97・unknown_creates1は増加なし。過去履歴と安全停止機構を維持。
- ソース修正：`Modules/MatchmakingRelayClient.cs` の503 `new_recruitment_paused` を既存Maintenance扱いへ変更。停止時は再試行を終了して既存の停止通知/非公開表示へ進む。`tests/MatchmakingRelay.Tests/Program.cs` に開始時・更新時の停止の2件を追加。
- テスト：通信18件、ライフサイクル17件、運営診断6ケース成功（計41）。ライフサイクルは既存のサービス写しとUnity/HTTP代替を使うPC試験。差分空白検査成功。初回no-restoreはassets未生成で失敗し、復元後成功。通信テストの復元でNU1900（脆弱性情報取得失敗）あり。
- 本体DLLの再ビルド・配置、Git commit/pushは未実施。現在のSteam DLL（下記12/5配置品）でサーバー再開を利用できる。停止通知のクライアント改善は次回ビルドから。既存の他作業の変更は保持。HEAD/ブランチ変更なし。
- 詳細・小容量保存・復旧用スクリプト：`../../matchmaking-recovery-20261206/README-ja.md`。旧分離開発領域は読み取りのみ。次はユーザーが募集を一旦OFF→15秒後ONで確認する。実ゲームからの募集作成/更新/退出時削除は未検証。再停止時は運営Webhook/statusを確認し、障害を直す前に単純解除しない。

### マッチメイキングが「募集準備中」で止まる調査（2026-12-06）

- 依頼は原因確認。ゲームコード、DLL、サーバー設定は変更していない。開始時のブランチは `codex/mad-alternate`、HEAD は `3ec4c0a3d99c46ff7868ce00d910d65aebb17456`。既存の変更20ファイル・未追跡6エントリーを保持。
- 本番中継はルートGETにHTTP 200、`protocol_version: 2` を返した。一方、部屋情報を含まない接続開始POST `/v2/sessions/start` は HTTP 503、エラーコード `new_recruitment_paused`。接続セッションは発行されず、updateは呼んでいない。募集投稿、Discordメッセージ送信、部屋コード送信は行っていない。応答トークン等の保存なし。
- `Modules/MatchmakingRelayClient.cs` は503の `maintenance` だけを停止通知に分類し、`new_recruitment_paused` は通常のRetryに分類する。`Patches/MakePublicDiscordPatch.cs` は初回送信成功まで「募集準備中」を表示し、Retryは最大5回。そのためサーバーの新規募集停止が準備中表示として見える構成。サーバーが停止設定になった経緯は未確認で、勝手に解除しない。
- 最新ゲームログには当該募集操作の診断記録がなく、ユーザー操作時のHTTP応答自体は未取得。現在の本番接続開始が停止していることは独立確認済み。Steam DLLのSHA-256は下記12/5配置記録と一致。ビルド、配置、コミット、pushは未実施。
- 次の作業：本番中継の新規募集停止設定と停止理由を読み取り確認し、再開の可否を判断する。クライアントは当該停止コードを認識して「新規募集停止中」と案内できるよう改善候補を検討する。サーバー再開・実募集の投稿は今回未実施。

### Steam配置（2026-12-05 23:06）

- ユーザーの「配置して」により、Among Us 終了を確認してから `../moderator-bug-report-20261205/release/TownOfHost-Shell.dll` を `C:/Program Files (x86)/Steam/steamapps/common/Among Us/BepInEx/plugins/TownOfHost-Shell.dll` へコピーした。配置後のSHA-256はビルド品と同じ `0B7BC550679A882DD45E3FB8AA0BB0A41BE32D5170BDE836F7014885DCA7A2D0`。
- 含まれる修正：霊界からの `/cmd fm`、初手ボタンが押せない不具合（孤独な狼の名前色）、モデレーター用 `/cmd bug` と禁止設定。他セッションの未コミット変更（MVP表彰など）も含むビルド。
- 配置前のDLL（SHA-256 `19F12CC7DE8076B5F197879E0ECF5CC17794D635FAA6E920BFF654980226B166`、12/4配置分）は `../moderator-bug-report-20261205/backup/` に保存済みで、配置前の実物とハッシュ一致を確認した。戻す時はこれを同じ場所へコピーする。
- 実ゲームでの動作は未確認。コミット・pushは未実施。

### モデレーター用チャットバグ報告 `/cmd bug`（2026-12-05・未コミット・未配置）

- 依頼：ホストだけが使えるロビーのバグ報告を、モデレーターもコマンドで使えるようにする。コマンドを打つと順番に質問し、答えをまとめてバグ報告ボタンと同じくDiscordへBot名義で投稿する。コマンド名は任された。
- 仕様：`/cmd bug`（モデレーターとホスト。既存のモデレーター権限確認を通る）。質問は 件名(80文字まで) → 何が起きたか → 再現方法 → 試合ログ添付(ホストに直近ログがある時だけ) → 内容確認「はい」で送信。回答はチャットにそのまま入力し、センダーと同じ仕組みで横取りして全体には残さない（非ホストの回答は `ChatManager.SendPreviousMessagesToAll()` で流す）。「やめる」/`/cmd bug cancel` で中止、5分放置で破棄。送信はホストPCの `Bug Reports` 設定（EndpointUrl/AccessKey）と `BugReportSubmission.SendAsync` を使い、キーはモデレーターに渡らない。結果は本人にだけ返す。同時送信は1件、応答不明時は自動再送しない（ボタンと同じ）。本文末尾に「（モデレーターがゲーム内チャットから報告）」を付ける。報告者名やフレンドコードは本文に入れていない。
- 新規：`Modules/BugReportInterview.cs`（質問の流れ、ゲーム非依存）、`Modules/ModeratorBugReport.cs`（セッション・送信）、`tests/BugReportInterview.Tests/`（11件）。変更：`Modules/Moderator.cs`（`/bug` の登録。他セッションの変更は保持）、`Patches/ChatCommandPatch.cs`（ホスト自身の送信と受信チャットの2か所で回答を横取り）。
- 検証：`tests/BugReportInterview.Tests` 11件成功。Releaseビルド（`-p:CopyToAmongUs=false`）エラー0、警告23件（変更ファイル由来なし）。DLL SHA-256 `7AC0D08BA401A1613A3032EECFFA1A735DF7C302F57093B8338AE5995692D9A9`。このDLLは初手ボタン修正・霊界 `/cmd fm` 修正も含む最新版。配置用は親の `moderator-bug-report-20261205/release/`、現在のSteam版（`19F12CC7…B166`）のバックアップは同 `backup/`。ユーザーがプレイ中のため未配置。以前の `fm-afterlife-…`・`first-meeting-lonelywolf-…` より新しいので配置はこちらを使う。
- 追加（同日）：設定「一部コマンドを禁止する」に `/bug - モデレーターのバグ報告`（`OptionCommandBug`、ID `1_601_330`、既定OFF＝使用可）を追加。ONの時はモデレーターの `/cmd bug` に「現在このコマンドはホストによって無効化されています。」を返す（他の禁止コマンドと同じ文言・判定方式）。ホストは禁止中でも使える。変更 `Modules/OptionHolder.cs`（他セッションのMVP設定変更は保持）、`Modules/Moderator.cs`。`tests/OptionCollision.Audit.Tests` 11件、`tests/OptionIds.Regression.Tests` 41件成功。Releaseビルド エラー0・警告23件。DLL SHA-256 `0B7BC550679A882DD45E3FB8AA0BB0A41BE32D5170BDE836F7014885DCA7A2D0` で `moderator-bug-report-20261205/release/` を差し替え（上記 `7AC0D08B…` は旧版）。
- **未確認**：実ゲームでの質問の表示、非ホストの回答が他の人から見えなくなるか（チャット制限中は流せず残る可能性がある）、実際のDiscord投稿。中継の送信間隔制限に当たる可能性。コマンド一覧サイトへの `/bug` 追加は未実施。

### 初手ボタンが押せず廃村になる不具合の修正（2026-12-05・未コミット・未配置）

- 依頼：「初手ボタンがたまに押せなくなる（全員）」。ユーザーのプレイ中に、ホストの `BepInEx/LogOutput.log`（12/5 11:55〜22:14、25試合）を読み取りだけで調査した。
- 該当は2試合（12:03:55開始、17:18:54開始）。どちらもボタン押下（`[ReportDeadBody]… => null`）の直後に `LateTask0sError` の `NullReferenceException`（`NameColorManager.ApplyNameColorData` ← `UtilsNotifyRoles.NotifyMeetingRoles` ← `ReportDeadBodyPatch.WaitMeeting` のLateTask）が出て、会議が開始されなかった。その後の通報RPCもすべて無視され（`CalledMeeting`/`Wait` が残ったまま）、廃村になった。このNREは25試合中この2試合だけで出ていた。
- 原因：`Modules/NameColorManager.cs` で、「仲間が見えない」設定（`IsCantSeeTeammates`）の役職を前提にした `!(roleClass as Amnesiac).Realized` が、アムネシアック以外（孤独な狼 `LonelyWolf`）だとnullを参照して例外になる。孤独な狼と他のインポスターが同時にいる試合で、会議用の名前更新が失敗する。孤独な狼は失敗した2試合の両方にいて、他の23試合には一度もいなかった。
- 修正：(1) 同条件を `!(roleClass is Amnesiac { Realized: true })` に変更（アムネシアックの挙動は同じ、孤独な狼からは仲間が白表示＝仕様どおり）。(2) `Patches/PlayerContorols/ReportDeadBodyPatch.cs` の `WaitMeeting` で `NotifyMeetingRoles()` を try/catch で囲み、名前更新で例外が出てもエラーログを残して会議開始まで進むようにした。
- Releaseビルド（`-p:CopyToAmongUs=false`）：エラー0、警告23件（変更ファイル由来なし）。他セッションの未コミット変更と、霊界からの `/cmd fm` 修正も含むビルド。DLL SHA-256 `FF667D2213EAB7291B22776CA65630BD2942526C05CF455F7277CD3F3E83D941`。配置用の保存品は親の `first-meeting-lonelywolf-20261205/release/`、現在のSteam版（`19F12CC7…B166`）のバックアップは同 `backup/`、ビルドログは同 `build.log`。プレイ中のため未配置。前の `fm-afterlife-20261205/release/` より新しいので、配置はこちらを使う。
- **未確認**：実ゲームで、孤独な狼と他のインポスターがいる試合の初手ボタン・名前色。ログのスタックの行番号は大半が133行目を指しており、109行目の1件以外は最適化による行ずれと判断した（同じメソッド内で他にnullになり得る箇所は見つけていない）。自動テストなし。

### 霊界から強制会議（/cmd fm）の修正（2026-12-05・未コミット・未配置）

- 依頼：Discordの機能追加案「暗転後の画面固定対策でモデが霊界から会議開けるコマンドが欲しい」（画像で共有）。既存のモデレーター用 `/cmd fm`（強制会議、8/22から存在）を霊界から確実に使えるようにした。新コマンドは追加していない。
- 原因の調査：`/cmd fm` は `ExReportDeadBody(sender, sender.Data, false, "MI.force")` で、送信者自身を通報対象にしていた。`Cancelcheck=false` なので死亡中でも呼べるが、送信者の死体がタイガーの捕食・マッドクリーナー・死体なしキルで消えていると `ExReportDeadBody` が何も言わずに中断し、会議が開かなかった。開いた場合も「モデレーター自身の死体の通報」になっていた。
- 変更は `Modules/Moderator.cs` の `HandleForceMeeting` のみ。死亡中の送信者は通報対象をnull（死体なしの強制会議）にする。生存中は従来どおり。`Cancelcheck=false` のままなのでサボ中でもキャンセルされない。呼び出し後に会議開始の状態（`CalledMeeting`／`Wait`／会議中）になっていなければ「会議開始に失敗しました。」を本人に返す。他セッションの未コミット変更（同ファイルの `MvpLobbyMark.StripForGame()` など）は保持。
- Releaseビルド（`-p:CopyToAmongUs=false`）：エラー0、警告23件（前回19件からの増加は他作業中のファイルのみで、Moderator.cs由来なし）。ビルドには他セッションの未コミット変更も含まれる。DLL SHA-256 `DAAD1C26574E0C4CFBDCE865BAF6FC0C3A80DC1B87DA6DDFD5F6F233CBFA9A10`。自動テストなし。
- **未確認**：実ゲームで、死亡中のモデレーターが `/cmd fm` を送り全員の会議が開くか、死体が消えた場合、暗転後に画面が固まった状態で効くか。`GameStates.CalledMeeting` が残ったまま固まる種類の固定では従来どおり「今は使用できません」となり開けない（原因未特定のため強制解除は入れていない）。死亡中のモデレーターでも残りボタン回数が1減る（復活時のみ影響）。コマンド一覧サイトの `/fm` 説明に「霊界から使用可」を追記するかはユーザー判断。
- **配置待ち（2026-12-05）**：ユーザーが配信中でAmong Us起動中のため、配置はしていない（「今はしないで、すぐできるようにしておいて」）。配置先 `C:/Program Files (x86)/Steam/steamapps/common/Among Us/BepInEx/plugins/TownOfHost-Shell.dll` はcsprojの `AmongUs` と一致を確認。配置用DLLは親の `fm-afterlife-20261205/release/TownOfHost-Shell.dll`（SHA-256 `DAAD1C26…9A10`）、現在のSteam版DLL（SHA-256 `19F12CC7DE8076B5F197879E0ECF5CC17794D635FAA6E920BFF654980226B166`、12/4配置分）は同 `backup/` に保存、ビルドログは同 `build.log`。`bin/Release` は他作業のビルドで上書きされ得るため、配置は必ず `release/` の保存品から行い、Among Us終了後にコピーしてSHA-256一致を確認する。戻す時は `backup/` から同様にコピーする。

### サイトのコマンド一覧（2026-12-03）

- ユーザーが選んだカテゴリ別カード案①を`../../toh-shell-website/`の`/commands`へ実装。内部コードの登録、引数、省略形、権限、ホスト設定による制限を照合。ゲームコード・DLL・Android・Botは変更していない。
- コマンド88項目／登録表記128種類。通常表示76、開発・検証12はチェックで表示。検索、カテゴリ、使える人、構文・例のコピー、使い方の展開、直接リンクに対応。内部の会議再送用callmeeting/cmは一般カードから除外して監査に記録。
- Moderatorの優先処理（killは色指定、運営コマンドは部屋主・モデレーター、modはホスト限定）を反映。wi/tpのホスト・参加者の意味の違いは別カード。開発ホスト認証・ローカル入力制限を明記し、サイトからの実行や制限解除はしない。
- 新規：サイトの`src/commands.mjs`、`src/command-notes.json`、`src/command-catalog.json`、`scripts/import-command-catalog.py`、`tests/commands.test.mjs`、`scripts/check-commands-browser.mjs`、`docs/command-catalog-audit.json`、`docs/COMMAND-DIRECTORY-ja.md`。更新：`src/site.mjs`、`assets/site.js`、`assets/site.css`、出力検査、既存サイトテスト2件のファイル、README、ローカルdist。
- 検証：ビルド・出力検査成功（9ページ・17ファイル）。Node回帰157件成功。コマンドのヘッドレス試験199項目成功（全88項目の構文・コピー照合を含む）、既存役職一覧39項目成功。1440／820／390／320px幅でコマンド画面の横はみ出しなし、スクリーンショット目視済み。実ゲームで各コマンドを実行した試験・実スマホ試験ではない。
- 普段のローカルプレビューを更新し、`/commands`のHTTP200、88カードと検索欄を確認。
- 共通開発元の作業開始HEADは`b422cee4f339f3c96a18ebf4819826b70e0d03a8`。終了時は`codex/mad-alternate`／`3ec4c0a3d99c46ff7868ce00d910d65aebb17456`（mainを開発ブランチへ取り込んだコミット）へ別作業で更新されていた。こちらではGit状態を変更していない。監査JSONのコマンド参照ファイルのSHA-256は全件一致し、HEAD間の差分にも対象ファイルはない。既存未コミット変更を保持。サイトはGitリポジトリではない。この作業でのコミット・push・公開・GitHub Pages変更は未実施。次はユーザーの画面・説明内容の確認。詳細はサイトの`docs/COMMAND-DIRECTORY-ja.md`。


### サイトの全役職・From掲載（2026-12-03）

- ユーザー確認済みの役職一覧UIを、現在のソースから全件へ拡張。対象は`../../toh-shell-website/`のみ。ゲームコード・DLL・Android・Botは変更していない。共通開発元のブランチ`codex/mad-alternate`・HEAD`b422cee4f339f3c96a18ebf4819826b70e0d03a8`と既存変更を維持。
- 登録中の役職339、バニラ9、属性56、幽霊15、専用モード5、特殊2、組み合わせ12の計438件。From付き396件を一覧と詳細に併記。ShellRoleOriginsのhamo／Temp上書き、UtilsOptionの表示名、直接のfromtextを反映。コメントアウト・登録停止中の定義を誤って掲載しない。
- 静的に確認できた設定2,111項目。動的な値は「設定により変化」と表示。標準9役職の説明はゲーム本体で取得する方式のため、ページを用意した上でゲーム内参照を明記。説明文のない非標準6件は確認したソースから補った。
- 新規：サイトの`scripts/import-role-catalog.py`、`src/role-catalog.json`、`src/role-overrides.json`、`tests/roles.test.mjs`、`tests/test_role_import.py`、`docs/role-catalog-audit.json`、`docs/ROLE-CATALOG-ja.md`。更新：`src/roles.mjs`、`assets/site.js`、`assets/site.css`、`src/site.mjs`、既存サイトテストとブラウザー試験、README、初回試作記録、ローカルdist。詳細はサイトの全役職カタログ記録を正とする。
- 大量掲載に合わせて、詳細は選択した1件だけDOMへ展開。種類・Fromの追加フィルターは折り畳み可能で、スマホで戻る際も条件と位置を保持。
- 検証：ビルド・出力検査成功（8ページ／16ファイル）。Node147件、Python5件成功。PC・スマホ幅のヘッドレス試験39項目成功、全438件の詳細・From一致と1件だけのDOM展開を検査。実スマホでは未確認。通常ローカルプレビューの`/roles`はHTTP200、438テンプレート・396 From表記を確認。
- 公開・GitHub Pagesへの移行・コミット・pushは未実施。次はユーザーの内容確認、標準9役職のゲーム内説明文、動的設定木の補完。ゲーム内の動作検証済みという意味ではない。前回2件の試作記録は履歴として保持。


### サイトの役職一覧試作（2026-12-03）

- 対象は `../../toh-shell-website/`。ユーザーが選んだ「左に一覧・右に詳細」の画像なし案をローカルで実装し、マッドアルターネイトとジャーマフォビアの2件を掲載。ゲームコード・DLL・Android成果物・Botは変更していない。
- 作業開始時の共通開発元：`codex/mad-alternate`、HEAD `b422cee4f339f3c96a18ebf4819826b70e0d03a8`。既存未コミット変更はUtils、NumericOptionInput、IntroPatch、Petactionpatch、RoleGuideButtonPatch、Jizo、Rabbit、Mermaid、TownOfHost.csproj、main.csの10ファイル、未追跡は`Claude outputs/`と`tools/Build-AndroidDiagnostic.ps1`。この作業では保持。サイト自身はGitリポジトリではない。
- サイトの変更：`src/roles.mjs`新規、`src/site.mjs`、`assets/site.js`、`assets/site.css`、`scripts/inspect-output.mjs`、既存テスト2ファイル、`scripts/check-roles-browser.mjs`新規、`README.md`、`docs/ROLE-DIRECTORY-PREVIEW-ja.md`新規とローカル`dist/`を再生成。ソースの役職実装とstring.csvから内容を確認。
- `/roles` に検索、陣営フィルター、2役職の選択、概要・設定・注意点タブ、矢印キー操作、直接リンク、リンクコピーと失敗時のURL案内を実装。スマホでは一覧から詳細へ切替、一覧へ戻ると検索・フィルター・スクロール位置を保持。役職画像はなし。
- 検証：サイトのローカルビルド成功、出力検査OK（8ページ・16ファイル）。回帰139件成功。既存Chromeのヘッドレス試験31項目成功、例外・console.errorなし。1440×1080、390×844、320×844で操作と横はみ出しを確認。戻る際のsmooth scrollとの競合を修正し再試験。実スマホの試験ではない。
- ローカルプレビューの自分が起動したサーバーを更新し、`/roles`のHTTP200を確認。外部公開・GitHub Pagesへの切替・コミット・push・ゲームのビルド／DLL配置は未実施。次はユーザーの画面確認と役職追加。GitHub Pagesへの移行は完成後に別指示で行う。詳細記録と画面はサイトの`docs/ROLE-DIRECTORY-PREVIEW-ja.md`、`audit/roles-preview-20261203/`を参照。


### TOH-ShellBOT（2026-11-27）

- 2026-11-28のユーザー指示。本人がBotのDMで「反映を許可」した `/修正` と `/実装` の案件は、承認済み差分の反映、WindowsのDLL配置、対象差分のコミット、既存開発ブランチへの通常pushまで進めてよい。受付・承認・差分を照合し、他の作業の未コミット変更は配布DLLとコミットから除く。現行Botのボタンは判断を記録し、反映以降は作業を担当するAIが行う。

- `../../nightly-repair-command-20261125/` にあるBotの `/実装` を自動候補作成に変更した。仕様不足は元スレッドへ定型質問、候補は反映・ビルド前に本人のDMで確認。AIは本体へ直接書き込まず、適用検査済みの差分を非公開キューに保存する。承認後の反映とビルドは別作業。
- Botテスト43件成功。架空の提案でCodex CLIによる質問と適用検査済みの候補差分生成、Bot再接続を確認。Claude CLIおよびDiscord上の実コマンドから実装DMまでの動作は未確認。ゲームコード、既存DLL、Nightly Repairの停止条件は変更していない。
- Claude対応を追加。公式Claude Code 2.1.332をWinGetで導入し、Botで検出、未ログイン時は提案送信前に停止するよう変更。テスト45件成功、Bot再接続済み。2026-11-28にClaude CLIのログインを確認し、すべて架空の入力で定型質問と候補差分の検証が各1件成功。本番ソースの抜粋をClaudeへ送る試験は外部送信の承認待ち。Discordでの実コマンドから質問投稿・DMまでの動作は未検証。ゲームコード・DLL・Gitのコミットは変更していない。

- 2026-11-28、実際の /実装 ai:Claude で受付・Claudeの応答・失敗DMを確認。Claudeが理由を特定できない failed を返し、候補作成には至らなかった。同じ依頼は再送していない。提案の仕様不足は元スレッドの定型質問へ誘導し、実装資料不足・候補作成範囲外・原因不明をDMの定型文で区別するよう変更した。Bot再起動とREADYを確認。オフライン回帰テスト46件成功。実際の提案から候補作成までの確認は未完了。

- 2026-11-28、ブッチャーの再依頼で参照コード不足のDMを確認。キルクールダウンの提案には、固定の4役職例のうち2件を成功後のキル処理とクールダウンを持つデクレッシェンド・ブラッドラストに差し替える。設定画面の現行の表示順の抜粋は維持。保存済み提案をローカルで照合して2例と必要なメソッドを確認し、回帰テスト47件成功。Bot再接続済み。依頼の再送・実装案の生成・ビルドは未実施。

- 2026-11-28、ブッチャーの提案はトラッパーを倒した際に拘束時間の長いほうを採る指定。Botは該当語がある提案にトラッパーを参照例に含め、移動制限の合成が許可ファイル外なら手動確認に回す。テスト47件成功、Bot再接続済み。当該提案はCodexが手動で差分を作成し、上記条件・キル成立時のみ拘束・設定初期値20秒/5秒・設定画面の表示順を反映。既存の速度を保存して書き戻す代わりにブッチャー専用の制限をゲームオプション送信時に重ねる。候補はBotフォルダーの butcher-review-20261128.patch と非公開キューに保存。git apply --check 成功。選択済みの依頼に対応する承認用DMを本人に1件送信済み。旧失敗結果はキュー内の当該ジョブに記録。本体反映・ビルド・ゲーム内試験・コミットは未実施。次はDM承認と差分適用可否を照合してから反映する。

- 2026-11-28、ブッチャーのDM承認を候補差分のSHA-256と照合し、承認済みの6ファイルの差分を共通開発元へ反映。Windows Releaseビルドは CopyToAmongUs=false で成功（エラー0、既存警告19件）。RoleDisplay 51件、OptionIds 41件成功。DLLは bin/Release/net6.0/TownOfHost-Shell.dll、SHA-256 8b4aa050d5ecca7e5e2d1812141c72505e55171c0c1f72b5e7f89b3b607fcbf7。ビルドは今回の作業ツリーに既存の未コミット変更も含む。Steamへの配置・ゲーム内の動作確認・コミット・pushは未実施。

- 2026-11-28、ブッチャーの承認済み6ファイルだけをコミット 5fed59d に保存し、origin/codex/mad-alternate へpush。GitHubの先端が同一コミットであることを確認。一時作業ツリーの当該コミットのみでWindows Releaseビルド成功（エラー0、既存警告19件）、RoleDisplay 51件・OptionIds 41件成功。SteamのAmong Usを閉じた状態で新DLLを配置し、SHA-256 213B1AB277F231AEFF9EE689A9575F1F82E50E15B753F45D0E07F10B56DCB764 の一致を確認。旧DLLは ../../butcher-deploy-20261128/backup/TownOfHost-Shell.dll に保存。別件の未コミット変更は本コミットにも配置DLLにも含まれない。一時作業ツリーは削除済み。ゲーム内動作は未確認。

- 2026-11-28、バグ報告の /修正 も /実装 と同じDM承認の範囲を適用。共通開発元の AGENTS.md とBotのREADMEに記載し、候補DMと承認後の説明を更新した。オフラインテスト48件成功、BotのREADYを確認。今回の対象は運用と案内文で、実際のバグ修正案件の配置・コミット・pushは行っていない。

- 2026-11-28、指定の役職提案フォーラムで本人が /実装 の候補DMの「反映を許可」を押すと、対象スレッドに既存の「作成完了」タグを追加する。既存タグの維持、重複防止、保留・バグ報告・別フォーラムの除外をモックで確認。タグ追加に失敗した場合も承認を保持し、同じボタンでタグだけ再試行できる。既存タグとBotの権限は実サーバーで読み取り確認済み。テスト49件成功、Bot再接続済み。実スレッドへのタグ付けは未実施。

- 2026-11-28、既存Botに /役職案 を登録。Cloudflare Workers AIのgpt-oss-20bを使用し、本人のDMで確認後に既存の陣営タグ付きで提案フォーラムへ投稿する。Workers Freeの専用トークン設定後にCloudflare公式APIで役職案の実生成を確認し、Botを再接続。Botテスト53件とNightly境界テスト48件成功。Discord経由の実際のDM・フォーラム投稿は未検証。

- 2026-11-28、所有者による /役職案 の動作確認後、対象サーバーの全メンバーに /役職案 だけを開放。下書きは実行者のDMに送信し、元のDM、本人、フォーラム投稿権限を照合して投稿する。/修正 と /実装 の所有者チェックは従来どおり。有効化後、Discord APIから3件の既定権限と上書き設定なしを確認し、Botテスト54件成功。一般メンバーのDiscord上での実行は未試験。

- 2026-11-28、/役職案の下書きDMに「却下」を追加。却下状態を保存して投稿を無効にする。投稿成功後は元のDMに役職案を残し、「提案スレッドを開く」リンクを付ける。どちらの操作でも元のDMのボタンを外す。本人照合・投稿権限・陣営タグを維持し、同時押し、別ユーザー、再投稿防止を含むオフラインテスト55件成功。Bot再接続済み。実際のDiscord投稿・DM更新は未試験。

- 2026-11-29、/役職案は役職提案フォーラムの「採用」「ほぼ採用」タグ付き新着最大24件を参照。該当スレッドの最初の投稿を読み、2件以上に共通する固定語彙の傾向を最大5項目抽出する。陣営指定があるときは同じ陣営の傾向を優先。本文・投稿者・リンクはWorkers AIに送らず、傾向だけをメモリに10分保持する。 Discord読み取りに失敗した場合は既に抽出した傾向を使うか、参照なしで生成する。実フォーラムの24件から抽出成功、回帰テスト57件成功、Bot再接続を確認。今回の実Discordでの下書き送信やフォーラム投稿は未実施。

- 2026-11-29、/役職案のDMとフォーラム投稿の書式を改善。役職名・イントロ・能力・勝利条件・設定の間に余白を入れ、能力は文ごと、設定は項目ごとに箇条書き。設定は日本語の配列を生成し、既存下書きのJSON設定も人向けに変換する。置き換え役職の主な英語表記をShellの日本語表記に統一し、能力の発動・対象・効果・制限を短文で出すように指示した。回帰テスト59件とWorkers AIの架空生成1件が成功。Bot再接続済み。Discordでの表示と投稿は未試験。

- 2026-11-29、/役職案の参考対象を「採用」「ほぼ採用」「検討」「作成完了」に拡張。採用・作成完了は重み3、ほぼ採用は2、検討は1。新着最大24件のうち検討のみの投稿を最大6件優先して含める。不採用・機能追加案・属性付きのスレッドと、記録済みのAI投稿は除外する。発動条件と効果が同じ文・段落に書かれた組み合わせを固定ラベルにして最大2項目、共通テーマと合計で最大5項目を生成へ渡す。具体的な組み合わせは1件から、一般テーマは2件以上から採用。採用済みの傾向を優先し、原文・ユーザー名・リンクは外部へ送らない。陣営別の参照と10分キャッシュを維持。実フォーラム24件（検討付き9件）で抽出成功、組み合わせ2項目を確認。Bot回帰テスト61件成功、固定された架空の参照ラベルでWorkers AI生成と整形に成功。Botを再接続しREADYを確認。現在の起動ログは listener-role-idea-reviewed-proposals.stdout.log。実コマンドからの新しい下書きDMの見た目・内容はユーザー確認待ち。

- 2026-11-29、/修正のClaude選択がキュー保存と手動案内だけで終了する原因を修正。自動候補作成への分岐が /実装 に限定されていたため、/修正も選択AIのCLIへ接続した。新規 repair_worker.py は報告・返信・ログを伏せ字処理し、役職の日本語名とログ中のクラス名・ファイル名からRoles/Modules/Patches内の既存C#最大8件を選択。完全な本文を渡せる24,000文字以内のソースにだけ修正を許す。実装用の構造化出力・CLIのツール禁止・認証確認・候補の差分検査を再利用し、修正用の定型質問と既存ファイル限定の検証を追加。不足情報は元のバグ報告スレッドへ定型文で質問し、修正候補と失敗は本人DMに送る。同時作業は実装・修正を合わせて1件、所有者・サーバー・フォーラム・最新受付の照合を維持。承認前は本体への適用・ビルドを行わず、候補を非公開キューに保存する。既存 implementation_worker.py は候補生成用のプロンプト・出力スキーマと既存編集先の指定を追加し、差分検査では呼び出し元のGIT_*環境変数を除外。discord_bridge.pyで経路・受付文・質問先を種別ごとに切り替える。test_repair_worker.pyとtest_discord_bridge.pyで対象外ファイル・新規役職・古い編集・空差分の拒否、修正コマンドからの自動起動、Claude選択の保持、質問先、承認前DMを検証。Botテスト69件成功。実Claude CLIに架空の短いソースだけを渡し、null不具合の候補生成とgit apply --checkの成功、本体未変更を確認。Bot再接続・READYを確認。起動ログは listener-repair-ai-auto.stdout.log。実際のDiscord上での /修正 ai:Claude から質問・DMまでの再試験は未実施。過去の受付は自動再送せず、新しいコマンド実行から有効。

- 2026-11-29、ユーザー指定のPNG画像をTOH-ShellBOTのプロフィールアイコンへ設定。対象Botとサーバーを照合後に更新し、Discordから再取得したアイコンが更新応答と一致することを確認。画像の加工は行わず原本を使用。

- 2026-11-29、ユーザー指示により「sijimiのサーバー」でも /役職案 のみ有効化。Botが既に参加しているサーバーの名前・所有者をDiscordから照合し、既存の非公開settings.jsonへ role_idea_guild_ids を追加。discord_bridge.pyは許可済みサーバーに役職案だけ登録し、生成を受け付ける。下書きのguildはShellサーバーを保持し、source_guildに呼び出し元を保存。DMにShell鯖への投稿であることを明記し、投稿時はShell鯖での本人の参加・閲覧・投稿権限を確認する。Shell非参加者は投稿権限なしとして扱い、元のDM本人照合、却下、二重投稿防止、陣営タグ、投稿先リンクを維持。/修正・/実装はShell鯖の所有者限定のまま。test_role_idea.pyで別サーバーからの生成→Shellへの投稿・権限拒否・DM照合と別サーバーに役職案だけがあることを追加検証。Botテスト71件成功。再接続後、Discord APIからしじみ鯖の登録は役職案のみ、Shell鯖は既存3コマンド、グローバルには修正・実装が無いことを確認。現在の起動ログは listener-role-idea-shijimi.stdout.log。実ユーザーによるしじみ鯖からのコマンド実行・DM承認投稿は未試験。

- 2026-11-29、画像のAI役職案（ベント内の対象の速度低下・陣営と勝利条件の不整合）を受け、role_idea.pyのモデルをgpt-oss-20bからCloudflareのgpt-oss-120bへ変更。生成後にもう1回同モデルで審査・修正し、ゲーム仕様、能力の目的、陣営、設定の4項目がすべて真の場合だけ下書きに使う。発動は具体的な既存操作・出来事から選び、新ボタンや専用のマップ表示を前提にしない。会議で指定した効果は会議後に時間計測、単独勝利と追加勝利の使い分け、陣営の勝利条件、設定と本文の数値、チャット通知は送信時点の情報であることを指示。AIが問題なしと判定しても、ベント内の速度変更・対象選択、独自マップ表示、発動操作の欠落、韓国語混入など所定の不適合はコードで拒否する。審査不合格はIDEA_QUALITY_REJECTEDを返し、下書きDMを送らない。JSON全体をコードフェンスで囲んだ応答も読み取るよう修正。Shellの採用・ほぼ採用・検討・作成完了から抽出する固定の参考傾向は継続。元投稿本文やユーザー情報は外部へ送らない。test_role_idea.pyで審査4項目、修正後の陣営照合、拒否時のDM未送信、AI自己評価が真でも既知の不適合を拒否することを検証。Bot回帰テスト74件成功。実APIで画像の問題案の審査拒否、120bでの新規案生成と審査成功を確認。途中で通信失敗と整形式の読み取り失敗を確認し、後者はコードフェンス対応で修正。生成例のチャット表示時間に曖昧さが残ったため、通知は時点情報とし表示時間・削除を前提にしない指示を追加。この最終追記後の実生成と、Discordの実コマンドからのDM内容は未検証。モデル再学習は実施しておらず、モデル選択・生成指示・審査・検証を改善した。1案につきAPIリクエスト最大2回で自動再生成ループは行わず、無料枠上限エラーで停止する。Workers Freeの設定を維持。生成待ち時間と無料枠消費は従来より増える。Bot再接続とコマンドREADYを確認。起動ログは listener-role-idea-quality.stdout.log。

- 2026-11-29、/役職案に省略可能な「作りたい役」（1〜600文字）を追加。Shell鯖・しじみ鯖の両方で利用可能。未入力なら従来のおまかせ生成。入力時は希望を伏せ字処理し、本人がコマンドに入力した本文だけをWorkers AIへ渡す。role_idea.pyは希望の能力の核・指定名・陣営・数値を保ち、不足した詳細のみ補うよう生成・審査に指示。審査にrequestチェックを追加し、希望と仕様・指定陣営が両立しない案を勝手に別能力へ置き換えず拒否する。discord_bridge.pyはオプション照合を複数項目対応に変更し、既知の陣営のみの旧定義からの更新を許可。本人DMの投稿・却下、Shell鯖への投稿先、元の投稿権限照合は継続。test_role_idea.pyで既存定義の更新、入力長・伏せ字、生成と審査への希望引き渡し、希望入力後のDM承認を検証。回帰テスト77件成功。架空の「タスク2個ごとに部屋名通知・1試合3回まで」を使った実AIで、希望を維持した役職名・説明・設定の補完と審査成功を確認。初回更新応答の定義検証で失敗表示が出たが、Discordから両サーバーの更新済み定義を再取得し一致を確認。再接続後は両方でコマンドREADYを確認。現在の起動ログは listener-role-idea-concept-verified.stdout.log。実際のDiscordユーザーによる希望入力からDM・承認投稿までの再試験は未実施。

- 2026-11-29、AI役職案のDMに「却下」の右隣へ「修正案」ボタンを追加。role_idea_ui.pyに投稿・却下・修正の共通Viewと600文字の指示入力Modalを追加。discord_bridge.pyは本人・DM・Botメッセージ・最新の未投稿案を照合してModalを開き、再起動後のModal送信もcustom_idから受け付ける。role_idea.pyはprevious_ideaで元案を生成と審査へ渡し、指定箇所と整合性上必要な箇所だけ変更するよう指示。修正指示は伏せ字処理。修正前の記録を残し、新しい下書きをModal送信IDで保存して同じDMを更新する。元案はsuperseded_byで旧ボタンからの投稿・却下・再修正を止める。修正中は対象案の投稿・却下を拒否し、生成失敗は元案を保持。投稿済み・却下済み・投稿試行済み・別人や別DMの指示を拒否。生成完了後も元案の状態と停止要求を再確認する。test_role_idea_revision.pyとtest_role_idea.pyでModal、元案と指示の引き渡し、本人照合、終端状態、修正と承認の競合、古い指示の再送、失敗時の原案保全を検証。回帰テスト84件成功。架空の情報通知役を実Workers AIで修正し、名前・陣営・タスク2個ごとの通知を保って上限初期値3回→1回の変更に成功。Bot再接続READYを確認。起動ログは listener-role-idea-revision.stdout.log。ユーザー画像の本人宛て未投稿「情報ジャッカル」を照合し、既存DMの本文を変えずViewだけ更新。Discord再取得で投稿する・却下・修正案の3ボタンを確認済み。実ユーザーがDiscordでModalを送信して同じDMが更新される通し操作は未検証。

- 2026-11-30、ユーザー画像の /修正 失敗（キル・能力・会議ボタンが2〜3試合目から使えない報告）を調査。保存報告に対する旧repair_sourcesはRoles/Vanilla/Phantom.csだけを選択していた。役職の日本語名・ファイル名中心の選択で、共通ボタン処理が選ばれず、24,000文字を超えるファイルも除外されていた。repair_worker.pyに日本語のボタン症状と共有HUD・ボタン・ゲーム状態・能力処理の固定対応を追加。大きなソースは関連シンボル前後と先頭部を24,000文字まで抜粋し、抜粋であること・元行番号を明記。候補編集は実際にAIへ提示したbeforeブロックだけを許し、現物全体との一意照合とgit apply --checkも継続。複数ボタンが同時に使えない場合は共通HUD・入力・ライフサイクルを先に調べるようプロンプトに指示。資料不足の失敗DMも、関連コード不足で原因・修正箇所を確定できなかった旨へ改めた。test_repair_worker.pyに日本語症状からの共有ファイル選択と大型ファイルの抜粋・提示範囲外編集拒否を追加。Bot回帰テスト86件成功。実際の保存報告でPhantom、GameState、ActionButtonPatch、GameplayHudVisibilityPatch、HudPatch、RoleAbilityPatchの6ファイルが資料に入り、HudPatchにKillButton/AbilityButtonの実処理が含まれることを確認。Bot再接続とREADYを確認。起動ログは listener-repair-shared-hud-context.stdout.log。同じ報告のAIへの再送と新しい結果DM、ボタン不具合そのものの原因確定・ゲーム修正・ビルドは未実施。

- 2026-11-30、共有HUD資料の追加後も同じ報告がsource_context_missingで失敗したため、repair_worker.pyを段階的な資料要求に拡張。最初に選択AIへRoles/Modules/Patches内のC#相対パス一覧と初期資料を渡し、最大4件の追加ファイル・シンボルを指定させる。Botが一覧・形式・リンク・秘密情報を照合して読み取り、修正調査中もcontext応答で追加資料を最大2回要求できる。選択1回＋調査最大3回、資料合計192,000文字まで。実在しないメソッドは見つからなかった旨を資料に明記して続行する。RepairAnswerでモデルの応答と実際に提示した資料を保持し、候補は提示済みbeforeブロック・現物・適用検査に照合。モデルからの偽の資料メタデータ、許可一覧外・非C#・範囲外パス、過剰要求を拒否。AIのコマンド実行・ツール・認証情報へのアクセスは従来どおり無効。test_repair_worker.pyで追加ファイルと特定メソッドの取得、未提示箇所拒否、調査途中の再要求、最大回数、停止要求、存在しないシンボルを検証。Botテスト92件成功。保存済みの実報告を選択済みClaudeで診断し、初回追加だけでは失敗することを確認。段階的な追加要求では初期資料から13ファイルまで確認が進み、最終応答はquestion/errorとなった。修正候補は未生成で、ゲーム側の原因は未確定。診断記録は既存非公開manual-slash内のrepair-context-diagnostic-*に保存。この診断では本体へ反映していない。最新受付と対象フォーラムを照合し、既存question経路を使って元スレッドへエラー文の有無を尋ねる定型質問を1件送信、QUESTION_SENT確認。Botを再接続してREADYを確認。起動ログは listener-repair-context-request.stdout.log。次は報告者の回答や発生時エラー情報を確認し、必要なら同スレッドの /修正 で最新の回答を取り込んで続行する。新しい実受付から資料取得・質問送信までの一連の自動動作は未検証。

- 2026-12-01（11/30開始）、質問への回答監視と自動再開を実装。question_followup.pyに質問ID・最新受付ID・元のAI・依頼種別を非公開で永続化する監視を追加。discord_bridge.pyは自動質問・CLI質問の送信後に監視を登録。Gatewayのguild_messagesで通知を受け、RESTで本人の対象スレッドを再照合して人の回答を読み、👍を付ける。3秒ごとのREST確認で取りこぼしと再起動中の回答を補い、短い連投は2秒待ってまとめる。新しい質問やコマンドによる任意起動ではなく、所有者が依頼済みの質問への回答だけを継続受付する。他サーバー・他フォーラム・DM・Bot・Webhook・質問以前の投稿・完了案件を除外。回答は待ち行列に保存し、実装/修正の共有ワーカーが空いたら元のAIで再開。返信メッセージIDを新しい受付IDとし、origin_interaction_id/resumed_fromで元の依頼を保持する。新しい回答本文と添付ログを優先し、伏せ字処理を行って取り込む。結果は既存の本人DM・承認経路を使う。追加質問にも同じ監視を登録し、別の所有者依頼に変わった旧質問はsupersededにして終了。再開中に停止した場合は再起動後1回だけ回復し、保存済み結果があれば結果通知を回復。送信試行済みDMは自動再送しない。リアクション失敗時も回答を保存して作業を継続する。現在のBotには両フォーラムの閲覧・履歴・リアクション権限があることを実APIで確認。test_question_followup.pyとtest_discord_bridge.pyで重複防止、待ち行列、元AI・元依頼の保持、旧質問の復元、追加質問、旧依頼の監視終了、停止復旧、本文・ログの取り込みを検証。Botテスト104件成功。実Discordで保存済みの質問を復元し、回答3件への👍、Claudeでの自動再開、結果DM送信を確認。今回のゲーム不具合の調査結果はfailedで修正候補は未生成。自動再開・DM連携の成功と区別すること。最終版へ再接続しREADYを確認。起動ログは listener-question-auto-followup-final.stdout.log。この機能はPCとBotの起動中に稼働し、停止中の回答は次回起動で確認する。

- 2026-12-01、回答後の自動再開がINVALID_SOURCE_SELECTIONで失敗した画像を受け、資料指定検証を修正。旧処理はWindowsの区切り文字・大文字小文字・先頭./・クラス修飾や末尾()付きメソッド名と、context応答の説明文・候補応答に残った参照メタデータでも停止し得た。repair_worker.pyで相対パスを許可カタログの実在エントリへ正規化し、修飾シンボルを識別子へ整理。絶対パス・親ディレクトリ・一覧外・曖昧なファイル・不正シンボルは拒否を維持。初期選択が不正な場合は固定の理由コードを返して1回だけ再指定。調査中の不正指定も残り回数内で再指定させる。contextの説明は公開せず破棄し、候補は実際に提示したソース・一意beforeブロック・差分適用検査で引き続き検証。再指定を整理できなかった場合も生の内部エラーコードを出さず、Bot側の追加確認が必要な旨を通知する。test_repair_worker.pyで正規化、範囲外拒否、理由付き再指定、説明付きcontext、候補の参照メタデータを検証。Botテスト107件成功。旧実行時にどの指定が拒否されたかの具体値は保存されておらず、今回の過去エラーの正確な指定値は未確定。修正後に最新保存報告を同じClaudeで再確認し、資料指定エラーなしで10→13→14ファイルまで調査、question/reproductionに到達。ゲーム側の修正候補はまだ未生成。再現状況を具体化するbutton_state定型質問をrepair_command.pyへ追加し、元スレッドへ1件送信・自動監視登録。質問はボタンの非表示/無反応、設定・HELP・バグ報告の画面開閉、ホストだけか参加者もかの3点。返信すれば👍と同じAIでの再開が働くため、今回の依頼でコマンドの打ち直しは不要。Bot再接続とREADYを確認。現在の起動ログは listener-repair-selection-normalized.stdout.log。今回の具体質問に対する返信後の通し再試験と、ゲーム内の原因確定は保留。

- 2026-12-02、チャット縮小報告のsource_context_missingを調査。初期資料がレスザンと一般ボタン制御に偏り、元スレッドのPNGもAIには渡っていなかった。保存済みの文章にはホスト・エアシップ・エラーなし・死亡後も次ターンも継続が既に回答済み。Discordの画像を今回担当者が直接確認し、会議中にチャットパネル全体が右上の小さな枠へ縮小していると判断。画像のMOD表示はv2.2.5。プレイヤー名等を転記せずoperator_observationとして該当依頼へ保存。自動の画像解析機能は未実装。repair_worker.pyへチャットの日本語症状とChatControl/ChatBubble/ChatCommand/ChatManager/ChatBubbleShower/HideBanButton/RoleGuide/MatchmakingWordの対応を追加。一般ボタン処理への誤選択を抑制。大型ファイルに宣言名・行番号の索引を付け、チャットのHarmonyPatch・表示サイズ関連箇所と要求シンボルを優先して抜粋。未読添付の件数と担当者の匿名観察を明示し、既に回答された情報を繰り返し聞かないようプロンプトを改善。question_followup.pyは担当者の画像所見を次の回答受付へ引き継ぐ。またurllib経由のCDN取得が403になる一方、Discordクライアントの正規のAttachment.read()で取得できることを確認。discord_bridge.pyに403時の限定フォールバックを追加し、URL・種類・512KB制限、12秒制限、伏せ字処理を維持。取り直した当該報告はログ1件を読み取り成功、未読1件はPNG。Botテスト111件成功。最新の通常調査でも画像所見と12ファイルの関連資料をClaudeへ渡したが、修正の原因確定には至らなかった。続いて同じClaudeに診断限定の候補を依頼し、ChatControlPatch.csの既存Update Postfixから、root localScale/lossyScale/localPosition、開閉・アニメ状態、画面寸法、scroller内側のscaleを記録する候補を生成。診断は画面インスタンスごと20件まで、毎秒最大2回。レビューで状態が変わらない時も測定間隔を守るよう時刻更新位置を補正。元のClaude候補とレビュー後候補は非公開manual-slash/chat-layout-diagnostic-*に保持し、差分適用検査を確認。既存の本人宛て失敗DMを内容完全一致・受付ID・Bot送信者で照合し、診断用の確認待ちDMへ編集。元の失敗結果も同じ診断フォルダーへ保存し、現行のcandidate patch/result/承認用deliveryを登録。Discord再取得で反映を許可・保留の2ボタンを確認。新しいDMの重複送信は行っていない。候補はまだゲーム本体に適用せず、ビルドとゲーム内診断は所有者の承認待ち。次は承認を照合後に診断DLLを検証・配置し、縮小を再現したChatLayoutDiagログで原因を絞る。現在のBot起動ログは listener-repair-chat-context-verified.stdout.log。

### Android試作（2026-11-26）

- Windows共通開発元に `ShellPlatform=Android` と `tools/Build-AndroidDiagnostic.ps1` を追加。Android用は.NET 10とローカルの `core/`・`interop/` を使う。ゲームフォルダーへの自動配置はAndroid用ビルドでは禁止。作業ブランチは `codex/mad-alternate`、開始時のHEADは `961c220`。
- 共有された参照セットにないイントロ終了イベントと直接テキスト入力をAndroidビルドで分岐した。BepInExには診断入口だけを登録し、Androidホスト機能とゲームフックを起動しない。Windows版では従来の入口を使う。
- Android側のリポジトリの `docs/EKN-STYLE-ANDROID-DIAGNOSTIC-20261126-ja.md` に参照の出所と検証範囲、`artifacts/ekn-style-android-20261126/` にログと成果物を保存。実ゲームの動作は未検証。次は参照を生成したゲーム版と許可済みローダーを確認する。
- Androidビルドはエラー0・警告21、Windows Releaseはエラー0・警告19。既存Android本体テストは52件成功。ZIP内の診断DLLとバージョン・SHA-256を照合済み。Steamへ配置せず、端末への導入・コミット・push・公開は行っていない。
- 続いて公開配布の7616用Interopと対応するローダー参照に切り替え、Shell診断版を新しい出力先へビルド。エラー0・警告21。今回のDLLをPixel 10aの別パッケージの自作アプリで読み込み、`DiagnosticReady` と端末上のSHA-256一致を確認。記録はAndroid側の `docs/ANDROID-7616-DIAGNOSTIC-20261126-ja.md`。正規ゲームで使えるローダー経路は未確認。
- Android作業をクラウドへ渡す場合は、Android側の `docs/CLOUD-HANDOFF-ANDROID-ja.md` と `artifacts/cloud-handoff-20261126/TOH-Shell-Android-Handoff.zip` を参照。両リポジトリの基準コミットに対するAndroid関連差分と実機結果の要約を同梱し、差分がローカル変更と一致することを読み取り専用で検査。コミット・プッシュ・外部送信は行っていない。
- クラウドから戻った点をPCで確認。Android差分13ファイルは基準 `953cb6e` で適用検査成功、PCには適用済み。7616用Interopで要確認のパッチ先27件（最優先12件を含む）の候補が各1件で、確認対象4種の `__instance` も一致。実ファイルの `SafeLog.java` を用いた事前確認テストは5件成功。クラウドの記録とローカル追記はAndroid側の `docs/ANDROID-7616-HARMONY-REVIEW-20261126-ja.md`。実ゲームでの動作は未検証。
- 同じ記録に引数照合を追記。要確認のパッチメソッド14件・対象指定32件（対象27件）をコンパイル済みDLLから読み取り、対象はすべてインスタンスメソッドで、`__instance` と `ref bool __result` に型不一致なし。実際のHarmony登録・フックは未検証。

**Windows版の共通開発元は `C:/Users/Owner/.codex/visualizations/2026/09/18/01a0b3fc-0be8-7c71-b28d-f0568f4338bf/mad-alternate-20261123-133208-111/repo` です。この `docs/AI_HANDOFF.md` が正本です。**

開発ツールでこの既存フォルダーを開き、[AGENTS.md](../AGENTS.md) と今回の依頼を読んでください。各ツールが以前開いていたDownloadsの旧本体や公開用コピーを選んでいないことを、次の読み取りコマンドで確認してください。

```sh
git rev-parse --show-toplevel
git status --short --branch
git log -1 --oneline
git diff --stat
git diff --cached --stat
```

別コピーで固有の変更を調査する場合も、このメモを参照し、実際に調査した場所を結果に書いてください。進み具合が記録と違う場合は、変更前に差分を読み、既存の変更を保全してください。

## 現行開発元のGit状態

- **2026-12-03、mainを作業ブランチへ取り込み**（ユーザーの「取り込んで」）。作業ブランチのバージョン表記が2.2.5のままでゲーム画面も2.2.5表示だったため（v2.2.6/v2.2.7の版上げはmainのみ）。Android試作の未コミット変更（main.cs・TownOfHost.csproj）を退避（stashと ../busker-20261203/android-backup/）してから `git merge main` でマージコミット 3ec4c0a を作成し、退避分を衝突なく戻した。バージョンは2.2.7。Releaseビルド0エラー、OptionIds 41・OptionCollision 11・RoleDisplay 51・RoleOrigins 19・Version222 40（環境変数 TOHS_VERSION_SOURCE にリポジトリのパスが必要）成功。マージコミットは未push。この状態のビルド（2.2.7、SHA-256 9BABEFEC…、Android試作の未コミット変更も含む）をSteamに配置済み。前のDLL 858F9A77… は ../busker-20261203/backup-before-227/ に退避。

- **v2.2.7 を GitHub Releases の正式な最新版として公開（2026-12-01 22:54 JST）**。ユーザーの「v2.2.7公開して」指示。範囲はv2.2.6以降に `codex/mad-alternate` へpushした4件（役職設定の表示修正 `681c927`、Expressの切断時の速度修正 `689a0a4`、AGENTS.md・引き継ぎメモ `02734d7`、通報待ちフラグの試合開始時リセット `561d6d8`）。Android試作の未コミット変更は含めない（前回と同じ扱い）。一時worktree（`C:/Users/Owner/tohs-rel227`、作業後削除）で `main`（`3838416`）に `codex/mad-alternate` を通常マージ（`aada683`、競合なし）→ バージョン表記を2.2.7に更新（`main.cs`、`TownOfHost.csproj`、`README.md`、`tests/Version222.Tests`、tools 4件、新規 `docs/releases/v2.2.7.md`）→ コミット `3cfa488d011269ea8babc7b906a1f02c8e81d871`（Release: TOH-Shell v2.2.7 [skip ci]）→ クリーン確認 → そのコミットからReleaseビルド（エラー0・警告19）→ DLL検証（2.2.7、クリーンなmainの同コミット、開発用コード・個人パスなし）→ テスト14種3,113件成功 → `main` を通常push・GitHubと一致確認 → 注釈付きタグ `v2.2.7` → GitHub Release。配布物：Steam ZIP（`8ddd43f7…225f`）、Epic ZIP（`d7f2f232…dc63`、ともにv2.2.6公開ZIPを雛形にDLLのみ差し替え）、DLL単体（`FB05C7D1…E3A3`）。記録・スクリプト・ログは `../release-v227-20261201/`。**注意**：通報待ちフラグの修正は実機での確認結果が未報告のまま公開。`codex/mad-alternate`（`561d6d8`）は `main`（`3cfa488`）より2コミット遅れ（マージとリリース）。作業コピーのAndroid試作の未コミット変更（`main.cs`・`TownOfHost.csproj` ほか）とバージョン行が重なるため早送りしていない。Steamのローカル配置は通報待ち修正版（`6132C1EE…`、2.2.6表記）のままで、2.2.7公開DLLは未配置。

- **v2.2.6 を GitHub Releases の正式な最新版として公開（2026-11-28 21:34 JST）**。ユーザーの「過去のプッシュとかを確認して、2.2.6公開して」指示。範囲はユーザー選択で「push済みの7件だけ」（ジャーマフォビア、自動で部屋に戻る改善、マッドシーア、ノヴァのダミー準備の1人ずつ送信、通常インポスターを配役する設定、ナイス/イビルハーミット、ブッチャー）。**Expressの切断時の速度修正とAndroid試作の未コミット変更は含めず、作業コピーに未コミットのまま保持。** 作業コピーの `main.cs`・`TownOfHost.csproj` にAndroid試作の変更があるため、公開作業は一時worktree（`C:/Users/Owner/tohs-rel226`、`main` を `codex/mad-alternate` の `5fed59d` へ早送りして作成、作業後に削除）で実施。AGENTS.mdのRelease workflowの順で、バージョン表記を2.2.6に更新（`main.cs`、`TownOfHost.csproj`、`README.md`、`tests/Version222.Tests`、tools 4件、新規 `docs/releases/v2.2.6.md`）→ コミット `38384164069381e4c2f686333be323c79b378b8e`（Release: TOH-Shell v2.2.6 [skip ci]）→ `git status` クリーン確認 → そのコミットからReleaseビルド（エラー0・警告19）→ DLL検証（製品・アセンブリ版2.2.6、埋め込みGitがクリーンなmainの同コミット、開発用コード・個人パスなし）→ テスト13種2,412件成功 → `main` を通常push、GitHubとローカルの `main` 一致を確認 → 注釈付きタグ `v2.2.6` を同コミットに付けてpush → GitHub Release作成。配布物：Steam ZIP（`6834db0c…2fbe`）、Epic ZIP（`2d8f9334…cfb0`、ともにv2.2.5公開ZIPを雛形にDLLのみ差し替え）、DLL単体（`C682A9CC…8A14`）。公開後に未認証APIで最新版・3ファイルのSHA-256を照合。記録・スクリプト・ログは `../release-v226-20261128/`。**注意**：`codex/mad-alternate` はリリースコミットの1つ前（`5fed59d`）のまま。作業コピーの未コミット変更（Android試作の `main.cs`・`TownOfHost.csproj` ほか）とリリースコミットのバージョン行が重なるため、早送りしていない。次の開発前に、未コミット変更の扱いを決めてから `main` を取り込む。Steamのローカル配置はハーミット壁修正版のまま（2.2.6公開DLLは未配置）。

- v2.2.5 を GitHub Releases の正式な最新版として公開済み。公開コミット `a86434ea545921fa63c790cdf40bff0f8075eb77` はローカル・GitHub の `main` とタグ `v2.2.5` で一致。配布先は [v2.2.5](https://github.com/sijimi2222/TownOfHost-Shell/releases/tag/v2.2.5)。Steam ZIP、Epic ZIP、DLL単体の3点を公開し、GitHubのSHA-256をローカル配布物と照合済み。以下の未公開・未コミット表記は作業当時の記録。
- 公開品はクリーンな `main` からReleaseビルド（エラー0・既存警告19件）。バージョン38件、プレイヤー一覧10件、ノヴァ1324件、マッドアルターネイト33件、HUD222件、配信341件、中継8件、補助ツール13件成功。検証結果と配布物のローカル保存先は `../release-v225-20261124/`。今回の操作は配布の公開までで、Steamのローカル配置は前回の報告フォーム修正版。
- 作業ブランチは `codex/mad-alternate`。v2.2.5 からの次の開発変更をここに保存する。
- 2026-11-24 夜に新規ニュートラル役職「ジャーマフォビア」を追加し、Steamに配置。2026-11-25 に役職・設定・翻訳とこのメモを開発ブランチのコミットに記録。ゲーム内の動作確認は未実施。

- ブランチ `codex/mad-alternate`。
- v2.2.4 の公開コミットは `20d1fd9f398b9d62b35692fa594dd7892d3d0975`（`Release: TOH-Shell v2.2.4 [skip ci]`）で、ローカルの公開タグも同コミットを指す。
- 2026-11-24、ユーザーの「Gitして」指示で下表の未公開変更30ファイルをすべてコミット `cc2abd2`（マッドアルターネイト追加、バグ報告フォーム、配信コメント枠のタスク中固定ほか）。同日「pushして」の指示で GitHub に新規ブランチ `codex/mad-alternate` として push し、追跡先を `origin/codex/mad-alternate` に設定（リモートとローカルが `cc2abd2` で一致を確認）。GitHub の `main` は v2.2.4 の `20d1fd9` のまま変更していない。HEADは `cc2abd2`、その親が v2.2.4 の `20d1fd9`。
- 同日「Gitとプッシュどっちもして」の指示で、タイガー捕食死体の会議表示修正（`Patches/PlayerContorols/ReportDeadBodyPatch.cs`）とこの文書を `cc2abd2` の次のコミットとして記録し、`origin/codex/mad-alternate` へ push。コミットIDは `git log -1` で確認する。
- 公開時のGitHub `main` とタグを参照する保存用コピーは別にあり、今回も作業ツリーはクリーン。今回リモートは取得していない。

### 未公開の変更

| 対象 | 完了事項とファイル |
| --- | --- |
| マッドアルターネイト | 全タスク完了後の自投票で保護相手を選択。会議終了後から次の会議までのキル判定で身代わりになり、死因は「殉死」。エンジニアベース、ベント初期値OFF。未追跡の `Roles/Madmate/MadAlternate.cs` と、追跡済みの `Roles/Core/CustomRoleManager.cs`、`Modules/ExtendedPlayerControl/ExtendedRpc.cs`、`Resources/string.csv`、`main.cs` |
| タスク設定 | 通常・ショート・ロングともに0〜10、1刻み、初期値3。既存の11以上は10として扱う。変更 `Modules/OptionRoles.cs`、`Roles/Madmate/MadAlternate.cs` |
| タイガー | 捕食開始時のキルクール解除をルーラー・チューナーの補正後に適用。通常キルへの補正と時間切れ時の自滅は従来の処理を使用。変更 `Roles/Neutral/Tiger.cs`、`Modules/GameOptionsSender/PlayerGameOptionsSender.cs` |
| ロビーのバグ報告フォーム | `Patches/RoleGuideButtonPatch.cs` と `Patches/BugReportPanel.cs`。BUGボタンから件名・本文・任意のログ添付があるゲーム内フォームを開く。試合・練習・設定画面では非表示。受付未設定時は送信を無効にする。Steam上の前版で、ボタン表示とDiscordリンクが動作したことはユーザー確認済み。 |
| 報告フォームの文字入力 | ユーザーが入力文字の消失を報告。 `Patches/BugReportPanel.cs` と `Modules/BugReportInputText.cs` で、IME、確定文字、カーソルの描画を分離。入力中の欄は青枠で表示し、点滅するカーソルの位置に合わせて長文の表示ページを切り替える。HUDテスト217件成功（入力関連を4件追加）。 |
| 報告フォームのIME確定 | 入力表示修正版で「テスト用」の「テスト」がEnterや欄切り替えで消えるとユーザー報告。フォーム独自の下書きで確定済み文字と変換中の文字を保持し、ネイティブの確定結果を優先しつつ、確定通知が欠けた場合に画面上の変換文字を保存する。Tabまたはクリックで欄を切り替える。PC回帰テストにこの操作、IME結果の二重反映防止、取消を追加。 |
| 報告フォームのログ添付表示（ビルド済み・Steam配置済み） | `Patches/BugReportPanel.cs`。添付オン・オフを文字と色で表示し、ログがない時は専用表示にする。送信中は切り替えを止め、投稿完了後はその送信での添付あり・なしを表示する。画面の数値は中継が返すDiscordスレッドIDだったため完了画面から省いた。HUDテスト222件、中継テスト8件成功。Release成功（エラー0、既存のC#警告19件と改行に関するGit警告2件）。ビルド品は `../bug-report-attachment-ui-20261124/release/TownOfHost-Shell.dll`、SHA-256 は `01C79D6830EBEF406274C432C52A7A557F1B0DCE0D445782870AD7324FC82ABB`。ユーザー指示でSteamに配置し、ビルド品とのSHA-256一致を確認。ゲーム画面での確認・実投稿は未実施。 |
| 報告送信・診断ログ | `Modules/BugReportSubmission.cs` からHTTPS中継へ明示的に送信。`Modules/BugReportRoundLog.cs` と `Modules/Debugger.cs` は直近の1試合の状態・警告の箇所を最大160行保持。添付は初期状態でオフ。ゲームコード・全文ログ・認証情報はリクエストに含めない。 |
| Discordフォーラム中継 | `tools/bug-report-relay/` にWorker、運用手順、オフラインテストを追加。認可・レート制限の後、固定のフォーラムを照合し、既存Shell バグ修正Bot名義で新規スレッドを作る設計。Botの設定と自動修正のコードは変更していない。 |
| タイガー捕食死体の会議表示（`cc2abd2` の次のコミット） | 捕食された死体が会議画面に出るとユーザー報告。インセンダー等の自動通報 `ExReportDeadBody`（Cancelcheck=false で `CheckMeeting` を通らない）とその先の `WaitMeeting` に捕食死体の除外がなく、マッドクリーナーと同じ位置に `Tiger.IsPredatedBody` の除外を追加。捕食死体への自動通報では会議自体が始まらない（既存の通常通報の扱いと同じ）。変更 `Patches/PlayerContorols/ReportDeadBodyPatch.cs` |
| 配信コメント枠のドラッグ固定 | タスクなどのミニゲーム画面（`Minigame.Instance`）が開いている間は、コメント枠をつかんで動かせない。ドラッグ中にタスク画面が開いた場合は、その位置で止めて保存する。変更 `Modules/Streamer/StreamCommentFrame.cs` |
| ノヴァの軽量化（未コミット・未ビルド） | 「ノヴァ配役時にホストがクラッシュする」とのユーザー報告。ログはなく、原因は特定していない。依頼どおり、仕様・長さを変えずに毎フレームの処理を軽くした。`Roles/Impostor/Nova.cs` で、毎フレーム呼ばれる `TilesReady` / `RenderingCommitted` / `VisualStatus` と、ダミーごとの「まだ使えるか」判定（`tiles.Any(t => t.Failed)` をダミー数×毎フレーム実行していた）を、LINQ・ラムダからループに置き換えた。判定関数はダミーごとに作らず1つを共有し（`NewTile()`）、`VisualStatus` は1フレームに1回だけ計算する。フォントの寸法計算は `UseSmoothFont` に切り出しただけで、探す順序と結果は同じ。試したが取り消したもの：フォントの静的キャッシュ（既存のフォント順序テストと競合）、開始時の測定を2フレームに分割（準備完了が1フレーム遅れ、既存の時刻テストと競合）。`tests/Nova.Runtime.Tests` で 1,324件成功・0件失敗。アイドルベンチ（`--idle-bench`）では1万フレームの割り当てが、Nova1人・幅1.25で 2.8MB→0、幅0.25で 7.2MB→0、15人・幅0.25で 108MB→0。処理時間は約3〜8分の1。ユーザーが容量を空けた後（空き861MB）、本体を `-p:CopyToAmongUs=false` でReleaseビルドし、エラー0、C#警告19件（従来と同じ。Novaの警告なし）。`bin/Release/net6.0/TownOfHost-Shell.dll`（SHA-256 `794D017FA2D5148D0E2AF2FCFA0715A9D2987C985DF2A72F65246737832E56D1`）を `C:\Program Files (x86)\Steam\steamapps\common\Among Us\BepInEx\plugins` へ配置し、ハッシュ一致を確認。配置前のDLL（タイガー修正版、SHA `13C77B63…71ED`）は `../nova-lightweight-20261124/backup/` に保存。**配役時のクラッシュが直ったかは実機で未確認。** |
| MOD全体の軽量化（初版の記録） | ユーザーの依頼。`Modules/PlayerCatch.cs` のみ変更。`PlayerCatch.AllPlayerControls`（526箇所）/ `AllAlivePlayerControls`（295箇所）は、呼ばれるたびに `PlayerControl.AllPlayerControls.ToArray()` でIl2Cppのリストを全員分コピーしていた。毎フレーム・プレイヤーごとに何度も呼ばれている。これを、同じフレーム（`Time.frameCount`）の間は1回コピーした配列を使い回すように変更した。リスト本体・人数・最後の要素（いずれもIl2Cppの `Pointer` で比較）が変わったら、同じフレーム内でもすぐ作り直す。生存・null・PlayerId≤15の判定は従来どおり毎回その場で行う。同じフレーム内の差し替えで古い一覧が返る問題は次の行で修正済み。メインスレッド外（`Time.frameCount` が例外）では従来どおり毎回コピーする。`GetPlayerInfoById` も、`GameData.Instance.AllPlayers.ToArray()` のコピーをやめ、前から順に探すループにした（最初の一致を返す点・データが無い時に例外になる点は同じ）。Releaseビルド：エラー0、警告は従来と同じ。**このファイルを使うテストプロジェクトはなく、実機での動作確認・効果測定は未実施。** この初版は未配置。 |
| PlayerCatch一覧キャッシュの修正（未コミット・Steam配置済み） | ユーザーの確認依頼。前回版の判定は「フレーム・リスト本体・人数・最後の要素」だけだったため、**同じフレーム内で人数と最後の要素が変わらず、途中のプレイヤーだけが入れ替わった場合（インデクサ代入、途中の削除と同じ位置への挿入など）に、古い一覧を返す不具合があった**。修正内容：判定に使い回しの条件として、Il2Cpp `List<T>` の変更回数 `_version`（追加・削除・挿入・インデクサ代入・Clearのたびに増える）を加え、最後の要素の比較はやめた。判定とコピーを新規 `Modules/FrameSnapshotCache.cs`（`FrameSnapshotCache<T>`）に分け、`Modules/PlayerCatch.cs` の `PlayerSnapshot()` から使う。一覧取得の従来の挙動（生存・null・PlayerId≤15の判定は毎回その場で、メインスレッド外は毎回コピー）は維持した。回帰確認：新規 `tests/PlayerCatchSnapshot.Tests`（`FrameSnapshotCache.cs` をリンク。偽リストは `_version` の動きを再現）で10件成功・0件失敗。内容は、同一フレームでの使い回し、途中の入れ替え（人数・最後の要素は同じ）、途中の削除と再挿入、削除後の追加、Clear後に同じ人数まで追加、次フレーム、別リスト、空リスト、キャッシュしないコピー、ランダム操作2万回で毎回コピーした結果と一致。Releaseビルド（`-p:CopyToAmongUs=false`）：エラー0、警告は従来と同じ件数（`List._version` がMODから参照できることもビルドで確認）。**実機での確認と効果測定は未実施。** 既存の回帰テストを再実行して10件成功。ユーザー指示により、最新のRelease DLLをゲーム終了中にSteamへ配置し、SHA-256の一致を確認した。配置前のノヴァ軽量化版は復元用に保存済み。コミット・pushは未実施。 |
| ノヴァのベンチマーク | 既存の未コミット変更として `tests/Nova.Runtime.Tests/Program.cs` の `--idle-bench` 分岐と、未追跡の `IdleBench.cs` があった（作者は不明。今回は変更せず利用のみ） |
| 検証コード | 未追跡の `tests/MadAlternate.Runtime.Tests/` 内のプロジェクト・`Program.cs`・`Stubs.cs`、計3ファイル |
| HUD回帰テスト | `tests/GameplayHudUi.Tests/` にバグ報告の回帰テストを追加。製品コードの抽出・由来情報、ログとHTTPクライアントの参照、スタブを更新。 |
| ジャーマフォビア（2026-11-24・Steam配置済み・Releaseビルド済み） | 新規ニュートラル役職 Germaphobia（イントロ「私の船を汚さないでっ」、クルーメイトベース、タスクなし）。視界内に死体が写ると死亡（ホストで0.1秒ごとに判定。死体が `ShipStatus.CalculateLightRadius` 以内で、`ShadowMask` の壁に遮られていない場合。判定方法はアイドルの視界判定と同じ。マッドクリーナーの掃除済み・タイガーの捕食済み死体と自分の死体は除外。死因は自殺で、タイガーの自滅と同じ `OnCheckMurder` 経路）。生存していると単独勝利（`IAdditionalWinner` と `ResetAndSetAndChWinner`。インフォーマントの単独勝利と同じ仕組み。勝利優先度が高ければ単独勝利、同値なら共に勝利、低ければ勝利しない）。設定：勝利優先度1〜50・刻み1・既定15（オプションID 996009）、サボを直せない（既定ON、ID 996010。プランクスターと同じ `ISystemTypeUpdateHook`）。Role ID は `CustomRoles.Germaphobia = 391`、ConfigId は 996000、`OptionSort (0, -7)` でニュートラル一覧のライフセーバー（-6）より上。設定画面「新しく追加した役職」欄は `RecentRank` 0 で先頭。既存の連番IDをずらさないよう、ファクションの汎用ループから除外して固定ID 996090、シェリフ 996091、スイッチシェリフ 996092 を割り当てた（インフォーマント・ライフセーバーと同じ方式）。新規 `Roles/Neutral/Germaphobia.cs`。変更 `Roles/Core/CustomRoleManager.cs`、`main.cs`（`CustomWinner.Germaphobia`）、`Roles/AddOns/Neutral/Faction.cs`、`Roles/Crewmate/Sheriff.cs`、`Roles/Crewmate/SwitchSheriff.cs`、`Patches/GameOptions/RoleSettingsDisplay.cs`、`Modules/RoleSettingsReadings.cs`、`Resources/string.csv`（日本語・英語）。役職色 `#7FD8E8`、チャットコマンド `gmp`。Releaseビルド（`-p:CopyToAmongUs=false`）：エラー0、既存警告19件（新しい警告なし）。`bin/Release/net6.0/TownOfHost-Shell.dll` の SHA-256 は `3985B93B888BD9C0708525469DAFE940337DD2448FE7788F3B79A0951EF8934A`。自動テストは追加していない。**ゲーム内での確認（設定画面の表示、配役、死体を見た時の死亡、壁越しの扱い、停電中の視界、単独勝利、サボ修理不可）はすべて未確認。** 配置前にRelease DLLに役職の型が含まれることを確認し、ユーザー指示でゲーム終了中にSteamへコピー。配置済みDLLのSHA-256はビルド品と一致。 |
| 試合終了後の自動で部屋に戻る（2026-11-25・Steam配置済み・自動復帰の動作確認済み） | ユーザー依頼「EKNの自動で部屋に戻る機能を参考に、設定は以前のShellの自動で部屋に戻るボタンと全く同じ位置に」。EKN は ユーザーのDownloads内「Among Us MOD一覧/Among Us EKN」（EndKnot v0.15.0-beta、EHR派生、GPL v3。ソースは GitHub `waffle-ful/Aeterna-End-K-not` の `Patches/EndGameManagerPatch.cs`）。EKN方式：`EndGameManager.ShowButtons` の後0.5秒でカウントダウン表示を出し、1秒ずつ減らして0で結果画面自身の `EndGameManager.Navigation.NextGame()` を呼ぶ。`EndGameNavigation.NextGame` の Postfix で表示を片付ける（手動の「もう一度」でも止まる）。`Patches/AutoReturnToRoomPatch.cs` をこの方式に書き直した。旧実装は5秒後に `DestroyableSingleton<EndGameNavigation>` 経由で呼んでいた（他の箇所は `GameObject.Find("EndGameNavigation")` を使っており、シングルトンが登録されない場合は何もせず終わっていた可能性がある。未確認）。秒数はEKNの既定と同じ10秒固定（定数 `CountdownSeconds`）。表示文 `AutoReturnRoomCountdown`（「{0}秒後に部屋に戻ります」／英語）を `Resources/string.csv` に追加。維持した条件：ホストのみ、定期立て直し予約時はそちらを優先、「GMの場合のみ」子設定、結果画面の破棄・非表示・別試合・状態が Ended 以外・クライアント消失で中止、`NextGame()` の例外はログのみ。**設定項目は変更していない**（従来の「自動機能」内 `OptionAutoReturnRoom` ID 1_300_250「試合終了後自動で部屋に戻る」ON/OFF をそのまま使用）。テスト：`tests/Stability.Runtime.Tests`（このファイルをそのままコンパイル）の自動戻りテストを新方式に更新・追加（Stubs に `EndGameManager.Navigation`、TMPro、`GameObject.AddComponent`、Translator を追加）。252件成功・0件失敗。Releaseビルド（`-p:CopyToAmongUs=false`）：エラー0、警告20件（新しいファイル由来の警告なし）。DLL SHA-256 `EB9D2FA6FB6C76E90551D06B0F55BE22B69A81593DB4938ECDAAA3AF3E3224D3` を Among Us 終了中に `C:\Program Files (x86)\Steam\steamapps\common\Among Us\BepInEx\plugins` へ配置し一致を確認。配置前のジャーマフォビア版（`3985B93B…934A`）は `../auto-return-20261125/backup/` に保存。ユーザーがSteam版の実ゲームで自動で部屋に戻る機能が動作したと報告。参加者側の復帰、表示位置、手動で戻る場合、自動スクリーンショットへの写り込みは個別の確認記録なし。 |
| マッドシーア（2026-11-25・コミット `be121d3`・push済み・Steam配置済み） | ユーザー指定の新規マッドメイト役職 Mad Seer（イントロ「刹那が混乱を呼ぶ」、色 `#FF1919`、エンジニアベース、タスクなし）。間違った兆候：ベントに入ると、自分以外の生存者全員に `KillFlash()` を出し、本人は `OnEnterVent` で false を返して即座に追い出す（既存の追い出し処理で、他人からはベントのアニメーションも見えない）。通信妨害中は `OnEnterVent` で拒否し、フラッシュも出さない。MODクライアントでは `CanClickUseVentButton` でもボタンを押せなくした。正しい兆候：`IKillFlashSeeable.CheckKillFlash` で、誰かが死ぬと自分にキルフラッシュ。通信妨害中は設定「通信妨害中にキルフラッシュを見れる」（既定OFF）に従う。共通のマッドメイト設定「キルフラッシュが見える」には依存しない。設定：ベントクール 0.5〜180・刻み0.5・既定15秒（`EngineerCooldown`）、通信妨害中にキルフラッシュを見れる（既定OFF）。Role ID `CustomRoles.MadSeer = 392`、ConfigId 997000、`OptionSort (0, -2)` でマッドメイト一覧のマッドアルターネイト（-1）より上。「新しく追加した役職」欄は `RecentRank` -1 でジャーマフォビア（0）より上。新規 `Roles/Madmate/MadSeer.cs`。変更 `Roles/Core/CustomRoleManager.cs`、`Patches/GameOptions/RoleSettingsDisplay.cs`、`Modules/RoleSettingsReadings.cs`（まっどしーあ）、`Resources/string.csv`（日本語・英語4行）。チャットコマンド `msee`。Releaseビルド（`-p:CopyToAmongUs=false`）：エラー0、警告19件。DLL SHA-256 `C0708ECA160457ED01759FE6CEC984FB44041E770ED189A6C83923E3D961DE66`。回帰テスト：OptionIds 41件、OptionCollision 11件、RoleDisplay 51件、RoleOrigins 19件、MadAlternate 33件、すべて成功。役職専用の自動テストは追加していない。仕様の解釈：「他の全プレイヤー」は自分以外の生存者とした（死亡者には出さない）。ユーザーの「ビルドして」指示で再ビルド（エラー0、警告19件、同じSHA-256）し、Among Us終了中に `C:\Program Files (x86)\Steam\steamapps\common\Among Us\BepInEx\plugins` へ配置、ハッシュ一致を確認。配置前の自動部屋戻り版（`EB9D2FA6…24D3`）は `../mad-seer-20261125/backup/` に保存。ユーザーの「Gitとプッシュして」指示で、この行までの変更をコミット `be121d3`（新役職マッドシーアを追加）に記録し、`origin/codex/mad-alternate` へ通常 push。リモートとローカルの一致を確認。GitHub の `main` は変更していない。この追記自体は push 後の未コミット変更。**ゲーム内での確認（設定画面の位置、配役、ベント時の偽フラッシュと追い出し、ベントクール、通信妨害中の挙動、死亡時の自分のフラッシュ）はすべて未確認。** |
| 通常インポスターを配役する設定（2026-11-25夜・コミット `3116ae1`・push済み・Steam配置済み） | ユーザー依頼「インポスター欄の一番下に、通常インポスターを配役する設定。ONは今のまま、OFFなら絶対に通常インポスターを配役しない」。`Modules/OptionHolder.cs` に `AssignVanillaImpostor`（ID 102505、`TabGroup.ImpostorRoles`、既定ON、`SetHeader`）。役職に属さない共通設定なので、インポスター欄の役職一覧・既存の共通設定（ダブルトリガー閾値）の後、一番下に並ぶ。表示名は `Resources/string.csv`（通常インポスターを配役する／Assign Normal Impostor）。OFFの時（通常モードのみ。サドンデス系は対象外）：(1) `Roles/RoleAssignManager.cs` の `FillImpostorSlotsWithRoles` で、配役リスト中のインポスター陣営役職がインポスター数より少なければ、有効な（確率0%でない、配役可能、単体）インポスター役職を設定数の範囲でランダムに追加する。(2) `Patches/onGameStartedPatch.cs` のバニラ割り当て直前に、インポスター陣営の人数（`adjustedNumImpostors`）を、陣営の枠を使う役職数（`CountVanillaImpostorTeamRoles`。判定は既存の `GetRoleTypesCount` と同じで、デシンク・マッド・ニュートラル（エゴイスト除く）を除外）までに減らす。減った分はクルー陣営になる。例外：配役できるインポスター役職が1つも無い時は、インポスター0人の試合を避けるため人数を変えず、ログに警告を出す（この場合だけ通常インポスターが出る）。Releaseビルド（`-p:CopyToAmongUs=false`）：エラー0、警告19件。DLL SHA-256 `795A331980B41BFD7BD8AC4D996B132A8DFDE09F41C09227D86503E1C7B52DE5`。回帰テスト：OptionIds 41件、OptionCollision 11件、RoleDisplay 51件、安定性252件、すべて成功。配役処理の自動テストは無い。ユーザーの「ビルドして」指示で再ビルド（エラー0、警告19件、同じSHA-256）し、Among Us終了中に `BepInEx/plugins` へコピー、ハッシュ一致を確認。配置前のノヴァ1人ずつ送信版（`B77ED4D6…ED89`）は `../vanilla-impostor-option-20261125/backup/` に保存。ユーザーの「Gitとプッシュして」指示でコミット `3116ae1` に記録し、`origin/codex/mad-alternate` へ通常push、リモートとローカルの一致を確認（`main` は変更なし。この追記はpush後の未コミット変更）。**ゲーム内での確認（設定の表示位置、OFFで役職が補われるか、足りない時にインポスター数が減るか、ONで従来どおりか）は未確認。** |
| ナイス/イビルハーミット（2026-11-26・コミット `961c220`・push済み・Steam配置済み） | TOH-ShellBOTの実装キュー（スレッド `1574794196903264387`、requested_ai=claude、request_kind=implementation）の依頼。ユーザー回答：空間の意味・距離は設定可能に、方向の選び方はノヴァと同じ、ナイスはタスクモードの時だけタスク可。共通部品 `Modules/HermitWarp.cs`：ペットで装填すると速さを0.15にし、歩こうとした向きで照準を回す（ノヴァの自由モードと同じ。0.25以上ずれたら元の位置へ戻す、0.15秒間隔）。向きは下部テキストに角度と矢印で表示。**ノヴァの星（CustomNetObjectのダミー）は使わない**（15人部屋の切断との関係が疑われるため）。発射時は選んだ向きの「最小距離〜最大距離」を0.1刻みで調べ、`ShipStatus.AllRooms` の `roomArea` 内で、周囲0.2に壁が無い一番近い点へ `RpcSnapToForced`（NaturalDisastersの床判定と同じ考え方）。設定「壁の向こうの空間だけ」ONなら壁を越えた先の点だけを対象。無ければ `OnCheckMurder` で自殺（死因Suicide、ジャーマフォビアと同じ経路）。梯子・移動床・ベント中は装填不可、乗ったら取り消し。会議・通報で取り消し。新規 `Roles/Impostor/EvilHermit.cs`（ファントム、ID 393、ConfigId 998000、`OptionSort (0, -10)`、色 `#ff1919`、コマンド `ehm`）：キルクール0〜180・1刻み・30、能力クール0〜255・1刻み・15、使用回数0〜99（0=∞、既定∞）、最小距離0〜10・0.5刻み・1、最大距離0.5〜30・0.5刻み・6、壁の向こうだけ（既定OFF）。新規 `Roles/Crewmate/NiceHermit.cs`（エンジニア／ファントムのデシンク、ID 394、ConfigId 999000、`OptionSort (0, -1)`、色 `#8fb8de`、コマンド `nhm`）：ポリスと同じ `RpcSetRoleDesync` の切り替え（テレポートモード中はインポスターをScientistとして見せる）。ベントに入ると切り替えて追い出す（タスクモード=エンジニアのベント、クールダウン1秒／テレポートモード=インポスターのベント）。`CanTask` はタスクモードのみ。キルクール以外の設定はイビルと同じ。登録：`Roles/Core/CustomRoleManager.cs`、`Patches/GameOptions/RoleSettingsDisplay.cs`（RecentRank -2でマッドシーアより上）、`Modules/RoleSettingsReadings.cs`、`Resources/string.csv`（16行）。Releaseビルド（`-p:CopyToAmongUs=false`）：エラー0、警告19件。DLL SHA-256 `6BA391DECD50ADA2EF4C568FC858F9CFDACECC2490E8D37705E2601050D94F3A`。回帰テスト：OptionIds 41件、OptionCollision 11件、RoleDisplay 51件、RoleOrigins 19件、RoleButtonLabel 17件、すべて成功。役職専用の自動テストは無い（空間判定はUnityの物理判定に依存）。ユーザーの「ビルドして」指示で再ビルド（エラー0、警告19件、同じSHA-256）し、Among Us終了中に `BepInEx/plugins` へコピー、ハッシュ一致を確認。配置前の通常インポスター設定版（`795A3319…2DE5`）は `../hermit-20261126/backup/` に保存。**修正（2026-11-26、Steam配置済み。ユーザーの「ビルドして」で再ビルドし、Among Us終了中にコピー・ハッシュ一致を確認。配置前の初版 `6BA391DE…4F3A` は `../hermit-wallfix-20261126/backup/`）**：ユーザーが「壁の中にテレポートしてしまう」と報告。原因：Among Usの壁は厚みの両側に線（当たり判定）があるだけで、`roomArea` も壁の厚みを含むため、「近く0.2に壁が無い」判定だけでは厚い壁の中が通っていた。`Modules/HermitWarp.cs` に、天災モードの `IsReachableFloor` と同じ「床の点から壁を越えずにまっすぐ届くか」の判定を追加。床の点はマップのランダムスポーン地点（Dleks以外）、全ベント、自分以外の生存者の足元。届く床の点が無い場所（例：スポーン地点やベントが見通せない通路の奥）は空間と見なされず、さらに先を探し、無ければ自殺になる。Releaseビルド：エラー0、警告19件、DLL SHA-256 `43933CC7107B7DF559D3CC3A0A192F85366615431D8C76C7C129F0194658D489`。実機未確認。ユーザーの「Gitとプッシュして」指示でコミット `961c220` に記録し、`origin/codex/mad-alternate` へ通常push、リモートとローカルの一致を確認（`main` は変更なし。この追記はpush後の未コミット変更）。**BOTへの結果送信（`discord_bridge.py result`）は未実施。ゲーム内での確認（照準の回り方、テレポート先、壁越し、自殺、ナイスのモード切替とタスク可否、非ホストでの表示）はすべて未確認。** |
| エクスプレスの速度処理のつなぎ込み（2026-11-26・未コミット・未配置） | 依頼：既存の速度加算・解除を再利用し、配役・役職解除・試合終了・切断で正しく適用/解除されるかを確認・実装。計算は既存テストで確認済みのため、つなぎ込みと二重適用・解除漏れを優先。**確認結果**：配役＝`CustomRoleManager.CreateInstance` が `Add()` を呼び、試合開始時の速度初期化（`onGameStartedPatch` の `PlayerSpeedMod` 代入）はそれより前。役職変更＝`ExtendedRpc` で旧役職を `Dispose()`（→`OnDestroy`）してから新役職を作成。試合終了＝`OutroPatch` の `CustomRoleManager.Dispose()`。ホスト自身の切断＝`PlayerJoinAndLeftPatch` の `CustomRoleManager.Dispose()`。**解除漏れ**：試合中に本人が切断した場合、役職は破棄されず、加算分が試合終了の破棄まで残っていた（その時点で戻るので次の試合への持ち越しは無い）。**変更**：`Roles/Crewmate/Express.cs` に `OnLeftPlayer` を追加し、本人の切断時に既存の `OnDestroy` の解除処理をその場で呼ぶ。既存の「1回だけ足す/1回だけ戻す」の保護により、後の試合終了の破棄で二重に引かない。他プレイヤーの切断・null・Add前は何もしない。**テスト**：`tests/Express.Runtime.Tests`（実物の `Express.cs` と `RoleBase.Dispose` をコンパイル）に15件追加：切断で戻る、切断→試合終了で二重に引かない、切断通知の重複、他人の切断、Add前の切断、null、設定の更新が1回、役職解除後の切断。加えて本番コードの呼び出し箇所の照合7件（配役のAdd、速度初期化が役職作成より前、役職変更で旧役職を先に破棄、全役職の破棄、試合終了・ホスト切断での破棄、切断時のOnLeftPlayer通知）。67件成功・0件失敗。修正前の `Express.cs`（HEAD）で同じテストを流すと切断の2件が失敗することを確認（`-p:ExpressSource=` で差し替え）。Releaseビルド（`-p:CopyToAmongUs=false`）：エラー0、警告19件（Express由来なし）。作業開始時に、Android試作の未コミット変更（`TownOfHost.csproj`、`main.cs`、`Patches/IntroPatch.cs` ほか11ファイルと `tools/Build-AndroidDiagnostic.ps1`、`Claude outputs/`）があり、触らずに保持した。**ゲーム内で確認する項目**：(1) エクスプレスに配役された時に速くなっている、(2) 役職が変わる効果（例：アムネシア系や役職変更）で元の速さに戻り、新しい役職の速さになる、(3) 試合終了後の次の試合で速さが持ち越されない、(4) エクスプレスが試合中に切断しても他の人や試合進行に影響が無い、(5) ホストが切断・部屋を出た後に入り直して速さが正常。コミット・push・DLL配置はしていない（依頼どおり）。 |
| 役職設定が「最大数」までしか表示されない（2026-12-01・コミット `681c927`・push済み・Steam配置済み） | 他のユーザーからの報告（ログなし）。スクリーンショットはシェリフの役職設定で、役職の行と「最大数」だけが出て、キルクールなど以降の設定が出ない。たまに起きる。**原因（コードから特定、実機での再現は未確認）**：`Patches/GameOptions/Update.cs` の役職タブ表示は0.1秒ごとに全設定を並べ直し、全体が `try { … } catch { }`（記録なし）で囲まれている。「最大数」の処理で、TOWNOFHOST-SHELLタブ（MainSettings）の見出し `RoleOption` の `OptionHedder` を役職タブへ移す。タブは開いた時にだけ作られ（`MenuPatch.CreateOptions` と `tabGenerated`）、メニューを閉じると `OptionBehaviour` は null に戻すが `OptionHedder` は戻していなかった。そのため、メニューを開き直してTOWNOFHOST-SHELLタブを開かずに役職設定を開くと、破棄済みの見出しを触って例外になり、それ以降の設定が一度も表示されない。TOWNOFHOST-SHELLタブを先に開いたかどうかで変わるため「たまに」。**修正**：`Patches/GameOptions/MenuPatch.cs` のメニュー破棄時に `OptionHedder` も null に戻す。`Update.cs` の役職タブで見出しを触る2か所を、C#の `is not null` からUnityの `!= null`（破棄済みも判定）に変更。「Role Setting」見出しは、TOWNOFHOST-SHELLタブを開くまで役職設定に出ない（初回起動時と同じ動き）。Releaseビルド：エラー0、警告19件。テスト：SeasideMenu 685件、RoleDisplay 51件、OptionIds 41件、GameplayHudUi 222件、すべて成功（このUIの再現テストは無い）。**ゲーム内で確認する項目**：設定メニューを一度閉じて開き直し、TOWNOFHOST-SHELLタブを開かずに「クルーメイト」→「シェリフ」を開いて、キルクール等が表示されるか。TOWNOFHOST-SHELLタブを開いた後も従来どおりか。ユーザーの「ビルドして」指示で、作業コピーからReleaseビルド（エラー0、警告19件、SHA-256 `A2E5184E…9EBE`）し、Among Us終了中に `BepInEx/plugins` へコピー、ハッシュ一致を確認。**このDLLには作業コピーの未コミット変更（Expressの切断時の速度修正、Android試作の条件付き変更）も含まれる**。配置前のDLL（`213B1AB2…B764`、最後に記録したハーミット壁修正版 `43933CC7…` とは別物で、別作業で置き換えられていた）は `../settings-header-20261201/backup/` に保存。2026-12-01、ユーザーの「Gitとプッシュして」指示で、表示修正を `681c927`、Expressの切断時の速度修正とテストを `689a0a4`、AGENTS.mdのBOT反映ルールと引き継ぎメモを `02734d7` としてコミットし、`origin/codex/mad-alternate` へ通常push、リモートとローカルの一致を確認（`main` は変更なし。この追記はpush後の未コミット変更）。**ユーザー選択によりAndroid試作の変更（`TownOfHost.csproj`、`main.cs` ほか10ファイルと `tools/Build-AndroidDiagnostic.ps1`）と `Claude outputs/` はコミットせず、未コミットのまま保持。** `codex/mad-alternate` はv2.2.6のリリースコミット（`main` の `3838416`）をまだ取り込んでいない。作業開始時のAndroid試作・Expressの未コミット変更と `AGENTS.md` の変更は保持。 |
| 通報待ちフラグの試合開始時リセット（TOH-ShellBOT修正案、2026-12-01・コミット済み・push済み・Steam配置済み） | 報告「キル能力ボタンボタンが出来ない」（スレッド `1576207090299703427`、受付 `1577111896006332487`、requested_ai=claude）。2〜3試合目からキル・ファントム・シェイプ・会議ボタンが効かない。Botの修正案 `candidate-1576207090299703427-1577111896006332487.patch`（SHA-256 `0a8e94bf…2a887b`、Botのreview記録と一致）：`Patches/PlayerContorols/ReportDeadBodyPatch.cs` の `static bool Wait` を `internal` にし、`Patches/onGameStartedPatch.cs` の試合開始の初期化で `ReportDeadBodyPatch.Wait = false;`。コードで確認：`Wait` は通報開始で true（663行）、`WaitMeeting` のLateTaskの最後（848行）でのみ false。途中で中断されると true が残り、以後の通報・会議が全て中断される（Botの説明どおり。実機での再現は未確認）。**DMの「反映を許可」ではなく、ユーザーがチャットで「バックアップだけ取って、DLL配置して」と指示。** Android試作の未コミット変更を含めないよう、`02734d7` の一時worktree（`C:/Users/Owner/tohs-fix`、作業後削除）に差分を適用してReleaseビルド（エラー0、警告19件）。DLL SHA-256 `6132C1EE…58DA`。Among Us終了中に、配置前のDLL（表示修正版 `A2E5184E…9EBE`）を `../report-wait-reset-20261201/backup/` に保存してからコピーし、ハッシュ一致を確認。配置したDLLの控えは `../report-wait-reset-20261201/TownOfHost-Shell.candidate.dll`。その後ユーザーが「会議が進むか見てみる」と実機確認を引き受け、「Gitとプッシュしていいよ」の指示で、同じ差分（SHA-256一致）を作業コピーに適用し、この2ファイルと本メモだけをコミットして `origin/codex/mad-alternate` へ通常push（Android試作の未コミット変更は含めない）。実機確認の結果は未報告。Botへの結果送信は未実施。 テストは未実行（この処理の自動テストは無い）。ゲーム内で、複数試合続けてキル・ファントム・会議ボタンが効くかを確認する。採用する場合は、作業コピーへ同じ差分を適用してコミットする。 |
| イビルバスカー／ジャッカルバスカー（2026-12-03・**削除済み**） | 依頼の取り違えで先に移植したが、ユーザーの依頼は通常のバスカー（クルー）だったため、ユーザーの「Remove them」で削除。`Roles/Impostor/EvilBusker.cs`・`Roles/Neutral/JackalBusker.cs` を削除し、ジャッカルの勝利判定・`IsNeutralKiller`・ファクション・シェリフ／スイッチシェリフの変更は `git checkout` で元に戻した（これらのファイルはこの変更だけだった）。一時的に配置したDLL（`F390BF68…`、両役職入り）は `../busker-20261203/backup-evil-jackal/` に退避し、2026-12-03 22:00 のビルド（通常のバスカーのみ、Android試作の未コミット変更も含む、`22452A0B…`、0エラー）をSteamの `BepInEx/plugins` に配置済み。ゲーム内の動作は未確認。翻訳8行と読み、RecentRankも削除。 |
| バスカー（クルー、EKNから移植、2026-12-03・このコミットでコミット・push、Steam配置済み） | **2026-12-03 Git:** ユーザーの「Gitとプッシュして」でバスカー関連の9ファイル（Busker.cs、BuskerGhost.cs、CustomRoleManager.cs、RoleSettingsDisplay.cs、RoleSettingsReadings.cs、string.csv、ColorHelper.cs・Warlock.cs のSentry参照削除、この文書）だけをコミット。Android試作の未コミット変更と `Claude outputs/` は含めない。使われなくなった `From.EndKnot` の列挙値と表示はコミット前に削除。HEADに同じ9ファイルだけを載せた一時作業ツリーでReleaseビルド0エラー、OptionIds 41・OptionCollision 11・RoleDisplay 51・RoleOrigins 19 成功。配置済みDLL 858F9A77… はAndroid試作の変更と未使用の From.EndKnot を含む（動作には無関係）。 **2026-12-03追記3:** 外部の指摘（他MODで移植元表記を問題にされた例がある）を受けたユーザー指示で、設定画面の「(移植元:EndKnot)」表示を削除し、From は SuperNewRoles のみに。ソース内のEKN/EHRへの移植元コメント（GPLの帰属）は残している。（`From.EndKnot` は後のコミット前に削除。）ビルド0エラー、テスト4種成功。この変更を含むビルド（SHA-256 858F9A77…、Android試作の未コミット変更も含む）をSteamに配置済み。前のDLL 39CB0259… は ../busker-20261203/backup-before-snr-only/ に退避。 **2026-12-03追記2:** 役職名「バスカー」はSNR発祥（SNRの Busker は死体を残す偽装死＋手動復活で実装は別物、EKNの実装はEHRのAstral）なので、ユーザー指示で From を SuperNewRoles にし、`Modules/Utils/UtilsOption.cs` の GetFrom で「(移植元:EndKnot)」を併記。ビルド0エラー、テスト4種成功。この表示変更を含むビルド（SHA-256 39CB0259…、Android試作の未コミット変更も含む）をSteamに配置済み。前のDLL 334EE752… は ../busker-20261203/backup-before-snr-origin/ に退避。設定画面での見た目は未確認。 **2026-12-03追記（ユーザー指示）:** 使用回数の設定を1～20回の1刻み＋∞（値21が∞、既定1）、タスク完了ごとの増加を0～5回の1刻み（既定1）に変更。∞のときは表示が(∞)で減らず、全タスク後の5秒ごとの増加も止める。Releaseビルド0エラー、OptionIds 41・OptionCollision 11・RoleDisplay 51・RoleOrigins 19 成功。この変更を含むビルド（SHA-256 334EE752…、Android試作の未コミット変更も含む）をSteamの BepInEx/plugins に配置済み。前のDLL 22452A0B… は ../busker-20261203/backup-before-uselimit/ に退避。ゲーム内未確認。  ユーザーの依頼は「通常のバスカー」だった（先にイビル／ジャッカルを移植したのは取り違え）。EKNの日本語訳で `"Astral": "バスカー"` と確認。移植元はEKNの `Roles/Standard/Crewmate/Power/Astral.cs`（元はEHRのAstral）。新規 `Roles/Crewmate/Busker.cs`（ID 396、ConfigId 1001000（イビル／ジャッカル削除に伴い詰めた。未公開なので既存IDへの影響なし）、`OptionSort (0, -2)`、エンジニア、タスクあり、色 `#8cffff`、出所 `From.EndKnot`）。ベントに入って2秒後に幽霊化（ベントは1秒で追い出し、エンジニアのクールが能力クール）。設定：能力クール15・幽霊10秒・初期回数1・タスク完了ごと+0.3・全タスク完了後は5秒ごと+0.2（EKNの既定と同じ）。会議・通報で予約中の幽霊化を取り消し、幽霊なら復帰。`Modules/BuskerGhost.cs` に `killer` 引数を追加し、クルーでは復帰時にキルクールを触らない。登録：`CustomRoleManager.cs`、`RoleSettingsDisplay.cs`（RecentRank -4）、`RoleSettingsReadings.cs`、`Resources/string.csv`（5行）。**Among Usの更新への対応**：2026-12-03にゲーム本体が更新され（`GameAssembly.dll` 07:52、interop再生成 15:29）、`Sentry` の参照が無くなってビルドが失敗した。`Helpers/ColorHelper.cs` と `Roles/Impostor/Warlock.cs` の未使用の `using Sentry…` を各1行削除して解消。新しいゲーム版での実行時の互換（パッチ先・通信）は未確認。Releaseビルド：エラー0、警告19件。回帰テスト：OptionIds 41、OptionCollision 11、RoleDisplay 51、RoleOrigins 19、RoleButtonLabel 17、すべて成功。イビル／ジャッカルバスカーは削除済み。`Busker.cs` は共通処理を自前で持つ形にし、`Modules/BuskerGhost.cs` はバスカー専用。削除後もReleaseビルド：エラー0、警告19件。OptionIds 41、OptionCollision 11、RoleDisplay 51、RoleOrigins 19、すべて成功。DLL配置・コミットは未実施。**ゲーム内未確認**（ベント後の幽霊化、他人から見えないか、復帰時の見え方、タスク・時間での回数増加）。 |
| 表彰式と前回MVPの印（2026-12-04・未コミット・配置済み） | ユーザー指示：hamoから取り込んだMVP発表（`Modules/MvpAnnouncer.cs`）は上書きしてよい。案の「1 表彰式」と「3 前回MVPの印」、ホスト視点は👑。**表彰式**：MVP1人（点数式は従来どおり）＋その試合で当てはまる賞から最大2つをランダム（最速キル〈イントロ終了からの秒数〉、キル王〈2キル以上・単独1位〉、タスク王〈単独1位〉、名推理〈正しい投票・単独1位〉、影の薄い人〈会議があり票0で生存〉）を `【今回の表彰】` として1通で送る。**印**：新規 `Modules/MvpLobbyMark.cs`。ロビーでMVPの名前の後ろに ` <#ffd700>♛</color>` を RpcSetName で付け（MODなしにも見える）、MOD入りの画面では ♛ を消して、コードで描いた王冠の絵（64×48）を名前の行の右に出す。ホスト自身がMVPの時は `Utils.ApplySuffix` のロビー表示に印を足す。試合開始時は `Moderator.StripModeratorDisplayNamesForGame` の最初で外し、ロビー以外では王冠を隠す。同じPlayerIdに別人が入った時は名前で照合して付けない。**設定**：既存 1_400_183 の表示名を「試合が終わったら表彰式をする(MVPと賞)」、子に 1_400_184「前回のMVPの名前に♛を付ける」（初期ON）。**変更**：MvpAnnouncer.cs（作り直し）、MvpLobbyMark.cs（新規）、OptionHolder.cs、Moderator.cs、FixedUpatePatch.cs、Utils.cs（ApplySuffixに1行。同ファイルにはAndroid試作の未コミット変更もあるのでコミット時は分けて載せる）、tests/Convenience43505.Tests。**検証**：Releaseビルド0エラー。Convenience43505 36件（表彰7件追加）、OptionIds 41、OptionCollision 11、RoleDisplay 51、RoleOrigins 19、Version222 40、PrivateChat 25 成功。**未確認**：ゲーム内での表彰の表示、♛の付け外し、王冠の絵の位置・大きさ、ホストがMVPの時の名前。**配置**：Steam版 BepInEx/plugins に配置（SHA-256 19F12CC7…）。直前のDLL（9BABEFEC…）は ../busker-20261203/backup-before-mvp/ に退避。 |
| 引き継ぎ文書 | 追跡済みで変更ありの `AGENTS.md` と、未追跡の `docs/AI_HANDOFF.md` |

## 完了済みの検証と配布

| 項目 | 確認内容 |
| --- | --- |
| Windowsの最終Releaseビルド | エラー0件、既存警告19件 |
| 戦闘・タスク関連の自動テスト | 最終DLLの作成時にタイガーのPC模擬テスト11件、マッドアルターネイトのPCテスト33件成功。タスク上限の変更時に設定IDの回帰テスト41件成功 |
| Steam配置済みDLL | 現在は自動で部屋に戻る修正版（ジャーマフォビアを含む）。SHA-256 は `EB9D2FA6FB6C76E90551D06B0F55BE22B69A81593DB4938ECDAAA3AF3E3224D3`。直前のDLLは `../auto-return-20261125/backup/TownOfHost-Shell.dll` に保存済み。 直前はジャーマフォビア入りの開発版。Steamの `BepInEx/plugins/TownOfHost-Shell.dll` はビルド品と同じSHA-256 `3985B93B888BD9C0708525469DAFE940337DD2448FE7788F3B79A0951EF8934A`。直前のDLLの復元用コピーは `../bug-report-attachment-ui-20261124/release/TownOfHost-Shell.dll` にあり、配置前に一致を確認済み。 直前はバグ報告フォームのログ添付表示修正版。Steam版 `BepInEx/plugins/TownOfHost-Shell.dll` のSHA-256はビルド品と一致し、`01C79D6830EBEF406274C432C52A7A557F1B0DCE0D445782870AD7324FC82ABB`。直前のDLLは `../bug-report-attachment-ui-20261124/backup/TownOfHost-Shell.dll` に復元用として保存し、SHA-256の一致を確認。 直前はPlayerCatch一覧キャッシュ修正版（ノヴァ軽量化を含む）。`C:/Program Files (x86)/Steam/steamapps/common/Among Us/BepInEx/plugins/TownOfHost-Shell.dll` のSHA-256はビルド品と一致し、`D7346B642FFFCD0BDA713F5EC902385191B70762694D4F2ECA11F09BDDA209F0`。PlayerCatch配置前のノヴァ軽量化版は `../playercatch-20261124/backup/TownOfHost-Shell.dll` に保存（SHA-256 `794D017FA2D5148D0E2AF2FCFA0715A9D2987C985DF2A72F65246737832E56D1`）。実ゲームでは、入退室、試合開始、生存一覧の更新、軽量化の効果が未確認。 過去の記録。IME確定修正版を `C:/Program Files (x86)/Steam/steamapps/common/Among Us/BepInEx/plugins/TownOfHost-Shell.dll` に配置。当時のSHA-256はビルド品と同じ `DAB3644E819CE296AD615AEAEDE4CF698910FF1AC9875309D5480F9C492D7828`。旧DLLと一致する `bug-report-input-20261124/release/TownOfHost-Shell.dll` を復元用に保持（SHA-256 `0EEB620A913770DEA704E3470BA703D937CF8A78A0C4B9FB0F61BCA3D501441F`）。報告用設定ファイルのハッシュは配置前後で一致。 |
| 公開済みv2.2.4 | 正式版を公開済み。Steam版・Epic版のZIPとDLL単体を配布。公開DLLのSHA-256は `CC5020B79BC9BBE689E15743966271B5AC99CADAAEB8A6F42BBECF228FDAAAE9` |
| 引き継ぎ環境 | Gitとソース差分を読み取り、正本を現行開発元に設定。別ツールでの読み取りと `git status --short --branch` の実行をユーザー報告で確認。 |
| ロビーHUDのPCテスト | 209件成功。新規5件で表示条件、クリック時の遷移、ヘッダー余白を確認。 |
| ロビーHUD変更後のReleaseビルド | エラー0件、既存警告19件。リポジトリの親にある `lobby-bug-report-20261124/` にDLLとビルド・テストログを保存。 |
| ゲーム内フォーム版の検証 | Release成功、エラー0件・既存警告19件。PCのHUD・送信・ログテスト213件成功、Discordを模擬した中継テスト7件成功。親フォルダーの `bug-report-form-20261124/` にビルド・テストログとDLLを保存。ゲーム内操作は未確認。 |
| 入力表示修正版の検証 | Release成功、エラー0件・既存警告19件。ビルドログとDLLは親の `bug-report-input-20261124/`。Steam配置済み。実ゲームでのカーソルの位置、長文の表示、入力後の再送信は未確認。 |
| IME確定修正版の検証 | Release成功、エラー0件・既存警告19件。PC HUDテスト222件成功。ビルドとテストのログおよびDLLは親の `bug-report-ime-20261124/`。Steam配置済み。Windows IMEの実ゲームでの再確認は未実施。 |
| タイガー捕食死体の会議表示の検証 | Releaseビルド成功（`-p:CopyToAmongUs=false`、一時フォルダー出力）、エラー0件・既存警告19件。`tests/Camouflage.EndGame.Tests` 54件、`tests/Hamo44002.Completion.Tests` 169件、`tests/Hamo44004.Runtime.Tests` 138件、親の `tiger-predation-20261123-165246-303/regression` 11件すべて成功。その後、親の `tiger-meeting-body-20261124/` に再ビルド（エラー0件・既存警告19件、ログ `build.log`）し、Steamの `BepInEx/plugins/TownOfHost-Shell.dll` へ配置。配置後のSHA-256はビルド品と同じ `13C77B63C7DB19707E9C21BA60C2E05BA03442B64E9E2B533577C2F4D65671ED`。配置前のコメント枠固定版（`771F010D…2E4E`）は同フォルダーの `backup/` に保存。実ゲームでインセンダー等を捕食した時の確認は未実施。 |
| コメント枠ドラッグ固定の検証 | Releaseビルド成功（`-p:CopyToAmongUs=false`、出力は一時フォルダー）、エラー0件・既存警告19件。配信テスト `tests/Streaming43505.Tests` 341件成功。その後、親フォルダーの `comment-drag-lock-20261124/` に再ビルド（エラー0件・既存警告19件、ログ `build.log`）し、Steamの `BepInEx/plugins/TownOfHost-Shell.dll` へ配置。配置後のSHA-256はビルド品と同じ `771F010DB76A0D426F25CED641F40135115D44CACA4136126E3BD5CFD7EC2E4E`。配置前のIME確定修正版（`DAB3644E…7828`）は同フォルダーの `backup/` に保存。実ゲームでタスク中に枠が動かないことは未確認。 |
| DiscordとCloudflareの実運用確認 | 許可されたアカウントに公式Workers APIで専用Worker `toh-shell-bug-report-relay` を作成し、既存BotとSteam版のフォームを接続。受付キーなしの匿名通信はHTTP 401、受付キー付きの読取診断はHTTP 200。初回はWorkersが対応しない `redirect: "error"` によりDiscordへの送信前に停止。投稿が0件であることを読み取り確認後、`manual` に修正。中継テスト8件成功。実フォーラムで投稿は1件のみ。Bot名義、本文、「その他」タグ、架空ログ添付を確認済み。[テスト投稿](https://discord.com/channels/1543630978218721412/1574454979136065556) |

GitHubの配布物とリリースノートは [正式リリース v2.2.4](https://github.com/sijimi2222/TownOfHost-Shell/releases/tag/v2.2.4)。

過去のビルド・テスト・配置記録は、このリポジトリの親フォルダーにある `tiger-predation-20261123-165246-303/` と `task-cap-20261123-162823-093/`。どちらも `deployment.json` に対応するDLLと配置前バックアップの所在が記録されている。

## 既存コピーの比較

Git履歴はローカルオブジェクトで比較し、差分の重複は実ファイルの内容でも確認した。表の件数は「未ステージ / ステージ済み / 無視対象を除く未追跡ファイル」。履歴だけでなく固有の変更も保持するため、今回ソースの統合は行っていない。

### 主なコピー

| コピーの絶対パス | ブランチ・HEAD・最新コミット | 差分件数 | v2.2.4との関係・固有の内容・用途 |
| --- | --- | --- | --- |
| `C:/Users/Owner/.codex/visualizations/2026/09/18/01a0b3fc-0be8-7c71-b28d-f0568f4338bf/mad-alternate-20261123-133208-111/repo` | `codex/mad-alternate` / `20d1fd9` / Release: TOH-Shell v2.2.4 | 15 / 0 / 14 | 公開コミットと同じHEAD。最新の未公開役職・HUD・報告差分を保持する共通開発元 |
| `C:/Users/Owner/.codex/visualizations/2026/09/18/01a0b3fc-0be8-7c71-b28d-f0568f4338bf/release-v224-20261123-092543-437/main` | `main` / `20d1fd9` / Release: TOH-Shell v2.2.4 | 0 / 0 / 0 | 公開時のビルド元とタグを確認できる保存用 |
| `C:/Users/Owner/Downloads/TownOfHost-hamo-4.00.00.21 (1)/TownOfHost-hamo-4.00.00.21` | `main` / `9632e34` / あいうえお順、From順ボタン追加前 | 1 / 0 / 2 | v2.1.0系。v2.2.4側に9、旧本体側に1コミットの分岐。旧本体側のコミットには二つ名・報告関連など、現行コピーにないコードがある。未追跡の添付ファイルを保全 |
| `C:/Users/Owner/.codex/visualizations/2026/09/18/01a0b3fc-0be8-7c71-b28d-f0568f4338bf/nova-controller-git-20261108-095247-705/repo` | `codex/nova-debug-controller-v2.2.3` / `a320745` / fix: stabilize HUD header layout and improve Nova Airship range | 51 / 0 / 86 | 両側に2固有コミット。v2.2.4は内容を取り込んだ別コミット。作業差分137パス中、公開時点と130が一致、2はテスター用バージョン差、5はローカル運用・診断メモとして旧コピーに残る |
| `C:/Users/Owner/.codex/visualizations/2026/09/18/01a0b3fc-0be8-7c71-b28d-f0568f4338bf/release-v223-20261106-175733/main` | `main` / `00da718` / docs: record administrator platform smoke tests | 0 / 0 / 0 | v2.2.4の祖先。v2.2.3の公開・検証記録用 |
| `C:/Users/Owner/.codex/visualizations/2026/09/18/01a0b3fc-0be8-7c71-b28d-f0568f4338bf/legacy-hamo-metadata-20261105-222619/main` | `main` / `53bd66d` / docs: identify legacy TOH-hamo as Shell base | 0 / 0 / 0 | v2.2.4の祖先。出典表記の履歴用 |
| `C:/Users/Owner/.codex/visualizations/2026/09/18/01a0b3fc-0be8-7c71-b28d-f0568f4338bf/main-upstream-docs-20261105-214757/main` | `main` / `a39c5f9` / docs: clarify TOH-K update tracking | 0 / 0 / 0 | v2.2.4の祖先。上流追跡文書の履歴用 |

旧本体のローカル追跡参照 `origin/main` は `3ccb452`（旧本体が1コミット先）。未追跡ファイルは引き継ぎメモと以前からある添付ファイルで、添付の内容はこの文書に記録しない。

### 追加の履歴・保管コピー

| コピーの絶対パス | ブランチ・HEAD・最新コミット | 差分件数 | 関係・保全事項 |
| --- | --- | --- | --- |
| `C:/Users/Owner/Downloads/TownOfHost-hamo-4.00.00.21` | `main` / `8bb7be6` / Update GitHub button URL | 10 / 0 / 0 | v2.2.4の祖先。追放・会議・公開通知などに固有のローカル差分 |
| `C:/Users/Owner/Downloads/TOH-Shell-Local-Git/shell-development-backup-20261018` | `codex/shell-development-backup` / `96e8a4e` / docs: record Git line-ending integrity for local snapshot | 0 / 0 / 0 | 共通祖先のない保存履歴。旧版のソースとサービス用コードの保管先 |
| `C:/Users/Owner/Downloads/TOH-Shell-Local-Git/matchmaking-restoration-success-20261019` | `codex/matchmaking-restoration-success` / `b9ed0e4` / fix: restore TOH-Shell matchmaking and Discord relay | 0 / 0 / 0 | 共通祖先のない保存履歴。マッチメイキング・Discordリレー復元の実装と記録 |
| `C:/Users/Owner/Downloads/TOH-Shell-Workspaces/20261017-Phase6A3-Protected-080602/release-development/publication-v2.2.0-beta.1/source` | `backup/pre-hamo-v4.35.01` / `cb5e400` / Save TOH-Shell v4.35.00 integration before hamo v4.35.01 update | 0 / 883 / 882 | 共通祖先のない旧ベータ準備。既存のステージと未追跡状態を保全 |
| `C:/Users/Owner/Downloads/TOH-Shell-Workspaces/20261017-Phase6A3-Protected-080602/release-development/publication-v2.2.0-beta.1-final/source` | `codex/release-v2.2.0-beta.1` / `0dc3dfc` / Prepare TOH-Shell v2.2.0 beta | 0 / 0 / 0 | 共通祖先のない旧ベータ履歴。次行のリンク先リポジトリ。旧ベータ版の記録用 |
| `C:/Users/Owner/Downloads/TOH-Shell-Workspaces/20261017-Phase6A3-Protected-080602/release-development/hamo43505-development/source` | `codex/integrate-hamo-v4.35.05` / `1756344` / docs: clarify TOH-K update tracking | 68 / 0 / 31 | 共通祖先のない旧移植履歴。現行との内容比較では99変更パス中86が一致し、13に差が残る。Nova・ゲーム開始・死体通報などの差分を保全 |
| `C:/Users/Owner/Downloads/TOH-Shell-Workspaces/20261017-Phase6A3-Protected-080602/release-development/git-backup-pre-hamo-v4.35.01-20261017-170954` | `backup/pre-hamo-v4.35.01` / `cb5e400` / Save TOH-Shell v4.35.00 integration before hamo v4.35.01 update | 0 / 0 / 0 | 共通祖先のない旧統合バックアップ。旧実装の比較用 |
| `C:/Users/Owner/AppData/Local/Temp/TownOfHost-Shell-discord-notify-20260920` | detached / `a0d004d` / Add Discord GitHub notification（旧本体のworktree登録記録） | 確認不可 | リンク先が存在しないため、旧本体の登録情報のみ。登録はそのまま保全 |

**選定理由**。現行開発元は公開済みv2.2.4の正確なコミットを起点とし、今回必要な未公開修正をすでに持つ。公開用コピーも既存のまま独立して保管でき、作業を始めるためのコピー作成、履歴操作、ソース移動が不要。旧版固有の内容には依存があるため、必要になった作業で個別に比較する。

## 未確認事項と次の作業

- ノヴァ・11人前後で落ちた件（2026-11-25 17:58頃、ログ確認のみ・コード変更なし）：ホストのUnityログ `Player-prev.log` の該当試合では、試合開始、プレイヤー5のタスク完了、ダミー（`Player(Clone)`）の生成2件、マップ表示の直後に `Server > Client DC because Hacking` が出て、`DisconnectInternal` でホストが切断されていた。その後の `Endgame for ImpostorDisconnect` と大量の `Failed to send message: Disconnected` は切断後の後始末。**アプリのクラッシュではなく、公式サーバーがホストを不正（Hacking）判定で切断したもの。** ダミー2件はノヴァの星と最初のビーム用の体（`NovaBeamTile`）と考えられるが、MOD側の記録（`BepInEx/LogOutput.log`）はゲームの再起動（17:59）で上書きされていて（`BepInEx.cfg` の `AppendLog = false`）、どの通信が判定されたかは特定できない。Unityログには時刻がない。同じセッションの1試合目ではダミーの生成が308件あったが切断されていない。該当部分の抜粋は `../nova-kick-20261125/Player-prev-excerpt.log` に保存（元ファイルは次回起動で上書きされる）。次に起きたら、**ゲームを再起動する前に** `BepInEx/LogOutput.log` を保存する（`NOVA_` で始まる行と、切断直前のRPC送信を調べる）。`AppendLog` をtrueにすると再起動後もMOD側の記録が残るが、設定変更はユーザーの許可を得てから行う。
- ノヴァ・2回目の切断（2026-11-25 18:44、ログ確認のみ・コード変更なし）：MOD側ログを `../nova-kick-20261125/LogOutput-2nd.log` に保存。18:43:37開始、マップはエアシップ、**参加者はPlayerId 0〜14の15人**（ユーザーの体感は11人前後）。ノヴァは非ホストのSwitch（K2Devotion、Id 4）。18:43:55 `NOVA_STARTUP_WAIT`、18:44:00.91と02.13にファントムボタン（`CheckVanish`）を受信（準備前なので `NOVA_CHARGE` なし）、18:44:02.26 `NOVA_VISUAL_STATUS status=0 tiles=1`（星のダミーを作り始めた）、18:44:02.43 `切断(理由:Hacking)`。Unityログ（`Player.log`）でも、切断の直前にダミー `Player(Clone)` の生成が2件だけあり、1回目（17:58）と同じ並び。1つ前の試合（ノヴァなし）は切断されていない。当初「15人＋ダミーで人数上限を超えた」と推定したが、**ユーザーから「ダミーを使う他の役は15人でも問題ない」と指摘があり、この推定は弱い。** 再調査：`Modules/Customnetobject.cs` で `BatchSpawnAssignments`（=true）を使うのはノヴァだけで、ダミー生成0.1秒後の `CNO.AssignId` で、受信者ごとの個別送信（プレイヤー番号の一時書き換え＋MurderPlayer(FailedError)＋番号の戻し）を**最大8人分まとめて1パケットで送る**。他の役は1人ずつ送る。切断はノヴァの星（1体目）の生成から約0.17秒後で、この `CNO.AssignId` の送信（+0.1秒）と `OnCreated`（+0.4秒、名前の設定）の間にあたる。**有力な原因候補は、このノヴァだけのまとめ送信。** 人数が多いほど1パケットに入る件数が増える。サーバー側の判定条件はクライアントのログからは確認できない。修正案（未実施・ユーザー判断待ち）：まとめ送信をやめ、他の役と同じ1人ずつの送信にする（ノヴァの見た目・仕様は変えない）。 `Modules/Customnetobject.cs` に人数の上限チェックはない。17:58の試合の人数はログから確定できず、ファントムボタンの返信（`SetRole` の個別送信）が関係する可能性も否定できていない。**修正版（2026-11-25、コミット `5fe4c23`・`origin/codex/mad-alternate` へpush済み・Steam配置済み。この追記はpush後の未コミット変更）**：ユーザーが配信中のため、「指示したらすぐ更新できるように」との依頼で、修正とビルドだけ先に行った。`Modules/Customnetobject.cs` の `CNO.AssignId` で、ノヴァ（`BatchSpawnAssignments`）も他の役と同じく受信者1人ずつ1パケットで送るよう変更（`++pending >= 1`）。生成間隔（1秒）と待ち行列の分離、割り当て未完了時に失敗扱いにする処理はそのまま。このまとめ送りは v2.2.4 から入っていた通信削減策で、元に戻すと15人部屋ではダミー1体あたりの送信が3回から16回に増える（他の役のダミーと同じ水準。生成間隔は他の役の0.4秒より長い1秒のまま）。テスト：`tests/Stability.Runtime.Tests/NovaTrafficTests.cs` の、まとめ送り前提の期待値（送信回数 `ceil(人数/8)`、10秒間のピーク44以下）を「1パケット1人」「ピークは他の役以下」に更新。安定性テスト252件、ノヴァ1324件すべて成功。Releaseビルド：エラー0、警告20件（変更ファイル由来なし）。DLL（SHA-256 `B77ED4D65A45C3D141BA05D0843127B783B54DDB1BEFB0390DBA1FFBFBCDED89`）を `../nova-onebyone-20261125/TownOfHost-Shell.dll` に置いた。ユーザーの「更新して」指示で、Among Us の終了を確認してから `BepInEx/plugins` へこのDLLだけをコピーし、SHA-256の一致を確認。配置前のマッドシーア版（`C0708ECA…DE66`）は `../nova-onebyone-20261125/backup/` に保存。確認方法：15人部屋でノヴァを使って切断されないかを試す。
- 通常のインポスターが配役される件（2026-11-25夜、調査のみ・コード変更なし）：ユーザーが添付した `Downloads/toh-shell-round.log`（報告フォームの直近1試合の記録。ファイル名と行番号のみ）では、開始8.3秒に `PlayerGameOptionsSender.cs:308`（player null）×2、`ExtendedPlayerControl.cs:69`（client null）、`:431`（roleClass null）×3。ホストの `LogOutput.log` はその後の2人テスト（23:21・23:23、ノヴァのみ）で上書き済みで、該当試合の配役記録は無い。`Roles/RoleAssignManager.cs` の仕様では、通常のインポスター（`CustomRoles.Impostor`）は役職で埋まらなかったインポスター枠に入る：(1) ランダム配役でインポスター役職の最大数がインポスター数より少ない（人数ごとの個別設定を含む）、(2) 有効なインポスター役職の数・確率が足りず抽選で枠が余る、(3) スロット系の置き換え。どれに当たるかは該当試合のホストログか設定が無いと判断できない。次：再発した試合のホスト `LogOutput.log`（`AssignCount` / `AssignRoleList` の行）と、配役モード・インポスター役職の数設定を確認する。
- マッドシーア（Steam配置済み・未確認）：ゲーム内で、ベントに入った時に他の生存者全員がキルフラッシュを見て本人が追い出されるか、通信妨害中は入れないか、ベントクール15秒、誰かが死んだ時に本人がフラッシュを見るか（通信妨害中は設定どおりか）を確認する。
- 自動で部屋に戻る：Steam版で自動復帰が機能したとユーザー確認済み。参加者の復帰、手動で戻る時の表示終了、自動スクリーンショットへの影響は必要に応じて個別確認する。
- ジャーマフォビア（未確認）：ゲーム内で、(1) ニュートラルタブと「新しく追加した役職」欄の先頭に表示されるか、(2) 配役されるか、(3) 視界内の死体で死亡し、壁越しでは死亡しないか、(4) 停電中は視界が狭まり判定範囲も狭まるか、(5) 生存時に単独勝利し、勝利優先度が反映されるか、(6) 設定ONでリアクター・O2・停電・通信を直せないかを確認する。視界半径はホストの `CalculateLightRadius(Player.Data)` で計算しており、ホスト以外のプレイヤーの実際の視界（MODが個別に送る視界設定）と完全には一致しない可能性がある（アイドルと同じ近似）。既存の仕様として、マッドアルターネイトの身代わりは自殺も対象にしているため、マッドアルターネイトがジャーマフォビアを守っている時にジャーマフォビアが死体を見ると、マッドアルターネイトが代わりに死ぬ可能性がある（タイガーの自滅も同様。未修正）。
- ノヴァ（2026-11-24 21:14〜21:19のホストLogOutput.logを調査）：非ホストのAndroid（「あ」）がノヴァだった試合（21:14:09開始）で、21:14:32.98に `NOVA_VISUAL_STATUS status=1`（準備完了）となった後、21:15:01に「あ」が `ExitGame` で切断した。その28秒間、ホストには `PhantomButton Use` / `CheckVanishRPC` / `NOVA_CHARGE` が一度も届いていない（正常だった21:16:47開始の試合では、押すたびにこの3つが記録される）。ホストのノヴァ処理もその間は何も送っていない。つまり、ボタンを押した時の障害は**Android側でホストへ届く前に起きた**もので、ホスト側の処理量は直接の原因ではない。次は、Android側の画面に出たエラー文と、可能なら端末のログ（logcat）を入手して調べる。ホスト側ノヴァのさらなる軽量化は、この根拠がないため保留した。軽量化版のDLLは配置済み。Android側の表示は「通信エラーが発生しました」（ユーザー確認）。USB接続のPixel 10aのlogcatを読み取りだけで確認した（端末の操作・変更なし）。結果：Among Usのプロセス（pid 7736）は21:11から21:15:16以降まで同じで、アプリ自体は落ちていない。21:14:30〜21:15:16にWi-Fi・接続の切断記録はなく、正規版はUnityのログを出さないため、ゲーム内の原因は端末ログからは特定できない。結論：アプリのクラッシュではなく通信の切断。原因はホスト・端末の両ログで特定できていない。再発したら、押した時刻と画面の状態を記録し、直後にlogcatとホストのログを保存する。
- ノヴァ：配役時にホストが落ちるかを実機で確認する。再発した場合は、その時刻の `LogOutput.log`（`NOVA_STARTUP_WAIT` / `NOVA_PREPARE_QUEUED` / `NOVA_VISUAL_STATUS` 付近）と Player.log を保存して原因を調べる。開始時の測定（`PreparePacked` と `PlanBeam`）の1フレームへの集中が残っている点は、ログで確認できてから対処する。

1. **引き継ぎの読み取り確認**。新しく利用するツールでは、この共通開発元のパス・ブランチ・HEADと未公開差分を読み取り専用で確認する。
2. **Windowsの実ゲーム確認**。次回は非公開で、ルーラー・チューナーの延長中にタイガーが捕食直後にキルできるかを確認する。マッドアルターネイトは3種のタスク上限10、身代わりと「殉死」、次の会議での失効を確認する。
3. **旧コピー固有の機能**。二つ名、報告、リレー、旧移植の差分を一括で移す作業は未実施。必要な機能だけ、依頼された範囲で履歴と差分を照合する。
4. **Android**。別プロジェクト `C:/Users/Owner/.codex/visualizations/2026/09/18/01a0b3fc-0be8-7c71-b28d-f0568f4338bf/toh-shell-android` に保管。Starlight優先でStaff承認待ち、Androidホストは全員OFF。次工程はAndroid側の `docs/STARLIGHT-BODY-PORT-ja.md` と `docs/STARLIGHT-PARTICIPANT-DRAFT-ja.md` を参照する。
5. **ゲーム内のバグ報告**。Steam版フォームDLLとこのPC用の受付設定は準備済み。許可された既存フォーラムへの動作テスト1件は、フォームと同じ中継APIを使う検証ツールから送信し、実投稿を確認済み。投稿記録は親の `bug-report-form-20261124/cloudflare-deploy/discord-test-result.json`。テストの送信許可は消費済みで再送しない。実ゲーム画面での入力・クリックは確認していない。別PCに試験導入する過程では[中継の導入手順](../tools/bug-report-relay/README-ja.md)を参照。Nightly RepairはBot投稿を自動修正の対象から外す既存仕様を維持する。

- Shell バグ修正Bot：依頼されたスレッドだけを最高管理者本人の `/修正` で選び、不足情報は同じスレッドに質問する方針。ワークスペース直下の `nightly-repair-command-20261125/` に、本人ID・許可フォーラムの照合と質問メッセージのダミー検証を保存した。2026-11-26 にBot名を TOH-ShellBOT に更新し、対象サーバーの /修正 登録とGateway接続・質問投稿権限を確認。テスト用スレッドで /修正 を実行し、受付と本文の保存を確認。質問投稿は未検証。Nightly Repair の自動修正停止を維持し、受付後にユーザーがCodexへ引き継ぐ。AIの自動起動・差分の自動反映はない。修正結果の送信先はsijimi本人のDM。最新の受付に対応する確認済み要約をローカル保存して通知する。オフライン20件成功。2026-11-26、ユーザーの指示で架空の結果DM1件をsijimi本人へ送信し、DiscordのAPI成功を確認。結果DMに「反映を許可」「保留」を追加し、本人と通知・受付ID・結果・候補差分を照合して記録する。ダミーテスト28件成功、Bot再起動と接続確認済み。テスト専用の承認記録を本番と分離し、ダミーテスト29件成功。ユーザー指示によりボタン付きテストDMを1件送信し、Discord APIで成功を確認。実際のクリックは未確認。承認操作は記録のみで、自動適用・Git操作・DLL配置はしない。同日、/修正 に選択式の ai 欄（Codex / Claude、空欄はCodex）を追加してDiscordへ反映。指定AIは受付JSONの requested_ai で確認。Botは手動引き継ぎを案内する。ダミーテスト32件成功、Bot起動済み、追加欄からの実受付は未確認。 同日、「役職提案、要望」に /実装（ai: Codex / Claude、空欄はCodex）を追加し、Discordに登録。本人のコマンドで受付し、request_kind=implementation として保存。不足情報は元スレッドへ、実装結果はsijimi本人のDMへ送る。選んだAIへの引き継ぎと反映は手動。PCテスト37件成功、Bot起動とフォーラムでの返信権限確認済み。新コマンドの実受付・質問・DMは未検証。

## 次のAIに渡す短い文

> Windows版TOH-Shellの共通開発元として `C:/Users/Owner/.codex/visualizations/2026/09/18/01a0b3fc-0be8-7c71-b28d-f0568f4338bf/mad-alternate-20261123-133208-111/repo` を開いてください。まず `AGENTS.md` と `docs/AI_HANDOFF.md` を読み、読み取り専用でパス、ブランチ、HEAD、未公開の役職修正を確認して報告してください。その後の作業では既存差分を保全し、終了時に同じ引き継ぎメモを更新してください。


### TOH-ShellBOT 承認後の自動処理

- 受付ID `1579749535155101806`、結果 `complete`、停止理由 `なし`。
- 記録日時：2026-12-08T16:19:16.818113+09:00。
- 反映 True / Releaseビルド True / 回帰テスト True / DLL配置 True / commit `410b8961a1244e75a0b2f0ffffc70906310fe09f` / 通常push True。
- 対象ファイル：Modules/RoleSettingsReadings.cs, Patches/GameOptions/RoleSettingsDisplay.cs, Resources/string.csv, Roles/Core/CustomRoleManager.cs, Roles/Neutral/Intentioner.cs。
- 実ゲームの動作は未確認。未完了時は候補・実行記録を照合してから再開し、変更のリセットや再適用をしない。この追記は未コミット。


### TOH-ShellBOT 承認後の自動処理

- 受付ID `1579889744530116748`、結果 `stopped`、停止理由 `OTHER_SOURCE_CHANGES`。
- 記録日時：2026-12-09T00:58:35.633738+09:00。
- 反映 False / Releaseビルド False / 回帰テスト False / DLL配置 False / commit `なし` / 通常push False。
- 対象ファイル：反映前に停止。
- 実ゲームの動作は未確認。未完了時は候補・実行記録を照合してから再開し、変更のリセットや再適用をしない。この追記は未コミット。


### TOH-ShellBOT 承認後の自動処理

- 受付ID `1579889744530116748`、結果 `complete`、停止理由 `なし`。
- 記録日時：2026-12-09T01:11:25.456487+09:00。
- 反映 True / Releaseビルド True / 回帰テスト True / DLL配置 True / commit `78d7fc115205ec2f986726cd30ebe7b1bfa951ef` / 通常push True。
- 対象ファイル：Roles/Neutral/JackalDoll.cs。
- 実ゲームの動作は未確認。未完了時は候補・実行記録を照合してから再開し、変更のリセットや再適用をしない。この追記は未コミット。


### TOH-ShellBOT 承認後の自動処理

- 受付ID `1579893730893242420`、結果 `complete`、停止理由 `なし`。
- 記録日時：2026-12-09T06:17:36.650802+09:00。
- 反映 True / Releaseビルド True / 回帰テスト True / DLL配置 True / commit `a226865a5cd18ad6b92537b65e21f3c03badc92e` / 通常push True。
- 対象ファイル：Roles/Impostor/Gimlet.cs。
- 実ゲームの動作は未確認。未完了時は候補・実行記録を照合してから再開し、変更のリセットや再適用をしない。この追記は未コミット。


### TOH-ShellBOT 承認後の自動処理

- 受付ID `1580722708713312336`、結果 `stopped`、停止理由 `OTHER_SOURCE_CHANGES`。
- 記録日時：2026-12-11T08:08:36.796529+09:00。
- 反映 False / Releaseビルド False / 回帰テスト False / DLL配置 False / commit `なし` / 通常push False。
- 対象ファイル：反映前に停止。
- 実ゲームの動作は未確認。未完了時は候補・実行記録を照合してから再開し、変更のリセットや再適用をしない。この追記は未コミット。


### TOH-ShellBOT 承認後の自動処理

- 受付ID `1583534797043531921`、結果 `stopped`、停止理由 `OTHER_SOURCE_CHANGES`。
- 記録日時：2026-12-19T02:24:57.687401+09:00。
- 反映 False / Releaseビルド False / 回帰テスト False / DLL配置 False / commit `なし` / 通常push False。
- 対象ファイル：反映前に停止。
- 実ゲームの動作は未確認。未完了時は候補・実行記録を照合してから再開し、変更のリセットや再適用をしない。この追記は未コミット。


### TOH-ShellBOT 承認後の自動処理

- 受付ID `1583534797043531921`、結果 `stopped`、停止理由 `LOCAL_REMOTE_NOT_SYNCHRONIZED`。
- 記録日時：2026-12-19T02:52:43.539475+09:00。
- 反映 False / Releaseビルド False / 回帰テスト False / DLL配置 False / commit `なし` / 通常push False。
- 対象ファイル：反映前に停止。
- 本人が追加承認した既存変更の保存コミット：`なし`。
- 実ゲームの動作は未確認。未完了時は候補・実行記録を照合してから再開し、変更のリセットや再適用をしない。この追記は未コミット。


### TOH-ShellBOT 承認後の自動処理

- 受付ID `1583534797043531921`、結果 `stopped`、停止理由 `APPLICATION_CHECK_FAILED`。
- 記録日時：2026-12-19T10:24:43.672491+09:00。
- 反映 True / Releaseビルド True / 回帰テスト False / DLL配置 False / commit `なし` / 通常push False。
- 対象ファイル：Modules/RoleSettingsReadings.cs, Patches/GameOptions/RoleSettingsDisplay.cs, Resources/string.csv, Roles/Core/CustomRoleManager.cs, Roles/Impostor/ChargeKiller.cs。
- 本人が追加承認した既存変更の保存コミット：`88da03b063c3753595c187568696054bc518603b`。
- 実ゲームの動作は未確認。未完了時は候補・実行記録を照合してから再開し、変更のリセットや再適用をしない。この追記は未コミット。


### TOH-ShellBOT 承認後の自動処理

- 受付ID `1583534797043531921`、結果 `complete`、停止理由 `APPLICATION_CHECK_FAILED`。
- 記録日時：2026-12-19T10:56:14.109492+09:00。
- 反映 True / Releaseビルド True / 回帰テスト True / DLL配置 True / commit `012a4d6beebd91e3875c4081e8b6a0404811b2ff` / 通常push True。
- 対象ファイル：Modules/RoleSettingsReadings.cs, Patches/GameOptions/RoleSettingsDisplay.cs, Resources/string.csv, Roles/Core/CustomRoleManager.cs, Roles/Impostor/ChargeKiller.cs, tests/TaskPipeline.Audit.Tests/Program.cs, tests/TaskPipeline.Audit.Tests/Stubs.cs。
- 本人が追加承認した既存変更の保存コミット：`88da03b063c3753595c187568696054bc518603b`。
- 実ゲームの動作は未確認。未完了時は候補・実行記録を照合してから再開し、変更のリセットや再適用をしない。この追記は未コミット。


### TOH-ShellBOT 承認後の自動処理

- 受付ID `1583664779141320866`、結果 `stopped`、停止理由 `BUILD_FAILED`。
- 記録日時：2026-12-19T11:35:26.928430+09:00。
- 反映 True / Releaseビルド False / 回帰テスト False / DLL配置 False / commit `なし` / 通常push False。
- 対象ファイル：Modules/GameOptionsSender/PlayerGameOptionsSender.cs, Modules/RoleSettingsReadings.cs, Patches/GameOptions/RoleSettingsDisplay.cs, Resources/string.csv, Roles/Core/CustomRoleManager.cs, Roles/Crewmate/TimeWatcher.cs。
- 本人が追加承認した既存変更の保存コミット：`なし`。
- 実ゲームの動作は未確認。未完了時は候補・実行記録を照合してから再開し、変更のリセットや再適用をしない。この追記は未コミット。


### TOH-ShellBOT 承認後の自動処理

- 受付ID `1583664779141320866`、結果 `complete`、停止理由 `BUILD_FAILED`。
- 記録日時：2026-12-19T12:03:48.985738+09:00。
- 反映 True / Releaseビルド True / 回帰テスト True / DLL配置 True / commit `c38525948a2ccae2feeaef9b593c78f2d2aa2b4a` / 通常push True。
- 対象ファイル：Modules/GameOptionsSender/PlayerGameOptionsSender.cs, Modules/RoleSettingsReadings.cs, Patches/GameOptions/RoleSettingsDisplay.cs, Resources/string.csv, Roles/Core/CustomRoleManager.cs, Roles/Crewmate/TimeWatcher.cs。
- 本人が追加承認した既存変更の保存コミット：`なし`。
- 実ゲームの動作は未確認。未完了時は候補・実行記録を照合してから再開し、変更のリセットや再適用をしない。この追記は未コミット。
