# sorayume-rust-plugins

sorayume の Rust サーバーで利用している Oxide/uMod プラグイン集です。作者は `mazurk4`、実装言語は C# です。

各プラグインは単独で導入でき、英語・日本語のメッセージに対応しています。基本の対応対象は Oxide/Rust です。Carbon での互換性は未検証です。

## プラグイン一覧

最初の導入と操作は各「クイックスタート」、全コマンド・権限・設定・制限は各「詳細」を参照してください。

| プラグイン | 用途 | バージョン | 使い方 |
| --- | --- | --- | --- |
| AutoReply | 設定ファイルで登録したチャットのトリガー（初期値は `!vip`・`!discord`・`!kit`・`!rules`・`!admin`）に本人だけへ自動返信。`!help` で一覧を表示 | 1.5.0 | [クイックスタート](sorayume-AutoReply/クイックスタート.md) / [詳細](sorayume-AutoReply/README.md) |
| CheckJump | 管理者向けの垂直テレポート | 1.1.0 | [クイックスタート](sorayume-CheckJump/クイックスタート.md) / [詳細](sorayume-CheckJump/README.md) |
| SoloServerRules | Code Lock の他者によるコード入力と、寝袋・ベッドの他者への割り当てを制限 | 1.2.0 | [クイックスタート](sorayume-SoloServerRules/クイックスタート.md) / [詳細](sorayume-SoloServerRules/README.md) |
| PowerPlantFuseRefill | パワープラントのヘビーヒューズ補充と状態・推定寿命の表示 | 1.0.0 | [クイックスタート](sorayume-PowerPlantFuseRefill/クイックスタート.md) / [詳細](sorayume-PowerPlantFuseRefill/README.md) |
| LighthouseAutoRepair | ワイプから指定時間後に未修理の灯台を自動修理 | 1.0.0 | [クイックスタート](sorayume-LighthouseAutoRepair/クイックスタート.md) / [詳細](sorayume-LighthouseAutoRepair/README.md) |
| MonumentReset | モニュメントのパズル・箱・NPC を手動リセット | 1.1.0 | [クイックスタート](sorayume-MonumentReset/クイックスタート.md) / [詳細](sorayume-MonumentReset/README.md) |
| Wabi | 対象・期限付きの補填配布と受領履歴の管理 | 1.1.0 | [クイックスタート](sorayume-wabi/クイックスタート.md) / [詳細](sorayume-wabi/README.md) |
| ChatLanguageFilter | グローバルチャットで指定した言語（ハングル・ベトナム語・簡体字・繁体字・キリル文字・英語）の発言を制限。韓国語・ロシア語・ウクライナ語のメッセージにも対応 | 1.4.0 | [クイックスタート](sorayume-ChatLanguageFilter/クイックスタート.md) / [詳細](sorayume-ChatLanguageFilter/README.md) |
| TradeChatNotice | グローバルチャットの物資の受け渡し・取引の発言（英語・日本語・韓国語・中国語・ロシア語）を検出し、本人と全体に注意を送る。5言語のメッセージに対応 | 1.0.1 | [クイックスタート](sorayume-TradeChatNotice/クイックスタート.md) / [詳細](sorayume-TradeChatNotice/README.md) |

## 導入

1. 導入したいプラグインのクイックスタートを読み、必要な権限と初回ロード時の挙動を確認します。
2. 対象ディレクトリの `.cs` をダウンロードします。個別のファイルページで **Raw** を開き、ファイル名を変えずに保存してください。一式を取得する場合は **Code → Download ZIP** を利用できます。
3. 既存版を更新する場合は、本体・設定・言語ファイル・保存データをバックアップします。
4. `.cs` をサーバーの `oxide/plugins/` に配置します。通常は自動でロードされます。設定・言語ファイルがあるプラグインは、初回ロード時に生成します。
5. 各プラグインの説明に従って設定と権限を整え、動作を確認します。

例: `sorayume-wabi/Wabi.cs` の配置先は `oxide/plugins/Wabi.cs` です。`sorayume-` は配布ディレクトリと表示名に付く名前で、`.cs` の名前には付けません。

導入仕様: [uMod Plugin installation](https://umod.org/documentation/plugins/installation)。

## 更新の確認

各プラグインの版は、ルートの [versions.json](versions.json) にまとめています。プラグインを更新するたびに、この一覧も同時に更新します。

```text
https://raw.githubusercontent.com/rust-control-station-org/sorayume-rust-plugins/main/versions.json
```

| 項目 | 内容 |
| --- | --- |
| `schema_version` | 一覧の形式の版（現在は `1`）。項目の意味を変えるときに上げます。 |
| `plugins.<名前>.version` | プラグインの版（`.cs` の `Info` と同じ値）。 |
| `plugins.<名前>.sha256` | 公開している `.cs` の SHA-256。手元のファイルと比べると、版が同じままの修正も検知できます。 |
| `plugins.<名前>.install_as` | サーバーでの配置先。 |
| `plugins.<名前>.download_url` | `.cs` を直接ダウンロードする URL。 |

例: 公開されている版の一覧を表示します（`curl` と `jq` を使用）。

```sh
curl -fsSL https://raw.githubusercontent.com/rust-control-station-org/sorayume-rust-plugins/main/versions.json \
  | jq -r '.plugins | to_entries[] | "\(.key) \(.value.version)"'
```

例: サーバーのディレクトリ（`oxide/` の親）で実行し、導入済みのプラグインのうち、公開版と内容が異なるものを表示します。手元で `.cs` を書き換えている場合も表示されます。

```sh
curl -fsSL https://raw.githubusercontent.com/rust-control-station-org/sorayume-rust-plugins/main/versions.json \
  | jq -r '.plugins[] | [.install_as, .version, .sha256] | @tsv' \
  | while IFS="$(printf '\t')" read -r file version sha; do
      [ -f "$file" ] || continue
      [ "$(sha256sum "$file" | cut -d' ' -f1)" = "$sha" ] || echo "$file: 公開版 $version と異なる"
    done
```

更新の通知を RSS リーダーで受け取る場合は、このリポジトリのコミットのフィード（`https://github.com/rust-control-station-org/sorayume-rust-plugins/commits/main.atom`）を登録してください。raw.githubusercontent.com の内容は、更新から数分遅れて反映されることがあります。

## 言語・更新・撤去

メッセージの言語の選び方、更新時の手順と注意点、撤去後に残る設定・データ・ワールドの状態はプラグインごとに異なります。対象プラグインの「詳細」（各ディレクトリの README）を参照してください。

## 対応版・検証範囲

2026-11-21 時点の確認対象は Rust buildid 26479619 / Oxide.Rust 2.0.7894 です。ゲーム更新後の互換性と、実機で確認済みの操作・未確認の操作は各 README に記載しています。

## 出典・ライセンス

Wabi 以外のプラグインは [Rust Wipe-Day License (Revision 1)](LICENSE) で配布しています。本文と著作権表示の維持を含む条件は [LICENSE](LICENSE) を確認してください。

Wabi は元の MIT License で配布しており、本文と著作権表示を [Wabi の README](sorayume-wabi/README.md) 内に掲載しています。Wabi に上記のライセンスは適用されず、ほかのプラグインに MIT License は適用されません。出典は各 README を参照してください。
