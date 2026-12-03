# sorayume-AutoReply

導入と最初の操作は [クイックスタート](クイックスタート.md) を参照。

チャットの `!vip`、`!discord`、`!kit`、`!rules`、`!admin`（`@admin`・`admin` も同じ返信）に、入力者本人だけへ返信する。前後の空白と大文字小文字を無視し、一致した入力の通常チャット表示を抑止する。\
`!admin` 系は、管理者がサーバーでプレイしないことと、用件は公式 Discord でサポートチケットを発行することを案内する。チャット全体が `admin` だけの場合も対象で、その発言は通常チャットに表示されない。`admin?` や文中の `admin` など、完全一致しない発言は通常チャットのまま。

- 作者: `mazurk4`。バージョン: `1.4.0`。
- 提供元: 作者本人のソース。変更前: `Auto Reply`、作者表記 `Mazurk4_`、`1.3.0`。
- ライセンス: [Apex Legends Rank-Gated License (Revision 4)](../LICENSE)（Wabi 以外の本リポジトリのプラグイン共通）。
- 変更履歴: 1.4.0 で `!admin`・`@admin`・`admin` と返信 `Reply.Admin` を追加。1.3.1 でフォルダ名・表示名と作者を統一（既存の日英メッセージと処理は維持）。
- 対応: Oxide/Rust。必須の追加プラグインなし。実機確認は Rust buildid 26479619 / Oxide Core 2.0.4156。Carbon は未検証。
- 権限: 追加権限なし。プレイヤー本人の Oxide 言語設定に応じた英語・日本語で返信する。

`AutoReply.cs` を `oxide/plugins/AutoReply.cs` に配置する。既存版の更新も同名で上書きし、必要なら `oxide.reload AutoReply` を実行する。\
翻訳・返信内容は `oxide/lang/en/AutoReply.json` と `oxide/lang/ja/AutoReply.json` で編集する。Discord URL は既存の仮 URL のままなので、実際の案内先に合わせて設定する。\
1.3.1 からの更新では、既存の言語ファイルに `Reply.Admin` だけがロード時に追加され、編集済みの文言は維持される。\
独自の設定ファイル・プレイヤーデータ・外部通信はない。ワイプで初期化する独自データもない。\
プレイヤーは `/lang ja` または `/lang en` で言語を選択する。

更新前に `.cs` と言語ファイルをバックアップする。撤去は `oxide.unload AutoReply` の後に本体をサーバーのプラグイン配置先から移動する。復元時はバックアップを戻してロードする。

## 検証

2026-11-21、Rust buildid 26479619 / Oxide.Rust 2.0.7894 を対象に、本プラグインのコンパイル・ロード・日英メッセージの登録・アンロード・再ロードの確認が成功（管理者報告）。代替 API の通常テストで主要分岐と日英返信を確認。プレイヤー接続を伴う操作は実機で未確認。\
2026-11-26、1.4.0（`!admin` 系の追加）の日英返信と、完全一致しない発言の通過を代替 API の通常テストで確認。1.4.0 の実機でのコンパイル・ロードは未確認。

参照: [Oxide/uMod Documentation](https://umod.org/documentation)。
