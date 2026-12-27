# sorayume-ChatLanguageFilter

導入と最初の操作は [クイックスタート](クイックスタート.md) を参照。

グローバルチャットで、指定した言語の発言を止め、発言者本人にだけ警告を返す。\
グローバルチャットで特定の言語による言い争いが多発したため、その言語での発言を規制する目的で作成した。\
制限する言語は、ハングル（`ko`）・ベトナム語（`vi`）・簡体字の中国語（`zh-hans`）・繁体字の中国語（`zh-hant`）・英語（`en`）から、コマンドの引数で選ぶ。フィルター全体のオン・オフも切り替えられる。

- 作者: `mazurk4`。バージョン: `1.3.0`。
- 提供元: 作者本人のソース。変更前: `ChatLanguageFilter`、`1.2.0`（ハングルのみを制限）。
- ライセンス: [Rust Wipe-Day License (Revision 1)](../LICENSE)（Wabi 以外の本リポジトリのプラグイン共通）。
- 変更履歴: 1.3.0 で、オン・オフと制限言語の追加・削除のコンソールコマンド、ベトナム語・簡体字・繁体字・英語の判定、設定ファイル、権限を追加。表示名と作者を統一し、常時オンだったデバッグログ（チャット本文の記録）を既定でオフにした。BetterChat 経由で止めるときの値を BetterChat の型に合わせた。
- 対応: Oxide/Rust。必須の追加プラグインなし。任意: Better Chat（5.2.15 のソースで連携方法を確認）。Carbon は未検証。
- 対象: Rust buildid 26479619、Oxide.Rust 2.0.7894。
- メッセージ: 英語（`en`）・日本語（`ja`）・韓国語（`ko`）。プレイヤー本人の Oxide 言語設定で返す。

## 挙動

- 対象はグローバルチャットだけ。チームチャットと `/` で始まるチャットコマンドは止めない。
- 制限する言語を含む発言は、チャットに表示されず、本人にだけ「グローバルチャットでの○○の送信を一時的に制限しています」と表示される。
- フィルターをオフにするか、制限言語を空にすると、何も止めない。

### 言語の判定

| ID | 止める発言 |
| --- | --- |
| `ko` | ハングル（字母・音節・半角）を1文字でも含む。 |
| `vi` | ベトナム語に固有の文字（ă・đ・ơ・ư と、ạ・ả・ấ・ồ・ữ などの声調付きの文字）を1文字でも含む。分解形の入力も同じ扱い。 |
| `zh-hans` | 簡体字にしかない字（们・这・说・时・对・吗・么・还・过・门 など約50字）を1文字でも含む。 |
| `zh-hant` | 繁体字にしかない字（們・說・來・對・會・嗎・麼・沒・讓・裡 など約50字）を1文字でも含む。 |
| `en` | 文字（数字・記号・空白・絵文字を除く）の過半数が A〜Z。ベトナム語に固有の文字を含む発言は英語とみなさない。 |

判定は文字だけで行う簡易的なもので、次の制限がある。

- 中国語は、日本語と共通の漢字（来・会・国・時・個 など）を判定に使わない。そのため日本語の漢字は止まらないが、日中共通の漢字だけで書かれた中国語は通る。
- ベトナム語でも、à・á・é など他の言語と共通の記号しか使わない短い発言（例: `xin chào`）は `vi` として止まらない。英語も制限していれば、英字が主体なので `en` として止まる。
- `en` は A〜Z の割合だけで判定するため、スペイン語・フランス語など他のラテン文字の言語も英字が主体なら止まる。`gg`・`ok`・`w` だけの発言も止まり、`ggです` や `了解ok` のように日本語の文字が半分以上なら通る。
- `en` を制限すると、AutoReply の `!vip` などのトリガーも英語として止まり、AutoReply の返信とこのプラグインの警告が両方届く。

### Better Chat との連携

Better Chat が読み込まれている場合は、Better Chat の `OnBetterChat` で判定し、Better Chat の表示と通常チャットの両方を止める。Better Chat がない場合は、通常チャットの `OnPlayerChat` で止める。

## コマンドと権限

サーバーコンソール・RCON・F1 コンソールから実行する。サーバーコンソールと RCON は権限不要。F1 コンソールでは管理者（`ownerid`・`moderatorid`）か、権限 `chatlanguagefilter.admin` を持つプレイヤーだけが使える。

| コマンド | 内容 |
| --- | --- |
| `chatfilter.status` | オン・オフと、制限中・指定可能な言語を表示する。 |
| `chatfilter.on` / `chatfilter.off` | フィルター全体をオン・オフする。 |
| `chatfilter.add <言語> [言語...]` | 制限する言語を追加する（例: `chatfilter.add vi zh-hans zh-hant`）。 |
| `chatfilter.remove <言語> [言語...]` | 制限する言語を外す（例: `chatfilter.remove en`）。 |

- 言語 ID は `ko`・`vi`・`zh-hans`・`zh-hant`・`en`。大文字小文字は区別しない。
- 不明な ID が1つでもあれば、何も変更せずにエラーを返す。
- 変更は設定ファイルに保存し、リロード後も維持する。

```text
oxide.grant user <SteamID> chatlanguagefilter.admin
```

## 設定

`oxide/config/ChatLanguageFilter.json`。初回ロード時に既定値で作成される。

| 項目 | 既定値 | 内容 |
| --- | --- | --- |
| `Enabled` | `true` | フィルター全体のオン・オフ。 |
| `Restricted languages (ko, vi, zh-hans, zh-hant, en)` | `["ko"]` | 制限する言語 ID の一覧。空なら何も止めない。 |
| `Debug mode (logs global chat messages)` | `false` | `true` でチャットの本文と止めた発言をサーバーログに出す。調査時だけ使う。 |

項目の欠損、不明な言語 ID、JSON の破損がある場合は、ファイルを書き換えずにエラーをログに出し、フィルターとコマンドを止める。修正してから `oxide.reload ChatLanguageFilter` を実行する。\
プレイヤーデータ・外部通信はない。ワイプで初期化する独自データもない。

## 導入・更新・撤去

`ChatLanguageFilter.cs` を `oxide/plugins/ChatLanguageFilter.cs` に配置する。\
1.2.0 から更新する場合も同名で上書きする。1.2.0 と同じくハングルだけを制限する設定で始まる。1.2.0 の警告文は、言語名を差し込む新しい文言 `Restricted` に置き換わる。既存の `oxide/lang/*/ChatLanguageFilter.json` には新しいキーがロード時に追加され、古いキー `HangulRestricted` は残るが使われない。

更新前に `.cs`・設定・言語ファイルをバックアップする。撤去は `oxide.unload ChatLanguageFilter` の後に本体をサーバーのプラグイン配置先から移動する。復元時はバックアップを戻してロードする。

## 検証

2026-12-02、公開版 Rust の DLL と Oxide.Rust 2.0.7894 に対してコンパイルし、エラー・警告なし。`OnPlayerChat(BasePlayer, string, Chat.ChatChannel)` の引数と、非 null の返り値で発言が止まることを Oxide.Rust 2.0.7894 で確認。\
代替 API の通常テストで、各言語の判定と通過、日本語の漢字・かなの通過、チームチャット、日英の警告、オン・オフ、言語の追加・削除、権限なし、不正な引数、壊れた設定、リロード後の設定維持、Better Chat 経由の遮断を確認。\
実サーバーでのロードとゲーム内のチャット、Better Chat との実連携は未確認。

参照: [Oxide/uMod Documentation](https://umod.org/documentation)、[Rust hooks](https://umod.org/documentation/games/rust)、[Permissions](https://umod.org/documentation/api/permissions)、[Better Chat](https://umod.org/plugins/better-chat)。
