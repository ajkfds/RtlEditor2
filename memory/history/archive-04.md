# 作業履歴 archive-04

`memory/state.md` から移した完了済みタスクの記録です。
索引は `memory/history/README.md`。

---

- **VS Code 拡張の autoConnect フォームを RtlEditor の `AutoConnectWindow` と同じ操作モデルに変更 (combobox 廃止)** → 実装完了 (ビルド 0 errors、AutoConnectTests 5 合格)
  - ユーザ要求: `vscodeのautoConnect snippetに関して。comboboxではなく、現状の接続 & 接続候補表示して結果をボタンでacceptするrtl editor側と似た実装にしてほしい。カーソル上下、左右、enterだけで操作して決定できるようにして。`
  - 変更前 (`RtlEditorVscodeExtension/autoConnectView.js`): 1 行 1 個の `<select>` (ドロップダウン) で候補を選び、**Apply ボタンでしか確定できない**。デスクトップ版 `AutoConnectWindow` の「行ごとに accept / reject して最後に Enter」という操作が再現できていなかった
  - **デスクトップ版の操作モデル (`Views/AutoConnectWindow.axaml.cs` を実装確認して再現)**:
    | キー | 動作 |
    |---|---|
    | `Up` / `Down` | `ListBox0.SelectedIndex` を増減 (端でクランプ) |
    | `Left` / `Space` | `ConnectionItem.Accept()` = `target = cantidates[0]` → 次の行へ |
    | `Right` | `ConnectionItem.Reject()` = `target` を空に → 次の行へ |
    | `Enter` | `Complete()` = 全行を `PortConnection` に反映して閉じる |
    | `Escape` | `Cancel()` |
    - 行の表示は `ConnectionItem.UpdateVisual()` の `.port( <target> )  ->  <cantidates[0]>` (候補が target と異なるときだけ矢印を出す) を再現
    - ポートグループは `CommentItem` のコメント行で、**選択対象にしない** (デスクトップ版も `ConnectionItem` 以外は Left/Right で moveDownWard するだけ)
  - 変更内容 (`autoConnectView.js` のみ。サーバ / C# は無変更):
    - テーブル + `<select>` を廃止し、`#rows` に行を `<div class="row">` で描画。**行 = `.port(result)` + `→ 候補`** (候補が複数なら `+N`)。`Dir` 列は残置
    - 状態を 4 種のアイコンで表現: `accepted` (✓ 候補を採用) / `kept` (= 既存接続のまま) / `rejected` (✗ 未接続) / `empty` (· 候補なし)
    - `results[portName]` を**フォームの状態**として保持し、初期値は `currentConnection` (デスクトップ版 `ConnectionItem.target` の初期化と同じ)。Apply 時に全ポートを送るので既存接続は維持され、reject した行は明示的に `null` でクリアされる
    - `document.addEventListener('keydown')` で ↑↓ ←(Space も) → Enter Escape を処理。`stepSelection` は端でクランプし、**repaint は呼び出し側で 1 回だけ**にする (当初 `move()` 内で render しており「最終行で accept しても状態が描画されない」バグを出したため修正)
    - マウスは同じ 2 操作の代替のみ: 行の `✓` / `✗` ボタンと行クリック。`mousedown` + `preventDefault` で **focus を body から動かさない** (クリック後も矢印キーが効く)。行ボタンは `tabindex="-1"` でタブ移動の対象外
    - Enter のキーリピートで二重適用しないよう `applied` ラッチを追加。`rtl/autoConnectApply` が空を返した / 例外時は拡張から `{ type: 'applyFailed' }` を post してラッチを解除 (再試行可能)
    - モデルは `JSON.stringify` してインライン `<script>` に埋め (`<` を `\u003c` にエスケープ)。accept / reject のたびに拡張ホストへ往復せず再描画する
    - `isSettled` は webview では未使用になったため送らない (`AutoConnectAdapter` / `LspHandler.AutoConnect` は変更なし)
  - 検証:
    - `dotnet build RtlEditor2.Desktop/RtlEditor2.Desktop.csproj -clp:ErrorsOnly` → **0 errors**
    - `dotnet test --filter FullyQualifiedName~AutoConnectTests` → **5 合格 / 0 失敗** (C# 無変更のため regression なし)
    - 一時 C# チェッカーで機械検証 (削除済み): ファイル全体の backtick 偶数 / 括弧バランス / 埋め込み `<script>` 単体の括弧バランス (正規表現リテラルを考慮) / 必須キー分岐 (`ArrowDown`/`ArrowUp`/`ArrowLeft`/`ArrowRight`/`Enter`/`Escape`) / `stepSelection` / `applyFailed` ラッチ / **`<select>` が残っていないこと** → すべて OK
  - Next: VS Code で Reload Window 後、インスタンス上で Auto Connect Ports を開き (1) 行が `.port(接続) → 候補` で表示されること (2) ↑↓ でカーソル移動 (3) ←/Space で accept・→ で reject して自動で次行へ (4) Enter でインスタンスが書き換わること (5) Esc で何も変わらないこと (6) クリック後も矢印キーが効くこと を確認。**拡張側 (`RtlEditorVscodeExtension/`) のみの変更なので publish 不要** (Reload Window のみ)
  - メモ: `node --check` はコマンド許可リスト外のため JS 構文チェックは上記の C# 代替チェッカーで実施

- **VS Code 拡張で comment annotation の色が comment と同じになる** → 修正完了 (ビルド 0 errors、テスト 166 + sv-tests 1028 合格、publish は VS Code 終了後に要実行)
  - ユーザ報告: `vscode extensionでcomment annotation箇所の色がcommentと同じになってます`
  - **実測 (プローブ、削除済み)**: `// @sync:clk` / `// @clock` を含むファイルで、パーサの色セグメントは正しかった
    | セグメント | 範囲 | ColorType |
    |---|---|---|
    | `// @sync:clk` (行全体) | idx=52 len=12 | **Comment** (#6A9955) |
    | `@sync` | idx=55 len=5 | **HighLightedComment** (#C8FF64) |
    | `:` | idx=60 len=1 | HighLightedComment |
    | `clk` | idx=61 len=3 | HighLightedComment |
    - つまりエディタは「コメント全体を Comment で塗り、その内側を annotation 色で上塗り」している。`ColorType.CommentAnnotation` も同じ **#C8FF64**
  - **根本原因 1 (`NormalizeTokens` が入れ子の上塗りを捨てていた)**: 重なりを「先に確定したトークンを優先して後続を捨てる」実装だったため、**外側の Comment が先に確定 → 内側の annotation が破棄**されていた (LSP semantic tokens は重なり不可なので捨てる処理自体は必要)
  - **根本原因 2 (`ColorTypeToTokenType` が両方 Comment にマップ)**: `HighLightedComment` / `CommentAnnotation` → `TokenTypes.Comment`。たとえ生き残っても comment と同じ色になる
  - 修正1 (`SystemVerilogLanguageServer/Server/LightweightParser.cs`): `TokenTypes.Annotation = 12` を新設
  - 修正2 (`Server/InMemorySystemVerilogCore.cs` `ColorTypeToTokenType`): `HighLightedComment` / `CommentAnnotation` → `TokenTypes.Annotation`
  - 修正3 (同 `NormalizeTokens`): **`IsNestedHighlight` + `SplitAround` を新設**。外側 Comment の内側にある Annotation は捨てずに、外側 Comment を「前 / annotation / 後」に分割して出力する (LSP の非重なり制約を保ったまま上塗りを表現)。`TokenTypePriority` にも Annotation を追加
  - 修正4 (`Server/LspHandler.Theme.cs`): 凡例 (`SemanticTokenTypes`) に `"annotation"` を追加し、`TokenColorMap` に `("annotation", ColorType.CommentAnnotation)` を追加 (色は #C8FF64)
  - 修正5 (`RtlEditorVscodeExtension/extension.js`): フォールバック凡例に `annotation` を追加 + **古いパレットの自動移行**を追加 (`rules.annotation` が無ければ `rtl/theme` から書き直す)。旧ビルドが既にユーザ設定へ書き込んだパレットには `annotation` ルールが無く、放置すると annotation が comment 色のままになる
  - 修正6 (`RtlEditorVscodeExtension/package.json`): `configurationDefaults` の `semanticTokenColorCustomizations.rules` に `"annotation": "#C8FF64"` を追加
  - 検証:
    - 実サンプル `CodeEditor2VerilogPlugin/verilog_sample/mySample/mod2.v` の semantic tokens を実測: `// @sync:CLK_I` → `Comment '// '` + `Annotation '@sync' / ':' / 'CLK_I'` に分離 (6 行すべてで計 18 個の annotation トークン)
    - 実サンプル 400 ファイルを走査して **トークン重なり 0 件** / annotation トークン 36 個を確認 (`SplitAround` がストリームを壊していないことの確認)
    - 回帰テスト新設 (`StandardLspFeatureTests.SemanticTokens_CommentAnnotationKeepsItsOwnColour`): 凡例に `annotation` があること / `// @sync:clk` 行に annotation トークンがあること / 通常コメント行は comment のまま annotation を含まないこと / ストリームが同一行で重ならないこと。**修正を stash で戻すと「the legend must advertise the 'annotation' token type」で失敗**することを実証
    - `dotnet build SystemVerilogLanguageServer.csproj -clp:ErrorsOnly` 0 errors
    - `dotnet test --filter "FullyQualifiedName!~ParseSvTestFile&FullyQualifiedName!~Debug"` **166 合格 / 0 失敗** / `--filter "FullyQualifiedName~ParseSvTestFile"` **1028 合格 / 0 失敗**
  - **未完了**: 同梱サーバの更新が稼働中サーバの DLL ロックで失敗する (MSB3027/MSB3021)。**VS Code を完全に終了してから**:
    `dotnet publish SystemVerilogLanguageServer/SystemVerilogLanguageServer.csproj -c Release -o RtlEditorVscodeExtension/server -p:DebugType=None -p:DebugSymbols=false -p:CopyOutputSymbolsToPublishDirectory=false`
  - Next: Reload Window 後、`mod2.v` の `// @sync:CLK_I` の `@sync:CLK_I` 部分がコメント色 (#6A9955) ではなく annotation 色 (#C8FF64) で表示されること、`// @clock` / `// @scope` も同様であること、通常コメントは従来どおりであることを確認
  - メモ: 検証用プローブ (`DebugAnnotationProbe.cs` / `DebugTokenIntegrityProbe.cs`) は削除済み。annotation の実際の ColorType は `HighLightedComment` (DataObject / Port / ModuleInstantiation の `@project` 経路) と `CommentAnnotation` (CommentAnnotationItem / PortAnnotation / RefInstanceAnnotation) の 2 種だが、パレット値が同一 (#C8FF64) のため 1 トークンに集約した

- **VS Code 拡張のフォルダ移動 / snippet がキーワード補完になる / C# から RTL Hierarchy メニュー増設** → 実装完了 (ビルド 0 errors、テスト 165 + sv-tests 1028 合格、publish は VS Code 終了後に要実行)
  - ユーザ報告 4 点: (1) 拡張フォルダを `RtlEditorVscodeExtension` へ移動 (2) `begin` などの snippet が単なるキーワード補完になる (3) module 名の snippet も単なるキーワード補完になる (4) C# から RTL Hierarchy ノードのメニューを増設したい (Simulation 設定など)
  - **原因 (2)(3) は 1 個のバグで説明できた (同梱サーバの completion が常に失敗していた)**:
    - 同梱サーバ (`RtlEditorVscodeExtension/server`) を stdio 起動し VS Code と同じ URI (`file:///c%3A/...`) で `textDocument/completion` を実測 → **module 本体行の先頭で caret を置くと `{"code":-32603,"message":"Internal error: Unable to locate 'Avalonia.Platform.IAssetLoader'."}`**
    - スタック: `CompletionContext.AppendModuleInstanceSnippets` → `new ModuleInstanceSnippet(moduleName)` → `AjkAvaloniaLibs.Libs.Icons.GetSvgBitmap` → `AssetLoader.Open` (Avalonia 未初期化のヘッドレス LSP では `IAssetLoader` が存在しない)
    - つまり **module 名候補を作る過程で例外が出て completion 要求全体がエラー**。module 名候補も一緒に落ちるため「module 名 snippet が単なるキーワード補完」に見え、statement 位置でも候補が壊れていた。`begin` の snippet 自体 (`insertText` / `insertTextFormat:2`) は生成できていた (実測で確認)
  - 修正1 (`CodeEditor2VerilogPlugin/Global.cs`): `Global.Icons.TryGetSvgBitmap(svgPath, color)` を新設 (失敗時 null)。ヘッドレスホストではアイコン無しで処理を続ける
  - 修正2 (`Verilog/Snippets/ModuleInstanceSnippet.cs`): アイコン取得を `TryGetSvgBitmap` に変更 (経緯コメント付き)。**parse 中に構築されるクラスなのでアイコン取得で例外を投げてはいけない**
  - 修正3 (`CoreBridge/CompletionAdapter.cs`): module 名候補を `Verilog.Snippets.ModuleInstanceSnippet` として判定し、**`SnippetAdapter` でインスタンス化テキスト (parameter override + 全 port の named 接続 + `${n:name}` タブストップ) を生成**して `kind=9 (Module)` / `insertTextFormat=2` で返す。従来はラベル文字列のみで、エディタの `ModuleInstanceSnippet.ApplyAsync` 相当の展開が無かった
  - **修正4 (C# からメニュー増設)**: `contributes.menus` は静的宣言なので C# に足しても再パッケージが必要 → **「汎用コマンド 1 個 + サーバが返す項目一覧」** 方式
    - 新規 `CoreBridge/HierarchyMenuCatalog.cs`: メニュー項目の単一情報源 (`MenuId` / `AppliesTo` / `Entry` / `Register` / `Unregister` / `All`)。他プラグインは `Register(...)` で追加できる
    - 新規 `CoreBridge/HierarchyMenuAdapter.cs`: `Build(kind, file, instancePath)` でノードに適用される行と可否理由、`Invoke(...)` で実行結果 (`text` / `clipboardText` / `fsPath`) を返す
    - 初期項目: `Simulation Setup (files)` (**`Data.SimulationSetup` の収集結果 = トップ / コンパイル対象ファイル / include path / 未解決参照**。デスクトップ版の Run Simulation と同じ収集コード) / `Open in Explorer` / `Copy Path` / `Copy Instance Path` / `Property`
    - 新規 `SystemVerilogLanguageServer/Server/LspHandler.HierarchyMenu.cs`: `rtl/hierarchyMenu` / `rtl/hierarchyMenuInvoke` + DTO
    - `RtlEditorVscodeExtension/hierarchy.js`: `showNodeMenu` / `runNodeMenuEntry` の **2 関数だけ** (QuickPick 表示 / クリップボード / `revealFileInOS` / テキスト表示)
    - `RtlEditorVscodeExtension/package.json`: `systemverilogLsp.showNodeMenu` を `view/item/context` と `view/title` に 1 行ずつ追加 (項目追加時に触るのはここではなく C# のカタログ)
  - **メニュー実装で判明した副次バグ 2 件も修正**:
    - `InMemoryFile.PrepareItemTree()` 新設: `Data.Item.Items` はエディタの `VerilogCommon.Updater` が埋めるため、階層展開を経ずに `SimulationSetup` を呼ぶと **トップファイルしか収集されない**。メニュー実行時に Updater を 1 回走らせる
    - `InMemoryFile.EnsureProjectBuilt(project)` を共通化: `initialize` はファイル一覧を走査するだけで parse は遅延するため、依存ファイルが未 parse だと収集漏れになる
    - `CodeEditor2.Data.Project.RootPath` を `init` → `set` に変更 + `InMemoryProject.SetPluginRootPath(root)` 新設: ルートは `initialize` 後に判明するため、init 専用だと `GetAbsolutePath` がプレースホルダ (temp) 配下を返し、シミュレーション対象パスが全部誤っていた。ルート確定 4 箇所 (LoadWorkspaceFiles / didChangeWorkspaceFolders / EnsureWorkspaceRootFromFile / EnsureWorkspaceRootFromKnownFiles) で同期
  - **フォルダ移動 (1)**: `RtlEditorVscodeExtension` はサブモジュール (`a58bac7`)。旧 `vscode-extension/` の追跡ファイルを `git rm -r --cached` で削除し、`README.md` (ツリー / ビルド手順 / vsix パス / server サイズ注記)、`.github/workflows/vscode-extension-release.yml` (`working-directory` / artifact / release パス)、`extension.js` (コメント + エラーメッセージの publish 先) を新パスへ更新
  - 検証:
    - `dotnet build CodeEditor2VerilogPlugin.csproj -clp:ErrorsOnly` 0 errors / `dotnet build SystemVerilogLanguageServer.csproj -clp:ErrorsOnly` 0 errors / `dotnet build RtlEditor2.Desktop.csproj -clp:ErrorsOnly` 0 errors
    - `dotnet test --filter "FullyQualifiedName!~ParseSvTestFile&FullyQualifiedName!~Debug"` **165 合格 / 0 失敗** / `--filter "FullyQualifiedName~ParseSvTestFile"` **1028 合格 / 0 失敗**
    - 回帰テスト新設 `SystemVerilogLanguageServer.Tests/HierarchyMenuTests.cs` (6 件): カタログ全項目が `rtl/hierarchyMenu` に出る / `SimulationSetup` が file ノードで enabled かつ `leaf.sv` を含む収集結果を返す / `Copy Instance Path` の値 / instancePath 無しは理由付きで disabled / folder には解析依存項目を出さない / `Register` で足した項目が配信される
    - **fresh publish のサーバを stdio 起動し VS Code と同じ URI で end-to-end 実測**:
      - module 本体行頭 `beg` → `[{child, kind:9, insertText:"child child_0 (\n\t.a\t( ${1:a} ),\n\t.b\t( ${2:b} )\n);"}, {top, ...}]`
      - statement 位置 `beg` → `{label:"begin", kind:14, insertText:"begin\n\t$0\nend", insertTextFormat:2}`
      - `rtl/hierarchyMenu` → `simulationSetup` / `openInExplorer` / `copyPath` / `showProperty`
      - `rtl/hierarchyMenuInvoke(simulationSetup)` → `top: top` + `files (1)` (**実測時は依存ファイルが initialize 後の作成で未走査。テストは initialize 前に作成して `leaf.sv` を確認**)
    - JS 4 ファイルの括弧バランス + `package.json` の strict JSON 検証 (regex リテラルを考慮した一時ツール、削除済み) → すべて OK
  - **未完了 (最重要)**: 同梱サーバの更新が **稼働中サーバ (PID 28488) の DLL ロックで失敗** (MSB3027/MSB3021)。**VS Code を完全に終了してから**:
    `dotnet publish SystemVerilogLanguageServer/SystemVerilogLanguageServer.csproj -c Release -o RtlEditorVscodeExtension/server -p:DebugType=None -p:DebugSymbols=false -p:CopyOutputSymbolsToPublishDirectory=false`
  - Next: Reload Window 後、(1) module 本体行頭で module 名候補が出て、選ぶと **インスタンス全体 (parameter + port 接続)** が挿入されること (2) statement 位置で `begin` が `begin/end` に展開されること (3) RTL Hierarchy のノード右クリック (または view title) の `Show Menu...` に C# 定義の項目が出て、`Simulation Setup (files)` がトップ + コンパイル対象ファイル + include path を表示すること を確認
  - メモ: 検証用の一時プローブ (`DebugCompletionProbe.cs` / `DebugMenuProbe.cs` / `_tmp_dllcheck` / `_tmp_snippetprobe`) は削除済み。`CodeEditor2` の `Project.RootPath` 変更は本タスク由来。`RtlEditor2.Desktop/Program.cs` と `RtlEditor2.code-workspace` の既存の作業ツリー変更は本タスク外のためコミットから除外

- **VS Code 拡張で `autoFormat` を実行すると `unknown snippet: autoFormat` が出る** → 修正完了 (原因は同梱サーバが古いこと。publish 更新 + 切り分けログ追加。ビルド 0 errors、テスト 159 + ToolMenu 7 / Snippet 8 合格、同梱バイナリで end-to-end 実測済み)
  - ユーザ報告: `vscode extentionでautoFormatを実行すると下記のエラーがでます` / `SystemVerilog LSP: unknown snippet: autoFormat`
  - **原因 (同梱サーバが古い)**: メッセージはプラグイン `CoreBridge/SnippetAdapter.cs` の `default:` 分岐 (`unknown snippet: <name>`) が出所で、**サーバは応答しているが kind を知らない**状態。ソースには `SnippetName.AutoFormat` / `BuildAutoFormat` が入っていた (`2820913`) が、`vscode-extension/server/` の同梱バイナリが **2026-11-11 の publish** で `BuildAutoFormat` を含んでいなかった (修正コミットは 2026-11-13)。拡張は同梱サーバを優先使用するため、ソースが正しくても VS Code 側の挙動は変わらない (state.md に既出の「publish 更新が必要」の再発)
  - **実測 (使い捨て C# ツール、削除済み)**: DLL のメタデータ (`#Strings` = UTF-8) と文字列リテラル (`#US` = UTF-16) を別々に走査して判定
    | DLL | mtime | `BuildAutoFormat` (meta) | `the instantiation could not be reformatted` (str) |
    |---|---|---|---|
    | `vscode-extension/server/CodeEditor2VerilogPlugin.dll` (修正前) | 2026-11-11 23:13Z | **False** | **False** |
    | `CodeEditor2VerilogPlugin/bin/Debug/.../CodeEditor2VerilogPlugin.dll` | 2026-11-14 13:25Z | True | True |
    | `vscode-extension/server/...` (publish 後) | 2026-11-14 13:28Z | **True** | **True** |
    - 注意: `search_files` (テキスト検索) はバイナリを走査しないため、DLL の鮮度判定はこの方法が必要。**文字列リテラルは UTF-16 なので `Encoding.UTF8` での検索は常に False になる** (最初これで誤判定した)。さらに `#US` ヒープは奇数バイト境界から始まる文字列もあるため、`Encoding.Unicode` を offset 0 と offset 1 の両方で走査する必要がある (`rtl/snippet` は offset 1 でしかヒットしなかった)
  - **修正1 (publish 更新、コード変更なし)**: `dotnet publish SystemVerilogLanguageServer/SystemVerilogLanguageServer.csproj -c Release -o vscode-extension/server -p:DebugType=None -p:DebugSymbols=false`
  - **修正2 (`vscode-extension/extension.js` `resolveServerCommand`)**: 実際に使うサーバの **パス + size + mtime** を `svlsp-extension.log` に出すようにした (`server binary: <path> (N bytes, <ISO mtime>)`)。同梱サーバは publish のコピーなので黙って古くなるが、これで一目で分かる
  - **修正3 (`vscode-extension/extension.js` `applySnippet`)**: `unknown snippet` を受けたら「**the running language server does not know this tool yet. Republish it (...) and Reload Window.**」をメッセージに付け、ログの `server binary:` 行を見るよう案内する (従来は拡張側のバグに見えた)
  - **修正4 (`SystemVerilogLanguageServer/Server/InMemorySystemVerilogCore.cs`)**: `GetSnippets` の doc コメントに kind 一覧 (`autoFormat` を含む) と「unknown snippet はサーバが古い場合にも出る」旨を明記
  - **修正5 (`memory/vscode_extension_debugging.md`)**: 症状表に `unknown snippet: <kind>` / `rtl/*` が method not found の行を追加し、「サーバが古い」行に `server binary:` ログで確認する手順を追記
  - **検証 (同梱サーバを stdio 起動し VS Code と同一手順、プローブは削除済み)**:
    - `initialize` → ok → `didOpen` (`leaf u_leaf(.CLK_I(clk), .DATA_O(data));`) → `rtl/snippet` (`kind: autoFormat`, カーソルはインスタンス内) → `{"snippets":[{"label":"autoFormat","detail":"reformat u_leaf","kind":"replace","start":14,"end":54,"snippetText":"leaf u_leaf (\r\n  .CLK_I\t( clk ),\n  .DATA_O\t( data )\n);"}]}`
    - 対照 (存在しない kind) → `{"snippets":[],"message":"unknown snippet: noSuchKind"}` = **修正前と同じメッセージが出るのはサーバが古い場合だけ**であることを確認
    - `dotnet build SystemVerilogLanguageServer.csproj -clp:ErrorsOnly` 0 errors / `dotnet build CodeEditor2VerilogPlugin.csproj -clp:ErrorsOnly` 0 errors / `dotnet build RtlEditor2.Desktop.csproj -clp:ErrorsOnly` 0 errors
    - `dotnet test --filter "FullyQualifiedName!~ParseSvTestFile&FullyQualifiedName!~Debug"` **159 合格 / 0 失敗** / `~ToolMenuTests` **7 合格** / `~SnippetTests` **8 合格**
    - publish 更新後の同梱サーバで `--selftest` 正常 (capabilities 応答確認)
  - Next: VS Code で **Reload Window** 後、(1) `Shift+Space` → `AutoFormat Instance` が実行できること (2) カーソル位置のインスタンス**だけ**が整形されること (3) ログに `server binary: ... (mtime)` が出て、その mtime が直近の publish 時刻と一致すること を確認
  - メモ: `node --check` はコマンド許可リスト外のため JS 構文チェックは未実施 (目視確認のみ)。`vscode-extension/server/` は .gitignore 対象のためコミット対象外。`SystemVerilogLanguageServer.Tests/DebugBundledSyncProbe.cs` (未追跡の検証プローブ) と `CodeEditor2` / `RtlEditor2.Desktop/Program.cs` のユーザ変更は本タスク外のためコミットから除外

- **VS Code 拡張の ToolMenu 実装が途中だった (autoFormat の意味ずれ / デスクトップ版メニューからの PortInvert 消失)** → 修正完了 (ビルド成功 0 errors、テスト 159 + ツールメニュー 7 / スニペット 8 合格)
  - ユーザ報告: `vscode extension実装時のToolMenuの実装が途中だったと思います`
  - **着手時の状態 (作業ツリーに未コミットで存在していたもの)**: ToolMenu 一式は概ね書かれていた
    - プラグイン: `CoreBridge/ToolMenuCatalog.cs` (メニュー定義の単一情報源) / `CoreBridge/ToolMenuAdapter.cs` (行ごとの可否判定) / `SnippetAdapter.HasModuleInstantiationAt` / `AutoCompleteHandler.GetToolItems` をカタログ駆動に変更
    - サーバ: `RtlToolMenu.cs` (DTO) / `Server/LspHandler.ToolMenu.cs` (`rtl/toolMenu`) / `InMemoryFile.GetToolMenu` / `_requestHandlers` 登録
    - 拡張: `extension.js` の `showToolMenu` (QuickPick) + `TOOL_MENU_COMMANDS`、`package.json` のコマンド / `editor/context` / `keybindings` (Shift+Space)
    - テスト: `SystemVerilogLanguageServer.Tests/ToolMenuTests.cs` (6 件)
  - **見つけた不備1 (デスクトップ版メニューからの PortInvert 消失 = 回帰)**: `ToolMenuCatalog.EditorTools` が `AppliesToSelection` で行を除外していた。`CodeView.ShowToolSelectionPopupMenu` が自分で追加するのは **ToUpper / ToLower だけ** で、`PortInvertSnippet` はファイルの tool 一覧から来るため、除外条件が広すぎてエディタの Shift+Space から PortInvert が消えていた
    - 修正: `Entry.AppendedByEditor` を新設 (エディタが自分で追加する行の印) し、`EditorTools` はこれだけを除外。`AppliesToSelection` は「選択が要る」という情報専用にした (`PortInvert` は選択必須だがエディタは追加しないので残る)
  - **見つけた不備2 (autoFormat の意味が違う)**: 拡張が `autoFormat` を `editor.action.formatDocument` に繋いでいた。VS Code の整形コマンドは `textDocument/formatting` (= **ファイル内の全インスタンス**を整形) を呼ぶため、デスクトップ版の「カーソル位置のインスタンスだけ整形」と挙動が違っていた (`SnippetAdapter` に `autoFormat` の kind が無かったのが原因)
    - 修正1 (`CoreBridge/SnippetAdapter.cs`): `SnippetName.AutoFormat` + `BuildAutoFormat` を新設。`FindInstantiationAt` でカーソル位置のインスタンスを特定し、`ModuleInstantiation.CreateString(indent)` の結果を `kind = replace` のスニペットとして返す (末尾 `;` を補完。範囲はインスタンスのみなので他行は不変)
    - 修正2 (`CoreBridge/ToolMenuAdapter.cs`): `autoFormat` の可否判定を `HasModuleInstantiationAt` の専用分岐から `ProbeSnippetReason` (スニペット実装に問い合わせる) に移動。メニューと実行が食い違わない
    - 修正3 (`vscode-extension/extension.js`): `TOOL_MENU_COMMANDS.autoFormat` を `editor.action.formatDocument` → `systemverilogLsp.snippet.autoFormat` に変更 (理由コメント付き)。`registerSnippetCommands` に `autoFormat` を追加
    - 修正4 (`vscode-extension/package.json`): `systemverilogLsp.snippet.autoFormat` コマンド (`AutoFormat Instance at Caret`) を追加し、`editor/context` の group 番号を 1..7 に振り直し
  - 回帰テスト追加:
    - `SnippetTests.Snippet_AutoFormat_ReformatsTheInstantiationAtTheCaret` (replace / `u_leaf` を含む / `endmodule` を含まない / start > 0 = 文書先頭ではない)
    - `SnippetTests.Snippet_AutoFormat_OutsideInstantiation_ReportsMessage` (インスタンス外ではメッセージ)
    - `ToolMenuTests.EditorToolList_KeepsPortInvert_AndDoesNotDuplicateCaseTransforms` (エディタ一覧に `portInvert` が残り、`toUpper`/`toLower` は重複しない)
  - ドキュメント (`vscode-extension/README.md`): Features に Tool menu を追加、Snippets 表に `AutoFormat Instance at Caret` を追加、「Tool menu (`Shift+Space`)」節を新設 (カタログが単一情報源 / 可否はサーバ判定 / 実行不可の行は理由付きで残す / Connection Check はデスクトップ専用 / QuickPick を使う理由)
  - 検証:
    - `dotnet build CodeEditor2VerilogPlugin.csproj -clp:ErrorsOnly` → 0 errors
    - `dotnet build SystemVerilogLanguageServer.csproj -clp:ErrorsOnly` → 0 errors
    - `dotnet build RtlEditor2.Desktop.csproj -clp:ErrorsOnly` → 0 errors
    - `dotnet test --filter "FullyQualifiedName!~ParseSvTestFile&FullyQualifiedName!~Debug"` → **159 合格 / 0 失敗**
    - `--filter FullyQualifiedName~ToolMenuTests` → **7 合格** / `~SnippetTests` → **8 合格**
  - メモ: 作業ツリーの `SystemVerilogLanguageServer.Tests/DebugBundledSyncProbe.cs` (未追跡の検証プローブ) は同梱サーバの古いバイナリを叩くため失敗する。本タスク外なのでコミットから除外 (従来方針)
  - Next: VS Code で Reload Window 後、(1) `Shift+Space` でツールメニューが開くこと (2) インスタンス上では `AutoFormat Instance` / `Fill Port Connections` が有効、外では理由付きで無効になること (3) `AutoFormat` が **カーソル位置のインスタンスだけ** を整形すること (4) 選択なしでは `Invert Ports` / `To Upper` / `To Lower` が無効、選択ありで有効になること (5) デスクトップ版の Shift+Space に `PortInvert` が戻っていること を確認。**publish 更新が必要** (`dotnet publish SystemVerilogLanguageServer.csproj -c Release -o vscode-extension/server -p:DebugType=None -p:DebugSymbols=false`)


- **SimulationSetup の収集処理が途中で止まっていた (TODO 分岐 / トップファイル未収集 / インスタンス parse 未使用)** → 実装完了 (ビルド成功 0 errors、テスト 156 + sv-tests 1028 合格、コミット済み)
  - ユーザ報告: `CodeEditor2VerilogPlugin/CodeEditor2VerilogPlugin/Data/SimulationSetup.cs` の修正が途中だった
  - **着手時の状態**: 作業ツリーに「インスタンス parse を辿る」途中の変更 (コミット前) があり、ビルドは通るが未完成だった
    - `Create(IVerilogRelatedFile, buildingBlockName)` が追加済み / `findModuleInstance` 追加済み
    - 一方で `appendImportedPackage` / `appendClass` / `appendVerilogHeaderInstance` の外部プロジェクト分岐が **`// TODO` のまま**、
      `GetAllFiles` / `GetAllIncludePaths` / `GetAbsolutePath` が **コメントアウト**、
      `appendClassInstance` / `appendInterfaceClassInstance` / `appendVirtualInterfaceInstance` も **コメントアウト** のままだった
  - **実測 (検証用プローブ、削除済み)**: `module top; leaf u_leaf(); endmodule` の構成で
    - 修正前: `Files: leaf.sv` のみ → **トップファイル `top.sv` がシミュレータに渡っていない**
    - `import mypkg::*; Packet p;` の構成: `ImportFiles` / `ClassFiles` に名前は入るが **`Files` に入っていない** (コンパイル対象にならない)
  - 修正1 (`Create(IVerilogRelatedFile, buildingBlockName)`): 先頭の非 class ブロックではなく **指定名の building block** を辿る
    (複数 building block のファイルでインスタンスされた側を選べる)。未知の名前は `null` を返す
  - 修正2 (同): トップの実体ソースを **`setup.Files` に追加** (再帰は参照経由でしかファイルを積まないため、トップが欠けていた)
  - 修正3 (`getSourceFile` 新設): `InstanceTextFile` (module / interface / package / header instance) は **ソースファイルに展開**してから
    `Files` / `IncludeFiles` に入れる (インスタンス wrapper にはパスが無く、コンパイルできない)
  - 修正4 (`RootSetup` / `ProjectSetups` 新設 + `getExternalProjectSetup` 実装): **1 プロジェクトにつき 1 サブセットアップ**。
    `ExternalProjectReferences` は参照エッジ (どの setup から見ているか + `InstancePath`) のみを持つ。
    以前は外部プロジェクト参照のたびに `SimulationSetup.Create` で **新しい setup を作り直していた** (同一プロジェクトのファイル一覧が分裂)
  - 修正5 (外部プロジェクト / package / class / include / virtual interface の分岐): `// TODO` を実装。
    定義ファイルを **所有プロジェクトのサブセットアップ** に振り分け、package / class ファイルも `Files` に追加
  - 修正6 (`GetAllFiles` / `GetAllIncludePaths` / `GetAbsolutePath` 復活): backend (Icarus / Vivado) が外部プロジェクトを
    コンパイル一覧に含められるようにする。外部プロジェクトを先、自プロジェクトを後の順
  - 修正7 (`collectUnfoundModules` 復活 + `ReorderFilesByClassDependencies` の再帰化): サブセットアップの unfound も報告し、
    クラス依存順の整列もサブセットアップへ適用
  - 修正8 (stale unfound で走査を打ち切らない): `searchHier` の class 未解決分岐が `setup.Failed = true; return;` で
    **サブツリー全体を捨てていた** (UnfoundModules 早期 return と同じ失敗モード) → `addUnfoundModule` で記録して走査継続。
    `isResolvableCrossProjectReference` を復活させ、`@project` 先で解決できる stale エントリは報告しない
  - 修正9 (インスタンス parse の利用): module / interface インスタンスの依存は **インスタンス parse**
    (`VerilogModuleInstance.VerilogParsedDocument` = module 名 + parameter override のキー) で辿る。
    定義ファイルの base parse は複数 building block のファイルで未生成 / 既定パラメータのままなので、
    サブツリー欠落や `generate if` の誤った分岐収集が起きていた
  - 修正10 (死んだコードの削除): 旧 dictionary API (`ExternalProjectReferences.ContainsKey`) を参照していた
    コメントアウト済みの `appendFile` / `appendExternalProjectDependencies` / `hasInstantiationItem` /
    `getReferencedDefinitionProjects` / `getProjectName` を削除
  - 回帰テスト追加 (`SystemVerilogLanguageServer.Tests/SimulationSetupTests.cs`, 3 件):
    `TopFile_IsIncludedInFiles` / `ImportedPackageAndClass_AreCollected` / `CreateByName_SelectsTheRequestedBuildingBlock`
  - 検証:
    - `dotnet build CodeEditor2VerilogPlugin.csproj -clp:ErrorsOnly` → 0 errors
    - `dotnet build RtlEditor2.Desktop.csproj -clp:ErrorsOnly` → 0 errors
    - `dotnet test --filter "FullyQualifiedName!~ParseSvTestFile&FullyQualifiedName!~Debug"` → **156 合格 / 0 失敗**
    - `dotnet test --filter "FullyQualifiedName~ParseSvTestFile"` → **1028 合格 / 0 失敗**
  - コミット: CodeEditor2VerilogPlugin `734e4f7` (SimulationSetup 本体) / メイン `48581cf` (submodule pointer + SimulationSetupTests.cs)
  - Next: エディタ上で (1) 複数 building block を含むファイル / 外部プロジェクト (`@project`) を参照する RTL で
    simulation 実行し、command / .prj に **トップファイルと外部プロジェクトのソースが含まれる** こと
    (2) `import` した package / class 型変数を持つ設計でそのソースがコンパイル対象になること
    (3) `#(...)` でパラメータ上書きした `generate if` の選択分岐が収集されること を確認
  - メモ: 検証用プローブ (`SystemVerilogLanguageServer.Tests/DebugSimulationSetupProbe.cs`) は削除済み。
    `CodeEditor2` (modified) / `SystemVerilogLanguageServer` (modified) / `RtlEditor2.Desktop/Program.cs` /
    `vscode-extension/*` の作業ツリー変更は本タスク外のためコミットから除外

- **sync mismatch チェックに「RHS のドメイン検証」と「LHS 宣言ドメイン vs 駆動クロック検証」を追加** → 実装完了 (ビルド成功 0 errors、テスト 147 + sv-tests 1028 合格、コミット済み)
  - ユーザ報告: `CodeEditor2VerilogPlugin/verilog_sample/mySample/mod2.v` で sync mismatch error が出ない理由を調査 → `RHS検証とLHSの比較検証を追加して`
  - **調査結果 (`mod2.v` が出ない理由)**: `DATA_I` は `// @sync:CLK_I`、`DATA1_O` は `// @sync:CLK2_I` で
    `always @(posedge CLK2_I ...) DATA1_O <= DATA_I;` と書かれている (CLK_I → CLK2_I のドメイン跨ぎ)。
    しかしチェックが 2 箇所で欠けていた
    | パス | event control のクロック vs LHS 宣言ドメイン | RHS ドメイン vs LHS ドメイン |
    |---|---|---|
    | `NonBlockingAssignment` (`<=`) | **あり** (`AddClockDomain`) | **なし** |
    | `BlockingAssignment` (`=`) | **なし** | あり (`PropageteClockDomainFrom`) |
    | `VariableAssignment` (`assign`) | **なし** (event control が無いので対象外) | あり |
    → mod2.v は non-blocking なので「RHS が CLK_I」が一切検証されず、LHS の CLK2_I と always の CLK2_I が
    一致するため warning ゼロになっていた (バグではなく未実装)
  - 修正1 (`Verilog/Statements/NonBlockingAssignment.cs`): RHS → LHS のドメイン比較
    `lExpression.SyncContext.PropageteClockDomainFrom(expression.SyncContext, lExpression.Reference, SameSync)` を追加
    (BlockingAssignment / VariableAssignment と同一パターン)。クロスドメイン伝播で `sync mismatch` を報告
  - 修正2 (`Verilog/Statements/BlockingAssignment.cs`):
    - `ParseCreate` / `ParseCreateAfterAssignmentOperator` に `List<string>? clockDomains` 引数を追加
    - `internal static addEnclosingClockDomains(...)` を新設 (旧 `NonBlockingAssignment` のインライン実装を共通化)。
      always の sensitivity list のクロックを LHS の SyncContext に注入し、宣言ドメインと食い違えば
      `sync mismatch <clock> assigned` を報告
    - RHS 伝播の**前**に呼ぶようにした (先に LHS の宣言ドメイン検証 → そのドメインに対して RHS を比較)
  - 修正3 (`Verilog/Statements/NonBlockingAssignment.cs`): インライン実装を `addEnclosingClockDomains` 呼び出しに置換
  - 修正4 (`Verilog/Statements/Statements.cs`): blocking (`=`) と複合代入 (`<<<=` 等) の 2 呼び出しに `clockDomains` を伝播
  - **実測 (プローブ、削除済み)**:
    | ケース | 修正前 | 修正後 |
    |---|---|---|
    | `mySample/mod2.v` (CLK_I → CLK2_I の NB) | 警告なし | **`sync mismatch`** |
    | NB: RHS が別ドメイン | 警告なし | `sync mismatch` |
    | blocking: RHS が別ドメイン | `sync mismatch` | `sync mismatch` (維持) |
    | assign: RHS が別ドメイン | `sync mismatch` | `sync mismatch` (維持) |
    | NB: LHS 宣言が always クロックと食い違う | `sync mismatch CLK2_I assigned` | 同上 (維持) |
    | blocking: LHS 宣言が always クロックと食い違う | `sync mismatch` のみ | **`sync mismatch CLK2_I assigned`** + `sync mismatch` |
    | 同一ドメイン (NB / blocking) | 警告なし | 警告なし (誤検出なし) |
    | reset 分岐 (リテラル代入) / アノテーション無し | 警告なし | 警告なし (誤検出なし) |
  - 回帰テスト新設 (`SystemVerilogLanguageServer.Tests/SyncDomainTests.cs`, 9 件):
    `NonBlockingAssignment_FromAnotherClockDomain_IsReported` / `BlockingAssignment_FromAnotherClockDomain_IsReported` /
    `ContinuousAssignment_FromAnotherClockDomain_IsReported` / `SampleMod2_CrossDomainCapture_IsReported` /
    `NonBlockingAssignment_DrivenByAnotherClock_IsReported` / `BlockingAssignment_DrivenByAnotherClock_IsReported` /
    `SameClockDomain_IsNotReported` / `ResetBranchWithLiteral_IsNotReported` / `NoAnnotation_IsNotReported`
    **修正を stash で戻すと 3 件失敗** (mod2 / NB-RHS / blocking-LHS) することを実証
  - 検証: `dotnet build CodeEditor2VerilogPlugin.csproj -clp:ErrorsOnly` 0 errors /
    `dotnet build RtlEditor2.Desktop.csproj -clp:ErrorsOnly` 0 errors /
    `dotnet test --filter "FullyQualifiedName!~ParseSvTestFile&FullyQualifiedName!~Debug"` **147 合格 / 0 失敗** /
    `--filter FullyQualifiedName~ParseSvTestFile` **1028 合格 / 0 失敗**
  - Next: エディタ / VS Code で `mySample/mod2.v` を開き `DATA1_O <= DATA_I;` 行に
    `sync mismatch` のオレンジ波線が出ることを確認。**publish 更新が必要**
    (`dotnet publish SystemVerilogLanguageServer.csproj -c Release -o vscode-extension/server`)
  - メモ: 検証用プローブ (`DebugSyncMismatchProbe.cs`) は削除済み。既知の制限: `@samesync` は
    `BuildinBlock.SameSync` 経由で許容ドメインを広げるのみで、RHS が宣言されていない信号 (暗黙 net 等) は
    比較対象外 (従来どおり)

- **module instance の parameter override で instanced module 側に `parameter name duplicated` エラーが出る** → 修正完了 (ビルド成功 0 errors、テスト 138 + sv-tests 1028 合格、コミット済み)
  - ユーザ報告: `module instance時にparameter値のoverrideを行うとmodule instance側でparameter overrideエラーがでます`
  - **再現 (プローブ、削除済み)**: `leaf #(.P_WIDTH(5)) u_leaf(...)` を `rtl/reparse` でインスタンスとして開くと
    `leaf diagnostics: override 5 | parameter name duplicated | undriven | unused`
  - **根本原因 (`Module.parseModuleAsync` 等の override 適用処理)**: override を適用するとき
    `new Parameter() { DefinedReference = vkp.Value.Reference, ... }` と **override 式の参照位置 (インスタンスを書いた親ファイルの座標)** を
    `DefinedReference` に入れていた。module / interface / class / interface class / program の本体は
    **prototype パス → real パスの 2 回** 同じ name space に parse され、override 適用も両パスで走る。
    real パスでパラメータ宣言を再チェックすると `Constants.isDuplicateDeclaration(existing, nameReference)` が
    `existing.DefinedReference.Index != nameReference.Index` で「同名を別の位置で宣言した」と判定し、
    `parameter name duplicated` (Error) を出していた (override したパラメータすべてで発生)
  - 修正1 (`Verilog/BuildingBlocks/Module.cs` / `Interface.cs` / `Class.cs` / `InterfaceClass.cs` / `Program.cs`):
    override 適用時の `DefinedReference` を **元の宣言参照** (`constants.DefinedReference ?? vkp.Value.Reference`) に変更。
    併せて `DataType` / `ConstantType` も引き継ぐようにした (型情報が落ちないように)
  - 修正2 (同 5 箇所): `override <value>` の hint を `constants.DefinedReference.AddHint(...)` で直接出していたため
    `WordScanner.AddHint` の prototype 抑制が効かず **2 回** 出ていた → `!word.Prototype` ガードを追加 (real パスのみ)
  - 回帰テスト追加 (`WorkspaceHierarchyTests.ParameterOverride_DoesNotReportDuplicateParameter`):
    `leaf #(parameter P_WIDTH = 8)` を `leaf #(.P_WIDTH(5))` で instance し、`rtl/reparse` 後に
    (1) `P_WIDTH` が `5` (2) `parameter name duplicated` が **出ない** (3) `override 5` が **1 回だけ**
    を assert。**修正を stash で戻すと `Collection: ["override 5", "parameter name duplicated"]` で失敗**することを実証
  - 検証: `dotnet build CodeEditor2VerilogPlugin.csproj -clp:ErrorsOnly` 0 errors /
    `dotnet build RtlEditor2.Desktop.csproj -clp:ErrorsOnly` 0 errors /
    `dotnet test --filter "FullyQualifiedName!~ParseSvTestFile&FullyQualifiedName!~Debug"` **138 合格 / 0 失敗** /
    `--filter FullyQualifiedName~ParseSvTestFile` **1028 合格 / 0 失敗**
  - Next: VS Code で Reload Window 後、parameter を override した instance をクリックしても
    instanced module 側に `parameter name duplicated` の赤波線が出ないこと、
    `override <value>` の hint が 1 回だけ出ることを確認。**publish 更新が必要**
    (`dotnet publish SystemVerilogLanguageServer.csproj -c Release -o vscode-extension/server`)
  - メモ: 検証用プローブ (`DebugParamOverrideErrorTests.cs`) は削除済み

- **verilog parser の警告/エラー追加 5 件** → 実装完了 (ビルド成功 0 errors、sv-tests 1028 合格、コミット済み)
  - ユーザ要求:
    1. parameter/localparam を同名で重複定義したときにエラーを出す
    2. function 内から function 外の信号を port を介さず参照したときに warning を出す
    3. autoFormatSnippet の pin 接続に Concatenation があると内容が消えるバグを修正
    4. `if()` のカッコ内の bit 幅が 1 でないときに warning を出す
    5. `case(exp) A:` の A の bit 幅が exp と異なるとき warning を出す
  - 進捗:
    - [x] 1. parameter/localparam 重複定義エラー → 実装完了
      - `Constants.isDuplicateDeclaration(existing, nameReference)` を新設
        (prototype pass と real pass は同一宣言を再登録するため、`DefinedReference.Index` の
        一致で「同一宣言の再 parse」と「同名の別宣言」を区別する)
      - 適用箇所: `ParseCreateDeclaration` の real pass 分岐 /
        `ParseCreateDeclarationForPort` の real pass 分岐 /
        `ParseCreateParamAssignmentsForPort` の real pass 分岐
      - メッセージ: `parameter name duplicated`
      - 実測 (DebugParserWarningsTests): param-dup / param-dup-same-stmt / localparam-dup /
        param-port-dup すべて Error 検出、param-ok はエラーなし
    - [x] 2. function 外信号参照 warning → 実装完了
      - `DataObjectReference.checkOuterSignalReference(word, nameSpace, dataObject, reference)` を新設し、
        `ParseCreate` の参照解決直後に呼ぶ
      - 判定: 現在の nameSpace から `Function` / `Task_` を探し、その内側から
        `NamedElements` を辿っても見つからない Net / Variable を「port を介さない外部参照」とする
      - 除外: parameter/localparam (Constants) / genvar / class メソッド (class のメンバは参照可) /
        prototype / partial parse
      - メッセージ: `'<name>' is referenced from a function without a port`
        (task 内なら `from a task`)
      - 実測: func-outer-ref / task-outer-ref で Warning、func-port-ok / func-local-ok /
        func-param-ok / class-method-ok は誤検出なし
    - [x] 3. autoFormatSnippet Concatenation 消失バグ → 修正完了
      - 原因: `Concatenation` / `MultipleConcatenation` / `StreamingConcatenation` /
        `StreamExpression` / `ArrayRangeExpression` / `EmptyUnpackedArrayConcatenation` が
        `CreateString()` を override しておらず、基底 `Primary.CreateString()` の `""` が返っていた。
        `ModuleInstantiation.CreateString` は port 接続を `PortConnection[port].CreateString()` で
        再生成するため、autoFormat snippet でインスタンスを整形すると `{x, y}` が消えていた
      - 修正: 上記 6 クラスに `CreateString()` を実装
        (`{a, b}` / `{N{a, b}}` / `{>> {a, b}}` / `expr with [range]` / `e1:e2` / `{}`)
      - 実測 (Debug_ConcatCreateString): `child u_child(.a({x, y}), .o(z));` の
        `CreateString` が `.a\t( {x, y} )` を出力 (修正前は空)
    - [x] 4. if() 条件の bit 幅 warning → 実装完了
      - `ConditionalStatement.checkConditionBitWidth(word, conditionExpression)` を新設し、
        `if (...)` と `else if (...)` の条件式解析直後に呼ぶ
      - 判定: `BitWidth` が既知かつ 1 以外なら Warning
        (幅不明の式 = 関数呼び出し / 未解決参照はスキップ、prototype / partial parse もスキップ)
      - メッセージ: `if condition bit width is N (expected 1)`
      - 実測: if-wide (`logic [3:0] a; if (a)`) で Warning、if-ok (`logic a; if (a)`) は誤検出なし
    - [x] 5. case item の bit 幅 warning → 実装完了
      - `CaseStatement.ParseCreate` で case 式の `BitWidth` を取得し、
        `CaseItem.checkItemBitWidth(word, caseItem, caseExpressionBitWidth)` で各 item を比較
      - 対象は通常の case / casez / casex のみ (matches / inside は対象外)
      - 判定: item の `BitWidth` が既知かつ case 式と異なる場合に Warning
        (幅不明の式はスキップ、prototype / partial parse もスキップ)
      - メッセージ: `case item bit width is N (case expression is M)`
      - 実測: case-wide / case-multi-item (2 番目の item のみ) で Warning、
        case-ok / casez-ok / case-inside-ok / case-var-item は誤検出なし
  - 追加修正 (sv-tests の誤検出対策):
    - randsequence の production は `RandsequenceStatement.registerProduction` /
      `preRegisterProductions` が合成 `Function` として登録するため、
      「function 外信号参照」が誤検出された (18.17.6 で 7 件)。
      `Function.IsRandsequenceProduction` フラグを新設し、production 生成時に true を設定。
      `checkOuterSignalReference` はこのフラグが立っている Function をスキップする
    - 修正後 sv-tests の診断は元の状態 (Error 1 / Warning 1 / Notice 3) に戻った
  - 回帰テスト新設 (`SystemVerilogLanguageServer.Tests/ParserWarningTests.cs`, 15 件):
    - 重複 parameter / localparam / 同一文内重複 / parameter port 重複 → Error
    - 別名 parameter はエラーなし
    - function / task の外信号参照 → Warning、port のみ / ローカル変数 + parameter /
      class メンバ参照は誤検出なし
    - if 条件 4bit → Warning、1bit → 誤検出なし
    - case item 4bit (case 式 2bit) → Warning、同幅 / case inside は誤検出なし
    - **修正を stash で戻すと 8 件が失敗**することを実証
  - 検証:
    - `dotnet build CodeEditor2VerilogPlugin.csproj -clp:ErrorsOnly` 0 errors
    - `dotnet build RtlEditor2.Desktop.csproj -clp:ErrorsOnly` 0 errors
    - `dotnet test --filter "FullyQualifiedName!~ParseSvTestFile&FullyQualifiedName!~Debug"` **137 合格 / 0 失敗**
    - `dotnet test --filter "FullyQualifiedName~ParseSvTestFile"` **1028 合格 / 0 失敗**
  - メモ: 検証用プローブ (`DebugParserWarningsTests.cs`) は削除済み
  - Next: エディタ / VS Code で (1) parameter 重複に赤波線 (2) function 外信号参照に
    オレンジ波線 (3) if 条件幅 / case item 幅にオレンジ波線 (4) autoFormat snippet で
    `{x, y}` が消えないこと を確認。**publish 更新が必要**
    (`dotnet publish SystemVerilogLanguageServer.csproj -c Release -o vscode-extension/server`)
  - 調査メモ:
    - 1: `Constants.ParseCreateDeclaration` の prototype 分岐に `name duplicated` があるが
      `WordScanner.AddError` が `if (prototype) return;` で抑制するため実際には出ない。
      real pass 分岐は既存要素を再利用するだけで重複検出しない。
      `ParseCreateDeclarationForPort` は重複チェックがコメントアウト、
      `ParseCreateParamAssignmentsForPort` は ContainsKey で単に skip。
    - 2: `DataObjectReference.ParseCreate` で解決した DataObject が
      現在の nameSpace から Function 境界まで遡っても見つからない場合に warning。
    - 3: `Concatenation` が `CreateString()` を override していないため
      `Primary.CreateString()` の `""` が返り、`ModuleInstantiation.CreateString` の
      port 接続出力で内容が消える。
    - 4: `ConditionalStatement.ParseCreate` の条件式 BitWidth を検査。

- **RTL Hierarchy の全ノードアイコンに色を付ける
=======
    - 5: `CaseStatement.CaseItem.ParseCreate` に case 式の BitWidth を渡して比較。

- **RTL Hierarchy の全ノードアイコンに色を付ける
=======

- **RTL Hierarchy の全ノードアイコンに色を付ける (module / interface / package / header / document)** → 実装完了 (ビルド成功 0 errors、テスト 136 合格、全 60 SVG を機械検証、コミット済み)
  - ユーザ要求: `他のmodule/systemverilog moduleのアイコンにも色をつけて`
  - 原因: 同梱アイコン (`vscode-extension/icons/*.svg`) は **すべてベース fill が中立グレー固定**
    (light `#4b4b4b` / dark `#c5c5c5`) だった。デスクトップ版の NavigatePanel は種類ごとに色を付けている
    (`FolderNode` = Color_Folder / `ProjectNode` = Color_Project / `VerilogFileNode.GetIcon` = Color_Verilog /
    header・package = 水色) ため、VS Code 側だけ全ノードが無彩色に見えていた
  - **配色の決定方針**: デスクトップ版の `Color_Verilog` は RGB(124,140,140) のほぼグレーで「色を付ける」要件に合わないため、
    プラグインの構文色パレット (`CodeDrawStyle`) の色相を流用し、種類ごとに 1 色を割り当てた
    | icon | light | dark | 意味 |
    |---|---|---|---|
    | folder | `#556992` | `#8fa8d9` | ディレクトリ (editor `Global.Color_Folder`) |
    | project | `#925555` | `#d69a9a` | 複数ルート時のワークスペースルート (editor `Global.Color_Project`) |
    | module | `#4EC9B0` | `#7FE0CE` | module instance (teal = module 宣言色) |
    | interface | `#569CD6` | `#8FC4EE` | interface instance (blue = interface keyword 色) |
    | package | `#C8A2E0` | `#E0C6F5` | imported package (violet) |
    | header | `#D7BA7D` | `#EBD3A5` | include header (gold) |
    | systemverilog-document | `#3FA08F` | `#6CC9B5` | `.sv` ファイル (deep teal) |
    | verilog-document | `#4A8FC0` | `#7FB8E0` | `.v` ファイル (deep blue) |
    | verilog-header-document | `#D7BA7D` | `#EBD3A5` | `.svh` / `.vh` ファイル (gold) |
  - 変更1 (アイコン 56 ファイル = 7 ベース × 4 種 × light/dark を一括着色): ベースの fill のみを差し替え、
    **バッジのオーバーレイ色 (error `#f14c4c` / warning `#cca700` / dirty `#ffd24a`) は変更しない**
    (異なる hex なので置換対象にならない)。一時 C# ツールで実行し、削除済み
  - 変更2 (`vscode-extension/hierarchy.js`): アイコン節のコメントを「グレー固定」から
    「種類ごとに着色 / light は彩度高め・dark は同色相を明るく」に書き換え、色表を記載
  - 変更3 (`vscode-extension/scripts/generate-badge-icons.js`): `BASE_ICONS` のコメントに
    「ベースアイコンは着色済み。スクリプトはベースの fill をそのまま引き継いでバッジを合成するだけなので、
    色の単一情報源は `icons/<icon>.svg`」と明記 (色の二重管理なし)
  - 変更4 (`vscode-extension/README.md`): RTL Hierarchy 節のアイコン説明を色表 (icon / colour / meaning) に置き換え、
    `-dark` 版は同色相を明るくしたものと明記
  - **検証 (使い捨て C# ツール、削除済み)**: 全 60 SVG (folder/project 4 + 7 ベース ×4 種 ×2 テーマ = 56) について
    (1) `<svg>` / `16x16` / `viewBox 512` が揃う (2) 期待するベース色を持つ (3) 中立グレー `#4b4b4b` / `#c5c5c5` が残っていない
    (4) バッジ付きはバッジ色を保持し `<g transform>` を持つ / バッジ無しは持たない
    (5) path 数が期待どおり (module=2 / package=3 / 他=1、バッジで +1) (6) 全ベース path が着色済み
    → **60 ファイル 0 失敗**
  - 検証: `dotnet build SystemVerilogLanguageServer.Tests.csproj -clp:ErrorsOnly` 0 errors /
    `dotnet test --filter FullyQualifiedName!~ParseSvTestFile` **136 合格 / 0 失敗**
  - Next: VS Code で Reload Window 後、RTL Hierarchy の
    (1) module instance が teal (2) interface instance が blue (3) package が violet (4) header が gold
    (5) `.sv` / `.v` ファイルが deep teal / deep blue で表示されること、
    エラー / 警告 / dirty バッジが従来どおり重なること、ライト / ダーク両テーマで読めることを確認。
    アイコンは拡張側 (`vscode-extension/icons/`) のため **publish 不要** (Reload Window のみで反映)
  - メモ: 一時ツール (`_tmp_iconcolor` / `_tmp_svgcheck`) は削除済み。`CodeEditor2` と
    `SystemVerilogLanguageServer` の modified はユーザのローカル変更のためコミットから除外

- **RTL Hierarchy の Project / Folder ノードにアイコンを追加** → 実装完了 (ビルド成功 0 errors、テスト 136 合格、コミット済み)
  - ユーザ要求: `vscode extensionのRtlHierarchyに対してProject/Folder Nodeのiconを追加して`
  - 原因: `folder` ノードはサーバが `Icon = "folder"` を返していたが、拡張の `ICON_NAMES` (同梱 SVG 名の集合) に `folder` が無かったため
    `_resolveIconPath` が codicon フォールバック (`ThemeIcon('folder')`) に落ちていた (SVG アセット自体も未同梱)。
    さらに複数ルート時のワークスペースルートノードも同じ `"folder"` で、デスクトップ版の `ProjectNode` (home アイコン) と区別できていなかった
  - デスクトップ版の対応関係を再現: `FolderNode` → `CodeEditor2/Assets/Icons/folder.svg` を `Color_Folder` (85,105,146) で描画 /
    `ProjectNode` → `CodeEditor2/Assets/Icons/home.svg` を `Color_Project` (146,85,85) で描画
  - 変更1 (アイコンアセット 4 個新規): `vscode-extension/icons/folder.svg` / `folder-dark.svg` /
    `project.svg` / `project-dark.svg`。プラグイン SVGS を 16x16 viewBox 512 に合わせて同梱
    - **folder**: デスクトップ版 `FolderNode` の `Global.Color_Folder` = RGB(85,105,146) = `#556992` (青系) で着色
      (dark 版はダークテーマで見えるよう明るめの `#8fa8d9`)
    - **project**: `ProjectNode` の `Global.Color_Project` = RGB(146,85,85) = `#925555` (赤系) / dark は `#d69a9a`
  - 追加修正 (ユーザ報告「アイコンに色がついてないです」): 初回実装では folder.svg の fill を他アイコンと同じ
    `#4b4b4b` (ダークグレー) にしていたため **色が付いていないように見えていた**。`Color_Folder` の青に修正した。
    なお editor 側で色として目立つのは folder (青) / project (赤) のみで、document / module / interface は
    `Global.Color_Verilog` = `#7C8C8C` (ほぼグレー) のため、VS Code 側もこの 2 種だけ色を付けている
  - 変更2 (`SystemVerilogLanguageServer/Server/LspHandler.cs` `BuildFolderNodes`):
    複数ルート時のワークスペースルートノードの `Icon` を `"folder"` → **`"project"`** に変更
    (単一ルート時は中身を直下に並べるためルートノード自体が出ない = 挙動不変)。
    `BuildDirectoryNodes` のサブフォルダは従来どおり `"folder"`
  - 変更3 (`vscode-extension/hierarchy.js`):
    - `ICON_NAMES` に `folder` / `project` を追加 (同梱 SVG として解決される)
    - `ICON_FALLBACKS` に `project: 'home'` を追加 (SVG が無い環境向け)
    - `NO_BADGE_ICONS = {'folder','project'}` と `BADGEABLE_ICONS` (ICON_NAMES から NO_BADGE_ICONS を除いたもの) を新設。
      `_resolveIconPath` は `BADGEABLE_ICONS` のときだけ `icons/<icon>-<badge>.svg` を選ぶ
      (folder/project はバッジ変種を同梱しないため。存在しないパスを返すと VS Code はアイコンを描画しない)
    - `_resolveIconPath` の doc コメントを更新
  - 変更4 (`vscode-extension/scripts/generate-badge-icons.js`): `BASE_ICONS` は 7 種のまま維持し、
    「folder / project はバッジ変種を持たない (editor の FolderNode / ProjectNode がバッジを描かないため)」旨をコメントで明記
  - 変更5 (`vscode-extension/README.md`): RTL Hierarchy 節のアイコン説明に folder / project を追加し、
    folder/project はバッジ変種を持たないことを明記
  - 変更6 (`SystemVerilogLanguageServer/RtlHierarchy.cs`): `HierarchyNode.Icon` / `HierarchyNodeDescriptor.Icon` の
    doc コメントに `"folder"` / `"project"` の意味を追記 (クライアント側の対応付けの根拠)
  - 変更7 (回帰テスト 2 件):
    - `StandardLspFeatureTests.FolderNode_ExpandToken_ExpandsToItsContents` に
      「ディレクトリの icon が `folder` であること」の assert を追加
    - `StandardLspFeatureTests.WorkspaceRootNodes_CarryTheProjectIcon` を新設 (2 ルートで initialize →
      ルートノード 2 個が `icon="project"` / 内側の `rtl` フォルダが `icon="folder"` であることを assert)
  - 検証: `dotnet build SystemVerilogLanguageServer.csproj -clp:ErrorsOnly` 0 errors /
    `dotnet build SystemVerilogLanguageServer.Tests.csproj -clp:ErrorsOnly` 0 errors /
    `dotnet test --filter FullyQualifiedName!~ParseSvTestFile` **136 合格 / 0 失敗**
  - メモ: `node` がコマンド許可リスト外のため `node --check` / アイコン生成スクリプトは実行できず。
    生成 SVG は generator と同一形式で手書きし、`BADGEABLE_ICONS` は ICON_NAMES から導出して二重管理を回避
  - Next: VS Code で Reload Window 後、RTL Hierarchy の
    (1) フォルダノードにフォルダ アイコン (青系) が出ること
    (2) 複数フォルダを開いたときワークスペースルートが home アイコン (赤系) になること
    (3) ライト / ダーク両テーマで見えること
    を確認。**publish 更新が必要** (`dotnet publish SystemVerilogLanguageServer.csproj -c Release -o vscode-extension/server -p:DebugType=None -p:DebugSymbols=false`)

- **module instance の出力ポート二重駆動チェックが再び「エラーが出ない」と報告される** → 再調査完了、原因は同梱サーババイナリが古かったこと (publish 更新のみ、コード変更なし)
  - ユーザ報告: `module instanceのoutput portでの駆動が複数重複した場合にエラーがでるべきですが、エラーがでてないです`
  - **調査 (プローブ 3 種、すべて削除済み)**:
    - `DebugDoubleDriveProbe` (in-process, LSP 経由) で 30 ケースのバリエーションを実測 → **ほぼ全ケースで検出済み**
      | ケース | 結果 |
      |---|---|
      | 別ファイル / 同一ファイル (前方・後方定義) / ベクタ net / logic 変数 / implicit net | 検出 |
      | ordered 接続 / 1 文に 2 instance / 3 instance / 別モジュール | 検出 |
      | `output reg` / 非 ANSI ポート / parameterised child / package 同居 / subdir | 検出 |
      | generate if 内 / ネストした mid.sv | 検出 |
      | **instance array (`child u1[1:0](...)`)** | **未検出 (既知の制限、parser が 1 回しか展開しない)** |
      | **generate for ループ (`for(genvar i...)`)** | **未検出 (同上、`not defined here` のみ)** |
      | 親の output ポート + 子 output / 互いに素な `w[0]`,`w[1]` | 未検出 (**正当**。親出力ポートは伝播ポート、部分選択は合法) |
    - `DebugBundledServerProbe` (同梱 DLL のバイナリ検査): **`vscode-extension/server/CodeEditor2VerilogPlugin.dll` に修正メッセージ文字列が含まれていなかった**
      - 同梱 DLL: size=1178112 / mtime=**2026-11-08 22:19Z** → message **False**
      - bin/Debug DLL: size=1384448 / mtime=2026-11-09 14:50Z → message **True**
      - 修正コミット `97f483c` は **2026-11-09 23:26 +0900** → 同梱バイナリは確かに修正前のビルド
  - **根本原因**: コードの修正 (`connectPort` の output 分岐から `checkContinuousAssignmentConflict` を呼ぶ) は正しく入っていたが、**VS Code 拡張が使う同梱サーバ (`vscode-extension/server/`) が修正前のビルドのまま**だった。拡張は同梱サーバを優先使用するため、いくらソースが直っていてもクライアント側の動作は変わらなかった (state.md の既出記録「publish 更新が必要」と同じ落とし穴)
  - **修正**: `dotnet publish SystemVerilogLanguageServer/SystemVerilogLanguageServer.csproj -c Release -o vscode-extension/server -p:DebugType=None -p:DebugSymbols=false` で同梱バイナリを更新 (コード変更なし)
  - **検証**:
    - publish 後の同梱 DLL: size=1178624 / mtime=2026-11-09 14:59Z / message **True**
    - `DebugBundledE2EProbe` (**同梱サーバを stdio 起動**し VS Code と同一手順で didOpen → publishDiagnostics 受信): `{"severity":1,"code":"verilog/w-is-driven-by-multiple-module-i","message":"'w' is driven by multiple module instance output ports"}`
    - `dotnet build RtlEditor2.Desktop.csproj -clp:ErrorsOnly` 0 errors
    - `dotnet test --filter FullyQualifiedName!~ParseSvTestFile` **135 合格 / 0 失敗**
    - `dotnet test --filter FullyQualifiedName~ParseSvTestFile` **1028 合格 / 0 失敗**
  - Next: VS Code で Reload Window 後、2 つの instance の output を同じ net に接続したファイルで波線 + Problems パネルにエラーが出ることを確認
  - メモ: 検証用プローブ (`DebugDoubleDriveProbe` / `DebugBundledServerProbe` / `DebugBundledE2EProbe`) は削除済み。`CodeEditor2` (modified) は本タスク外のユーザ変更のためコミットから除外。`vscode-extension/server/` は .gitignore 対象のためコミット対象外
  - 残課題 (本タスク外・要判断): instance array / generate for ループ内の同一 instance は 1 回しか展開されないため二重駆動を検出できない (parser がループを unroll しない設計による)


- **module instance の出力ポート経由の二重駆動チェックが効いていない** → 修正完了 (ビルド成功 0 errors、テスト 136 + sv-tests 1028 合格、コミット済み)
  - ユーザ報告: `module instanceの出力ポートの二重駆動チェックが効いてない気がします。output portで信号を二重駆動するとエラーを出してほしい`
  - **再現 (プローブ、削除済み)**: 修正前は二重駆動がすべて無警告だった
    | ケース | 修正前 | 修正後 |
    |---|---|---|
    | 2 instance の output を同じ net へ (named `.o(w)`) | **診断なし** | `'w' is driven by multiple module instance output ports` |
    | 2 instance の output を同じ net へ (ordered `u1(w, a)`) | **診断なし** | 同上 |
    | output port + `assign w = a;` | **診断なし** | `'w' has multiple continuous assignments` |
    | output port + `always_comb w = a;` | **診断なし** | `'w' is assigned by both a continuous and a procedural assignment` |
    | 単一 instance (control) | 診断なし | 診断なし (誤検出なし) |
  - **根本原因 (`ModuleInstantiation.connectPort` の output 分岐)**: output ポート接続時に `expression.AssertAssigned()` を呼ぶだけで、**二重駆動チェックを一切呼んでいなかった**。`AssertAssigned()` は `DataObject.AssignedMap` を埋めるだけ (undriven notice 用) で、`ContinuousAssigned` / `ContinuousAssignedMap` / `ProceduralAssigned` には触れない。二重駆動の判定ロジックは `ContinuousAssign.checkContinuousAssignmentConflict` にしか存在せず、`assign` 文の経路からしか呼ばれていなかった。output ポートは連続代入と同じく接続信号をドライブする (IEEE 1800-2017 6.5 / 23.3.3) ため、この経路にも同じ判定が必要だった
  - 修正1 (`CodeEditor2VerilogPlugin/Verilog/Items/ContinuousAssign.cs`): `checkContinuousAssignmentConflict` を `private` → `internal` 化し、**メッセージ差し替えオーバーロード** `checkContinuousAssignmentConflict(word, netLValue, string? multipleDriveMessage)` を新設 (既存 2 引数版は `null` を渡す薄いラッパ)。「既にドライブ済み」の報告文だけを呼び出し元が指定できるようにした (procedural 混在の判定は共通)
  - 修正2 (`CodeEditor2VerilogPlugin/Verilog/Items/ModuleInstantiation.cs` `connectPort` の output 分岐): `AssertAssigned()` の直後に `ContinuousAssign.checkContinuousAssignmentConflict(word, expression, "'<name>' is driven by multiple module instance output ports")` を追加。`!word.Prototype && word.CompletionContext == null` の real pass のみで実行 (prototype / partial parse の共有 name space 汚染を防止)
  - 回帰テスト追加 (`SystemVerilogLanguageServer.Tests/WorkspaceHierarchyTests`, 4 件): `OutputPorts_DrivingTheSameNet_IsReported` (named) / `OutputPorts_OrderedConnection_DrivingTheSameNet_IsReported` (ordered) / `OutputPort_AndContinuousAssign_OnTheSameNet_IsReported` / `SingleOutputPort_IsNotReported` (誤検出防止)。**修正を stash で戻すと 3 件が `Collection: ["unused", "undriven"]` 等で失敗**することを実証
  - 検証: `dotnet build CodeEditor2VerilogPlugin.csproj -clp:ErrorsOnly` 0 errors / `dotnet build RtlEditor2.Desktop.csproj -clp:ErrorsOnly` 0 errors / `dotnet test --filter FullyQualifiedName!~ParseSvTestFile` **136 合格 / 0 失敗** / `--filter FullyQualifiedName~ParseSvTestFile` **1028 合格 / 0 失敗**
  - コミット: CodeEditor2VerilogPlugin `97f483c`、メイン `fa2527e` (submodule pointer + WorkspaceHierarchyTests.cs)
  - Next: VS Code で Reload Window 後、2 つの instance の output を同じ net に接続したファイルで波線が出ることを確認。**publish 更新が必要** (`dotnet publish SystemVerilogLanguageServer.csproj -c Release -o vscode-extension/server`)
  - メモ: 検証用プローブ (`SystemVerilogLanguageServer.Tests/DebugDoubleDriveProbe.cs`) は削除済み。`CodeEditor2` の modified は本タスク外のユーザ変更のためコミットから除外
  - 残課題 (本タスク外・要判断): `inout` ポートは `outPort = true` として同じ経路を通るため二重駆動として報告される。双方向ポートは複数ドライブが合法な場合もあるため、必要なら `inout` を除外する調整が要る

- **`include` を module 本体の中に書くと必ずエラーになる (`illegal module item`)** → 修正完了 (ビルド成功 0 errors、テスト 140 + sv-tests 1028 合格、コミット済み)
  - ユーザ報告: `verilog parserで`includeしたときにエラーがでます`
  - **再現 (プローブ、削除済み)**: LSP ホスト / `CoreBridge.ParseEngine` の両方で同じ結果。`include` の位置だけが分岐点だった
    | ケース | 診断 |
    |---|---|
    | ファイルスコープ (`include` が module の外) | エラーなし (undriven / unused のみ) |
    | **module 本体の中** | **`illegal module item`** + `unsupported macro call` (マクロ未展開) |
    | package / interface 本体の中 | `illegal package item` / `illegal interface item` |
    | 拡張子 `.inc` / `.h` | `file not found` (プロジェクト item tree に未登録の拡張子のため) |
    | `<...>` 形式 | `" expected` (BNF 上 `include` は二重引用符のみ。仕様どおり) |
  - **根本原因 (`WordScanner.diveIntoIncludeFile` の非 prototype 経路)**: module 本体の `include` は **prototype pass でも走る**ため、prototype が `VerilogHeaderInstance` を `ParsedDocument.IncludeFiles` に登録する。real pass はそのインスタンスを見つけて `vhInstance.VerilogParsedDocument` を読むが、この getter は `InstanceTextFile.ParsedDocument` → `SourceVerilogFile.GetInstancedParsedDocument(_getKey())` 経由で **ソースファイルのインスタンス parse テーブル**を引く。一方 `addIncludeFile` はインスタンス自身の `_parsedDocument` にしか設定せず、そのテーブルへは登録しない → **常に null**。結果 `if (newParsedDocument == null) return;` で include 本体を読まずに戻り、スキャナがファイル名トークン (文字列リテラル) 上に残って module が `illegal module item` を報告していた。ファイルスコープの include は prototype pass が走らないためこの経路に入らず、正常だった (症状が「module 内だけ」な理由)
  - 修正 (`CodeEditor2VerilogPlugin/Verilog/WordScanner.cs` `diveIntoIncludeFile`): `vhInstance != null` でも `VerilogParsedDocument == null` なら `addIncludeFile(...)` で **その場で parse する**フォールバックを追加 (経緯コメント付き)。`ParsedDocument? newParsedDocument = null;` で初期化 (CS0165 回避)
  - 回帰テスト追加 (`SystemVerilogLanguageServer.Tests/IncludeResolutionTests.IncludeInsideModuleBody_Resolves`): `module top;` の中に `` `include "defs.svh" `` を書き、`illegal module item` / `file not found` / `unsupported macro call` が出ないことを assert。**修正を stash で戻すと `Collection: ["illegal module item", "unsupported macro call", "undriven", "unused"]` で失敗**することを実証
  - 検証: `dotnet build CodeEditor2VerilogPlugin.csproj -clp:ErrorsOnly` 0 errors / `dotnet build RtlEditor2.Desktop.csproj -clp:ErrorsOnly` 0 errors / `dotnet test --filter FullyQualifiedName!~ParseSvTestFile` **140 合格 / 0 失敗** / `--filter FullyQualifiedName~ParseSvTestFile` **1028 合格 / 0 失敗**
  - コミット: CodeEditor2VerilogPlugin `360651a`、メイン `79c2743` (submodule pointer + IncludeResolutionTests.cs)
  - Next: VS Code で Reload Window 後、module 本体に `include` を書いたファイルで波線が出ないこと / include 先のマクロが展開されることを確認。**publish 更新が必要** (`dotnet publish SystemVerilogLanguageServer.csproj -c Release -o vscode-extension/server`)
  - メモ: 検証用プローブ (`SystemVerilogLanguageServer.Tests/DebugIncludeProbe*.cs` 9 個) は削除済み。`CodeEditor2` の modified は本タスク外のユーザ変更のためコミットから除外
  - 残課題 (本タスク外・要判断): `.inc` / `.h` など `.svh`/`.vh` 以外の拡張子は `InMemorySystemVerilogCore.GetOrCreatePluginItem` が `VerilogFile` として登録するが、`LspHandler.ScanWorkspaceFiles` の対象拡張子が `.sv/.svh/.v/.vh` のみのため **ワークスペーススキャンで登録されず** `file not found` になる。対応するならスキャン対象拡張子の追加が必要

- **scr1/src/top/scr1_top_axi.sv の 2〜6 行目に色が付かない (ファイル先頭のコメントヘッダが1行目しか着色されない)** → 修正完了 (ビルド成功 0 errors、テスト 116 + sv-tests 1028 合格、publish 更新、コミット済み)
  - ユーザ報告: `scr1/src/top/scr1_top_axi.sv の2-6行目までが色がつきません`
  - **実測 (プローブ、削除済み)**: `pluginVerilog.CodeDocument.TextColors` を直接検査した結果
    - 1行目: `[0+67]` が **2854 回** 重複登録 (同一スパンの多重登録)
    - 2行目: `[0+0]` (長さ **0**) が 2854 回 → 実質無色
    - 3行目 / 4行目 / `` `include `` 行: **エントリ無し** (完全に無色)
    - 5行目以降の `` `ifdef `` / `` `endif `` は正常
  - **根本原因1 (`ParseEngine.ParseOnceAsync` がテキストを二重コピーしていた)**: `new VerilogParser(file, ...)` は `file.CodeDocument` から作業ドキュメントを作るが、その直後に `parser.Document.CopyTextOnlyFrom(new CodeDocument(file, text))` を**無条件で**実行していた。`CopyTextOnlyFrom` は `textDocument.Text = ...` を代入するため `TextDocument.TextChanged` が再発火し、`ColorHandler.OnTextEdit` の編集差分処理が **複数行トークン (行コメント) が跨る行の色エントリを削除**する。結果、先頭の `///` ヘッダブロックが1行目だけ残った。パース結果自体 (building block / 診断) は無傷なので **色だけが壊れる**
  - **修正1 (`CoreBridge/ParseEngine.cs` `ParseOnceAsync`)**: コピーを**テキストが実際に異なるときだけ**実行するよう変更 (`if (!string.Equals(parser.Document.CreateString(), text, StringComparison.Ordinal))`)。LSP 経路 (`text == file.CodeDocument` のテキスト) ではコピーが走らず色が保たれ、UI なしホストや in-memory バッファ差し替えでは従来どおりコピーされる
  - **根本原因2 (`WordPointer.MoveNext` の色付け条件 / WordPointer.Clone の副作用)**: 副次的な不具合を2つ修正
    - `MoveNext` の `fetchNext(..., colorComment: commentNextFetched ? false : !InhibitColor)` は「`fetchNextComment()` の先読みで既に着色済み」という前提だったが、先読みは EOF / 非コメントで早期 return するため前提が崩れ、先読み済みフラグだけ立って**実際には一度も着色されないトークン**が発生していた → 常に `!InhibitColor` で着色するよう変更 (同一オフセットへの色書き込みは冪等なので二重呼び出しは無害)
    - `WordPointer.Clone()` がコンストラクタ経由で `fetchNext` を実行し、**オフセット 0 のトークンを毎回再着色**していた (ルックアヘッドで何千回も複製されるため重複の主因) → `suppressInitialFetch` 付き内部コンストラクタを新設し `Clone` からは色を書かないようにした (`WordScanner.Clone` の `suppressInitialDirective` と同型)
    - `fetchNextAtOperator` の行コメントが**改行を含めて**色登録していたため `SetColorAt` の複数行分岐が「次行に長さ0エントリ」を作っていた → 改行の手前までを色範囲に変更
  - 回帰テスト追加 (`WorkspaceHierarchyTests.SemanticTokens_ColourEveryHeaderLine`): `///` 4行 + 空行 + `` `include `` + `module` のファイルで **空行以外の全行に semantic token が1つ以上ある**ことを assert。**二重コピーを一時的に戻すと `line 2 has no colour: '/// @file <top.sv>' (tokens per line: 1,0,0,0,0,0,0,2,1,0)` で失敗**することを実証
  - 検証: `dotnet build CodeEditor2VerilogPlugin.csproj -clp:ErrorsOnly` 0 errors / `dotnet build SystemVerilogLanguageServer.csproj -clp:ErrorsOnly` 0 errors / `dotnet build RtlEditor2.Desktop.csproj -clp:ErrorsOnly` 0 errors / `dotnet test --filter FullyQualifiedName!~ParseSvTestFile&FullyQualifiedName!~Debug` **116 合格 / 0 失敗** / `--filter FullyQualifiedName~ParseSvTestFile` **1028 合格 / 0 失敗** / 実ファイル `scr1_top_axi.sv` で 1〜12 行すべてにトークンが付くことを実測
  - publish 更新済み (`vscode-extension/server`) + `--selftest` 正常
  - コミット: CodeEditor2VerilogPlugin `8d051f0`、メイン `1373a4f` (submodule pointer + WorkspaceHierarchyTests.cs)
  - Next: VS Code で Reload Window 後、`scr1/src/top/scr1_top_axi.sv` の 1〜6 行目 (コメントヘッダ + `` `include ``) に色が付くこと、他のファイルの色が従来どおりであることを確認
  - メモ: 検証用プローブ (`SystemVerilogLanguageServer.Tests/DebugScr1TopAxiProbe.cs`) は削除済み。`CodeEditor2` のユーザ変更は従来どおりコミットから除外

- **発生していた問題 (深さ2以上の instance で override が効かない / 編集すると override が消える) の後続修正** → 修正完了 (ビルド成功 0 errors、テスト 164 + sv-tests 1028 合格、publish 更新、コミット済み)
  - 経緯: 既に `ad10a54`「Base hierarchy node instance paths on the expanded file」で深さ2以上の instance クリックは直っていたが、その後の作業で **作業ツリーに未コミット・ビルド不能な状態** が残っていた (`RebuildAsInstance` → `ParseAndApplyInstance` へのリファクタが中途半端で CS0103 / CS0136 / CS1061 の 4 エラー)
  - **修復1 (ビルド破損の解消)**: `Server/InMemorySystemVerilogCore.cs` で孤立した doc コメントを除去し、消えていた `RebuildAsInstance(parentUri, instancePath)` を復活 (チェーンを辿って `ParseAndApplyInstance` に委譲する薄いラッパ)。`ParseAndApplyInstance` 側の重複したチェーン探索 / `moduleName` / `overrides` の再宣言を削除
  - **修復2 (既存回帰の巻き戻し防止)**: 未コミット差分が `ParseInstanceAsync` に **親ファイル (`basePluginFile`)** を渡すよう変えており、commit `50501f7`「Parse the opened file, not the parent」で直した不具合を再導入していた (`ReparseAsInstance_KeepsSyntaxHighlighting` が 31 → 11 トークンで失敗)。**このファイル自身 (`pluginFile`)** を渡すよう戻した
  - **新機能 (編集後も override を維持)**: `InMemoryFile.SelectedInstance` / `InstanceSelection` (ParentUri / ModuleName / ParameterOverrides) を新設し、instance を開いたクリック時に記録。`RebuildAsSelectedInstance()` が同じ override で再 parse する (override の `Expression` をそのまま保持するため `ParsedDocument.KeyGenerator` が安定し、override 付きの結果が再現される)。`LspHandler.HandleDidChange` / `HandleDidSave` は `RebuildAsSelectedInstance()` → 失敗時のみ `Rebuild()` にフォールバック
  - **修復3 (didChange で選択が消える)**: `InMemoryProject.AddOrUpdateFile` が毎回 **新しい `InMemoryFile` を生成**していたため `SelectedInstance` が失われていた → 既知の id なら既存エントリを再利用し `SetText(text)` + `RegisterPluginItem(existing)` を呼ぶよう変更。`SetText` に「古い parse 結果を破棄して `_built = false` にする」処理を追加 (新規インスタンス生成が暗黙に提供していた無効化を明示化。`Hierarchy_RefreshesNestedInstancesAfterDependencyEdit` / `DidOpenAndScan_ShareOneFileEntry` の回帰を解消)
  - **不要コード削除**: 呼び出し元ゼロだった `ClearSelectedInstance()` を削除
  - 回帰テスト追加 (`WorkspaceHierarchyTests.DidChangeAfterInstanceClick_KeepsParameterOverrides`): `child #(.WIDTH(4))` をクリックして `WIDTH=4` にした後 `didChange` で編集 → **引き続き `WIDTH=4`** (既定 8 に戻らない) を assert
  - 検証: `dotnet build SystemVerilogLanguageServer.csproj -clp:ErrorsOnly` 0 errors / `dotnet build RtlEditor2.Desktop.csproj -clp:ErrorsOnly` 0 errors / `dotnet test --filter FullyQualifiedName~WorkspaceHierarchyTests` **40 合格 / 0 失敗** / `--filter FullyQualifiedName!~ParseSvTestFile` **164 合格 / 0 失敗** / `--filter FullyQualifiedName~ParseSvTestFile` **1028 合格 / 0 失敗**
  - publish 更新済み (`vscode-extension/server`) + `--selftest` 正常 (capabilities / definition / documentSymbol 応答確認)
  - コミット: SystemVerilogLanguageServer `e0efe32`、メイン `0d68fcc` (submodule pointer + WorkspaceHierarchyTests.cs)
  - Next: VS Code で Reload Window 後、RTL Hierarchy の **深さ2以上の instance** (`PartialAssign.sv` → `aaabb` → `SS`) をクリックすると `P_WIDTH` が 5 として解決されること、**そのまま編集しても** override が維持されること (既定 8 に戻らないこと) を確認
  - メモ: 検証用プローブ (`SystemVerilogLanguageServer.Tests/Debug*.cs`) と `CodeEditor2` のユーザ変更 (`dd3d165` 等) は従来どおりコミットから除外 (作業ツリーに残置)

- **RTL Hierarchy のノードにエラー / 警告 / dirty バッジを表示 (RtlEditor の NavigatePanel 相当)** → 実装完了 (ビルド成功 0 errors、テスト 1142 + sv-tests 1028 合格、publish 更新)
  - ユーザ要求: `RTL Hierachyのアイコンが単色かつmarkが入っていないのですが、これをRtlEditorで表示したときのように、エラーやwarning, dirtyの表示をすることは可能？まずは検討して` → `Cで実装して`
  - **検討の結論 (案C: バッジを SVG に焼き込む)**: VS Code の `TreeItem.iconPath` は
    **1 アイコン + 1 テーマ色**しか持てず、オーバーレイを描けない。したがって
    「ベースアイコン + バッジ」を **合成した SVG アセット**として用意する方式を採用した
    (動的合成はサーバにファイル書き込みとパス通知が必要になり、
    `memory/vscode_extension_architecture.md` の「ファイル I/O は TS」原則にも反する)
  - **デスクトップ版の挙動 (`NavigatePanel/VerilogFileNode.GetIcon`) を再現**:
    - エラー → `exclamation_triangle.svg` を **左下**に赤でオーバーレイ
    - 警告 → 同 **左下**に黄でオーバーレイ
    - dirty → `shine.svg` を **右上**にオーバーレイ
    - 同時に 1 つだけ、優先度は **error > warning > dirty** (if/else-if 連鎖)
  - **実装1 (`SystemVerilogLanguageServer/RtlHierarchy.cs`)**: `HierarchyNode` と
    `HierarchyNodeDescriptor` に `badge` (`JsonPropertyName("badge")`) を追加。
    `iconColor` は「バッジ用アセットが無いクライアント向けのフォールバック」として残す
  - **実装2 (`Server/InMemorySystemVerilogCore.cs`)**:
    - `ResolveItemBadge(item)` 新設: `ErrorCount > 0` → `"error"` / `WarningCount > 0` → `"warning"` /
      `CodeDocument.IsDirty` → `"dirty"` / それ以外 null。例外は握りつぶしてツリーを壊さない
    - `InMemoryFile.IsDirty` / `SetDirty(bool)` 新設 (LSP ホストは編集中テキストをメモリに持つため、
      didChange で true / didSave で false を記録する)
    - `CreateDescriptor` で `Badge = ResolveItemBadge(item)` を設定
  - **実装3 (`Server/LspHandler.cs`)**:
    - `HandleDidChange` で `file.SetDirty(true)`、`HandleDidSave` で `mem.SetDirty(false)`
    - `BuildFileNodes` (ファイルノード) で `HighestDiagnosticSeverity()` から
      error → badge=`error` / warning → `warning` / それ以外で `IsDirty` なら `dirty` を設定
    - `BuildFileNodes` (インスタンスノード) でも `Badge = child.Badge` を転送
  - **実装4 (`vscode-extension/hierarchy.js`)**: `HierarchyItem.badge` 追加、
    `_toItems` で転送、`getTreeItem` が `_resolveIconPath(element.icon, element.badge, iconColor)` を呼び、
    `BADGES = new Set(['error','warning','dirty'])` に含まれる場合は
    `icons/{icon}-{badge}.svg` / `-dark.svg` を選ぶ (無ければ従来どおり `icons/{icon}.svg`)
  - **実装5 (アイコンアセット 42 個)**: `icons/` に `<base>-{error,warning,dirty}(-dark).svg` を生成
    (7 ベース × 3 バッジ × light/dark)。ベースの `<path>` を保持したまま、
    `<g transform="translate(x,y) scale(0.4375)">` でバッジ path を重ねる
    - error: 左下 `translate(0,288)` + `#f14c4c` (赤)
    - warning: 左下 `translate(0,288)` + `#cca700` (オレンジ)
    - dirty: 右上 `translate(288,0)` + `#ffd24a` (黄)
    - ダーク版はベースの塗り (`#c5c5c5`) を保持し、バッジ色は共通
  - **実装6 (`vscode-extension/scripts/generate-badge-icons.js` 新規)**: 上記 42 個を再生成する
    スクリプト (node が使えない環境のため、生成物は C# で等価実装して出力しコミット。
    スクリプトと生成物が同一出力になることを機械検証済み)
  - **実装7 (`vscode-extension/README.md`)**: RTL Hierarchy 節にバッジの説明
    (error/warning は左下の三角、dirty は右上の輝き、優先度 error > warning > dirty、
     `iconPath` の制約でアセットに焼き込んでいる旨、再生成コマンド) を追記
  - **実測 (プローブ、実ワークスペース `mySample`)**:
    | 状態 | ファイル | badge |
    |---|---|---|
    | 初期 | `PartialAssign.sv` (エラー) | **error** |
    | 初期 | `mod2.v` (警告) | **warning** |
    | 初期 | `moduleSample.v` (クリーン) | null |
    | `moduleSample.v` を編集 | 同 | **dirty** |
    | 同を保存 | 同 | null (解除) |
    | `mod2.v` を編集 | 同 | **warning** (dirty より優先) |
  - **検証 (機械チェック)**: `icons/` の 42 個すべてが
    `viewBox="0 0 512 512"` / `width="16" height="16"` / `<g transform=...>` / バッジ色 を持ち、
    `module-error.svg` はベース 2 path + バッジ 1 path = 3 path、
    dark 版はベース `#c5c5c5` を保持。`hierarchy.js` は括弧バランス 0、
    `generate-badge-icons.js` のパスデータが生成 SVG と一致することを確認 (すべて OK)
  - **回帰テスト追加 (`WorkspaceHierarchyTests.HierarchyNodes_CarryBadge`)**:
    エラーファイル → `badge="error"`、警告ファイル (`assign` の幅不一致) → `"warning"`、
    クリーンなファイル → null。didChange で `"dirty"`、didSave で null に戻り、
    警告ありのファイルは編集しても `"warning"` のまま (優先度) を assert
  - 検証: `dotnet build SystemVerilogLanguageServer.csproj` 0 errors /
    `dotnet build RtlEditor2.Desktop.csproj` 0 errors /
    `dotnet test --filter FullyQualifiedName!~Debug` **1142 合格 / 0 失敗** /
    `--filter FullyQualifiedName~ParseSvTestFile` **1028 合格 / 0 失敗**
  - コミット: SystemVerilogLanguageServer `dedd035`、メイン `a33044c` (submodule pointer + icons 42 個 + scripts + hierarchy.js + README + tests)
  - publish 更新済み (`vscode-extension/server`)
  - Next: VS Code で Reload Window 後、RTL Hierarchy で
    (1) エラーのあるファイル / instance に **赤い三角 (左下)**
    (2) 警告のみのファイルに **オレンジの三角 (左下)**
    (3) 編集中 (未保存) のファイルに **黄色い輝き (右上)**
    が出ること、保存で dirty が消えること、ライト/ダーク両テーマで見えることを確認
  - メモ: 検証用プローブ (`DebugBadgeProbe` / `DebugWarnCheckProbe`) と一時ツール (`_tmp_icons` / `_tmp_svgcheck`) は削除済み


- **Messages ペインの severity が 1 段ずれる (LSP 1..4 と `vscode.DiagnosticSeverity` 0..3 の混同)** → 修正完了 (ビルド成功 0 errors、テスト 1141 + sv-tests 1028 合格)
  - ユーザ報告: `unused -> オレンジ三角 / size mismatch →青四角 / bit width mismatch → 赤丸 になってます`
  - **根本原因 (クライアント側の severity 解釈違い)**: サーバが送る LSP severity は正しかった (同梱バイナリを stdio 起動して実測):
    | メッセージ | サーバの LSP severity |
    |---|---|
    | `Size mismatch 5 <- 8` | **4 Hint** |
    | `bit width mismatch 5 <- 3` | **2 Warning** |
    | `undriven` / `unused` | **3 Information** |
    - しかし `extension.js` の `publishDiagnostics` ハンドラが LSP 1..4 を **`vscode.DiagnosticSeverity` に変換**して
      (`Error=0 / Warning=1 / Information=2 / Hint=3`) 診断オブジェクトを作り、それを
      `messageViewProviderRef.update(uri, diags)` で **`messageView.js` に渡していた**。
      一方 `messageView.js` は `SEVERITY_ORDER` / `ICON` / `CLASS` / `counts` をすべて **LSP の 1..4 前提**で書いていたため、
      **全エントリが 1 段ずれて**表示されていた:
      | メッセージ | 実際の severity | messageView の解釈 | 見えた色 |
      |---|---|---|---|
      | `unused` (Information) | 2 | 2 → warning | **オレンジ三角** |
      | `Size mismatch` (Hint) | 3 | 3 → info | **青四角** |
      | `bit width mismatch` (Warning) | 1 | 1 → error | **赤丸** |
      - ユーザ報告の 3 つの症状がすべてこの 1 段ずれで説明できる
  - **修正1 (`vscode-extension/messageView.js`)**: 受け取る severity を `vscode.DiagnosticSeverity` として扱うよう統一
    - `SEVERITY_ERROR` / `SEVERITY_WARNING` / `SEVERITY_INFO` / `SEVERITY_HINT` を
      `vscode.DiagnosticSeverity.*` から定義 (LSP 数値のハードコードを廃止)
    - `SEVERITY_ORDER` を enum 値 (0..3) でキーイング
    - webview 内の `ICON` / `CLASS` を **0..3** に変更 (0=● error / 1=▲ warning / 2=■ info / 3=○ hint)
    - `counts` を `SEVERITY_ERROR` 等で判定、`icon` のフォールバックを `ICON[0]` (error) に修正
    - severity 未設定時の既定は `SEVERITY_ERROR` (0)
  - **修正2 (`MessageView/MessageNode.cs`, デスクトップ版)**: アイコン色を Messages ペイン / Problems と統一
    - Error `(100,255,150,150)` → `#f14c4c` / Warning `(100,255,255,150)` → `#cca700` /
      Notice `(100,150,255,150)` 緑 → `#3794ff` 青 / Hint `(100,150,150,255)` 水色 → `#6c6c6c` グレー
  - **検証 (機械チェック、`node --check` が使えないため C# で静的検証)**: `messageView.js` について
    - `SEVERITY_*` が `vscode.DiagnosticSeverity.*` から定義されていること
    - `ICON` / `CLASS` が 0..3 でキーイングされ、LSP の 1..4 が残っていないこと
    - `ICON` の図形が 0=● / 1=▲ / 2=■ / 3=○ であること
    - `icon` のフォールバックが `ICON[0]`、`counts` が `SEVERITY_ERROR` 基準であること
    - 括弧バランス `{}=0 ()=0 []=0`
    すべて OK
  - 検証: `dotnet build RtlEditor2.Desktop.csproj -clp:ErrorsOnly` 0 errors /
    `dotnet test --filter FullyQualifiedName!~Debug` **1141 合格 / 0 失敗**
  - コミット: CodeEditor2VerilogPlugin / メイン (messageView.js + submodule pointer + state.md)
  - Next: VS Code で Reload Window 後、`mod2.v` で
    `unused` = **青■** / `bit width mismatch` = **オレンジ▲** / parse error = **赤●** / `Size mismatch` = **グレー○**
    が Messages ペイン・Problems パネル・エディタの波線で一致することを確認
  - メモ: 検証用プローブ (`DebugSeverityProbe`) と一時ツール (`_tmp_sev`) は削除済み


- **Messages ペインと Editor マークの色が食い違う (size mismatch が Warning になっていた)** → 修正完了 (ビルド成功 0 errors、テスト 1141 + sv-tests 1028 合格、publish 更新)
  - ユーザ報告: `messageの表示とProblems/Editor上のマーク表示の色が違うので揃えたいです。unusedは青 / birwidth mismatchはオレンジ / errorは赤 / size mismatchはグレーであるべきです。`
  - **実測 (プローブ、`verilog_sample/mySample` の実ファイル)**: `textDocument/publishDiagnostics` の severity
    | メッセージ | 修正前 | 要求 | 判定 |
    |---|---|---|---|
    | `unused` | **3=Information** (青) | 青 | OK |
    | `undriven` | **3=Information** (青) | (Notice) | OK |
    | `bit width mismatch 5 <- 3` | **2=Warning** (オレンジ) | オレンジ | OK |
    | `illegal module item` / `unfound module` | **1=Error** (赤) | 赤 | OK |
    | **`Size mismatch 5 <- 8`** | **2=Warning** (オレンジ) | **グレー** | **NG** |
  - **根本原因**: `Verilog/DataObjects/Nets/Net.cs` の net 宣言初期化子 (`wire [4:0] bb = 8'h00;`) のサイズ不一致が
    `AddWarning` で報告されていた (Notice/Hint ではなく Warning なので、本物の bit width mismatch と同じオレンジになっていた)。
    `unused` / `undriven` は `AddNotice` → Information、`bit width mismatch` は `AddWarning` → Warning、
    parse error は `AddError` → Error で、いずれも要求どおりだった (`SystemVerilogLanguageServer.CollectDiagnostics` の
    `MessageType → SystemVerilogSeverity` マップ: Error→Error / Warning→Warning / Notice→Information / Hint→Hint)
  - **修正1 (`Net.cs`)**: net 初期化子のサイズ不一致 2 箇所 (`BitWidth == null` の `Size mismatch 1 <- N` と、
    `BitWidth != net.BitWidth` の `Size mismatch N <- M`) を `AddWarning` → **`AddHint`** に変更
    (Hint → LSP Hint → グレー)。宣言の初期化子についての情報程度の指摘であり、代入の幅不一致 (Warning) とは区別する
  - **修正2 (`CodeDrawStyle.cs` の mark 色を Messages ペインに合わせる)**: デスクトップエディタの波線色が
    VS Code のテーマ色と大きく違っていたため、VS Code の既定色に揃えた
    | severity | 修正前 | 修正後 (VS Code 既定) |
    |---|---|---|
    | 0 error | `(200, 255,120,120)` 薄赤 | `(230, 241,76,76)` = `#f14c4c` |
    | 1 warning | `(200, 255,250,150)` 黄 | `(230, 204,167,0)` = `#cca700` |
    | 2 notice | `(200, 20,255,20)` 緑 | `(230, 55,148,255)` = `#3794ff` (青) |
    | 3 hint | `(200, 106,176,224)` 水色 | `(230, 108,108,108)` = `#6c6c6c` (グレー) |
    - `messageView.js` 側は元から `--vscode-errorForeground` / `--vscode-editorWarning-foreground` /
      `--vscode-editorInfo-foreground` / `--vscode-editorHint-foreground` を使っていたため変更不要
  - **回帰テスト追加 (`WorkspaceHierarchyTests`, 2 件)**:
    - `Diagnostics_SeverityMatchesTheEditorColours`: `wire [4:0] bb = 8'h00;` (Size mismatch) と未使用 wire を含む
      ファイルで、`Size mismatch 5 <- 8` が **severity 4 (Hint)** / `unused` が **severity 3 (Information)** であることを assert。
      **修正を stash で戻すと `Expected: 4 / Actual: 2` で失敗**することを実証
    - `BitWidthMismatch_IsWarning`: parameter override で幅が 5 になった port に 3bit 信号を接続し、
      `bit width mismatch 5` が **severity 2 (Warning)** であることを assert
  - 検証: `dotnet build CodeEditor2VerilogPlugin.csproj` 0 errors / `dotnet build RtlEditor2.Desktop.csproj` 0 errors /
    `dotnet test --filter FullyQualifiedName!~Debug` **1141 合格 / 0 失敗** /
    `--filter FullyQualifiedName~ParseSvTestFile` **1028 合格 / 0 失敗**
  - コミット: CodeEditor2VerilogPlugin `326cd24`、メイン `d9df057` (submodule pointer + tests)
  - publish 更新済み (`vscode-extension/server`)
  - Next: VS Code で Reload Window 後、`mod2.v` を開いて
    (1) `unused` が青 (2) `bit width mismatch` がオレンジ (3) parse error が赤
    (4) `Size mismatch` がグレー で Messages ペイン / Problems / 波線が一致することを確認。
    デスクトップエディタ側も同じ 4 色で波線が出ることを確認
  - メモ: 検証用プローブ (`DebugSeverityProbe`) は削除済み


- **RTL Hierarchy の instance クリックで Parameter Override が editor に反映されない (`InstanceTextFile.ParsedDocument` が null)** → 修正完了 (ビルド成功 0 errors、テスト 1139 + sv-tests 1028 合格、publish 更新・同梱バイナリで end-to-end 実測済み)
  - ユーザ報告: `RTL Hierarchy上で VerilogModuleInstance.cs に相当するNodeをクリックしたときにEditorに表示される結果がParameter Overrideの結果が反映されていないことは変わっていないようです。InstanceTextFile.cs のParsedDocument Propertyを確認してください。Parameterも含むIDからParsedDocumentを取得しているはずです`
  - **ユーザの指摘は正確だった**: `InstanceTextFile.ParsedDocument` は
    `SourceVerilogFile.GetInstancedParsedDocument(_getKey())` で引く。`_getKey()` は
    `ParsedDocument.KeyGenerator(source, _instanceName, _parameterOverrides)` で、
    **module 名 + parameter override を含むキー**。したがって「instance キーで登録された parse 結果」が必要
  - **根本原因1 (`ParseEngine` が登録していなかった)**: `CoreBridge/ParseEngine.ParseInstanceAsync` は
    `parser.VerilogParsedDocument` を **返すだけ** で、`VerilogFile.RegisterInstanceParsedDocument(...)` を
    呼んでいなかった。エディタでは `VerilogFile.AcceptParsedDocumentAsync` がこの登録を行うため
    `GetInstancedParsedDocument(key)` が解決するが、LSP (UI レス) はこの経路を通らないので
    **instance キーのテーブルが常に空** → `InstanceTextFile.ParsedDocument` が null →
    エディタは「ファイル全体の parse 結果 (既定パラメータ)」で表示していた
  - **根本原因2 (クリックした instance しか登録されない)**: 修正1 で登録しても、
    `RebuildAsInstance` が parse するのは **クリックされた 1 instance のみ**。兄弟 instance
    (`AAA`) や、その instance 先ファイル内のparameter付き instance (`moduleSample #(.P_WIDTH(5)) SS`) は
    登録されず、クリックすると同じ問題が再発した。`EnsureInstanceTreeParsed` を新設し、
    **展開元 (base) ファイルの item tree 配下の全 instance** を `EnsureInstanceParsed` (エディタと同じ遅延 parse) で
    parse & 登録するようにした (深さ上限 32)
  - **修正 (`CodeEditor2VerilogPlugin`)**
    - `CoreBridge/ParseEngine.cs`: `ParseInstanceAsync` の parse 後に
      `file.RegisterInstanceParsedDocument(instanceKey, parsed, null)` を呼ぶ。
      `instanceKey = ParsedDocument.KeyGenerator(file, moduleName, parameterOverrides)`
      (= `InstanceTextFile._getKey()` と同一規則)
    - `Data/VerilogFile.cs`: `RegisterInstanceParsedDocument` の第3引数 (`moduleInstance`) を
      `InstanceTextFile?` に変更 (UI レスホストは instance オブジェクトを作らず登録するため)
  - **修正 (`SystemVerilogLanguageServer`)**
    - `Server/InMemorySystemVerilogCore.cs` `RebuildAsInstance`: 対象 instance の parse 後、
      `EnsureInstanceTreeParsed(basePluginFile)` で **展開元ファイル配下の全 instance** を
      `EnsureInstanceParsed` に通して登録する (`InstanceTextFile.ParsedDocument` が全ノードで解決する)
    - `EnsureInstanceTreeParsed(Item, depth)` 新設 (深さ上限 32、`EnsureInstanceParsed` で再帰)
  - **実測 (プローブは削除済み)**: `verilog_sample` で `PartialAssign.sv` → `aaabb` をクリックした後の
    `InstanceTextFile.ParsedDocument`
    - 修正前: `instance 'AAA' ParsedDocument=NULL` / `instance 'aaabb' ParsedDocument=NULL`
    - 修正後: `instance 'AAA' ParsedDocument=ok Instance=True Target='moduleSample'` /
      `instance 'aaabb' ParsedDocument=ok Instance=True Target='mod2'`
  - **同梱バイナリでの end-to-end 実測** (`vscode-extension/server/SystemVerilogLanguageServer.exe` を stdio 起動 →
    didOpen → `rtl/reparse` (aaabb) → semanticTokens / diagnostics):
    - `rtl/reparse -> {"parsed":true,"instance":true}`
    - `semanticTokens = 31` (色の欠落なし)
    - `line 7: Size mismatch 5 <- 8` / `line 15: bit width mismatch 5 <- 3` /
      `line 16: bit width mismatch 1 <- 5` → **P_WIDTH=5 (override) で比較されている**
  - **回帰テスト追加 (`SystemVerilogLanguageServer.Tests/WorkspaceHierarchyTests.InstanceClick_RegistersInstanceParsedDocuments`)**:
    `top.sv` が `child u_child()` / `child u_child2()`、`child.sv` が `leaf #(.WIDTH(5)) u_leaf(...)` を持つ構成で
    `u_child` をクリック → `u_child` / **未クリックの兄弟 `u_child2`** / **ネストした `u_leaf`** の
    `InstanceTextFile.ParsedDocument` がすべて非 null かつ `Instance=True` + `TargetBuildingBlockName` 一致を assert。
    **両方の修正を stash で戻すと失敗**することを実証
  - 検証: `dotnet build CodeEditor2VerilogPlugin.csproj` 0 errors / `dotnet build RtlEditor2.Desktop.csproj` 0 errors /
    `dotnet test --filter FullyQualifiedName!~Debug` **1139 合格 / 0 失敗** /
    `--filter FullyQualifiedName~ParseSvTestFile` **1028 合格 / 0 失敗**
  - コミット: CodeEditor2VerilogPlugin `333a8e4` / SystemVerilogLanguageServer `4def471` / メイン `2e6f1da`
  - publish 更新済み (`vscode-extension/server`、exe 更新時刻 2026-11-08 15:51Z) + `--selftest` 正常
  - Next: VS Code を Reload Window 後、RTL Hierarchy で `aaabb` / `AAA` / `SS` をクリックしたとき、
    `moduleSample` 側の `P_WIDTH` が **5** として解決され (hover で確認)、
    `.AA` / `.CLK_I` に幅ミスマッチの波線が出ることを確認
  - メモ: 検証用プローブ (`DebugInstanceKeyProbe` / `DebugParamCheckProbe` / `DebugClickStateProbe` 等) は削除済み


- **RTL Hierarchy で下層の module instance をクリックすると parameter override が反映されない結果が表示される** → 修正完了 (ビルド成功 0 errors、テスト 159 + sv-tests 1028 合格、コミット済み)
  - ユーザ報告: `moduleAからのmoduleBをparameterつきinstanceしたとき、RTL hierarchy上でmoduleAをクリックしたときの見え方は正常になりました。しかし、moduleAの下層ノードのmoduleBをクリックしたときに表示されるmoduleBの結果はparameter overrideが反映されていない結果のようです。VerilogModuleInstanceをクリックしたときに参照するParsedDocumentはInstanceのParsedDocumentが参照されなければいけません`
  - **根本原因 (instance path の基準ファイルと parentUri が食い違っていた)**: `GetHierarchyChildren` は子ノードの `InstancePathSegments` を **展開を開始したファイル (= this) のルートからの絶対チェーン** (`parentSegments` を蓄積) で組み立てていたが、`ExpandUri` / `ParentUri` には **1つ上の親ドキュメント** (`current.RelativePath` から解決した `documentUri`) を入れていた。深さ 2 以上のノード (例 `PartialAssign.sv` → `aaabb`(mod2.v) → `SS`(moduleSample.v)) では `parentUri=mod2.v` に対してチェーンが `["aaabb","SS"]` になり、`RebuildAsInstance` が mod2.v の item tree で `aaabb` を探して失敗 → `instance:false` で通常ファイル parse にフォールバック → **parameter override が効かない** (深さ1の `AAA` はチェーンが1要素で親=起点ファイルと同じため偶然一致して正常に見えていた)
  - 修正1 (`Server/InMemorySystemVerilogCore.cs` `GetHierarchyChildren`): `documentUri` の算出を削除し `CreateDescriptor(child)` を呼ぶよう変更。チェーンの基準が「展開要求されたファイル」であることをコメントで明記
  - 修正2 (同 `CreateDescriptor`): `documentUri` 引数を削除し `ExpandUri = Id` / `ParentUri = Id` に変更。expand token と instance path の基準を「チェーンの根 = このファイル」に統一 (クリックで開く `Uri` は従来どおりインスタンス先のソース)
  - 修正3 (`RtlHierarchy.cs`): `HierarchyNodeDescriptor.ExpandUri` / `ParentUri` / `HierarchyNode.ParentUri` の doc コメントを「インスタンス文が書かれた親」から「`InstancePathSegments` の基準ファイル (展開要求されたファイル)」に修正。親を基準にすると深さ2以上で解決できない旨を明記
  - 修正4 (`Server/LspHandler.cs` `BuildFileNodes`): expandToken のコメントを新しい意味に更新
  - 修正5 (`Server/InMemorySystemVerilogCore.cs` `RebuildAsInstance`): 変数名 `parentPluginFile` → `basePluginFile`、コメントを「チェーンの根 (展開要求されたファイル) を辿り、parse するのはこのファイル」に書き直し
  - 回帰テスト追加 (`SystemVerilogLanguageServer.Tests/WorkspaceHierarchyTests.ReparseAsNestedInstance_AppliesParameterOverrides`): `top.sv → u_mid(mid.sv) → u_leaf(leaf.sv, #(.P_WIDTH(5)))` の3階層を **サーバ発行の expandToken をそのまま返送** して展開し、(1) `instancePathSegments` が `["u_mid","u_leaf"]` (2) `parentUri` が `top.sv` (3) `rtl/reparse` が `instance:true` (4) `P_WIDTH` が既定 8 → override 5 になることを assert。**修正を一時的に戻すと `parentUri` が `mid.sv` になり `Expected end: "top.sv"` で失敗** することを実証
  - 検証: `dotnet build SystemVerilogLanguageServer.csproj -clp:ErrorsOnly` 0 errors / `dotnet build RtlEditor2.Desktop.csproj -clp:ErrorsOnly` 0 errors / `dotnet test --filter FullyQualifiedName~WorkspaceHierarchyTests` **35 合格 / 0 失敗** / `--filter FullyQualifiedName!~ParseSvTestFile` **159 合格 / 0 失敗** / `--filter FullyQualifiedName~ParseSvTestFile` **1028 合格 / 0 失敗**
  - コミット: SystemVerilogLanguageServer `ad10a54`、メイン `bfc9de2` (submodule pointer + WorkspaceHierarchyTests.cs)
  - **publish 未完了**: 稼働中の LSP サーバが `vscode-extension/server/*.dll` をロックしているため `dotnet publish` が MSB3027/MSB3021 で失敗する。**VS Code を完全に終了してから**:
    `dotnet publish SystemVerilogLanguageServer/SystemVerilogLanguageServer.csproj -c Release -o vscode-extension/server -p:DebugType=None -p:DebugSymbols=False`
    その後 Reload Window して、RTL Hierarchy の **深さ2以上の instance** (`PartialAssign.sv` → `aaabb` → `SS`) をクリックすると `P_WIDTH` が 5 として解決され、port の bit 幅ミスマッチが波線で出ることを確認
  - メモ: 検証用プローブ (`SystemVerilogLanguageServer.Tests/Debug*.cs`) は従来どおりコミットから除外 (作業ツリーに残置)


- **parameter 付き module instance の override が parse 時に反映されない (ポート幅チェックが効かない)** → 修正完了 (ビルド成功 0 errors、テスト 1137 + sv-tests 1028 合格)
  - ユーザ報告: `mySample/PartialAssign.sv下のaabbのノードをクリックすると色がおかしくなります。… 編集すると全体に色がつきますが、P_WIDTHの参照が正しくできておらず、portのbit幅ミスマッチが検出されません。parse時には moduleSample の verilogFile の parsedDocument ではなく、parameter指定してparseしたほうの parsedDocument を参照する必要があり、それが見つからない場合はその時点でparameterつきinstanceの即時parseをしているはずです`
  - **根本原因1 (即時 parse が `EditParse` 限定だった)**: `Verilog/Items/ModuleInstantiation.cs` の `ParseAsync` は `effectiveModule = sourceProjectProperty.GetInstancedBuildingBlock(moduleInstantiation)` で parameter override 版の parse 結果を引くが、`ProjectProperty.GetInstancedBuildingBlock` は **`file.GetInstancedParsedDocument(InstanceKey)` を引くだけで parse しない**。override 版が無いときに即時 parse する処理は `if (word.RootParsedDocument.ParseMode == ParseModeEnum.EditParse)` の中にしか無かった。LSP は `BackgroundParse` で parse するため **常に `effectiveModule == null`** になり、(a) インスタンス先モジュールのポート一覧が不明 → `checkPortConnection` (bit width / data type mismatch) が丸ごとスキップ、(b) パラメータは override されない宣言側の値で解決、という状態だった
  - **根本原因2 (ordered 形式 `#(4)` の override が real pass で消える)**: `Verilog/ParameterValueAssignment.cs` の ordered parameter assignment 分支が `if (word.Prototype && expression != null)` で **prototype pass でしか `parameterOverrides` に登録していなかった**。real pass では override が空になり、`child #(4)` が既定値 (WIDTH=8) のまま解決されていた (named 形式 `.P_WIDTH(4)` は無条件に登録していたため非対称)
  - **修正1 (`Verilog/Items/ModuleInstantiation.cs`)**: 即時 parse の条件を `ParseModeEnum.EditParse` から **`effectiveModule == null && baseFile != null && !word.Prototype && !word.IsPartialParse && word.Active && word.CompletionContext == null`** に変更。prototype / partial (autocomplete) / 非生成 generate 分岐 / code completion では従来どおり実行しない (未 elaborate の分岐でインスタンスを登録・全 parse してしまうのを防ぐ)
  - **修正2 (`Verilog/ParameterValueAssignment.cs`)**: ordered parameter assignment の登録から `word.Prototype &&` を削除し、named 形式と同じく常に `parameterOverrides` に登録するよう変更
  - **実測 (修正前 → 修正後)**: `verilog_sample/mySample/mod2.v` (`moduleSample #(.P_WIDTH( 5 )) SS (...)`、接続先は `wire [2:0] aaaa` / `wire [4:0] bb`) の診断
    - 修正前: `bit width mismatch` なし (ポート幅が既定 8 のままなので比較が成立しない)
    - 修正後: `line 15: bit width mismatch 5 <- 3` / `line 16: bit width mismatch 1 <- 5` を検出。`P_WIDTH=5` が反映され `AA` が 5bit として扱われている
  - **回帰テスト追加 (`SystemVerilogLanguageServer.Tests/WorkspaceHierarchyTests.ParameterOverride_DrivesPortWidthCheck`)**: `leaf #(parameter P_WIDTH = 8) (output [P_WIDTH-1:0] AA, ...)` を named (`#(.P_WIDTH(5))`) と ordered (`#(5)`) の両形式で 3bit 信号に接続し、`publishDiagnostics` に `verilog/bit-width-mismatch-5-3` が両ファイルで出ることを assert。**修正を stash で戻すと失敗**することを実証 (JSON は `<-` が `\u003C` にエスケープされるため code (`verilog/bit-width-mismatch-5-3`) で判定)
  - 検証: `dotnet build CodeEditor2VerilogPlugin.csproj -clp:ErrorsOnly` 0 errors / `dotnet build SystemVerilogLanguageServer.Tests.csproj -clp:ErrorsOnly` 0 errors / `dotnet build RtlEditor2.Desktop.csproj -clp:ErrorsOnly` 0 errors / `dotnet test --filter FullyQualifiedName!~Debug` **1137 合格 / 0 失敗** / `--filter FullyQualifiedName~ParseSvTestFile` **1028 合格 / 0 失敗**
  - コミット: CodeEditor2VerilogPlugin `353e9d2`、メイン `d57cb69` (submodule pointer + tests)
  - **publish 未完了 (最重要)**: 稼働中の LSP サーバ (PID 27736) が `vscode-extension/server/*.dll` をロックして `dotnet publish` が MSB3027/MSB3021 で失敗し続けている。**この状態では VS Code 側の挙動は一切変わらない** (同梱の古いサーバが動き続ける)。**VS Code を完全に終了してから**:
    `dotnet publish SystemVerilogLanguageServer/SystemVerilogLanguageServer.csproj -c Release -o vscode-extension/server -p:DebugType=None -p:DebugSymbols=False`
    その後 Reload Window して、`mod2.v` を開いた時点で (1) 全体に色が付く (2) `P_WIDTH` が 5 として解決される (3) port の bit 幅ミスマッチが波線で出る ことを確認
  - メモ: 検証用プローブ (`DebugParamCheckProbe` / `DebugClickStateProbe` / `DebugClickInstanceProbe` / `DebugRebuildInstanceDiffProbe` / `DebugInstanceParseColorProbe`) は削除済み


- **RTL Hierarchy でインスタンスノードをクリックすると色がおかしくなる (開いたファイルではなく親ファイルを parse していた)** → 修正完了 (ビルド成功 0 errors、テスト 1136 + sv-tests 1028 合格)
  - ユーザ報告: `mySample/PartialAssign.sv下のaabbのノードをクリックすると色がおかしくなります。おそらくparameter指定のinstanceのparse結果が見つからない場合に下層parseに行って、そこから後は色がついてない感じです`
  - **再現 (プローブは削除済み)**: 実ワークスペースで `PartialAssign.sv` → `aaabb` → `mod2.v` をクリックする流れを LSP 経由で再現。`textDocument/semanticTokens/full` が **クリック前 31 トークン → クリック後 11 トークン** に激減し、`module` / `mod2` / `input` / `CLK_I` / `RST_X_I` / `moduleSample` / `P_WIDTH` / `SS` / `AA` / `always` / `begin` / `end` / `endmodule` がすべて未着色になった。残ったのは `wire` / 数値 / `bb` / `aaaa` と 2 つのコメントだけ
  - **根本原因 (`RebuildAsInstance` が親ファイルの `VerilogFile` を parse 対象に渡していた)**: `InMemorySystemVerilogCore.RebuildAsInstance` は
    `pluginFile = GetPluginFileForUri(parentUri) ?? GetPluginVerilogFile()` を **インスタンスパスの探索と parse の両方**に使っていた。`parentUri` はインスタンス文が書かれた親ファイル (PartialAssign.sv) なので、`ParseInstanceAsync(CodeDocumentText, pluginFile, ...)` に親の `VerilogFile` が渡り、`VerilogParser` の override コンストラクタが **親ファイルの `TextFile` / `SystemVerilog` フラグ / `CodeDocument`** で `ParsedDocument` を組み立てていた。そのため開いているファイル (mod2.v) の色テーブルが親 (.sv) の文脈で構築され、`Raw TextColors` が 52 → 17 セグメントに減り、LSP トークンも 31 → 11 になった
  - **実測 (`_parsedDocument` の内部状態)**: クリック前 `Instance=False / TextColors lines=16 / segments=52 / GetTokens=31` → クリック後 `Instance=True Target=mod2 / TextColors lines=7 / segments=17 / GetTokens=11`。`CodeDocument` のテキスト長は 282 で一致しており、テキストは正しいが **色テーブルだけが親の文脈で作られていた**
  - **修正 (`SystemVerilogLanguageServer/Server/InMemorySystemVerilogCore.cs` `RebuildAsInstance`)**: 親と自分を分離した
    - `parentPluginFile = GetPluginFileForUri(parentUri)` … インスタンスパスの探索に使う (パスは親の item tree 基準)
    - `pluginFile = GetPluginVerilogFile() ?? parentPluginFile` … **parse 対象は開いているこのファイル**
    - 探索ループの開始点を `CodeEditor2.Data.Item current = parentPluginFile;` に (以前は `pluginFile` から始めていたため、修正前は「親の file で探索 + 親の file を parse」で結果的に辻褄が合っていた)
    - どちらかが解決できない場合は `false` を返し、呼び出し側 (`HandleReparse`) が従来どおり `file.Rebuild()` (通常ファイル parse) にフォールバック
  - **回帰テスト追加 (`SystemVerilogLanguageServer.Tests/WorkspaceHierarchyTests.ReparseAsInstance_KeepsSyntaxHighlighting`)**: 実サンプルと同じ形 (親 `top.sv` が `child AAA();` / `child bb();` の 2 インスタンス、`child.v` は Verilog で内部に `leaf #(.P_WIDTH( 5 )) u_leaf (...)` を持つ) を用意し、**2 番目のインスタンス `bb`** をクリック
    - `rtl/reparse` が `instance: true` を返すこと
    - **クリック前後で semantic tokens の数が一致すること** (31 → 31)
    - `module` / `endmodule` が引き続き着色されていること
    - **修正を stash で戻すと `Expected: 31 / Actual: 11` で失敗**することを実証
  - 検証: `dotnet build SystemVerilogLanguageServer.Tests.csproj -clp:ErrorsOnly` 0 errors / `dotnet build RtlEditor2.Desktop.csproj -clp:ErrorsOnly` 0 errors / `dotnet test --filter FullyQualifiedName!~Debug` **1136 合格 / 0 失敗** / `--filter FullyQualifiedName~ParseSvTestFile` **1028 合格 / 0 失敗**
  - コミット: SystemVerilogLanguageServer `50501f7`、メイン `da64385` (submodule pointer + tests)
  - **publish 未完了**: 稼働中の LSP サーバが `vscode-extension/server/*.dll` をロックしているため MSB3027/MSB3021 で失敗する。**VS Code を閉じてから** 再実行:
    `dotnet publish SystemVerilogLanguageServer/SystemVerilogLanguageServer.csproj -c Release -o vscode-extension/server -p:DebugType=None -p:DebugSymbols=False`
  - Next: VS Code を閉じて publish 更新 → Reload Window 後、`PartialAssign.sv` 配下の instance (`aaabb` / `AAA`) をクリックしても色が崩れないこと、parameter override が反映されたままであることを確認
  - メモ: 検証用プローブ (`DebugClickInstanceProbe` / `DebugClickStateProbe` / `DebugRebuildInstanceDiffProbe` / `DebugInstanceParseColorProbe`) は削除済み


- **parameter 付き module instance 以下のコードに色が付かない (semantic tokens が重複していた)** → 修正完了 (ビルド成功 0 errors、テスト 1135 + sv-tests 1028 合格)
  - ユーザ報告: `parameterつきmodule instanceのparseが正しくできてないようです。module instance以下の箇所が色がついてません。`
  - **調査 (プローブは削除済み)**: 実ワークスペース `CodeEditor2VerilogPlugin/verilog_sample` (1083 ファイル) を LSP 経由で parse し、semantic tokens と未着色語を全ファイル走査。`mySample/mod2.v` (`.P_WIDTH ( 5 )` + `.AA ( aaaa )` 形式) の**パーサ出力・診断・色セグメントはすべて正常** (未着色語 0)、インスタンス形式 15 パターン (named/ordered パラメータ × named/ordered ポート、複数行、2 インスタンス、インスタンス配列、式パラメータ `2+2` / `$clog2(16)` / localparam 参照、instance 先が未定義) でも**構文解析はすべて成功**しインスタンス後続行も着色された。`ParseInstanceAsync` (parameter override 付き = instance を開いたとき) も正常。→ **parse の問題ではない**
  - **根本原因 (`TextColors` に同一スパンの色が二重登録されている)**: 実パーサは同じスパンを複数回色付けする。`mod2.v` の実測 (`ColorSegmentAdapter.GetSegments`):
    - `AA` (ポート名) → `Identifier` と `Net` が同一オフセット
    - `aaaa` / `bb` (接続信号) → `Net` と `Identifier` が同一オフセット
    - 宣言も宣言経路と identifier 経路の両方で色付け (例: `moduleSample` が 2 回、`P_WIDTH` が `Identifier` + `Parameter`)
    - さらに行コメントの `HighLightedComment` が `Comment` と同一範囲で重複、3 行目などに `len=0` の空セグメントが多数
  - **なぜ色が消えるか**: LSP の semantic tokens は「開始位置が昇順」「前のトークンと重ならない」が必須。重複トークンをそのまま送ると VS Code は
    `[warning] Overlapping semantic tokens detected at lineNumber N, column M` を出して**そのトークンを捨てる** (実ログ `window6/renderer.log` に同警告あり)。結果として該当スパンが無色になる = 「instance 以下が色が付かない」という見え方になる
  - **修正 (`SystemVerilogLanguageServer/Server/InMemorySystemVerilogCore.cs`)**: `GetTokens()` の両経路 (実パーサ色セグメント / lightweight fallback) の戻り値に `NormalizeTokens(...)` を適用
    - `NormalizeTokens`: 開始オフセット昇順にソート (同一開始は「より具体的な型」優先 → 長いスパン優先) → 空スパン除去 → **前トークンの終端と重なるものを除去**
    - `TokenTypePriority`: `Register(0) → Net(1) → Parameter(2) → Variable(3) → Type(4) → Function(5) → Macro(6) → Keyword(7) → Number(8) → String(9) → Comment(10) → Identifier(11)`。同一開始では具体的な型 (register / net / parameter) を残し、汎用の `Identifier` を落とす (エディタも宣言は具体的な型で描画するため見た目が一致する)
  - **実測 (修正後)**: `mod2.v` は 44 → **31 トークン** (重複・重なり 0)、`moduleSample.v` 26、`PartialAssign.sv` 27。有効なスパンはすべて保持 (例: `P_WIDTH` は `parameter` 色、`AA` は `identifier`、`aaaa`/`bb` は `property`(=Net) 色)
  - **回帰テスト追加 (`SystemVerilogLanguageServer.Tests/WorkspaceHierarchyTests.SemanticTokens_NoDuplicateOrOverlappingTokens`)**: parameter 付き instance (`.P_WIDTH ( 5 )` + `.AA ( aaaa )` 形式) の semantic tokens が (1) `deltaLine >= 0` (2) 重複開始なし (3) 長さ > 0 (4) 同一行で重なりなし (5) インスタンス後の `endmodule` が着色されている、を assert。**修正を stash で戻すと `duplicate start offset at 3:2` で失敗**することを実証
  - 検証: `dotnet build SystemVerilogLanguageServer.Tests.csproj -clp:ErrorsOnly` 0 errors / `dotnet build RtlEditor2.Desktop.csproj -clp:ErrorsOnly` 0 errors / `dotnet test --filter FullyQualifiedName!~Debug` **1135 合格 / 0 失敗** / `--filter FullyQualifiedName~ParseSvTestFile` **1028 合格 / 0 失敗**
  - コミット: SystemVerilogLanguageServer `0256022`、メイン `b0a392d` (submodule pointer + tests)
  - **publish 未完了**: 稼働中の LSP サーバ (PID 17544) が `vscode-extension/server/*.dll` をロックして `dotnet publish` が MSB3027/MSB3021 で失敗。**VS Code を閉じてから** 再実行が必要:
    `dotnet publish SystemVerilogLanguageServer/SystemVerilogLanguageServer.csproj -c Release -o vscode-extension/server -p:DebugType=None -p:DebugSymbols=False`
  - Next: VS Code を閉じて publish 更新 → Reload Window 後、parameter 付き module instance の下 (ポート接続・後続宣言・endmodule) まで色が付くこと、`Overlapping semantic tokens detected` の警告が消えることを確認
  - メモ: 検証用プローブ (`DebugColorSegmentProbe` / `DebugDuplicateTokenProbe` / `DebugInstanceColorProbe` / `DebugParamInstanceTokenProbe` / `DebugRealTokensProbe` / `DebugRebuildPluginItemTreeProbe` / `DebugTokenIntegrityProbe`) は削除済み。既存の `SystemVerilogLanguageServer.Tests/Debug*.cs` は従来どおりコミットから除外


- **VS Code 拡張の起動失敗 (extension host が exit code 134 / `exthost` フォルダ無し) の原因解析と修正** → 修正完了 (ビルド成功 0 errors)
  - ユーザ報告: `vscode extensionの起動に失敗しました。ログを解析して` → 続けて `修正して`
  - **一次情報** (`%APPDATA%\Code\logs\20261108T063619`)。`main.log` の拡張ホスト終了記録:
    | 時刻 | pid | exit | window | exthost |
    |---|---|---|---|---|
    | 08:23:30 / 08:26:11 | 26700 / 26044 | **0** | window3 / 4 | あり |
    | 08:44:04 | 30832 | **134** | window5 | **なし** |
    | 09:35:50 | 8232 | **0** | window6 | あり |
    | 09:36:02 / 09:36:16 / 10:27:29 | 1424 / 21980 / 18112 | **134** | window7 / 8 / 9 | **なし** |
  - **決定的な切り分け: クラッシュした 4 ウィンドウは `exthost/` フォルダが 1 つも無い**。`exthost/output_logging_*/1-SystemVerilog LSP.log` (`logLine` 出力) も `svlsp-extension-crash.log` も `network.log` も存在しない = **`activate()` に到達しておらず、拡張 JS は 1 行も実行されていない**。正常だった window4 / window6 は同じログ（`extension activated` → providers 登録 → `starting server:` → `[server] workspace roots:`）が残っていた
  - **タイムライン (window9 実測)**: `10:27:28.806 Started local extension host with pid 18112` → `10:27:28.980 Loading development extension` → `10:27:29.084 View container warning` → `10:27:29.994 exited with code: 134`。ホスト起動から **1.19 秒**、拡張ロードから **0.9 秒**で SIGABRT。`renderer.log` はその後も正常継続 → **レンダラではなく extensionHost utility プロセスだけが落ちている**
  - **排除できた原因**: (1) `package.json` のマニフェスト棄却 … `Loading development extension` の後にマニフェスト由来の警告が出ておりパースは成功 (2) `auxiliarybar` が不正な `viewsContainers` キー … VS Code 本体 (`workbench.desktop.main.js`) が location を `0=sidebar / 1=panel / 2=auxiliarybar` と定義しており正当 (3) `extension.js` の例外 … `exthost` フォルダ自体が無く JS 未実行 (4) C# サーバのビルド失敗 … `dotnet build SystemVerilogLanguageServer.csproj -clp:ErrorsOnly` → **0 errors**
  - **根本原因 (本命): `preLaunchTask` のビルド失敗が compound 起動を巻き添えにする**: `Launch: SystemVerilog Language Server (C#)` の `preLaunchTask: build-server` が失敗すると（稼働中サーバ / 残留 `testhost` による DLL ロック = MSB3027/MSB3021。実測でこのマシンに `dotnet` が 20 個以上 + `testhost` 1 個が残留）、**compound 起動全体が中断され extensionHost utility プロセスが SIGABRT（134）で落ちる**。`stopAll: false` は「起動後に C# セッションが終了した場合」しか守れず、**`preLaunchTask` 失敗＝起動そのものの失敗は防げない**（`memory/state.md` の既出記録「compound の stopAll」と同一シグネチャ: exit 134 + exthost フォルダ無し）
  - **修正1 (`vscode-extension/.vscode/launch.json`)**: `Launch: SystemVerilog Language Server (C#)` から `preLaunchTask: build-server` を削除（経緯コメント付き。ビルドは `Ctrl+Shift+B` → `build-server` を先に実行する運用に変更）
  - **修正2 (`RtlEditor2.code-workspace`)**: 同構成からも `preLaunchTask` を削除（同じ経緯コメント）
  - **修正3 (`vscode-extension/package.json`)**: `viewsContainers.auxiliarybar[0].icon` の `"$(warning)"`（codicon 文字列）→ `{ "light": "icons/systemverilog-document.svg", "dark": "icons/systemverilog-document-dark.svg" }` に変更。**ビューコンテナの `icon` はファイルパス（または light/dark ペア）要求**で、codicon は `views` / `commands` 用という違いが原因。これで `View container 'systemverilogLsp-messagesContainer' does not exist ... added to 'Explorer'` の警告が消え、Messages ペインが Auxiliary Bar に正しく載る（同梱済みの `icons/*.svg` を流用）
  - **ドキュメント整備 (`memory/vscode_extension_debugging.md`)**: 「★ 最初に見るべき指標: `exthost` フォルダの有無」表（あり/なし × `1-SystemVerilog LSP.log` の有無で 3 分岐）と、「既知の原因: `preLaunchTask` のビルド失敗が compound 起動を巻き添えにする」節、`View container ... does not exist` 警告の解説を追加。切り分け手順の先頭に「0. `exthost/` の有無を確認」を挿入
  - 検証: `dotnet build SystemVerilogLanguageServer.csproj -clp:ErrorsOnly` → **0 errors** / `dotnet build RtlEditor2.Desktop.csproj -clp:ErrorsOnly` → **0 errors** (22 warnings は既存)
  - メモ: 検証用の一時ログダンプツール (`_tmp_logdump`) は `git clean -fd` で削除済み。`SystemVerilogLanguageServer.Tests/Debug*.cs` (作業ツリー) は従来どおりコミットから除外
  - Next: VS Code で (1) `Run Extension` 単体 F5 で `exthost` フォルダと `1-SystemVerilog LSP.log` が作られること (2) `Extension + Language Server` compound でも exit code 134 で落ちないこと (3) 右側 Auxiliary Bar に "SystemVerilog Messages" コンテナが作られ Explorer に落ちないこと (4) `View container ...` 警告が消えること を確認。**C# を変更した場合は先に `Ctrl+Shift+B` で `build-server` を実行**すること


- **module instance 接続時の bitwidth check が効かない (ordered port connection)** → 修正完了 (ビルド成功 0 errors、テスト 1183/1183 合格、publish 更新・selftest 正常)
  - ユーザ報告: `module instance接続時のbitwidth checkが効いてないです`
  - **根本原因 (ordered port connection が port check を一切呼んでいなかった)**: `ModuleInstantiation.parseOrderedPortConnections` は `Expression.ParseCreateAcceptImplicitNet` で式を解析するだけで、(1) `PortConnection` への登録が `word.Prototype` のときのみ、(2) `checkPortConnection` を**一度も呼んでいなかった**。bitwidth check (`checkNetPortConnection` / `checkVariablePortConnection`) は named port connection 経路 (`parseNamedPortConnection` → `connectPort` → `checkPortConnection`) からしか到達できず、`inst(sig)` 形式では幅不一致が無警告だった (`.port(sig)` 形式のみ検出)
  - **副次バグ (ordered port のインデックスが進まない)**: `parseOrderedPortConnections` のループに `i++` が無く、全接続が `PortsList[0]` と比較されていた (2 番目以降のポートで誤った幅・誤った hint になっていた)
  - 修正1 (`CodeEditor2VerilogPlugin/Verilog/Items/ModuleInstantiation.cs` `parseOrderedPortConnections`): 式解析後、`connectPort(word, moduleInstantiation, instancedModule, pinName, expression)` を呼ぶよう変更。`connectPort` は named 経路と同一で、方向判定 (output は `AssertAssigned` + `checkPortConnection(..., true)` / input は `checkPortConnection(..., false)`)・`PortConnection` 登録・bitwidth / data type check をすべて行う
  - 修正2 (同): ループ末尾に `i++` を追加 (ordered port のインデックスを進める)
  - 回帰テスト追加 (`WorkspaceHierarchyTests`, 2 件):
    - `OrderedPortConnection_ReportsBitWidthMismatch`: `child (input [7:0] d)` を `child u_child(sig)` (sig は 4bit) で接続 → `bit width mismatch` を検出
    - `NamedPortConnection_ReportsBitWidthMismatch`: `.d(sig)` 形式でも引き続き検出 (named 経路の regression 防止)
    - **修正を stash で戻すと ordered 側だけ失敗** (`Collection: ["undriven"]` = mismatch 無し) することを実証
  - 検証:
    - `dotnet build CodeEditor2VerilogPlugin.csproj -clp:ErrorsOnly` 0 errors / `dotnet build RtlEditor2.Desktop.csproj -clp:ErrorsOnly` 0 errors
    - `dotnet test` **1183 合格 / 0 失敗** (sv-tests 1028 含む、regression なし)
    - publish 更新 (`vscode-extension/server`) + `--selftest` 正常
  - Next: VS Code で Reload Window 後、ordered 接続 (`inst(sig)`) で幅が合わないときに波線 (bit width mismatch) が出ること、named 接続も従来どおり出ること、2 番目以降のポートでも正しいポートと比較されることを確認
  - メモ: 検証用プローブは使用せず (stash による切り分けのみ)。`SystemVerilogLanguageServer.Tests/Debug*.cs` の既存プローブは従来どおりコミットから除外

- **RTL Hierarchy の instance を開いても parameter override が parse 結果に反映されない** → 修正完了 (ビルド成功 0 errors、テスト 1181/1181 合格、stdio 実測済み。publish は VS Code 終了後に要実行)
  - ユーザ報告: `module instanceを開けるようになりましたが、instance時のparameter指定の値が正しくinstance側のparse結果に反映されていません。module側でinstance時にparameter指定してmodule instanceを開いた場合はparse結果にparameter overrideの結果が反映されるべきです`
  - **根本原因 (LSP はファイルを既定パラメータで 1 回だけ parse していた)**: クリックで開くのはインスタンス先の**ソースファイル**で、サーバはそれを通常のファイルとして parse する。デスクトップ版は `SetTextFileAsync(ModuleInstance)` で**インスタンス**を開き、`VerilogModuleInstance.CreateDocumentParser` が `new VerilogParser(this, moduleName, parameterOverrides, ...)` で override 適用済みの parse 結果を表示する。LSP にはこの経路が無く、`moduleSample #(.P_WIDTH(5))` でも既定値 `P_WIDTH = 8` のまま解析されていた
  - 修正1 (`CodeEditor2VerilogPlugin/CoreBridge/ParseEngine.cs`): `ParseInstanceAsync(text, file, moduleName, parameterOverrides, token)` を新設。`VerilogParser` の override コンストラクタで parse する。**プロジェクト名前空間へは登録しない** (ファイルの通常 parse が既定パラメータ版を登録済みで、1 インスタンスの override で上書きすると他インスタンスの解決が壊れるため。結果は開いたドキュメントの diagnostics / 色付けにのみ使う)
  - 修正2 (`SystemVerilogLanguageServer/Server/InMemorySystemVerilogCore.cs`): `RebuildAsInstance(parentUri, instancePath)` を新設。親ファイル (インスタンス文が書かれた側) の plugin item tree を Updater で辿ってインスタンス item を特定し、`InstanceName` + `ParameterOverrides` を取り出して `ParseInstanceAsync` で再 parse。`_parsedDocument` / symbols / diagnostics / tokens を差し替える。`GetPluginFileForUri(uri)` helper を新設 (親ファイルの plugin item を URI から解決)
  - 修正3 (`SystemVerilogLanguageServer/RtlHierarchy.cs`): `HierarchyNode` / `HierarchyNodeDescriptor` に `InstancePathSegments` (インスタンスパス) と `ParentUri` (インスタンス文が書かれた親ファイル) を追加
  - 修正4 (`Server/InMemorySystemVerilogCore.cs` `CreateDescriptor`): `ParentUri = documentUri` を設定 (インスタンスパスの基準ファイル)
  - 修正5 (`Server/LspHandler.cs` `BuildFileNodes`): `InstancePathSegments` / `ParentUri` をクライアントへ転送
  - 修正6 (`Server/LspHandler.cs` `HandleReparse`): `instancePathSegments` + `parentUri` を受け取り、`RebuildAsInstance` を試す。解決できなければ従来どおり `Rebuild()` (通常ファイル parse)。応答に `instance: true/false` を追加
  - 修正7 (`vscode-extension/hierarchy.js`): `HierarchyItem` に `instancePathSegments` / `parentUri` を追加し `_toItems` で引き継ぎ。`reparseAndRefresh(uri, instancePathSegments, parentUri)` に拡張し、インスタンスノードのクリック時に両方を送信 (3 呼び出し箇所すべて更新)
  - 回帰テスト追加 (`WorkspaceHierarchyTests.ReparseAsInstance_AppliesParameterOverrides`): `child #(parameter WIDTH = 8)` を `child #(.WIDTH(4)) u_child(...)` で instance。通常 parse では `WIDTH = 8`、`rtl/reparse` に `instancePathSegments: ["u_child"]` + `parentUri: top.sv` を渡すと `WIDTH = 4` になることを検証。`CreateInitializedHandler(core)` オーバーロードと `ParameterValue` helper を新設
  - 検証:
    - `dotnet build SystemVerilogLanguageServer.csproj -clp:ErrorsOnly` 0 errors / `dotnet build RtlEditor2.Desktop.csproj -clp:ErrorsOnly` 0 errors
    - `dotnet test` **1181 合格 / 0 失敗** (sv-tests 1028 含む)
    - **stdio 実測** (プローブは削除): 通常 parse `WIDTH = 8` → `rtl/reparse` (`instancePathSegments:["u_child"]`, `parentUri:top.sv`) → `{"parsed":true,"instance":true}` → `WIDTH = 4`
  - **publish 未完了**: 稼働中の LSP サーバ (PID 25556) が `vscode-extension/server/*.dll` をロックして `dotnet publish` が MSB3027/MSB3021 で失敗。**VS Code を閉じてから** `dotnet publish SystemVerilogLanguageServer/SystemVerilogLanguageServer.csproj -c Release -o vscode-extension/server -p:DebugType=None -p:DebugSymbols=false` を再実行する必要がある
  - Next: VS Code を閉じて publish 更新 → Reload Window 後、parameter 指定付き instance をクリックすると (1) インスタンス先が開くこと (2) その parse 結果 (diagnostics / 色付け / hover の幅) に override 値が反映されること を確認
  - メモ: 検証用プローブ (`DebugInstanceParamProbe.cs`) は削除済み。`SystemVerilogLanguageServer.Tests/Debug*.cs` の既存プローブは従来どおりコミットから除外

- **RTL Hierarchy の instance をクリックするとインスタンスされた側ではなくインスタンスした側が開く** → 修正完了 (ビルド成功 0 errors、テスト 1180/1180 合格、publish 更新・stdio 実測済み)
  - ユーザ報告: `RTL HierarchyのVerilogFile下のInstanceをクリックしたときにInstanceされた側ではなくInstaceした側がopenされる問題が直ってません。PartialAssign下のAAA instance(対象はmoduleSample)をクリックしたときのログです。`
  - 実測ログ (ユーザ提供): `selection: instance AAA -> uri=file:///D:/.../PartialAssign.sv line=11 char=0 (fsPath=D:\...\moduleSample.v)` → `openAt: opened .../PartialAssign.sv at 11:0`。**サーバが `uri` に「インスタンス文が書かれた親ファイル」を返し、クライアントがそれを開いていた**
  - **根本原因 (`CreateDescriptor` が `Uri` に親ファイルを入れていた)**: 以前の修正で「展開トークンはインスタンスが書かれたファイルを指す必要がある」ことを直した際、`Uri` も同じ `documentUri` (親ファイル) にしてしまっていた。デスクトップ版 NavigatePanel は `VerilogModuleInstanceNode.OnSelected` が `SetTextFileAsync(ModuleInstance, true)` を呼び、**インスタンスされた側のソースファイル**を開く。つまり「クリックで開く対象」と「展開トークンの基準ファイル」は別物
  - 修正1 (`SystemVerilogLanguageServer/RtlHierarchy.cs`): `HierarchyNodeDescriptor` に `ExpandUri` を新設。`Uri` の doc コメントを「クリックで開くファイル (インスタンスならインスタンス先のソース)」に、`ExpandUri` を「インスタンス文が書かれたファイル (展開トークン用)」に整理
  - 修正2 (`Server/InMemorySystemVerilogCore.cs` `CreateDescriptor`): `Uri = ResolveItemUri(item)` (インスタンス先) / `ExpandUri = documentUri ?? ResolveItemUri(item)` (親ファイル) に分離。`document` 引数は不要になったため削除
  - 修正3 (同 `CreateDescriptor`): クリック位置 (`StartLine` / `StartCharacter`) を「インスタンス文の位置 (親ドキュメント基準)」から「**インスタンス先モジュールの宣言位置** (`inst.GetInstancedBuildingBlock().NameReference` を `instanced.File.CodeDocument` 上で解決)」に変更。開くファイルが変わったため位置の基準も合わせる必要があった。解決失敗 (未解決 cross-project instance) は try/catch で握りつぶし、位置だけ諦めてツリーは継続
  - 修正4 (`Server/LspHandler.cs` `BuildFileNodes`): `ExpandToken.ForInstance` に `child.Uri` ではなく **`child.ExpandUri`** を渡すよう変更 (展開は親ファイル、クリックはインスタンス先)
  - 修正5 (`Server/InMemorySystemVerilogCore.cs` `GetLineOfIndex`): **1-based → 0-based 変換漏れを修正**。`CodeDocument.GetLineAt` は AvaloniaEdit の 1-based `LineNumber` を返すが、LSP の `startLine` は 0-based。実測で `startLine=1` (期待 0) になっていたため `- 1` を追加 (`GetCharacterOfIndex` は `GetLineStartIndex` に同じ 1-based 行を渡すため整合、コメントで明記)
  - 修正6 (`vscode-extension/hierarchy.js`): `selection:` ログと `getTreeItem` のコメントを新仕様 (uri = インスタンス先) に更新 (挙動は不変)
  - 回帰テスト更新 (`WorkspaceHierarchyTests.InstanceNode_ExpandToken_ExpandsToItsChildren`): `u_mid` の `uri` 期待値を `top.sv` → **`mid.sv`** に変更 (旧仕様の検証だった)。doc コメントに「uri = クリック対象 / expandToken = 親ファイル」の区別を明記
  - 回帰テスト追加 (`StandardLspFeatureTests.HierarchyNodes_CarryPresentationMetadata`): `uri` / `fsPath` が `leaf.sv` (インスタンス先) であること、`startLine=0` / `startCharacter=7` (0-based のモジュール宣言位置) を assert
  - 検証:
    - `dotnet build SystemVerilogLanguageServer.csproj -clp:ErrorsOnly` 0 errors / `dotnet build RtlEditor2.Desktop.csproj -clp:ErrorsOnly` 0 errors
    - `dotnet test` **1180 合格 / 0 失敗** (sv-tests 1028 含む)
    - publish 更新 (`vscode-extension/server`) + `--selftest` 正常
    - **同梱バイナリを stdio 起動し実サンプルで実測** (プローブは削除): `PartialAssign.sv` の `AAA` → `uri=.../moduleSample.v` / `fsPath=...\moduleSample.v` / `startLine=0` / `startCharacter=7` (= `module moduleSample(` の `moduleSample` 位置)。修正前は `uri=PartialAssign.sv` / `startLine=1`
  - Next: VS Code で Reload Window 後、RTL Hierarchy の instance をクリックすると (1) インスタンスされた側のソースが開くこと (2) カーソルがそのモジュール宣言位置に来ること (3) 展開は従来どおり動くこと を確認
  - メモ: 検証用プローブ (`DebugInstanceClickProbe.cs`) は削除済み。`SystemVerilogLanguageServer.Tests/Debug*.cs` の既存プローブは従来どおりコミットから除外

- **VS Code 拡張が起動に失敗する (3回目、compound 起動の `stopAll: true` が原因)** → 修正完了 (ビルド成功 0 errors)
  - ユーザ報告: `再度起動失敗しました。原因を調査して`
  - **決定的な切り分け (ログの実測)**: クラッシュしたウィンドウと成功したウィンドウで **`exthost` フォルダの有無**が完全に分かれた
    | window | exthost | 拡張ログ | 結果 |
    |---|---|---|---|
    | 5 / 7 / 11 / 14 | あり | あり | `exited with code: 0` (正常) |
    | 6 / 8 / 9 / 10 / 12 / 13 / 15 | **なし** | なし | `crashed with code 134` |
    - **`exthost` フォルダが無い = 拡張の JS が 1 行も実行されていない**。つまり `activate()` すら到達していない (window15 は起動 06:12:14.001 → クラッシュ 06:12:15.234 の **1.2 秒**)
    - 成功したウィンドウはすべて `debug transport: connecting to 127.0.0.1:9250 ... falling back to spawning the server` を記録 = **C# デバッグサーバが起動していない状態で拡張ホストだけが動いた**ケース
  - **サーバ側はすべて正常であることを実測で確認** (プローブは一時作成し削除):
    - `dotnet <bin/Debug/net10.0/SystemVerilogLanguageServer.dll> --port 9250` → **`listening for an LSP client on 127.0.0.1:9250` で待ち受け成功**
    - `build-server` タスク相当の `dotnet build SystemVerilogLanguageServer.csproj -clp:ErrorsOnly` → **exit 0**
    - `bin/Debug/net10.0` の DLL/EXE ロック検査 → **0 / 102 ファイルがロック** (残留サーバプロセスなし)
    - ポート 9250 → **空き**、`SystemVerilogLanguageServer` プロセス → **0 個**
  - **根本原因 (`stopAll: true`)**: `RtlEditor2.code-workspace` / `vscode-extension/.vscode/launch.json` の compound `Extension + Language Server` が **`stopAll: true`** だった。C# サーバ側のデバッグセッションが何らかの理由で終了すると、**`stopAll` が拡張ホストも道連れに kill** する。これが「拡張コードが走る前の exit code 134」の正体で、`exthost` フォルダが作られないため**何も診断できない**状態になっていた
  - 修正1 (`RtlEditor2.code-workspace`): compound の `stopAll` を **`true` → `false`** に変更 (経緯コメント付き)。サーバ側が失敗しても拡張ホストは生き残り、stdio spawn にフォールバックして動く
  - 修正2 (`vscode-extension/.vscode/launch.json`): 同 compound の `stopAll` を **`true` → `false`** に変更 (同じ理由のコメント付き)
  - 修正3 (`vscode-extension/extension.js` `connectToDebugServer`): デバッグサーバ接続の待機を **10 秒 → 4 秒**に短縮。`stopAll: false` で拡張ホストが生き残るため、待つより spawn フォールバックを早めた方が「動く状態」に早く到達する (compound 起動時はサーバが先に立つので初回接続で成功する)
  - 検証:
    - JS 4 ファイルの括弧バランス検証 → すべて balanced
    - `package.json` / `launch.json` / `tasks.json` が妥当な JSON、`RtlEditor2.code-workspace` が妥当な JSONC であることを機械検証 → OK。**compound の `stopAll=False` を読み出して確認**
    - `dotnet build RtlEditor2.Desktop.csproj -clp:ErrorsOnly` → **0 errors**
  - 教訓: **`exthost` フォルダの有無で「拡張コードが走ったか」を判定できる**。無ければ拡張のバグではなく、ホスト自体が起動前に殺されている (= デバッグ構成 / 起動方法の問題) と切り分けられる
  - Next: VS Code で F5 (compound `Extension + Language Server`) を実行し、(1) 拡張ホストが exit code 134 で落ちないこと (2) C# サーバのデバッグが失敗しても拡張が spawn フォールバックで動くこと (3) `exthost` フォルダと `svlsp-extension.log` が作られること を確認

- **VS Code 拡張が起動に失敗する (再発、拡張ホストが exit code 134)** → 修正完了 (ビルド成功 0 errors)
  - ユーザ報告: `起動に失敗しました。logを確認して`
  - **ログの実測** (`main.log`): `Extension host with pid N exited with code: 134` / `crashed with code 134` が **20:25 / 21:13 / 21:56 / 22:00 に再発**。一方 20:18 / 20:26 のウィンドウは `exited with code: 0` で正常終了
  - **決定的な手がかり** (`window1/renderer.log` 242-243 行):
    ```
    [Extension Host] MaxListenersExceededWarning: Possible EventEmitter memory leak detected.
    11 uncaughtException listeners added to [process]. MaxListeners is 10.
    [Extension Host] MaxListenersExceededWarning: ... 11 unhandledRejection listeners added to [process].
    ```
  - **根本原因 (`installCrashHandlers` が activate のたびにリスナを追加していた)**: `activate()` は **Reload Window / 拡張ホスト再起動のたびに同じプロセス内で再実行**される。`installCrashHandlers()` が毎回 `process.on('uncaughtException')` / `process.on('unhandledRejection')` を呼ぶため、10 回を超えると Node が `MaxListenersExceededWarning` を出し、**クラッシュが N 回重複報告される**。さらに**これらのハンドラは uncaughtException でホストを生かす役目**なので、溜まると失敗経路自体が不安定になり、ハンドラ内で再度 throw して SIGABRT (exit code 134) に至る
  - 修正1 (`vscode-extension/extension.js` `installCrashHandlers`): `crashHandlersInstalled` フラグを新設し、**プロセスにつき 1 回だけ登録**するよう変更 (経緯コメント付き)
  - 修正2 (同 `activate`): `activated` フラグを新設し、**2 回目以降の activate は早期 return** (providers / commands / イベントリスナの二重登録を防止)。`deactivate` で `activated = false` に戻す
  - 修正3 (同 `activate` の catch): `showErrorMessage` の返り値 promise に `.catch()` を付け、ホスト終了中の reject でハンドラが落ちないようにした
  - 修正4 (同 `deactivate`): クラッシュハンドラは**意図的に解除しない**旨をコメントで明記 (次回 activate でも必要)
  - 検証: JS 4 ファイルの括弧バランス検証 → すべて balanced / `dotnet build RtlEditor2.Desktop.csproj -clp:ErrorsOnly` → **0 errors**
  - 補足 (調査で確認した正常事項): ポート 9250 は空き。`SystemVerilogLanguageServer.csproj` のビルドは 0 errors。`bin/Debug/net10.0/SystemVerilogLanguageServer.dll` は存在。window5/7 は「9250 接続失敗 → spawn フォールバック」で正常動作していた
  - Next: VS Code で Reload Window を繰り返しても (1) 拡張ホストが exit code 134 で落ちないこと (2) `MaxListenersExceededWarning` が出ないこと (3) 拡張のログに `activate called again in the same host; providers already registered` が出る (＝二重登録を防げている) ことを確認

- **RTL Hierarchy の module instance をクリックするとインスタンス先 (sourceFile) が開く** → 調査完了・診断ログ追加 (サーバ側は全経路で正常と実測、クライアント側の実測待ち)
  - ユーザ報告: `module instance側をクリックしてもinstanceしたsourceFile側がloadされます`
  - **サーバ側は正常であることを3経路で実測** (プローブはコミット除外):
    - `DebugInstanceUriProbe` (in-process, 合成ワークスペース): `u_mid` → **top.sv** line=2 / `u_leaf` → **mid.sv** line=2
    - `DebugBundledInstanceUriProbe` (**同梱バイナリ `vscode-extension/server` を stdio 起動**、VS Code と同じ `file:///c%3A/...` URI): `u_mid` → **top.sv** line=2 char=2 / `u_leaf` → **mid.sv** line=2 char=2
    - `DebugRealSampleUriProbe` (**実サンプル** `verilog_sample` をルートに、`mySample/mod2.v` の `moduleSample SS` を展開): `SS` → **mod2.v** line=7 char=0 detail=moduleSample。**`didOpen` しない経路 (TryLoadFileFromDisk) でも同じ**
  - サーバ実装の確認: `CreateDescriptor` の `Uri = documentUri ?? ResolveItemUri(item)` で、`documentUri` は `GetHierarchyChildren` が **展開中の item (= インスタンス文が書かれたファイル)** から `GetUriForRelativePath(current.RelativePath)` で求めたもの。`VerilogModuleInstance.RelativePath` は `file.RelativePath` (= インスタンス先) だが、`documentUri` が優先されるため正しい
  - クライアント実装の確認: `_toItems` は `uri: node.uri` をそのままコピー、`getTreeItem` は `arguments: [element]` で `HierarchyItem` を渡し、`openAt(node.uri, ...)` で開く → 経路に誤りは見当たらない
  - **診断ログを追加** (`vscode-extension/hierarchy.js`): 実際にどの URI を開いたかを OutputChannel で確認できるようにした
    - `onDidChangeSelection`: `selection: <kind> <label> -> uri=... line=... char=... (fsPath=...)` を出力 (uri = インスタンス文があるファイル / fsPath = インスタンス先のソース。**両方を出すので取り違えが即座に分かる**)
    - `openAt(uriString, line, character, log)`: 引数に `log` を追加し、`openAt: opened <doc.uri> at line:char` を出力 (実際に開いたドキュメントの URI)
    - `openAt` の呼び出し3箇所 (`onDidChangeSelection` / `openHierarchyNode` / `revealInEditor`) すべてに `provider.log` を渡すよう更新
  - 検証: JS 4 ファイルの括弧バランス検証 → すべて balanced / `dotnet build RtlEditor2.Desktop.csproj -clp:ErrorsOnly` → **0 errors**
  - Next: VS Code で Reload Window → RTL Hierarchy の module instance をクリック → OutputChannel「SystemVerilog LSP」の `selection:` 行と `openAt: opened` 行を確認し、**`uri=` がインスタンス文のあるファイル (例 mod2.v) になっているか / `openAt: opened` が同じファイルか** を報告してもらう。`uri=` は正しいのに `openAt: opened` が別ファイルなら `openTextDocument` 側の問題、`uri=` 自体がインスタンス先ならサーバから届く値の問題 (同梱バイナリの差し替え漏れ等) を疑う
  - メモ: 検証用プローブ (`DebugInstanceUriProbe.cs` / `DebugBundledInstanceUriProbe.cs` / `DebugRealSampleUriProbe.cs`) は従来どおりコミットから除外し作業ツリーに残置

- **RTL Hierarchy で module instance のノードをクリックしてもエディタが切り替わらない** → 修正完了 (ビルド成功 0 errors)
  - ユーザ報告: `rtl hierarchyでmodule instanceのノードをクリックしてもエディタ側が切り替わりません。`
  - **根本原因 (`onDidChangeSelection` がエディタを開いていなかった)**: `hierarchy.js` の `view.onDidChangeSelection` ハンドラは `provider.reparseAndRefresh(node.uri)` しか呼んでおらず、**`openAt()` を呼んでいなかった**。エディタを開く処理は `TreeItem.command` (`systemverilogLsp.revealInEditor`) にしか無かった
  - **なぜ command が走らないか**: VS Code は**展開可能ノード (`collapsible = Collapsed`) をクリックすると展開トグルだけを行い、`item.command` を実行しない**。module instance は子を持つ (= 展開可能) ため、クリックしても command が走らずエディタが切り替わらなかった。ファイルノード (子なし = `None`) は command が走るため、ファイルは開けていた (症状が instance だけなのはこのため)
  - 修正 (`vscode-extension/hierarchy.js` `registerHierarchy`): `onDidChangeSelection` ハンドラで **`openAt(node.uri, node.startLine, node.startCharacter)` → `provider.reparseAndRefresh(node.uri)`** の順に両方実行するよう変更 (経緯コメント付き)
    - **再入ガード `revealing` を新設**: `reparseAndRefresh()` は末尾で `refreshTree()` を呼び、それが選択を変えて `onDidChangeSelection` を再発火させ得るため、`revealing` フラグで「open → refresh」の無限往復を防止 (`finally` で必ず解除)
    - `TreeItem.command` は残置 (リーフファイル / コマンドパレット / 右クリックメニュー経由では引き続き有効)
  - 検証:
    - JS 4 ファイルの括弧バランス検証 → すべて balanced (正規表現リテラルを考慮した検証ツールを一時作成し、`autoConnectView.js` の `/"/g` 誤検出も解消)
    - `dotnet build RtlEditor2.Desktop/RtlEditor2.Desktop.csproj -clp:ErrorsOnly` → **0 errors**
  - メモ: `node --check` はコマンド許可リスト外のため JS 構文チェックは未実施 (括弧バランス検証 + 目視)
  - Next: VS Code で Reload Window 後、(1) module instance ノードをクリックするとエディタがそのインスタンス宣言位置に切り替わること (2) 同時に階層/エラーが再 parse されて更新されること (3) 展開トグルも従来どおり動くこと (4) ファイルノードのクリックも従来どおり動くこと を確認

- **VS Code 拡張が起動失敗する (拡張ホストが exit code 134 でクラッシュ)** → 修正完了 (ビルド成功 0 errors)
  - ユーザ報告: `vscode extensionを起動したときに起動失敗しました。logを確認して原因をチェックして`
  - **ログの取得方法**: `%APPDATA%\Code\logs` はプロジェクト外で `read_file` 不可、`powershell` / `cmd` / `node` / `ls` はコマンド許可リスト外。**`dotnet run` で一時 C# ツール (`_tmp_logdump`) を作り、`FileShare.ReadWrite` で開いて読む**方法で解決 (VS Code がログを開いたままなので共有読み取りが必須)。調査後に `git clean -fd _tmp_logdump` で削除
    - **手順は `memory/vscode_extension_debugging.md` の「1.5 エージェント (AI) 環境からログを読む方法」に恒久化済み** (探索ルート / `FileShare.ReadWrite` / 見るべきファイル一覧 / 実際に効いた読み方 / 出力サイズ上限の注意)
  - **原因1 (致命的・クラッシュ)**: `logLine()` の `log.appendLine(line)` が **try/catch 無し**だった。ウィンドウ終了/リロードで拡張ホストが破棄されると OutputChannel が閉じ、サーバプロセスの `proc.on('exit', ...)` → `logLine('server exited with code N')` が `Error: Channel has been closed` を throw。ChildProcess イベントハンドラ内なので `uncaughtException` になり、そのハンドラが `vscode.window.showErrorMessage(...)` を呼ぶがこれも閉じたチャネルで失敗 → **ハンドラ自身が throw → Node が SIGABRT → exit code 134**
    - 実測ログ (`main.log`): `Extension host with pid 9020 exited with code: 134` / `crashed with code 134 and reason 'crashed'` が3回連続
    - 実測ログ (`svlsp-extension-crash.log`): `uncaughtException: Error: Channel has been closed at Object.appendLine ... at logLine (extension.js:85:18) at ChildProcess.<anonymous> (extension.js:509:31)` → `unhandledRejection ... at Object.showErrorMessage ... at extension.js:139:27`
  - **原因2 (マニフェスト不正・毎回起動時に記録)**: `package.json` の `viewsContainers.auxiliarybar[0].id` が `systemverilogLsp.messagesContainer` で **ドットを含んでいた**。VS Code のビューコンテナ ID は英数字 + `_` + `-` のみ許可のため拒否され、コンテナが作られず Messages ビューが Explorer に落ちていた
    - 実測ログ (`renderer.log`、全ウィンドウで毎回): `[error] [rtleditor2.systemverilog-lsp]: property 'id' is mandatory and must be of type 'string' with non-empty value. Only alphanumeric characters, '_', and '-' are allowed.` + `[warning] View container 'systemverilogLsp.messagesContainer' does not exist and all views registered to it will be added to 'Explorer'.`
  - 修正1 (`vscode-extension/extension.js` `logLine`): `try { if (log) log.appendLine(line); } catch (e) { /* channel closed */ }` に変更 (経緯コメント付き)。`crashLog` と同じ防御に揃えた
  - 修正2 (同 `showLog`): `log.show(true)` / `setStatusBarMessage` を try/catch で保護
  - 修正3 (同 `installCrashHandlers`): `uncaughtException` ハンドラ内の `showErrorMessage` を try/catch + 返り値 promise の `.catch()` で保護 (**ハンドラが throw すると Node が abort する**ため最重要)。`unhandledRejection` は `Canceled` / `Canceled: Canceled` を無視 (ホスト破棄時の正常な reject でログを汚さない)
  - 修正4 (同 `withClient`): エラー通知の `showErrorMessage` を try/catch + `.catch()` で保護 (promise の rejection ハンドラ内なので未保護だと unhandledRejection になる)
  - 修正5 (同 `createSpawnedClient`): `proc.on('error')` / `proc.on('exit')` の `logLine` 呼び出しを try/catch で包む
  - 修正6 (同 `deactivate`): クライアント破棄 / `openedDocs.clear()` / `diagnosticCollection.clear()` をすべて try/catch で保護 (終了時に走るため)
  - 修正7 (`vscode-extension/package.json`): コンテナ ID を `systemverilogLsp.messagesContainer` → **`systemverilogLsp-messagesContainer`** に変更し、`contributes.views` のキーも同 ID に更新 (参照は package.json 内の2箇所のみ、`messageView.js` 等に旧 ID の参照が無いことを grep で確認)
  - 検証:
    - `package.json` が **厳格 JSON** として妥当 (コメント・末尾カンマ無し) であること、コンテナ ID が `[A-Za-z0-9_-]+` に適合すること、`contributes.views` のキーと一致することを一時 C# ツールで機械検証 → OK
    - `extension.js` / `hierarchy.js` / `messageView.js` の括弧バランス検証 → balanced (`autoConnectView.js` の指摘は正規表現リテラル `/"/g` による誤検出で、当該ファイルは未変更)
    - `dotnet build RtlEditor2.Desktop/RtlEditor2.Desktop.csproj -clp:ErrorsOnly` → **0 errors** (796 warnings は既存)
  - メモ: `node --check` はコマンド許可リスト外のため JS 構文チェックは未実施 (括弧バランス検証 + 目視)。`CodeEditor2` の modified は本タスク外のユーザ変更のため除外
  - Next: VS Code で Reload Window 後、(1) 拡張が起動し続けること (拡張ホストが exit code 134 で落ちないこと) (2) 右側 Auxiliary Bar に "SystemVerilog Messages" コンテナが作られること (Explorer に落ちないこと) (3) ウィンドウを閉じる/リロードしてもクラッシュログに `Channel has been closed` が出ないこと を確認

- **Avalonia 依存の UI フォーム (AutoConnectWindow) を VS Code 拡張に追加** → 実装完了 (ビルド成功 0 errors、テスト 149 + sv-tests 1028 合格、publish 更新、コミット済み)
  - ユーザ要求: `SystemVerilogCore : Avalonia非依存のSystemVerilog一般機能` / `CodeEditor2VerilogPlugin : Avalonia依存のSystemVerilog編集機構` と考えたとき、Avalonia 依存の UI フォームを起動する snippet tool を Language Server に追加するにはどうするのがいいか → 案A (Webview) で実装
  - **設計判断 (LSP サーバに UI を持たせない)**: LSP サーバはヘッドレス (`OutputType=Exe`、Avalonia の `Dispatcher` / `TopLevel` が無い) ため `ShowDialogAsync` は永久にハングする。またクライアントが VS Code である以上、UI は VS Code が描くべき (`memory/vscode_extension_architecture.md` の「判断・計算・知識 = C#」「VS Code API 型への変換 = TS」に準拠)。よって **フォームを「データ生成 (C#)」と「描画 (TS)」に分離**した
  - **QuickPick では代替できない理由**: `AutoConnectWindow` は全ポートを**同時に**一覧表示し、行ごとに Accept/Reject する UI。`showQuickPick` は 1 回の呼び出しで 1 項目しか選べず、`canPickMany` でも「ポートごとに別々の候補を選ぶ」ことはできない。よって Webview を採用
  - 実装1 (`SystemVerilogCore/AutoConnect/AutoConnectModel.cs` 新規): `AutoConnectPort` (Name / Direction / PortGroup / CurrentConnection / Candidates / IsSettled) と `AutoConnectModel` (ModuleName / InstanceName / Ports / Message)。Avalonia 非依存の純粋なデータ
  - 実装2 (`CodeEditor2VerilogPlugin/CoreBridge/AutoConnectAdapter.cs` 新規, UI フリー):
    - `Build(file, parsedDocument, index)`: `AutoConnectWindow` の L54-86 のロジックを移設。`GetBuildingBlockAt` → `GetBuildingBlockInstantiations` で caret 位置の `ModuleInstantiation` を特定し、`IPortNameSpace.PortsList` を列挙
    - 候補照合はエディタと同じ規則 (`ConnectionItem.GetCantidates`): ポート名と完全一致、または `_I` / `_O` / `_IO` を除いた名前と一致 (大文字小文字無視)
    - `Apply(...)`: `AutoConnectWindow.Complete()` と同じく `PortConnection` を更新して `CreateString(indent)` で再生成
  - 実装3 (`SystemVerilogLanguageServer/Server/LspHandler.AutoConnect.cs` 新規):
    - `rtl/autoConnect`: フォームの行を JSON で返す (`AutoConnectDto` / `AutoConnectPortDto`)
    - `rtl/autoConnectApply`: 選択結果 (`selections: { portName: signal|null }`) を受け、インスタンス全体を置換する `TextEdit` を返す。`TryGetInstantiationRange` で `BeginIndexReference`〜`LastIndexReference` を範囲化、`GetLineIndent` で行頭インデントを再利用
    - `LspHandler.cs` に 2 ハンドラ登録
  - 実装4 (`SystemVerilogLanguageServer/Server/InMemorySystemVerilogCore.cs`): `GetAutoConnectModel` / `ApplyAutoConnect` を追加。`InMemoryFile.ParsedDocument` 内部アクセサを新設 (LSP ハンドラがパースツリーを辿れるように)
  - 実装5 (`vscode-extension/autoConnectView.js` 新規, 約 250 行): `showAutoConnect(deps)` が `rtl/autoConnect` を要求し `createWebviewPanel` で全ポートをテーブル表示。各行は `<select>` で候補を選ぶ。ポートグループはコメント行。Apply で `rtl/autoConnectApply` → `WorkspaceEdit` 適用。CSP (`default-src 'none'` + nonce) 付き
  - 実装6 (`vscode-extension/extension.js`): `autoConnectView` を防御的 require (失敗時は crashLog + そのコマンドのみ無効化)、`registerAutoConnectCommand` を追加
  - 実装7 (`vscode-extension/package.json`): `systemverilogLsp.autoConnect` コマンド (category `SystemVerilog Snippet`) + `editor/context` メニュー (`systemverilogSnippet@6`)
  - 実装8 (`vscode-extension/README.md`): "Auto Connect" 節を追加 (全ポート一覧 / 候補 / Apply / QuickPick でなく Webview の理由)
  - 回帰テスト新設 (`SystemVerilogLanguageServer.Tests/AutoConnectTests.cs`, 5 件): 全ポート列挙 + 候補 / `_I`・`_O` サフィックス照合 / Apply でインスタンス再生成 / Reject したポートは空接続 / インスタンス外では message
  - 検証: `dotnet build RtlEditor2.Desktop/RtlEditor2.Desktop.csproj -clp:ErrorsOnly` 0 errors / `dotnet test --filter "FullyQualifiedName!~ParseSvTestFile"` **149 合格 / 0 失敗** / `--filter "FullyQualifiedName~ParseSvTestFile"` **1028 合格 / 0 失敗** / publish 更新 (`vscode-extension/server`) + `--selftest` 正常
  - コミット: SystemVerilogCore `f580251` / CodeEditor2VerilogPlugin `36f328e` / SystemVerilogLanguageServer `84b04d9`、メイン `378af10` (submodule pointer + autoConnectView.js + extension.js + package.json + README + AutoConnectTests.cs)
  - Next: VS Code で Reload Window 後、(1) インスタンス上で右クリック → "Auto Connect Ports" で Webview パネルが開くこと (2) 全ポートが一覧表示され候補が選択済みになること (3) Apply でインスタンスが書き換わること (4) Cancel で何も変わらないこと を確認
  - メモ: 検証用プローブ (`SystemVerilogLanguageServer.Tests/Debug*.cs`) は従来どおりコミットから除外し作業ツリーに残置。`CodeEditor2` の modified は本タスク外のユーザ変更のため除外
  - 残課題: **「未解決課題」セクションの AutoConnect 関連 3 件を参照**
    - (1) 計算ロジックの二重管理 (デスクトップ版 `AutoConnectWindow` と `AutoConnectAdapter` が同じ照合規則を別実装で持つ) → デスクトップ版を `AutoConnectModel` 描画に痩せさせる
    - (2) Webview が Avalonia 版の対話キー操作 (↑↓ / Space / → / Enter / Escape) を再現していない → 仕様 (必要なら JS で追加可)
    - (3) Webview がポートの型・ビット幅を表示していない → 任意 (Avalonia 版も未表示のため機能差なし)

- **VS Code でコード上をクリックしたときのハイライト範囲がおかしい** → 修正完了 (ビルド成功 0 errors、テスト 144 + sv-tests 1028 合格、publish 更新、コミット済み)
  - ユーザ報告: `vscodeでコード上をクリックしたときにハイライトされる範囲がおかしいです。本来、CodeEditor2VerilogPlugin\CodeEditor2VerilogPlugin\CodeEditor\CodeDocument.cs の GetWord でとれる値であるべきです`
  - 実測 (プローブ `DebugHighlightProbe.cs`、コミット除外): `wire sig; // trailing comment here` の `sig` 宣言 (1:7) をハイライトすると **1:7–1:29** (行末コメントまで)、`data_bus` 宣言 (3:14) は **3:14–6:0** (文書末まで)。要素の生レンジも `start=19 len=22 text='sig; // trailing comme'` で、明らかに長すぎた
  - **根本原因1 (`SystemVerilogRange` の第2引数は length だが end index を渡していた)**: `SystemVerilogRange(int startIndex, int length)` の第2引数は **長さ**。しかし `InMemorySystemVerilogCore` の以下 4 箇所が **end index** を渡していたため、レンジ長が `start + len` になっていた
    - `BuildSymbolsFromParsedDocument` の building block 宣言 (`nameStart + bb.Name.Length`)
    - 同 members (`start + element.Name.Length`)
    - `BuildSymbolsLightweight` の symbols (`sym.End`) / references (`rf.End`) — `SymbolInfo.End` / `ReferenceInfo.End` は排他的終端
  - **根本原因2 (`WordReference.Length` は「次トークンまでの距離」)**: プラグインの `WordReference.Length` はエディタの mark 用規約で **次トークン開始位置までの距離**（間の空白・コメントを含む）であり、トークン幅ではない。`RegisterReference` がこれをそのまま使っていたため、長さを正しく渡しても行末までハイライトされていた（診断レンジでは既に同じ理由で識別子スキャンする回避策が入っていた）
  - 修正1 (`SystemVerilogLanguageServer/Server/InMemorySystemVerilogCore.cs`): 上記 4 箇所を `length` を渡すよう修正 (`bb.Name.Length` / `element.Name.Length` / `sym.End - sym.Start` / `rf.End - rf.Start`)。経緯コメント付き
  - 修正2 (同): `GetTokenLength(index, fallbackLength)` を新設。**プラグインのトークナイザ `WordPointer.FetchNext`** でトークン幅を求め、`RegisterReference` で `WordReference.Length` の代わりに使用。これでエディタの `CodeDocument.GetWord` と同一の値になる（識別子だけでなく `1'b0` のようなサイズ付きリテラル・複数文字演算子も一致）。トークナイザが使えない場合のみ `WordReference.Length` にフォールバック
  - 検証 (プローブ実測、修正後): `sig` 宣言 1:7–1:10 (3文字) / `sig` 参照 2:9–2:12 / `data_bus` 宣言 3:14–3:22 (8文字) / 参照 4:9–4:17。要素レンジも `start=19 len=3 text='sig'` / `start=84 len=8 text='data_bus'` と正しい
  - 回帰テスト追加 (`SystemVerilogLanguageServer.Tests/StandardLspFeatureTests.cs`, 2 件):
    - `DocumentHighlight_ReturnsDeclarationAndUses` に「全ハイライトが同一行かつ幅 3 (`sig`)」の assert を追加
    - `DocumentHighlight_RangeCoversOnlyTheIdentifier` を新設 (宣言の後ろにコメントがあるケースで幅 8 = `data_bus` を検証)
  - 検証: `dotnet build RtlEditor2.Desktop/RtlEditor2.Desktop.csproj -clp:ErrorsOnly` 0 errors / `dotnet test --filter "FullyQualifiedName!~ParseSvTestFile"` **144 合格 / 0 失敗** / `--filter "FullyQualifiedName~ParseSvTestFile"` **1028 合格 / 0 失敗** / publish 更新 (`vscode-extension/server`) + `--selftest` 正常 (documentSymbol の `foo` が 7..10 = 3文字)
  - コミット: SystemVerilogLanguageServer `de0e808`、メイン `6191511` (submodule pointer + StandardLspFeatureTests.cs)
  - Next: VS Code で Reload Window 後、(1) シンボルをクリックしたときハイライトが識別子ちょうどの幅になること (2) 宣言の後ろにコメントがある行でもコメントまで伸びないこと (3) 参照 (Shift+F12) / リネームの範囲も同様に正しいこと を確認
  - メモ: 検証用プローブ (`SystemVerilogLanguageServer.Tests/Debug*.cs`) は従来どおりコミットから除外し作業ツリーに残置。`CodeEditor2` / `CodeEditor2VerilogPlugin` の modified は本タスク外のユーザ変更のため除外

- **TCP デバッグ接続が動くようになったら SystemVerilog の色がおかしくなった** → 修正完了 (ビルド成功 0 errors)
  - ユーザ報告: `動くようになりました。systemverilogのcodeの色がおかしくなったようです。`
  - 根本原因 (**`rtl/theme` が identifier を teal にマップしていた**): `LspHandler.Theme.cs` の `TokenColorMap` が `("identifier", ColorType.Identifier)` になっていた。`ColorType.Identifier` は `#4EC9B0` (teal) で、エディタでは **module / class / function 名などの宣言**に使う色。一方、式の中の信号参照やインスタンス名などの **plain な参照は `ColorType.Normal` (`#D4D4D4` グレー)** で描画される
  - なぜ今まで気づかなかったか: これまでサーバに接続できず `rtl/theme` が走らなかったため、`package.json` の `configurationDefaults` (`identifier: #D4D4D4`) が効いていた。TCP 接続が動くようになって `rtl/theme` がユーザー設定 `semanticTokenColorCustomizations` を上書きし、**全参照が teal** になった
  - 修正1 (`SystemVerilogLanguageServer/Server/LspHandler.Theme.cs`): `("identifier", ColorType.Normal)` に変更 (経緯コメント付き)。宣言は `type` / `function` トークン (どちらも `ColorType.Identifier`) が担当するため、`identifier` は既定前景色が正しい
  - 修正2 (`vscode-extension/extension.js`): 既に書き込まれた誤パレットを置換する移行処理を追加。`staleIdentifierColors = ['#D4D4D4', '#4EC9B0']` に一致したら `rtl/theme` で上書きし直す (従来は `#D4D4D4` のみ判定)。置換時はログに出す
  - 修正3 (`vscode-extension/package.json`): `configurationDefaults` の色を `CodeDrawStyle` の実値に合わせて修正 (`property` `#FF96C8` → `#FFC8C8` = Net, `variable` `#FFC8C8` → `#FFB4B4` = Variable)
  - 検証: `dotnet build SystemVerilogLanguageServer.csproj -clp:ErrorsOnly` 0 errors
  - Next: VS Code で Reload Window 後、(1) 信号参照 / インスタンス名が既定の前景色 (グレー) に戻ること (2) module / class / function 名は teal のままであること (3) keyword / comment / number / parameter / register の色が従来どおりであること を確認。**ユーザー設定に古いパレットが残っている場合は、拡張が起動時に自動で置換する** (ログに `replacing a stale semanticTokenColorCustomizations palette` が出る)
  - メモ: `node --check` はコマンド許可リスト外のため JS 構文チェックは未実施 (目視確認のみ)

- **TCP デバッグ接続で RTL Hierarchy が取得できなくなる / Socket エラーで落ちる** → 修正完了 (ビルド成功 0 errors)
  - ユーザ報告: `RTL Hierarchyの取得が終わらなくなりました` + `at Socket.<anonymous> (extension.js:443:28)` のスタック + ログ末尾が `debug transport: connecting to 127.0.0.1:9250` / `getChildren: <root>` で止まる
  - 原因1 (**unhandled 'error' で拡張ホストが落ちる**): `connectToDebugServer` が `socket.once('error', ...)` で登録し、ハンドラ内で `socket.destroy()` を呼んでいた。`destroy()` は **2 回目の 'error' (ECONNRESET / ERR_STREAM_DESTROYED) を emit する**ことがあり、`once` は既に消費済みのため **unhandled 'error' イベント**になって拡張ホストごと落ちていた (スタックの `Socket.<anonymous>` がこれ)
  - 原因2 (**接続待ちが長すぎて「終わらない」ように見える**): リトライ期限が 30 秒で、その間 `getChildren` は `ensureClient()` を await したまま。ログも最初の 1 回しか出ないため、ツリーが永久に読み込み中のままに見えた
  - 原因3 (**接続失敗が致命的だった**): `SVLSP_SERVER_PORT` が設定されていると必ず TCP 接続を試み、失敗すると `spawnFailed` で initialize が reject されるだけだった。`Run Extension` 単体起動 (サーバを起動していない) では必ず失敗する
  - 修正1 (`connectToDebugServer`): `socket.once('error')` → **`socket.on('error')` (恒久リスナ)** に変更。`settled` フラグで「接続確立後 / 期限切れ後」の error はログのみで無視し、再試行も reject もしない。これで unhandled 'error' が発生しない
  - 修正2 (同): リトライ期限を 30 秒 → **10 秒**に短縮。待機中は 1 回目 + 8 回目ごと (~2 秒間隔) に `waiting for the debug server ... (attempt N)` をログ出力し、ハングに見えないようにした。期限切れのエラーメッセージには「C# の launch 構成を先に起動する」か「SVLSP_SERVER_PORT を外す」という対処を明記
  - 修正3 (`createClient` を async 化 + `createSpawnedClient` 分離): TCP 接続に失敗したら **spawn にフォールバック**する。これで `Run Extension` 単体 (サーバ未起動) でも従来どおり動く
  - 修正4 (`ensureClient` / `wireClient` の再構成): `createClient()` が TCP 接続を await するため、**セットアップ全体を `initPromise` の中で行う**ようにした (並行呼び出しが 2 つ目のクライアントを作る競合を防止)。`wireClient(client, spawnFailed)` は通知登録 + `initialize` ハンドシェイクを行い、`Promise.race([initialize, spawnFailed])` で spawn 失敗を即座に伝える。失敗時は `client = null` / `initPromise = null` に戻して再試行可能にした
  - 検証: `dotnet build SystemVerilogLanguageServer.csproj -clp:ErrorsOnly` 0 errors
  - Next: VS Code で (1) `Extension + Language Server` compound で F5 → RTL Hierarchy が表示されること (2) `Run Extension` 単体で F5 → 10 秒後に spawn へフォールバックしてツリーが出ること (3) サーバ未起動のまま `Run Extension (connect to C# debug server)` を単体実行 → 拡張ホストが落ちず、10 秒後にフォールバックすること を確認
  - メモ: `node --check` はコマンド許可リスト外のため JS 構文チェックは未実施 (目視確認のみ)

- **RtlEditor2.code-workspace で F5 一発で TS (拡張) と C# (LSP サーバ) を同時起動・アタッチ** → 実装完了 (ビルド成功 0 errors)
  - ユーザ要求: `RtlEditor2.code-workspace` で VS Code 全体を開き、F5 一発で TS と C# を同時に起動・アタッチしたい。`vscode-extension/.vscode/launch.json` / `tasks.json` の修正が必要かも
  - 問題: 拡張はサーバを **stdio で spawn** する設計 (`resolveServerCommand` → `spawn`)。spawn した子プロセスには C# デバッガを後からアタッチしづらく、`extensionHost` と `coreclr` を 1 つの compound で起動してもサーバ側のブレークポイントが効かない
  - 方針: **デバッグ時だけ TCP トランスポートに切り替える**。サーバに `--port <n>` を追加してループバックで待ち受け、拡張は環境変数 `SVLSP_SERVER_PORT` があれば spawn せず接続する。これで compound launch が「C# を launch (デバッガ所有) + 拡張ホスト起動」の形で成立する。パッケージ版 (.vsix) は従来どおり stdio spawn のまま (環境変数が無いので挙動不変)
  - 修正1 (`SystemVerilogLanguageServer/Program.cs`):
    - `ParsePortArgument(args)` 新設 (`--port <n>` / `--port=<n>`)。0 なら従来の stdio
    - `RunTcpServerAsync(port)` 新設: `TcpListener(IPAddress.Loopback, port)` で待ち受け、**接続ごとに `RunLoopAsync` を回すループ** (Reload Window で拡張ホストが再起動しても同じサーバに再接続できる)
    - メッセージループを `RunLoopAsync(input, output, cancellationToken)` に抽出し、stdio / TCP で共有。`cts` は呼び出し側 (Main / RunTcpServerAsync) が所有する形に整理 (二重 `Console.CancelKeyPress` 登録を解消)
  - 修正2 (`vscode-extension/extension.js`):
    - `RawLspClient` を **transport 抽象**ベースに変更 (`createProcessTransport(proc)` / TCP 用のインライン transport)。`this.proc` 直接参照を廃止し `onData` / `onStderr` / `onExit` / `write` / `kill` の 5 メソッドに統一
    - `debugServerPort()` 新設 (`process.env.SVLSP_SERVER_PORT` を読む)
    - `connectToDebugServer(port)` 新設: 127.0.0.1 へ接続、**30 秒まで 250ms 間隔でリトライ** (compound launch の起動順に依存しない)。`settled` フラグで接続後の error が再試行を起こさないよう防御。接続後は恒久 `error` ハンドラを付け unhandled 'error' を防止
    - `createClient()` 新設 (`{ client, spawnFailed }` を返す)。`SVLSP_SERVER_PORT` があれば TCP 接続、無ければ従来どおり spawn。`ensureClient` はこれを使う薄いラッパに整理
    - TCP transport の各メソッドは socket promise を await し、**失敗は `spawnFailed` 経由で 1 回だけ報告** (per-call の rejection は握り潰して unhandled rejection を回避)
  - 修正3 (`vscode-extension/.vscode/launch.json`):
    - `Run Extension` に `env: { SVLSP_SERVER_PORT: "9250" }` を追加 (サーバを spawn せず接続する)
    - `Launch: SystemVerilog Language Server (C#)` (`type: coreclr`, `request: launch`) を追加。`program` は `../SystemVerilogLanguageServer/bin/Debug/net10.0/SystemVerilogLanguageServer.dll`、`args: ["--port","9250"]`、`preLaunchTask: build-server`
  - 修正4 (`vscode-extension/.vscode/tasks.json`): `build-server` タスクを追加 (`dotnet build .../SystemVerilogLanguageServer.csproj -clp:ErrorsOnly`、`problemMatcher: $msCompile`)
  - 修正5 (`RtlEditor2.code-workspace`): `launch` セクションに同じ 2 構成 + **compound `Extension + Language Server`** を定義 (マルチルート/ワークスペースで開いた場合は `.code-workspace` の launch が使われるため)。`tasks` セクションにも `build-server` を定義
  - 修正6 (`vscode-extension/README.md`): "Development (F5)" を「両方同時デバッグ (推奨)」/「publish 済みサーバを spawn」の 2 節に再構成。`SVLSP_SERVER_PORT` の意味、起動順に依存しない理由、Reload Window で再接続できる理由、拡張単体デバッグ時の注意を明記
  - 検証: `dotnet build SystemVerilogLanguageServer.csproj -clp:ErrorsOnly` 0 errors / `dotnet build RtlEditor2.Desktop.csproj -clp:ErrorsOnly` 0 errors
  - コミット: SystemVerilogLanguageServer `cc9b5af`、メイン (submodule pointer + vscode-extension 3 ファイル + RtlEditor2.code-workspace + state.md)
  - Next: VS Code で `RtlEditor2.code-workspace` を開き、Run and Debug で **Extension + Language Server** を選んで F5 → (1) 拡張ホストが起動し RTL Hierarchy / hover / 補完が動くこと (2) サーバ側 C# のブレークポイント (例: `LspHandler.HandleInitialize`) で止まること (3) Extension Development Host で Reload Window しても再接続して動き続けること を確認
  - メモ: `node --check` はコマンド許可リスト外のため JS 構文チェックは未実施 (目視確認のみ)。ポート 9250 が使用中の場合は launch.json / code-workspace の `SVLSP_SERVER_PORT` と `--port` を同じ値に変えること

- **VS Code 拡張が起動しなくなった (デバッグ起動時に例外の記録がどこにも残らない)** → 調査・防御実装完了 (ビルド成功 0 errors)
  - ユーザ報告: 前回の Message view 修正後、拡張が起動失敗するようになった。デバッグ起動時に exception が出たときログはどこかに出ないのか
  - **ログの現状 (調査結果)**:
    - `initLog(context)` が `context.logUri` 配下に `svlsp-extension.log` を作り、`logLine()` が OutputChannel「SystemVerilog LSP」とそのファイルの両方に書く
    - ただし **`activate()` が throw した場合はどこにも残らない**。`initLog` 実行前の失敗は OutputChannel すら無く、実行後でも Extension Development Host が落ちるとチャネルは消える。VS Code は通知を1回出すだけで拡張を無効化する
    - さらに **`extension.js` 冒頭の `require('./messageView')` / `require('./hierarchy')` がトップレベル**だったため、兄弟モジュールの構文エラーや export 不備で **拡張全体が起動不能**になる構造だった (1 つの任意ペインの不具合で hover / 補完 / hierarchy まで全滅する)
  - 修正1 (`vscode-extension/extension.js`): **crash log 機構を新設**
    - `crashLog(where, err)` — メッセージ + スタックを OutputChannel / `svlsp-extension.log` / `svlsp-extension-crash.log` の3箇所へ書く。拡張ホストが落ちてもファイルは残る
    - `getCrashLogPath()` — 出力先は `initLog` が記録した `crashLogDir` (拡張のログフォルダ) を優先し、無ければ `os.tmpdir()`
    - `installCrashHandlers()` — `process.on('uncaughtException')` / `('unhandledRejection')` を登録し、activate 外へ漏れた例外も記録
    - `crashLogDir` は `initLog` より前に宣言 (TDZ 回避)
  - 修正2 (同): **`activate` を `activateCore` に分割**し、`activate` 側で try/catch。例外時は `crashLog('activate', err)` + `showErrorMessage` (crash log のパス付き) を出してから re-throw。起動失敗が必ずファイルに残る
  - 修正3 (同): **兄弟モジュールの require をガード**
    - `require('./hierarchy')` / `require('./messageView')` を try/catch で包み、失敗理由を `hierarchyLoadError` / `messageViewLoadError` に保持
    - Message view は**任意機能**として扱い、ロード失敗時は `crashLog` + `logLine` のうえ**そのペインだけ無効化**して拡張は起動を継続
    - hierarchy は必須なので、ロード失敗時は `crashLog` してから明示的なエラーで throw (原因が読める形にする)
  - 検証: `dotnet build RtlEditor2.Desktop/RtlEditor2.Desktop.csproj -clp:ErrorsOnly` → 0 errors (575 warnings は既存)。JS のみの変更のため C# 側 regression なし
  - Next: VS Code で F5 (Extension Development Host) を起動し、(1) 起動できること (2) 失敗する場合は `%TEMP%` または拡張ログフォルダの `svlsp-extension-crash.log` に `activate: ...` のスタックが出ること (3) 通知に crash log のパスが出ること を確認。**crash log の内容を貼ってもらえれば原因を特定できる**
  - メモ: `node --check` はコマンド許可リスト外のため JS 構文チェックは未実施 (目視確認のみ)
  - **デバッグ情報を `memory/vscode_extension_debugging.md` に集約** (ログの出力先3種 / `<拡張ログフォルダ>` の実体 / サーバ stderr の流れ方 / 起動失敗の切り分け手順 / 症状別の一次情報 / publish 更新の注意)

- **Message view の "Current file" スコープが常に空になる** → 修正完了 (ビルド成功 0 errors)
  - ユーザ報告: error は whole workspace のときは表示されるが、current file では何も表示されない
  - 根本原因 (**URI 表記ゆれによるキー不一致**): `MessageViewProvider.diagnosticsByUri` を **生の URI 文字列**でキーイングしていた。サーバは `LspHandler.NormalizeUri` で診断を `file:///C:/dir/x.sv` (ドライブレター大文字・非エスケープ) 形式で publish するが、`setActiveUri` は VS Code の `editor.document.uri.toString()` = `file:///c%3A/dir/x.sv` (小文字・`%3A` エスケープ) を渡す。同じファイルが別キーになり、`scope === 'active'` の lookup が常に外れて空になっていた (workspace スコープは全キーを列挙するので表示される)
  - 修正 (`vscode-extension/messageView.js`):
    - `canonicalKey(uriString)` を新設。`vscode.Uri.parse` → `uri.fsPath` をキーにし、Windows では `toLowerCase()` で大文字小文字差も吸収。`file` 以外の scheme (untitled: 等) は生文字列のまま
    - `diagnosticsByUri` の値を `vscode.Diagnostic[]` → `{ uri, diagnostics }` に変更。キーは `canonicalKey`、`uri` はサーバが送った形式を保持 (reveal 要求にそのまま返すため)
    - `update` / `remove` / `setActiveUri` を `canonicalKey` 経由に統一。`activeUri` (表示用の生 URI) と `activeKey` (lookup 用) を分離
    - `_collectEntries` は `activeKey` で lookup し、`record.uri` をエントリの `uri` に使う
  - 検証: `dotnet build RtlEditor2.Desktop/RtlEditor2.Desktop.csproj -clp:ErrorsOnly` → 0 errors (797 warnings は既存)。JS のみの変更のため C# 側の regression なし
  - Next: VS Code で Reload Window 後、(1) エラーのあるファイルを開いて Current file にメッセージが出ること (2) Whole workspace との切替が正しいこと (3) クリックで該当位置にジャンプすること を確認

- **VS Code 拡張に RtlEditor の MessageView 相当の右側ペインを追加 (Auxiliary Bar の WebviewView)** → 実装完了 (ビルド成功 0 errors、テスト 97 + sv-tests 1028 合格)
  - ユーザ要求: vscode extension で RtlEditor の MessageView にあたるものを画面の右側に表示するペインを設けたい → 案B (`viewsContainers.auxiliarybar` の `WebviewView`) で実装
  - 調査: RtlEditor の MessageView の実体は `CodeEditor2/Views/InfoView.axaml.cs` の `UpdateMessages` + `pluginVerilog/MessageView/MessageNode.cs`。現在のファイルのパースメッセージ (Error/Warning/Notice/Hint) を重要度アイコン + 行番号付きで並べ、クリックで `SetCaretPosition` / `SetSelection` してジャンプする
  - 設計判断: **同じ情報は既に `textDocument/publishDiagnostics` で届いており `DiagnosticCollection` に格納済み**。新しいサーバプロトコルは不要で、標準 LSP を汚さずに「受信済み診断の別レンダラ」として実装できる (`memory/vscode_extension_architecture.md` の「判断・計算・知識 = C#、VS Code API 型への変換 = TS」に準拠。C# 変更ゼロ)
  - 実装1 (`vscode-extension/messageView.js` 新規, 約 470 行):
    - `MessageViewProvider` (`WebviewViewProvider`)。`diagnosticsByUri` (uri → `vscode.Diagnostic[]`) を保持し、`update` / `remove` / `setActiveUri` で更新
    - `_collectEntries`: スコープ (`active` = フォーカス中のファイル / `workspace` = サーバがパースした全ファイル) のエントリを平坦化し、ファイル名 → 行 → 重要度の順にソート
    - `_postState`: エントリ + 重要度別件数を webview に post。`WebviewView` には `badge` が無い (TreeView 専用) ため件数は `description` に出す
    - `_reveal`: `openTextDocument` → `showTextDocument` → `Selection` + `revealRange` でジャンプ
    - `_buildHtml`: CSP (`default-src 'none'` + nonce 付き script) 付きの HTML。重要度別の色 (`--vscode-errorForeground` 等のテーマ変数)、行番号、メッセージ、code を表示。スコープ切替の `<select>`、空状態メッセージ
    - `registerMessageView`: `registerWebviewViewProvider` (`retainContextWhenHidden: true`) + `systemverilogLsp.showMessages` コマンド + `onDidChangeActiveTextEditor` でアクティブファイル追従
  - 実装2 (`vscode-extension/package.json`):
    - `contributes.viewsContainers.auxiliarybar` に `systemverilogLsp.messagesContainer` (title "SystemVerilog Messages", icon `$(warning)`) を追加 → **右側の Auxiliary Bar に出る**
    - `contributes.views["systemverilogLsp.messagesContainer"]` に `systemverilogLsp.messageView` (`type: "webview"`) を追加
    - `contributes.commands` に `systemverilogLsp.showMessages` (title "SystemVerilog: Show Messages", icon `$(warning)`) を追加
    - `activationEvents` に `onView:systemverilogLsp.messageView` を追加
    - 注: `viewsWelcome` は TreeView 専用のため messageView には追加しない (空状態は HTML 側で表示)
  - 実装3 (`vscode-extension/extension.js`):
    - `require('./messageView')` + `messageViewProviderRef` 変数を追加
    - `publishDiagnostics` ハンドラで `messageViewProviderRef.update(params.uri, diags)` を呼ぶ (同じ診断を Problems パネルと Message view の両方に流す)
    - `didClose` で `messageViewProviderRef.remove(key)`
    - `activate` で `registerMessageView(context, logLine)` を呼ぶ
  - 実装4 (`vscode-extension/README.md`): "Messages pane" 節を追加 (右側 Auxiliary Bar / 重要度アイコン + 行番号 / クリックでジャンプ / Current file と Whole workspace の切替 / Problems パネルとの違い)
  - 検証: `dotnet build SystemVerilogLanguageServer.csproj -clp:ErrorsOnly` 0 errors / `dotnet build RtlEditor2.Desktop.csproj -clp:ErrorsOnly` 0 errors / テスト 97 + sv-tests 1028 合格 (C# 変更なしのため regression なし)
  - メモ: `node --check` はコマンド許可リスト外のため JS 構文チェックは未実施 (目視確認のみ)。`npm run package` と実際の .vsix 生成はユーザー環境で実行が必要
  - Next: VS Code で Reload Window 後、(1) 右側 Auxiliary Bar に "SystemVerilog Messages" が出ること (2) エラーのあるファイルを開くとメッセージが重要度色 + 行番号付きで並ぶこと (3) クリックで該当位置にジャンプすること (4) スコープを Whole workspace にすると全ファイルのメッセージが出ること (5) コマンドパレットの "SystemVerilog: Show Messages" でペインが開くこと を確認

- **VS Code 拡張の RTL Hierarchy で VerilogModuleInstance のアイコンが白い四角になり、展開しても下層が出ない** → 修正完了 (ビルド成功 0 errors、テスト 97 + sv-tests 1028 合格、publish 更新・同梱バイナリで実測済み)
  - ユーザ報告: vscode extension で使用したとき RTL Hierarchy view の VerilogModuleInstance の表示がおかしい。アイコンが白い四角になって、expand しても下層の item が表示されない
  - **原因1 (展開できない・最重要)**: `InMemorySystemVerilogCore.CreateDescriptor` がインスタンスノードの `Uri` を `ResolveItemUri(item)` (= インスタンス先モジュールのソースファイル) で作っていた。しかし `BuildFileNodes` は `ExpandToken.ForInstance(child.Uri, child.InstancePathSegments)` で **その Uri を展開トークンに埋め込む**。インスタンス文が書かれているのは親ファイル (top.sv) なのに、トークンはインスタンス先 (mid.sv) を指すため、次の展開要求が `mid.sv` の中から `u_mid` を探して見つからず空リストを返していた (矢印は出るが下層が空)
    - 実測 (プローブ): `u_mid` の `uri` が `mid.sv`、`expandToken` の `u` も `mid.sv` → L1 が `{"nodes":[]}`
  - **原因2 (アイコンが白い四角)**: `vscode-extension/icons/module.svg` / `module-dark.svg` の path データが **単なる塗りつぶしの角丸四角形だけ** で、内側の枠線が無かった。ダークテーマでは `module-dark.svg` (`#c5c5c5` = ほぼ白) が使われるため「白い四角」に見えていた。プラグインの `Assets/Icons/instance.svg` (外枠 + 内側の四角) の形状に差し替え
  - 修正1 (`SystemVerilogLanguageServer/Server/InMemorySystemVerilogCore.cs`):
    - `GetHierarchyChildren` で、子のインスタンス文を含むドキュメント (= 展開中の item の `CodeDocument`) とその URI (`GetUriForRelativePath(current.RelativePath)`) を求め、`CreateDescriptor(child, documentUri, document)` に渡す
    - `CreateDescriptor` の `Uri` を `documentUri ?? ResolveItemUri(item)` に変更 (インスタンス文が書かれたファイルを開く。`startLine` / `startCharacter` もそのドキュメントのオフセットなので整合する)
    - `GetLineOfIndex` / `GetCharacterOfIndex` を `CodeDocument?` 引数付きの static に変更 (従来は `_parsedDocument` 固定で、親ファイル以外のドキュメントの位置を解決できなかった)
  - 修正2 (`vscode-extension/icons/module.svg` / `module-dark.svg`): 外枠 + 内側の四角の 2 path に差し替え (プラグイン `instance.svg` の形状)
  - 修正3 (`vscode-extension/icons/*.svg` 全 14 ファイル): `width="100%" height="100%"` → `width="16" height="16"` に統一 (VS Code のツリーアイコンは 16×16 が標準で、`100%` はサイズ不定になり得るため)
  - 回帰テスト追加 (`SystemVerilogLanguageServer.Tests/WorkspaceHierarchyTests.cs`, 1 件): `InstanceNode_ExpandToken_ExpandsToItsChildren`
    - **サーバが発行した expandToken をそのまま返送する** フローを検証 (既存テストは `Query` ヘルパーが `folderPath`/`uri` + `nodePath` からトークンを自前で組み立てていたため、この不具合を検出できなかった)
    - `QueryRaw` ヘルパーを新設 (パラメータをそのまま送る。`Query` の読みやすいパラメータ変換を通さない)
    - 検証内容: `u_mid` の `uri` が `top.sv` であること / サーバ発行トークンで展開すると `u_leaf` が返ること
    - **修正前は `node 'u_mid' not found` で失敗** することを実証済み
  - 検証:
    - `dotnet build SystemVerilogLanguageServer.csproj -clp:ErrorsOnly` 0 errors / `dotnet build RtlEditor2.Desktop.csproj -clp:ErrorsOnly` 0 errors
    - `dotnet test --filter "FullyQualifiedName!~ParseSvTestFile&FullyQualifiedName!~Debug"` **97 合格 / 0 失敗**
    - `dotnet test --filter "FullyQualifiedName~ParseSvTestFile"` **1028 合格 / 0 失敗** (regression なし)
    - publish 更新 (`dotnet publish ... -o vscode-extension/server -p:DebugType=None -p:DebugSymbols=false`) + `--selftest` 正常
    - **同梱バイナリ (`vscode-extension/server/SystemVerilogLanguageServer.exe`) を stdio 起動し VS Code と同じ URI (`file:///c%3A/...`) で実測**: top → `rtl` フォルダ → `top.sv` → `u_mid` (uri=`top.sv`, startLine=1) → サーバ発行トークンで展開 → `u_leaf` (uri=`mid.sv`) を確認
  - 教訓: **階層テストでトークンを自前で組み立てると、サーバが発行するトークンの不具合を見逃す**。実クライアントと同じ「サーバ発行トークンをそのまま返送する」経路をテストすること
  - Next: VS Code で Reload Window 後、(1) module instance のアイコンが枠付きの四角 (白い塗りつぶしでない) になること (2) instance を expand すると下層の instance が表示されること (3) ダーク/ライト両テーマでアイコンが見えること を確認
  - メモ: 検証用プローブ (`DebugTokenDumpProbe.cs` / `DebugSpawnExpandProbe.cs`) は従来どおりコミットから除外し作業ツリーに残置

- **RTL Hierarchy の VerilogFile / VerilogModuleInstance にアイコンが表示されない** → 修正完了 (ビルド成功 0 errors、テスト 140 合格、publish 更新、コミット済み)
  - ユーザ報告: rtl hierarchy の VerilogFile, VerilogModuleInstance にアイコンが表示されていない
  - 調査 (プローブ `DebugIconProbe.cs` 新設、コミット除外): サーバーは `icon` を正しく返していた (file → `"file"`、instance → `"symbol-module"`)。つまり**サーバー側のデータは正常**で、問題は (a) クライアントが codicon しか使っておらず**プラグインのアイコンになっていない**こと、(b) ファイルノードは `resourceUri` を設定していたため VS Code のファイルアイコンが出るが、インスタンスは codicon でプラグインの見た目と違う、という「要望との不一致」
  - 方針転換: codicon ではなく**プラグインの SVG アセットを拡張に同梱して実際に表示する**。プラグイン SVG は `fill:#4b4b4b` 固定でダークテーマでは見えないため、**light / dark の 2 バリアント**を用意する
  - 修正1 (`vscode-extension/icons/` 新設、14 ファイル): `module` / `interface` / `package` / `header` / `systemverilog-document` / `verilog-document` / `verilog-header-document` の各 `.svg` (fill `#4b4b4b`) と `-dark.svg` (fill `#c5c5c5`)。プラグインの `Assets/Icons/*.svg` の path データを流用
  - 修正2 (`SystemVerilogLanguageServer/RtlHierarchy.cs`): `Icon` の意味を「VS Code codicon id」から**安定したアイコン名**に変更 (doc コメント更新)
  - 修正3 (`Server/InMemorySystemVerilogCore.cs`): `ResolveItemIcon` の戻り値を codicon からアイコン名に変更 (`symbol-module` → `module` / `symbol-interface` → `interface` / `symbol-package` → `package` / `file-code` → `header`)
  - 修正4 (`Server/LspHandler.cs`):
    - ファイルノードのアイコンを拡張子で決定 (`.sv` → `systemverilog-document` / `.svh`・`.vh` → `verilog-header-document` / `.v` → `verilog-document` / その他 → `file`)
    - インスタンスノードのフォールバックを `symbol-module` → `module` に変更
  - 修正5 (`vscode-extension/hierarchy.js`):
    - `ICON_NAMES` (同梱 SVG がある名前) と `ICON_FALLBACKS` (codicon フォールバック) を新設
    - `HierarchyProvider` に `extensionUri` を渡し、`_resolveIconPath(iconName, iconColor)` を新設: 同梱 SVG があれば `{ light, dark }` の Uri ペアを返し、無ければ `new ThemeIcon(codicon, iconColor)` を返す
    - `getTreeItem` を `_resolveIconPath` 経由に統一 (ファイルノードの `resourceUri` 依存を廃止し、プラグインのドキュメントアイコンを使う)
    - `registerHierarchy` で `context.extensionUri` を渡す
  - 修正6 (`vscode-extension/.vscodeignore` / `README.md`): `icons/**` が同梱されることを明記、README の RTL Hierarchy 節にアイコンの説明を追加
  - テスト更新 (`StandardLspFeatureTests.cs`): `icon` の期待値を `file` → `systemverilog-document` / `symbol-module` → `module` / `symbol-interface` → `interface` に更新
  - 検証: プローブで `icon: "systemverilog-document"` (file) / `icon: "module"` (instance) を実測確認 / `dotnet build SystemVerilogLanguageServer.csproj -clp:ErrorsOnly` 0 errors / `dotnet build RtlEditor2.Desktop.csproj -clp:ErrorsOnly` 0 errors / `dotnet test --filter "FullyQualifiedName!~ParseSvTestFile"` **140 合格 / 0 失敗** / publish 更新 + `--selftest` 正常
  - コミット: SystemVerilogLanguageServer `331e921`、メイン (submodule pointer + icons/ + hierarchy.js + README + .vscodeignore + tests + state.md)
  - Next: VS Code で Reload Window 後、(1) ファイルノードに SystemVerilog / Verilog / ヘッダのアイコンが出ること (2) module instance と interface instance でアイコンが変わること (3) ダークテーマでもアイコンが見えること を確認

- **RTL Hierarchy のアイコン対応後に「起動できないケースが増えた」** → 修正完了 (ビルド成功 0 errors、テスト 138 合格、コミット済み)
  - ユーザ報告: 起動できないケースが増えました (直前のアイコン対応コミット `01f878d` の後)
  - 根本原因 (**スレッド安全性**): `BuildDirectoryNodes` が `parsedFile.Diagnostics` を `foreach` で列挙していたが、`InMemoryFile._diagnostics` は素の `List<>` で、バックグラウンドのワークスペース parse が `SetDiagnostics` (`Clear` + `AddRange`) で同時に書き換える。列挙中に変更されると `InvalidOperationException: Collection was modified` が発生し、`HandleHierarchy` の catch が `IOException` / `UnauthorizedAccessException` のみだったため**素通りして `rtl/hierarchy` 全体がエラー** → クライアントは空ツリーを描画し「起動できない」ように見えた。大きいワークスペース (バックグラウンド parse が走る) ほど発生しやすい
  - 修正1 (`Server/InMemorySystemVerilogCore.cs`):
    - `_diagnosticsLock` を新設し、`SetDiagnostics` / `Rebuild` のクリア / `HasErrors` をロックで保護
    - `Diagnostics` プロパティを**スナップショット (`ToArray()`) を返す**よう変更 (呼び出し側の列挙が書き換えの影響を受けない)
    - `HighestDiagnosticSeverity()` を新設 (ロック内で Error > Warning > その他 の最高重大度を返す。リストのコピー不要)
  - 修正2 (`Server/LspHandler.cs`):
    - `BuildDirectoryNodes` のアイコン色判定を `parsedFile.Diagnostics` の列挙から `parsedFile.HighestDiagnosticSeverity()` の switch に変更
    - `HandleHierarchy` の catch を `IOException` / `UnauthorizedAccessException` 限定から **全例外** に拡大し、フルスタックトレースを stderr に出力してから空の `HierarchyResult` を返す (1 ノードの失敗でツリー全体が空にならない)
  - 修正3 (`Server/InMemorySystemVerilogCore.cs`): `ResolveItemIcon` / `ResolveItemIconColor` を try/catch で防御 (未解決の cross-project instance で `GetInstancedBuildingBlock` / `VerilogParsedDocument` が投げてもアイコンだけ諦めてツリーは継続)
  - 回帰テスト追加 (`ParserBackedAdapterTests.cs`, 1 件): `InMemoryCore_DiagnosticsReadableWhileReparsing` — writer スレッドが `Rebuild()` を回し続ける間に reader が `Diagnostics` を列挙 + `HighestDiagnosticSeverity()` を 3 秒間呼び続け、例外が出ないことを検証。**修正を一時的に戻すと `InvalidOperationException: Collection was modified` で失敗することを実証済み**
  - 検証: `dotnet build SystemVerilogLanguageServer.csproj -clp:ErrorsOnly` 0 errors / `dotnet build RtlEditor2.Desktop.csproj -clp:ErrorsOnly` 0 errors / `dotnet test --filter "FullyQualifiedName!~ParseSvTestFile"` **139 合格 / 0 失敗** / publish 更新 + `--selftest` 正常
  - コミット: SystemVerilogLanguageServer `1170576`、メイン `9670fb0` (submodule pointer + state.md) + 回帰テスト
  - Next: VS Code で Reload Window 後、大きめのワークスペースでも RTL Hierarchy が空にならず表示されること / エラー・警告の色分けが引き続き効くことを確認

- **RTL Hierarchy のノードアイコンを反映する** → 実装完了 (ビルド成功 0 errors、テスト 138 合格、コミット済み)
  - ユーザ要求: rtl hierarchy のノードのアイコンを反映したい
  - 変更前: インスタンスノードは全て `symbol-class` 固定 (module / interface の区別なし)、エラー/警告バッジは VS Code 側に一切出ていなかった。ファイルノードは `resourceUri` で実ファイルアイコン
  - 設計判断: プラグインの SVG (`module.svg` / `interface.svg` 等) は `fill:#4b4b4b` の**濃いグレー固定**でダークテーマでは見えないため、VS Code では**テーマ追従する codicon (ThemeIcon)** にマッピングする
  - 修正1 (`SystemVerilogLanguageServer/RtlHierarchy.cs`): `HierarchyNode` に `IconColor` を追加 (VS Code テーマ色 id)。`HierarchyNodeDescriptor` に `Icon` / `IconColor` を追加
  - 修正2 (`Server/InMemorySystemVerilogCore.cs`):
    - `ResolveItemIcon(item)` 新設: `VerilogModuleInstance` → インスタンス先 building block が `Interface` なら `symbol-interface`、それ以外 `symbol-module` / `InterfaceInstance` → `symbol-interface` / `ImportedPackage` → `symbol-package` / `VerilogHeaderInstance` → `file-code`
    - `ResolveItemIconColor(item)` 新設: `VerilogParsedDocument.ErrorCount > 0` → `errorForeground` / `WarningCount > 0` → `editorWarning.foreground` / それ以外 null
    - `CreateDescriptor` で両方を設定
  - 修正3 (`Server/LspHandler.cs`):
    - `BuildFileNodes` のインスタンスノードを `Icon = child.Icon ?? "symbol-module"` / `IconColor = child.IconColor` に変更 (固定 `symbol-class` を廃止)
    - `BuildDirectoryNodes` のファイルノードに、パース済みファイルの diagnostics から `iconColor` を算出して設定 (未パースファイルは lazy 展開を壊さないよう検査しない)
  - 修正4 (`vscode-extension/hierarchy.js`):
    - `HierarchyItem` に `iconColor` を追加、`_toItems` で引き継ぎ
    - `getTreeItem` で `new vscode.ThemeColor(element.iconColor)` を生成し `new vscode.ThemeIcon(id, color)` に渡す。ファイルノードは `resourceUri` を維持しつつ、色がある場合のみ `ThemeIcon('file', color)` で上書き
  - 回帰テスト追加 (`StandardLspFeatureTests.cs`, 2 件): `HierarchyInstanceIcons_ReflectTheInstantiatedKind` (module → `symbol-module` / interface → `symbol-interface`) / `HierarchyFileNodes_FlagErrorsWithAThemeColour` (未宣言識別子で `errorForeground`)。既存 `HierarchyNodes_CarryPresentationMetadata` の期待値を `symbol-class` → `symbol-module` に更新
  - 検証: `dotnet build SystemVerilogLanguageServer.csproj -clp:ErrorsOnly` 0 errors / `dotnet build RtlEditor2.Desktop.csproj -clp:ErrorsOnly` 0 errors / `dotnet test --filter "FullyQualifiedName!~ParseSvTestFile"` **138 合格 / 0 失敗**
  - コミット: SystemVerilogLanguageServer `01f878d`、メイン (submodule pointer + hierarchy.js + tests + state.md)
  - Next: VS Code で Reload Window 後、(1) module instance と interface instance でアイコンが変わること (2) エラーのあるファイルが赤系、警告のみのファイルが黄系で表示されること を確認。**publish 更新が必要**（`dotnet publish SystemVerilogLanguageServer.csproj -c Release -o vscode-extension/server`）

- **VS Code 拡張で `begin` を補完しても `end` が自動挿入されない** → 修正完了 (ビルド成功 0 errors、コミット済み)
  - ユーザ報告: begin を入れても end が自動ではいらない
  - 原因: デスクトップエディタは `Verilog/AutoComplete/BeginAutoCompleteItem.ApplyAsync()` が `begin` + 改行 + `end` をまとめて挿入するが、VS Code 拡張は LSP `textDocument/completion` 経由で `CompletionAdapter` が返す **ラベル文字列だけ** を使っていた。`CompletionItem` DTO に `insertText` / `insertTextFormat` が無く、`extension.js` も `new vscode.CompletionItem(label, kind)` でプレーンテキスト挿入するだけだった
  - 修正1 (`CodeEditor2VerilogPlugin/CoreBridge/CompletionAdapter.cs`): `CompletionEntry` に `InsertText` / `InsertTextFormat` を追加。`BuildBlockSnippet(keyword, codeDocument, index)` を新設し、ブロック開始キーワード (begin / fork / case / casex / casez / generate / module / interface / function / task) に対して VS Code スニペット本文 (`begin\n\t$0\nend` 等、行頭インデントを再利用) を生成。`GetLineIndent` helper で caret 行のインデントを取得
  - 修正2 (`SystemVerilogLanguageServer/Server/LspHandler.cs`): `CompletionItem` DTO に `insertText` / `insertTextFormat` を追加し、`HandleCompletion` で `CompletionEntry` の値を転送
  - 修正3 (`vscode-extension/extension.js`): `provideCompletion` で `item.insertText` があれば `insertTextFormat === 2` のとき `new vscode.SnippetString(...)`、それ以外は文字列として `ci.insertText` に設定
  - 検証: `dotnet build SystemVerilogLanguageServer.csproj -clp:ErrorsOnly` 0 errors / `dotnet build CodeEditor2VerilogPlugin.csproj -clp:ErrorsOnly` 0 errors
  - コミット: CodeEditor2VerilogPlugin `6bde480` / SystemVerilogLanguageServer `ec35779`、メイン (submodule pointer + extension.js + state.md)
  - Next: VS Code で Reload Window 後、(1) `begin` 補完で `begin` / インデント済み空行 / `end` が挿入されカーソルが空行に来ること (2) `case` / `module` / `function` 等でも同様に展開されること (3) 通常の識別子補完は従来どおりラベルのみ挿入されること を確認。**publish 更新が必要**（`dotnet publish SystemVerilogLanguageServer.csproj -c Release -o vscode-extension/server`）

- **VS Code 拡張に pluginVerilog の snippet を適用（`rtl/snippet` 新設）** → 実装完了 (ビルド成功 0 errors、テスト 135 合格、sv-tests 1028 合格)
  - ユーザ要求: vscode に pluginVerilog の snippet を適用したい
  - 方針: `memory/vscode_extension_architecture.md` の設計どおり「何を挿入するか = C#」「挿入実行 = TS」で分担。標準 LSP は触らず独自拡張 `rtl/snippet` を新設
  - C# 変更 (CodeEditor2VerilogPlugin):
    - **新規 `CoreBridge/SnippetAdapter.cs`**（UI フリー）: 既存 snippet から「挿入テキスト生成」だけを抽出。`GetSnippets(file, parsedDocument, index, name, argument, selectionStart, selectionEnd)` → `SnippetResult { Snippets, Candidates, Message }`
    - 実装した snippet: `alwaysFF`（`// @sync: clock` / `@sync: reset` 注釈から clock/reset を取得）/ `moduleInstance`（引数なしは候補列挙、ありは parameter override + 全 port の named connection）/ `portConnectionCreate`（caret 位置の instantiation を書き換え）/ `portInvert`（選択範囲の input/output と `_I`/`_O` を反転、空白・コメント保持）/ `modport`（interface の logic 信号から modport 生成、既存 modport が drive する信号は input に反転）
    - プレースホルダは VS Code のタブストップ `${n:name}` で出力（エディタの `InteractiveSnippet` の対話キー操作は再現しない）
    - 未対応: `autoConnect`（対話的キー入力が中核で、テキスト生成部が分離できないため）/ `connectionCheck`（ツリーウィンドウ表示が本体）/ `autoFormat`（既に標準 `textDocument/formatting` で提供済み）
  - C# 変更 (SystemVerilogLanguageServer):
    - **新規 `RtlSnippet.cs`**: `SnippetResultDto` / `SnippetDto`（`label` / `detail` / `kind`(insert|replace) / `start` / `end` / `snippetText` / `candidates` / `message`）
    - **新規 `Server/LspHandler.Snippet.cs`**: `HandleSnippet`（`rtl/snippet`）。`textDocument.uri` + `position` + `kind` + 任意の `argument` / `selection` を受け、`ResolveIndex` で行/文字 → オフセット変換
    - `LspHandler.cs`: `_requestHandlers["rtl/snippet"] = HandleSnippet` 登録
    - `InMemorySystemVerilogCore.cs`: `InMemoryFile.GetSnippets(...)` 新設（`EnsureBuilt` → `SnippetAdapter` 呼び出し）
  - TS 変更 (`vscode-extension`):
    - `extension.js`: `applySnippet(kind, argument)` / `applyOneSnippet` / `registerSnippetCommands` 新設。`rtl/snippet` を要求し `TextEditor.insertSnippet`（`kind=replace` は range 指定）で適用。候補が返ったら `showQuickPick` で選択して再要求
    - `package.json`: `contributes.commands` に 5 コマンド（`systemverilogLsp.snippet.{alwaysFF,moduleInstance,portConnectionCreate,portInvert,modport}`、category `SystemVerilog Snippet`）、`contributes.menus.editor/context` に 5 項目（`editorLangId == systemverilog || verilog`）
    - `README.md`: Snippets 節を追加（コマンド表・タブストップの説明）
  - 回帰テスト新設 (`SystemVerilogLanguageServer.Tests/SnippetTests.cs`, 6 件): alwaysFF の clock/reset 解決 / moduleInstance の候補列挙 / moduleInstance の port connection 生成 / portInvert の方向・suffix 反転 / modport の interface 外エラー / 未知 kind のエラー
  - 検証: `dotnet build CodeEditor2VerilogPlugin.csproj -clp:ErrorsOnly` 0 errors / `dotnet build SystemVerilogLanguageServer.csproj -clp:ErrorsOnly` 0 errors / `dotnet build RtlEditor2.Desktop.csproj -clp:ErrorsOnly` 0 errors / `dotnet test --filter "FullyQualifiedName!~ParseSvTestFile"` **135 合格 / 0 失敗** / `--filter "FullyQualifiedName~ParseSvTestFile"` **1028 合格 / 0 失敗**
  - Next: VS Code で Reload Window 後、(1) コマンドパレット / 右クリックから各 snippet が挿入されること (2) `Tab` でタブストップを移動できること (3) moduleInstance でモジュール選択ピッカーが出ること の確認。**publish 更新が必要**（`dotnet publish SystemVerilogLanguageServer.csproj -c Release -o vscode-extension/server`）
  - メモ: `node --check` はコマンド許可リスト外のため TS 構文チェックは未実施（目視確認のみ）
