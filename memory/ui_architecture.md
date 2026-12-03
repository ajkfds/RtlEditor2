# サーバ記述 UI (server-described UI) — `rtl/ui/*`

実装済み。AutoConnect フォームと Messages ペインがこの方式に移行している。

## 目的

C# で UI パーツを object として組み立て、JS に渡して描画・操作する。
「C# の UI を書くのと同じ」実装体験を、webview 越しに実現する。

## なぜ可能か / 何ができないか

webview は別プロセスなので C# オブジェクトは渡せない。代わりに

- **UI ツリーを JSON で記述**する（`UiNode`）
- **ハンドラは ID で参照**する（`UiNode.OnClick`）
- イベントは **ID + kind の往復**で返す（`UiEvent`）
- ハンドラは **状態を書き換えて新しいツリーを返す**（reducer 方式）

| できること | できないこと |
|---|---|
| 構造・ラベル・有効/無効・状態を C# で決める | C# の `Button` インスタンスを JS に渡す |
| ハンドラを C# に書き、状態を C# で持つ | イベントを同期的に即時処理する（必ず 1 往復） |
| ツリー全体を単体テストする（UI 不要） | レンダラが知らないウィジェットを作る |
| デスクトップと VS Code で**同じツリー**を描く | 生 CSS / 絶対配置をサーバから送る |

## 層構造

```
SystemVerilogCore/Ui/                       ← UI フリー（Avalonia も VS Code も参照しない）
  UiNode.cs          UiStack / UiText / UiButton / UiDivider + UiStyle / UiState / UiTextKind
  UiEvent.cs         { PanelId, NodeId, Kind, Key, Value }
  UiActionResult.cs  { Tree, HostActions } + HostAction / HostTextEdit / IUiController
  CamelCaseEnumConverter.cs   enum を camelCase 文字列で直列化

SystemVerilogCore/AutoConnect/
  AutoConnectFormController.cs   ← フォームの状態機械 + ドメイン判断（旧 autoConnectView.js）
  AutoConnectBuilder.cs          ← 候補照合 + Apply（従来どおり）

SystemVerilogLanguageServer/Server/
  LspHandler.Ui.cs               ← rtl/ui/open / event / close、UiSession 辞書
  MessageListController.cs       ← Messages ペインの状態 + ドメイン判断（旧 messageView.js）

CodeEditor2VerilogPlugin/Views/
  UiTreeRenderer.cs              ← Avalonia レンダラ（デスクトップ）
  AutoConnectWindow.axaml.cs     ← コントローラ + レンダラを繋ぐだけ

RtlEditorVscodeExtension/
  uiRenderer.js                  ← webview レンダラ（汎用、語彙のみ）
  uiView.js                      ← パネルを開く / イベントを往復（配管のみ）
  messageView.js                 ← WebviewView 版（同じレンダラを使う）
```

## プロトコル

| 種別 | メソッド | params | result |
|---|---|---|---|
| request | `rtl/ui/open` | `{ kind, textDocument?, position?, scope? }` | `{ panelId, title, tree, message }` |
| request | `rtl/ui/event` | `{ panelId, nodeId, kind, key?, value? }` | `{ tree, hostActions[] }` |
| notification | `rtl/ui/close` | `{ panelId }` | — |

`kind` は `"autoConnect"` / `"messages"`。未知の kind は `message` で報告（例外にしない）。

### ホストアクション（`HostAction`）

サーバが「何をすべきか」を決め、ホストが実行する。`NavigateNodeMenuBuilder.ClientOperation` と同じ思想。

| kind | 内容 | 実行するホスト |
|---|---|---|
| `applyTextEdits` | `edits[]`（オフセット + newText） | `WorkspaceEdit` / `document.Replace` |
| `closePanel` | パネルを閉じる | `panel.dispose()` / `Window.Close()` |
| `showMessage` | `message` + `severity` | `showInformationMessage` 等 / `AppendLog` |
| `reveal` | `uri` + `line` + `character` | `showTextDocument` + `revealRange` |

## ツリーの語彙

4 種類のみ。増やすと全ホストの実装が必要になるので、これで表現できないものはフォームに載せない。

| type | フィールド |
|---|---|
| `stack` | `horizontal`, `gap`, `children[]`（唯一のレイアウト要素） |
| `text` | `text`, `kind`（`normal` / `muted` / `monospace` / `error` / `success` / `warning`） |
| `button` | `label`, `enabled`, `onClick` |
| `divider` | — |

共通: `id`, `style`（`default` / `primary` / `secondary` / `danger` / `success` / `muted` / `selected`）, `state`（`none` / `accepted` / `kept` / `rejected` / `empty`）, `onClick`, `tooltip`。

**スタイルは意味トークン**。生 CSS を送るとテーマ追従が壊れ、マークアップがデータ層に漏れる。各ホストが `--vscode-*` / Avalonia ブラシへ写す。

## 何が C# へ移ったか（実測）

`autoConnectView.js`（540 行）から削除された責務:

| 旧 JS 実装 | 移設先 |
|---|---|
| `stateOf()` — kept / accepted / rejected / empty の判定 | `AutoConnectFormController.StateOf` |
| `acceptRow()` — `candidates[0]` を選ぶ規則 | `AutoConnectFormController.Accept` |
| `keepsExisting()` — 式接続の扱い | 同上（`Port.KeepsExistingConnection`） |
| `results[]` / `selected` / `applied` の状態管理 | コントローラのフィールド |
| `apply()` — `selections` の組み立て | `AutoConnectFormController.Apply` |
| `render()` の HTML 連結（60 行） | `Build()` のツリー生成 |
| ↑↓←→/Enter/Esc のキーボードモデル | `HandleKey` |

`messageView.js` から削除された責務:

| 旧 JS 実装 | 移設先 |
|---|---|
| severity → アイコン / 色の表 | `MessageListController.SeverityGlyph` / `SeverityTextKind` |
| 並び順（severity → file → line） | `MessageListController.Build` |
| 「current file」の絞り込み | `LspHandler.CollectMessageEntries` |
| severity 別の件数集計 | `MessageListController.BuildCounts` |
| `canonicalKey` による URI 表記ゆれ吸収 | **不要になった**（サーバが正規化済みの `Id` を返す） |

## セキュリティ上の改善（副次効果）

旧 `render()` は `innerHTML` に文字列連結していた。新レンダラは
`document.createElement` + `textContent` のみを使うため、ポート名や
パーサーメッセージがマークアップとして解釈される余地が原理的にない。
`WebviewScriptTests.Renderer_BuildsDomWithoutInnerHtml` が退行を検出する。

## 往復コスト

1 イベント = 1 往復。stdio ローカルでは 1ms 未満で体感差なし。
リモート SSH 先で問題になった場合の縮退案: **ナビゲーションキーだけ JS ローカルに
処理し、選択 index を次のイベントに同梱**する（プロトコルは変えずに実装できる）。

## セッション管理

`LspHandler._uiSessions`（`panelId` → `IUiController`）が開いているフォームを持つ。

- `rtl/ui/close` またはコントローラが `closePanel` を返した時点で破棄
- 未知の `panelId` へのイベントは `closePanel` + `showMessage` を返す
  （死んだフォームを画面に残さない）
- AutoConnect は**イベントごとにインスタンスを再解決**する（編集中でも別インスタンスを書き換えない）

## 検証

| テスト | 件数 | 内容 |
|---|---|---|
| `AutoConnectFormControllerTests` | 17 | 選択移動 / accept / reject / apply / 式接続の保持 / 未知イベント耐性 / 直列化 |
| `UiProtocolTests` | 7 | open → event → apply → close の往復、未知パネル、空フォーム |
| `MessageListControllerTests` | 10 | 並び順 / グリフ / 件数 / スコープ切替 / reveal |
| `WebviewScriptTests` | 14 | 括弧バランス / `innerHTML` 不使用 / 語彙一致 / ドメイン規則の再混入検出 |

全体: `dotnet test` **332 合格 / 0 失敗**（`!~ParseSvTestFile`）、sv-tests **1028 合格 / 0 失敗**。

## 注意点

- レンダラの語彙を増やすときは **4 か所**を同時に直す:
  `UiNode.cs` / `uiRenderer.js` / `UiTreeRenderer.cs` / `WebviewScriptTests`。
  テストが語彙一致を検証するので、忘れると落ちる。
- デスクトップの `AutoConnectWindow` は `ParsedDocument` + `CodeDocument` を受け取る。
  旧シグネチャ (`ModuleInstantiation`, `BuildingBlock`) は廃止。
- `rtl/autoConnect` / `rtl/autoConnectApply` は**互換のため残置**。`AutoConnectTests` が
  旧 wire shape を固定している。削除する場合は同テストも削除する。
