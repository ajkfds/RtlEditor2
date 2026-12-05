# 作業履歴 archive-01

`memory/state.md` から移した完了済みタスクの記録です。
索引は `memory/history/README.md`。

---

- **VS Code の AutoConnect で accept してもコードが更新されない → 修正完了**
  (ビルド 0 errors、テスト **344 合格 / 0 失敗**、sv-tests **1028 合格 / 0 失敗**、publish 済み)
  - ユーザ報告: `vscode extenstionのautoconnectでacceptしてもコードが更新されません`
  - **★ 原因: サーバが返す edit の形が LSP range ではなく document offset だった**
    - `HostTextEdit` (UI フリー契約) は `{ start, end, newText }` の**オフセット**。
      クライアントは `workspaceEdit.replace(uri, toRange(edit.range), edit.newText)` で
      **`edit.range`（行・文字）** を要求する
    - `toRange(undefined)` が **`new vscode.Range(0, 0, 0, 0)` を返していた**ため、
      置換は**文書先頭の 0 文字**に対して行われ、`newText` は先頭に挿入されるだけ。
      結果「accept しても何も変わらない」ように見えた (エラーも出ない)
    - **実測 (同梱サーバ stdio)**: 修正前の `hostActions[0].edits[0]` は
      `{"start":107,"end":123,"newText":"child u_child (...)"}` — **`range` が無い**
  - **修正1 (`LspHandler.Ui.cs`): オフセット → LSP range の変換を 1 箇所に**
    - `UiSession.File` (編集中の `InMemoryFile`) を保持
    - `ToWireActions(actions, file)` が `applyTextEdits` の各 edit を
      `ToLspRange(file, new SystemVerilogRange(start, end - start))` で変換
    - **ワイヤ専用 DTO `UiWireAction` を新設** (`List<TextEdit>? Edits`)。
      `HostAction` は UI フリー契約なので LSP 型を持たせない (層を混ぜない)
  - **修正2 (`uiView.js`): 空 range で適用しない**
    - `if (!edit || !edit.range) continue;` で**範囲の無い edit を捨てる**
    - `toRange` の `Range(0,0,0,0)` フォールバックを**削除**
      (プロトコル不一致を隠す最大の原因だった)
    - `applyEdit` の戻り値が false なら throw、有効な edit が 0 件なら throw
      → **黙って何もしない**状態をやめてエラーとして見えるようにした
  - **回帰テスト (3 件)**
    | テスト | 内容 |
    |---|---|
    | `UiProtocolTests.Apply_ReturnsTextEditsAndClosesThePanel` (強化) | edit に `range` があり、**`start`/`end` が漏れていない**こと、range がインスタンスを跨いでいること |
    | `BundledServerUiTests` (強化) | **同梱サーバ**でも `range` を返すこと (古い同梱物を検出) |
    | `WebviewScriptTests.Webview_RefusesEditsWithoutARange` | `Range(0,0,0,0)` フォールバックの再混入と、エラーの握り潰しを検出 |
  - **Next (実機確認)**: VS Code を終了 → `update-server.bat` → Reload Window →
    AutoConnect で accept して Enter するとインスタンスが書き換わること
  - **教訓**: **UI フリー契約はオフセット、クライアントは位置**。境界で必ず変換する。
    変換を忘れたうえに「range が無ければ先頭」というフォールバックがあると、
    **例外も出ずに何も起きない**という最も分かりにくい失敗になる

- **`View container 'systemverilogLsp-messagesContainer' does not exist ... added to 'Explorer'` → 修正完了**
  (ビルド 0 errors、テスト **343 合格 / 0 失敗**、sv-tests **1028 合格 / 0 失敗**)
  - ユーザ報告: `vscodeで [rtleditor2.systemverilog-lsp]: View container
    'systemverilogLsp-messagesContainer' does not exist and all views registered to it will be
    added to 'Explorer'. エラーがでます`
  - **★ 原因: `viewsContainers` のキー名が古かった (`auxiliarybar` → `secondarySidebar`)**
    - VS Code 1.149 のマニフェストスキーマ (実測: インストール済み VS Code の
      `workbench.desktop.main.js`) は
      `{ activitybar, panel, secondarySidebar }` + **`additionalProperties: false`**。
      パーサの switch もこの 3 つだけ:
      `switch(u){ case"activitybar": ...; case"panel": ...; case"secondarySidebar": ... }`
    - したがって `auxiliarybar` は**警告なしで捨てられ**、`views` に登録した
      `systemverilogLsp.messageView` の行き先が無くなり Explorer に落ちていた
    - **紛らわしさの元**: 内部のパーツ ID は今も `workbench.parts.auxiliarybar`
      (`function R0(s){ switch(s){ case 0:return"sidebar"; case 1:return"panel";
      case 2:return"auxiliarybar" } }`)。**マニフェストのキーだけが `secondarySidebar`**
    - 過去の記録は `icon` を codicon からファイルパスに変えた話と ID のドットを直した話で、
      **キー名そのものは見落としていた**。`property 'id'` / `property 'icon'` の
      エラーが出ないのに `View container ... does not exist` が出るのが「キー名違い」のシグネチャ
  - **修正**: `package.json` の `viewsContainers.auxiliarybar` → **`secondarySidebar`**
    (アイコン・コンテナ ID・`views` のキー・activationEvent は変更不要)
  - **回帰テスト新設 `WebviewScriptTests.PackageJson_ContributesTheMessagesContainerToTheSecondarySideBar`**
    - `viewsContainers` のキーが `secondarySidebar` **だけ**であること
    - コンテナ ID が `^[a-zA-Z0-9_-]+$` に適合すること
    - `views` が**そのコンテナ ID の下に**登録されていること
    - **旧キー `auxiliarybar` に戻すと失敗**することを実証
      (`Expected: ["secondarySidebar"] / Actual: ["auxiliarybar"]`)
  - **一次情報の取り方 (記録)**: ログにスキーマエラーが出ないため、推測を避けて
    **インストール済み VS Code のソースを読んだ**。パスは
    `%LOCALAPPDATA%\\Programs\\Microsoft VS Code\\<hash>\\resources\\app\\out\\vs\\workbench\\workbench.desktop.main.js`
    (**`<hash>` の階層がある**ので直下を見ても見つからない)
  - **Next (実機確認)**: Reload Window のみ (サーバ再 publish 不要)。
    (1) 右側の Secondary Side Bar に "SystemVerilog Messages" が出ること
    (2) Explorer に落ちていないこと (3) 警告が消えること

- **AutoConnect の操作が効かない (VS Code で accept しても表示が変わらない / デスクトップでキー入力無反応) → 修正完了**
  (ビルド 0 errors、テスト **342 合格 / 0 失敗**、sv-tests **1028 合格 / 0 失敗**)
  - ユーザ報告:
    `vscode extentionでautoConnectが開くことが確認できましたが、acceptしても表示が編集されません。
     rtlEditorでautoConnectを開いてUIが表示されることが確認できましたが、キー入力が反応しません。`
  - **★ 原因 1 (デスクトップ): レンダラが再描画していなかった** —
    `UiTreeRenderer.Handle()` はコントローラへイベントを渡すだけで、**ツリーを作り直していなかった**。
    `Render()` はコンストラクタで 1 回だけ呼ばれていたため、コントローラの状態は変わっても
    **画面は初期ツリーのまま** = 「キー入力が反応しない」ように見えた
    - 修正: `Handle()` が `result.Tree` から**再ビルド**し、`Rendered` イベントで
      ホストに差し替えさせる (`closePanel` のときは再描画しない)
    - `AutoConnectWindow` が `renderer.Rendered += control => host.Content = control` を購読
  - **★ 原因 2 (デスクトップ): `Focus()` が効かないターゲットだった** —
    `Window.Focus()` は Avalonia では**フォーカス対象にならない**ため、
    Tunnel の `KeyDownEvent` にキーが届かなかった
    - 修正: `ContentControl host` を `Focusable = true` にし、`Loaded` で `host.Focus()`
    - Enter は `e.Handled = true` で先取りする (フォーカス中 Button の既定動作と二重実行しない)
  - **★ 原因 3 (デスクトップ): Accept の二重実行** —
    `OnKeyDown` が `Accept != wasAccepted` で `RebuildInstantiation()` を呼び、
    さらに `TextEditsRequested` → `ApplyEdits` でも呼んでいた
    - 修正: 適用は `TextEditsRequested` の 1 経路のみに統一
  - **★ 原因 4 (webview): 行の `mousedown` がボタンの `click` を潰していた** —
    行 (stack) を `mousedown` で購読していたため、**accept ボタンを押すと
    先に select が送信 → サーバが新しいツリーを返す → 押していたボタン要素が破棄され、
    その `click` が発火しない**。結果「accept しても何も起きない」
    - 修正: 行を **`click`** で購読。ボタン側は `stopPropagation()` で行への伝播を止める
  - **★ 原因 5 (webview): クリック後にフォーカスがボタンへ残る** —
    ボタンをクリックするとフォーカスがボタンに移り、以降の Enter / Space が
    **フォーカス中のボタンの再クリック**として消費され、サーバへ届かなかった
    - 修正: ボタンの click ハンドラで `document.body.focus()` を呼び、キーボードの持ち主を body に戻す
  - **回帰テスト (新規 7 件)**
    | テスト | 内容 |
    |---|---|
    | `UiControllerRoundTripTests` (4) | キーごとに**新しいツリーが返る**こと / accept で接続が変わること / close は tree=null / style・state の直列化 |
    | `WebviewScriptTests` (3) | `mousedown` を使わない / ボタンが `stopPropagation` する / クリック後に `body.focus()` する |
    - `UiControllerRoundTripTests` が**まさに原因 1 を固定**する
      (「イベント後にツリーが変わること」を検証。再描画を忘れたホストはこれで落ちる)
  - **Next (実機確認)**: VS Code は Reload Window のみ (publish 済み)。デスクトップは再ビルドして起動
    (1) VS Code: AutoConnect で ↑↓ で選択が動く / ←・Space で accept して行が変わる / Enter で適用
    (2) デスクトップ: 同じ操作が効く / Apply でインスタンスが書き換わる / Esc で閉じる
  - **教訓**: 「UI を記述する」方式では、**イベント後にツリーを描き直す**のがレンダラの唯一の仕事。
    `Handle()` が再描画しないホストは必ず無反応になる

- **VS Code で AutoConnect を開くと `opening the form failed` → 修正完了**
  (ビルド 0 errors、テスト **335 合格 / 0 失敗**、sv-tests **1028 合格 / 0 失敗**)
  - ユーザ報告: `vscodeでautoConnectを開こうとすると以下のエラーがでます
    SystemVerilog LSP: opening the form failed (see the log).`
  - **★ 原因 1 (主因): 同梱サーバが古かった** — 拡張は
    `RtlEditorVscodeExtension/server/` の**同梱バイナリ**を使う。前回の作業で
    **ビルドを `-p:BaseOutputPath=obj/tmpbuild/` で行っていた**ため `bin/Debug` も
    同梱 `server/` も更新されず、`rtl/ui/open` を知らないサーバが
    **`Method not found`** を返していた。ソースは正しいので単体テストでは検出できない
    | 実測 (DLL の UTF-16 文字列走査) | `rtl/ui/open` |
    |---|---|
    | `RtlEditorVscodeExtension/server/` (修正前) | **False** |
    | `SystemVerilogLanguageServer/bin/Debug/` (修正前) | **False** (15:39 のまま) |
    | `server/` (publish 後) | **True** |
    - **対処**: `dotnet publish ... -c Release -o RtlEditorVscodeExtension/server` を実行
  - **★ 原因 2: `client.notify` が存在しない API だった** — `RawLspClient` は
    通知に **`send`** を使う (`notify` は無い)。`closeSession` が
    `client.notify(...)` を呼んで **TypeError** になっていた
    - `uiView.js` / `messageView.js` の 3 箇所を `client.send` に修正
  - **★ 副次発見: `ModuleInstantiation.CreateString` の改行コード混在** —
    `" (\r\n"` だけ `\r\n` で、他の行はすべて `\n`。生成テキストが
    **CRLF/LF 混在**のままユーザーの文書に書き込まれていた
    (同梱サーバでの end-to-end 実測で検出)
    - `sb.Append(" (\n")` に統一
  - **回帰テスト新設 `BundledServerUiTests`** — **同梱サーバを stdio 起動**し、
    VS Code と同じ URI 形式 (`file:///c%3A/...`) で
    `initialize` → `didOpen` → `rtl/ui/open` → キー 3 回 + `Enter` → `rtl/ui/open(messages)`
    を実測。`rtl/ui/open` がエラーを返したら
    「**is the bundled server up to date? run update-server.bat**」と出す
    - **「ソースは正しいが同梱物が古い」を検出できる唯一のテスト**
    - 併せて生成テキストに `\r\n` が無いことも assert
  - **回帰テスト追加 `WebviewScriptTests.Webviews_UseTheClientSendApiForNotifications`** —
    `client.notify(` が再混入したら落ちる
  - **罠 (記録)**: このプロジェクトでは DLL ロック回避のため
    `-p:BaseOutputPath=obj/tmpbuild/` を常用しているが、**その出力は
    `bin/Debug` でも同梱 `server/` でもない**。同梱サーバを使う機能を触ったら
    **必ず `update-server.bat` (または `dotnet publish -o .../server`)** を実行する
  - **Next (実機確認)**: VS Code を**完全に終了**してから
    `RtlEditorVscodeExtension/update-server.bat` を実行 → Reload Window →
    (1) AutoConnect が開き、↑↓←→/Enter/Esc で操作でき Apply で書き換わること
    (2) Messages ペインが表示され、並び・グリフ・スコープ切替・クリックジャンプが動くこと
    (3) デスクトップで AutoConnect が従来どおり動くこと

- **サーバ記述 UI (`rtl/ui/*`) を実装し、AutoConnect と Messages を JS から C# へ移行 → 完了**
  (ビルド 0 errors、テスト **332 合格 / 0 失敗**、sv-tests **1028 合格 / 0 失敗**)
  - ユーザ要求: `C#側でUIパーツをobjectとして組み立ててjsに渡して同じように右ペインに表示して操作する
    ような実装にすることは可能？ C#でbuttonやLabelを組み立てて、それぞれにイベントハンドラを書き、
    jsに渡す構造にすることでC#のUIを書くのと同じような実装を実現できないか` → Phase 1〜7 を実装
  - **詳細設計と実測は `memory/ui_architecture.md` に記載** (本ファイルは要約)
  - **★ 結論: 可能**。webview は別プロセスなので C# オブジェクトは渡せないが、
    「UI ツリーを JSON で記述し、ハンドラは ID で参照し、イベントは ID + kind で往復する」
    形にすれば実質 C# で UI を書ける。ハンドラは状態を書き換えて新しいツリーを返す (reducer 方式)
  - **Phase 1: `SystemVerilogCore/Ui/` を新設** (UI フリー)
    | ファイル | 内容 |
    |---|---|
    | `UiNode.cs` | `UiStack` / `UiText` / `UiButton` / `UiDivider` + `UiStyle` / `UiState` / `UiTextKind`。`JsonPolymorphic` で `type` 判別子 |
    | `UiEvent.cs` | `{ PanelId, NodeId, Kind, Key, Value }` |
    | `UiActionResult.cs` | `{ Tree, HostActions }` + `HostAction` (applyTextEdits / closePanel / showMessage / reveal) + `HostTextEdit` + `IUiController` |
    | `CamelCaseEnumConverter.cs` | enum を camelCase 文字列で直列化 (他 DTO と揃える) |
    - **スタイルは意味トークン** (`primary` / `muted` / `error` ...)。生 CSS は送らない
      (テーマ追従が壊れ、マークアップがデータ層に漏れる)
  - **Phase 2: `AutoConnectFormController` (Core)** — 旧 `autoConnectView.js` のドメイン判断を移設
    | 旧 JS | 移設先 |
    |---|---|
    | `stateOf()` (kept / accepted / rejected / empty) | `StateOf` |
    | `acceptRow()` の `candidates[0]` 選択 | `Accept` |
    | `keepsExisting()` (式接続の保持) | `Accept` + `Port.KeepsExistingConnection` |
    | `results[]` / `selected` / `applied` | コントローラのフィールド |
    | `apply()` の `selections` 組み立て | `Apply` |
    | ↑↓←→/Enter/Esc のキーボードモデル | `HandleKey` |
    - `AutoConnectBuilder.TryGetInstantiationRange` を新設 (両ホストが同じ範囲を使う)
  - **Phase 3: `rtl/ui/open` / `rtl/ui/event` / `rtl/ui/close`** (`LspHandler.Ui.cs`)
    - `_uiSessions` (`panelId` → `IUiController`)。`closePanel` を返した時点で破棄
    - 未知の `panelId` へのイベントは **`closePanel` + `showMessage` を返す** (死んだフォームを残さない)
    - AutoConnect は **イベントごとにインスタンスを再解決** (編集中に別インスタンスを書き換えない)
  - **Phase 4: `uiRenderer.js`** (汎用レンダラ、語彙のみ) + `uiView.js` (配管のみ)
    - **`innerHTML` を使わず `createElement` + `textContent`** に変更
      (旧 `render()` は文字列連結で、ポート名がマークアップとして解釈され得た)
  - **Phase 5: `autoConnectView.js` (540 行) を削除**
  - **Phase 6: デスクトップも同じツリーで描く** — `Views/UiTreeRenderer.cs` (Avalonia) を新設し、
    `AutoConnectWindow` を「コントローラ + レンダラを繋ぐだけ」に書き換え
    - 旧シグネチャ `(ModuleInstantiation, BuildingBlock)` → **`(ParsedDocument, CodeDocument)`**
    - キー入力はそのまま `UiEvent` へ転送 (キーボードモデルはコントローラのもの)
    - **これで「1 つの UI 定義を 2 つのホストが描く」が成立**
  - **Phase 7: Messages ペインも同じ方式へ** — `MessageListController` を新設
    | 旧 JS | 移設先 |
    |---|---|
    | severity → アイコン / 色の表 | `SeverityGlyph` / `SeverityTextKind` |
    | 並び順 (severity → file → line) | `Build` |
    | 「current file」の絞り込み | `LspHandler.CollectMessageEntries` |
    | severity 別の件数集計 | `BuildCounts` |
    | `canonicalKey` (URI 表記ゆれ吸収) | **不要になった** (サーバが正規化済み `Id` を返す) |
    - `extension.js` の `publishDiagnostics` から Message view への転送を削除
  - **テスト (新規 48 件)**
    | クラス | 件数 | 内容 |
    |---|---|---|
    | `AutoConnectFormControllerTests` | 17 | 選択移動 / accept / reject / apply / 式接続の保持 / 未知イベント耐性 / 直列化 |
    | `UiProtocolTests` | 7 | open → event → apply → close の往復、未知パネル、空フォーム |
    | `MessageListControllerTests` | 10 | 並び順 / グリフ / 件数 / スコープ切替 / reveal |
    | `WebviewScriptTests` | 14 | 括弧バランス / `innerHTML` 不使用 / 語彙一致 / ドメイン規則の再混入検出 |
  - **Next (実機確認)**: VS Code で Reload Window 後、
    (1) AutoConnect が従来どおり ↑↓←→/Enter/Esc で操作でき Apply で書き換わること
    (2) Messages ペインの並び・グリフ・スコープ切替・クリックジャンプが従来どおりであること
    (3) デスクトップで AutoConnect が従来どおり動くこと。
    **publish 更新が必要** (`update-server.bat`、VS Code 終了後)
  - **互換のため残置**: `rtl/autoConnect` / `rtl/autoConnectApply` と `AutoConnectTests`。
    削除する場合は同テストも削除する
  - **レンダラの語彙を増やすときは 4 か所を同時に直す**:
    `UiNode.cs` / `uiRenderer.js` / `UiTreeRenderer.cs` / `WebviewScriptTests`

- **module instance のアイコンが RtlEditor と違う (VerilogFile と同じアイコンになるべき) → 修正完了** (ビルド 0 errors、テスト 283 + sv-tests 1028 合格)
  - ユーザ報告: `module instanceのアイコンがRtlEditorのものと違います。module instanceもVerilogFileと同じアイコンになるべきです。`
  - **RtlEditor 側の実装 (実測)**: `VerilogModuleInstanceNode.UpdateVisual()` が
    `Image = VerilogFileNode.GetIcon(VerilogModuleInstance)`、`InterfaceInstanceNode` も
    `Image = VerilogFileNode.GetIcon(VerilogFile)` を呼ぶ。つまり **インスタンスは「インスタンス先の
    ソースファイル」の document アイコン** (`SystemVerilog` なら systemVerilogDocument.svg /
    そうでなければ verilogDocument.svg) で描かれ、**module / interface 専用のアイコンは無い**
  - **LSP 側の実装 (誤り)**: `InMemorySystemVerilogCore.ResolveTreeNodeIcon` が
    `ModuleInstance => "module"` / `InterfaceInstance => "interface"` を返していたため、
    VS Code の RTL Hierarchy だけ `icons/module.svg` / `icons/interface.svg` という
    **エディタに存在しない専用グリフ**になっていた
  - **修正1 (`Server/InMemorySystemVerilogCore.cs`)**: `ResolveTreeNodeIcon` を
    `ImportedPackage => "package"` / `Header => "header"` / **それ以外 (module instance /
    interface instance / file) => `ResolveDocumentIconName(node.RelativePath)`** に変更。
    インスタンスの `RelativePath` は `instanced.File.FileRelativePath` (= インスタンス先ソース) なので、
    ファイルノードと**同じ拡張子判定**を通る
  - **修正2 (同)**: `internal static string ResolveDocumentIconName(string? relativePath)` を新設
    (`.sv` / `.svh` / `.v` / `.vh` → systemverilog-document / verilog-header-document /
    verilog-document / verilog-header-document、他は `file`)。**フォルダ/ファイル一覧と共有**することで
    インスタンスとその宣言ファイルのアイコンが構造的にずれない
  - **修正3 (`Server/LspHandler.cs` `BuildFileNodes`)**: ファイルノードの `iconName` の
    switch を `InMemoryFile.ResolveDocumentIconName(path)` 呼び出しに置換 (規則の二重管理を解消)。
    インスタンスノードのフォールバック `child.Icon ?? "module"` を `?? "file"` に変更
    (descriptor は常に答えるので既定値は将来の保険)
  - **クライアント (`RtlEditorVscodeExtension/hierarchy.js`)**: `ICON_NAMES` から
    `module` / `interface` を削除 (もう送られない名前)。`ICON_FALLBACKS` には**旧サーバ向けに残置**
    (codicon で描けるようにするため)。色表コメントからも該当 2 行を削除
  - **ドキュメント**: `RtlHierarchy.cs` の `Icon` doc (2 箇所) と `LspHandler.BuildFileNodes` の
    コメントを「インスタンスは宣言ファイルの document アイコン」に更新
  - **テスト更新 (`StandardLspFeatureTests`)**:
    - `HierarchyNodes_CarryPresentationMetadata`: インスタンスの icon 期待値を
      `"module"` → `"systemverilog-document"` (leaf.sv 由来) に変更
    - `HierarchyInstanceIcons_ReflectTheInstantiatedKind` →
      **`HierarchyInstanceIcons_MatchTheDeclaringFile`** に改名・書き換え。
      `leaf.v` の module は `verilog-document`、`bus_if.sv` の interface は
      `systemverilog-document` を返すことを assert (拡張子で決まることの検証)
    - **`InstanceIcon_IsTheSameAsTheDeclaringFileNode`** を新設。`leaf.sv` の
      **ファイルノードの icon** と、`top.sv` を展開したときの **インスタンスノードの icon** が
      **完全一致**することを assert (今回の報告そのものの回帰ガード)
  - **検証**: `dotnet build SystemVerilogLanguageServer.csproj` 0 errors /
    `dotnet test --filter "FullyQualifiedName!~ParseSvTestFile&FullyQualifiedName!~Debug"` **283 合格 / 0 失敗** /
    `--filter FullyQualifiedName~ParseSvTestFile` **1028 合格 / 0 失敗**
  - Next: VS Code で Reload Window 後、RTL Hierarchy の module instance が
    **その module を宣言しているファイルと同じアイコン** (`.sv` なら teal の document、
    `.v` なら青の document) になること、`interface` も同様であることを確認。
    **publish 更新が必要** (`update-server.bat`)
  - メモ: `icons/module*.svg` / `icons/interface*.svg` (バッジ変種含む) は
    `BadgeIconGenerator.BadgeableIcons` に残っているため**アセットは削除しない**
    (生成器とテスト `EveryBadgeableIconHasAVariantForEveryBadge` の整合を保つ)。
    使われなくなったのはサーバが名前を返さなくなったことだけ

  ---

- **同梱サーバの publish 更新 + 実測: Avalonia 依存が消え 100.7 MB → 2.3 MB** (publish 成功、`--selftest` 正常)
  - 背景: Stage S で `SystemVerilogLanguageServer` から plugin / CodeEditor2 への参照を削除したため、
    **同梱サーバに Avalonia / SkiaSharp が入らなくなった**。publish して実測した
  - **実測 (`dotnet publish ... -o RtlEditorVscodeExtension/server`)**
    | 計測 | 以前 | 現在 |
    |---|---|---|
    | ファイル数 | 147〜148 | **10** |
    | サイズ | 100.7 MB | **2.3 MB** |
    | UI アセンブリ (Avalonia / SkiaSharp / AvaloniaEdit / CodeEditor2 / AjkAvaloniaLibs) | 含む | **なし** |
    - 残る DLL: `SystemVerilogCore` / `SystemVerilogLanguageServer` / `System.Text.Json` / `System.Text.Encodings.Web` /
      `System.IO.Pipelines` / `YamlDotNet` のみ
  - **`--selftest` 正常**: capabilities (legend 14 token types) / definition / documentSymbol すべて応答
  - **検証**: `dotnet build RtlEditor2.sln` **0 errors** (警告 359) / `dotnet test` **1310 合格 / 0 失敗**
  - **★ 副次効果**: 以前 `server/` が 150 MB を超えると **VS Code の拡張開発ホストが exit code 134 で落ちる**
    問題があった (`memory/vscode_extension_debugging.md`)。**2.3 MB になったのでこの制約は実質消滅**した。
    `bundle-server.js` の prune は引き続き有効だが、**サイズ起因の起動失敗は今後起きない**
  - **Next (実機確認)**: VS Code を Reload Window し、hover / 補完 / 階層 / snippet / autoConnect /
    simulation setup が従来どおり動くこと。`server/` は `.gitignore` 対象のためコミット対象外

  ---

- **Stage T 完了: プロジェクト設定は `.setup.yaml` が本命 (T-6 完了: solution からの重複を除去)**
  - ユーザ指示 (T-6): `続けて` (T-3 で `\`.setup.yamlを本命にして\`` の仕上げ)
  - **★ T-6 完了: `.setup.yaml` を持つ設定は solution ファイルに書かない** (ビルド 0 errors、テスト **1310 合格 / 0 失敗**)
    | 変更 (`CodeEditor2.Data.Project.Setup` コンストラクタ) | 内容 |
    |---|---|
    | `.setup.yaml` を持つ property | **solution の JSON に書かない** (`IVerilogSetupFileSettings` を実装しているものは `continue`) |
    | それ以外の property | 従来どおり solution に書く (他プラグインの独自設定が保存先を失わない) |
    - **理由**: 同じ値を 2 つのファイルに書くと必ずドリフトする。`.setup.yaml` はソースの隣にあり、**checkout が持ち歩き**、**solution ファイルを持たない VS Code ホストも読む**ので、こちらを正とする
    - **復元経路は成立している**: `Solution.LoadSetup` → `Project.CreateAsync(setup)` → `initProjectAsync` → **`project.LoadSetupFile()`**。JSON に設定が無くても `.setup.yaml` から入る
  - **★ 実測: solution の JSON 経路を完全には消せない**
    | 用途 | 判断 |
    |---|---|
    | `Name` / `RootPath` / `LocalFileCasheEnable` / `LocalFileCashePath` | **必要** (プロジェクトの一覧と所在。`.setup.yaml` は「その場所に何があるか」しか言わない) |
    | `ProjectProperties` の辞書 | **必要** (他プラグインの設定。`IVerilogSetupFileSettings` を持たない property はここが唯一の保存先) |
    | Verilog 設定 | **`.setup.yaml` のみ** (T-6 で除去) |
  - **コミット**: CodeEditor2 `c37bb6f` / メイン (submodule pointer + state.md)
  - **Stage T の総括**
    | 段 | 内容 | 状態 |
    |---|---|---|
    | T-1 | `.setup.yaml` の読み込み (LSP) | 完了 |
    | T-2 | plugin が section を登録できる機構 | 完了 |
    | T-3 | `.setup.yaml` を本命に (editor も読み書き) | 完了 |
    | T-4 | 変更監視 (両ホスト) | 完了 |
    | T-5 | plugin section の実装 | **対象なし** (Icarus / Vivado に `ProjectProperty` が無い) |
    | T-6 | solution からの重複除去 | 完了 |
  - **Next**
    | 項目 | 内容 |
    |---|---|
    | 実機確認 | editor で `.setup.yaml` を編集 → 設定反映 / VS Code で同ファイルを編集 → 診断更新 |
    | 実機確認 | solution を保存 → `.setup.yaml` が書かれ、JSON に Verilog 設定が入らないこと |
    | 同梱サーバ | `RtlEditorVscodeExtension/update-server.bat` で publish 更新 (VS Code 終了後) |

  ---

- **ビルド不能の修復: `SystemVerilogCore` のプロジェクト参照パスが 1 階層深すぎた** (ビルド 0 errors、テスト **1310 合格 / 0 失敗**)
  - 報告されたエラー: `プロジェクト 'D:\Document\RtlEditor2\SystemVerilogCore\SystemVerilogCore\SystemVerilogCore.csproj' が見つかりません`
  - **原因 (実測)**: `CodeEditor2IcarusVerilogPlugin.csproj` L39 と `CodeEditor2VivadoPlugin.csproj` L43 が
    `..\..\SystemVerilogCore\SystemVerilogCore\SystemVerilogCore.csproj` を参照していた (**`SystemVerilogCore` が 1 つ多い**)。
    正しくは `..\..\SystemVerilogCore\SystemVerilogCore.csproj`
    | 計測 | 結果 |
    |---|---|
    | 誤ったパスを参照する `.csproj` | **2 件** (Icarus / Vivado) |
    | 正しいパスを参照する `.csproj` | 4 件 (CodeEditor2 / CodeEditor2VerilogPlugin / SystemVerilogLanguageServer / Tests) |
    | `SystemVerilogCore/SystemVerilogCore/` | **空ディレクトリ** (`git status --ignored` で `!!`) — 過去の作業で残った複製の痕跡。削除済み |
  - **★ 同時に修復した別のビルドエラー**: `CodeEditor2MarkdownPlugin/Data/MarkdownFile.cs`
    - `CreateNode()` を override していたが、**そのメソッドはデータ層から削除済み** (UI 型を名指ししないため) → `CS0115`
    - `NavigatePanelNode` プロパティも削除済み → `CS0103`
    - 対処: `CreateNode()` を削除し、`Plugin.Register()` で `NavigateNodeFactory.Register<Data.MarkdownFile>` を呼ぶ。
      `StartAsyncPreviewUpdate` は `NavigateNodeFactory.GetNode(this)` でノードを引く形に
  - **コミット**: CodeEditor2IcarusVerilogPlugin `d873819` / CodeEditor2VivadoPlugin `f29acbf` / メイン (submodule pointer + state.md)
  - **教訓**: サブモジュール境界のパスは**相対階層を数え間違えやすい**。`dotnet build RtlEditor2.sln` は
    サブモジュール内の `.csproj` も解決するので、**ソリューション全体でビルドして初めて出る**。
    個別プロジェクトのビルドだけでは検出できない

  ---

- **Stage T: プロジェクト設定を `.setup.yaml` に書き出す仕様へ (T-4 完了: 変更監視)**
  - ユーザ指示 (T-4): `進めて`
  - **★ T-4 完了: `.setup.yaml` の変更を両ホストで拾う** (ビルド 0 errors、テスト **1310 合格 / 0 失敗**)
    | ホスト | 変更 | 内容 |
    |---|---|---|
    | **LSP** | `LspHandler.HandleDidChangeWatchedFiles` | `TouchesSetupFile` で URI が `.setup.yaml` かを判定し、該当時だけ `ReloadSetupFiles()` |
    | | `LspHandler.ReloadSetupFiles` | 全プロジェクトの `ReloadSetupFile()` → **開いている文書だけ** `Rebuild()` + `PushDiagnostics`。他は触ったときに遅延 re-parse (rescan の既存方針に合わせる) |
    | | `InMemoryProject.ReloadSetupFile` | root の `.setup.yaml` を settings へ読み直す |
    | **editor** | `Project.FileChanged` | `IsSetupFilePath` なら `LoadSetupFile()` して return (source file の `PostStatusCheck` には渡さない) |
    - **settings 変更だけを特別扱いする理由**: 設定は severities / system task 表 / 注釈語を決めるので、**古い値で parse した結果は stale**。ソースファイルの変更 (内容の再読込) とは別の処理が要る
    - **開いている文書だけ re-parse する理由**: それ以外は触られたときに遅延 parse される (rescan の既存方針)。全ファイルを re-parse すると大きいワークスペースで固まる
  - **回帰テスト追加** (`SetupFileTests`, 10 件に)
    | テスト | 内容 |
    |---|---|
    | `WatchedSetupFileChange_ReloadsTheSettings` | `.setup.yaml` の変更通知で値が更新される |
    | `WatchedSourceFileChange_DoesNotReloadTheSettings` | **ソースファイル**の変更通知では設定を読み直さない (無関係な編集で全 re-parse しない) |
  - **T-5 (plugin section) は対象なしと判明**: `CodeEditor2IcarusVerilogPlugin` / `CodeEditor2VivadoPlugin` に `ProjectProperty` が**存在しない** (実測)。`ExternalLibraries` は `.libraries.yaml` で別管理されており `.setup.yaml` の section には向かない。**section 機構は用意済みで、必要になった plugin が `VerilogSetupSections.Register` を呼ぶだけ**
  - **コミット**: SystemVerilogLanguageServer `8e7d0f5` / CodeEditor2 `3835d16` / メイン (submodule pointer + state.md)
  - **Next (T-6 以降・未着手)**
    | 段 | 内容 |
    |---|---|
    | **T-6** | `Solution` の JSON 経路を縮小 (履歴 / プロジェクト一覧のみにし、設定は `.setup.yaml` だけにする) |
    | **実機確認** | editor で `.setup.yaml` を編集 → 設定が反映されること / VS Code で同ファイルを編集 → 診断が更新されること |

  ---

- **Stage T (T-3): プロジェクト設定を `.setup.yaml` に書き出す仕様へ (`.setup.yaml` を本命に)**
  - ユーザ指示 (T-3): `すすめて` / `.setup.yamlを本命にして`
  - **★ T-3 完了: `.setup.yaml` を settings の本命の形式に** (ビルド 0 errors、テスト **1308 合格 / 0 失敗**)
    | 変更 | 内容 |
    |---|---|
    | **新契約 `SystemVerilogCore.Projects.IVerilogSetupFileSettings`** | `LoadSetupFile(rootPath, out err)` / `SaveSetupFile(rootPath, out err)` / `ToSetupYaml()`。**ファイル形式の契約**で、editor の solution ファイル形式 (`IVerilogSerializableProjectSettings`) とは別 |
    | `VerilogProjectSettings` が実装 | `SaveSetupFile` は **LF + BOM なし**で書く (コミット・diff される前提のため) |
    | `CodeEditor2.Data.Project.SaveSetupFiles()` (static) | 全プロジェクトの `.setup.yaml` を書く。root 不明 / 存在しないプロジェクトは skip |
    | `CodeEditor2.Data.Project.LoadSetupFile()` | 自分の root の `.setup.yaml` を settings へ読む |
    | `initProjectAsync` | **最初の parse の前に** `project.LoadSetupFile()`。solution の値よりファイルを優先 (checkout が持ち歩くのはファイルのため) |
    | `Solution.SaveSetup` | JSON を書いた後に `Project.SaveSetupFiles()`。**solution と `.setup.yaml` が乖離しない** |
    | `pluginVerilog.ProjectProperty` | `IVerilogSetupFileSettings` を実装し core へ委譲 |
    - **なぜ 2 つの契約を併存させたか**: editor は solution ファイル (`.sln.json`) を所有し履歴も持つ。LSP は solution ファイルを持たず、workspace root が唯一の置き場所。**両方を書く**ことで「editor で開いても VS Code で開いても同じ設定で parse される」を保証する
  - **回帰テスト追加** (`SetupFileTests`, 8 件に): `SaveSetupFile_WritesAFileThatLoadsBack` — 書いたファイルを読み戻して値が一致
  - **コミット**: SystemVerilogCore `8567763` / CodeEditor2 `ccc6cc3` / CodeEditor2VerilogPlugin `88f6545` / メイン (submodule pointer + state.md)
  - **Next (T-4 以降・未着手)**
    | 段 | 内容 |
    |---|---|
    | **T-4** | `.setup.yaml` の変更監視 (保存で再読込)。LSP は `workspace/didChangeWatchedFiles`、editor は `FileSystemWatcher` |
    | **T-5** | plugin 側の section 実装 (Icarus / Vivado / AI)。`VerilogSetupSections.Register` を各 `Plugin.Register()` から呼ぶ |
    | **T-6** | `Solution` の JSON 経路を縮小 (履歴 / プロジェクト一覧のみにし、設定は `.setup.yaml` だけにする) か要判断 |

  ---

- **Stage T (T-2): プロジェクト設定を `.setup.yaml` に書き出す仕様へ (plugin 拡張可能な section 機構)**
  - ユーザ指示 (T-2): `RtlEditorのSetupがPluginによって増設できるように、setup.yamlも外部から増設できる機構にしたい。rule.yamlの内容は必要ない。`
  - **★ T-2 完了: `.setup.yaml` を section 方式に (plugin が自分の設定を追加できる)** (ビルド 0 errors、テスト **1307 合格 / 0 失敗**)
    | 新規 (`SystemVerilogCore/Verilog/VerilogSetupSection.cs`) | 内容 |
    |---|---|
    | `IVerilogSetupSection` | `ID` / `Load(yaml)` / `Save()`。**section が自分の本文と型を所有する**ので core は設定の型を知らない |
    | `VerilogSetupSections.Register/Unregister/Clear/All` | plugin の登録口。同じ id は置換 (reload で重複しない) |
    - **ファイル形式** (map of section id → body):
      ```yaml
      Verilog:
        compileOption: "-g2012"
      MyPlugin:
        someOption: 1
      ```
    - `VerilogProjectSettings.ApplySetupYaml(yaml, out error)` / `ToSetupYaml()` をインスタンスメソッドに
      - **core 自身の section は `this` に適用**し、他は registry の section へ渡す。**settings オブジェクト間で値が混ざらない** (当初 `VerilogSetupSections` に core の section を登録したため、2 つ目の `VerilogProjectSettings` を作ると 1 つ目の登録が上書きされ、テストが `Actual: ""` で落ちた)
    - `ParseSetupSections` は **YamlStream (RepresentationModel)** で map を読み、各 body を再シリアライズして section へ渡す (core が型を知らないため)
    - 未知の section id / 未知キーは**無視** (新しいビルドが書いたファイルを旧ビルドが拒否しない)
    - **`rule.yaml` の内容は載せない** (ユーザ指示)。`VerilogProjectSettingsSetup` は `CompileOption` のみのまま
  - **★ 罠: section id に `Name` (フォルダ名) を使っていた** — `InMemoryProject.Settings` が `ID = Name` にしていたため、`.setup.yaml` のキーが `Verilog` にならず読み込みが空振りした。**checkout ごとに変わる値は id に使えない** → `ID = "Verilog"` 固定に修正
  - **回帰テスト** (`SetupFileTests`, 7 件): 読み込み / 既定値 / 壊れた YAML / ラウンドトリップ / 未知キー / **未知 section** / **plugin section が core section と並んで適用される**
  - **コミット**: SystemVerilogCore `816b1b1` / SystemVerilogLanguageServer `4783e09` / メイン (submodule pointer + state.md)
  - **Next (T-3 以降・未着手)**
    | 段 | 内容 |
    |---|---|
    | **T-3** | editor 側の `ProjectProperty.Setup` を `.setup.yaml` に置き換える (`Solution` の JSON 経路と併存か置換か要判断) |
    | **T-4** | plugin 側の section 実装 (Icarus / Vivado / AI など) と `.setup.yaml` の変更監視 |

  ---

- **Stage T (T-1): プロジェクト設定を `.setup.yaml` に書き出す仕様へ**
  - ユーザ指示: `Setupを".setup.yaml"に書き出す仕様に変更していきたい。
    まずはLSP側でworkspace rootに置かれた.setup.yamlを読んで保持値に反映する、機構を作りたい`
  - **★ T-1 完了: `.setup.yaml` の読み書きを `VerilogProjectSettings` に実装** (ビルド 0 errors、テスト **1305 合格 / 0 失敗**)
    | 追加 (SystemVerilogCore/Verilog/VerilogProjectSettings.cs) | 内容 |
    |---|---|
    | `SetupFileName` (const) | `".setup.yaml"`。先頭のドットで一覧の邪魔をせず、二重拡張子で「設定である / YAML である」を示す |
    | `LoadSetupFile(rootPath, out errorMessage)` | `<root>/.setup.yaml` を読み `ApplySetup` で反映。**ファイル無しは false (正常)** |
    | `ParseSetupYaml(yamlText, out errorMessage)` | YAML 本体の解析。**壊れた YAML は null を返し設定を変更しない** (半分だけ適用するより既定値の方がまし) |
    | `ToSetupYaml()` | 書き出し用の YAML 本文 (ラウンドトリップ可能) |
    - 形式: **camelCase** (`compileOption:`) + `IgnoreUnmatchedProperties` — 新しいビルドが書いた未知キーを旧ビルドが拒否しないため
  - **LSP 側の配線** (`InMemoryProject.SetPluginRootPath`)
    - `_setupLoaded` フラグを新設し、**最初に判明した root** から 1 回だけ読む (2 つ目のワークスペースフォルダが 1 つ目の設定を上書きしない)
    - **罠**: 当初 `WorkspaceRoots.Count == 0` で「最初の root か」を判定したが、**呼び出し元 (`LoadWorkspaceFiles`) が先に root を追加する**ため常に false になり読み込まれなかった。フラグに変更して解決
    - 壊れたファイルは `Console.Error` に出す (このホストの `IVerilogDiagnosticLog` は null のため)
  - **回帰テスト新設** (`SystemVerilogLanguageServer.Tests/SetupFileTests.cs`, 5 件)
    | テスト | 内容 |
    |---|---|
    | `SetupFile_IsReadIntoTheProjectSettings` | `compileOption: "-g2012 -Wall"` が `Settings.CompileOption` に入る |
    | `WithoutSetupFile_SettingsKeepTheirDefaults` | ファイル無しは既定値のまま |
    | `MalformedSetupFile_LeavesTheDefaults` | 壊れた YAML でも例外にせず既定値のまま |
    | `SetupYaml_RoundTrips` | `ToSetupYaml` → `ParseSetupYaml` で値が一致 |
    | `UnknownKeys_AreIgnored` | 未知キーがあっても既知キーは反映 |
  - **コミット**: SystemVerilogCore `ff5f6c3` / SystemVerilogLanguageServer `f8f12d8` / メイン (submodule pointer + state.md)
  - **Next (T-2 以降・未着手)**
    | 段 | 内容 |
    |---|---|
    | **T-2** | `VerilogProjectSettingsSetup` を `.setup.yaml` の形に拡張 (現状は `ID` / `CompileOption` のみ。ルール severity・注釈語・ライブラリパス等を載せるか要判断) |
    | **T-3** | editor 側の `ProjectProperty.Setup` を `.setup.yaml` に置き換える (`Solution` の JSON 経路を残すか併存か要判断) |
    | **T-4** | `.setup.yaml` の変更監視 (ファイル保存で再読込) |

  ---

- **Stage S 完了: SystemVerilogLanguageServer から pluginVerilog / CodeEditor2 への参照を削除 (S-1〜S-6 完了)**

  ## ★ 最終結果 (実測): LSP は Avalonia / CodeEditor2 / plugin に一切依存しない

  | 計測 | 着手前 | 現在 |
  |---|---|---|
  | LSP の `pluginVerilog.*` 実コード | 5 | **0** |
  | LSP の `CodeEditor2.*` 実コード | 20 | **0** |
  | `SystemVerilogLanguageServer.csproj` の plugin `ProjectReference` | 1 | **0** |
  | LSP のビルド警告 | 710 | **3** |
  | LSP のアセンブリ参照 (実測) | Avalonia / AvaloniaEdit / CodeEditor2 / CodeEditor2VerilogPlugin / AjkAvaloniaLibs を含む | **11 個すべて BCL + SystemVerilogCore** (`RESULT: UI-free`) |

  ### 完了した段
  | 段 | 内容 | コミット |
  |---|---|---|
  | **S-3a** | `SystemTaskCatalog` を新設 (既定表 347 行を移設) | SystemVerilogCore `2f02aeb` / plugin `722e21c` |
  | **S-3b** | `VerilogProjectSettings` を新設し `ProjectProperty` を委譲 (942 → 354 行) | SystemVerilogCore `5c97da8` / plugin `a0c6157` |
  | **S-3c** | `Setup` の値を `VerilogProjectSettingsSetup` へ委譲 | plugin `342d917` |
  | **S-1** | 死んだコード削除 (`CreateDescriptor(CodeEditor2.Data.Item)` 系 **9 メソッド / 317 行**) | SystemVerilogLanguageServer `b5058fc` |
  | **S-2** | `GetTokenLength` の `CodeDocument` キャストを `IVerilogTextDocument` に | 同上 |
  | **S-4** | `InMemoryProject.Settings` を `VerilogProjectSettings` 自前実装に。`GetAutoCompleteTarget` を core へ移設 + `VerilogSnippetCandidate` 新設 | SystemVerilogCore `a5b7804` / LSP `974112c` |
  | **S-5** | `ParserProjectStub` / `PluginProject` / `pluginVerilog.Plugin().Register()` を削除 | LSP `6a3f36c` |
  | **S-6** | csproj から plugin `ProjectReference` を削除 → **Avalonia 非依存を実測で確認** | 同上 |

  ### この過程で解決した設計上の論点
  1. **`Setup` は editor 専用として残し、値の実体だけを core に置いた** — `Solution.ProjectPropertyJsonConverter` が `CodeEditor2.Data.ProjectProperty.Setup` 型でディスパッチするため、基底は外せない
  2. **autocomplete の 4 メンバは「ホストフック」** — `ModuleInstanceCandidateFactory` 等として外出しし、既定実装を core に置いた (editor は上書き、LSP は既定のまま)
  3. **`GetAutoCompleteTarget` は parser の知識** — editor の data 層にあった識別子チェーン走査を `VerilogProjectSettings` へ移設 (LSP が completion を得るのに必須だった)
  4. **ルールスキャンの再入** — `scannedRootPath` をスキャン前に設定しないと、1000 ファイル超のワークスペースで `GetRuleSet` → `EnsureRuleSetsLoaded` が再入して **Stack overflow** (実測: 修正前 -1073741571 / 修正後 1028 合格・4 秒)
  5. **`FileClassifyTests` / `RuleSetTests` の検証方法を契約ベースに** — `project.PluginProject` が無くなったため、item ツリーのノード / `IVerilogProject.Settings` を見る形に変更

  ### 検証
  - `SystemVerilogLanguageServer` / `RtlEditor2.Desktop` 0 errors
  - `dotnet test` **1300 合格 / 0 失敗**
  - `--selftest` 正常 (capabilities / definition / documentSymbol すべて応答)
  - **アセンブリ参照の実測**: `SystemVerilogLanguageServer references 11 assemblies` (System.Collections / Concurrent / Console / Linq / Memory / Net.Primitives / Net.Sockets / Runtime / Text.Json / Threading / **SystemVerilogCore**) → `RESULT: UI-free`

  ### 残り
  | 項目 | 内容 |
  |---|---|
  | `--selftest` の再 publish | `RtlEditorVscodeExtension/update-server.bat` (VS Code 終了後) で同梱サーバを更新 |
  | 実機確認 | VS Code で hover / 補完 / 階層 / snippet / autoConnect / simulation setup |
  | S-3d | `ProjectProperty` の更なる整理 (任意。委譲のみになっており機能上の利得は小さい) |
  | エディタ最終 | `Data.Item` / `NavigateNode` の二重解消 (方針どおり後回し) |

  ---

- **Stage S の記録: S-3c まで完了 (上記 S-1〜S-6 で完了)**
  - ユーザ指示: `SystemVerilogLanguageServerからpluginVerilog, CodeEditor2への参照を削除する検討を進めたい。
    ProjectPropertyに相当する設定はVerilogCore内のProjectごとの設定として持たせられるはず。
    RtlEditor側からはProjectProertyの内容をそこに委譲する形で問題ないはず。`
    → `S-3 SystemVerilogCoreに移します。` / `SetupはSystemVerilogCoreに必要です。
    RtlEditor側のSetupは内部変数自体をSystemVerilogCore内のSetupに実態を委譲します。` / `Dictionaryのままで進めて`
  - **着手前の実測 (推測ではない)**
    | 計測 | 結果 |
    |---|---|
    | LSP の `pluginVerilog.*` 実コード | **5 箇所** (すべて `InMemorySystemVerilogCore.cs` の `InMemoryProject` コンストラクタ = `Plugin().Register()` / `Plugin.StaticID` / `ProjectProperty` 登録) |
    | LSP の `CodeEditor2.*` 実コード | **20 箇所** (うち **10 箇所は死んだコード**) |
    | 死んだコードの実体 | `CreateDescriptor(CodeEditor2.Data.Item)` は**呼び出し元 0**。その配下の `DescribeItem` / `ResolveItemUri` / `CanExpand` / `GetInstantiatingItem` / `ResolveItemIcon` / `ResolveItemBadge` / `ResolveItemIconColor` / `ResolveItemAbsolutePath` も**すべて `CreateDescriptor` からのみ** |
    | 実際に動いている階層経路 | `CreateTreeNodeDescriptor(IVerilogTreeNode)` (L1527) で、既に `SystemVerilogCore` の型だけで完結 |
    | LSP の `CoreBridge.*` | **すべて経緯コメント**。実呼び出し 0 (LSP は `SystemVerilogCore.Parsing.ParseEngine` / `Snippets.SnippetProvider` / `Menus.*` を直接使う) |
    | plugin の `CoreBridge/` | `ParseEngine.cs` (薄い委譲) と `ToolMenuCatalog.cs` の **2 ファイルのみ** |
  - **`ProjectProperty` の内訳 (941 行)**
    | 区分 | 内容 | 移設先 |
    |---|---|---|
    | 名前空間 / Macros / RuleSet / ライブラリスパス | `IVerilogProjectSettings` + `IVerilogParserSettings` に既に契約あり | SystemVerilogCore (S-3b/c) |
    | `SystemTaskParsers` / `SystemFunctions` | **約 350 行のデータ表** (L585-937) | SystemVerilogCore (**S-3a 完了**) |
    | `.rule.yaml` スキャン | `project.RootPath` / `project.GetRelativePath` のみ依存 | SystemVerilogCore (S-3c) |
    | autocomplete 4 メンバ | `EditorSnippets` / `EditorAutoComplete` / `AutoComplete` を参照 | **editor 固有** (残す) |
    | `Setup` (JSON 直列化) / `InitializePropertyForm` | `CodeEditor2.Data.ProjectProperty.Setup` 依存 | SystemVerilogCore (S-3d) / editor |
  - **★ 問題 2 (`Setup`) の実測結果 (ユーザ判断で「SystemVerilogCore に置く」に確定)**
    | 実測 | 結果 |
    |---|---|
    | `ProjectProperty.Setup` の中身 | `ID` (= `Plugin.StaticID`) / `test` (**未参照**) / `CompileOption` (UI のみ) の **3 つだけ** |
    | 名前空間 / Macros / RuleSet の保存 | **されていない** (フィールドは既定値で作られるだけ) |
    | 直列化の仕組み | `Solution.ProjectPropertyJsonConverter` が `ID` で `Global.ProjectPropertyDeserializers[id]` にディスパッチ |
    | ライフサイクル | `Project.CreateSetup` → `Setup(projectProperty)` → `Write` / 復元は `DeserializeSetup` → `Project.CreateAsync(setup)` → `Plugin.projectCreated` → `new ProjectProperty(project, setup)` |
  - **★ S-3a 完了: `SystemTaskCatalog` を新設し、既定表を移設** (ビルド 0 errors、sv-tests 1028 合格)
    | 変更 | 内容 |
    |---|---|
    | `SystemVerilogCore/Verilog/SystemTaskCatalog.cs` (新規, 303 行) | `CreateSystemTaskParsers()` / `CreateSystemFunctions()`。**既定表の単一情報源** |
    | `ProjectProperty.SystemTaskParsers` | `SystemVerilogCore.Verilog.SystemTaskCatalog.CreateSystemTaskParsers()` を返す (型は `Dictionary` のまま) |
    | `ProjectProperty.SystemFunctions` | 同上 (`CreateSystemFunctions()`) |
    | 削除 | リテラル表 **347 行** (`ProjectProperty` 942 → 598 行) |
    - **`Dictionary` のまま公開**: ユーザ指示どおり。ホストが独自エントリを追加できる可変性を維持
    - **改行コードの罠を回避**: 一時ツールで `File.ReadAllBytes` + `'\n'` 分割を使い、`File.ReadAllLines` の CRLF 正規化による全行差分を防いだ
  - **★ 既知の失敗 2 件 (本タスクとは無関係・ユーザの未コミット変更が原因)**
    | 失敗 | 原因 |
    |---|---|
    | `ParserWarningTests.FunctionReferencingOuterSignal_IsReported` | `SystemVerilogCore/Verilog/DataObjectReference.cs` が `AddWarning("...referenced from a function without a port")` → `ApplyRule(word.RuleSet.ExternalFunctionDataObjectIsReferencedWithoutPort)` に変更され、メッセージが `external function dataobject is regerenced without port` になった。テストは旧文字列を期待 |
    | `ParserWarningTests.TaskReferencingOuterSignal_IsReported` | 同上 (task 版) |
    - **切り分け (実測)**: S-3a の変更を `git stash` しても**同じ 2 件が失敗**することを確認 → 本変更は無関係
    - 対応方針: テストの期待文字列を新メッセージに合わせる (別タスク)。`DataObjectReference.cs` / `RuleSet.cs` / `WordPointer.cs` は**ユーザ変更のためコミットから除外**
  - **★ S-3b 完了: `VerilogProjectSettings` を新設し、`ProjectProperty` を委譲へ** (ビルド 0 errors、sv-tests **1028 合格**)
    | 変更 | 内容 |
    |---|---|
    | `SystemVerilogCore/Verilog/VerilogProjectSettings.cs` (新規, 612 行) | `IVerilogProjectSettings` + `IVerilogParserSettings` の具象。名前空間 / Macros / SystemTask 表 / AnnotationCommands / RuleSet + スキャン / ライブラリスパス / `GetInstancedBuildingBlock` / `Setup` / `Write` |
    | ルールスキャンのホスト依存 | `RootPathProvider` (`Func<string?>`) / `RelativePathProvider` (`Func<string,string>`) に外出し。**editor の `Project` を名指ししない** |
    | autocomplete 4 メンバ | `ModuleInstanceCandidateFactory` / `KeywordCandidateFactory` / `KeywordCandidateAppender` / `AutoCompleteTargetResolver` の **フック**として公開。既定は「plain な keyword 候補のみ」なので LSP はコード不要 |
    | `ProjectProperty` (942 → 354 行) | 名前空間 / Macros / 表 / RuleSet / ライブラリスパス / `GetInstancedBuildingBlock` を **core へ委譲**。`Setup` / `InitializePropertyForm` / autocomplete 4 メンバ / `SnippetSetup` は editor に残す |
    | `CompileOption` | core の値を読み書き (永続化対象は core 側) |
    - **★ 踏んだ罠 1: `EnsureRuleSetsLoaded` の再入でスタックオーバーフロー**
      - 当初 `scannedRootPath` をスキャン**完了後**に設定していたため、スキャン中（`RefreshRuleSets` が各ファイルを読む間）に `GetRuleSet` → `EnsureRuleSetsLoaded` が再入し、`sv_tests` (1000 ファイル超) で**無限再帰 → Stack overflow**
      - 修正: `scannedRootPath` をスキャン**前**に設定し、fast path (ロック外の読み取り) を追加。スキャンは best-effort なので途中で失敗しても既定値に戻るだけ
      - **実測**: 修正前は `Stack overflow` (ExitCode -1073741571) / 修正後 **1028 合格・4 秒** (以前は 22 秒。スキャンが 1 回だけになった副次効果)
    - **★ 踏んだ罠 2: `ProjectProperty` の置換範囲が分散していた**
      - ルールセット機構 (L193-444) / ライブラリ・注釈 (L491-496) / 名前空間・表 (L547-601) の **3 ブロックに分散**していたため、1 つの範囲置換では旧定義が残り 17 件の CS0102/CS0111 になった
      - 対処: 一時ツールで「シグネチャ行でメンバーを削除 → 指定位置に委譲ブロックを挿入」する方式に変更
  - **★ S-3c 完了: `ProjectProperty.Setup` の値を core へ委譲** (ビルド 0 errors、sv-tests **1028 合格**)
    | 変更 | 内容 |
    |---|---|
    | `ProjectProperty.Setup` の値 | `VerilogProjectSettingsSetup` (core) を唯一の定義とし、`CompileOption` はそこへ転送 |
    | `Setup.Write` | `JsonSerializer.Serialize(writer, core, typeof(VerilogProjectSettingsSetup), options)` — **保存される形を core が決める**ので設定と直列化が乖離しない |
    | `Setup.ID` | `Plugin.StaticID` 固定 (読み取り専用化)。`Solution.ProjectPropertyJsonConverter` がこの `ID` でデシリアライザを引くため |
    | 削除 | `public string test { get; set; } = "verilogTest";` (**参照元 0 件の死んだフィールド**を実測してから削除) |
    - **基底 `CodeEditor2.Data.ProjectProperty.Setup` は残す**: `Solution.ProjectPropertyJsonConverter` がこの型でディスパッチするため、外すと editor の保存経路が壊れる。**値の実体だけを core に置く**形にした
  - **コミット**: SystemVerilogCore `2f02aeb` (S-3a) `5c97da8` (S-3b) / CodeEditor2VerilogPlugin `722e21c` (S-3a) `a0c6157` (S-3b) `342d917` (S-3c) / メイン (submodule pointer + state.md)
  - **残り (S-3d 以降)**
    | 段 | 内容 |
    |---|---|
    | **S-3d** | `ProjectProperty` を薄いラッパに整理 (委譲のみ残す) |
    | **S-1** | 死んだコード削除 (`CreateDescriptor(Data.Item)` 系 9 メソッド) |
    | **S-2** | `GetTokenLength` の `CodeDocument` キャストを `IVerilogTextDocument` に |
    | **S-4〜S-7** | `InMemoryProject.Settings` 自前実装 → `pluginVerilog.Plugin` / `ProjectProperty` 登録削除 → csproj の ProjectReference 削除 |

- **Stage R: RtlEditor 側から SystemVerilogCore へ接続 (設計完了・実装未着手)**
  - ユーザ指示: `RtlEditor側からの接続を検討したいです。pluginVerilogは現状のSystemVerilogCoreに実装を委譲し、
    中継用のobjectだけ持ちます。pluginVerilogはVerilogFileのItemを保持しますが、
    InstanceはNavigateNodeだけ保持する方法でもいけそうか確認して。検討結果をまとめて報告して`
    → `先に詳細設計を詰めてmemoryに記載して`
  - **詳細設計は `memory/rtleditor_connection_design.md` に記載済み** (本ファイルは要約のみ)
  - **結論 (実測)**
    | 質問 | 回答 |
    |---|---|
    | pluginVerilog が SystemVerilogCore に委譲し中継 object だけ持つ | **可能** |
    | `VerilogFile` の Item は保持し、Instance は NavigateNode だけ保持 | **そのままでは不可**。「instance を `VerilogItem` にする」形なら**可能** |
  - **不可の理由 (実測 3 点)**
    | # | 阻害要因 | 実測した根拠 |
    |---|---|---|
    | a | 階層探索の作業単位が `TextFile` | `ParseTask(string Id, CodeEditor2.Data.TextFile tarfgetTextFile, bool topLevel)` / `parseDownwardAsync` が `verilogFile.Items.ToList()` で `Item` を辿り次階層を enqueue |
    | b | instance の parse 結果は「キーで引く表」の入れ物 | `InstanceTextFile.ParsedDocument` → `source.GetInstancedParsedDocument(_getKey())`。キー計算に `_instanceName` / `_parameterOverrides` とロックが要る |
    | c | エディタで開く対象が `TextFile` | `Controller.CodeEditor.SetTextFileAsync(Data.TextFile?)` / `ParseWorker.Parse(TextFile)` |
    - `NavigateNode` は UI スレッド専用 (`VerilogModuleInstanceNode.UpdateSubNodes` に
      `if (!Dispatcher.UIThread.CheckAccess()) Debugger.Break()` がある) ため、parse ワーカーから触れない
  - **成立する形**: instance を **`VerilogItem`** にする (= LSP と同じ形)。
    `ParseInstanceAsync(text, file, moduleName, overrides, ...)` が既にあるので、
    **「instance を開く」は「ファイル + オーバーライド」で表現できる**。`VerilogFile` は `Item` のまま残す
  - **段階計画 (各段でビルド + 全テスト + コミット)**
    | 段 | 内容 | 規模 | リスク | 前提 |
    |---|---|---|---|---|
    | **R-1** | `NavigatePanelNode` が `VerilogItem` を weak ref で持てるようにする | 小 | 低 | なし |
    | **R-2** | `ParseHierarchy` の階層探索を `VerilogItem` へ。`ParseTask` を新形状に | 中 | 中 | R-1 |
    | **R-3** | `VerilogCommon.Updater` を廃止し `VerilogTreeUpdater` に一本化。`EditorTreeNodeFactory` を作り替え | 中 | 中 | R-2 |
    | **R-4** | `InstanceTextFile` 系 5 型を `Item` 派生から外す | **大** | **高** | R-3 |
    | **R-5** | `SetTextFileAsync` を「`TextFile` + optional instance 選択」に | 中 | 中 | R-4 |
    | **R-6** | `EditorIncludeFileFactory` / `EditorTreeNodeFactory` を削除 | 小 | 低 | R-5 |
  - **推奨**: **R-1 → R-2 を先に実施**。現状の `Item` ツリーを残したまま階層探索の経路だけを寄せられ、
    **R-2 が通れば「instance を Item にしなくても階層が辿れる」ことが実証**されて R-4 の判断材料になる
  - **実装時に判明済みの論点 (設計書 §7)**
    | # | 論点 | 推奨 |
    |---|---|---|
    | 1 | `VerilogFile` を `Item` のまま残すか | **残す** (buffer / dirty / 保存 / 監視はエディタ固有) |
    | 2 | ファイルとツリーノードの橋渡し | **アダプタ** (C# は単一継承のため `TextFile` と `VerilogItem` を併存できない) |
    | 3 | instance parse の契約 | **`IVerilogSourceFile` に加算** (`CreateVerilogInstanceDocumentParser`) |
    | 4 | `ExternalProject` の所在 | **導出** (`InstantiatingItem.Project != file.Project`) |
    | 5 | R-4 を実施するか | **R-2 の結果を見て判断** |
  - **R-2 の呼び出し元 (実測 6 箇所)**: `PostParseAsync` のオーバーロードを 2 つ用意するのが最小
    (`VerilogFileNode` L74 / `NavigatePanelMenu` L107 / `Plugin` L229・L245 は `TextFile` のまま、
    `VerilogModuleInstanceNode` L100 / `InterfaceInstanceNode` L104 / `ImportedPackageNode` L117 は `VerilogItem` へ)
  - **R-4 の実体 (実測)**: `InstanceTextFile` 参照 20 箇所のうち **12 箇所が死んだコード**
    (`RegisterInstanceFile` / `TryGetInstanceTextFile` / `instanceDictionary` / `SetOutDated` の instance 伝搬)。
    着手時にまとめて削除できる
  - **★ R-1 完了: `NavigatePanelNode` が `VerilogItem` を持てるようにした** (ビルド 0 errors、テスト 1314 合格)
    | 変更 | 内容 |
    |---|---|
    | `NavigatePanelNode(VerilogItem item)` | 新コンストラクタ。`VerilogItem.PresentationChanged` を購読 |
    | `NavigatePanelNode.VerilogItem` | weak ref で保持 (`Item` と同じ理由 = 破棄済みサブツリーを引き留めない) |
    | `NavigatePanelNode.IsDataItemGone` | `Item` / `VerilogItem` のどちらでも「消えた」を答えられる |
    | `Dispose` | `VerilogItem` の購読解除を追加 |
    | `OnSelected` | `item.IsDeleted` の判定を `IsDataItemGone` に置換 |
    | `NavigateNodeFactory.RegisterVerilogItem<TItem>` | `where TItem : VerilogItem` の登録口を新設 |
    | `NavigateNodeFactory.GetNode(VerilogItem)` / `Forget(VerilogItem)` | `verilogItemNodes` 辞書 (weak) で管理 |
    | `NavigateNodeFactory.CreateVerilogItem` | 型を辿って登録済み creator を使う。未登録は `NotSupportedException` |
    - **設計の要点**: `Item` と `VerilogItem` は無関係な型 (C# は単一継承) なので、
      ノードは**どちらか一方**を持つ。ファイルは `Item` のまま、instance は `VerilogItem` へ移せる土台ができた
    - **コミット**: CodeEditor2 `c7cdb04`
  - **★ R-2 の土台完了: instance パーサ生成を契約に追加** (ビルド 0 errors、テスト 1314 合格)
    - **新契約 `IVerilogSourceFile.CreateVerilogInstanceDocumentParser(moduleName, parameterOverrides, parseMode, token)`**
      (加算専用。null を返せば「instance parse 不可」で、呼び出し側は素のファイル parse にフォールバック)
    - **実装 4 箇所**
      | ホスト | 実装 |
      |---|---|
      | `VerilogFile` (editor) | `new Parser.VerilogParser(this, moduleName, overrides, mode, token)` |
      | `InstanceTextFile` (editor) | `SourceVerilogFile` へ委譲 (instance wrapper は 1 instance のビューなので引数は通常一致) |
      | `VerilogHeaderFile` (editor) | **null** (ヘッダは parameter override で instance 化されない) |
      | `InMemoryFile` (LSP) | `new SystemVerilogCore.Parsing.VerilogParser(this, _codeDocument, moduleName, overrides, mode)` |
    - **`ParseTask` を拡張**: `(string Id, TextFile tarfgetTextFile, string? buildingBlockName, bool topLevel)`。
      **`buildingBlockName` が非 null なら instance として parse する**、という形にした
      - 当初 `VerilogItem` を直接持たせようとしたが、`VerilogFile` (editor のファイル) は
        `VerilogItem` ではないため成立しない。**「解析対象は常にソースファイル」**に正した
        (instance も「そのファイルを moduleName + overrides で parse する」と表現できる)
    - **コミット**: SystemVerilogCore `394cd46` / CodeEditor2VerilogPlugin `28c5901` / SystemVerilogLanguageServer `73ecb3c`
  - **★ 実装中の実測で順序を訂正: R-3 が R-2 の前提**
    - エディタの `verilogFile.Items` は **`EditorTreeNodeFactory` が作った `Item`** で埋まる
      (`Data/VerilogCommon/Updater.cs` L61-64)
    - `VerilogTreeUpdater.Update(item, factory, ...)` は **`VerilogItem` を要求**し、
      **参照元は LSP のみ** (エディタからは呼ばれていない = 実測)
    - したがって「階層探索だけ `VerilogItem` に寄せる」ことは**できない**。
      `VerilogItem` ツリーが存在しないため、**先にツリー自体を `VerilogItem` にする**必要がある
    - **正しい順序: R-1 → R-3 → R-2 → R-4 → R-5 → R-6** (設計書 §「実装中の実測で判明した訂正」)
  - **★ さらに実測で判明: R-3 も単独では成立しない (R-4 と不可分)**
    - `VerilogCommon.Updater` の呼び出し元は **6 箇所**: `VerilogFile` L827 / `VerilogModuleInstance` L413 /
      `InterfaceInstance` L339 / `ImportedPackage` L285 / `VerilogHeaderFile` L170 / `VerilogHeaderInstance` L482
    - `VerilogTreeUpdater.Update(VerilogItem, factory, ...)` を呼ぶには **`VerilogItem` の実体**が要る。
      `TextFile` は `Item` を継承しているため `VerilogItem` を継承できず、
      **6 箇所すべてにアダプタを用意する**ことになる = **R-4 と同じ規模**
    - → **R-3 と R-4 を 1 つの段 (R-3') に統合**する
  - **R-3' の設計方針 (案 A / 案 B、B を推奨)**
    | 案 | 内容 | 評価 |
    |---|---|---|
    | A | `Item.Items` を**廃止**し、ノードが `VerilogItem` を直接読む | 正しいが `FolderNode` / `FileNode` / `Property` / `FindItems` / `SearchFile` が依存。波及最大 |
    | **B** | `VerilogItem` ツリーを**正**とし、`Item.Items` は**その射影**として維持 | **推奨**。二重管理は残るが UI 側の変更を最小にでき、後から A へ進める |
    - `Item.Items` の利用元 (実測): `NavigateNodeFactory.GetNode(Item)` / `FolderNode.UpdateAsync` /
      `ItemPropertyForm` / `ProjectItemTree` / `VerilogCommon.Updater` / `ParseHierarchy`
  - **★ R-3' (第 1 段) 完了: `VerilogFile` が `VerilogItem` を参照し、その内容を `Item.Items` へ反映** (ビルド 0 errors、テスト 1314 合格)
    - **ユーザ指示 (設計方針・確定)**:
      > `TextFile` は `Item` を継承しているため `VerilogItem` を継承できません。
      > `VerilogFile` は `VerilogItem` への参照を保持。`VerilogItem` の変更を `VerilogFile` 側で update する。
    - **この方針で「アダプタを 6 箇所に作る」必要が消えた**。`VerilogFile` が**参照を持つだけ**なので、
      継承を変えずに「正は `VerilogItem`、`Item.Items` は射影」という形にできる
    - **実装**
      | 変更 | 内容 |
      |---|---|
      | `Project.VerilogTree` (新設) | `VerilogItemProject`。プロジェクトが UI フリーのツリーを 1 つ持つ |
      | `Project.SyncVerilogTree()` (新設) | `Name` / `RootPath` / `Settings` / `ProjectResolver` / `Log` / `IncludeFileFactory` をツリーへ設定 |
      | `Plugin.projectCreated` | `ProjectProperty` 登録の直後に `project.SyncVerilogTree()` を呼ぶ (**配線**) |
      | `VerilogFile.VerilogItem` (新設) | このファイルの `VerilogItemFile`。初回参照時に生成し、`Project.VerilogTree` に登録 |
      | `VerilogFile.MirrorVerilogTreeAsync` (新設) | `VerilogTreeUpdater.Update(node, VerilogItemFactory, null)` → 結果を `Item.Items` へ射影 |
      | `VerilogFile.CreateEditorItem` (新設) | `VerilogItem` → エディタ item の変換 (module / interface / building block / package) |
      | `VerilogFile.CreateBuildingBlockItem` (新設) | 複数 block ファイルの「block 自身」ノード用 |
      | `VerilogFile.ParseInstanceNode` (新設) | instance ノードを「それ自身」として parse (parameter override 適用) |
      | `VerilogFile.UpdateAsync` | `VerilogCommon.Updater` → `MirrorVerilogTreeAsync` に置換 |
    - **★ 実装中に踏んだ罠 (記録)**
      1. **`VerilogTreeUpdater.Update` の factory は `VerilogItem` を返す必要がある**
         (`if (node is not VerilogItem child) continue;` で捨てられる)。
         当初 `EditorTreeNodeFactory` (Item を返す) を渡して**子が 1 つも登録されない**状態になった
         → `VerilogItemFactory` に変更し、**射影は `node.Items` を読む**形にした
      2. **`VerilogIncludeFile` は `CodeEditor2.Data.Item` に変換できない** (CS0039)。
         include のエディタ item は**パーサが `EditorIncludeFileFactory` 経由で作る**ので、
         `FindExistingItem` で見つかる。射影では**新規作成しない**
      3. `VerilogModuleInstance.CreateForBuildingBlock` は**存在しない** → `CreateBuildingBlockItem` を自前で実装
    - **検証**: `CodeEditor2` / `CodeEditor2VerilogPlugin` / `RtlEditor2.Desktop` 0 errors /
      `dotnet test` **1314 合格 / 0 失敗**
    - **★ 未検証 (実機確認が必要)**: エディタの NavigatePanel で階層が従来どおり出ること。
      `VerilogFile` だけを移行した段階なので、**instance 配下はまだ `VerilogCommon.Updater`** が担当している
  - **★ R-3' (第 2 段) 完了: `UpdateAsync` 6 箇所を共通ミラーへ / `VerilogCommon.Updater` 削除** (ビルド 0 errors、テスト 1314 合格)
    - **新規 `Data/VerilogCommon/VerilogTreeMirror.cs`**: 射影の実装を 1 箇所に集約
      `UpdateAsync(owner, node, project, semaphore, createEditorItem, linkNode)`
      - 中身: `node.ParsedResult = owner.ParsedDocument` → `VerilogTreeUpdater.Update(node, VerilogItemFactory, buildingBlockName)`
        → `node.Items` を `owner.Items` へ射影 (名前一致で既存 item を保持)
      - `ParseInstanceNode` (instance を「それ自身」として parse) もここへ集約
    - **新規 `Data/VerilogCommon/InstanceTreeMirror.cs`**: instance 用の薄いラッパ
      `UpdateAsync(InstanceTextFile item)`。子の生成と node の link を担う
    - **`InstanceTextFile`**: `VerilogItem` 参照 / `SetVerilogItem` / `ItemUpdateSemaphore` を新設
      (4 型すべてが継承するので 1 箇所で済む)
    - **`UpdateAsync` 6 箇所を差し替え**
      | 型 | 変更 |
      |---|---|
      | `VerilogFile` | `MirrorVerilogTreeAsync` (共通ヘルパ経由) |
      | `VerilogModuleInstance` | `InstanceTreeMirror.UpdateAsync(this)` |
      | `InterfaceInstance` | 同上 |
      | `ImportedPackage` | 同上 |
      | `VerilogHeaderFile` | `VerilogItem` 参照 + `VerilogTreeMirror` 直呼び (ファイルなので) |
      | `VerilogHeaderInstance` | 親 `VerilogFile.UpdateAsync()` へ委譲 (子は親ファイルの一覧に入る) |
    - **★ 削除 (参照元ゼロを実測してから)**
      | ファイル | 理由 |
      |---|---|
      | `Data/VerilogCommon/Updater.cs` | 呼び出し元 6 → **0** |
      | `Data/VerilogCommon/EditorTreeNodeFactory.cs` | `VerilogItemFactory` に置き換わり参照元 **0** |
    - **検証**: `CodeEditor2VerilogPlugin` / `RtlEditor2.Desktop` 0 errors / `dotnet test` **1314 合格 / 0 失敗**
    - **★ 未検証 (実機確認が必要)**: エディタの NavigatePanel の階層表示・クリック・パラメータ上書き
  - **★ R-2 完了: 階層探索を `VerilogItem` ツリーへ** (ビルド 0 errors、テスト 1314 合格)
    - **`parseDownwardAsync` の子探索を差し替え**
      | 前 | 後 |
      |---|---|
      | `verilogFile.Items.ToList()` (エディタの `Item` ツリー) | `VerilogTreeUpdater.Update(treeNode, VerilogItemFactory, buildingBlockName)` |
      - **理由**: エディタの `Item.Items` は UI フリー木の**射影**なので、射影を辿ると
        「mirror が先に走っていること」に依存する。`VerilogTreeUpdater` を直接呼べば
        LSP と同じ規則・同じ順序で辿れる
    - **新規ヘルパ 2 つ**
      | メソッド | 役割 |
      |---|---|
      | `ResolveTaskNode(IVerilogRelatedFile, Project)` | エディタファイル → その `VerilogItem` (`VerilogFile` / `InstanceTextFile` / `VerilogHeaderFile` / フォールバックでツリー検索) |
      | `ResolveTaskFile(VerilogItem, Project)` | `VerilogItem` → エディタファイル (`project.GetItem(RelativePath)`) |
    - **`ParseTask.buildingBlockName` を実使用**: 子が `VerilogInstanceItem` なら `InstancedBuildingBlockName` を積む
    - **`PostParseAsync(VerilogItem, ParseMode, cancelKey)` を新設**。内部で `ResolveTaskFile` してから
      既存のファイル版へ委譲 (walk 自体はファイル単位なので)
    - **呼び出し元 3 箇所を `VerilogItem` 版へ**
      | ノード | 変更 |
      |---|---|
      | `VerilogModuleInstanceNode` | `ModuleInstance.VerilogItem` を渡す |
      | `InterfaceInstanceNode` | `InterfaceInstance.VerilogItem` を渡す |
      | `ImportedPackageNode` | `pkg.VerilogItem` を渡す |
    - **検証**: `CodeEditor2VerilogPlugin` / `RtlEditor2.Desktop` 0 errors / `dotnet test` **1314 合格 / 0 失敗**
    - **★ 未検証 (実機確認が必要)**: NavigatePanel の階層 / クリック / parameter override
  - **R-3'/R-2 完了時点の残り**
    | 項目 | 内容 |
    |---|---|
    | 実機確認 | NavigatePanel の階層展開 / クリック / override (最優先) |
    | `SimulationSetup.CreateAsync` | `ParseHierarchy.ParseAsync(VerilogFile, ...)` を `VerilogItem` 版へ寄せるかは任意 |
    | エディタ最終 | `Data.Item` / `NavigateNode` の二重解消 (方針どおり後回し) |
  - **R-2 の残り (R-3 の後)**
    | 項目 | 内容 |
    |---|---|
    | `parseDownwardAsync` の instance 対応 | `task.buildingBlockName` が非 null のとき `CreateVerilogInstanceDocumentParser` を使う |
    | 階層探索の `Item` → `VerilogItem` | `verilogFile.Items` (Item) を `VerilogTreeUpdater.Update` の結果 (VerilogItem) に置き換える |

- **Stage N: `SimulationSetup` を SystemVerilogCore へ移設中** (ビルド 0 errors、テスト 1313 合格)
  - ユーザ指示: `はい。全てSimulationSetupは全てSysytemVerilogCore下に移して`
  - **着手前の実測 (規模)**
    | 対象 | 行数 | 主要な依存 |
    |---|---|---|
    | `Data/SimulationSetup.cs` | **1,294** | `IVerilogRelatedFile`(約 40) / `CodeEditor2.Data.Project`(約 10) / `Controller.AppendLog` + `Avalonia.Media.Colors`(7) / `Global.Projects`(3) / `ProjectProperty` |
    | `Data/ClassFileOrderResolver.cs` | **451** | `IVerilogRelatedFile`(約 30) / `ProjectProperty` |
    | 計 | **1,745 行** | |
  - **完了: データ層への移設 (第 1 段)** (`SystemVerilogCore/Data/SimulationSetup.cs` 新規)
    - **収集した情報を契約型で持つ**形にした: `Files` / `IncludeFiles` / `ImportFiles` / `ClassFiles` /
      `RequiredForwardDeclarations` をすべて **`IVerilogSourceFile`** に
      （`IVerilogRelatedFile` = エディタ型を排除）
    - `Project` / `ProjectSetups` / `ExternalProjectReferences` を **`IVerilogProject`** に
    - `GetAllFiles()` / `GetAllIncludePaths()` / `GetAbsolutePath()` を移設
    - **新契約**: `IVerilogProject.GetAbsolutePath(relativePath)` を追加
      （コンパイル一覧はプロジェクトを跨ぐので、各ファイルを**所有プロジェクト**で解決する）
  - **検証**: `SystemVerilogCore` / `RtlEditor2.Desktop` 0 errors / `dotnet test` **1313 合格 / 0 失敗**
  - **コミット**: SystemVerilogCore `5971d25` / メイン (submodule pointer + state.md)
  - **★ 第 2 段 完了: `SimulationSetup` / `ClassFileOrderResolver` の全体を移設** (ビルド 0 errors、テスト 1313 合格)
    | 移設したもの | 内容 |
    |---|---|
    | `SystemVerilogCore/Data/SimulationSetup.cs` | `SearchHier` / `SearchNameSpace` / 各 `Append*` / `GetExternalProjectSetup` / `Create` ほか**本体すべて** |
    | `SystemVerilogCore/Data/ClassFileOrderResolver.cs` | クラス依存順の整列 (Tarjan SCC) + `typedef class` 前方宣言 |
    | `Documents/IVerilogSourceFileInstanceView` (新契約) | instance が「どのソースファイルを表すか」を契約で答える |
    | `VerilogRelatedFileReference.DefinitionName` (追加) | 参照はファイルを記録するが、1 ファイルが複数 block を持ち得るため名前も要る |
    - **エディタ側 (`pluginVerilog.Data.SimulationSetup`)**: **facade (static) に縮小**。
      `Create(IVerilogRelatedFile, string)` / `Create(VerilogFile)` / `CreateAsync(VerilogFile)` の 3 つだけを残し、
      実体は SystemVerilogCore へ委譲
    - **削除**: `Data/SimulationSetup.cs` (1,294 行) / `Data/ClassFileOrderResolver.cs` (451 行)
      → **プラグイン側 -1,720 行**
  - **設計方針 4 原則をすべて適用 (実測)**
    | # | 原則 | 適用箇所 |
    |---|---|---|
    | 1 | ログは `IVerilogProject.Log` (`IVerilogDiagnosticLog`) | `Controller.AppendLog` 7 箇所 → `setup.Log?.WriteWarning(...)` |
    | 2 | プロジェクト解決は `ResolveProject(name)` | `Global.Projects` 3 箇所 → 契約 |
    | 3 | 設定は `IVerilogParserSettings` | `ProjectProperty` 具象 → 契約 |
    | 4 | ファイルは `IVerilogSourceFile` | `IVerilogRelatedFile` 全廃。instance 展開は `IVerilogSourceFileInstanceView` |
  - **★ 実測で判明した重要な設計点**
    - `IVerilogSourceFile` には `RelativePath` が無い → **`FileRelativePath`**（`Id` は URI）
    - `IVerilogParserSettings.GetAbsolutePath` は無い → **`IVerilogProject.GetAbsolutePath`** を新設 (前段)
    - `VerilogRelatedFileReference` は**ファイルを記録するが定義名を持たない** → `DefinitionName` を追加し、
      未設定なら**プロジェクトの item ツリー**からパス/名前で解決するフォールバックを実装
  - **検証**: `SystemVerilogCore` / `CodeEditor2VerilogPlugin` / `CodeEditor2IcarusVerilogPlugin` /
    `CodeEditor2VivadoPlugin` / `SystemVerilogLanguageServer` / `RtlEditor2.Desktop` すべて 0 errors /
    `dotnet test` **1313 合格 / 0 失敗** (`SimulationSetupTests` 5 合格)
  - **コミット**: SystemVerilogCore `b2c46b1` / CodeEditor2VerilogPlugin `8bb59c0` /
    CodeEditor2IcarusVerilogPlugin `5309bde` / CodeEditor2VivadoPlugin `9373ac1` /
    SystemVerilogLanguageServer `988cad4` / メイン `6146323`
  - **★ D'-4b / D'-2 / D'-5 完了: LSP から plugin item tree を全廃** (ビルド 0 errors、テスト **1313 合格 / 0 失敗**)
    - ユーザ指示: 前段の続き (`D'-4b` → `D'-2` → `D'-5`)
    - **D'-4b**: `ParseSystemVerilog` の file 引数を **`this` (InMemoryFile)** に。
      `SimulationSetup` が契約化されたので、前回失敗した 2 件は通った
    - **D'-2**: `_pluginItems` (`Dictionary<string, CodeEditor2.Data.TextFile>`) を**削除**。
      名前を実態に合わせて整理した
      | 旧 | 新 | 内容 |
      |---|---|---|
      | `RegisterPluginItem(file)` | **`RegisterItemTreeEntry(file)`** | 相対パス解決 + ツリー登録 + instance cache 破棄 |
      | `RegisterInItemTree(file, rel)` | **`PlaceInItemTree(file, rel)`** | `ItemTree` にファイルを置く |
      | `RebuildPluginItemTree()` | **`RebuildItemTree()`** (呼び出し 4 箇所も追従) | ルート確定後の再キー |
      | `RemovePluginItem(file)` | **`RemoveItemTreeEntry(file)`** | 親の `Items` から外すだけ |
      | `_pluginItemLock` | **`_itemTreeLock`** | ツリーの排他 |
    - **D'-5**: `GetPluginVerilogFile` / `GetPluginFileForUri` / `GetPluginVerilogFileForParse` /
      `CreateVerilogFile` / `_verilogFile` / `GetPluginItem` を**削除**
    - **死んだ経路も削除**: `EnsureInstanceParsed` (引数が `pluginVerilog.Data.IVerilogRelatedFile` を要求するため
      LSP のノードでは**常に即 return** していた) と `EnsureInstanceTreeParsed`。
      インスタンスの parse 結果は `ParseEngine.ParseInstanceAsync` と `ParseInstanceItem` が
      **それぞれ自分のキーで登録する**ので、ツリーを歩く必要が無くなっていた
    - **実測 (成果)**
      | 計測 | 前 | 後 |
      |---|---|---|
      | `InMemorySystemVerilogCore.cs` の変更 | — | **+92 / -491** (3 ファイル計) |
      | LSP の `pluginVerilog.` 参照 | 8 | **4** (すべて `Plugin` / `ProjectProperty` の登録 = ホストの初期化) |
      | LSP の `GetPlugin*` / `_pluginItems` | 8 種 | **0** |
    - **テストの追従**: `FileClassifyTests` が `project.GetPluginItem(...)` の型を見ていた 3 箇所を、
      **`PluginProject.GetFileType(...)` の判定**を見る形に変更 (「どの型になるか」ではなく
      「override が効いているか」が本質。item tree は SystemVerilogCore のものになった)
    - **検証**: `SystemVerilogLanguageServer` / `RtlEditor2.Desktop` 0 errors /
      `dotnet test` **1313 合格 / 0 失敗**
  - **★ `/* ... */` ブロックコメントが最初の行しか着色されない → 修正完了** (ビルド 0 errors、テスト **1314 合格 / 0 失敗**、publish 更新)
    - ユーザ報告: `vscode extensionは動作していますが、/* ... */による複数line commentが最初の行しか色がついてません`
    - **原因 (`HandleSemanticTokens` が複数行トークンを最初の行に切り詰めていた)**:
      パーサは `/* ... */` を **1 つの Comment スパン**として正しく出力している (エディタは `SetColorAt` を 1 回呼ぶだけ)。
      しかし LSP の semantic token は **「開始位置 + 長さ」** しか持てず、改行を跨ぐ長さは表現できない。
      エンコーダが `endLine != startLine` のとき `endChar = GetLineLength(startLine)` としていたため、
      **2 行目以降の色が丸ごと落ちていた** (コード上も「multi-line tokens are clamped to their first line (LSP limitation)」と
      コメントされていた = 既知の未対応だった)
    - **修正**: 複数行トークンを **1 行につき 1 トークンへ分割**する。断片は互いに接している
      (先頭はトークン開始位置から、末尾はトークン終了位置まで、中間は行全体) ので色は連続し、
      ストリームは「昇順・非重複」のまま = VS Code が要求する 2 条件を満たす
      - **新規 `Server/LspHandler.SemanticTokens.cs`**: `BuildSemanticTokenData(tokens, document, rangeStartLine, rangeEndLine)`
        に相対エンコードを集約 (分割 + 行範囲フィルタ + delta 計算)
      - `HandleSemanticTokens` (full) / `HandleSemanticTokensRange` の**重複実装 2 つを 1 つに統合**
    - **実測 (回帰テストが症状そのものを再現)**: 新規
      `WorkspaceHierarchyTests.SemanticTokens_ColourEveryLineOfABlockComment`。
      修正を stash で戻すと
      `block comment line 2 has no colour: ' * multi-line block comment' (tokens per line: 1,0,0,0,2,1,0)`
      で失敗 (1 行目だけ 1 トークン = 報告された症状と完全一致)。修正後は 4 行すべてにトークンが付く
    - **検証**: `SystemVerilogLanguageServer` 0 errors / `dotnet test` **1314 合格 / 0 失敗** /
      publish 更新 + `--selftest` 正常
    - **Next (残り)**
      | 段 | 内容 | 備考 |
      |---|---|---|
      | エディタ最終 | `Data.Item` / `NavigateNode` の委譲化 | 後回し (方針どおり) |
      | 実機確認 | VS Code で **ブロックコメントの複数行着色** / include / 階層展開 / instance クリック / simulation setup | Reload Window のみ (publish 済み) |

- **Stage M: 委譲先を SystemVerilogCore へ (段階 A' / B' 完了 — buffer)** (ビルド 0 errors、テスト 1313 合格)
  - ユーザ指示: `委譲先はSystemVerilogCoreであるべきでは？` → `1で進めて。 D'まで。`
  - **★ 問題の本質 (実測)**: `InMemoryFile` は 9 契約・17 メンバのうち **12 メンバを
    `ParseFile`（= `pluginVerilog.Data.VerilogFile`）へ委譲**していた。つまり
    **LSP がエディタ型に委譲**しており、方針「LSP は自前でデータ保持せず SystemVerilogCore から取得」に反していた
    ```
    InMemoryFile (LSP) → pluginVerilog.Data.VerilogFile → CodeEditor2.Data.TextFile → Avalonia
    ```
    - しかも `InMemoryFile` 自身が `_codeDocument` / `_parsedDocument` を**持っている**のに、
      契約経由では**別オブジェクト**のものを返していた (移行が途中で止まっていた)
  - **段階 A' 完了: `Documents/EditableTextDocument` を新設** (SystemVerilogCore)
    - `PlainTextDocument` は「使い捨て」前提 (write が no-op) なので、**ホストが所有する buffer** には使えない
    - 色 (`VerilogColorSpan`) / fold (`VerilogFoldRegion`) / version を保持する**可変 buffer** を
      SystemVerilogCore に置いた。`IVerilogTextDocument` と `ISystemVerilogCodeDocument` の**両方**を実装
    - `file` 所有者を受け取るコンストラクタ (診断が捨てられないように)
  - **段階 B' (buffer 部分) 完了: LSP の `InMemoryCodeDocument` (182 行) を削除**
    | 変更 | 内容 |
    |---|---|
    | `_codeDocument` の型 | `ISystemVerilogCodeDocument` → **`EditableTextDocument`** |
    | `CodeDocument` | 具象型で公開 (呼び出し側がキャスト不要) + `ISystemVerilogFile.CodeDocument` を明示的実装 |
    | `(InMemoryCodeDocument)CodeDocument).GetText()` 3 箇所 | `_codeDocument.GetText()` |
  - **実測 (成果)**
    | 計測 | 前 | 後 |
    |---|---|---|
    | LSP の buffer 実装 | **自前 (182 行)** | **0 (SystemVerilogCore の型)** |
    | 変更行数 | — | +8 / **-188** |
  - **検証**: `SystemVerilogCore` / `SystemVerilogLanguageServer` 0 errors /
    `dotnet test` **1313 合格 / 0 失敗**
  - **コミット**: SystemVerilogCore `ac58288` / SystemVerilogLanguageServer `22c73ed` / メイン (submodule pointer + state.md)
  - **★ 作業上の注意 (今回踏んだ罠)**
    1. **一時ツールでファイルを行削除すると改行コードが変わる**: `File.WriteAllLines` は CRLF を
       正規化するため、1 行の削除が **8808 行の差分**になった。`ReadAllBytes` + `'\n'` 分割で
       **元の改行を保持**すること (`_tmp_cut` を修正して解決)
    2. **`git checkout HEAD~1 -- <file>` は参照側の修正も戻す**: 削除範囲を間違えて戻した際、
       型変更も一緒に戻り 5 エラーになった。**戻したら修正を再適用**する
    3. **`replace_in_file` が複数行で一致しないことがある**: 単一行なら効く。効かない場合は
       一時ツールで置換する (引数にスペースを含む文字列はシェルで分割されるので注意)
  - **段階 B'-2 / B'-3 / C' 完了 (委譲 12 → 1)**
    | 段 | 内容 | 実測 |
    |---|---|---|
    | **B'-2** | parse 結果 / インスタンス表を自分へ | `SetVerilogParsedResult` / `VerilogParsedResult` / `GetInstancedParsedDocument` / `RegisterInstanceParsedDocument` / `ClearInstanceParsedDocuments` + `VerilogTextDocument` / `...Version` を**自前の表**へ |
    | **B'-3** | `FileRelativePath` を自分で導出 | `ProjectOwner?.GetProjectRelativePath(AbsolutePath) ?? Id` (`IVerilogDocumentFile.RelativePath` と同一規則) |
    | **C'** | `ProjectSettings` を plugin から切り離す | `(ProjectOwner as IVerilogProject)?.Settings` |
    | **D' (部分)** | `PrepareVerilogTextDocument` / `CreateVerilogDocumentParser` / `AcceptVerilogParsedDocumentAsync` / `VerilogProject` を自己完結。**`ParseFile` を削除** | `VerilogParser` に `IVerilogDocumentParser` を実装させ、ホストが自分で parse を回せるようにした |
    - **実測**: `ParseFile` 参照 **12 → 0** (定義ごと削除)
  - **★ C' の罠 (実測・重要)**: `InMemoryProject.Settings` は **明示的インターフェース実装**なので、
    `ProjectOwner.Settings` と書くと**基底クラスの自動プロパティ**（未設定＝null）に束縛される。
    → 全消費者が「the project has no Verilog property」になり、補完 / snippet の**4 テストが失敗**。
    **`(ProjectOwner as IVerilogProject)?.Settings` とキャストして初めて実装に届く**
  - **★ D' の核心は未達 (実測で原因を確定)**: `ParseSystemVerilogAsync` の file 引数を `this` にすると
    **3 件失敗**（`IncludeInsideModuleBody_Resolves` / `SimulationSetupEntry_IsOfferedAndListsTheFiles` /
    `HierarchyNodes_CarryPresentationMetadata`）
    - **原因は「parse の file 同一性」ではなく「ツリー」**: module 本体の `` `include `` 解決は
      **プロジェクトの item ツリー**を辿り、そのノードは `RegisterPluginItem` が作る **plugin item**
    - `InMemoryFile` は `_pluginItems` とは**別のツリー**（基底 `Items`）にいるため、
      include 解決のキーで引けない
    - **したがって `_pluginItems` の削除が先**。`this` を渡すのはその後
  - **段階 D'-3 完了: ツリー契約を実ツリーへ** (ビルド 0 errors、テスト 1313 合格)
    - `ChildItems` と `IVerilogItem.Items` が `null` を返していたのを **基底 `Items`** に変更
    - 根拠: ツリーは SystemVerilogCore のものになり、ファイルはそのノード。`null` を返すと
      parser が `IVerilogInstanceRecorder` で書くインスタンス記録が**黙って捨てられる**
    - **実測**: 285 (adapter) + 1028 (parser) とも合格。`null` に依存していた箇所は無かった
  - **★ D'-2 (plugin item tree の廃止) は単独では成立しない (実測)**
    - `RegisterPluginItem` から plugin 部分 (`GetOrCreatePluginItem` / `SetPluginItemText`) を外すと
      **15 件失敗**（include 3 / instance 系 8 / fileClassify 3 / presentation metadata 1）
    - 原因: parse の file 引数がまだ plugin ファイルなので、**plugin item が無いと parse 結果の置き場所が無い**
    - **順序の確定**: D'-2 は **D'-4 (parse の file 引数を `this` に) と同時**でなければならない。
      片方だけでは必ず壊れる
  - **★ D'-4a 完了: 真因は `VerilogProject` が plugin stub を返していたこと** (実測で確定)
    - **プローブで判明**: `Create("rtl/defs.svh")` を**単体で呼ぶと成功**するのに、parse 中は
      `includeFiles` が空 → **`addIncludeFile` が呼ばれてすらいなかった**
    - **真因**: `IVerilogSourceFile.VerilogProject` が **`ProjectOwner?.PluginProject`**（= `ParserProjectStub`）
      を返していた。stub は `IncludeFileFactory` を持たないので、
      `WordScanner.parseInclude` の `project.IncludeFileFactory` が **null** になり、
      `items` の解決にすら到達しなかった
    - **修正**: `VerilogProject` を **`ProjectOwner`（`InMemoryProject`）** に変更
      → `IncludeFileFactory` / `ItemTree` / `Settings` すべてが揃う
    - **副次修正**: `PrepareVerilogTextDocument` が `SetText` を呼んでいたため、
      **parse 中に `_parsedDocument = null` で結果を捨てていた**。
      → buffer をその場で差し替える形に変更（parse 結果を消さない）
    - **実測**: include 3 件のうち 3 件が解消（`illegal file` が消え `IncludeFiles` に対象が入る）。
      **残り 2 件**（`SimulationSetupEntry_IsOfferedAndListsTheFiles` /
      `HierarchyNodes_CarryPresentationMetadata`）は**インスタンス系**で、`this` を渡すと
      まだ失敗する（`GetPluginVerilogFilePublic` が plugin item を返す経路が残るため）
  - **★ 判明した順序**: `VerilogProject` の修正は**単独では安全**（`this` を渡さなければ 1313 合格）。
    `this` を渡すのは**インスタンス経路も plugin item 非依存にしてから**
  - **段階 D'-4b (部分) 完了: ノードメニューを契約で答える** (ビルド 0 errors、テスト 1313 合格)
    - `ResolveHierarchyMenuFile` が `GetPluginVerilogFilePublic()`（plugin item）を返していたのを
      **`InMemoryFile`（契約）** に変更
    - これで `NavigateNodeMenuBuilder.GetDisabledReason` の
      `context.File.VerilogParsedResult` が契約経由で答まり、**simulation setup 行の enabled 判定が通る**
    - **新規 `Server/LspHandler.SimulationSetup.cs`**: `ResolvePluginItemFor(IVerilogSourceFile?)` を新設。
      **simulation setup の収集本体だけ**が plugin 型を要求するので、その絞り込みを 1 箇所に隔離した
      （エディタが `VerilogFile` を渡すのと同じ位置づけ）
    - `BuildSimulationSetupText` を `static` → インスタンスメソッドに（`ResolvePluginItemFor` を呼ぶため）
    - **実測**: `HierarchyMenuTests` **6 合格**
  - **★ `this` を渡すと残る 2 件 (実測)**: `ResolvePluginItemFor` が `file.Id` から plugin item を引くが、
    **plugin item は別の parse 結果を持つ**ため、`this` を渡した parse と噛み合わない
    - `SimulationSetupEntry_IsOfferedAndListsTheFiles`（収集が空）
    - `HierarchyNodes_CarryPresentationMetadata`（インスタンスの位置が null）
    - **結論**: `SimulationSetup` 自体を契約化するまで `this` は渡せない（D'-5 の前提が変わる）
  - **Next (D' の残り・順序を確定)**
    | 段 | 内容 | 前提 |
    |---|---|---|
    | **D'-4a** | `WordScanner` の include 解決を「item ツリー」から「`IVerilogProject.Items` + `IncludeFileFactory`」へ寄せる（plugin item 非依存に） | これが D'-2/D'-4 の共通前提 |
    | **D'-4b** | parse の file 引数を `this` に | D'-4a の後 |
    | **D'-2** | `_pluginItems` / `GetOrCreatePluginItem` / `SetPluginItemText` 削除 | **D'-4b と同時**に行う |
    | **D'-5** | `CreateVerilogFile` / `_verilogFile` / `GetPluginVerilogFileForParse` 削除 | D'-2 の後 |

- **Stage L: インスタンス登録を契約化 (`IVerilogInstanceRecorder`) — 完了** (ビルド 0 errors、テスト 1313 合格)
  - ユーザ指示: `つづけて` (Stage K の Next「インスタンス検索の契約化」)
  - **狙い**: parser が `word.RootParsedDocument.File?.ChildItems?.AddOrUpdate(...)` と
    **呼び出し側ファイルの子リストへ直接書いていた**ため、ホストの item ツリーが
    「その buffer のもの」でない場合 (LSP はツリーをプロジェクトに持つ) に記録先がずれていた
  - **新契約 `Documents/IVerilogInstanceRecorder`**
    | メンバ | 役割 |
    |---|---|
    | `RecordInstance(object instance)` | parse したインスタンスノードを**宣言側ファイル**の下に記録する |
    | `FindRecordedInstance(string name)` | 記録済みインスタンスの parse 結果を名前で返す (読み取り側) |
    - 「何を記録するか」を契約にし、**どこに置くかはホストが決める**形にした
  - **実装**
    | ホスト | 実装 |
    |---|---|
    | editor (`IVerilogRelatedFile`) | `Items.AddOrUpdate` (従来と同じ場所)。読み取りは `VerilogParsedResult` |
    | LSP (`InMemoryFile`) | 自分の item の `Items` に置く (ツリーはプロジェクト側にある) |
  - **parser (`ModuleInstantiation`)**: `ChildItems` 直接書き込みを
    `(baseFile as IVerilogInstanceRecorder)?.RecordInstance(instanceNode)` に置換
  - **実測 (成果)**
    | 計測 | 前 | 後 |
    |---|---|---|
    | parser が `ChildItems` を直接書く箇所 | 1 | **0** |
    | インスタンス登録の契約 | なし | **`IVerilogInstanceRecorder`** |
  - **検証**: `SystemVerilogCore` / `CodeEditor2VerilogPlugin` / `SystemVerilogLanguageServer` /
    `RtlEditor2.Desktop` すべて 0 errors / `dotnet test` **1313 合格 / 0 失敗**
  - **コミット**: SystemVerilogCore `8e793b2` / CodeEditor2VerilogPlugin `2151934` / メイン (submodule pointer + state.md)
  - **★ 次の段 (parse の file 引数を `this` にする) は今回も失敗した (実測・記録)**
    - `ParseSystemVerilogAsync(text, this, ...)` に変えると **2 件失敗**
      (`IncludeInsideModuleBody_Resolves` / `SimulationSetupEntry_IsOfferedAndListsTheFiles`)
    - さらに `InMemoryFile` の契約メンバを plugin ファイルへの委譲から自己完結に変えたところ
      **大量に失敗**した (`WordScanner.ProjectProperty` が throw)。
      `ProjectSettings` を `ProjectOwner?.Settings` に変えたのが原因 (plugin 側の
      `ProjectProperty` が `ProjectProperties[StaticID]` を要求する)
    - **判断**: これらは「LSP が plugin item tree を持たない」設計に踏み込む作業で、
      影響範囲が大きい。**契約化 (本 Stage) までを確定**し、LSP 側の変更はすべて撤回した
    - **Next (上の「設計方針」に沿って段階化。1 段ごとにビルド + 全テスト + コミット)**
      | 段 | 内容 | 対象 | 前提 |
      |---|---|---|---|
      | **A** | `InMemoryFile` の契約メンバを自己完結にする (委譲廃止) | `FileRelativePath` / `VerilogTextDocument` / `VerilogParsedResult` / `GetInstancedParsedDocument` / インスタンス表 | 自分の `_codeDocument` / `_parsedDocument` が既にある |
      | **B** | `ProjectSettings` を plugin `ProjectProperty` に依存させない | 名前空間 (`DefinitionNameSpace` / `PackageNameSpace` / `UnitNameSpace` / `Macros`) を契約へ | A の後。**ここが本丸** (前回 throw した箇所) |
      | **C** | `_pluginItems` / `CreateVerilogFile` を削除 | plugin item tree の廃止 | A・B の後 |
      | **D** | parse の file 引数を `this` に | `InMemorySystemVerilogCore.ParseSystemVerilog` | C の後 (A〜C で阻害要因が消える見込み) |
      | **E** | LSP に `IVerilogInstanceRecorder` を実装 | `InMemoryFile` (現在 **LSP だけ未実装**) | A と同時でよい |
      | **F** | エディタ側の委譲化 | `EditorTreeNodeFactory` を薄くする | **後回し** (LSP 完成後) |
    - **注意**: 前回 B を飛ばして A と D を同時に行い、`WordScanner.ProjectProperty` の throw で大量失敗した。
      **段階を飛ばさず、各段で全テストを通す**こと

- **Stage K 完了: `CreateInstanceItem` の痕跡 (死んだ分岐) を削除 / parse と item 登録を分離** (ビルド 0 errors、テスト 1313 合格)
  - ユーザ指示: `CreateInstanceItem 依存の除去 の手法について検討して報告して` → 報告後に `Aを実施して`
  - **★ 着手前の実測: `CreateInstanceItem` は既に存在しなかった** (state.md の Next が古かった)
    | 対象 | `git grep CreateInstanceItem` |
    |---|---|
    | SystemVerilogCore | **0 件** |
    | CodeEditor2VerilogPlugin | **0 件** |
    | SystemVerilogLanguageServer | **コメント 3 件のみ** |
    - parser 自身が `VerilogInstanceItem` を item ツリーへ登録する形に置き換わっていた
  - **★ 代わりに見つかった実害: `ModuleInstantiation.ParseAsync` の到達不能分岐**
    ```csharp
    IVerilogInstanceSource? instance = (IVerilogInstanceSource?)null;   // 常に null
    var baseParser = instance?.CreateVerilogDocumentParser(...);
    if (instance != null && baseParser != null) { ... }   // 決して実行されない
    else { /* 実際の処理 */ }
    ```
    - `IVerilogInstanceSource` の参照は**この 2 行だけ**(実装者・利用者ゼロ)
    - さらに `else` 側の `if (instanceParsed != null)` の中に **ノード登録**があったため、
      **parse が失敗するとインスタンスが item ツリーに載らない**
  - **実施 (案 A)**
    | 変更 | 内容 |
    |---|---|
    | 死んだ分岐を削除 | 到達不能な `if (instance != null && baseParser != null)` アームを撤去 (約 20 行) |
    | `IVerilogInstanceSource.cs` | **削除** (契約ごと) |
    | `VerilogModuleInstance` (editor) | 実装宣言を削除 (実装者ゼロになったため) |
    | **parse と登録の分離** | ノード登録を `if (instanceParsed != null)` の**外へ**移動。parse が失敗しても名前引き (`FindInstanceItem` / simulation setup) が解決でき、展開時に `ParsedResult == null` を見て再 parse する既存経路と整合 |
  - **実測 (成果)**
    | 計測 | 前 | 後 |
    |---|---|---|
    | `ModuleInstantiation.cs` の当該領域 | 111 行 | **約 55 行** |
    | `IVerilogInstanceSource` の参照 | 2 (到達不能) | **0** |
    | 変更行数 | — | +62 / **-146** |
  - **★ 次の段 (parse の file 引数を `this` にする) は実測して 3 件失敗したので撤回 (記録)**
    - `ParseSystemVerilogAsync(text, this, ...)` に変えると失敗する 3 件:
      | 失敗 | 症状 |
      |---|---|
      | `IncludeInsideModuleBody_Resolves` | module 本体の `` `include `` が解決しない (`illegal file` / `unsupported macro call`) |
      | `SimulationSetupEntry_IsOfferedAndListsTheFiles` | `files (1)` で `leaf.sv` 欠落 |
      | `HierarchyNodes_CarryPresentationMetadata` | インスタンスノードの位置が null |
    - **原因**: parser は parse したインスタンスを **呼び出したファイル** の `ChildItems` に登録し、
      読み手は **宣言側ファイルの item ツリー** から名前引きする。ホスト自身を渡すと
      `word.RootParsedDocument.Project.Items.FindByRelativePath(...)` の経路が変わり、
      宣言ファイル側にノードが載らない
    - **結論**: この 1 点は「名前引きを契約へ移す」作業が前提。`CreateInstanceItem` の除去ではなく、
      **インスタンス検索の契約化**が次の本丸 (state.md 旧記録の「同一インスタンス性」問題と同根)
  - **検証**: `SystemVerilogCore` / `CodeEditor2VerilogPlugin` / `SystemVerilogLanguageServer` /
    `RtlEditor2.Desktop` すべて 0 errors / `dotnet test` **1313 合格 / 0 失敗** /
    `--filter FullyQualifiedName~ParameterOverride` **5 合格** / `WorkspaceHierarchyTests` **46 合格**
  - **コミット**: SystemVerilogCore `488590c` / CodeEditor2VerilogPlugin `710e3fc` / メイン (submodule pointer + state.md)
  - **Next**
    1. **インスタンス検索の契約化**: `word.RootParsedDocument.File?.ChildItems` への登録と、
       名前引き (`FindInstanceItem`) を同じ契約に寄せる。これが済むと parse の file 引数を
       `this` にでき、`CreateVerilogFile` / `_verilogFile` / `_pluginItems` がまとめて外れる
    2. 残る `pluginVerilog` 依存は `SimulationSetup` (6 箇所) のみ

- **Stage J 完了: LSP が `SystemVerilogCore` の `VerilogItem` ツリーを直接見る構成へ移行 (第 2 のツリーを削除)** (ビルド 0 errors、テスト 1313 合格)
  - ユーザ指示 (設計方針・確定):
    > SystemVerilogCoreのVerilogItem Treeで一番基盤となるデータを保持。VerilogTreeUpdater / VerilogItemFactory はそのupdator/ factoryと推測。これは構築中のメイン実装と推測。消さないこと。
    > LSPはImMemoryFile/InmemoryTreeNodeではなくSystemVerilogCoreのVerilogItemを取得する構成に変更。
    > 基本的にLSP自体でデータを持たず、実データはSystemVerilogCoreから取得すること。
    > RtlHierarchy nodeの更新もSystemVeriogCoreのVerilogItemを観ていこなうこと。
  - **着手時の状態 (中断セッションからの復帰)**: ビルドもテストも通っていた (0 errors / 1313 合格) が、
    `VerilogTreeUpdater` / `VerilogItemFactory` は **リポジトリ全体で参照元ゼロ**。道具は揃っていたが
    LSP 側の差し替えが未着手で、`InMemoryTreeNode` が現役のままだった
  - **★ 判断: 未接続の 2 つは「構築中のメイン実装」なので削除せず、接続まで完遂した**
  - **SystemVerilogCore 側 (コミット `f954a4b`)**
    | 変更 | 内容 |
    |---|---|
    | `VerilogItem.ParseIfNeeded` (新設) | 「このインスタンスを自分として parse してから子を出せ」というホスト設置フック。**item が自分で自分を展開可能にする**入口 |
    | `VerilogItem.ParsedResult` | `virtual` 化 (ホストが別の場所に結果を持つため) |
    | `VerilogInstanceItem.ParsedResult` | override。インスタンスの結果は**自分専用**(ファイルの素の parse ではない) |
    | `VerilogItemFactory(project, parseIfNeeded)` | フックを受け取り、生成した全ノードに設置 |
    | `VerilogItemFactory.Adopt` (新設) | 生成した子を **親の `Items` に登録**。一覧・クリック経路・simulation setup が同じ構造を歩く |
    | `VerilogTreeUpdater.Update` | 子を作る前に `item.ParseIfNeeded?.Invoke(item)` |
  - **LSP 側 (コミット `3a8d6c9`)**
    | 変更 | 内容 |
    |---|---|
    | `GetHierarchyChildren` | ルートを `this` (= `InMemoryFile` = `VerilogItemFile`) に。`InMemoryTreeNode` 生成を削除 |
    | `GetTreeNodeChildren` | `VerilogTreeUpdater.Update` + `VerilogItemFactory(project, ParseInstanceItem)` に置換 |
    | `ParseInstanceItem` (新設) | インスタンスノードを**自分自身として** parse (parameter override 適用) し `ParsedResult` を埋める |
    | `InMemoryFile.ParsedResult` | `ParsedDocument` を返す override にし、**parse 結果を 1 つに保つ** |
    | `InMemoryProject.GetFileForRelativePath` (新設) | 相対パス → `InMemoryFile` (ノードが buffer を引くため) |
    | `InMemoryFile.DocumentVersion` | バッファの版 = **クライアントの `didChange` version** |
    | `InMemorySystemVerilogCore.instanceParseVersion` | ノードが「どの版のソースから parse したか」を弱参照で保持 |
    | `Server/InMemoryTreeNode.cs` | **削除** (455 行) |
    | csproj | 入れ子複製の `Compile Remove` を削除 (複製自体を消したため) |
  - **★ 実測で確定した落とし穴 (再発防止)**
    1. **document version が「作り直しで 1 に戻る」のが原因だった (ユーザ指摘で解決)**:
       当初 `SetText` が `new InMemoryCodeDocument(text)` で document を作り直すため version が
       リセットされ、「version が同じ = 変化なし」に見えていた。これを回避するために
       ホスト独自の世代カウンタ (`TextGeneration`) を足したが、**ユーザ指摘のとおり
       LSP が受け取った version を document に反映すれば済む話**だった。
       → `didOpen` / `didChange` の `version` を `InMemoryCodeDocument(text, version)` に渡し、
         `SetText(text)` は**旧バッファの version を引き継ぐ**。世代カウンタは削除
       (教訓: 状態を増やす前に「渡されている値を捨てていないか」を確認する)
    2. **未解決 module の子ノードを作らない**: 旧ツリーは作らなかったが新 factory は作っていたため
       「展開しても空」の矢印が出た (`InstanceOfUndefinedModule_IsNotExpandable`)。
       → `TryResolve` が null なら `CreateInstance` が null を返す
    3. **`FindInstanceItem` は自分で parse を促す必要がある**: 子の `ParsedResult` は展開時に埋まるため、
       名前引きだけでは null が返る (`InstanceClick_RegistersInstanceParsedDocuments`)
  - **実測 (成果)**
    | 計測 | 前 | 後 |
    |---|---|---|
    | LSP のツリー実装 | **2 つ** (`InMemoryTreeNode` + `VerilogItem`) | **1 つ** (`VerilogItem`) |
    | `InMemoryTreeNode.cs` | 455 行 | **削除** |
    | LSP のビルド警告 | 740 (入れ子複製の二重コンパイル) | **31** |
    | `VerilogTreeUpdater` / `VerilogItemFactory` の参照元 | **0** | **LSP の階層経路 (現役)** |
  - **検証**: `SystemVerilogLanguageServer` / `SystemVerilogCore` / `CodeEditor2VerilogPlugin` /
    `RtlEditor2.Desktop` すべて 0 errors / `dotnet test` **1313 合格 / 0 失敗** /
    `WorkspaceHierarchyTests` 46 合格
  - **コミット**: SystemVerilogCore `f954a4b` / SystemVerilogLanguageServer `3a8d6c9` `2be995a` /
    メイン (submodule pointer + state.md)
  - **残る LSP の `pluginVerilog` 依存 (実測、`Server/` 内)**: 3 系統
    | 系統 | 箇所 | 除去に必要なこと |
    |---|---|---|
    | **parse の file 引数** (`CreateVerilogFile` / `_verilogFile` / `GetPluginVerilogFileForParse`) | 約 8 | `ParseSystemVerilogAsync` / `ParseInstanceAsync` に **`this` (InMemoryFile) を渡す**。state.md 記録のとおり `CreateInstanceItem` が editor の `TextFile` を要求する点が最後の壁 |
    | **plugin item tree 構築** (`GetOrCreatePluginItem` / `SetPluginItemText` / `RegisterPluginItem`) | 約 10 | これも `CreateInstanceItem` と同じ壁 (editor item が要る) |
    | **simulation setup** (`LspHandler.HierarchyMenu`) | 6 | `SimulationSetup` の契約化 |
  - **Next**
    1. `ModuleInstantiation.ParseAsync` の即時 parse 経路から `CreateInstanceItem` 依存を外す
       (item 登録と parse の分離)。これが解けると上の 2 系統 (約 18 箇所) がまとめて外れる
    2. その後 `InMemoryParserSettings.CreateInstanceItem` を null に戻し、`_pluginItems` / `CreateVerilogFile` を削除
    3. 最後に `SimulationSetup` を契約化して `pluginVerilog` 参照ゼロへ
  - **教訓**: 「道具はあるが誰も呼んでいない」状態は**未完成**であり、放置すると次のセッションが
    「壊れた」と誤診する。中断時は必ず「参照元ゼロの新規実装」を探して状態を確定すること

## 旧: 進行中タスク (Stage I)

- **Stage I 完了: Item(データ層) / Node(表示層) の更新経路を確立 (実機確認済み)** (ビルド 0 errors、テスト 1313 合格)
  - **ユーザ指示 (設計方針・確定)**:
    > UpdaterはもともとpluginVerilogのData.Itemを更新するためのもので、NavigatePanelNodeは必要に応じて呼んで更新していたはずです。
    > 現状の構成ではSystemVerilogCoreのVerilogItemをUpdateするUpdaterが一つあってVerilogItemを更新し、
    > Node更新はpluginVerilog/SystemVerilogLanguageServer側で再構成するのが本来の構成では？
    > SystemVerilogCoreのVerilogDataItem -> pluginVerilog.Data.Item -> pluginVerilog.NavigateNode
    > の更新の経路が何か壊れてませんか？
  - **確立した更新経路 (これが正)**
    ```
    SystemVerilogCore.Tree.VerilogTreeBuilder       規則 (UI フリー、両ホスト共有)
            ↓
    pluginVerilog.Data.VerilogCommon.Updater        VerilogItem (Data.Item) を更新
            ↓ Item.Items  (スレッドフリーな基底情報)
    pluginVerilog.Data.Item
            ↓ PresentationChanged (通知のみ)
    pluginVerilog.NavigatePanelNode                  Item を読んで再構成 (UI スレッド)
    ```
    - **`Updater` はデータ層の更新役**。6 種類すべての item で `UpdateAsync` から呼ぶ:
      `VerilogFile` / `VerilogModuleInstance` / `InterfaceInstance` / `ImportedPackage` /
      `VerilogHeaderFile` / `VerilogHeaderInstance`(親ファイル経由)
    - **Node は `Item.Items` を読むだけ** (`UpdateSubNodes`)。自分で builder を呼ばない
  - **★ 試して撤回した設計 (重要な教訓)**
    - 「データ層からツリー構築を外し、表示層が再構成する」形にした (`Updater` 削除 +
      `NavigateChildBuilder` を表示層に新設) → **撤回**。理由:
      1. 「子を作る」責務が各 Node に分散し、`VerilogModuleInstanceNode` などで漏れて
         **instance の子が空**になった (ユーザ報告「子ノードが表示されるものとされないものがある」)
      2. ユーザ指摘のとおり、`Updater` は**データ層の更新役**であり、削除すると
         `Item.Items` を埋める者がいなくなる (実測: `Items.ReplaceTo` の呼び出し元が 0 になった)
    - **教訓**: 2 層分離では「データを書く者」と「読む者」を混ぜない。表示層に書き込みを移すと
      読み手 (`ParseHierarchy` / `SimulationSetup` / 他 Node) が空のデータを見る
  - **★ 復元時の失敗と修正 (記録)**
    - `Updater` を復元した際、6 箇所のうち **`VerilogFile` の 1 箇所しか直っておらず**、
      5 箇所は `NotifyPresentationChanged()` のままだった → **子ノードが全く表示されない**と報告された
    - 原因: `git checkout` の対象指定が不完全。**ビルドもテストも通った**ため気づけなかった
      (sv-tests 1313 件はパーサのみで、階層表示を検証しない)
    - **教訓**: この種の変更は `grep -n "Updater.UpdateAsync" -- "*.cs"` で
      **6 箇所すべてを機械確認**してから報告する
  - **今回の検証**: `CodeEditor2VerilogPlugin` / `RtlEditor2.Desktop` 0 errors /
    `dotnet test` **1313 合格 / 0 失敗** / **実機確認済み (ユーザ)**
  - **コミット**: CodeEditor2 `d734724` `1726c22` / CodeEditor2VerilogPlugin `93dd4aa` `54e7f84` /
    SystemVerilogLanguageServer `2712a28` `4f33b88` /
    メイン `be82b9e` `f9fd627` `d4427da` `d8b92d0` `4755fd0` `1ebb859` `912d560` `3d9e426`
  - **この過程で直した既存バグ (副産物)**: `CodeDocument.CopyColorMarkFrom` が
    **コピー元の foldings しかソートしていなかった** → `FoldingManager.UpdateFoldings` が
    "newFoldings must be sorted by start offset" で例外。コピー先もソート + `CodeView.UpdateFoldings`
    にも防御を追加 (`1726c22`)
  - **維持されている成果 (Stage H 以降)**
    | 変更 | 状態 |
    |---|---|
    | `SystemVerilogCore.Data` の Item ツリー (`VerilogItem` / `VerilogItemProject` / `VerilogItemFile` / `VerilogInstanceItem` / `VerilogIncludeFile`) | 維持 |
    | `InMemoryProject` が `VerilogItemProject` 派生 | 維持 |
    | `InMemoryFile` がツリーノード (`VerilogItemFile` 派生) | 維持 |
    | UI フリーな include 解決 (`VerilogIncludeFileFactory`) | 維持 |
    | `IVerilogProject.Items` を UI フリーなツリーで返す | 維持 |
    | parser が `VerilogInstanceItem` を作って登録 (`CreateInstanceItem` は削除) | 維持 |
    | `Item.Remove()` から Dispatcher 除去 | 維持 |
  - **Next**
    1. `SystemVerilogLanguageServer` の `pluginVerilog` 依存 (約 32 箇所) の除去。
       内訳は `_pluginItems` (`Data.TextFile`) と `CreateVerilogFile` 関連。
       **`Updater` がデータ層に戻ったので、`_pluginItems` は引き続き必要** (LSP も同じ
       `Data.Item` ツリーで更新するため)。ここを外すには「LSP 用の UI フリーな Updater」が要る
    2. `InMemoryTreeNode` は残す (builder の契約アダプタ。RtlEditor の `EditorTreeNode` と対称)
- **Stage I (旧・設計記録): Item(データ層) / Node(表示層) の反映機構を LSP 規約に揃える**
  - ユーザ指示 (設計方針・確定):
    > RtlEditorがItem TreeとNavigate Nodeに分かれているのはItemTreeはスレッドフリーで複数のスレッドから参照、
    > 修正される可能性のある基底情報であり、NavigateNodeはUIスレッドでそれを反映して更新されていく表示情報です。
    > RtlEditorにおけるNavigateNodeがLSPにおけるRtlHierarchyのNodeに相当します。
    > LSP protocolは呼び出しかた決まっているので、pluginVerilog とSystemVerilogCoreの間のやりとりは
    > SystemVerilogLanguageServerとpluginVerilogの間のやりとりのしかたに準じるべきです。
    > よってNavigatePanelNodeもHierarchyInvalidをもらってNavigatePanelNode側で再構成すべきでしょう。
  - **2 層の責務 (ユーザ定義)**
    | 層 | スレッド | 中身 | 例 |
    |---|---|---|---|
    | **Item Tree** | **スレッドフリー** (複数スレッドから参照・修正) | 基底情報 | `Name` / `RelativePath` / `Items` / `ParsedResult` |
    | **Node** | **UI スレッド専用** | 表示情報 | アイコン / 展開・選択状態 / ContextMenu |
    | | | | RtlEditor = `NavigatePanelNode` / LSP = RtlHierarchy の node (descriptor) |
  - **★ 現状の唯一の不整合 = `Updater`**
    - `Item.PresentationChanged` (通知のみ、スレッドフリー) → `NavigatePanelNode` が `Post(UpdateVisual)` … **規約に整合**
    - `TextFile.HierarchicalRefreshRequested` (通知のみ) → `NavigatePanelNode` が `HierarchicalVisibleUpdateAsync()` … **規約に整合**
    - **`VerilogCommon.Updater` (111 行) が `Item.Items` を直接書き換える** … **★ 逆方向**
      - 「データ層が構造を決めている」状態。LSP 規約では**表示層が再構成の主体**
      - これが `Item.Items` に「item ツリー」と「階層」を混在させている原因であり、
        LSP 側に `InMemoryTreeNode` という中間層が必要になった理由
  - **目標とする形**
    ```
    VerilogItem (データ層、スレッドフリー)
      ├─ Name / RelativePath / ParsedResult
      ├─ Items (item ツリー: ファイル / フォルダ / include) ← include 解決専用
      └─ PresentationChanged イベント (通知のみ)
            ↓ 通知 (スレッドフリーに発火)
    NavigatePanelNode (表示層、UI スレッド)   ← LSP の HierarchyNodeDescriptor に相当
      ├─ 通知を受けて VerilogTreeBuilder で子を自分で再構成
      ├─ 展開・選択・アイコンを保持
      └─ VS Code は descriptor を受けて毎回描画 (状態はクライアント側)
    ```
  - **`Updater` の呼び出し元 (実測 6 箇所 / 111 行)**
    | ファイル | 行 |
    |---|---|
    | `Data/VerilogFile.cs` | 773 |
    | `Data/VerilogModuleInstance.cs` | 412 |
    | `Data/InterfaceInstance.cs` | 337 |
    | `Data/ImportedPackage.cs` | 283 |
    | `Data/VerilogHeaderFile.cs` | 168 |
    | `Data/VerilogHeaderInstance.cs` | 479 |
  - **段取り (各段でビルド + 全テスト + コミット)**
    1. **`VerilogTreeBuilder` を表示層から呼べるようにする** — 現状 `Updater` が
       `EditorTreeNodeFactory` 経由でノードを作っている。この factory を
       `NavigatePanelNode` 側へ移せるか実測 (editor のノードは `Data.Item` を包むので、
       factory が `Data.Item` を作る現状の形は変えられない可能性が高い)
    2. **`NavigatePanelNode` に再構成の入口を作る** (`RebuildFromParseResultAsync`)
       — `Updater` の中身を移す。`Item.Items` への書き込みは**表示層が行う**形にする
    3. **`Item.PresentationChanged` の購読で再構成を起動** — `HierarchicalRefreshRequested` を
       廃止し、1 本の通知に統合する
    4. **`Updater` を削除**し、6 箇所の呼び出しを「通知するだけ」に変える
    5. **LSP 側**: `PrepareItemTree` / `GetHierarchyChildren` を
       「`VerilogItem` から直接 descriptor を作る」に変え、`InMemoryTreeNode` を削除
  - **注意 (前回の失敗から)**: `VerilogItem` に `Items` (item ツリー) と `TreeNodeChildren` (階層) を
    **両方持たせると 22 件失敗**した。階層は `Item.Items` に混ぜず、**表示層が保持する**のが正しい
    (RtlEditor の `NavigatePanelNode.Nodes` がまさにそれ)
  - **検証**: 各段で `dotnet build` 0 errors / `dotnet test` 1313 合格を維持する
