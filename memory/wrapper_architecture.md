# SystemVerilogLanguageServerWrapper 構造設計（確定）

## 目的

VS Code 拡張と言語サーバの間に **Wrapper** を介在させ、サーバ本体を触らずに
ユーザが設定・メニュー等の機能を拡張できるようにする。

## 確定した方針（ユーザ決定）

| # | 決定 |
|---|---|
| Q1 | **案 A（インプロセス・ホスト）**。Wrapper がサーバをライブラリとして参照し、LSP ループを回す |
| Q2 | 設定ファイルの探索に**ユーザ設定ディレクトリを含める**（`server/` は publish で消えるため） |
| Q3 | YAML で宣言できるメニュー行の `action` は**既存 `HierarchyMenuCatalog.ActionKind` に限定** |
| Q4 | **ツールメニュー（`ToolMenuCatalog`）も拡張対象に含める** |
| Q5 | 実行ファイル名は **`SystemVerilogLanguageServerWrapper`**。`server/` フォルダ名は維持 |

## なぜ案 A か（案 B = アウトオブプロセス・プロキシとの比較）

| 観点 | 案 A（インプロセス） | 案 B（プロキシ） |
|---|---|---|
| サーバ改変 | **1 回だけ**（ループ / CLI を public 化する継ぎ目。挙動不変） | ゼロ |
| メニュー行の可否判定 | 本物の `NavigateNodeMenuContext`（parse 結果）から判定できる | 応答 JSON しか見えず「まだ parse していない」等が判定不能 |
| manifest 生成 | 既存 `HierarchyMenuManifest.WriteToPackageJson` をそのまま利用 | 繊細なテキスト splice を**複製**する必要。忘れると Wrapper の行が**無音で**出ない |
| レイテンシ / 障害点 | 関数呼び出しのみ | 全メッセージ 2 回シリアライズ、プロセス 2 つ |
| C# デバッグ | 1 プロセス | compound が複雑化 |

## 構造

```
VS Code Extension
      │ stdio / TCP（プロトコルは現状と同一 = wire 不変）
      ▼
SystemVerilogLanguageServerWrapper.exe   ← 拡張が起動する唯一の実行ファイル
      │ ① WrapperSettings を解決（YAML）
      │ ② HierarchyMenuCatalog.Register / ToolMenuCatalog.Register で行を足す
      │ ③ LspServerHost.Run*Async(...) を呼ぶ
      ▼（同一プロセス・関数呼び出し）
SystemVerilogLanguageServer（ライブラリとして参照）
      │
      ▼
SystemVerilogCore（データ + 規則 + カタログ）
```

## 層と責務

| 層 | 責務 | 禁止 |
|---|---|---|
| **SystemVerilogCore** | カタログ（`HierarchyMenuCatalog` / `ToolMenuCatalog`）・設定・規則・データ。UI フリー | Avalonia / CodeEditor2 参照 |
| **SystemVerilogLanguageServer** | SystemVerilogCore → LSP の変換。**LSP ループと CLI を再利用可能な形で公開** | 自前でデータ保持 |
| **SystemVerilogLanguageServerWrapper** | **設定の解決**・**カタログ行の登録**・ホストの起動 | **ツリー / parse 結果 / buffer を保持しない**（設計方針の禁止事項） |
| **RtlEditorVscodeExtension** | 配管のみ（バイナリ探索・transport・LSP→vscode 変換） | プロトコル知識・ドメイン判断を持たない |

## サーバ側の継ぎ目（1 回だけ・挙動不変）

| 追加 | 内容 |
|---|---|
| `Server/LspServerOptions.cs` | `MaxEagerParseFiles`（既定 200 = 現在の private const）/ `ServerName` / `ServerVersion` / `Log` / `MenuContribution` |
| `Server/IMenuContribution.cs` | サーバが知らない id の実行を Wrapper に委譲する口（`Invoke` / `InvokeTool`）。null を返すとサーバ既定にフォールバック |
| `Server/LspServerHost.cs` | `Program.cs` の `RunLoopAsync` / `RunTcpServerAsync` を移設し public 化 |
| `Server/LspServerSelfTest.cs` | `--selftest` の本体を移設 |
| `Server/LspManifestTools.cs` | manifest / badge icon / hover grammar の CLI 本体を移設 |
| `Program.cs` | 上記を呼ぶ薄い殻（**単体起動・`--selftest`・生成 CLI は完全互換**） |

`LspHandler` の変更は 3 点のみ:
1. `MaxEagerParseFiles` を `private const` → プロパティ（既定 200）
2. `initialize` の `ServerInfo` を options から
3. `HandleHierarchyMenuInvoke` / `HandleToolMenu` が `MenuContribution` を先に問い合わせる（**追加のみ**）

## Wrapper の設定ファイル

探索順: `--settings <path>` → 環境変数 `SVLSP_WRAPPER_SETTINGS` → Wrapper 実行ファイル隣 →
**ユーザ設定ディレクトリ**（`%APPDATA%\RtlEditor2\wrapper.settings.yaml` / `~/.config/RtlEditor2/wrapper.settings.yaml`）。

```yaml
server:
  maxEagerParseFiles: 400
  name: SystemVerilogLanguageServer (RtlEditor2)
menu:
  entries:
    - id: myLint
      label: Run Lint
      detail: run the project linter
      parent: simulation          # 省略でトップレベル
      targets: [file, instance]   # project|folder|file|instance|header|package
      hosts: both                 # desktop|vscode|both
      group: 30
      action: showText
      vscodeIcon: "$(beaker)"
tools:
  entries:
    - id: myTool
      label: My Tool
      detail: does something at the caret
```

- 壊れた YAML は**既定値で起動**（`.setup.yaml` と同じ方針。起動不能にしない）。
- 任意ロジックが要る行は Wrapper の C# に `Register` を書く（コンパイル時拡張）。

## R3 の限界（正直な記載）

VS Code の `contributes.menus` は**静的**なので、ネイティブ右クリックメニューに行を出すには
`package.json` の再生成が要る（既知の制約）。
- `Show Menu...`（QuickPick）は Wrapper の行を**再生成なしで即表示**できる。
- ネイティブ行は `npm run generate-menu` が必要 → **その生成器を Wrapper にする**
  （サーバ単体の生成器のままだと Wrapper の行が package.json に入らず、無音で出ない）。

## 変更ファイル一覧

### Wrapper（新規実装）
`Program.cs`（CLI + transport）/ `WrapperSettings.cs` / `WrapperSettingsLoader.cs` /
`WrapperMenuContribution.cs` / `README.md` / csproj に ProjectReference 1 行。

### SystemVerilogLanguageServer（1 回だけ・挙動不変）
上記「継ぎ目」の 5 ファイル + `LspHandler` の 3 点。

### RtlEditorVscodeExtension
`extension.js`（バイナリ探索を Wrapper 優先・ログ・エラー文）/ `package.json`（設定説明）/
`.vscode/launch.json` / `.vscode/tasks.json` / `RtlEditor2.code-workspace` / `README.md`。
`hierarchy.js` / `messageView.js` / `uiView.js` / `uiRenderer.js` は **無変更**（wire 不変）。

### スクリプト
`update-server.bat` / `update-server.sh`（**現在作業ツリーで削除状態 → 復元**）/
`update-server-linux.cmd`（無変更）/ `scripts/bundle-server.js` / `scripts/make-vsix.js` /
`scripts/generate-hierarchy-menu.js` / `scripts/generate-hover-grammar.js` / `scripts/generate-badge-icons.js`。

## 段階計画（各段でビルド + 全テスト + コミット）

| 段 | 内容 | リスク |
|---|---|---|
| **W-1** | サーバ: `LspServerOptions` / `LspServerHost` / `LspServerSelfTest` / `LspManifestTools` 抽出。`Program.cs` を薄い殻に。**挙動不変** | 小 |
| **W-2** | `IMenuContribution` の口（hierarchy menu + tool menu）。`ToolMenuCatalog.Register` 追加 | 小 |
| **W-3** | Wrapper: `Program.cs` でホスト起動 + CLI 全転送 + `--settings`。`--selftest` が通る | 小 |
| **W-4** | Wrapper: YAML 設定 + カタログ登録 + manifest 反映。回帰テスト | 中 |
| **W-5** | 拡張: Wrapper 優先のバイナリ探索・launch/tasks 更新・README | 小 |
| **W-6** | スクリプト: bundle / make-vsix / update-server / 生成 3 本 | 中（publish 更新が必要） |
| **W-7** | 実機確認（階層・hover・補完・snippet・AutoConnect・Messages・メニュー） | — |

## リスク・注意点

1. publish フォルダに実行ファイルが 2 つ（Wrapper + サーバ apphost）。増分は ~150KB。
2. **Wrapper はデータを持たない**ことを構造で担保する（設定と行登録のみ）。
3. YAML の `action` は既存 `ActionKind` に限定。任意コードは Wrapper の C#。
4. ネイティブメニューは `package.json` 再生成が必須（生成器を Wrapper にする）。
5. `systemverilogLsp.serverPath` に旧サーバを指しているユーザは**そのまま動く**（後方互換）。
6. `update-server.sh` が削除状態 → 復元必須。
7. サーバの `Program.cs` は薄い殻になるが、**単体起動・`--selftest`・生成 CLI は完全互換**。
