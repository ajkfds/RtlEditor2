# 作業履歴 archive-05

`memory/state.md` から移した完了済みタスクの記録です。
索引は `memory/history/README.md`。

---

- **未実装の標準 LSP 機能を「配線」まで通す（C# 内部は空実装）** → 実装完了 (ビルド成功 0 errors、テスト 112 合格)
  - ユーザ要求: まずは C# へのつなぎこみまでやって、C# の内部実装はいったん空実装で OK
  - 方針: LSP 標準メソッドを追加（標準を破らない）。C# は capability を advertise + ハンドラ登録 + 空結果を返す。TS は provider 登録 + LSP↔vscode の純粋マッピングのみ（ロジックなし）
  - C# 変更:
    - `Server/LspHandler.cs` を `public sealed partial class` 化
    - `RegisterDefaultHandlers` に request 18 件追加: `textDocument/formatting` / `rangeFormatting` / `onTypeFormatting` / `rename` / `prepareRename` / `codeAction` / `codeLens` / `signatureHelp` / `completionItem/resolve` / `inlayHint` / `declaration` / `typeDefinition` / `implementation` / `documentHighlight` / `foldingRange` / `selectionRange` / `documentLink` / `semanticTokens/range` / `workspace/symbol` / `workspace/executeCommand`
    - notification 3 件追加: `workspace/didChangeWatchedFiles` / `workspace/didChangeConfiguration` / `textDocument/willSave`
    - `ServerCapabilities` に上記 capability を追加（`CodeLensCapability` / `SignatureHelpCapability` / `DocumentLinkCapability` / `ExecuteCommandCapability` 新設、`SemanticTokensCapability.Range` 追加）
    - **新規 `Server/LspHandler.Unimplemented.cs`**（partial）: 空実装ハンドラを集約（`LspHandler.cs` の見通し維持）。各ハンドラは空配列 / null を返す
    - DTO 追加: `TextEdit` / `CodeAction` / `WorkspaceEdit` / `CodeLens` / `Command` / `SignatureHelp` / `SignatureInformation` / `ParameterInformation` / `InlayHint` / `DocumentHighlight` / `FoldingRange` / `SelectionRange` / `DocumentLink` / `WorkspaceSymbol`
  - TS 変更 (`vscode-extension/extension.js`):
    - provider 関数 14 件追加（`provideFormatting` / `provideRangeFormatting` / `provideRename` / `providePrepareRename` / `provideCodeActions` / `provideCodeLenses` / `provideSignatureHelp` / `provideInlayHints` / `provideDeclaration` / `provideTypeDefinition` / `provideImplementation` / `provideDocumentHighlights` / `provideFoldingRanges` / `provideSelectionRanges` / `provideDocumentLinks` / `provideWorkspaceSymbols`）
    - 変換ヘルパー追加（`toRange` / `toLspRange` / `toTextEdits` / `toWorkspaceEdit` / `toCodeAction` / `toCodeLens` / `toSignatureHelp` / `toInlayHint` / `toSelectionRange`）— 純粋マッピングのみ
    - `activate` で provider 登録 14 件（formatting / rangeFormatting / rename / codeAction / codeLens / signatureHelp / inlayHint / declaration / typeDefinition / implementation / documentHighlight / foldingRange / selectionRange / documentLink / workspaceSymbol）
    - `FileSystemWatcher` の create/change/delete/rename で `workspace/didChangeWatchedFiles` を送信（サーバ側は no-op）
  - 検証: `dotnet build SystemVerilogLanguageServer.csproj -clp:ErrorsOnly` 0 errors / `dotnet build RtlEditor2.Desktop.csproj -clp:ErrorsOnly` 0 errors / `dotnet test --filter "FullyQualifiedName!~ParseSvTestFile"` **112 合格 / 0 失敗**
  - メモ: `node --check` はコマンド許可リスト外のため TS 構文チェックは未実施（目視確認のみ）。VS Code で Reload Window 後に provider 登録ログを確認すること
  - **第2弾: C# 内部実装（実データを返す機能）** → 実装完了 (ビルド成功 0 errors、テスト 121 合格、sv-tests 1028 合格)
    - 実装済み（実データ）:
      - `foldingRange`: `InMemoryFile.GetFoldingRanges()` 新設。`_parsedDocument.CodeDocument.Foldings.Foldings`（`NewFolding`）を (startLine, endLine, name) に変換。単一行領域は除外
      - `signatureHelp`: `CoreBridge/SignatureHelpAdapter.cs` 新設（UI フリー）。`CompletionContext.CarletPopupItems`（引数 hint）を `PopupItem.CreateString()` で文字列化。`InMemoryFile.GetSignatures(index)` 経由
      - `formatting` / `rangeFormatting`: `CoreBridge/FormattingAdapter.cs` 新設（UI フリー）。`ModuleInstantiation.CreateString(indent)` で module instance を整形（エディタの autoFormat と同一スコープ）。`InMemoryFile.GetFormattingEdits()` 経由。rangeFormatting は範囲内の編集のみ抽出
      - `rename` / `prepareRename`: `project.FindReferences` の結果を `WorkspaceEdit`（全出現箇所）に変換。prepareRename は `FindDefinition` から range + placeholder を返す
      - `documentHighlight`: `FindReferences` を同一ファイルに絞り、宣言=Write(3) / 参照=Text(1) で返す
      - `declaration` / `typeDefinition` / `implementation`: `HandleDefinition` に委譲（SystemVerilog に declaration/definition の区別がないため）
      - `workspace/symbol`: `InMemoryFile.GetDeclarationElements()` 新設（`_byName` から参照を除外）。query 部分一致（大文字小文字無視）
      - `documentLink`: `` `include "..." `` 行をスキャンし、include 先を解決（同一ディレクトリ → workspace root 順）してリンク化
      - `selectionRange`: word → line → document の3段チェーン（`doc.TryGetWord` 使用）
      - `semanticTokens/range`: full と同じトークンを指定行範囲でフィルタし、相対エンコードを再構築
      - `didChangeWatchedFiles`: `RescanWorkspaceFiles(project)` を呼ぶ（ファイル増減をサーバへ反映）
    - 未実装のまま（空実装を維持）: `codeAction`（診断に機械可読な修正候補がない）/ `codeLens` / `inlayHint` / `onTypeFormatting` / `completionItem/resolve` / `workspace/executeCommand` / `didChangeConfiguration` / `willSave`
    - 回帰テスト新設 (`SystemVerilogLanguageServer.Tests/StandardLspFeatureTests.cs`, 9 件): foldingRange / documentHighlight / rename / prepareRename / workspaceSymbol / documentLink / selectionRange / semanticTokensRange / 未実装機能の空配列応答
    - 検証: `dotnet build SystemVerilogLanguageServer.csproj -clp:ErrorsOnly` 0 errors / `dotnet build RtlEditor2.Desktop.csproj -clp:ErrorsOnly` 0 errors / `dotnet test --filter "FullyQualifiedName!~ParseSvTestFile"` **121 合格 / 0 失敗** / `--filter "FullyQualifiedName~ParseSvTestFile"` **1028 合格 / 0 失敗**
    - Next: 残りの空実装（codeAction / codeLens / inlayHint / onTypeFormatting / completionItem/resolve / executeCommand）の実装判断。VS Code で Reload Window 後の動作確認（折りたたみ・リネーム・ワークスペースシンボル・include リンク・引数ヒント・整形）
  - **第3弾: RTL Hierarchy のサーバ→クライアント push 更新** → 実装完了 (ビルド成功 0 errors、テスト 123 合格、sv-tests 1028 合格)
    - ユーザ質問: rtl hierarchy に対する C# 側からの push 更新は可能か → 可能（`NotificationSender` / `onNotification` / `refreshTree` が既存）
    - C# 変更:
      - `LspHandler.PushHierarchyInvalidated(string reason)` 新設。`NotificationSender` 経由で `rtl/hierarchyInvalidated` 通知を送る（`NotificationSender` が null なら no-op）
      - `HierarchyInvalidatedParams { reason }` DTO 新設
      - push 呼び出し 5 箇所: `HandleDidSave`（"didSave"）/ `HandleDidChangeWatchedFiles`（"didChangeWatchedFiles"）/ `HandleDidChangeWorkspaceFolders`（"didChangeWorkspaceFolders"）/ `EnsureWorkspaceRootFromFile`（"workspaceRootInferred"）/ `EnsureWorkspaceRootFromKnownFiles`（"workspaceRootInferred"）
      - **`didChange` では push しない**（タイプ中にツリーが再描画され続けるのを防ぐ）
      - スレッド安全性: すべてメッセージループ内（単一スレッド）からの push なので writer 競合なし
    - TS 変更 (`vscode-extension/extension.js`): `client.onNotification('rtl/hierarchyInvalidated', ...)` を追加し `hierarchyProviderRef.refreshTree()` を呼ぶ（ディスク再走査なしの再描画）。reason をログ出力
    - 回帰テスト追加 (`StandardLspFeatureTests.cs`, 2 件): `DidSave_PushesHierarchyInvalidated` / `DidChangeWatchedFiles_PushesHierarchyInvalidated`（`NotificationSender` を差し替えて通知を捕捉）
    - 検証: `dotnet build SystemVerilogLanguageServer.csproj -clp:ErrorsOnly` 0 errors / `dotnet build RtlEditor2.Desktop.csproj -clp:ErrorsOnly` 0 errors / `dotnet test --filter "FullyQualifiedName!~ParseSvTestFile"` **123 合格 / 0 失敗** / `--filter "FullyQualifiedName~ParseSvTestFile"` **1028 合格 / 0 失敗**
    - 効果: TS 側の `initialRescanDone` / `retryScheduled` / `refreshIfEmpty` のタイマー工作が不要になる（memory/vscode_extension_architecture.md の Phase 3 に相当）
    - Next: VS Code で Reload Window 後、(1) ファイル保存でツリーが自動更新されること (2) 外部でファイルを増減するとツリーが自動更新されること (3) フォルダ未オープンでファイルを開いたときツリーが自動で埋まること の確認
  - **第4弾: TS 側の再走査タイマー工作を push 通知ベースに整理（Phase 3 の仕上げ）** → 実装完了 (ビルド成功 0 errors、テスト 123 合格)
    - 背景: 第3弾でサーバが `rtl/hierarchyInvalidated` を push するようになったため、TS 側の「2秒後リトライ」「非空でラッチ」といったタイマー工作が不要になった
    - TS 変更 (`vscode-extension/hierarchy.js`):
      - `initialRescanDone` / `retryScheduled` フィールドを削除（コンストラクタのコメントを「サーバ push 駆動」に更新）
      - `refreshIfEmpty()` を `setTimeout(() => this.refresh(), 0)` のみに簡素化（「未 populated のときだけ」の判定を削除。サーバ push が来るので無駄な再取得は起きない）
      - `getChildren` トップレベル: `noFolderOpen && !initialRescanDone` → `noFolderOpen` に簡素化。空応答時の 2 秒後リトライ（`retryScheduled`）を削除
    - TS 変更 (`vscode-extension/extension.js`): `refreshIfEmpty` 呼び出し箇所のコメントを「サーバ push もある」旨に更新（挙動は不変）
    - 検証: `dotnet build RtlEditor2.Desktop.csproj -clp:ErrorsOnly` 0 errors / `dotnet test --filter "FullyQualifiedName!~ParseSvTestFile"` **123 合格 / 0 失敗**
    - 効果: TS 側の状態機械が `pendingRescan` 1 個だけになり、`hierarchy.js` の見通しが向上（memory/vscode_extension_architecture.md の Phase 3 完了）
    - Next: VS Code で Reload Window 後の動作確認（保存 / 外部ファイル増減 / フォルダ未オープンでの自動反映）
  - **第5弾: Phase 1 記述子拡張（提示メタをサーバが返す）** → 実装完了 (ビルド成功 0 errors、テスト 124 合格、sv-tests 1028 合格)
    - 背景: memory/vscode_extension_architecture.md の Phase 1。TS 側の `getTreeItem` 分岐・`_toItems` の計算・`resolveFsPath`/`resolveDirPath` のパス計算を C# へ移設
    - C# 変更:
      - `RtlHierarchy.cs` `HierarchyNode` に提示メタ 7 フィールド追加: `icon`（ThemeIcon id）/ `contextValue`（rtlFolder/rtlFile/rtlInstance）/ `collapsible`（none/collapsed）/ `tooltip` / `instancePath` / `fsPath` / `dirPath`
      - `HierarchyNodeDescriptor` に `InstancePath` / `FsPath` / `DirPath` 追加
      - `InMemorySystemVerilogCore.CreateDescriptor`: `ResolveItemAbsolutePath(item)` 新設（`RelativePath` を workspace root で解決）→ `FsPath` / `DirPath` 設定
      - `GetHierarchyChildren`: `nodePath` を辿りながら `parentInstancePath` を組み立て、各子に `InstancePath` を設定（`u_mid.u_leaf` 形式）
      - `LspHandler.BuildFileNodes`: instance ノードに `icon="symbol-class"` / `contextValue="rtlInstance"` / `collapsible` / `tooltip` / `instancePath` / `fsPath` / `dirPath` を設定
      - `BuildDirectoryNodes`: folder ノードに `icon="folder"` / `contextValue="rtlFolder"` / `fsPath` / `dirPath`、file ノードに `icon="file"` / `contextValue="rtlFile"` / `fsPath` / `dirPath` を設定
      - マルチルートのフォルダノードにも同様に設定
    - TS 変更 (`vscode-extension/hierarchy.js`):
      - `HierarchyItem` に `icon` / `contextValue` / `collapsible` / `tooltip` / `fsPath` / `dirPath` を追加
      - `getTreeItem` を全面書き換え: kind ごとの分岐を廃止し、記述子の値をそのままマップするだけに（file のみ `resourceUri` で実ファイルアイコンを使う特例を維持）
      - `_toItems` で記述子フィールドを引き継ぎ（`instancePath` はサーバ値を優先、旧サーバ向けフォールバックあり）
      - `resolveFsPath` / `resolveDirPath` を `node.fsPath` / `node.dirPath` 優先に簡素化（uri フォールバックは旧サーバ向け）
    - 回帰テスト追加 (`StandardLspFeatureTests.cs`, 1 件): `HierarchyNodes_CarryPresentationMetadata`（folder/file/instance の icon・contextValue・collapsible・fsPath・dirPath・instancePath・tooltip を検証）
    - 検証: `dotnet build SystemVerilogLanguageServer.csproj -clp:ErrorsOnly` 0 errors / `dotnet build RtlEditor2.Desktop.csproj -clp:ErrorsOnly` 0 errors / `dotnet test --filter "FullyQualifiedName!~ParseSvTestFile"` **124 合格 / 0 失敗** / `--filter "FullyQualifiedName~ParseSvTestFile"` **1028 合格 / 0 失敗**
    - 効果: TS 側の `getTreeItem` が「記述子 → vscode 型」の純粋マッピングになり、パス計算・アイコン選択・contextValue 導出がすべて C# に集約された
    - Next: Phase 2（`nodePath` → 不透明 `expandToken` 化）。プロトコル変更のため両側同時修正が必要
  - **第6弾: Phase 2 `nodePath` → 不透明 `expandToken` 化** → 実装完了 (ビルド成功 0 errors、テスト 126 合格、sv-tests 1028 合格)
    - 背景: 旧プロトコルは `nodePath`（子インデックス列）で、TS が `parentPath.concat([index])` で組み立てていた。ツリーが途中で変わるとインデックスが別ノードを指す脆弱性があった
    - C# 変更:
      - **新規 `ExpandToken.cs`**: 不透明トークンの encode/decode。payload は `{k: w|f|d|i, f: folderPath, u: uri, p: [instanceName...]}` を base64url 化。`ForWorkspace()` / `ForFolder()` / `ForFile()` / `ForInstance()` / `Decode()`。不正トークンは null（例外を投げない）
      - `RtlHierarchy.cs`: `HierarchyNode.ExpandToken` 追加、`HierarchyNodeDescriptor.InstancePathSegments` 追加
      - `InMemorySystemVerilogCore.GetHierarchyChildren`: 引数を `List<int> nodePath` → `IReadOnlyList<string> instancePath`（**子インデックス → 子の名前**）に変更。名前で子を探すため、兄弟の増減でトークンが壊れない。見つからなければ空リスト（stale トークン）
      - `LspHandler.HandleHierarchy`: `expandToken` を decode して `Workspace` / `Folder` / `File` / `Instance` に分岐。トークン無し = ワークスペースルート
      - `BuildFileNodes`: 引数を `IReadOnlyList<string>` に変更し、`HasChildren` のノードに `ExpandToken.ForInstance(uri, segments)` を設定
      - `BuildDirectoryNodes` / マルチルート: folder に `ForFolder`、file に `ForFile` を設定
    - TS 変更 (`vscode-extension/hierarchy.js`):
      - `HierarchyItem` の `nodePath` を削除し `expandToken` を追加
      - `getChildren`: kind ごとの分岐（folderPath / uri+nodePath）を廃止し、`{ expandToken: element.expandToken }` を送るだけに。トークン無し = トップレベル
      - `_toItems(result)` に簡素化（`parentPath` / `parentInstancePath` 引数を削除、`nodePath` の組み立ても削除）
      - info ノードも記述子ベース（icon/contextValue/collapsible/tooltip）に統一
      - ヘッダコメントを新プロトコルに更新
    - テスト更新:
      - `WorkspaceHierarchyTests.Query` に互換レイヤを追加: テストは従来どおり `folderPath` / `uri` + `nodePath` で書き、ヘルパーが `expandToken` に変換（`nodePath` は実際にツリーを辿って名前に解決）。既存 15 テストが無修正で通る
      - `StandardLspFeatureTests` の `HierarchyNodes_CarryPresentationMetadata` を `expandToken` ベースに更新
      - 新規 2 件: `ExpandToken_SurvivesSiblingChanges`（名前ベースなので兄弟増減に強い / 存在しない名前は空）/ `ExpandToken_MalformedToken_ReturnsEmptyInsteadOfThrowing`
    - 検証: `dotnet build SystemVerilogLanguageServer.csproj -clp:ErrorsOnly` 0 errors / `dotnet build RtlEditor2.Desktop.csproj -clp:ErrorsOnly` 0 errors / `dotnet test --filter "FullyQualifiedName!~ParseSvTestFile"` **126 合格 / 0 失敗** / `--filter "FullyQualifiedName~ParseSvTestFile"` **1028 合格 / 0 失敗**
    - 効果: TS 側から `nodePath` の組み立てが完全に消え、`getChildren` は「トークンを返送するだけ」になった。兄弟の増減でトークンが壊れない（堅牢性向上）
    - Next: VS Code で Reload Window 後の動作確認（ツリー展開・クリック・保存/外部変更での自動更新）。Phase 1〜3 完了、残りは Phase 4（legend/theme の単一情報源化）と Phase 5（C# 再編）
  - **RTL Hierarchy のフォルダが展開できない** → 修正完了 (publish 更新、テスト追加)
    - ユーザ報告: rtl hierarchy に folder が見えるが expand できない
    - 根本原因: **publish 済みサーババイナリが古かった**。`vscode-extension/server/SystemVerilogLanguageServer.dll` が Phase 1/2 変更前のビルドで、フォルダノードに `expandToken` を返していなかった。TS 側は `element.expandToken` が無いので `getChildren` が即 `[]` を返し展開できなかった（サーバ側ロジック自体は正常）
    - 対応: `vscode-extension/server/` と `SystemVerilogLanguageServer/publish/` の両方へ `dotnet publish -c Release -p:DebugType=None -p:DebugSymbols=false` で更新。`--selftest` で新 capability（`semanticTokensProvider.range: true` 等）を確認
    - 回帰テスト追加 (`StandardLspFeatureTests.cs`, 1 件): `FolderNode_ExpandToken_ExpandsToItsContents`（フォルダノードが `expandToken` を持ち、返送すると中身が返ることを検証）
    - 教訓: **プロトコル変更後は publish 更新を忘れない**。拡張は同梱サーバ（`vscode-extension/server/`）を優先使用するため、ビルド成功＝拡張が動くではない
    - ユーザ確認: 修正後フォルダ展開できることを確認済み
  - **第7弾: Phase 4 legend / theme の単一情報源化** → 実装完了 (ビルド成功 0 errors、テスト 129 合格、sv-tests 1028 合格、publish 更新)
    - 背景: TS 側に semantic token legend のハードコードと色テーブル（pluginVerilog CodeDrawStyle の写し）があり、エディタと二重管理でドリフト源になっていた
    - C# 変更:
      - **新規 `Server/LspHandler.Theme.cs`**: `rtl/theme` リクエスト実装。`TokenColorMap`（LSP token type → `CodeDrawStyle.ColorType`）と `SemanticTokenTypes`（legend 順）を定義。`pluginVerilog.CodeDrawStyle` から実際の色を取得し `#RRGGBB` に変換して返す
      - `LspHandler.cs`: `_requestHandlers["rtl/theme"] = HandleTheme` 登録。`initialize` の legend を `SemanticTokenTypes` 共有に変更（legend と色ルールがドリフトしない）
      - `ThemeResult` DTO 新設（`rules` / `tokenTypes`）
    - TS 変更 (`vscode-extension/extension.js`):
      - `tokenTypesByIndex` を `let` に変更し、`initialize` 結果の `semanticTokensProvider.legend.tokenTypes` から採用（ハードコードは initialize 前のフォールバックのみ）
      - semantic tokens provider 登録の legend も `tokenTypesByIndex.slice()` に
      - 色テーブルのハードコードを削除し、`rtl/theme` から取得した `rules` を `semanticTokenColorCustomizations` に書き込む方式に変更
    - 回帰テスト追加 (`StandardLspFeatureTests.cs`, 2 件): `Theme_ReturnsColourRulesForEveryLegendTokenType`（全 legend token type に色があり `#RRGGBB` 形式）/ `Theme_LegendMatchesInitializeCapability`（initialize の legend と rtl/theme の tokenTypes が一致）
    - 検証: `dotnet build SystemVerilogLanguageServer.csproj -clp:ErrorsOnly` 0 errors / `dotnet build RtlEditor2.Desktop.csproj -clp:ErrorsOnly` 0 errors / `dotnet test --filter "FullyQualifiedName!~ParseSvTestFile"` **129 合格 / 0 失敗** / `--filter "FullyQualifiedName~ParseSvTestFile"` **1028 合格 / 0 失敗** / publish 更新（`vscode-extension/server` + `SystemVerilogLanguageServer/publish`）
    - 効果: legend と色パレットの単一情報源が C# になり、TS 側の重複知識が消えた。token type 追加は `LspHandler.Theme.cs` の 1 箇所で完結
    - Next: Phase 5（C# を `Hierarchy/` サービスに再編 + テスト移設）。VS Code で Reload Window 後の色分け確認も必要

- **VS Code 拡張の実装を C# 側へ寄せる（TypeScript は配管に徹する）** → 方針検討完了・未実装
  - ユーザ要求: 実装の実態を可能な限り TypeScript 側に乗せず C# 側で実装したい。TypeScript は情報のパイプに徹し、C# 側のコードの見通しを良くしたい。まずアーキテクチャ検討のみ（修正はしない）
  - 方針ドキュメント: **`memory/vscode_extension_architecture.md`** に詳細を記載（境界の原則 / 現状の責務分析 / 移設項目 / C# 構造改善案 / 移行フェーズ / トレードオフ / 未決事項）
  - 要点:
    - **最上位の制約: LSP 標準を破らない**。標準メソッド（initialize / hover / definition / references / documentSymbol / completion / semanticTokens / publishDiagnostics 等）は LSP 仕様のまま維持し、params/result を独自拡張で歪めない。標準で足りない機能は `rtl/*` プレフィックスの独自 request / notification として追加し、非標準の判断・計算・知識は C# 側に実装する
    - 境界の原則: TS は「サーバ値を解釈しない・パス計算しない・再走査を判断しない・色/legend/kind の表を持たない・標準 LSP は仕様どおり中継する」。判断/計算/知識 = C#（非標準分は `rtl/*` 拡張）、VS Code API 型への変換 = TS、ファイル I/O 実行 = TS（`vscode.workspace.fs`、remote/仮想 FS のため）
    - 独自拡張一覧: `rtl/hierarchy`（既存・記述子を厚くする）/ `rtl/reparse`（既存）/ `rtl/theme`（新設・色パレット）/ `rtl/snippet`（新設・snippet 挿入テキスト生成）/ `rtl/hierarchyInvalidated`（新設・通知）
    - snippet の位置づけ: 実体は既に C#（`Verilog/Snippets/*`、`AutoCompleteHandler.GetToolItems` で登録）だが VS Code 拡張には未露出。方針 = 「何を挿入するか」は C#（`rtl/snippet` で `{label, snippetText, placeholders}` を返す）、「挿入実行（`insertSnippet` / タブストップ）」と「トリガ登録（contributes.commands/menus/keybindings）」は TS。既存 `InteractiveSnippet` は UI 密結合（`Controller.CodeEditor` / `PopupMenuView` / `KeyEventArgs`）のため、テキスト生成部の抽出リファクタが必要
    - RTL Hierarchy 右クリックメニューの位置づけ: メニュー定義（`contributes.menus` / `when` / ラベル / グループ）は VS Code 宣言なので TS に残す。出し分け材料（`contextValue`）とパス解決（`fsPath`/`dirPath`）・操作可否判断は C# のノード記述子に寄せる。TS のコマンド実装は記述子の値で `vscode.workspace.fs` / `revealFileInOS` を呼ぶだけに痩せさせる
    - 移設項目: (1) 階層ノードを完全な記述子にする（icon/contextValue/collapsible/instancePath/fsPath/dirPath をサーバが返す）(2) `nodePath` → 不透明 `expandToken` (3) 再走査状態機械（`pendingRescan`/`initialRescanDone`/`retryScheduled`/`refreshIfEmpty`）をサーバへ + `rtl/hierarchyInvalidated` 通知 (4) legend を initialize から読む / `rtl/theme` 新設で色を単一情報源化 (5) ファイル操作のパス解決を C# へ
    - C# 構造改善: `SystemVerilogLanguageServer/Hierarchy/` を新設（`HierarchyViewService` / `HierarchyNodeViewModel` / `ExpandToken` / `HierarchyThemeProvider`）。`LspHandler` は薄いディスパッチャに、`InMemorySystemVerilogCore` は Updater 駆動に絞る
    - 移行フェーズ: Phase1 記述子拡張（低リスク・追加のみ）/ Phase2 expandToken / Phase3 再走査状態機械 / Phase4 legend・theme / Phase5 C# 再編。Phase1・4 を先行推奨
  - Next: 未決事項（Phase1 の記述子フィールド確定 / `expandToken` を Phase1 で入れるか Phase2 まで待つか）をユーザと決定 → Phase1 着手

- **SimulationSetup の取得時に NavigateNode では階層展開できるのに setup に取得できていない module がある** → 修正完了 (ビルド成功 0 errors、テスト 112 + sv-tests 1028 合格、コミット済み)
  - ユーザ報告: SimulationSetup の取得時に NavigateNode では Hier 展開できているのに setup には取得できていない module がある
  - 根本原因1 (**file.Items lookup の前提違い**): `SimulationSetup.searchNameSpace` は子インスタンスを `file.Items[instanceName]` で引いていた。しかし `VerilogCommon.Updater` は **building block が1つ**のファイルでのみ内部インスタンスを `file.Items` 直下に置き (`addSubItemsSingleBuldingBlock`)、**複数 building block** のファイル (module + package / DUT + testbench 等) では building block ごとのインスタンスを `file.Items` に置いて内部インスタンスは**そのインスタンスの Items** に入れる (`addSubItemsMultiBuildingBlock`)。そのため複数 building block ファイルでは lookup が失敗し、その module 以下のサブツリー全体が setup から欠落していた (NavigateNode は building block インスタンスを展開するので見える)
  - 根本原因2 (**stale unfound による早期 return**): `searchHier` 冒頭が `parsedDocument.UnfoundModules` に1件でもあると `setup.Failed = false; return;` で**そのファイルのサブツリー全体を収集せずに打ち切って**いた。`UnfoundModules` は Add 時に重複排除するが**後で解決されてもクリアされない** (2パス目で解決される前方参照 / 非生成 generate 分岐内の instance) ため、一度でも記録が残ったファイルは永久に setup から除外されていた
  - 修正1 (`Data/SimulationSetup.cs` `searchNameSpace` ModuleInstantiation 分岐): `file.Items` の instance item (パラメータ上書き済み parse を持つ) → instance array 要素 (`name[i]`) → `file.ProjectProperty.DefinitionNameSpace.GetFile(SourceName)` の順で解決し、`sourceFile` を `setup.Files` に追加して `searchHier` 再帰
  - 修正2 (同 `searchNameSpace` InterfaceInstance 分岐): 同様に `file.Items` → `DefinitionNameSpace.GetFile(SourceName)` のフォールバックを追加
  - 修正3 (同 `searchHier` 冒頭): 早期 return を廃止。unfound は log + `setup.UnfoundModules` に `RelativePath:Name` 形式で記録しつつ**走査を継続** (真に欠落している定義は引き続き可視化)
  - 回帰テスト新設 (`SystemVerilogLanguageServer.Tests/SimulationSetupTests.cs`, 2件):
    - `MultiBuildingBlockFile_CollectsInstantiatedModule` (package + top module のファイルから leaf が収集されること)
    - `StaleUnfoundEntry_DoesNotDropTheSubtree` (stale unfound があっても leaf が収集され、unfound は UnfoundModules に残ること)
    - **修正前は 2 件とも失敗 (Files が空)、修正後は合格** を stash で実証
  - 検証: `dotnet build CodeEditor2VerilogPlugin.csproj -clp:ErrorsOnly` 0 errors / `dotnet build RtlEditor2.Desktop.csproj -clp:ErrorsOnly` 0 errors / `dotnet test` (ParseSvTestFile 以外) **112 合格 / 0 失敗** / sv-tests **1028 合格 / 0 失敗**
  - コミット: CodeEditor2VerilogPlugin `0451422`、メイン (submodule pointer + SimulationSetupTests.cs + state.md)
  - 既知の残課題 (本タスク外・要判断): commit `4f4e46e "fix simulation Setup"` で `GetAllFiles` / `GetAllIncludePaths` / `GetAbsolutePath` / `addUnfoundModule` / `isResolvableCrossProjectReference` / `hasInstantiationItem` / `getExternalProjectSetup` が削除され、Icarus / Vivado バックエンドのファイル出力ループもコメントアウトされたまま。外部プロジェクト (`@project`) のソースをシミュレーションに渡す経路が現状無効
  - Next: エディタ上で NavigateNode で展開できる階層が SimulationSetup にも同様に収集されること (特に複数 building block を含むファイル / 過去に unfound が出たファイル) の確認
  - メモ: `SystemVerilogLanguageServer.Tests/Debug*.cs` (検証用プローブ) と `CodeEditor2` サブモジュールのユーザ WIP はコミットから除外

- **SystemVerilog の ParseHierarchy がすぐ終了し、階層の末端まで探索できない** → 修正完了 (ビルド成功 0 errors、コミット済み)
  - ユーザ報告: ParseHierarchy がすぐ終わってしまい、Hierarchy の末端まで探索できていない
  - 根本原因 (**子 Items 構築の fire-and-forget 化**): `ParseHierarchy.parseDownwardAsync` は `verilogFile.AcceptParsedDocumentAsync(parser)` の直後に `verilogFile.Items` を読んで次階層を workQueue に enqueue する。しかし commit `00922c0` が `VerilogModuleInstance.AcceptParsedDocumentAsync` / `InterfaceInstance.AcceptParsedDocumentAsync` の post-parse 更新全体 (子 Items を構築する `UpdateAsync()` を含む) を `Dispatcher.UIThread.Post(() => _ = postUpdateAsync(...))` の **fire-and-forget** に変更していた。そのため `AcceptParsedDocumentAsync` が返った時点では子 Items が未構築で、downward 探索が空の Items を読み **1階層で終了** していた (「すぐ終わる」の正体)
  - 修正1 (`Data/VerilogModuleInstance.cs`): `_parsedDocument = newParsedDocument;` の直後に `await UpdateAsync();` を追加し、子 Items 構築を **return 前に完了** させる。`Dispatcher.UIThread.Post` はエディタ専用の描画更新 (`postUpdateAsync`: color mark / message view / node icon) のみに縮小。`postUpdateAsync` 内の `await UpdateAsync()` は二重実行になるため削除 (コメントで明示)
  - 修正2 (`Data/InterfaceInstance.cs`): 同一修正 (await UpdateAsync を return 前に移動、postUpdateAsync から UpdateAsync を削除)
  - 安全性: `UpdateAsync` は UI フリー (`VerilogCommon.Updater.UpdateAsync` は background スレッドで実行、`TextFile.UpdateAsync` は描画更新を `Dispatcher.UIThread.Post` するだけ) のため、parse スレッドから await してもエディタへ直接触れない
  - 対象外: `VerilogHeaderInstance.AcceptParsedDocumentAsync` は元々 `await UpdateAsync()` を同期実行しており問題なし。`ImportedPackage.AcceptParsedDocumentAsync` も `await UpdateAsync()` 済み
  - 検証: `dotnet build CodeEditor2VerilogPlugin.csproj -clp:ErrorsOnly` → 0 errors / `dotnet build RtlEditor2.Desktop.csproj -clp:ErrorsOnly` → 0 errors
  - コミット: CodeEditor2VerilogPlugin `3782483`
  - Next: エディタ上で深い階層 (top → mid → leaf 等) の ParseHierarchy が末端まで探索され、NavigatePanel / RTL Hierarchy に全階層が表示されることの確認
  - メモ: `SystemVerilogLanguageServer.Tests/Debug*.cs` (検証用プローブ) と `CodeEditor2` サブモジュールのユーザ WIP はコミットから除外

- **VS Code 拡張を GitHub リリース可能にする (サーバ同梱で自己完結化)** → 実装完了 (拡張のみ、コミット済み)
  - ユーザ要求: この拡張を GitHub にリリースできるようにする。方針 = (A) サーババイナリを .vsix に同梱 + GitHub Releases (.vsix 添付)
  - 変更1 (`vscode-extension/extension.js`): `resolveServerCommand` の候補に同梱パス `<extension>/server/SystemVerilogLanguageServer(.exe)` を先頭追加 (開発用の `SystemVerilogLanguageServer/publish` 兄弟パスも維持)。エラーメッセージを同梱前提に更新
  - 変更2 (`vscode-extension/scripts/bundle-server.js` 新規): `dotnet publish` を `vscode-extension/server/` に出力 (`-p:DebugType=None -p:DebugSymbols=false` で pdb なし) + 残存 pdb 削除
  - 変更3 (`vscode-extension/package.json`):
    - `repository` / `homepage` / `bugs` を追加 (github.com/ajkfds/RtlEditor2)
    - `scripts` に `bundle-server` / `package` (= bundle + vsce package) / `package:nobundle` を追加
    - `serverPath` の説明を「空なら同梱サーバを使用」に更新
  - 変更4 (`vscode-extension/.vscodeignore`): `.vscode`/`testRtl`/`scripts`/`*.map`/`node_modules` を除外、`server/**` は同梱し `pdb`/`.playwright`/`*.xml` のみ除外
  - 変更5 (`vscode-extension/.gitignore`): `server/` (ビルド成果物) を追加
  - 変更6 (`vscode-extension/README.md`): ユーザー向けに全面書き換え (機能 / インストール / npm run package でのビルド / serverPath / 開発 / GitHub Release 手順 / アイコン任意)
  - 変更7 (`.github/workflows/vscode-extension-release.yml` 新規): `windows-latest` で submodules 再帰 checkout → .NET 10 / Node 20 → `npm run package` → `.vsix` を artifact 化 → `v*` タグでは `softprops/action-gh-release` で Release 添付。`workflow_dispatch` でも手動実行可
  - 検証: `dotnet publish ... -o vscode-extension/server -p:DebugType=None` 成功、同梱サーバ `SystemVerilogLanguageServer.dll --selftest` 正常 (pdb なし)
  - 注意: node/vsce はコマンド許可リスト外のため、`npm run package` と実際の .vsix 生成はユーザー環境で実行が必要。アイコン PNG は未作成 (任意、README に手順記載)
  - コミット: メイン `f8ad448` (拡張一式 + workflow) / `f6ed716` (README 追記)
  - Next: ユーザー環境で `cd vscode-extension && npm run package` (要 .NET SDK / Node / `npm i -g @vscode/vsce`) で .vsix を生成 → `git tag v0.1.0 && git push origin v0.1.0` で GitHub Release に添付 (または Actions 手動実行で artifact 取得) → 生成した .vsix を VS Code にインストールして動作確認

- **RTL Hierarchy の右クリックメニューに Copy Instance Path しか出ない (NavigatePanelNode 相当のメニューを追加)** → 実装完了 (拡張のみ、コミット済み)
  - ユーザ要求: module instance を右クリックしたとき Copy Instance Path しか出ない。NavigatePanelNode.cs で追加している Add 等のメニューも表示してほしい
  - 参照したエディタ側メニュー (`CodeEditor2/CodeEditor2/NavigatePanel/NavigatePanelNode.cs` の `createContextMenu`): Add(Folder / Blank File) / Delete / (separator) / カスタム / Open in Explorer / CopyPath / Property
  - 修正1 (`vscode-extension/package.json`):
    - `contributes.commands` に `addFolder` / `addBlankFile` / `deleteNode` / `openInExplorer` / `copyPath` / `showProperty` を追加
    - `contributes.menus.view/item/context` に、`rtlFolder` / `rtlFile` / `rtlInstance` それぞれに応じた項目を group 付きで追加 (`0_open` / `1_add` / `2_edit` / `3_copy`(copyPath + copyHierarchyPath) / `4_explorer` / `5_property`)。`revealInEditor` は rtlInstance の inline を維持 + rtlFile/rtlInstance のコンテキストにも追加
  - 修正2 (`vscode-extension/hierarchy.js`): 各コマンドを実装 (サーバ API は使わず、ノードが表すディスクパスに対するファイル操作 + `provider.refresh()`)
    - `resolveFsPath(node)`: `uri` → fsPath。folder ノード等 uri 無しは workspace folder + `folderPath` から解決
    - `resolveDirPath(node)` (Add 用の親ディレクトリ): folder は自身、file/instance は所属ファイルの親
    - `addFolder` / `addBlankFile`: `vscode.workspace.fs.createDirectory` / `writeFile` → refresh (blank file は開く)
    - `deleteNode`: 確認ダイアログ後 `vscode.workspace.fs.delete(recursive, useTrash)` → refresh
    - `copyPath`: `detail` (workspace 相対, エディタの CopyPath 相当) を優先、無ければ fsPath
    - `openInExplorer`: `revealFileInOS`
    - `showProperty`: ノードの label/kind/uri/detail/instancePath/startLine/startCharacter を情報ダイアログ表示
  - メモ: VS Code のサブメニュー化は `submenus` 貢献が必要なため、Add は「Add Folder」「Add Blank File」のフラット項目とした。Property は簡易情報表示 (エディタの ItemPropertyForm 相当の編集 UI は無し)
  - Next: VS Code を Reload Window 後、RTL Hierarchy の右クリックに Add Folder / Add Blank File / Delete / Open in Explorer / Copy Path / Property / Reveal in Editor / Copy Instance Path が出ること、各操作が動作することを確認

- **RTL Hierarchy のノードをクリックして parse しても階層が更新されない (展開可能ノードはクリックで command が走らない)** → 修正完了 (拡張のみ、コミット済み)
  - ユーザ報告: rtl hierarchy のノードをクリックして parse した結果が hierarchy が更新されない
  - サーバ側は正常であることを実測で確認 (プローブ `DebugClickUpdateProbe`): `top`→`mid`(u_old) を編集(didChange)+`rtl/reparse` すると、`top` から階層を展開すると `u_new` に更新される。サーバロジックは問題なし
  - 根本原因 (**拡張側**): `getTreeItem` は展開可能ノード (`hasChildren=true`) を `CollapsibleState.Collapsed` にし、`item.command` に `openHierarchyNode` / `revealInEditor` (= `rtl/reparse` + 再描画) を設定していた。しかし **VS Code は展開可能ノードをクリックすると展開トグルだけを行い、`item.command` を実行しない**。そのため `rtl/reparse` も `refreshTree` も走らず、階層・エラーが編集するまで古いままだった
  - 修正 (`vscode-extension/hierarchy.js`): `view.onDidChangeSelection` を購読し、選択されたノードの uri で `provider.reparseAndRefresh(uri)` を呼ぶ (クリックのたびに発火)。`reparseAndRefresh` は `rtl/reparse` 送信 → `refreshTree()` で再描画
  - メモ: `openHierarchyNode` / `revealInEditor` の `item.command` は残置 (リーフファイルやコマンドパレット経由では有効)
  - Next: VS Code を Reload Window 後、RTL Hierarchy のノードをクリックすると (1) そのファイルが再 parse され (2) 階層/エラーが更新されること を確認

- **URI 正規化の副作用でシンタックスハイライト (semantic tokens) が効かなくなった** → 修正完了 (ビルド成功 0 errors、テスト 1136/1136 合格、コミット済み)
  - ユーザ報告: ノードクリックでエラー反映は直ったが、シンタックスハイライトが効かなくなった
  - 原因: 前回の `NormalizeUri` 導入で didOpen 等は `C:` 形式に統一したが、`HandleSemanticTokens` / `HandleDocumentSymbol` / `HandleCompletion` は **uri を正規化せず** `project.FindFile(uri)` していた。VS Code は semantic tokens 要求も didOpen と同じ `c%3A` エスケープ形式で送るため、登録済み `C:` エントリと一致せずトークンが空になっていた
  - 修正 (`SystemVerilogLanguageServer/Server/LspHandler.cs`): `HandleSemanticTokens` / `HandleDocumentSymbol` / `HandleCompletion` の uri 読み取りに `NormalizeUri` を適用 (`HandleHover` / `HandleDefinition` / `HandleReferences` は `TryGetFileAndIndex` 経由で既に正規化済み)
  - 検証: プローブで escaped URI / scan URI の両方で semantic tokens が 35 要素 (7トークン) 返ることを確認。回帰テスト `SemanticTokens_ReturnedForEscapedUri` 追加。`dotnet test` **1136 合格 / 0 失敗**
  - コミット: SystemVerilogLanguageServer `8fa88d6`、メイン `ae08324` (submodule pointer + tests)
  - publish 更新: ユーザが VS Code を閉じた後に `dotnet publish ... -o SystemVerilogLanguageServer/publish` 成功。`--selftest` 正常。**publish 済みバイナリを stdio 起動し VS Code と同一 URI (`file:///c%3A/...`) で実測** → semanticTokens が 35 要素 (7トークン) 返却 (module/top/logic/data 等) を確認
  - Next: VS Code で Reload Window 後、(1) シンタックスハイライト (semantic tokens) が復活すること (2) ノードクリックでのエラー反映が引き続き動作すること を確認

- **RTL Hierarchy のノードをクリックしても editparse / parse hierarchy が走らない (開いても編集するまで更新されない)** → 修正完了 (ビルド成功 0 errors、テスト 1133/1133 合格、publish 更新・stdio 実測済み、コミット済み)
  - ユーザ報告: rtl hierarchy のノードをクリックしたときに editparse, parse hierarchy が走らない。編集して初めて更新される
  - **根本原因1 (最重要・URI 二重登録)**: VS Code は didOpen で URI を `file:///c%3A/...` (ドライブレター小文字・コロン %3A エスケープ) で送るが、ワークスペーススキャン (`PathToUri`) は `file:///C:/...` (大文字・非エスケープ) を登録する。正規化が無いため **同じ物理ファイルが 2 エントリ** になり、didOpen で開いた方は `c%3A` 版、RTL Hierarchy の展開は `C:` 版を参照。開いたファイルの parse がツリーに反映されず、編集が偶然スキャン版に触れたときだけ更新されていた (プローブ `DebugClickFlowProbe` で files=4 / top.sv 2件を実測)
  - **根本原因2 (interface 内 module instance)**: `interface bus_if; leaf u_leaf(); endinterface` の `leaf` が `illegal interface item` になり interface 内の instance が階層に出ない。`InterfaceOrGenerateItem.ParseAsync` が `ModuleCommonItem` しか呼ばず、module/gate/udp instantiation の fallback が無かった。さらに `InterfaceInstance.Create` が `weakInstantiating` を設定せず `GetParentInstanciatiation()` が null → interface instance が expand 不可
  - **根本原因3 (クリックで再 parse しない)**: ノードクリックは `openAt`→`openTextDocument`→didOpen のみ。既に開いているファイルは `openedDocs` 登録済みで didOpen が送られず parse されない
  - 修正1 (`SystemVerilogLanguageServer/Server/LspHandler.cs`): `NormalizeUri(uri)` を新設。Windows ドライブレター形式 (`file:///c%3A/...`) や %エスケープを含む場合のみ `UriToAbsolutePath`→`PathToUri` で `C:` 形式に正規化 (`file:///test.sv` 等の合成 ID は不変)。didOpen / didChange / didSave / didClose / rtl/hierarchy の uri / TryGetFileAndIndex すべてに適用
  - 修正2 (同 LspHandler): 独自リクエスト `rtl/reparse` を新設 (`HandleReparse`)。`{ "uri": ... }` を受け、既知なら現在テキストを `Rebuild()`、未知ならディスクからロード、診断 push。`{ "parsed": true }` を返す
  - 修正3 (`CodeEditor2VerilogPlugin/.../Verilog/Items/InterfaceOrGenerateItem.cs`): gate / udp / module instantiation の fallback を `ModuleOrGenerateItem` と同様に追加 (interface 内の module instance を登録)
  - 修正4 (`CodeEditor2VerilogPlugin/.../Data/InterfaceInstance.cs`): `Create` で `weakInstantiating` を設定 (`VerilogModuleInstance` と同じ) → `GetParentInstanciatiation()` が返り、expand 判定とジャンプ位置が正しくなる
  - 修正5 (`vscode-extension/hierarchy.js`): `HierarchyProvider.reparseAndRefresh(uri)` を新設 (`rtl/reparse` 送信 → `refreshTree`)。`openHierarchyNode` / `revealInEditor` で `openAt` 後にこれを呼ぶ → ノードクリックで再 parse + ツリー再描画
  - 検証:
    - `dotnet test` **1133 合格 / 0 失敗** (新規回帰: `DidOpenAndScan_ShareOneFileEntry` / `InterfaceInstance_ShowsInstancesInsideTheInterface`)
    - `RtlEditor2.Desktop.csproj` ビルド 0 errors / publish 更新 + `--selftest` 正常
    - **publish 済みバイナリを stdio 起動し VS Code と同一 URI で実測**: didOpen(`c%3A`) 後にスキャン URI(`C:`) で展開 → `u_mid` 表示 (重複なし)。編集(`u_mid`→`u_only`) + `rtl/reparse` → `{"parsed":true}` → 展開で `u_only` に更新
  - コミット: CodeEditor2VerilogPlugin `18b32ab` / SystemVerilogLanguageServer `43bbcff`、メイン `1f5bc5e` (submodule pointer + tests + hierarchy.js)
  - Next: VS Code を Reload Window 後、(1) ファイルを開いた直後の RTL Hierarchy 展開で子が出ること (2) ノードクリックで再 parse・ツリー更新されること (3) interface 内の module instance が展開表示されること を確認
  - メモ: 検証用プローブ (`Debug*.cs`) はコミットから除外し作業ツリーに残置。`CodeEditor2` サブモジュールのユーザ WIP (`ChatControl.axaml.cs` / `DataAccess.cs`) は除外

- **大規模ワークスペースで RTL Hierarchy を開いた直後に展開すると下層が空になる (バックグラウンド parse との競合)** → 修正完了 (ビルド成功 0 errors、テスト 1125/1125 合格、publish 更新・stdio 実測済み、コミット済み)
  - ユーザ報告: (1) まだ expand しても下層アイテムが表示されない場合がある (2) ファイルを open したときに editparse が走らず、編集して初めて parse が走る (3) RTL hierarchy をクリックしても parse hierarchy が走っていないように思える
  - 再現 (プローブ `DebugBigWorkspaceProbe.cs`): 250 ファイル超 (MaxEagerParseFiles=200 超) のワークスペースで initialize 直後に `top.sv` を展開 → **L0 (top 直下) が 0 件**、L1 で初めて `u_leaf` が返りインデックスが1段ずれる。小規模 (≤200) や、一度目を通した後は正常
  - 根本原因: initialize は 200 ファイル超だと `LoadWorkspaceFiles` が `Task.Run(ParseFiles)` で**バックグラウンド parse** する。展開時 `GetUpdatedChildren` は対象ファイル自身を parse するが、**依存モジュール (mid.sv 等) が未 parse** だとエディタの `Updater` が未解決インスタンスを**黙ってスキップ**し、その階層が空になる。「編集すると parse が走る」体感もこれと一致 (編集で依存ファイルが parse されると表示される)
  - 副次原因 (レース): `InMemoryFile.EnsureBuilt` が `_built=true` を立ててから `BuildSymbols` を実行するため、バックグラウンド parse と展開パスの `EnsureBuilt` が並行すると、片方が parse 完了前に素通りして未登録のまま Updater に渡る (テストが単独合格・全体実行で稀に失敗した)
  - 修正1 (`SystemVerilogLanguageServer/Server/InMemorySystemVerilogCore.cs`): `EnsureWorkspaceBuilt()` を新設し、`GetUpdatedChildren` の Updater 実行前に呼ぶ。`ProjectOwner.Files` の未 parse ファイルを全て `EnsureBuiltForResolve()` (= `EnsureBuilt`) してから Updater を走らせる。初回以降はフラグ済みで no-op
  - 修正2 (同): `InMemoryFile.EnsureBuilt` を `lock (_buildLock)` で保護 (二重 parse 防止・`_built` 早期 true による未完了素通り防止)。`Rebuild` も同じ lock でリストクリア
  - 修正3 (同): `InMemoryFile.EnsureBuiltForResolve()` を追加 (外部から build を促す entry)
  - 検証: プローブ実測で 250 ファイル超でも L0=`u_mid hasChildren=true` / L1=`u_leaf` に。publish 済みバイナリを stdio 起動し VS Code と同一 URI で実測 → L0 (132ms) `u_mid` / L1 (31ms) `u_leaf`、303 ファイルのバックグラウンド parse 中でも即時正しく展開
  - 回帰テスト追加 (`WorkspaceHierarchyTests.ExpandBeforeBackgroundParseFinishes_ShowsInstances`): 250 ダミーファイルでバックグラウンド parse を誘発し、initialize 直後に展開して `u_mid` → `u_leaf` が返ることを検証
  - 検証: `dotnet test` **1125 合格 / 0 失敗** / `RtlEditor2.Desktop.csproj` ビルド 0 errors / publish 更新 + `--selftest` 正常
  - コミット: SystemVerilogLanguageServer `0fb1ee1`、メイン `0e519c1` (submodule pointer + tests)
  - メモ: didOpen 時の editparse は `HandleDidOpen` が `file.ForceBuild()` + `PushDiagnostics` するため実装済み。ユーザの「open 直後に走らない」体感はバックグラウンド parse との競合 (本修正) が原因で解消見込み
  - Next: VS Code で Reload Window 後、(1) 大きめプロジェクトでファイルを開いた直後に RTL Hierarchy を展開しても下層が表示されること (2) 依存モジュールを持つファイルで矢印→展開が一致すること を確認

- **RTL Hierarchy で collapse アイコンが出るのに展開しても何も出ないケース** → 修正完了 (ビルド成功 0 errors、テスト 1117/1117 合格、コミット済み)
  - ユーザ報告: RTL hierarchy の要素で collapse アイコンが出ているのに expand しても下層に何も表示されないケースがある
  - 再現 (プローブ `DebugExpandEmptyProbe.cs`): `module top; mid u_mid();` + `module mid; missing u_x();` (missing は未定義) で `u_mid` が `hasChildren=True` (collapse アイコン) なのに展開すると 0 件
  - 根本原因: `CanExpand` (collapse アイコン判定) が「インスタンス先 building block の `GetBuildingBlockInstantiations().Count > 0`」だけで判定していた。実際の展開 (エディタの `Updater`) は **未解決モジュールを黙ってスキップ** し、program/udp/bind instantiation には子 Item を作らない。両者の判定経路が食い違っていた
  - 修正 (`SystemVerilogLanguageServer/Server/InMemorySystemVerilogCore.cs`): `HasResolvableChildInstantiation(block)` を新設し、`CanExpand` のインスタンス分岐をこれに置換。子として数えるのは (1) `ModuleInstantiation` / `InterfaceInstance` のみ (他は Updater が子を作らない) (2) `GetInstancedBuildingBlock() != null` (実際に解決できる) ものだけ
  - 検証 (プローブ実測):
    - 未定義 module を instantiate する mid → `u_mid hasChildren=False` (不正な矢印が消えた) / 展開も空で一致
    - 正常なネスト (mid → u_leaf) → `hasChildren=True` / 展開で `u_leaf` が出る
    - instance array (`mid u_a[1:0]()`) → 各要素 `hasChildren=True` / 展開で `u_leaf` が出る
  - 回帰テスト追加 (`WorkspaceHierarchyTests`): `InstanceOfUndefinedModule_IsNotExpandable` / `HasChildren_MatchesTheExpansion` / `InstanceArrayOfModuleWithChildren_IsExpandable`
  - 検証: `dotnet test` **1117 合格 / 0 失敗** / `RtlEditor2.Desktop.csproj` ビルド 0 errors
  - コミット: SystemVerilogLanguageServer `458d9b4`、メイン `e63feac` (submodule pointer + tests)
  - publish 更新: ユーザが VS Code を閉じた後に `dotnet publish ... -o SystemVerilogLanguageServer/publish` 成功。`--selftest` 正常。**publish 済みバイナリを stdio 起動し VS Code と同一 URI で実測** → 未定義 module のファイル (bad.sv) は level0 空 (不正な矢印なし) / 正常なネスト (goodtop.sv) は `u_mid hasChildren=true` → 展開で `u_leaf` (位置情報付き) を返却
  - Next: VS Code で Reload Window 後、(1) collapse アイコンが出る要素は必ず展開で子が出ること (2) 未定義 module を instantiate する module に矢印が出ないこと を確認

- **Send 不可の状態を可視化 (入力エリアを濃いダークグリーンに)** → 修正完了 (ビルド成功 0 errors)
  - ユーザ要求: user が send できる状態かどうか分かりにくいので、send できない状態では inputItem の入力エリアの色を濃い目のダークグリーンに変える
  - 修正 (`CodeEditor2/CodeEditor2/LLM/ChatControl.axaml.cs`):
    - `bool inputAcceptable` フィールドを `inputAcceptableValue` + `InputAcceptable` プロパティに変更し、setter で変化時のみ `ApplyInputAcceptableVisual()` を呼ぶ
    - `InputAcceptableBackground` (255,40,40,40 = 従来のダークグレー) / `InputLockedBackground` (255,0,70,30 = 濃いダークグリーン) を新設
    - `ApplyInputAcceptableVisual(bool)` 新設: `inputItem.TextEditor.Background` を切替。ストリーミング/バックグラウンドスレッドからも書かれるため `Dispatcher.UIThread.CheckAccess()` で分岐 (Post でマーシャル)
    - 既存の 5 箇所の `inputAcceptable = ...` を `InputAcceptable = ...` に置換 (UserComplete ガード / finally 復帰 / ResetAsync / completeWithFunctionCall のロック取得・解放)
  - 初期値 `true` かつ既定色が `InputAcceptableBackground` と同一のため、初期化時の追加呼び出しは不要
  - 検証: `dotnet build CodeEditor2/CodeEditor2/CodeEditor2.csproj -clp:ErrorsOnly` → 0 errors / `dotnet build RtlEditor2.Desktop/RtlEditor2.Desktop.csproj -clp:ErrorsOnly` → 0 errors
  - Next: エディタ上で LLM 実行中 (Send 不可) に入力エリアが濃いダークグリーンになり、完了/Abort で元のダークグレーに戻ることを確認

- **LLM が何も返さず終了したとき、"waiting" 表示を消して自動で「つづけて」を送る** → 修正完了 (ビルド成功 0 errors)
  - ユーザ報告: LLM の戻りが空のまま終了すると "waiting ..." 表示が出たままユーザ入力状態に戻ってしまう
  - 要望: その場合は "waiting" を消して自動で「つづけて」という応答を LLM に返す。ただし**連続 2 回**戻りが無かった場合は永久ループ防止のため行わずユーザに制御を返す
  - 修正 (`CodeEditor2/CodeEditor2/LLM/ChatControl.axaml.cs`):
    - `ContinueCommand` = "つづけて" / `MaxConsecutiveEmptyResponses` = 2 / `consecutiveEmptyResponseCount` を新設
    - `IsEmptyResponse(string?)` 新設 (null / 空白のみ / 旧 "blank" マーカーを空応答と判定)
    - `completeHandlingEmptyReply(...)` 新設: `complete()` を呼び、空応答なら 1 回だけ "つづけて" を送って再問い合わせ。2 連続で空なら黄/橙ログを出して `null` を返しターン終了 (ユーザに制御を返す)。内容ありで連続カウントをリセット
    - `completeWithFunctionCallCore` の 2 箇所の `complete()` 呼び出しを `completeHandlingEmptyReply()` に置換 (初回応答 + ツール結果後の応答)
    - `completeWithFunctionCall` 冒頭で `consecutiveEmptyResponseCount = 0` (ターン開始時にストリークをリセット)
    - `completeWork`: 何もストリームされなかった場合、**タイマー停止後**に `SetText("")` で "waiting ..." プレースホルダを消去 (タイマーが後から再描画しないよう順序を変更)
    - `completeWork`: 空の応答アイテムは `Items.Remove` で取り除き、空バブルを残さない (`lastResultItem` は直前の split アイテム or null に付け替え)
  - 検証: `dotnet build CodeEditor2/CodeEditor2/CodeEditor2.csproj -clp:ErrorsOnly` → 0 errors / `dotnet build RtlEditor2.Desktop/RtlEditor2.Desktop.csproj -clp:ErrorsOnly` → 0 errors
  - Next: エディタ上で (1) 空応答時に "waiting" が消え自動で「つづけて」が送られること (2) 2 連続空応答で自動送信されず入力可能に戻ること を確認

- **VS Code 拡張の RTL Hierarchy を NavigateNode の更新コードそのもの (`VerilogCommon.Updater`) に置き換え** → 実装完了 (ビルド成功 0 errors、テスト 1109/1109 合格、publish 更新・stdio 実測済み、コミット済み)
  - ユーザ要求: RTL Hierarchy の実装をエディタの NavigateNode 更新コードそのものに置き換える (作業途中だったものを完遂)
  - 変更前: `InMemoryFile.GetHierarchyRoots` / `CreateInstanceNode` が `GetBuildingBlockInstantiations()` を自前で辿る再実装だった。エディタの NavigateView と乖離 (include ヘッダ / imported package が出ない、instance array 規則が独自、parameter override が反映されない)
  - **途中で発見したハングの根本原因 (これが「終了しない」の正体)**:
    - `Updater.UpdateAsync` 自体は UI フリーで動作する (プローブで実証)。ハングは展開時の parse 経路 `VerilogModuleInstance.AcceptParsedDocumentAsync` → `VerilogFile.AcceptParsedDocumentAsync` の `GetTextFileAsync()` が UI レスホストで `Dispatcher.UIThread.InvokeAsync` を呼び永久ブロックしていた
    - `Controller.CodeEditor.GetTextFileAsync` / `Controller.NavigatePanel.GetSelectedNodeAsync` は `Global.codeView` / `Global.navigateView` が null (UI レスホスト) でも Invoke してしまう → `== null` 早期 return を追加
    - `CodeDocument.CopyColorMarkFrom` が `Global.codeView.TextFile` を無条件参照して NRE → `Global.codeView == null` 早期 return を追加 (折りたたみ更新は UI レスホストでは対象なし)
    - プローブのログを逐次ファイル書き出しにして特定 (finally 一括書き出しではハング時に何も残らない)。`--blame-hang-timeout` + hangdump も併用
  - 修正1 (`SystemVerilogLanguageServer/Server/InMemorySystemVerilogCore.cs`):
    - `GetHierarchyRoots` / `CreateInstanceNode` を削除し、`GetHierarchyChildren(List<int> nodePath)` に置換。エディタの `VerilogCommon.Updater.UpdateAsync` を item に対して実行し、その `Data.Item.Items` を `HierarchyNodeDescriptor` に変換
    - 展開はエディタと同じ**遅延**方式: nodePath を1段ずつ辿りながら `GetUpdatedChildren` で各段の Updater を実行 (`EnsureInstanceParsed` でインスタンスを先に parse)。全ツリーを先に構築すると全 module を eager parse してしまうため
    - `GetUpdatedChildren`: `IVerilogRelatedFile` なら `EnsureInstanceParsed` → `Updater.UpdateAsync` → `Items.GetSnapShot()`。static `SemaphoreSlim _hierarchyUpdateSemaphore` で直列化
    - `EnsureInstanceParsed`: 未 parse インスタンスを `CreateDocumentParser` → `ParseAsync` → `AcceptParsedDocumentAsync` (すべて UI フリー)
    - `CreateDescriptor`: `Data.Item` → DTO。`HasChildren` = `CanExpand` (インスタンス先 building block の instantiation 有無 / フォールバックで自身の parse 結果)。位置は `GetParentInstanciatiation().BeginIndexReference` から line/character。URI は `ResolveItemUri` (`GetUriForRelativePath` で item の RelativePath → ファイル URI、見つからなければ自身の Id)
    - `DescribeItem`: module/interface は `InstanceName`、package は `PackageName`、header は `RelativePath`
    - `HasHierarchyChildren()` を新設 (旧 `GetHierarchyRootCount` 置換): ディレクトリ一覧の展開矢印用に**軽量**判定 (Updater を走らせず building block を直接見る)
    - `InMemoryProject.GetPluginItem(relativePath)` / `GetUriForRelativePath(relativePath)` を新設
    - `CreateVerilogFile` は**登録済み plugin item を優先** (`GetPluginVerilogFile`)。Updater は item tree の item の ParsedDocument を読むため、使い捨て VerilogFile を parse してもツリーが空になる
  - 修正2 (`SystemVerilogLanguageServer/Server/LspHandler.cs`): `BuildFileNodes` を `GetHierarchyChildren(nodePath)` ベースに。`ResolveChildren` を削除。`BuildDirectoryNodes` は `HasHierarchyChildren()` を使用
  - 修正3 (`SystemVerilogLanguageServer/RtlHierarchy.cs`): `HierarchyNodeDescriptor.HasChildren` を追加
  - 修正4 (`CodeEditor2VerilogPlugin/.../Data/InterfaceInstance.cs`): `GetParentInstanciatiation()` を追加 (`VerilogModuleInstance` と対称、LSP が instantiating item を取得できるように)
  - 修正5 (`CodeEditor2`): 上記3ファイルのヘッドレスガード
  - 検証:
    - `dotnet build SystemVerilogLanguageServer.csproj` / `RtlEditor2.Desktop.csproj` / `CodeEditor2.csproj` すべて 0 errors
    - `dotnet test` **1109 合格 / 0 失敗** (既存 1106 + 新規回帰テスト: `InstanceTree_IsNestedLikeTheEditorNavigatePanel` (top→u_mid→u_leaf の3階層) / `MultiBuildingBlockFile_ListsOneEntryPerBuildingBlock` (building block ごとに1エントリ、Updater の辞書順なので順序非依存で検証))
    - publish 更新 + `--selftest` 正常
    - **publish 済みバイナリを stdio 起動し、VS Code と同じ URI (`file:///c%3A/...`) で実測**: workspace top=`rtl` / rtl folder=`leaf.sv`(leaf) `mid.sv`(expand) `top.sv`(expand) / top level0=`u_mid`(startLine=1, startCharacter=12, hasChildren=true) / top level1=`u_leaf`(同位置, leaf)。ネスト展開・位置・URI すべて正常
  - コミット: CodeEditor2 `61190e6` / CodeEditor2VerilogPlugin `5dd6bea` / SystemVerilogLanguageServer `95cf79e`、メイン `7627b05` (submodule pointer + WorkspaceHierarchyTests.cs)
  - 追加対応 (parse hierarchy 後の RTL Hierarchy 更新、ユーザ質問への対応) → 実装完了 (テスト 1113 合格、コミット済み)
    - 質問: parse hierarchy が走ったとき (LSP では didChange / didSave) の RTL Hierarchy 更新は動作しているか
    - 実測 (プローブ): **自分のファイル編集**は `u_a` → `u_b,u_c` に正しく反映。しかし **依存モジュール (mid.sv) を編集して親から展開**すると `u_old` のまま更新されない問題を発見
    - 根本原因: `InstanceTextFile.ParsedDocument` はソースファイルの parse 結果を **インスタンスキーでキャッシュ** する (`VerilogFile.instancedParsedDocumentRefs`)。ソースを編集してもキャッシュが残り、親の展開が古いインスタンス一覧を表示。`CheckDirty()` も CodeDocument が didChange で新規作成され Version 0 に戻るため差分検出できず
    - 修正1 (`CodeEditor2VerilogPlugin/Data/VerilogFile.cs`): `ClearInstancedParsedDocuments()` を新設 (インスタンス parse キャッシュを全破棄)
    - 修正2 (`SystemVerilogLanguageServer/Server/InMemorySystemVerilogCore.cs`):
      - `RegisterPluginItem` でテキスト設定後に `ClearInstancedParsedDocuments()` を呼ぶ (didChange/didSave 経路で必ず通る)
      - `EnsureInstanceParsed` で `item.CheckDirty()` + `ReparseRequested` を見て陳腐化インスタンスを再 parse (`VerilogParsedDocument != null && !ReparseRequested` のときだけ skip)
    - 回帰テスト追加 (`WorkspaceHierarchyTests`): `Hierarchy_UpdatesAfterDidChange` (自ファイル編集) / `Hierarchy_RefreshesNestedInstancesAfterDependencyEdit` (依存編集後のネスト展開)
    - 検証: 全 1113 テスト合格 / ビルド 0 errors / publish 更新
    - コミット: CodeEditor2VerilogPlugin `b458a90` / SystemVerilogLanguageServer `4546039`、メイン `e7c0544`
  - Next: エディタ上で VS Code を Reload Window し、RTL Hierarchy の (1) インスタンス展開矢印が正しいこと (2) ネストしたインスタンス階層が出ること (3) クリックで宣言位置にジャンプすること (4) ファイル編集・保存後にツリーが最新化されること を確認
  - メモ: 検証用プローブ (`DebugHierarchyNestProbe.cs` / `DebugSpawnNestedProbe.cs` / `DebugNavigateTreeProbe.cs` ほか Debug*.cs) は従来どおりコミットから除外し作業ツリーに残置。`CodeEditor2/Data/DataAccess.cs` のユーザ変更も除外 (CodeEditor2 サブモジュールは `m` = modified content として残る)

=======
- **LLM の tool call 実行中に Abort すると、その後 Send できなくなる** → 修正完了 (ビルド成功 0 errors)
  - ユーザ報告: LLM で execute_command 等の tool call 実行中に abort ボタンを押すと tool call を中断するが、その後次の command を send できなくなる
  - 根本原因 (**Abort が UI 上のスピナー停止しか行っておらず、実行中の tool を実際には中断できていなかった**):
    - `AbortButton_Click` は `cancellationTokenSource.Cancel()` を呼ぶが、tool 側がトークンを無視して待機し続けるため `completeWithFunctionCall` の `await` が返らない
    - `completeWithFunctionCall` は turn 全体を `inputAcceptable = false` でロックしており、`finally` で `true` に戻すのは `await` が返ってから
    - 結果 `inputAcceptable == false` のまま残り、`UserComplete` 冒頭の `if (!inputAcceptable) return;` で Send が黙って捨てられる
  - 個別原因:
    - `CommandParser.ExecutePipeChainAsync`: `lastProc.StandardOutput.ReadToEndAsync()` がキャンセル非対応でプロセス終了までブロック。`RunCommandAsync` もキャンセル時に "Canceled" を返して正常終了扱いにしていた
    - `BuildDotNet.Run`: `CancellationToken` を一切受け取らず、`ReadToEndAsync()` + `WaitForExit()` で完全に非キャンセル
    - 各 tool の `catch (Exception ex)`: `OperationCanceledException` を握りつぶして「成功」文字列を返すため、キャンセルが tool loop に伝播しない
    - `LLMAgent.ParseExecutePersudoFunctionCallAsync`: `catch (Exception ex)` が `OperationCanceledException` を飲み込み、中断後も次の tool を実行し続ける
  - 修正1 (`LLM/Tools/CommandParser.cs`):
    - `RunCommandAsync` のループ前後に `cancellationToken.ThrowIfCancellationRequested()` を追加し、"Canceled" を返す正常終了を廃止 (キャンセルは例外で伝播)
    - `ExecutePipeChainAsync` の stdout 読み取りを `stdoutTask.WaitAsync(cancellationToken)` に変更 (待機のみキャンセル可能に)。`Task.WhenAll(backgroundTasks)` も `.WaitAsync(token)` 化
    - `stdoutTask` を try 外で宣言し、`finally` でプロセス Kill 後に `await stdoutTask` して未観測例外 (UnobservedTaskException) を防ぐ
  - 修正2 (`LLM/Tools/BuildDotNet.cs`):
    - `Run(CancellationToken cancellationToken)` に変更し、`OperationCanceledException` は再 throw
    - `RunDotnetBuildAsync(projectPath, cancellationToken)` に変更。stdout/stderr を同時に読み取りタスク化 (片方ずつ ReadToEnd するとバッファ満杯でデッドロックし得る)、`WaitForExitAsync(token)` + `WaitAsync(token)` でキャンセル可能に。`finally` でプロセスツリー Kill + 読み取りタスクの例外観測
  - 修正3 (`LLM/Tools/ExecuteCommand.cs`): `catch (OperationCanceledException) { throw; }` を追加 (キャンセルを正常終了扱いにしない)
  - 修正4 (`LLM/Tools/SearchFiles.cs`): `CancellationToken` 引数を追加し、ファイルループ先頭で `ThrowIfCancellationRequested()`、`ReadAllLinesAsync(file, token)` 化、`catch (OperationCanceledException) { throw; }` を追加
  - 修正5 (`LLM/Tools/ListFiles.cs`): `CancellationToken` 引数 (既定値 `default`) を追加し、列挙ループ先頭で `ThrowIfCancellationRequested()`、`catch (OperationCanceledException) { throw; }` を追加
  - 修正6 (`LLM/LLMAgent.cs`): `ParseExecutePersudoFunctionCallAsync` の tool 実行 catch に `catch (OperationCanceledException) { throw; }` を追加 (finally のスピナー停止 / ToolCallEnded は維持)
  - 修正7 (`LLM/ChatControl.axaml.cs`):
    - `UserComplete` に `catch (OperationCanceledException)` を追加し、Abort をエラー扱いしない (黄ログのみ)。`finally` の `inputAcceptable = true` は維持
    - `ResetAsync` で `inputAcceptable = true` を明示的に復帰 (Clear を「中断してやり直す」復旧経路として機能させる)
  - 検証: `dotnet build CodeEditor2/CodeEditor2/CodeEditor2.csproj -clp:ErrorsOnly` → 0 errors (206 warnings は既存) / `dotnet build RtlEditor2.Desktop/RtlEditor2.Desktop.csproj -clp:ErrorsOnly` → 0 errors (590 warnings は既存)。ソリューション全体ビルドの 16 エラーは稼働中の RtlEditor2.Desktop (22432) / Visual Studio (20080) による DLL ロック (MSB3027/MSB3021) のみでコンパイルエラーではない
  - Next: エディタ上で (1) execute_command / build_dotnet 実行中に Abort → 即座に中断され次の Send が通ること (2) Abort 後に赤いエラーログではなく黄の "Operation cancelled" が出ること (3) Clear で復旧できること の確認
  - メモ: `ReadFile` / `WriteToFile` / `ReplaceInFile` / `GetLibDefinition` は同期処理でキャンセルポイントがないため変更なし

- **VS Code 拡張 (LSP) で `include` が "file not found" になる (RtlEditor では解決できる)** → 修正完了 (ビルド成功 0 errors、テスト 1105/1105 合格、publish 更新)
  - ユーザ報告: vscode extension として使うと Verilog の `include` 文で file not found。RtlEditor で読むと正しく include 先を参照できる
  - 根本原因 (**LSP ホストが plugin の item tree を構築していなかった**):
    - `WordScanner.parseInclude` は include 先を **plugin の `CodeEditor2.Data.Project` の item tree** 経由でしか解決しない
      - 同一フォルダ検索: `Project.FindItems` で `TextFile.RelativePath == sameFolderPath` を照合
      - プロジェクト全体検索: `Project.SearchFile` でファイル名一致
      - 実際の読み込み: `VerilogHeaderInstance.Create` → `project.GetItem(relativePath)`
    - エディタは `Folder.UpdateAsync` がディスクを走査して item tree を構築するため解決できる
    - LSP ホスト (`InMemoryProject`) は独自の `InMemoryFile` テーブルしか持たず、**plugin の item tree を一切作っていなかった** → 常に "file not found"
  - 副次原因 (**`RelativePath` に URI を入れていた**): `InMemoryFile.CreateVerilogFile` が `RelativePath = Id` (= `file:///d%3A/...`) にしていた。`parseInclude` は include 元の `RelativePath` から同一フォルダパスを組み立てるため、URI では絶対に一致せず、プロジェクト全体検索 (ファイル名のみ) のフォールバックしか効かなかった → 同名ヘッダが複数フォルダにあると誤解決
  - 修正 (`SystemVerilogLanguageServer/Server/InMemorySystemVerilogCore.cs`):
    - `_pluginItems` (`Dictionary<string, TextFile>`, Ordinal) + `_pluginItemLock` を新設
    - `GetProjectRelativePath(absolutePath)`: workspace root 配下なら workspace 相対パス (`/` 区切り) を返す。root 外 (untitled / root 確定前) は null
    - `RegisterPluginItem(file)`: 相対パスで `VerilogFile` / `VerilogHeaderFile` を生成し、中間 `Folder` を `EnsurePluginFolder` で作成して `PluginProject` の item tree に登録。`CodeDocument` は reflection で設定 (UI レスホストでは `FileCheckAsync` が動かないため。`CoreBridge.ParseEngine` / sv-tests ハーネスと同一手法)
    - `RebuildPluginItemTree()`: root が後から判明したときに全ファイルを再キーイング
    - `AddOrUpdateFile` から `RegisterPluginItem` を呼び、`RemoveFile` から `RemovePluginItem` で item tree も削除
    - `CreateVerilogFile` の `RelativePath` を URI → workspace 相対パスに修正 (同一フォルダ include 解決のため)
  - 修正 (`SystemVerilogLanguageServer/Server/LspHandler.cs`): root が確定/変更される 4 箇所で `project.RebuildPluginItemTree()` を呼ぶ (`LoadWorkspaceFiles` / `HandleDidChangeWorkspaceFolders` / `EnsureWorkspaceRootFromFile` / `EnsureWorkspaceRootFromKnownFiles`)
  - 回帰テスト新設 (`SystemVerilogLanguageServer.Tests/IncludeResolutionTests.cs`, 3 件):
    - `IncludeInSameFolder_Resolves` (同一フォルダの `.svh`)
    - `IncludeWithRelativePath_Resolves` (`../include/defs.svh` の相対パス)
    - `MissingInclude_StillReportsFileNotFound` (存在しない include は引き続きエラー = 何でも解決して黙らせていないことの確認)
    - **修正前は 2 件失敗 ("file not found" を検出)、修正後は 3 件合格** を stash で実証
  - 検証: `dotnet build SystemVerilogLanguageServer.csproj -clp:ErrorsOnly` 0 errors / `dotnet build RtlEditor2.Desktop.csproj -clp:ErrorsOnly` 0 errors / `dotnet test` **1105 合格 / 0 失敗** (1102 + 新規 3) / `dotnet publish` 更新 + `--selftest` 正常
  - コミット: SystemVerilogLanguageServer (本体) / メイン (submodule pointer + IncludeResolutionTests.cs + state.md)
  - Next: VS Code で Reload Window 後、`include` 行の "file not found" 波線が消えること / include 先のマクロが展開されること を確認
  - メモ: 検証用プローブ (`SystemVerilogLanguageServer.Tests/Debug*.cs`) は従来どおりコミットから除外 (作業ツリーに残置)

- 旧: **RTL Hierarchy が空の真の原因 = VS Code の URI 形式 (`file:///d%3A/...`) をサーバが解決できず 0 files** → 修正完了 (ビルド成功 0 errors、テスト 1101/1101 合格)
  - ユーザ提供の拡張ログで確定:
    - `[server] workspace roots: /d:/Document/RtlEditor2/.../mySample`
    - `[server] workspace: 0 SystemVerilog/Verilog files parsed`
  - 原因: VS Code は workspace folder を **`file:///d%3A/Document/...`** (ドライブレター小文字 + コロンを `%3A` にエスケープ) で送る。`new Uri(uri).LocalPath` はこれを **`/d:/Document/...`** (先頭スラッシュ付き・フォワードスラッシュ) に変換するが、Windows にそんなパスは存在しないため `ScanWorkspaceFiles` が 0 件、`rtl/hierarchy` が空を返し、ツリーが空になっていた
  - 過去の検証プローブ (`DebugRealRepoTreeTests` / `DebugSpawnServerTests`) は `new Uri(root).AbsoluteUri` で **`file:///D:/...`** を作っていたため、この不具合を再現できていなかった (検証方法の穴)
  - 修正 (`SystemVerilogLanguageServer/Server/LspHandler.cs` `UriToAbsolutePath`):
    - `%` を含む場合は `Uri.UnescapeDataString` でデコード
    - Windows では先頭の `/` (ドライブレター前) を除去、ドライブレターを大文字化、`/` → `\` に正規化
    - `file://` でない入力 (rootPath / 合成テスト ID) はそのまま返す早帰りに整理
  - 回帰テスト追加 (`WorkspaceHierarchyTests.LowerCasePercentEncodedDriveLetter_ListsTheWholeWorkspace`): 実際に VS Code が送る形式 `file:///<小文字ドライブ>%3A/...` を組み立てて initialize → `rtl/hierarchy` が `top.sv` を返すことを検証。**修正前は失敗 (Actual: [])、修正後は合格** を stash で実証
  - 検証: `dotnet test` → **1101 合格 / 0 失敗**
  - publish 更新: ユーザが VS Code を閉じてロック解除 → `dotnet publish ... -o SystemVerilogLanguageServer/publish` 成功。**publish 済みバイナリを stdio 起動し、VS Code と同一 URI (`file:///d%3A/...`) で実測** → `workspace roots: D:\Document\...\mySample` / `workspace: 1 files` / `tree: PartialAssign.sv` を返却 (修正前は `workspace roots: /d:/...` / `0 files` / 空)
  - コミット: SystemVerilogLanguageServer `e9d0d46` (UriToAbsolutePath 修正)、メイン `81c545a` (回帰テスト + state.md) / `885a4d2` (submodule pointer)
  - Next: VS Code で RTL Hierarchy に mySample 配下のフォルダ/ファイルが出ること、SV ファイル展開でインスタンス階層が出ることを確認
  - メモ: 検証用プローブ (`SystemVerilogLanguageServer.Tests/Debug*.cs`) はコミットから除外 (作業ツリーに残置)。`SystemVerilogLanguageServer/publish2` (検証用 publish) は削除済み
  - 教訓: 実クライアント (VS Code) と同じ URI 形式でテストしないと、パス変換の不具合を見逃す (`new Uri(path).AbsoluteUri` は `file:///D:/...` を作るため、VS Code の `file:///d%3A/...` を再現できなかった)

- 旧: VS Code 拡張の RTL Hierarchy が空 + documentSymbol で provider FAILED → 修正完了 (ビルド成功 0 errors、テスト 1099/1099 合格)
  - ユーザ報告: 拡張を実行しても RTL Hierarchy に何も表示されない。ログに `TypeError: Cannot read properties of undefined (reading 'line')` at `positionParams` ← `provideDocumentSymbols` (extension.js:288/328/544)
  - 原因1 (**documentSymbol のクラッシュ**): `provideDocumentSymbols(doc)` が `positionParams(doc)` を呼んでいたが、`positionParams(doc, pos, extra)` は第2引数 `pos` を必須とし `pos.line` を参照する。documentSymbol リクエストに position は無いため `pos === undefined` で TypeError → provider FAILED
    - 修正 (`vscode-extension/extension.js`): `textDocument/documentSymbol` には `{ textDocument: { uri } }` のみを送るよう変更 (positionParams を使わない)
  - 原因2 (**RTL Hierarchy が空のまま確定**): サーバ側は正常であることを publish バイナリを stdio 起動するプローブ (`DebugSpawnServerTests`) で実測確認 (initialize 691ms / rtl/hierarchy 14ms / フォルダ多数 + 1100 files)。空になるのは拡張側の初期化競合:
    - フォルダ未オープン (ファイル単体を開いた) 場合、`initialize` の `rootUri` が `null` になり、サーバは didOpen されたファイルからルートを推定する。しかし RTL Hierarchy ビューの初回描画 (`getChildren`) は拡張 activate 直後に走るため、didOpen 処理より先に `rtl/hierarchy` が届くと空リストが返る
    - 旧実装はその空の結果で `initialRescanDone = true` を立てていたため、以降リフレッシュされず永久に空
    - 修正 (`vscode-extension/extension.js`):
      - `inferRootFromOpenDocuments()` 新設。フォルダ未オープン時は開いている SV/V ファイルの親ディレクトリを `rootUri` / `workspaceFolders` として送信 (サーバが最初からワークスペースをスキャンできる)
      - `hierarchyProviderRef` を新設し、LSP `initialize` 成功時に `refreshIfEmpty()` を呼ぶ
      - `onDidOpenTextDocument` で SV/V を開いたときも `refreshIfEmpty()` を呼ぶ
    - 修正 (`vscode-extension/hierarchy.js`):
      - `initialRescanDone` は **ツリーが非空を返したときだけ** 立てるよう変更 (空応答で確定しない)
      - `refreshIfEmpty()` 新設 (未 populated のときだけ再取得。`setTimeout(0)` で遅延し、`ensureClient()` の promise チェーン内から同期発火してデッドロックするのを回避)
      - フォルダ未オープンで空だった場合の 2 秒後 1 回リトライ (`retryScheduled`)
      - `log` コールバックを受け取り、トップレベル取得結果 (ノード数 / rescan 有無) を OutputChannel に記録
  - 検証: `dotnet build SystemVerilogLanguageServer.csproj` 0 errors / `dotnet test` **1099 合格 / 0 失敗** / `dotnet publish` 更新 / publish バイナリを stdio 起動して initialize 691ms・rtl/hierarchy 14ms・フォルダ多数返却を再確認
  - Next: VS Code で Reload Window 後、(1) RTL Hierarchy にワークスペースのフォルダツリーと全ファイルが出る (2) フォルダ未オープン (ファイル単体) でも出る (3) Outline (documentSymbol) がエラーにならない ことを確認
  - メモ: `SystemVerilogLanguageServer.Tests/Debug*.cs` (検証用プローブ) はコミットから除外し作業ツリーに残置

### 旧: VS Code 拡張の RTL Hierarchy が「何も表示されない (No ... files in the workspace のまま)」→ 修正完了 (ビルド成功 0 errors、テスト 1099/1099 合格)
  - ユーザ報告: 前回修正後も何も表示されない。新規にファイルを開いても表示されない
  - **根本原因の特定方法**: 検証用プローブ (`DebugRealRepoTreeTests` / `DebugSpawnServerTests`、コミット除外) を作成。(1) インプロセスで実リポジトリに対し initialize + rtl/hierarchy を実行 → 正常 (ツリー 6608 バイト返却)、(2) **publish バイナリを stdio 経由で実際に起動** (拡張と同一手順) → `initialize` が `{"error":{"code":-32603,"message":"Internal error: Object reference not set to an instance of an object."}}` を返していた
  - 原因1 (**主因**): `initialize` 内の `LoadWorkspaceFiles` が、1000〜2200 件の .sv を**同期で全件読み込み＋パース**していた。その過程で例外 (NRE) が発生すると `initialize` 応答自体がエラーになり、拡張の `ensureClient` が reject → ツリーが永久に空。`--selftest` はルート未指定でこの経路を通らないため検出できなかった
  - 原因2: `CollectWorkspaceRoots` が `rootUri` と `workspaceFolders` の**同一フォルダを重複登録**していた (実測ログ `workspace roots: D:\Document\RtlEditor2, D:\Document\RtlEditor2`)。複数ルート扱いになりツリー構造も崩れる
  - 修正1 (`LspHandler.cs` `LoadWorkspaceFiles`): `ScanWorkspaceFiles` (一覧取得、軽い) のみ実行し、パースは **200 ファイル以下なら同期 / 超なら `Task.Run` でバックグラウンド** (`MaxEagerParseFiles = 200`)。initialize が即答するようになり 836ms に短縮
  - 修正2 (`LspHandler.cs` `CollectWorkspaceRoots` + `AddWorkspaceRoot` 新設): 正規化した絶対パスで**重複排除**して登録
  - 修正3 (`LspHandler.cs` `HandleInitialize`): `LoadWorkspaceFiles` を try/catch で包み、**ワークスペース準備の失敗で initialize を失敗させない** (セッションを確立し capabilities を返す)
  - 修正4 (`Program.cs`): リクエスト処理例外時に **フルスタックトレースを stderr に出力** (従来はクライアントにメッセージしか返らず原因不明だった)
  - 検証: 新 publish バイナリを stdio で起動 → `initialize` 成功 (836ms) / `rtl/hierarchy` 12ms / ノード多数返却 / `workspace roots: D:\Document\RtlEditor2` (重複解消) / `workspace: 1100 files, parsing in background`。`dotnet test` → **1099 合格 / 0 失敗** (重複ルート回帰テスト追加)
  - publish 更新: ユーザがロックを解除した後 `dotnet publish ... -o SystemVerilogLanguageServer/publish` が成功。**publish 済みバイナリを stdio で実測** → initialize 727ms 成功 / rtl/hierarchy 14ms / フォルダ多数返却 / ルート重複なし / `workspace: 1100 files, parsing in background`
  - Next: VS Code を起動し、RTL Hierarchy に全ファイル・フォルダが出ること / SV ファイルを展開するとインスタンス階層が出ること を確認

### 旧: VS Code 拡張の RTL Hierarchy が「何も表示されなくなった」→ 修正完了 (ビルド成功 0 errors、テスト 1096/1096 合格、publish 更新)
  - ユーザ報告: 前回修正後、RTL Hierarchy に何も表示されなくなった
  - 原因1 (**主因・性能**): 前回追加した `EnsureWorkspaceRootFromFile` が didOpen 時に `ScanWorkspaceFiles` + `ParseFiles` で**ワークスペース全体を同期スキャン＋全件パース**していた。このリポジトリは `verilog_sample/sv_tests` に 1000 件以上の .sv を持つため、`rtl/hierarchy` 要求が返るまで分単位でブロック → タイムアウトしてツリーが空に。`RescanWorkspaceFiles` も同様に全件パースしていた
  - 原因2 (例外安全性): `BuildDirectoryNodes` が `Directory.EnumerateDirectories/EnumerateFiles` (遅延評価) を `try` 内で受けて `foreach` を `try` 外で回していた。列挙中に `UnauthorizedAccessException` 等が出ると `rtl/hierarchy` 全体がエラーになりツリーが空に
  - 修正1 (`LspHandler.cs` `EnsureWorkspaceRootFromFile` / `EnsureWorkspaceRootFromKnownFiles`): ルート推定のみ行い、**スキャン/パースを行わない**ように変更。ツリーはディスク列挙から作れるため不要
  - 修正2 (`LspHandler.cs` `RescanWorkspaceFiles`): 全件 `ParseFiles` をやめ、`ScanWorkspaceFiles` (ファイル一覧の更新) のみに。新規ファイルは展開時に遅延パース
  - 修正3 (`LspHandler.cs` `TryLoadFileFromDisk` 新設): ファイル展開時に、未パースならディスクから読んで `ForceBuild` して返す遅延ロード。`rtl/hierarchy` のファイル展開経路をこれ経由に変更
  - 修正4 (`LspHandler.cs` `BuildDirectoryNodes`): 列挙結果を `ToList()` で `try` 内に実体化 (遅延評価の例外漏れ防止)。未パースでも SV 拡張子なら `HasChildren=true` にして展開可能にする
  - 修正5 (`LspHandler.cs` `HandleHierarchy`): ノード構築全体を `try/catch (IOException / UnauthorizedAccessException)` で保護し、1 ディレクトリの失敗でツリー全体が空にならないように
  - テスト追加 (`WorkspaceHierarchyTests`): `TopLevel_IsFast_EvenWithManySourceFiles` (300 ファイルでもトップレベルが 3 秒以内) / `ExpandingFile_LoadsAndParsesItLazily` (未オープンファイルの展開でインスタンス階層が出る)。`dotnet test` → **1096 合格 / 0 失敗**
  - 検証: `dotnet SystemVerilogLanguageServer/publish/SystemVerilogLanguageServer.dll --selftest` 正常
  - Next: VS Code で Reload Window 後、RTL Hierarchy に全ファイル・フォルダが出ること、SV ファイルを展開するとインスタンス階層が出ること、操作が軽快であることを確認

### 旧: VS Code 拡張の RTL Hierarchy が「最初に開いたファイルしか表示されない」→ 第2次修正完了 (ビルド成功 0 errors、テスト 1094/1094 合格、publish 更新)
  - ユーザ再報告: 単一ファイルとその下層インスタンスしか表示されない
  - 追加原因1 (**最重要**): 拡張が `dotnet run` フォールバックで `bin/Debug` のサーバを起動していた。`vscode-extension/` 配下には `SystemVerilogLanguageServer/publish` が無いため publish 候補が全て不一致 → `dotnet run --project` にフォールバック。さらに稼働中サーバが `bin/Debug` と `obj/Debug` の DLL をロックして**リビルドが静かに失敗**し、古いバイナリが動き続けていた (ビルドログが `MSB3027/MSB3021 ... locked by SystemVerilogLanguageServer (29036)` で実証)
  - 追加原因2: ツリーが `project.Files` (= サーバが読み込んだ **SV ファイルのみ**) から構築されていた。ユーザ要望は「RtlEditor の NavigateView の内容をそのまま表示」= **全ファイル・全フォルダ**
  - 修正1 (拡張 `extension.js` `resolveServerCommand`): publish 候補に `../SystemVerilogLanguageServer/publish/...` (リポジトリ兄弟フォルダ) を追加し、`dotnet run` フォールバックより publish を優先 (stale な bin/Debug を掴まないように)
  - 修正2 (拡張 `extension.js` `initialize`): 全ワークスペースフォルダを `workspaceFolders` として送信 (`workspaceFolderParams` / `workspaceRootUri` helper)、`onDidChangeWorkspaceFolders` で `workspace/didChangeWorkspaceFolders` 送信
  - 修正3 (拡張 `hierarchy.js`): フォルダ未オープン時は初回トップレベル取得で `rescan: true` を付与 (`initialRescanDone` フラグ)
  - 修正4 (サーバ `LspHandler.cs`): `BuildFolderNodes` を **ディスク走査ベース**に全面書き換え。`BuildDirectoryNodes` が実ディレクトリの全サブフォルダ + 全ファイルを列挙 (NavigateView 相当)。`obj`/`bin`/`publish`/`node_modules`/`.git`/`.svn`/`.hg` は除外。単一ルートなら中身を直下に、複数ルートなら各ルートをフォルダノードに。SV ファイルでパース済みのものだけ `HasChildren=true` (インスタンス階層を展開可)、それ以外は leaf
  - 修正5 (サーバ): `HandleDidChangeWorkspaceFolders` 新設、`EnsureWorkspaceRootFromFile` (didOpen 時) / `EnsureWorkspaceRootFromKnownFiles` (hierarchy/rescan 時の自己修復) / `FindProjectRoot` (`.git`/`.svn`/`.hg`/`*.sln`/`*.slnx`/`*.code-workspace`/`*.csproj`/`*.f` を最大 8 階層上まで探索)、`RescanWorkspaceFiles` もルート未確定時に推定を試行
  - 修正6 (サーバ): `PathToUri` の `UriFormatException` を try/catch でフォールバック (スキャンが 1 エントリで落ちない)
  - テスト: `WorkspaceHierarchyTests` を新仕様に更新 + 2 件追加 (`TopLevel_ListsEveryFileAndFolder_NotOnlySystemVerilog` / `TopLevel_InfersWorkspaceRootFromOpenedFile_WhenNoFolderWasOpened`)。`dotnet test` → **1094 合格 / 0 失敗**
  - 注意: 稼働中 LSP サーバが `bin/Debug` / `obj/Debug` / `obj/Release` の DLL をロックするため、ビルド/テストは `-p:BaseOutputPath=obj/tmpbuild/`、publish は `-p:BaseOutputPath=obj/tmppublish/` で回避。ロックで失敗したら再実行すると成功する
  - Next: VS Code で **Reload Window** (または拡張ホスト再起動) → RTL Hierarchy に workspace の全ファイル・フォルダが出る / SV ファイルだけインスタンス展開できる / フォルダ追加削除に追従する ことを確認
  - ユーザ報告: vscode extension で最初に開いたファイルしか RTL Hierarchy ビューに出ない。workspace の全ファイル・フォルダを表示したい (RtlEditor の NavigateView 相当)
  - 原因: `initialize` の `rootUri` / `workspaceFolders` が空のまま (VS Code でフォルダを開かずファイル単体を開いた場合) だとサーバの `_workspaceRoots` が空になり、`LoadWorkspaceFiles` のワークスペーススキャンが一切走らない。結果 `BuildFolderNodes` は `project.Files` にある「開いたファイル」だけを列挙していた (サーバ側のフォルダツリー機構自体は既に完成しており、既存の `WorkspaceHierarchyTests` 9 件は全合格 = ロジックは正常)
  - 修正1 (拡張 `extension.js`): `workspaceFolderParams()` / `workspaceRootUri()` helper を新設し、`initialize` に **全ワークスペースフォルダ**を `workspaceFolders` として送信 (`rootUri` は先頭フォルダ)。従来は `workspaceFolders[0]` のみを `rootUri` に渡していた
  - 修正2 (拡張 `extension.js`): `workspace.onDidChangeWorkspaceFolders` を購読し、`workspace/didChangeWorkspaceFolders` を送信 + `refresh()`
  - 修正3 (サーバ `LspHandler.cs`): `HandleDidChangeWorkspaceFolders` を新設。added を `_workspaceRoots` / `project.WorkspaceRoots` に追加、removed を削除して `RescanWorkspaceFiles`
  - 修正4 (サーバ `LspHandler.cs`): `EnsureWorkspaceRootFromFile` を新設し `HandleDidOpen` から呼ぶ。`_workspaceRoots` が空 (= フォルダ未オープン) のとき、開いたファイルのディレクトリから `FindProjectRoot` でプロジェクトルート (`.git` / `.svn` / `.hg` / `*.sln` / `*.slnx` / `*.code-workspace` / `*.csproj` / `*.f`、最大 8 階層上まで) を推定し、`ScanWorkspaceFiles` + `ParseFiles` で全ファイルを取り込む。ファイルが実在しない (untitled バッファ) 場合は何もしない
  - 修正5 (サーバ `LspHandler.cs`): `PathToUri` が相対パスで `UriFormatException` を投げていたのを try/catch で raw 文字列 fallback に変更 (スキャンが 1 エントリで落ちないように)
  - 検証: `SystemVerilogLanguageServer.Tests` に回帰テスト 2 件追加 (`TopLevel_InfersWorkspaceRootFromOpenedFile_WhenNoFolderWasOpened` / `DidChangeWorkspaceFolders_AddsTheNewRootToTheTree`)。`dotnet test` → **1093 合格 / 0 失敗**。`dotnet build RtlEditor2.Desktop.csproj` → 0 errors (797 warnings は既存)
  - 注意: VS Code が起動中の LSP サーバ (PID 29036) が `bin/Debug/net10.0` の DLL をロックするため、ビルド/テストは `-p:BaseOutputPath=obj/tmpbuild/` で回避した
  - Next: VS Code で Reload Window 後、(1) フォルダを開いた状態で RTL Hierarchy に workspace 全体のフォルダツリー + 未オープンファイルが出る (2) ファイル単体を開いただけでもプロジェクトルートが推定され全体が出る (3) フォルダ追加/削除でツリーが追従する ことを確認

## 進行中タスク

- VS Code 拡張の RTL Hierarchy で開いているファイルだけでなくワークスペース全体を表示 → 実装完了 (ビルド成功 0 errors、テスト 1091/1091 合格、publish 更新、コミット済み)
  - ユーザ要求: vscode 拡張機能で RTL tree 表示を workspace 全体にしたい (開いたファイルだけではなく)
  - 症状の根本原因 (コード確認 + 再現テストで特定):
    - `HandleDidClose` が `project.RemoveFile(uri)` でプロジェクトからファイルを削除していた → タブを閉じるたびにツリーからファイルが消え「開いているファイルだけ」になっていた (これが主因)
    - トップレベル (`BuildWorkspaceNodes`) が**フラットなファイル一覧**で、ワークスペースのフォルダ構造を表現していなかった
    - `didClose` 時に unsaved の編集内容がそのまま残る (ディスクと乖離する) 問題も併せて存在
  - サーバ側修正 (`SystemVerilogLanguageServer` サブモジュール `2b1ffc8`):
    - `RtlHierarchy.cs`: `HierarchyNodeKind.Folder` ("folder") と `HierarchyNode.FolderPath` を追加
    - `LspHandler.HandleHierarchy`: `folderPath` パラメータでフォルダ展開、`{ "rescan": true }` でワークスペース再スキャン
    - `BuildWorkspaceNodes` → `BuildFolderNodes(project, "")` の薄いラッパに変更。`BuildFolderNodes` はフォルダ (`SortedSet` で名前順) → ファイル (名前順) の順で返し、`HasChildren` は `nonEmptyFolders` (そのフォルダ配下にファイルが存在するか) で決定
    - `AddChildFolder`: `folderPath` 配下でないファイルは寄与しない (prefix 判定)。`remainder` の最初の `/` までが子フォルダ名。※ 初回実装は祖先を辿るだけだったため `src/tb` 展開時に `src/rtl` のファイルが `src` というゴーストフォルダを作るバグがあり、prefix 判定方式に修正
    - `ScanWorkspaceFiles`: 走査を `LoadWorkspaceFiles` から分離し、追加/変更ファイルのリストを返す。`IsInSkippedDirectory` を新設し **任意の深さ**の `obj`/`bin`/`publish`/`node_modules`/`.git`/`.svn`/`.hg` を除外 (従来は親ディレクトリ名のみ判定のため `build/obj/x.sv` を拾っていた)
    - `RescanWorkspaceFiles`: `ScanWorkspaceFiles` + 変更分のみ `ParseFiles` (全再パースしない)
    - `PruneDeletedWorkspaceFiles` / `IsUnderWorkspaceRoot`: ディスクから消えたファイルをツリーから除去 (オープン中 / ワークスペース外 / パス未設定は対象外)
    - `HandleDidClose`: `_openUris` から外した上で **プロジェクトから削除しない**。ディスクから再読込して `ForceBuild` (unsaved 編集を破棄してディスク内容に戻す)。ファイルが存在しない場合のみ `RemoveFile`
    - `HandleDidOpen`: `_openUris` に登録 (rescan 時の上書き防止)
    - `InMemoryProject.AddOrUpdateFileIfChanged` / `InMemoryFile.IsBuilt`: 内容不変なら既存インスタンスを再利用 (refresh のたびに全ファイル再パースするのを回避)
    - `ParseWorkspaceFiles` の 2 パス処理を `ParseFiles` helper に抽出 (rescan と共用)
  - 拡張側修正 (`vscode-extension`):
    - `hierarchy.js`: `HierarchyItem.folderPath` 追加。`getTreeItem` に `folder` 分岐 (`ThemeIcon.Folder`、`contextValue='rtlFolder'`)。`getChildren` で `folder` は `{ folderPath }` を投げる。トップレベルは `pendingRescan` 時のみ `rescan: true` を付与 (`refresh()` で立てる)。`refreshTree()` を新設 (ディスク走査なしの再描画)。未使用の `path` require を削除。ヘッダコメントを「トップレベル = ワークスペース全体」に更新
    - `extension.js`: `didSave` は `refreshTree()` (ディスク走査不要)。`createFileSystemWatcher('**/*.{sv,svh,v,vh}')` の `onDidCreate` / `onDidDelete` と `workspace.onDidRenameFiles` で `refresh()` (ワークスペース再スキャン)
    - `README.md`: RTL Hierarchy 節を「トップレベルはワークスペース全体 (フォルダツリー、未オープンファイルも instance 展開可)」「build output / VCS ディレクトリは skip」「リフレッシュは保存時=再描画 / ファイル増減時=再スキャン / 更新アイコン=強制再スキャン」に更新
  - 検証:
    - 再現テスト (一時ファイル `DebugWorkspaceHierarchyTests.cs`、コミット除外) で修正前は「開いたファイルのみ」だったことを確認 → 修正後は root に `src` フォルダ + `top.sv`、`src` 配下に `rtl`/`tb`、`src/rtl` 配下にファイル、`build/obj/generated.sv` は非表示、一度も開いていない `mid.sv` の instance (`u_leaf`) も展開できることを確認
    - 回帰テスト新設 `SystemVerilogLanguageServer.Tests/WorkspaceHierarchyTests.cs` (9 件): 未オープンでのワークスペース一覧 / フォルダ展開 (祖先フォルダのゴーストが無いこと) / build output 非表示 / 未オープンファイルの instance ツリー / rescan で新規ファイル取得 / rescan で削除ファイル除去 / didClose でツリーに残る / didClose でディスク削除済みなら消える
    - `dotnet build SystemVerilogLanguageServer.csproj` 0 errors / `dotnet build RtlEditor2.Desktop/RtlEditor2.Desktop.csproj` 0 errors (797 warnings は既存)
    - `dotnet test SystemVerilogLanguageServer.Tests.csproj` → **1091 合格 / 0 失敗** (regression なし)
    - `dotnet publish SystemVerilogLanguageServer.csproj -c Release -o SystemVerilogLanguageServer/publish` で publish 更新済み
  - コミット: SystemVerilogLanguageServer `2b1ffc8`、メイン `97d067d` (vscode-extension 3 ファイル + WorkspaceHierarchyTests.cs + submodule pointer)
  - Next: VS Code 上で (1) RTL Hierarchy のトップレベルにワークスペースのフォルダツリーと全 .sv ファイルが出る (開いていないファイルも含む) (2) フォルダを展開して配下のファイルが出る (3) 未オープンファイルを展開すると instance 階層が出る (4) ファイルを新規作成/削除すると自動でツリーが更新される (5) タブを閉じてもツリーからファイルが消えない (6) リフレッシュアイコンで強制再スキャンされる ことを確認
  - メモ: `SystemVerilogLanguageServer.Tests/DebugWorkspaceHierarchyTests.cs` (検証用プローブ) と `DebugStructParamMemberTests.cs` はコミットから除外し作業ツリーに残置。`CodeEditor2` (modified) / `CodeEditor2VerilogPlugin` (modified content) は本タスク外のユーザ変更のため除外

- 初期化子なし struct 型 parameter (`parameter STRUCT_BUS aaa;`) の `aaa.AA` が "unfound object" → 修正完了 (ビルド成功 0 errors、sv-tests 1028/1028 合格、コミット済み)
  - ユーザ報告:
    ```systemverilog
    module TEST_RTL();
    typedef struct packed{ logic [7:0] AA; logic [7:0] BB; } STRUCT_BUS;
    parameter STRUCT_BUS aaa;
    wire [7:0] test_wire = aaa.AA;   // ← AA でエラー
    endmodule
    ```
  - 再現結果 (`SystemVerilogLanguageServer.Tests/DebugStructParamMemberTests.cs` を一時追加 → 検証後に削除):
    | ケース | 診断 |
    |---|---|
    | `parameter STRUCT_BUS aaa;` (初期化子なし) | **Error "unfound object"** + Warning "Size mismatch 8 <-" |
    | `parameter STRUCT_BUS aaa = '{8'h1, 8'h2};` | エラーなし (既存修正 (9df0219) で対応済み) |
    | `localparam STRUCT_BUS aaa;` | **Error "unfound object"** |
    | unpacked struct (`typedef struct { ... }`) + 初期化子なし | **Error "unfound object"** |
  - 根本原因 (`Verilog/DataObjects/Constants/Constants.cs` の `ParseCreateDeclaration`): `param_assignment ::= parameter_identifier { unpacked_dimension } [ = constant_param_expression ]` は初期化子が **optional** だが、実装は `if (word.Text != "=") break;` で **`=` が無いと名前空間への登録処理に到達せずにループを抜けていた**。そのため初期化子なしの parameter は `NamedElements` に一切登録されず、`aaa` 参照自体が解決できず `aaa.AA` が "unfound object" になっていた (初期化子付きは既存の `Constants.NamedElements` override で解決していた)
  - 修正1 (`Constants.ParseCreateDeclaration`): `bool hasInitializer = word.Text == "=";` を導入し、初期化子なしの場合も登録処理まで到達するよう変更 (`!= "="` の即 break を廃止)。式解析部分は `!hasInitializer` / `= '{...}` (assignment pattern) / 通常式 の3分岐に整理。`if (expression == null) break;` は `if (hasInitializer && expression == null) break;` に変更。「should be constant」/ specparam 参照チェックは `expression != null` のときのみ実行
  - 修正2 (`Constants.BitWidth`): `Expression.BitWidth` を無条件参照しており初期化子なしで NullReferenceException になるため `Expression != null ? Expression.BitWidth : DataType?.BitWidth` に変更 (宣言型の幅にフォールバック)
  - 修正3 (`Constants.AppendLabel`): `" = "` の出力も `Expression != null` の内側に移動 (初期化子なしで " = " が宙に浮かないように)
  - 検証:
    - `parameter STRUCT_BUS aaa;` + `aaa.AA` → Error 0 (Notice "unused" のみ = `test_wire` が読まれていない妥当な notice)
    - 初期化子付き / localparam 初期化子なし / unpacked struct 初期化子なし → すべて Error 0
    - `parameter STRUCT_BUS a, b;` (複数宣言 + 初期化子なし) → `a.AA` / `b.BB` とも Error 0
    - 負例: 存在しないメンバー `aaa.ZZ` → "unfound object" を引き続き報告 / 未定義型 `parameter STRUCT_BUS aaa;` (typedef 無し) → "; expected" を引き続き報告 (正しい挙動を維持)
    - `dotnet build CodeEditor2VerilogPlugin.csproj -clp:ErrorsOnly` 0 errors / `dotnet build RtlEditor2.Desktop.csproj -clp:ErrorsOnly` 0 errors
    - sv-tests 全体 (`--filter FullyQualifiedName~ParseSvTestFile`) **1028 合格 / 0 失敗** (regression なし)
  - コミット: CodeEditor2VerilogPlugin `b23be12` "Register parameters declared without an initializer - fixes aaa.AA unfound object"、メイン `5562eca` (submodule pointer 更新)
  - Next: エディタ上で初期化子なし struct 型 parameter の `aaa.AA` にエラー波線が出ないこと、hover / autocomplete (`aaa.` 直後) でメンバー候補が出ることの確認
  - メモ: `SystemVerilogLanguageServer.Tests/DebugStructParamMemberTests.cs` は検証用のためコミットから除外 (作業ツリーに残置)。サブモジュール内の `Data/SimulationSetup.cs` / `Data/VerilogRelatedFileReference.cs` / `Tool/ParseHierarchy.cs` / `Verilog/Items/*.cs` / `Verilog/ParsedDocument.cs` と `CodeEditor2` サブモジュールの変更は本タスク外のため除外
=======

- struct 型 parameter の内部要素を参照できない問題 → 修正完了 (ビルド成功 0 errors、テスト 1082/1082 合格、コミット済み)
  - ユーザ報告: struct 型の parameter の内部要素を参照できない (例: `parameter s_t P = '{...}; assign x = P.a;` で `P.a` が "unfound object")
  - 根本原因 (`Verilog/DataObjects/Constants/Constants.cs`): `Constants` (parameter/localparam/specparam) が `NamedElements` を override しておらず、基底 `DataObject.NamedElements` (常に空) を継承していた。`NameReference.searchElement` は `p.member` の member を `constants.NamedElements` から解決するため、struct/union/user-defined 型 parameter のメンバー参照が常に "unfound object" になっていた。`Struct` / `UserDefinedVariable` は DataType から `NamedElements` を遅延構築しているが `Constants` は未対応だった
  - 修正: `Constants` に `NamedElements` override を追加。`DataType.AppendChiledNamedElements(namedElements)` で宣言型の子要素 (struct メンバー等) を遅延構築 (UserDefinedVariable / Struct と同一パターン)
  - 検証 (DebugStructParamTests.cs を一時追加 → 検証後に削除):
    - `typedef struct packed {...} s_t; parameter s_t P = '{...}; assign x = P.a;` → Error 0 (Notice "unused" のみ)
    - `localparam s_t P = '{...}; assign x = P.b;` → Error 0
    - inline struct parameter (`parameter struct packed {...} P = '{...}; assign x = P.a;`) → Error 0
    - 負例 `assign x = P.zzz;` (存在しないメンバー) → "unfound object" を引き続き報告 (正しい挙動を維持)
  - 検証: `dotnet build CodeEditor2VerilogPlugin.csproj` 0 errors / `dotnet build RtlEditor2.Desktop.csproj` 0 errors / sv-tests 全体 (`--filter FullyQualifiedName~ParseSvTestFile`) **1028 合格 / 0 失敗** / テスト全体 **1082 合格 / 0 失敗** (regression なし)
  - コミット: CodeEditor2VerilogPlugin `9df0219` "Resolve struct-typed parameter member access (p.member)"
  - Next: エディタ上で struct 型 parameter の `P.a` 参照にエラー波線が出ないこと、autocomplete (`P.` 直後) でメンバー候補が出ることの確認

- PartialAssign.sv (`wire [3:0] aaa; assign aaa[0]..aaa[3]`) で偽の "multiple continuous assignments" エラー → 修正完了 (ビルド成功 0 errors、sv-tests 1028/1028 合格、コミット済み)
  - ユーザ報告: `CodeEditor2VerilogPlugin/verilog_sample/mySample/PartialAssign.sv` でエラーが検出される。正しくはエラーにならないはず
  - 再現結果: `[Error] 'aaa' has multiple continuous assignments` が `aaa[1]` / `aaa[2]` / `aaa[3]` の3箇所 (index=90/112/134)
  - 根本原因 (`Verilog/Items/ContinuousAssign.cs` の `checkContinuousAssignmentConflict`): 同一 DataObject への **2回目以降の連続代入をビット範囲を考慮せず無条件にエラー**にしていた。`dataObject.ContinuousAssigned` (bool) だけで判定していたため、互いに素なビット選択 (`assign aaa[0]` と `assign aaa[1]`) でも違反扱い。IEEE 1800-2017 6.5 の制約は「同じビットを複数回連続代入する」場合のみ違反
  - 修正1 (`Verilog/DataObjects/Arrays/ArraysBoolMap.cs`):
    - `Assert(List<RangeExpression>)` の範囲計算部を `public bool TryResolveRange(List<RangeExpression>, out long start, out long last)` に抽出 (range 未指定ならマップ全体、index が定数に解決できなければ false)。`Assert` はこれを使って従来挙動を維持
    - `public bool AssertWithOverlapCheck(long start, long last)` を新設: 既存 mapRange と重なるかを返してから範囲を追加 (連続代入の多重ドライブ判定用)
  - 修正2 (`Verilog/DataObjects/DataObject.cs`): `public ArraysBoolMap? ContinuousAssignedMap = null;` を新設。`AssignedMap` は undriven notice 判定用 (`AssertAssigned` で全ビット選択を記録) のため **兼用できない**。連続代入されたビットだけを別マップで記録する (初回連続代入時に `AssignedMap.Clone()` で同じ次元構成の空マップを遅延生成)
  - 修正3 (`Verilog/Items/ContinuousAssign.cs`):
    - `isContinuousAssignmentOverlapped(netLValue, dataObject)` を新設: `DataObjectReference.RangesFromOriginal` を `ContinuousAssignedMap.TryResolveRange` で範囲化し、`AssertWithOverlapCheck` で重複判定。解決不能 / `AssignedMap == null` の場合は従来どおり `ContinuousAssigned` にフォールバック
    - `markContinuousAssignedRange(netLValue, dataObject)` を新設 (procedural 混在エラー経路でも範囲を記録し、後続の重複報告を防ぐ)
    - `ProceduralAssigned` の判定は従来どおり (procedural と continuous の混在は引き続きエラー)
  - 検証 (DebugPartialAssignTests.cs を一時追加 → 検証後に削除):
    - `PartialAssign.sv` → Error 0 (Notice "unused" のみ、これは別件)
    - 正例: `assign aaa[0]` / `assign aaa[1..3]` / `assign aaa[3:0]` + `assign aaa[7:4]` (互いに素な part-select) → Error 0
    - 負例 (引き続きエラー): `assign v = 12; assign v = 13;` (同一オブジェクト全体) / `assign aaa[0]` × 2 (同一ビット) / `assign aaa[3:0]` + `assign aaa[5:2]` (part-select 重複) / `assign aaa` + `assign aaa[0]` (全体の後のビット) → 各1件 Error
    - `dotnet build CodeEditor2VerilogPlugin.csproj` → 0 errors / `dotnet build RtlEditor2.Desktop.csproj` → 0 errors
    - sv-tests 全体 (`--filter FullyQualifiedName~ParseSvTestFile`) → **1028 合格 / 0 失敗** (regression なし、`6.5--variable_multiple_assignments` は引き続き reject)
  - コミット: CodeEditor2VerilogPlugin `0b8b01e` "Fix false 'multiple continuous assignments' on disjoint bit-selects"
  - Next: エディタ上で PartialAssign.sv を開いてエラー波線が出ないことの確認

- PartialAssign.sv の `unused` notice (AssignedMap へのビット範囲反映) の確認 + bit-select 代入の AssignedReferences 非対称バグ修正 → 確認・修正完了 (ビルド成功 0 errors、sv-tests 1028/1028 合格、コミット済み)
  - ユーザ要求: 前項の「`unused` notice は連続代入のビット範囲を AssignedMap に反映していない可能性」を確認する
  - 判定ロジック (`Verilog/BuildingBlocks/BuildingBlock.cs` の `CheckVariablesUseAndDriven`): `Net` / `ValueVariable` について `AssignedMap?.IsFullMapped() != true` なら "undriven"、`UsedReferences.Count == 0` なら "unused" notice
  - 検証 (DebugPartialAssignTests.cs を一時追加 → 検証後に削除。ParsedDocument の Messages と各 DataObject の AssignedMap / UsedReferences / AssignedReferences を出力):
    | ケース | AssignedMap | undriven | unused |
    |---|---|---|---|
    | PartialAssign.sv (`aaa[0]`〜`aaa[3]`) | **True** | なし | あり |
    | `assign aaa[0]` のみ (4bit) | False | あり | あり |
    | `assign aaa[0..3]` (全ビット) | True | なし | あり |
    | `assign aaa = 4'b0` | True | なし | あり |
    | `assign aaa[3:0]` (8bit の下4bitのみ) | False | あり | あり |
    | `aaa[3:0]` + `aaa[7:4]` | True | なし | あり |
  - **結論1 (AssignedMap は正しい)**: 連続代入のビット範囲は `AssignedReference.AssertAssigned()` → `OrigainalDataObject.AssignedMap.Assert(RangesFromOriginal)` 経由で `AssignedMap` に正しく反映されている。PartialAssign.sv で `undriven` が出ないこと、8bit 中 4bit のみ代入すると `undriven` が出ることがその証拠。**前項の懸念は該当しない (実装は既に正しい)**
  - **結論2 (`unused` は本件固有ではない)**: `unused` は「`aaa` が一度も読まれていない」ことによる妥当な notice で、全体代入 (`assign aaa = 4'b0`) でも同様に出る。バグではない
  - **発見した別バグ (非対称) と修正**: `Verilog/Expressions/DataObjectReference.cs` の参照登録が非対称だった
    - 読み出し: `originalObject.UsedReferences.Add(val.Reference)` は `partial` (bit/part-select) でも記録
    - 代入: `if (!partial) originalObject.AssignedReferences.Add(val.Reference)` と **partial を除外** → `assign aaa[0] = 1'b1` が `AssignedReferences` に入らない (`Assigned=0` になっていた)
    - 影響: bit-select / part-select への代入箇所が右クリックの assigned 参照ジャンプ / LSP references に出ない
    - 修正: `partial` ガードを削除し、bit/part-select への代入も `AssignedReferences` に記録するよう変更 (経緯コメント付き)
    - 検証: PartialAssign.sv の `aaa` で `Assigned` が 0 → **8** (4bit × 2パス parse) に。`aaa[3:0]+aaa[7:4]` で 4、`aaa[3:0]` のみで 2、`assign aaa = 4'b0` で 2 (全体参照は partial=false)
  - 検証: `dotnet build CodeEditor2VerilogPlugin.csproj` 0 errors / `dotnet build RtlEditor2.Desktop.csproj` 0 errors / sv-tests 全体 (`--filter FullyQualifiedName~ParseSvTestFile`) **1028 合格 / 0 失敗** (regression なし)
  - コミット: CodeEditor2VerilogPlugin `bda05a2` "Record AssignedReferences for bit-select / part-select assignments"
  - Next: エディタ上で `assign aaa[0] = 1'b1;` の `aaa[0]` を右クリック → assigned 参照ジャンプで代入箇所が列挙されることの確認

- struct の部分代入で `undriven` アラート (notice) が出るか確認 → 確認完了 (コード変更なし、想定どおり動作)
  - ユーザ質問: struct の assign が一部しか assign されていない場合にはアラートが出ますか?
  - 判定ロジック (`Verilog/BuildingBlocks/BuildingBlock.cs` の `CheckVariablesUseAndDriven`): `DataObject.AssignedMap?.IsFullMapped() != true` なら `undriven` notice
  - struct member 代入時の親 AssignedMap 更新 (`Verilog/Expressions/DataObjectReference.cs` の `AssertAssigned`): `StructParentObject` (親 struct 変数) + `StructMemberName` を保持し、struct 定義からメンバーのビットオフセットを計算して `StructParentObject.AssignedMap.Assert(offset, offset + width - 1)` を実行。bit-select / part-select 指定時はその範囲のみ assert。逆に選択が無ければメンバー全体
  - 実測 (`typedef struct packed { logic [3:0] memb_a; logic [3:0] memb_b; } s_t;`、DebugStructAssignTests.cs を一時追加 → 検証後に削除):
    | ケース | 代入内容 | AssignedMap | undriven |
    |---|---|---|---|
    | A | `assign s.memb_a = 4'h1;` (memb_a のみ) | **False** | **あり** |
    | B | memb_a + memb_b 両方 | True | なし |
    | C | `assign s = '{...};` (struct 全体) | True | なし |
    | D | `assign s.memb_a[0] = 1'b1;` (メンバー内の 1bit のみ) | **False** | **あり** |
    | E | `always_comb s.memb_a = 4'h1;` (手続き・部分) | **False** | **あり** |
    | F | unpacked struct で memb_a のみ | **False** | **あり** |
    | G | 代入なし (基準) | False | あり |
  - **結論: 一部メンバーだけでは `undriven` notice (警告) が出る。全メンバー (または struct 全体) を代入すると出ない。実装は想定どおり正しく動作している** (コード変更なし)
  - 補足: 部分代入では `used` 側が 2 (`s` と `s.memb_a` の 2 参照) になるが `assigned` 側は 0 のまま。struct member への代入参照は親 struct の `UsedReferences` に寄せられており (「unused」誤報を避けるための既存実装)、メンバー自身の `AssignedReferences` には記録されていない。assigned 参照ジャンプでメンバー代入箇所を出したい場合は別途対応が必要 (現状の要望外)
  - Next: 特になし (確認のみ)

- struct への assignment pattern 代入で要素が足りない場合に warning が出るか確認 → 確認完了 (コード変更なし)
  - ユーザ質問: struct に assignment pattern を使って代入する際、要素が足りないと warning が出ますか?
  - 実装 (`Verilog/DataObjects/AssignmentPattern.cs` の `CheckPattern` / `addPatternError`):
    - positional pattern (`'{a, b}`): `structWithoutKey.Expressions.Count != structType.Members.Count` で不一致を検出 (repetition `'{N{...}}` を含む場合は要素数不定のため除外)
    - keyed pattern (`'{memb_a: x, ...}`): `checkStructurePatternKeys` でキーが構造体メンバーかを検証。**キーの個数 (＝要素数) そのものは検証していない**
    - `addPatternError` は `Reference.AddError(message)` → **Warning ではなく Error**
  - 実測 (DebugStructPatternTests.cs を一時追加 → 検証後に削除):
    | ケース | 内容 | 診断 |
    |---|---|---|
    | 1 | `s_t s = '{4'h1};` (2 メンバーに 1 要素・宣言初期化) | **Error** "assignment pattern element count (1) does not match the structure member count (2)" |
    | 2 | `assign s = '{4'h1};` (連続代入) | **Error** 同上 |
    | 3 | `s = '{4'h1};` (blocking 代入) | **Error** 同上 |
    | 4 | `s = '{memb_a: 4'h1};` (keyed で memb_b 欠落) | **診断なし** (キー検証のみで個数未検査) |
    | 5 | `s = '{memb_a: 4'h1, memb_b: 4'h2};` (keyed 全指定) | 診断なし (正しい) |
    | 6 | `s = '{memb_a: 4'h1, default: 4'h0};` (keyed + default) | 診断なし (正しい) |
    | 7 | `s = '{memb_a: 4'h1, memb_x: 4'h2};` (未定義キー) | **Error** "'memb_x' is not a member of the structure type" |
    | 8 | `s = '{4'h1, 4'h2, 4'h3};` (要素過多) | **Error** 要素数不一致 |
    | 9 | ネスト struct の内側で要素不足 `out_t o = '{'{2'b00}, 2'b00};` (in_t に 2 要素必要) | **診断なし** (入れ子 pattern は lhs=null で parse されるため未検証) |
    | 10 | `s = '{2{4'h0}};` (repetition) | 診断なし (要素数不定として除外、正しい) |
    | 11 | typedef なし raw struct (`struct packed {...} s = '{4'h1};`) | **Error** 要素数不一致 |
  - **結論1: positional pattern で要素が足りない場合は Error (warning ではない) が出る。** 宣言初期化 / 連続代入 / 手続き代入 / typedef なし raw struct すべてで機能
  - **結論2 (未検査のケースが 2 つある)**:
    - keyed pattern でメンバー指定が一部欠けていても **エラーにならない** (キーが正しければ個数は未検査。`default` キーとの区別が無いことによるもの)
    - ネストした assignment pattern の内側の要素数は未検証 (`ParseCreate` の入れ子呼び出しが `lhs = null` で行われるため。コード上もコメントで「Nested patterns are parsed without a lhs (null) and are therefore validated only through their outermost pattern」と明記)
  - Next: 上記 2 つの未検査ケース (keyed 部分指定 / ネスト内側) をエラーにすべきか要判断。keyed は `default` キーの存在有無で判定可能、ネストは親型のメンバー型を lhs として子 pattern に渡すよう `ParseCreate` を拡張する必要がある

- VSCode 拡張 (LSP) でプロジェクト内の他ファイルの module が参照できない問題 → 原因解析完了 (修正方針確定、未実装)
  - ユーザ報告: vscode 拡張として動作したとき、プロジェクト内の他ファイルを参照できない。全ファイルを parse して他ファイルの module を参照できるようにしたい
  - **実測 (DebugCrossFileTests.cs で検証 → 削除)**:
    | 条件 | 結果 |
    |---|---|
    | 別々の CodeEditor2.Project (= 現状の LSP) | **unfound module** ✗ |
    | **共有** Project ＋ 依存ファイル (sub.sv) を先に parse | **エラーなし** ✓ |
    | **共有** Project ＋ 利用側 (top.sv) を先に parse | **unfound module** ✗ |
  - **原因1 (最大の問題): `InMemoryFile.CreateVerilogFile()` がファイルごとに別インスタンスの `CodeEditor2.Data.Project` (`ParserProjectStub`) を生成する**
    - `InMemorySystemVerilogCore.cs` L353: `private CodeEditor2.Data.Project? _project;` は `InMemoryFile` の**インスタンスフィールド**で、`CreateVerilogFile()` 内で `_project ??= new ParserProjectStub()` として**ファイルごとに 1 つ**生成される
    - `ProjectProperty` (L416-421) は `Project.ProjectProperties["Verilog"]` から取得するため、**ファイルごとに別々の ProjectProperty = 別々の DefinitionNameSpace / PackageNameSpace / UnitNameSpace** になる
    - module 解決 (`DefinitionNameSpace.Get` / `GetFile`) は自身の ProjectProperty の名前空間しか見ないため、他ファイルの module が見えない
    - ファイルは `LoadWorkspaceFiles` で全件 `AddOrUpdateFile` されているが、**parse されていないファイルは `_parsedDocument` が null** なので名前空間にも登録されない
  - **原因2: `LoadWorkspaceFiles` はファイルを登録するだけで parse しない**
    - `AddOrUpdateFile` は `InMemoryFile` を作るだけで `ForceBuild()` を呼ばない。`_built` は遅延 (EnsureBuilt) なので、LSP クエリで触られたファイルだけが parse される
    - 従って「全ファイル parse」は現状行われていない
  - **原因3: parse 順序への依存 (単一パス解決)**
    - 共有 Project でも「利用側を先に parse」すると失敗する。`ParseEngine.ParseOnceAsync` 内で Root.NamedElements を名前空間に Register するが、**依存先が未 parse だとその時点で解決できず `unfound module` になる**
    - 逆順 (依存先を先に parse) なら解決する = **名前空間登録は機能しているが、順序保証が無い**
    - なお `ParseEngine` は同一ファイル内の前方参照用に 2 パス実行するが、**他ファイルの再 parse は行わない**
  - **原因4: 他ファイルの変更が反映されない**
    - `didChange` は該当ファイルのみ再 parse。依存側 (それを参照している側) の再 parse / diagnostics 更新は行われない
    - `didSave` / `workspace/didChangeWatchedFiles` ハンドラも未実装 (grep 0 件)
    - 依存側ファイルの diagnostics は `PushDiagnostics` が didOpen / didChange 時のみなので、依存先を編集しても古い診断が残る
  - **修正方針 (推奨: フェーズ分割)**
    1. **(必須) Project を 1 つに共有する**: `InMemoryFile._project` (インスタンスフィールド) を廃止し、`InMemoryProject` が持つ単一の `CodeEditor2.Data.Project` (ParserProjectStub) + `Plugin.ProjectProperty` を全 `InMemoryFile` で共有する。これだけで「依存先が先に parse されていれば解決する」状態になる (実測で確認済み)
       - 実装: `InMemoryProject` に `internal CodeEditor2.Data.Project PluginProject` を持たせ、`AddOrUpdateFile` 時に `file.PluginProject = this.PluginProject` を渡す。`CreateVerilogFile()` はそれを `Project` に使う
    2. **(必須) workspace 全ファイルを初期 parse する**: `LoadWorkspaceFiles` の後に全 `InMemoryFile.ForceBuild()` を実行。ファイル数が多い場合はバックグラウンド (Task.Run) + 進捗通知、または `initialized` 通知後に非同期実行してクライアントをブロックしない
       - parse 順序の依存を減らすには **2 周 parse** が有効 (1 周目で全ファイルの building block を名前空間に登録 → 2 周目で参照解決)。`ParseEngine` は同名 building block を上書き登録するので 2 周目で解決する
    3. **(推奨) 依存解決のための再 parse ループ**: `unfound module` を含むファイルを、全ファイル parse 後にもう一度 parse する (エディタ側 `ParseHierarchy` の 2 パスと同じ発想)。または `ParsedDocument.ReparseRequested` が立ったファイルを再 parse するキューを設ける
    4. **(推奨) 変更の波及**: `didChange` / `didSave` で (a) 該当ファイル再 parse → (b) 名前空間を再登録 → (c) そのファイルに依存する他ファイル (= `ReferencedDefinitionNameSpace` を持つファイル) を再 parse → (d) 影響ファイルの diagnostics を再 push。`workspace/didChangeWatchedFiles` (新規ファイル/削除) も追加
    5. **(推奨) 設定で対象ファイルを絞る**: 大規模リポジトリでは全 .sv を舐めると重い。`initializationOptions` に `include` / `exclude` / filelist (`.f`) を用意し、テストベンチ等の対象ファイルだけ parse する選択肢を用意する
  - 補足 (未解決の別要因): `project.FindDefinition` が `sub_mod` (モジュール名) に対して `top` を返す現象を確認。`InMemoryFile.FindElementAt` がモジュール名の位置で `top` (enclosing block) を返しているため。これはシンボル変換側 (`BuildSymbolsFromParsedDocument`) の別問題で、module 参照解決そのものとは独立
  - 検証ファイル: `SystemVerilogLanguageServer.Tests/DebugCrossFileTests.cs` (一時作成 → 削除済み)。結果は `bin/Debug/net10.0/debug_cross_file_report.txt`
  - Next: 方針 1 + 2 (+3) を実装するかユーザ判断待ち。実装時は `InMemorySystemVerilogCore.cs` (共有 Project / 全ファイル parse) と `LspHandler.cs` (didSave / watched files / 依存再 parse) の 2 ファイルが主な変更点

- LSP で他ファイルの module を参照できない問題 → 方針 1 + 2 (+3 の 2 パス) を実装完了 (ビルド成功 0 errors、テスト 1081/1081 合格、publish 更新、コミット済み)
  - ユーザ要求: まず 1 (Project 共有) + 2 (全ファイル parse) を実装
  - **実装1 (`Server/InMemorySystemVerilogCore.cs`): Project を 1 つに共有**
    - `ParserProjectStub` (UI フリーな `CodeEditor2.Data.Project` スタブ) を `InMemoryFile` の入れ子クラスから**トップレベル**へ移動 (1 プロジェクトで 1 インスタンスを共有するため)
    - `InMemoryProject.PluginProject` プロパティを新設。コンストラクタで `Plugin.Install` 相当 (`CodeEditor2.Global.FileTypes` 空なら `pluginVerilog.Plugin().Register()`) を行い、`ParserProjectStub` + `ProjectProperty` を 1 度だけ生成
    - `InMemoryFile.CreateVerilogFile()` はインスタンスフィールド `_project` を廃止し、`ProjectOwner.PluginProject` (共有インスタンス) を使う。`ProjectOwner` が null の場合は例外 (必ず `InMemoryProject.AddOrUpdateFile` 経由で生成させる)
    - これで全 `InMemoryFile` が同じ `DefinitionNameSpace` / `PackageNameSpace` / `UnitNameSpace` を共有する
  - **実装2 (`Server/LspHandler.cs`): workspace 全ファイルの初期 parse**
    - `LoadWorkspaceFiles` の最後で `ParseWorkspaceFiles(project, cancellationToken)` を呼ぶ
    - `ParseWorkspaceFiles` は (a) 全ファイルを `ForceBuild()` (building block を名前空間へ登録)、(b) その後、エラーを持つファイルのみ `RebuildIfHasErrors()` で再 parse (依存先登録後の 2 パス目 = 順序依存の解消)。完了時にファイル数を stderr へログ
  - **実装2b (`Server/InMemorySystemVerilogCore.cs`): 再 parse 用 API**
    - `RebuildIfHasErrors()`: 手動シンボル登録 (`_manualSymbols`) / 未 parse (`!_built`) / エラー無しの場合は何もしない。エラーがある場合のみ `Rebuild()`
    - `Rebuild()`: `_allElements` / `_byName` / `_buildingBlocks` / `_members` / `_diagnostics` / `_parsedDocument` / `_document` / `_verilogFile` をクリアして `_built = false` にし `EnsureBuilt()` で再 parse
    - `HasErrors()`: `_diagnostics` に Error severity が 1 つでもあるか
  - **検証 (DebugWorkspaceTests.cs を一時追加 → 削除)**:
    - 共有 Project + workspace parse (全ファイル ForceBuild → エラーありのみ RebuildIfHasErrors) で `top.sv` (sub_mod を instance) が **エラーなしで解決** (修正前は `unfound module`)
    - 逆順 (利用側を先に parse) でも 2 パス目 (`RebuildIfHasErrors`) で `ERROR` → `ok` に解消することを確認
  - 検証: `dotnet build SystemVerilogLanguageServer.csproj` 0 errors / `dotnet build RtlEditor2.Desktop.csproj` 0 errors / テスト全体 **1081 合格 / 0 失敗** (regression なし) / `dotnet publish` で publish 更新済み
  - コミット: SystemVerilogLanguageServer + メイン (submodule pointer + state.md)
  - **残課題 (方針 3〜5、未実装)**:
    - didChange / didSave 時の依存側ファイル再 parse と diagnostics 再 push (`workspace/didChangeWatchedFiles` も未実装)
    - `initializationOptions` による対象ファイル絞り込み (大規模リポジトリでは全 .sv parse が重い)
    - `project.FindDefinition` が module 名の位置で enclosing block (`top`) を返す問題 (シンボル変換側の別問題)

- VS Code 拡張に NavigatePanel 相当の「RTL Hierarchy」Custom Tree View を追加 → 実装完了 (ビルド成功 0 errors、テスト 1081/1081 合格、publish 更新、コミット済み)
  - ユーザ要求: ファイルツリー配下に SystemVerilog のインスタンス階層をインライン展開したい。ただし VS Code 標準 File Explorer は外部拡張から子ノードを差し込む Provider API が無いため、自前の Custom Tree View で「ファイル + インスタンス」混在の階層を表示し、NavigatePanel 相当の内容にしたい
  - **サーバ側: 独自 LSP リクエスト `rtl/hierarchy` を追加** (`Server/LspHandler.cs`)
    - `_requestHandlers["rtl/hierarchy"]` を追加。LSP は実装定義メソッドを許容するためベンダープレフィックス `rtl/` を使用
    - パラメータ `{ "uri": "file:///...", "nodePath": [0,1,0] }`。`nodePath` は親ノードの `children` 配列への**インデックス列**で、拡張は展開したノードごとに 1 リクエスト投げる**遅延ロード**方式 (全体を一度にシリアライズしない)
    - `nodePath` が空かつ `uri` が無い → ワークスペースのファイル一覧 (`BuildWorkspaceNodes`: パス順、`detail` にワークスペース相対パス、`hasChildren` は `GetHierarchyRootCount() > 0`)
    - `uri` あり → `BuildFileNodes`。`nodePath` が空ならファイルの第1階層、それ以外は `ResolveChildren` で `nodePath` を辿って該当ノードの子を返す
    - レスポンス `{ "nodes": [ { label, kind("file"|"instance"), uri, detail, startLine, startCharacter, hasChildren } ] }`。DTO は新規ファイル `RtlHierarchy.cs` (`HierarchyResult` / `HierarchyNode` / `HierarchyNodeKind` / `HierarchyNodeDescriptor`)
    - `didSave` 通知ハンドラ `HandleDidSave` を新設 (`textDocument/didSave` の `text` があれば `SetText` で差し替えて `Rebuild()` → `PushDiagnostics`)
    - `InMemoryProject.WorkspaceRoots` を新設し `LoadWorkspaceFiles` で初期化 (相対パス表示用)
  - **サーバ側: 階層構築** (`Server/InMemorySystemVerilogCore.cs`)
    - `InMemoryFile.GetHierarchyRootCount()` / `GetHierarchyRoots()` を新設。`ParsedDocument.Root.BuildingBlocks` が 1 つならその building block の `GetBuildingBlockInstantiations()` を第1階層に、複数なら building block ごとに 1 ノード (エディタの `Updater.addSubItemsMultiBuildingBlock` と同じ規則)
    - `CreateInstanceNode(inst, visiting)` が `IBuildingBlockInstantiation` を再帰展開。`GetInstancedBuildingBlock()` で実体を取得し、その `GetBuildingBlockInstantiations()` を子にする。`visiting` (HashSet) で**再帰インスタンス (自己参照 / 相互参照) を打ち切り**
    - 位置は `BeginIndexReference.Index` を `CodeDocument.GetLineAt` / `GetLineStartIndex` で line/character に変換
    - `CodeDocumentText` / `SetText(text)` を新設 (`CodeDocument` を private backing field 化)。`Rebuild()` は `_codeDocument` を差し替え
  - **拡張側: Custom Tree View** (`vscode-extension/hierarchy.js` 新規 + `extension.js`)
    - `package.json`: `contributes.views.explorer` に `systemverilogLsp.hierarchy` (name "RTL Hierarchy", icon `$(type-hierarchy)`) を追加 (= 標準 Explorer コンテナ内に自前ビューを置く)。`viewsWelcome` / `commands` (refreshHierarchy / openHierarchyNode / copyHierarchyPath / revealInEditor) / `menus` (view/title に refresh、view/item/context にインライン reveal + copy) を追加。`activationEvents` に `onView:systemverilogLsp.hierarchy`
    - `HierarchyProvider` (TreeDataProvider): ルートは `rtl/hierarchy {nodePath:[]}`、ファイルは `{uri, nodePath:[]}`、インスタンスは `{uri, nodePath}`。`TreeItem` はファイル= `ThemeIcon.File` + `resourceUri`、インスタンス= `ThemeIcon('symbol-class')`、`contextValue` を `rtlFile` / `rtlInstance` に設定
    - インスタンスの `instancePath` (`u_mid.u_leaf`) を組み立ててツールチップ表示・`copyHierarchyPath` でクリップボードへ
    - インスタンスクリックで `openAt(uri, startLine, startCharacter)` → `openTextDocument` + `showTextDocument` + `revealRange`
    - `onDidSaveTextDocument` で `didSave` 送信 + `provider.refresh()` (保存でインスタンス階層を更新)
  - **検証** (DebugHierarchyTests.cs を一時追加 → 削除):
    - top.sv (`mid u_mid()`) / mid.sv (`leaf u_leaf()`) / sub.sv (`module leaf`) の 3 ファイルで、ルート一覧 → `u_mid` (hasChildren=true) → `u_leaf` → 空 と正しく辿れることを確認
    - 実装途中で `nodePath: []` が空になるバグ (親ノード解決ループが空パスで `parent == null` のまま) を発見し `ResolveChildren` を分離して修正
  - 検証: `dotnet build SystemVerilogLanguageServer.csproj` 0 errors (※ `bin` の DLL ロックは VS Code が起動した LSP サーバプロセスによるもの。`-p:BaseOutputPath=obj/tmpbuild/` で確認) / テスト全体 **1081 合格 / 0 失敗** / `dotnet publish` で publish 更新済み
  - コミット: SystemVerilogLanguageServer + メイン (submodule pointer + vscode-extension + state.md)
  - **Next**: VS Code 上で (1) Explorer 内に "RTL Hierarchy" ビューが出る (2) ワークスペースの .sv ファイルが一覧される (3) ファイルを展開すると instance 階層が遅延ロードされる (4) インスタンスクリックで宣言位置にジャンプする (5) Copy Instance Path が `u_mid.u_leaf` をコピーする (6) ファイル保存でツリーが更新される ことを確認
  - **既知の制限**: インスタンス配列 (`inst[3:0]`) は 1 ノードに集約され展開されない (parser の `CreateArray` 経由の個別展開は未実装)。interface instance は `IBuildingBlockInstantiation` として列挙されるが、`GetInstancedBuildingBlock()` がモジュール限定の場合 interface 配下は展開されない可能性あり

- ChatControl: function call の結果だけを collapse して表示 → 実装完了 (ビルド成功 0 errors、コミット済み)
  - ユーザ要求: `CodeEditor2/CodeEditor2/LLM/ChatControl.axaml.cs` の function call の結果だけは collapse して返すようにする
  - 変更 (`LLM/ChatControl.axaml.cs` のみ): `ToolCallEnded` で生成する tool-result item (B, `MessageType.functionCallReturn`、hammer アイコン) の `Collapsed` を `false` → `true` に変更。結果は長大なログ (ビルドログ / ファイル内容) になり得るため既定で折りたたむ (markdown 高さ = FontSize*3 でプレビュー)
  - 維持した挙動: tool call 本体 (A, `MessageType.toolCall`、LLM アイコン) は `Collapsed = false` のまま (呼び出し内容 + 引数は常時表示)。ユーザは collapse ボタン / 右クリックメニューで結果を展開可能
  - 検証: `dotnet build CodeEditor2/CodeEditor2/CodeEditor2.csproj -clp:ErrorsOnly` → 0 errors (178 warnings は既存)
  - コミット: CodeEditor2 `3638c9f` "Collapse tool call result items by default"
  - Next: エディタ上で native / pseudo 両経路の tool call 実行時に (1) 結果 item が折りたたまれて表示されること (2) 展開ボタン / 右クリック → Expand で全文表示できること (3) tool call 本体 (引数) は折りたたまれないこと の確認

- 未 commit 項目の整理と commit → 完了 (コミット済み)
  - 内容: 全サブモジュール + メインリポジトリに残っていた未コミット変更を確認し、NuGet パッケージ更新 (Avalonia 12.1.3→12.1.4 / LiveMarkdown.Avalonia 2.4.3→2.5.1 / Microsoft.Extensions.AI 10.10.0→10.11.0 / Microsoft.Agents.AI 1.22.0→1.26.0 / Microsoft.ML / Microsoft.VisualStudio.Threading 18.7.23→18.12.1 / .NET 11 RC rc.1→rc.3 / Playwright 1.63.0→1.64.1 / test sdk 等) と Verilog プラグインの未使用 using 削除のみであることを確認してコミット
  - サブモジュール: AjkLibs / AvaloniaEdit / CodeEditor2 / CodeEditor2AiPlugin / CodeEditor2DrawIoPlugin / CodeEditor2IcarusVerilogPlugin / CodeEditor2LiveMarkdownPlugin / CodeEditor2MarkdownPlugin / CodeEditor2Plugin / CodeEditor2VerilogPlugin / CodeEditor2VivadoPlugin / AjkAvaloniaLibs (LiveMarkdown.Avalonia.DrawIo / WaveDrom の "fix project file" submodule pointer 更新含む)
  - メイン: `98d3b28` "Update NuGet packages to latest (Avalonia 12.1.4, LiveMarkdown 2.5.1, etc.) and bump submodules" (RtlEditor2.Desktop.csproj / SystemVerilogLanguageServer.Tests.csproj + submodule pointer)
  - 検証: `dotnet build SystemVerilogLanguageServer.Tests.csproj -clp:ErrorsOnly` → 0 errors。`dotnet build` (ソリューション全体) の 24 エラーは稼働中の Visual Studio / RtlEditor2.Desktop プロセスによる DLL ロック (MSB3027/MSB3021) のみで、コンパイルエラーではない
  - 備考: `git status` に残るのはサブモジュール内の未追跡/除外対象 (検証用 Debug*.cs 等) のみ

- SimulationSetup: 複数プロジェクトに跨る情報取得で、同じ外部プロジェクトを別 instance 配下から参照したときに 2 つ目以降のサブツリーが収集されないバグ → 修正完了 (ビルド成功 0 errors、コミット済み)
  - ユーザ報告: `CodeEditor2VerilogPlugin/CodeEditor2VerilogPlugin/Data/SimulationSetup.cs` がまだ simulation に必要な情報を正しく収集できていない。特に「project A の特定 instance D 以下が project B 参照」「project A の特定 instance E 以下が project B 参照」のような状態の情報取得が正しくできていない
  - 根本原因 (`SimulationSetup.searchHier` の visited ガード): 訪問済みキー `(project, file.ID, buildingBlock)` を **traversal 全体で恒久的に** `ids` リストへ積みっぱなしにしていたため、同じ building block を 2 つ目のサブツリー (instance E 配下) から instance しても「訪問済み」として丸ごと skip されていた。結果として 2 つ目のサブツリーの `ExternalProjectEntryInstance` (instance path 単位でしか表現できない情報) と、その下層のプロジェクト跨ぎが一切記録されなかった。これはこのクラスが存在する理由 (同名 module でも instance ごとに parameter override が異なる / instance path 単位の依存追跡) を壊していた
  - 修正 (`Data/SimulationSetup.cs`):
    - `SearchTraversal` (private nested class) を新設。`Path` (現在の再帰パス上のキー = 循環ガード) と `CleanSubtrees` (完全走査済みで instance path 非依存と判明したサブツリーのメモ) を保持。traversal 全体で 1 インスタンスを `Create` が生成し、全再帰に渡す
    - `searchHier` を再帰ラッパに変更し、実処理を `searchHierCore` に分離。`Path` へ push → `searchHierCore` → `finally` で pop。これにより **真の循環 (module A<->B / class 循環 / bind / 外部プロジェクト循環 / 自己 instance)** は従来どおり停止しつつ、別サブツリーからの同一 building block 訪問は走査される
    - 訪問済みキーを `(参照元 setup の project) > (file 所有 project) : file.ID : buildingBlock` に拡張。参照元 project を含めるのは、そのファイル到達時に `@project` 跨ぎエントリを記録するかが `setup.Project` に依存するため
    - 性能対策: 走査前後で `countExternalEntryInstances(setup)` (セットアップ木全体の `ExternalProjectEntryInstance` 総数) を比較し、**増えなかった** サブツリーのみ `CleanSubtrees` に登録。それ以外の収集物 (ファイル / include / class / package リスト / library path / project 参照エッジ / unfound) はすべて重複排除され instance path 非依存なので、メモしても情報欠落しない。これが無いと循環ガードをパス限定にした副作用で、共有される純ローカルなサブ階層を instance ごとに再走査して指数的に膨れる
    - `MaxSearchHierDepth = 512` (Path.Count = 再帰深度) の防御上限を追加。パラメータ違いで厳密に同一の triple を繰り返さない病的な自己参照階層は循環ガードでは止まらないため。深さ上限で打ち切られた walk は不完全なので `CleanSubtrees` にメモ化しない (`SearchTraversal.Truncated` を呼び出しごとにスコープし、内側の truncate は外側にも伝播)
    - 引数名 `ids` (`List<string>`) を `traversal` (`SearchTraversal`) に置換。対象は `searchHier` / `searchHierCore` / `searchNameSpace` / `appendFile` / `appendExternalProjectDependencies` / `appendImportedPackage` / `appendClass` / `appendReferencedDefinition`
    - helper `getSetupProjectName(setup)` を新設 (visited key 用)
  - 検証: `dotnet build CodeEditor2VerilogPlugin.csproj -clp:ErrorsOnly` → 0 errors (551 warnings は既存)。`dotnet build RtlEditor2.Desktop.csproj -clp:ErrorsOnly` → 0 errors
  - コミット: CodeEditor2VerilogPlugin `afbe2f3` (本体) / `141be9d` (truncate 時のメモ化抑止)、メイン (submodule pointer + state.md)
  - Next: エディタ上で (1) project A の異なる instance D / instance E の下から同じ project B を参照したとき、`GetAllExternalProjectEntryInstances()` に **両方** の instance path が現れること (2) 各サブツリー下層の files / import / class / library が project B 側セットアップに収集されること (3) project B を 3 階層以上ネストして参照しても entry instance の path が正しいこと (4) 相互参照 module / 循環 class / 自己 instance で依然フリーズしないこと の確認

- ChatControl: API tool call の呼び出し (A) と結果 (B) を別 Item に分離表示 → 実装完了 (ビルド成功 0 errors、コミット済み)
  - ユーザ要求: `CodeEditor2/CodeEditor2/LLM/ChatControl.axaml.cs` の API tool call 表示について、現状 A) LLM の tool call 呼び出し と B) tool call 結果 を 1 つの Item にまとめて UI 反映しているが、これらをばらばらに表示する。A は LLM アイコンで collapse せずに表示する
  - 変更前: `ApplyToolCallStarted` が `functionCallReturn` アイテム(hammer アイコン・collapsed)を 1 つ作り、ヘッダ(tool 名+引数)と結果テキストを同じ Item に合成していた (`toolCallHeaders`/`toolCallResults`/`toolCallNames` で body を再構築)
  - 修正 (`LLM/MarkdownTextItem.cs`):
    - `MessageType` に `toolCall` を追加。アイコンは LLM の `ai.svg` (YellowGreen) を使用
  - 修正 (`LLM/ChatControl.axaml.cs`):
    - フィールド再構成: `lastToolCallItem`(A, 呼び出しアイテム) と `lastToolResultItem`(B, 結果アイテム) に分離。`pendingToolCallItems`(callId→A) / `pendingToolResultItems`(callId→B) / `toolCallHeaders`(A のヘッダ)。不要になった `toolCallResults` / `toolCallNames` を削除
    - `ApplyToolCallStarted`: A を `MessageType.toolCall`(LLM アイコン) で生成し、`TextColor = completeColor`、`Collapsed = false`(collapse しない)。ヘッダ(tool 名+引数)のみを本文に持つ。スピナーは A に表示
    - `SetToolCallInvocation`: A の本文(ヘッダ)だけを更新
    - `ToolCallEnded`: スピナーを止めた後、A の直下(次の index)に **B を新規挿入** (`functionCallReturn`、hammer アイコン、collapsed=false、本文は結果テキスト)。`lastToolResultItem`=B、`toolResultItemCreated=true`
    - `Chat_ToolCallNotification`: start で `lastToolCallItem` をクリアして A 生成。finish で `ToolCallEnded` → B を `nativeToolResultItems`(footer 用) に登録し、`pendingToolCallItems` が空なら `lastToolCallItem=null`
    - Reset / ターン開始時のクリアに `pendingToolResultItems` を追加、`toolCallResults`/`toolCallNames` のクリアを削除
    - `completeWork` の重複コマンドスキップは B が結果を表示するため維持 (`toolResultItemCreated`)。コメント更新
  - 表示順: (stream 中の response) → 分割 → **A (LLM アイコン, 引数, スピナー)** → **B (hammer, 結果)** → (続きの response)。native / pseudo 双方の経路 (`ToolCallStarted`/`ToolCallEnded`) で同一挙動
  - 検証: `dotnet build CodeEditor2/CodeEditor2/CodeEditor2.csproj -clp:ErrorsOnly` → 0 errors (178 warnings は既存)
  - コミット: CodeEditor2 `63945b9`
  - Next: エディタ上で native API tool call 実行時に (1) A が LLM アイコン・引数付き・折りたたまれずに表示されスピナーが出る (2) B が A の直下に結果として別 Item 表示される (3) 並列 tool call で各 A/B が正しく並ぶ (4) footer (token/時間) が B に付く ことの確認

- execute_command tool に出力サイズ上限を追加 (超過時はアラート + ログ前側のみ出力) → 実装完了 (ビルド成功 0 errors、コミット済み)
  - ユーザ要求: `CodeEditor2/CodeEditor2/LLM/Tools/ReadFile.cs` には出力サイズ制限があるので、`LLM/Tools/ExecuteCommand.cs` にも同じ制限をかけ、超えた場合はアラートを出してログの前側だけを出力する
  - 実装 (`LLM/Tools/ExecuteCommand.cs` のみ):
    - `public const int DefaultMaxOutputBytes = 256 * 1024;` (既定 256KB) を新設。ReadFile の `DefaultMaxFileBytes` / `MaxFileBytes` と同じプロパティ形式 (`private int maxOutputBytes` + `public int MaxOutputBytes`、0 以下は既定値にフォールバック)
    - `LimitOutput(string output)` helper を新設し、`Run` の `return result;` を `return LimitOutput(result);` に変更。UTF-8 バイト数が上限以下ならそのまま返す
    - `GetCharCountForByteBudget` helper: 先頭から上限バイトに収まる文字数を算出 (surrogate pair を分断しない)
    - `BuildTooLargeAlert` helper: `[WARNING] execute_command: the output is too large and was truncated. total=..., returned=... (head only), limit=..., returnedChars=...` + `--- output (head) ---` + 前側出力 + `--- end of truncated output ---` を返す
    - `FormatBytes` helper を ReadFile と同形式で追加
    - 設計判断: ReadFile は上限超過時に内容を一切返さないが、execute_command (ビルドログ等) は先頭に重要情報が集まるため、内容を捨てずに「前側のみ切り詰めて返す」方針とした (ユーザ要求「ログの前側だけを出力」に合わせる)
    - tool の `[Description]` にサイズ上限の存在と「より具体的なコマンド (-clp:ErrorsOnly / git log -n <count> 等) で絞る」旨を追記
  - 検証: `dotnet build CodeEditor2/CodeEditor2/CodeEditor2.csproj -clp:ErrorsOnly` → 0 errors (203 warnings は既存)
  - メモ: `RtlEditor2.Desktop.csproj` 全体ビルドの 2 エラー (`CSharpMath` / `Typography` 未解決) は `CodeEditor2VerilogPlugin.csproj` のパッケージバージョン更新 (ユーザの作業ツリー変更、本タスク外) に起因し、本変更と無関係。`CodeEditor2.csproj` のバージョン更新差分もユーザ変更のためコミットから除外
  - コミット: CodeEditor2 `9f1165f`
  - 追加 (同タスクの横展開): 同じ仕組みを `LLM/Tools` 配下の各 tool に適用 → 実装完了 (ビルド成功 0 errors、コミット済み)
    - 方針: 個別 tool ごとに重複実装せず、`LLMTool` 基底クラスへ機構を集約 (`DefaultMaxOutputBytes` / `MaxOutputBytes` プロパティ / `LimitOutput(output, toolName)` / `GetCharCountForByteBudget` / `BuildTooLargeAlert` / `FormatBytes`)
    - `LLMTool.cs`: 上記の共通機構を新設 (ExecuteCommand にあった実装を基底へ移設)。`protected` で各 tool から利用
    - `ExecuteCommand.cs`: 独自実装を削除し `LimitOutput(result, "execute_command")` に統一
    - `BuildDotNet.cs`: ビルドログを `LimitOutput(result, "build_dotnet")` に適用。`[Description]` にサイズ上限の注記を追記
    - `GetLibDefinition.cs`: ライブラリ定義を `LimitOutput(result, "get_lib_definition")` に適用。`[Description]` に注記
    - `SearchFiles.cs`: 従来の `results.Length > 1500` の切り詰めを廃止し、内部スキャン上限 (`MaxOutputBytes * 2` 文字で走査打ち切り → メモリ保護) + 最終出力を `LimitOutput(results, "search_files")` に変更。走査打ち切り時は末尾に truncate 注記
    - `ListFiles.cs`: 従来の 20000 文字切り詰めを廃止し、同様に内部スキャン上限 + `LimitOutput(sb, "list_files")` に変更。`[Description]` に注記
    - 対象外: `ReadFile.cs` は「上限超過時は内容を一切返さない」独自の厳格仕様があるため変更せず。`WriteToFile.cs` / `ReplaceInFile.cs` は短い成功/失敗メッセージのみで大きな出力を返さないため対象外
  - 検証: `dotnet build CodeEditor2/CodeEditor2/CodeEditor2.csproj -clp:ErrorsOnly` → 0 errors (178 warnings は既存)
  - コミット: CodeEditor2 `7a94220`
  - Next: エディタ上で大きい出力を返す tool (全体ビルド / 広域 search_files / 深い list_files 等) を実行し、(1) 先頭に WARNING 行が付く (2) 出力が前側のみで末尾に `--- end of truncated output ---` が付く (3) 上限未満の出力は従来どおり全量返る ことの確認

- SimulationSetup: `@project` 指定 instance の下層 instance/object に参照先プロジェクトが適用されない問題 → 修正完了 (ビルド成功 0 errors、コミット済み)
  - ユーザ報告: `CodeEditor2VerilogPlugin/CodeEditor2VerilogPlugin/Data/SimulationSetup.cs` について、`@project` 指定 instance の下層の instance/object は全て `@project` 先のプロジェクトである必要があるが、下層オブジェクトに project name が適用されていない
  - 根本原因: `searchHier` の走査全体で「参照元 setup」を引き継いでいた。`appendFile` は個々のファイルを `sourceFile.Project` で正しい setup に振り分けていたが、**走査コンテキスト (setup)** は参照元プロジェクトのまま。そのため `@project` instance 配下の下層 instance/object が、unfound module / class file / package file / entry instance を参照元 (local) プロジェクトに登録していた。呼び出し元 (`searchNameSpace` の module / interface / instance array 分岐, `appendClass` / `appendImportedPackage` / `appendReferencedDefinition` の再帰) がすべて `setup` をそのまま渡していたため、下層に project name が波及しなかった
  - 修正: `searchHier` 冒頭の visited ガード直後で setup を正規化。`file.Project != setup.Project` の場合、(1) 参照元 setup に `addExternalProjectEntryInstance(setup, path, buildingBlockName, file.Project)` で crossing instance を記録、(2) `getExternalProjectSetup(setup, file.Project)` で参照先プロジェクトの共有サブセットアップに切り替え。全再帰経路が `searchHier` を通るため、module / interface / instance array / class / package すべてに一度で適用される
  - 併せて `pSetup.TopFiles` / `pSetup.TopName` (文書化済みのサブセットアップ entry 情報) を、切り替え後にここで設定するよう追加 (setup を `appendFile` より先に切り替えるため `appendFile` の外部プロジェクト分岐に到達しなくなるため。共有サブセットアップを後続参照が上書きしないよう「未設定時のみ」)
  - 検証: `dotnet build CodeEditor2VerilogPlugin/CodeEditor2VerilogPlugin/CodeEditor2VerilogPlugin.csproj -clp:ErrorsOnly` → 0 errors (754 warnings は既存)
  - コミット: CodeEditor2VerilogPlugin `0d44e8b`
  - Next: エディタ上で (1) `@project` instance の下層にさらに別プロジェクトの instance / class 参照があるケースで、unfound / ファイル収集が参照先プロジェクト単位になること (2) 3 階層以上のネストした外部参照で `ExternalProjectEntryInstance` の path が正しいこと の確認

- SplashWindow の History 名がよく消える問題 → 修正完了 (ビルド成功 0 errors、コミット済み)
  - ユーザ報告: `CodeEditor2/CodeEditor2/Views/SplashWindow.axaml.cs` の History の Name がよく消える
  - 原因1 (Rename ダイアログが空欄で開く): `Tools/InputWindow.axaml.cs` の `InputWindow(title, caption, defaultText)` → `initialize(title, caption, defaultText)` が **`defaultText` を受け取るだけで `TextBox1.Text` に代入していなかった**。SplashWindow の Rename は `new InputWindow("Rename History", "New name", history.Name)` と現在名を渡しているが、空欄表示 → 何も入力せず OK すると `newName == ""` で早期 return し、入力すると改名されるが「元の名前が消えた」ように見える
  - 原因2 (名前なし重複エントリの生成 = 主因): `openMainWindow` の履歴検索が **`x.AbsolutePath == ... && x.Name == Global.Solution.Name` の AND 条件**。`OpenSolutionButton_Click`（Open Solution）は `Solution.Name` を設定しないため Name が空のまま → 既に名前付きエントリがある解決ファイルを Open Solution で開くと **同一 AbsolutePath で Name="" の2件目が追加**される。空名エントリが最新 `LastAccessed` を得てリスト先頭に並ぶため、ユーザには「名前が消えた」ように見える。さらに改名しても Name が変わるため `Find` が一致せず、また重複が増える
  - 原因3 (`PinnedOrder` がシリアライズされない): `Setup.History.PinnedOrder` が **public フィールド** (`public int? PinnedOrder = null;`)。System.Text.Json は既定でフィールドを保存しないため、再起動で常に null に戻っていた
  - 修正1 (`CodeEditor2/CodeEditor2/Views/SplashWindow.axaml.cs`): `openMainWindow` の履歴検索を **`AbsolutePath` のみ (OrdinalIgnoreCase)** に変更。`Solution.Name` が空なら `GetDefaultSolutionName` で解決ファイル名から補完。既存エントリが見つかった場合は **保存済みの名前 (`history.Name`) を `Solution.Name` に復元**（改名が維持される）
  - 修正2 (同ファイル): `MergeHistories()` を新設し、`LoadSetup` 直後に実行。**同一 `AbsolutePath` のエントリを1件に統合**（最新 `LastAccessed` / 先頭の非空 `Name` / 先頭の非 null `PinnedOrder` を採用）し、名前が空のエントリは `GetDefaultHistoryName` で補完。旧ビルドが作った重複・空名エントリを起動時に自動修復する
  - 修正3 (同ファイル): `SortHistories()` を新設。`PinnedOrder` 昇順 → `LastAccessed` 降順でソート（従来は `LastAccessed` 降順のみで `PinnedOrder` 未使用）
  - 修正4 (同ファイル): `GetDefaultSolutionName` / `GetDefaultHistoryName` ヘルパーを新設。`CreateNewSolutionButton_Click` の名前導出を共通化。`createHistoryButtons` で名前が空なら `GetDefaultHistoryName` にフォールバック（空タイトル行を描画しない）
  - 修正5 (同ファイル): `OpenSolutionButton_Click` で `Global.Solution.Name = GetDefaultSolutionName(...)` を設定（名前なしエントリの新規生成を根本から防止）
  - 修正6 (同ファイル): Rename 時に改名対象が現在の Solution と同一パスなら `Global.Solution.Name` も同期
  - 修正7 (`CodeEditor2/CodeEditor2/Tools/InputWindow.axaml.cs`): `initialize` で `TextBox1.Text = defaultText` を `SelectAll()` の**前**に設定（現在値が初期表示され、全選択状態で開く）
  - 修正8 (`CodeEditor2/CodeEditor2/Setups/Setup.cs`): `PinnedOrder` をフィールド → プロパティに変更（JSON 保存対象にする）
  - 検証: `dotnet build RtlEditor2.Desktop.csproj -clp:ErrorsOnly` → 0 errors (770 warnings は既存)
  - Next: エディタ上で (1) Splash の History 右クリック → Rename で現在名が初期表示されること (2) 改名して起動し直しても名前が保持されること (3) Open Solution で既存の名前付き解決ファイルを開いても重複・空名エントリが増えないこと (4) 旧ビルドで作られた重複/空名エントリが起動時に統合されること の確認

- VerilogModuleInstance を編集して Save しても NavigateNode の New (dirty/shine) マークが消えない問題 → 修正完了 (ビルド成功 0 errors、コミット済み)
  - ユーザ報告: VerilogFile を編集すると NavigateNode に New マークが付き、Save で消える。VerilogModuleInstance を編集すると New マークは付くが Save では消えず、ノードを切り替えて戻ってきたときに消える。なぜ ModuleInstance の方が更新されないのか
  - 原因1 (New マークの実体): `VerilogFileNode.GetIcon()` が `verilogRelatedFile.CodeDocument.IsDirty` で shine.svg バッジを付与。`VerilogModuleInstanceNode.UpdateVisual()` も `VerilogFileNode.GetIcon()` を共用するため判定は同一
  - 原因2 (CodeDocument の共有): `VerilogModuleInstance.CodeDocument` / `InterfaceInstance` / `VerilogHeaderInstance` / `ImportedPackage` はいずれも override で **ソース VerilogFile の CodeDocument をそのまま返す**。よって FileNode と InstanceNode は同一 CodeDocument を見ており `IsDirty` の値自体は常に一致する (データは正しい)
  - 原因3 (Save がソース側ノードしか再描画しない): Save は必ずソース `VerilogFile.SaveAsync()` に委譲され、`TextFile.SaveAsync` の `CodeDocument.Clean()` 後に呼ぶ `NavigatePanelNode.UpdateVisual()` は **SaveAsync を呼ばれた TextFile 自身のノード** (= VerilogFileNode) のみ。`IsDirty` は false になるが `VerilogModuleInstanceNode.Image` (キャッシュ済み IImage) は再生成されず shine バッジが残る
  - 原因4 (ノード切替で消える理由): `VerilogModuleInstanceNode.OnSelected()` が `SetTextFileAsync` 後に `UpdateVisual()` を呼ぶため、その瞬間に `GetIcon` が再評価されて消える
  - 原因5 (付与も遅い): 編集時の付与経路がインスタンス側だけ遠回り。FileNode は `AcceptParsedDocumentAsync` → `UpdateAsync` → `Post(UpdateVisual)`。InstanceNode は `Post(postUpdateAsync)` → `Controller.CodeEditor.GetTextFileAsync()` 待ち → `Updater.UpdateAsync` (`itemUpdateSemaphore` 待ち + サブ Items 再構築) → `base.UpdateAsync` → `Post(UpdateVisual)`。さらに複数 building block のソースでは `source.ReparseRequested = true` により階層 parse が追加で走り `UpdateSubNodes()` の Nodes 全再構築が繰り返される
  - 原因6 (死んだコード): `VerilogFile.RegisterInstanceFile` / `VerilogHeaderFile.RegisterInstanceFile` と `instanceDictionary` は**呼び出し元ゼロ** (grep 0 件)。`SetOutDated()` のインスタンスへの reparse 伝搬も現状未接続
  - 採用方針: 案A (編集対象ファイルを優先して Save + インスタンス自身のノードを再描画)
  - 修正1 (`CodeEditor2` / `Controller_CodeEditor.cs`): `Controller.CodeEditor.SaveAsync` の保存対象を `Global.codeView.CodeDocument.TextFile` → **`Global.codeView.TextFile` (実際に編集中の item) 優先**、null 時のみ CodeDocument owner へフォールバック。`CodeDocument.TextFile` は CodeDocument を**生成した** TextFile への weak ref のためインスタンス編集中はソースを指してしまう (経緯コメント付き)
  - 修正2 (`CodeEditor2VerilogPlugin` / `Data/InstanceTextFile.cs`): `protected async Task SaveSourceTextFileAsync()` を新設。ソースの `SaveAsync()` 後に自ノードの `NavigatePanelNode.UpdateVisual()` を呼ぶ (UI スレッドなら直接、それ以外は `Dispatcher.UIThread.Post`)。経緯コメント付き
  - 修正3: 4 インスタンスの `SaveAsync` を `SaveSourceTextFileAsync()` 経由に統一 (`VerilogModuleInstance` / `InterfaceInstance` / `VerilogHeaderInstance` / `ImportedPackage`)。挙動は「CodeDocument 非 null チェック → ソース保存 + 自ノード再描画」で従来と等価 + 再描画追加
  - 検証: `dotnet build RtlEditor2.Desktop.csproj -clp:ErrorsOnly` → 0 errors (770 warnings は既存)
  - コミット: CodeEditor2 / CodeEditor2VerilogPlugin / メイン (submodule pointer + state.md)。`Verilog/Items/ModuleInstantiation.cs` の作業ツリー変更は本タスク外のため除外
  - Next: エディタ上で (1) VerilogModuleInstance ノードを選択して編集 → New マーク付与 (2) Ctrl+S → New マークが即座に消えること (3) VerilogFile 直下・InterfaceInstance・ImportedPackage でも同様に消えること の確認

=======
- SimulationSetup の収集情報プロパティに説明コメントを整備 → 完了 (ビルド成功、コミット済み)
  - ユーザ要求: SimulationSetup は (1) module 名称が被った複数の module instance を処理するための情報、(2) project ごとの分割コンパイルを行ってライブラリ参照するための複数 external project、を保持する。保持情報を参照しやすくするため、収集した情報の property に説明コメントを記載する
  - 修正 (`Data/SimulationSetup.cs`・コメントのみ、ロジック変更なし):
    - クラス自体の XML コメントを新設し、「module 名衝突を扱う役割」と「プロジェクト分割コンパイル / 外部プロジェクトのライブラリ参照の役割」の 2 つの目的と、その担当フィールドを明示
    - `TopName` / `TopFiles` / `Files` / `IncludeFiles` / `IncludePaths` / `ImportFiles` / `ClassFiles` に説明を追加 (ルートと外部プロジェクトのセットアップでの意味の違い、instance ファイルではなく実体ソースが入ること、Files とは別管理にする理由など)
    - `ExternalLibraryPathList` (外部ライブラリのソースパスで分割コンパイル時にライブラリとして渡す) / `UnfoundModules` ("RelativePath:Name" 形式、instance ごとに解決結果が異なりうるためセットアップ単位で記録し `collectUnfoundModules` がプロジェクト名を前置して集約) / `Project` (このセットアップが担当するプロジェクト) に説明を追加
    - `RootSetup` / `ProjectSetups` / `ExternalProjectReferences` / `ExternalProjectEntryInstance` の説明を役割ベースに整理 (`ExternalProjectReferences` は「参照している方向だけを表すエッジ辞書」、実体は `ProjectSetups` の唯一インスタンス)
    - `ExternalProjectEntryInstanceInfo` とその `InstancePath` / `ModuleName` / `Project` に、module 名衝突を instance path で区別する目的と分割コンパイルでのライブラリ境界決定での用途を明記
    - `GetProjectSetup` / `GetAllProjectSetups` / `GetAllExternalProjectEntryInstances` の説明を補足 (分割コンパイルのコンパイル単位として使う、どのセットアップから呼んでも同じ結果になる、など)
  - 検証: `CodeEditor2VerilogPlugin.csproj` → 0 errors (551 warnings は既存)
  - Next: 特になし (ドキュメント整備のみ)。引き続き前項のエディタ上での動作確認項目は未実施

- SimulationSetup を「1 プロジェクトにつき 1 セットアップ」に再構成し、ExternalProjectEntryInstance に ModuleName を保持 → 実装完了 (ビルド成功、コミット済み)
  - ユーザ要求: (1) 1 プロジェクトあたり 1 つの SimulationSetup を作る (2) 外部プロジェクト参照分は `ExternalProjectReferences` に保持 (3) `ExternalProjectEntryInstance` に InstancePath と ModuleName と Project を保持 (現状 instance path ごとの module 名が分からない)
  - 変更前の問題:
    - サブセットアップを **参照元 setup ごとに `new SimulationSetup()`** していた (`appendFile` / `appendVerilogHeaderInstance`)。同じプロジェクトを複数箇所から参照すると同一プロジェクトのセットアップが分裂し、`Files` / `UnfoundModules` / `ClassFiles` / `RequiredForwardDeclarations` がセットアップごとにずれる
    - `ExternalProjectEntryInstance` が `Dictionary<string, Project>` で、instance path → 所有プロジェクトしか無く、**どの module を instance しているか不明**だった
  - 修正 (`Data/SimulationSetup.cs`):
    - `SimulationSetup.RootSetup` と `ProjectSetups` (`Dictionary<Project, SimulationSetup>`) を新設。ルートセットアップ (Create) が自分自身を登録し、サブセットアップは **同じ Dictionary を共有**する。これで「1 プロジェクト = 1 インスタンス」が保証される
    - `getOrCreateProjectSetup(setup, project)` を新設。`setup.RootSetup` の `ProjectSetups` から取得 or 生成 (生成時に `RootSetup` / `ProjectSetups` を共有)
    - `getExternalProjectSetup(setup, project)` は「唯一のインスタンスを取得 + 呼び出し元 setup の `ExternalProjectReferences` に参照エッジを追加」のみ行うよう変更。`ExternalProjectReferences` は **参照関係 (有向エッジ)** を表す辞書として維持
    - `appendFile` / `appendVerilogHeaderInstance` のサブセットアップ生成コード (3 箇所) を `getExternalProjectSetup` 呼び出しに統一。`TopFiles` / `TopName` は **未設定のときだけ**書き込むよう変更 (共有インスタンスを後続の参照が上書きしないように)
    - `ExternalProjectEntryInstanceInfo` クラスを新設 (`InstancePath` / `ModuleName` / `Project` の required プロパティ)。`ExternalProjectEntryInstance` を `Dictionary<string, ExternalProjectEntryInstanceInfo>` に変更
    - `addExternalProjectEntryInstance(setup, instancePath, moduleName, project)` helper を新設。`searchNameSpace` の `ModuleInstantiation` 分岐で `SourceName` (= instance 先 module 名) を渡すよう修正
    - `appendFile` の外部モジュール / 外部インターフェース分岐でも `addExternalProjectEntryInstance(setup, path, instance.ModuleName, project)` を登録 (従来は `searchNameSpace` 経由のみで、外部 instance の全パスが拾えていなかった)
    - `GetProjectSetup(project)` / `GetAllProjectSetups()` / `GetAllExternalProjectEntryInstances()` の取得 API を新設
  - 検証: `CodeEditor2VerilogPlugin.csproj` 0 errors / `CodeEditor2IcarusVerilogPlugin.csproj` 0 errors / `CodeEditor2VivadoPlugin.csproj` 0 errors。Icarus / Vivado のバックエンドは `ExternalProjectReferences` / `ExternalProjectEntryInstance` / `ProjectSetups` を直接参照していない (ともに grep 0 件) ため、`GetAllFiles()` / `GetAllIncludePaths()` 経由で影響なし
  - Next: エディタ上で (1) 同一外部プロジェクトを複数箇所から `@project` instance したとき、そのプロジェクトのソースが 1 回だけ収集されること (2) `ExternalProjectEntryInstances` で instance path ごとに module 名が取れること (3) 3 階層以上のネストした外部参照でも entry instance が登録されること の確認

- SimulationSetup.searchHier が local の DefinitionNameSpace を優先するため、`// @project <name>` 指定時も local 側の同名定義を拾ってしまう問題 → 修正完了 (ビルド成功、コミット済み)
  - ユーザ報告: `Data/SimulationSetup.cs` の `searchHier` 内で `localProperty.DefinitionNameSpace.GetFile(definitionName)` を先に試し、null のときだけ `ReferencedDefinitionNameSpaceProjects` にフォールバックしていたため、`// @project <name>` 指示があっても local に同名定義があるとそちらが優先されていた。本来は `// @project` 指定時は local の有無に関わらず参照先プロジェクトから取得する必要がある
  - 根本原因1 (local 優先の解決順): `searchHier` の `ReferencedDefinitionNameSpace` ループが「local で解決 → 失敗したら cross-project」の順で、`@project` の明示指定を無視していた
  - 根本原因2 (owner 記録の欠落): `ParsedDocument.AddReferencedDefinitionNameSpace` が **local プロジェクトと同一なら記録しない** 仕様だったため、「local 由来の参照」と「owner 未記録(旧パース結果)」を区別できず、local を優先すべきか否かを判定できなかった
  - 根本原因3 (local 登録が先): `ModuleInstantiation.ParseAsync` が冒頭で無条件に `AddReferencedDefinitionNameSpace(moduleName, word.Project.Name)` を呼び、その後に `@project` 解決で別プロジェクト名を再記録していた。結果として map に local と target の両方が入り、SimulationSetup が「local 優先」で誤解決していた
  - 修正 (`Data/SimulationSetup.cs`):
    - `searchHier` のループを全面書き換え。`getReferencedDefinitionProjects(...)` で得た **記録済み owner プロジェクト全部** を順に解決し、owner が空の場合のみ local にフォールバック。これにより `@project` 先の定義が local の同名定義に置き換えられることがなくなった
    - 外部ライブラリ判定 (`ExtenralModuleLibraryPath` / `ExtenralPrimitiveLibraryPath`) と `DefinitionNameSpace.GetFile` を **owner プロジェクトの ProjectProperty** で行うよう統一 (従来は local の property で判定していた)
    - cross-project 定義の収集処理を `appendReferencedDefinition(defFile, ownerProject, definitionName, referrer, ids, setup, path)` に抽出。owner が setup.Project ならその場で `searchHier`、そうでなければサブセットアップへファイル追加 + `hasInstantiationItem` 判定付きで再帰 (既存のパラメータ上書き / generate 分岐の取り扱いを維持)
    - `getReferencedDefinitionProjectNames` helper を追加 (owner 名リストの取得口を一本化)
  - 修正 (`Verilog/ParsedDocument.cs`): `AddReferencedDefinitionNameSpace` から「自プロジェクトと同一なら記録しない」判定を削除し、**local owner も記録** するよう変更。未記録 = owner 不明(旧データ) と区別できるようになり、`@project` 優先の判断が可能になった
  - 修正 (`Verilog/Items/ModuleInstantiation.cs`): 冒頭の無条件 `AddReferencedDefinitionNameSpace(local)` を削除し、`@project` コメント走査後に `crossProjectReference` が false のときだけ local owner を記録するよう移動。cross-project instance は参照先プロジェクトのみを owner として記録する
  - 修正 (`Tool/ParseHierarchy.cs`): `ReferencedDefinitionNameSpace` の enqueue を「記録済み owner 全プロジェクト」に対して行うよう変更 (従来は local 優先 → 失敗時のみ cross で 1 件 break)。返却リストを `new List<string>(...)` でコピーしてから使用
  - 検証: `CodeEditor2VerilogPlugin.csproj` → 0 errors (727 warnings は既存)
  - Next: エディタ上で (1) local と `@project` 先の両方に同名 module を定義した状態で `// @project <name>` instance が参照先の定義/依存を収集すること (2) `@project` なしの local instance は従来どおり local 定義を収集すること (3) 同一ファイル内で local instance と `@project` instance を併用したとき両方の定義ファイルが収集されること の確認

- `// @project` で別プロジェクトの module を instance した RTL を simulation に流すと unfound module 扱いになる問題 → 修正完了 (ビルド成功、コミット済み)
  - ユーザ報告: `Verilog/Items/ModuleInstantiation.cs` の `// @project <name>` で別プロジェクトの module を呼び出せるが、シミュレーション用の関連ファイル収集 (`Data/SimulationSetup.cs`) が `parsedDocument.ReferencedDefinitionNameSpace` を辿るため、別プロジェクトから参照している module が unfound module 扱いになる
  - 根本原因1 (定義名だけでは所有者不明): `ParsedDocument.ReferencedDefinitionNameSpace` は **定義名のみ** を保持していた。`@project` 先の module は **自プロジェクトの DefinitionNameSpace に存在しない** ため、`SimulationSetup.searchHier` が `parsedDocument.Project` (= 呼び出し元プロジェクト) の DefinitionNameSpace で解決し、常に null → `addUnfoundModule` → `Create()` が null を返して simulation 起動拒否
  - 根本原因2 (unfound 記録の誤登録): `ModuleInstantiation.ParseAsync` の `instancedModule == null` 分岐が `@project` 指定でも `AddError("unfound module")` + `UnfoundModules` 登録していた (対象プロジェクト未解析の過渡状態でも記録され、クリアされないため stale に残る)
  - 根本原因3 (reparse の取りこぼし): `Tool/ParseHierarchy.cs` の `ReferencedDefinitionNameSpace` enqueue も自プロジェクトの DefinitionNameSpace しか見ておらず、外部プロジェクトの定義ファイルが再解析対象にならない
  - 修正 (`Verilog/ParsedDocument.cs`): `ReferencedDefinitionNameSpaceProjects` (`Dictionary<string, List<string>>`、定義名 → 所有プロジェクト名リスト) を新設。`AddReferencedDefinitionNameSpace(name, projectName)` (自プロジェクトと同一なら記録しない) と `GetReferencedDefinitionNameSpaceProjects(name)` を追加
  - 修正 (`Verilog/Items/*.cs`): `ModuleInstantiation` / `InterfaceInstance` / `ProgramInstantiation` / `UdpInstantiation` / `BindDirective` の `ReferencedDefinitionNameSpace.Add(...)` をすべて新 helper 経由に統一。`ModuleInstantiation` は `@project` 解決成功時に所有プロジェクト名で **再記録** し、`crossProjectReference` フラグを立てて `instancedModule == null` でも "unfound module" エラー / `UnfoundModules` 登録をしない (reparse 要求のみ)
  - 修正 (`Data/SimulationSetup.cs`):
    - `ReferencedDefinitionNameSpace` の解決を **ローカルプロジェクト優先 → 所有プロジェクトへフォールバック** に変更 (`getReferencedDefinitionProjects`)。外部所有ならそのプロジェクトのサブセットアップにファイルを追加して `searchHier` する
    - 所有プロジェクト側の `ExtenralModuleLibraryPath` / `ExtenralPrimitiveLibraryPath` も考慮 (外部ライブラリ提供の場合は file 収集しない)
    - `parsedDocument.UnfoundModules` の取り込み時に `isResolvableCrossProjectReference` で「所有プロジェクトで解決できる外部参照」をスキップ (未解析時点の stale 記録対策)
    - 外部所有の定義ファイルはインスタンスツリー側 (`appendExternalProjectDependencies`、パラメータ上書き反映済み) で依存収集するため、`hasInstantiationItem` でインスタンス実在を判定し、実在時は base parse の `searchHier` を行わない (既定パラメータの generate 分岐の誤収集防止)
    - `ExternalProjectEntryInstance` 登録を `Global.Projects[...]` 直参照から `TryGetValue` に変更
  - 修正 (`Tool/ParseHierarchy.cs`): `ReferencedDefinitionNameSpace` の enqueue を、ローカルで見つからない場合に所有プロジェクトの DefinitionNameSpace で解決するよう変更
  - 検証: `CodeEditor2VerilogPlugin.csproj` / `CodeEditor2IcarusVerilogPlugin.csproj` / `CodeEditor2VivadoPlugin.csproj` すべて 0 errors
  - コミット: CodeEditor2VerilogPlugin / メイン (submodule pointer + state.md)
  - Next: エディタ上で `// @project <name>` + module instance したテストベンチを simulation (Icarus / Vivado) に流し、(1) unfound module が出ないこと (2) command / .prj に外部プロジェクトのソースが含まれること (3) `#(...)` パラメータで選択される generate 分岐のファイルが収集されること の確認

- SimulationSetup のファイルリスト収集で、外部プロジェクトをパラメータ指定で instance したときに正しくファイルを参照できない問題 → 修正完了 (ビルド成功、コミット済み)
  - ユーザ報告: `CodeEditor2VerilogPlugin/CodeEditor2VerilogPlugin/Data/SimulationSetup.cs` のファイルリスト収集で、外部プロジェクトをパラメータ指定で呼んだときに正しくファイルを参照できていない
  - 根本原因1 (param 上書きの無視): `appendFile` の外部プロジェクト分岐が、インスタンスではなく **ソースファイル** で `searchHier` していた。パラメータ上書き適用済みの parsed document / Items を持つのはインスタンス (`VerilogModuleInstance` / `InterfaceInstance` の `VerilogParsedDocument`) 側なので、ソースファイルを辿ると **既定パラメータでのベタ解析** の依存 (例: `generate if (MODE == 1)` の else 側) を収集し、実際にインスタンスされるモジュールのファイルが漏れていた
  - 根本原因2 (backend が外部プロジェクトを無視): 外部プロジェクトのファイルは `ExternalProjectReferences` (サブセットアップ) にのみ入るため、`SimulationSetup.Files` / `IncludePaths` だけを列挙していた Icarus / Vivado のバックエンドには **外部プロジェクトのファイルが一切渡っていなかった**
  - 根本原因3 (visited キーのプロジェクト非考慮): `searchHier` の訪問済みキーが `file.ID + ":" + buildingBlockName` で、`RelativePath` は 1 プロジェクト内でのみ一意。別プロジェクトに同じ相対パス (例 `src/top.sv`) があると、2 つ目のプロジェクトのファイルが「訪問済み」として黙ってスキップされていた
  - 根本原因4 (依存の行き先): `appendImportedPackage` / `appendClass` の外部プロジェクト分岐が、外部ファイル自身の依存を **呼び出し元の setup** に `searchHier` していた (サブセットアップにはそのファイル 1 個だけが入る)
  - 根本原因5 (早期 return): 外部ソースファイルを「既に追加済み」で早期 return していたため、同一外部ファイルをパラメータ違いで複数回 instance した場合に 2 回目以降の依存が収集されなかった
  - 根本原因6 (unfound の範囲): `Create` の unfound 判定がトップの setup しか見ておらず、外部プロジェクト内の参照欠落が無視されていた
  - 修正 (`Data/SimulationSetup.cs`):
    - `appendExternalProjectDependencies(instance, sourceFile, subSetup, ids, path)` を新設。インスタンス (`IVerilogRelatedFile` かつ `VerilogParsedDocument != null`) を辿り、未 parse のときだけソースファイルにフォールバック。`getInstantiatedBuildingBlockName` で module / interface 名を解決
    - `searchHier` の visited キーに `getProjectName(file)` を前置 (プロジェクト跨ぎの相対パス衝突を解消)
    - `getExternalProjectSetup(setup, project)` helper を新設し、`appendImportedPackage` / `appendClass` の外部分岐で依存の `searchHier` 先を **サブセットアップ** に変更 (`ownerSetup`)
    - 外部ソースファイル追加時の早期 return をやめ、常にインスタンスの依存を収集
    - `collectUnfoundModules` を新設し、トップ + 全サブセットアップ (再帰) の unfound をプロジェクト名付きで報告
    - `ReorderFilesByClassDependencies` を再帰化 (サブセットアップも依存順に整列)
    - `GetAllFiles()` / `GetAllIncludePaths()` を新設 (外部プロジェクトを先に、次に自プロジェクトの順で返す)。`GetAbsolutePath(file)` を新設 (ファイルを所有するプロジェクトで絶対パス解決)
  - 修正 (`CodeEditor2IcarusVerilogPlugin/.../Simulation/IcarusVerilogSimulation.cs`): `GetAllIncludePaths()` / `GetAllFiles()` + `SimulationSetup.GetAbsolutePath(file)` に変更
  - 修正 (`CodeEditor2VivadoPlugin/.../Views/SimulationTab.cs`): 同上
  - 検証: `CodeEditor2VerilogPlugin.csproj` 0 errors / `CodeEditor2IcarusVerilogPlugin.csproj` 0 errors / `CodeEditor2VivadoPlugin.csproj` 0 errors。`RtlEditor2.Desktop.csproj` 全体ビルドの MSB3027/MSB3021 は稼働中の RtlEditor2.Desktop / Visual Studio による DLL ロックで本変更と無関係
  - コミット: CodeEditor2VerilogPlugin `e3d6e4b` / CodeEditor2IcarusVerilogPlugin `8d27eaa` / CodeEditor2VivadoPlugin `c5e54e9`、メイン (submodule pointer + state.md)
  - メモ: サブモジュール内の `Global.cs` / `Verilog/DataObjects/Constants/Constants.cs` / `Verilog/WordScanner.cs` の作業ツリー変更は本タスク外のためコミットから除外。`RtlEditor2.Desktop/Program.cs` / `SystemVerilogLanguageServer.Tests/Debug*.cs` も除外
  - Next: エディタ上で外部プロジェクトの module を `#(...)` 付き + `// @project <name>` で instance し、Run Simulation のコマンドファイル (command / .prj) に外部プロジェクトのソースが含まれること / パラメータで選択される generate 分岐のファイルが正しく収集されること の確認

- `@project` 付きで他プロジェクトの module を parameter 付きで instance したとき "not parsed yet." エラー → 修正完了 (ビルド成功、コミット済み)
  - ユーザ報告: `CodeEditor2VerilogPlugin/.../Verilog/Items/ModuleInstantiation.cs` で `// @project プロジェクト名` 付きで他プロジェクトの module を parameter 付き (`#(...)`) で instance すると "not parsed yet." エラーが出る
  - 根本原因: `@project` 解決時に `instancedModule` は **他プロジェクトの `ProjectProperty.DefinitionNameSpace`** から取得していたが、parameter override 後の再解決 (`GetInstancedBuildingBlock`) と module ソースファイル取得 (`DefinitionNameSpace.GetFile`) は **自プロジェクトの `word.ProjectProperty`** のままだった。他プロジェクトの module は自プロジェクトの DefinitionNameSpace に存在せず、parameter override がある場合 `GetInstancedBuildingBlock` が常に null → `word.AddError("not parsed yet.")` になっていた (parameter なしの場合は `instancedModule` が既に非 null のため早期の if で到達しない)
  - 修正 (`Verilog/Items/ModuleInstantiation.cs`):
    - `ProjectProperty sourceProjectProperty = word.ProjectProperty;` を新設。`@project` 解決時に `sourceProject.GetPluginProperty()` で対象プロジェクトの ProjectProperty に差し替える (`sourceProjectProperty` を以降の全解決に使用)。`ExtenralModuleLibraryPath` 参照もこれに統一
    - `GetInstancedBuildingBlock` / `DefinitionNameSpace.GetFile` / EditParse 時の再解析後再取得 / `SyncCheck` の全呼び出しを `sourceProjectProperty` ベースに変更 (`SyncCheck` は引数追加)
    - ループ内で `instancedModule` を破壊的に再代入していたのを `Module? effectiveModule` ローカル変数に分離。最初の instance で解決失敗すると同一文の後続 instance (`inst0(...), inst1(...)`) が解決されなくなる問題を解消。`parseListOfPortConnections` には `effectiveModule` を渡す
    - "not parsed yet." は **parameter override 後の parse 結果がまだ無い過渡状態** で、hierarchy reparse で解消されるもの。エラーではなく `!word.Prototype && !word.IsPartialParse && word.Active` のとき `ReparseRequested = true` のみ立てるよう変更 (他の "unfound module" と同じ扱い。prototype / partial parse / 非生成 generate 分岐では何もしない)
    - `AppendLabel` (hover の port ラベル) も `ProjectProperty.DefinitionNameSpace` で解決していたため `@project` では常に失敗していた → `GetInstancedBuildingBlockProject()` で対象プロジェクトを取得して解決するよう修正
    - `@project` 解決成功時も無条件に `ReparseRequested = true` を立てており、編集のたびに instance 階層全体の再 parse を誘発していた → `instancedModule == null` (未 parse で解決不能) の場合のみ立てるよう変更
  - 修正 (`Verilog/Items/ProgramInstantiation.cs`): 同一パターンの "not parsed yet." を同じ扱いに変更。`AppendLabel` の program 解決も対象プロジェクト経由に修正
  - 検証: `dotnet build CodeEditor2VerilogPlugin/CodeEditor2VerilogPlugin/CodeEditor2VerilogPlugin.csproj -clp:ErrorsOnly` → 0 errors (548 warnings は既存)。RtlEditor2.Desktop.csproj 全体ビルドの MSB3027/MSB3021 は稼働中の RtlEditor2.Desktop / Visual Studio による DLL ロックで本変更と無関係
  - コミット: CodeEditor2VerilogPlugin `e10f670`、メイン `1a15699` (submodule pointer 更新)
  - メモ: サブモジュール内 `Global.cs` の変更 (コメントアウト整理) は本タスク外のためコミットから除外 (作業ツリーに残置)
  - Next: エディタ上で他プロジェクトの module を `#(...)` 付き + `// @project <name>` で instance したときに "not parsed yet." が出ないこと / hover で port ラベルが出ること / 編集時に不要な全階層 reparse が走らないこと の確認

- read_file tool のサイズ上限をプロパティ化し、上限超過時は内容を返さずアラートのみ返す → 実装完了 (ビルド成功、コミット済み)
  - ユーザ要求: `CodeEditor2/CodeEditor2/LLM/Tools/ReadFile.cs` の read_file tool に「読み込みファイルサイズの上限」を決めるプロパティを持たせ、上限超過時はアラートを返してファイル内容は返さない
  - 変更前: `private const int MaxFileBytes = 10 * 1024 * 1024;` の固定値で、しかも **全体読み込み時のみ** チェック (`hasRange` があると上限チェックをスキップ) していた
  - 変更 (`ReadFile.cs` のみ):
    - `public const int DefaultMaxFileBytes = 10 * 1024 * 1024;` を新設 (既定値)
    - `private int maxFileBytes` + `public int MaxFileBytes { get; set; }` を新設。0 以下を設定すると既定値にフォールバック
    - 全体読み込み時: 従来どおり読む前に `FileInfo.Length` で上限判定 (`BuildTooLargeAlert(...)`)
    - 範囲指定時: 実際に返す範囲の UTF-8 バイト数 (`Encoding.UTF8.GetByteCount(line) + 1` の累積) で上限判定し、超過時は内容を返さずアラート (従来は範囲指定なら上限チェックなしだった)
    - `BuildTooLargeAlert(path, actualBytes, hasRange)` を新設: `[WARNING] read_file: the content was NOT returned.` + path / size / limit + 「start_line / end_line で範囲を狭める」「search_files で該当箇所を探す」という誘導文を返す (内容は一切返さない)
    - `FormatBytes(long)` helper を新設 (bytes / KB / MB / GB 表示)
    - LLM 向け `[Description]` にサイズ上限の存在と対処方法を追記
  - 検証: `dotnet build CodeEditor2/CodeEditor2/CodeEditor2.csproj -clp:ErrorsOnly` → 0 errors (176 warnings は既存)。`RtlEditor2.Desktop.csproj` 全体ビルドの MSB3027/MSB3021 は稼働中の RtlEditor2.Desktop / Visual Studio による DLL ロックで本変更と無関係
  - Next: エディタ上で (1) 上限を小さく設定したとき大きいファイルで警告のみ返る (2) 範囲指定でも上限超過時に警告のみ返る (3) 通常サイズのファイルは従来どおり内容が返る ことの確認

- CodeEditor2LiveMarkdownPlugin のプレビューで Mermaid がダークテーマのままになる問題 → 修正完了 (ビルド成功、コミット済み)
  - ユーザ要求: プレビュー白背景化は完了したが Mermaid の描画がダークテーマのまま。プレビューだけ light テーマにしたい
  - 根本原因: 前回の白背景化で `ThemeVariantScope(RequestedThemeVariant = Light)` を導入したが、Mermaid の色はテーマバリアントでは切り替わらなかった
    - `avares://LiveMarkdown.Avalonia.Mermaid/Styles.axaml` の `MermaidPresenter` セッターはすべて `{DynamicResource ForegroundColor / BorderColor / CardBackgroundColor / SecondaryCardBackgroundColor / FontSize*}` を参照
    - これらキーの実体は `avares://LiveMarkdown.Avalonia/Defaults.axaml` が持つダーク向けの固定値 (`ForegroundColor`=White / `BorderColor`=`#3dffffff` / `CardBackgroundColor`=`#15000000` / `SecondaryCardBackgroundColor`=`#99000000` / `CodeInlineColor`=`#ffd7ba7d`)
    - `CodeEditor2/App.axaml` はこの Defaults.axaml を通常の ResourceDictionary (ThemeDictionaries ではない) としてアプリ全体にマージしているため、`ThemeVariantScope` のテーマ切替では値が変化しない
    - さらに `MermaidPresenter` の `ArrowFill` / `LineStroke` / `ThickLineStroke` / `DottedLineStroke` は Styles.axaml で参照されておらず、コントロール既定値 (White) のまま → 白背景で矢印・コネクタ線が不可視
  - 対応1 (`Views/PreviewControl.axaml.cs`): `markdownScope` に `Resources = CreateLightPaletteOverrides()` を追加。ThemeVariantScope 直下で同キーを light 値に上書き (スコープ限定なので Chat / 他画面の dark パレットは不変)
    - `ForegroundColor` `#FF1F2328` / `BorderColor` `#FFD0D7DE` / `CardBackgroundColor` `#FFF6F8FA` / `SecondaryCardBackgroundColor` `#FFEAEEF2` / `CodeInlineColor` `#FF953800` / `QuoteBorderColor` `#FFD0D7DE`
  - 対応2 (`Views/PreviewControl.axaml.cs`): `ApplyPreviewStyles(markdownScope.Styles)` を新設しコンストラクタから呼ぶ。`MermaidPresenter` の `ArrowFill` / `LineStroke` / `ThickLineStroke` / `DottedLineStroke` を `#FFB6BFCA` に設定 (Styles.axaml で未参照の既定白ブラシを補正)
  - 対応3 (`CodeEditor2LiveMarkdownPlugin.csproj`): `LiveMarkdown.Avalonia.Mermaid` 2.4.3 の PackageReference を追加 (`MermaidPresenter` の StyledProperty を参照するため。従来は AjkAvaloniaLibs 経由の推移参照のみ)
  - 実装上の注意: `StyledElement.Styles` は読み取り専用のため `Styles = ...` 代入は不可 (`markdownScope.Styles.Add(...)` を使う)。またプラグイン内に `pluginLiveMarkdown.Style` クラスが存在し `Avalonia.Styling.Style/Setter/Styles` と名前衝突するため完全修飾名で記述
  - 検証 (Avalonia Headless の使い捨て検証プロジェクトを作成し、検証後に `git clean` で削除):
    - ダークアプリ + スコープ上書きなし → `Foreground=White` / `NodeFill=#15000000` / `NodeStroke=#3dffffff` (バグ再現)
    - ダークアプリ + `ThemeVariantScope(Light)` のみ → 同じダーク値 (テーマバリアントだけでは変わらないことを実証)
    - ダークアプリ + 今回の構成 → `Foreground=#ff1f2328` / `NodeFill=#fff6f8fa` / `NodeStroke=#ffd0d7de` / `LineStroke`=`ArrowFill`=`#ffb6bfca` / `GroupHeaderFill=#ffeaeef2` (light パレット化を確認)
    - キー未上書き時のアプリ既定へのフォールバックも併せて確認 (スコープ上書きは未指定キーを壊さない)
  - ビルド成功 (CodeEditor2LiveMarkdownPlugin.slnx: 0 errors / RtlEditor2.Desktop.csproj: 0 errors)
  - コミット: CodeEditor2LiveMarkdownPlugin `4c60078`、メイン `06cbba4` (submodule pointer 更新)
  - メモ: `CodeEditor2` サブモジュール (modified) / `RtlEditor2.Desktop/Program.cs` / `SystemVerilogLanguageServer.Tests/DebugAssignmentPatternTests.cs` は本タスク外のため除外
  - Next: エディタ上で .md ファイルを開き、mermaid コードブロック (flowchart / sequenceDiagram 等) が白背景に濃色文字・可視矢印で描画されることの確認

- CodeEditor2LiveMarkdownPlugin のプレビューを白背景化 → 実装完了 (ビルド成功、コミット済み)
  - ユーザ要求: `CodeEditor2LiveMarkdownPlugin` のプレビューのバックを白バックにする
  - 調査: プレビュー本体は `CodeEditor2LiveMarkdownPlugin/.../Views/PreviewControl.axaml.cs` が生成する `AjkAvaloniaLibs.Controls.LiveMarkdownControl` (チャット表示 `CodeEditor2/LLM/MarkdownTextItem.cs` と共用のため共通コントロール自体は変更しない方針)。アプリは `CodeEditor2/App.axaml` で `RequestedThemeVariant="Dark"` のため、背景だけ白にすると markdown の文字色が白のままで不可視になる
  - 変更 (`Views/PreviewControl.axaml.cs` のみ、+25/-1):
    - `ThemeVariantScope markdownScope` を新設し `RequestedThemeVariant = ThemeVariant.Light` を設定 → プレビュー配下だけ Light テーマの前景色 (濃色文字) になる
    - `Border backgroundBorder` を新設し `Background = new SolidColorBrush(Colors.White)` で白背景を描画
    - `OnInitialized` で `markdown` → `markdownScope.Child` → `backgroundBorder.Child` → `Content` の順に組み立て (従来の `Content = markdown` を置換)
  - 検証: `CodeEditor2LiveMarkdownPlugin.slnx` ビルド 0 errors (警告 1) / `RtlEditor2.Desktop.csproj` ビルド 0 errors (警告 590)
  - コミット: CodeEditor2LiveMarkdownPlugin `a40f287`、メイン (submodule pointer 更新 + state.md)
  - メモ: `RtlEditor2.Desktop/Program.cs` の作業ツリー変更、`SystemVerilogLanguageServer.Tests/DebugAssignmentPatternTests.cs` は本タスク外のため除外

- assignment pattern (`DataObjects/AssignmentPattern.cs`) の値を parse 時にチェックするよう変更 → 実装完了 (ビルド成功、sv-tests 1033 合格 / 1 失敗 (既知の環境依存のみ)、コミット済み)
  - ユーザ要求: `AssignmentPattern.cs` の値のチェックは、後で行うのではなく、parse 時に `DataObject? lhs` をもらって parse 時に行う
  - 変更前: `CheckPattern(word, lhs)` を public メソッドとして parse 完了後に呼び出し元 (`Variable.ParseDeclaration` / `BlockingAssignment` / `NonBlockingAssignment`) が別パスで実行。struct 配列 C-like pattern の検出はさらに `Variable.checkStructArrayAssignmentPattern` という別 helper で実施 (二重管理)
  - 変更 (`Verilog/DataObjects/AssignmentPattern.cs`):
    - `ParseCreate(word, nameSpace, lValue, patternMode, DataObject? lhs)` オーバーロード新設。既存の 4 引数版は `lhs = null` で委譲 (cast 経由の typed pattern / case pattern / 入れ子 pattern は lhs なし)
    - parse の末尾 (`}` 消費後) で `CheckPattern(word, lhs)` を inline 実行 (`patternMode` 時は skip)。lhs は呼び出し元から渡された解決済み対象 DataObject
    - パターン全体の `Reference` を parse 内で設定 (`WordReference.CreateReferenceRange(beginReference, word.GetReference())`) し、診断位置が `'{ ... }` 範囲を指すようにした
    - `CheckPattern` を `private` 化 (parse からのみ到達可能)
    - `Variable.checkStructArrayAssignmentPattern` を `CheckPattern` 内に統合 (array of structs の C-like flattened 検出)。`getFlattenedMemberCount` helper を新設
  - 呼び出し元の変更:
    - `Variable.cs`: `AssignmentPattern.ParseCreate(word, nameSpace, false, false, variable)` に宣言変数を渡す。`checkStructArrayAssignmentPattern` / `CheckPattern` の事後呼び出しと helper 本体を削除
    - `BlockingAssignment.cs`: `ParseCreate(..., Items.ContinuousAssign.getAssignedDataObject(lExpression))` に変更し事後チェックを削除
    - `NonBlockingAssignment.cs`: 同上 (事後 `CheckPattern` 呼び出しを削除)
    - `VariableAssignment.cs`: 連続代入 (`assign x = '{...}`) 経路にも lhs を渡す分岐を追加 (従来は `Expression.ParseCreate` 経由でチェックなし)
  - 不要コード削除: `Expressions.AssignmentPattern.CheckPattern()` (未使用の空 stub) を削除
  - 検証 (DebugAssignmentPatternTests.cs 一時追加、コミット除外):
    - 正例 (struct positional / keyed / default key / unpacked array / repetition / nested struct array) → エラーなし
    - 負例 (struct 要素数不一致 / 未知メンバー / unpacked array 要素数不一致 / scalar 複数要素 / associative の positional / struct 配列 C-like) → 期待どおり各 1 件
    - blocking / nonblocking 代入経路でも parse 時に検出されることを確認
  - sv-tests 全体: 1033 合格 / 1 失敗 (`5.6.4--compiler-directives-include` の `/dev/null` 環境依存のみ)、regression なし
  - ビルド成功 (CodeEditor2VerilogPlugin.csproj / SystemVerilogLanguageServer.Tests.csproj / RtlEditor2.Desktop.csproj, 0 errors)
  - コミット: CodeEditor2VerilogPlugin `e6526ac`、メイン (submodule pointer 更新)

- assignment pattern (`DataObjects/AssignmentPattern.cs`) の右辺使用時に左辺型で詳細 syntax check → 実装完了 (ビルド成功、sv-tests 1032 合格 / 1 失敗 (既知の環境依存のみ)、コミット済み)
  - ユーザ要求: `Verilog/DataObjects/AssignmentPattern.cs` を右辺で使用した場合、左辺のデータタイプをもらって詳細 syntax check を行う
  - 対象 (右辺で `'{...}` が使われる呼び出し元): `Variable.ParseDeclaration` (変数宣言の初期化) / `BlockingAssignment.ParseCreateAfterAssignmentOperator` / `NonBlockingAssignment.ParseCreateAfterAssignmentOperator`
  - 実装 (`DataObjects/AssignmentPattern.cs`): `public void CheckPattern(WordScanner word, DataObject? lhs)` を新設 (IEEE 1800-2017 10.9 / 7.9.11 / 7.2.2 / 5.10)
    - LHS 型解決: `lhs.DataType` を `UserDefinedType.OriginalDataType` で展開 (typedef struct / パラメータ付き typedef 対応、循環防御上限 32)
    - 構造体 (packed/unpacked struct, unpacked array でない場合): positional pattern は要素数 = メンバー数、keyed pattern はキーが `member_identifier` (構造体メンバー名) であることを検証。キーは `default` / `[index]` / assignment_pattern_key (simple_type) を除外し、メンバー名らしい識別子のみを対象 (誤検出防止、array pattern key は array_pattern_key として合法)
    - unpacked array / associative array / dynamic array / queue: keyed pattern は不定形のため検証せず、positional pattern は要素数 = 固定サイズ (UnPackedArray.Size / Queue.Size) を検証。associative array の positional pattern は「index / default キーが必要」を検出。struct 要素の array は `Variable.checkStructArrayAssignmentPattern` (既存の C-like 平坦 pattern 検出) に委譲し二重報告を回避
    - scalar / vector: positional pattern の複数要素を「too many elements」で検出、keyed pattern も同様に検出
    - `hasUnpackedArray` を先に判定することで `packed struct` の unpacked array (例 `ms_t ms[1:0]`) を array 経路に振り分け
    - 検証は `word.Prototype || word.CompletionContext != null` では skip (prototype / partial parse の共有 name space 汚染防止)
  - 呼び出し元の変更:
    - `Variable.cs`: 既存の `checkStructArrayAssignmentPattern` 呼び出しの後に `(exp as AssignmentPattern)?.CheckPattern(word, variable);` を追加
    - `BlockingAssignment.cs`: `'{` 分岐を `DataObjects.AssignmentPattern.ParseCreate` の結果を変数に受け、`!word.Prototype && word.CompletionContext == null` のとき `pattern?.CheckPattern(word, Items.ContinuousAssign.getAssignedDataObject(lExpression))` を呼ぶ (LHS は `getAssignedDataObject` で解決)
    - `NonBlockingAssignment.cs`: 従来 `Expressions.AssignmentPattern` (legacy stub, 先頭要素のみ解析) を使っていたのを `DataObjects.AssignmentPattern` に置換し、LHS 型を渡して `CheckPattern` を呼ぶ (指摘の「右辺で使用した場合」に該当する経路が正しく詳細解析されるようになった)
  - 検証 (DebugAssignmentPatternTests.cs 一時追加、コミット除外):
    - struct positional / struct keyed / struct default key / unpacked array / repetition pattern / associative default key → エラーなし (正例)
    - struct 要素数不一致 (3 vs 2) / struct 未知メンバー (`c:`) / unpacked array 要素数不一致 (3 vs 8) / scalar 複数要素 / associative array の positional → 期待どおりエラー 1 件ずつ
  - sv-tests 全体: 1032 合格 / 1 失敗 (1033 中)。失敗は `5.6.4--compiler-directives-include.sv` (`/dev/null` 環境依存) のみで regression なし (着手前も 1031〜1032 合格 / 1〜2 失敗の既知のみ)
  - ビルド成功 (CodeEditor2VerilogPlugin.csproj, 0 errors)
  - コミット: CodeEditor2VerilogPlugin `11214dd`、メイン `e1c9f88` (submodule pointer 更新)
  - メモ: `SystemVerilogLanguageServer.Tests/DebugAssignmentPatternTests.cs` は検証用のためコミットから除外 (作業ツリーに残置)

- SimulationSetup: parameter 付き instance + `generate if` で無効化した module が unfound 扱いになる問題 → 修正完了 (ビルド成功、コミット済み)
  - ユーザ報告: `SimulationSetup.cs` の hierarchy 走査で parameter 付き instance した中で、そのパラメータを使って `generate if` でインスタンス B を無効化したとき、インスタンス B のモジュールが unfound 扱いになる
  - 原因 (`Verilog/Items/ModuleInstantiation.cs` L237-251): `instancedModule == null` の分岐で、`word.RootParsedDocument.UnfoundModules` への登録が **prototype パス / partial parse / non-generated generate 分岐** を問わず無条件に実行されていた
    - prototype パス (実装前に走る解析パス) では forward 参照の module が未登録のため、まだ解決できる module を「unfound」として記録
    - `generate if` で非生成分岐 (`word.StartNonGenerated()` 中、`word.Active == false`) の instance も module が未登録のため unfound に記録
    - Add は重複排除のみで real パス (登録済み module) になってもクリアされないため、stale な unfound 記録が `ParsedDocument.UnfoundModules` に残り、`SimulationSetup.searchHier` (L216-220) がそれを拾って `setup.UnfoundModules` に登録 → `Create()` が null を返し simulation 起動が拒否されていた
  - 修正: 記録・ログ・`ReparseRequested = true` を `!word.Prototype && !word.IsPartialParse && word.Active` の real パス時のみに限定 (`word.AddError` 自体は `WordScanner.AddError` 内部で prototype / partial parse を抑制済みのため変更なし)
  - 検証: CodeEditor2VerilogPlugin.csproj ビルド 0 errors
  - コミット: CodeEditor2VerilogPlugin `2415f4a`、メイン (submodule pointer 更新 + state.md)
  - メモ: `RtlEditor2.Desktop/Program.cs` の作業ツリー変更は本タスク外のため除外。`SystemVerilogLanguageServer.Tests/DebugTypeCheckTests.cs` (検証用) は残置

- sv-tests NEG-NOT-REJECTED 残件の片付け (第3弾: extern constraint / 6.5 代入) → **3 件解消済み (コミット済み、ビルド・テスト確認済み)**
  - ユーザ要求: NEG-NOT-REJECTED 項目の実装を進める
  - **解消 1 (`18.5.1--explicit-external-constraint_1`)**: `ConstraintDeclaration` に `IsExtern` / `IsExternImplemented` / `Reference` / `AddExternNotDefinedError()` を新設。`ClassItem.cs` の `extern constraint` 分岐で `IsExtern=true` + NamedElements 登録。`ConstraintDeclaration.ParseCreate` の out-of-block 定義 (`constraint a::c { ... }`) で該当 prototype の `IsExternImplemented=true`。`Root.checkExternConstraintsImplemented` を `ParseCreate` 末尾に追加し未定義の extern constraint を AddError (IEEE 1800-2017 18.5.1)
  - **解消 2-3 (`6.5--variable_multiple_assignments` / `6.5--variable_mixed_assignments`)**: `DataObject` に `ContinuousAssigned` / `ProceduralAssigned` フラグを新設。`ContinuousAssign.checkContinuousAssignmentConflict` で同一変数への多重 continuous assignment と continuous + procedural 混在を AddError。`BlockingAssignment` / `NonBlockingAssignment` に `markProceduralAssignment` を追加し procedural 代入を記録 (IEEE 1800-2017 6.5)。`getAssignedDataObject` は `ContinuousAssign` の internal helper を共用
  - **解消 4 (`10.3--proc-assignment--bad`)**: `BlockingAssignment` に `checkProceduralNetAssignment` を追加。blocking 代入 (`=`) の lvalue が `DataObjects.Nets.Net` の場合に AddError ("it shall be illegal to procedurally assign to a net"、IEEE 1800-2017 10.3 / Table 10-1)
  - 検証: CodeEditor2VerilogPlugin.csproj / SystemVerilogLanguageServer.Tests.csproj ビルド 0 errors。sv-tests 1032 合格 / 2 失敗 (既知のみ、regression なし)。10.6.1--assign-deassign / 10.6.2--force-release の regression も回避。report から 18.5.1--explicit-external-constraint_1 / 6.5--variable_multiple_assignments / 6.5--variable_mixed_assignments / 10.3--proc-assignment--bad の [NEG-NOT-REJECTED] が消滅
  - コミット: CodeEditor2VerilogPlugin `f63cd2a` (extern constraint) / `a76f08f` (6.5 代入) / `cb393ca` (10.3 net)、メイン (submodule pointer + state.md)
  - メモ: `RtlEditor2.Desktop/Program.cs` の作業ツリー変更は本タスク外のため除外。`SystemVerilogLanguageServer.Tests/DebugTypeCheckTests.cs` (検証用、extern constraint / net 代入ケース追加) は残置
  - 試行して撤回: `NonBlockingAssignment` への net 代入検出 (14.3--clocking-block-signals-error 狙い)。non-ANSI 出力ポート (`output q;` + `logic q;` 再宣言) が net 解決のままとなり 10.6.1/10.6.2 が regression。非ANSIポート再宣言を変数として扱う設計変更が必要なため保留 (10.3 の blocking 経路のみでは regression なし)
  - 試行して撤回: `11.4.14.3--unpack_stream_inv` (stream wider than target)。`StreamingConcatenation.ComputeStreamBitWidth` を追加し `StreamExpression` の幅を合算 (デバッグで 96 が正しく計算されることを確認)。ただし `int d = {<<{a,b,c}};` の RHS を `Expression.ParseCreate` が返す Expression の `BitWidth` が null のため Variable の幅チェックに到達しない (`Expression.BitWidth` は `Primary` の値と非同期の箇所があり、streaming concat の Expression ラッパーへの幅伝播が未整備)。`DataObjectReference` の幅設定に int 型フォールバックを追加しても解決せず、Expression→Primary の BitWidth 伝播設計に踏み込む必要があるため保留
  - **残 NEG-NOT-REJECTED (report 掲載分)**: `18.17.6--aborting-productions-break-and-return_2_fail` / `8.26.6.3--diamond_relationship_parametrized` / `8.26.6.2--parameter_type_conflict_unresolved` / `11.4.14.3--unpack_stream_inv` / `14.3--clocking-block-signals-error` (non-ANSI 出力ポート再宣言の設計課題) / `8.25.1--parametrized_class_invalid_scope_resolution`

- sv-tests NEG-NOT-REJECTED 残件の片付け (第2弾: fork 系) → **2 件解消済み (コミット済み、ビルド・テスト確認済み)**
  - ユーザ要求: 中断中の実装を進める
  - 対象: `9.3.3--fork_return` (fork 内 return) / `13.4.4--fork-invalid` (function 内 fork join/join_any)
  - **解消 1 (`9.3.3--fork_return`)**: `WordScanner` に fork 深度 `forkDepth` / `InFork` / `EnterFork()` / `ExitFork()` を新設 (`Clone` で深度継承)。`ParallelBlock.parseParallelBlock` / `parseNamedParallelBlock` の statement ループを try/finally で `EnterFork`/`ExitFork`。`JumpStatement.ReturnStatement.ParseCreate` で `word.InFork` のとき AddError ("return shall not be used within a fork-join block"、IEEE 1800-2017 9.3.3)
  - **解消 2 (`13.4.4--fork-invalid`)**: `ParallelBlock` に `reportIllegalJoinInFunction` helper を新設。join 種別確定後、`nameSpace is Verilog.Function` かつ join 種別が Join / JoinAny の場合に AddError ("only fork-join_none is permitted inside a function"、IEEE 1800-2017 13.4.4)。join_none は許可 (13.4.4--fork-valid は regression なし)
  - 検証: CodeEditor2VerilogPlugin.csproj / SystemVerilogLanguageServer.Tests.csproj ビルド 0 errors。sv-tests 1032 合格 / 2 失敗 (既知のみ、regression なし)。report から 9.3.3--fork_return / 13.4.4--fork-invalid の [NEG-NOT-REJECTED] が消滅 (正しく reject)
  - コミット: CodeEditor2VerilogPlugin `ee704d2`、メイン (submodule pointer + state.md)
  - メモ: `RtlEditor2.Desktop/Program.cs` の作業ツリー変更は本タスク外のため除外。`SystemVerilogLanguageServer.Tests/DebugTypeCheckTests.cs` (検証用) は残置
  - **次の残 NEG-NOT-REJECTED 候補** (report 掲載分): `6.5--variable_multiple_assignments` / `6.5--variable_mixed_assignments` / `11.4.14.3--unpack_stream_inv` / `18.17.6--aborting-productions-break-and-return_2_fail` / `8.26.6.3--diamond_relationship_parametrized` / `18.5.1--explicit-external-constraint_1` / `8.26.6.2--parameter_type_conflict_unresolved` / `10.3--proc-assignment--bad` / `14.3--clocking-block-signals-error` / `8.25.1--parametrized_class_invalid_scope_resolution`

- sv-tests NEG-NOT-REJECTED 残件の片付け (第1弾) → **7 件解消済み (コミット済み、テスト・ビルド確認済み)**
  - ユーザ要求: NEG-NOT-REJECTED の残件を片付ける
  - 進捗: NEG-NOT-REJECTED **20 件 → 13 件** (7 件解消)。ビルド 0 errors、sv-tests 1032 合格 / 2 失敗 (既知のみ、regression なし)
  - 作業ツリー: CodeEditor2VerilogPlugin サブモジュール 17 ファイル変更 (+446/-92)、すべて本タスク由来
  - コミット: CodeEditor2VerilogPlugin `d0c2948` (本タスク本体) / CodeEditor2AiPlugin `db5bcf4` (model metadata) + `3b15ab7` (AjkAvaloniaLibs pointer) / メイン `f48ebe2` (submodule pointer + Program.cs + state.md)
  - **解消 1 (前ターン実装を確定)**: `22.5.1--define-expansion_23` — `Verilog/WordScanner.cs` `compilerDirectiveNames` HashSet + `parseDefine` でコンパイラ指令名の再定義検出 (22.5.1)
  - **解消 2 (前ターン実装を確定)**: `8.26.5--invalid_interface_instantiation` — `Verilog/Statements/BlockingAssignment.cs` で InterfaceClassVariable への `new` を検出 (8.26.5)
  - **解消 3-5 (前ターンのバグを修正)**: `18.8--...rand_mode_4` / `18.9--...constraint_mode_1` / `18.6.3--behavior-of-randomization-methods_4`
    - 原因: root-level class は prototype→real の 2 パスで **同一 `class_` インスタンス**を使い回すため (Class.cs)、prototype パスで `Replace(name, function)` すると real パスの `is BuiltInMethod` 判定が成立しなかった
    - 修正 (`Verilog/Function.cs`): prototype パスで既存が `BuiltInMethod` の場合は **置換せず据え置き**、real パスでのみ判定 + 報告 (コメントで経緯明記)
    - 修正 (`Verilog/BuildingBlocks/Class.cs`): 判定 helper `Class.IsNonOverridableBuiltInMethod` を移設 (暗黙 built-in を保有する側に責務を寄せる)。対象: randomize / srandom / rand_mode / constraint_mode / get_randstate (pre/post_randomize は override 可)
    - 検証: 3 件すべてで Error 検出を確認。`18.6.2--post-randomize_method_0` は override 可のためエラーなし (正しい)
  - **解消 6**: `22.3--resetall_illegal` (設計要素内 `resetall` は illegal、IEEE 1800-2017 22.3)
    - 修正 (`Verilog/WordScanner.cs`): design element 入れ子深度 `designElementDepth` / `InDesignElement` / `EnterDesignElement()` / `ExitDesignElement()` を新設。`Clone` で深度を引き継ぐ。`parseCompilerDirective` の `` `resetall `` で `InDesignElement` なら `AddError`
    - 修正 (横展開): `EnterDesignElement/ExitDesignElement` (try/finally) を Module / Interface / Package / Program / Class / Checker / Primitive の body parse に適用
    - 検証: `22.3--resetall_illegal` で Error 検出、`22.3--resetall_basic` (module 外) はエラーなし
  - **解消 7-9**: `18.5.4--distribution_2` / `18.5.14--soft-constraints_2` / `18.5.10--variable-ordering_1` (randc 変数への dist / soft / solve before は illegal、18.5.4 / 18.5.14 / 18.5.10)
    - 修正 (`Verilog/DataObjects/DataObject.cs`): `RandomQualifier` プロパティ + `IsRandc` を新設
    - 修正 (`Verilog/DataObjects/Variables/Variable.cs`): `ParseDeclaration` に `randomQualifier` 引数オーバーロードを追加し、宣言された DataObject に記録 (real パスの preDefined にも反映)
    - 修正 (`Verilog/Items/ClassItem.cs`): `rand` / `randc` 分岐を新設し class_item_qualifier を消費した上で `randomQualifier` を渡す
    - 修正 (`Verilog/Coverage/ConstraintDeclaration.cs`): helper `ReferencesRandcVariable` / `IsRandcVariable` / `GetSingleIdentifier` を新設し、`dist` / `soft` / `solve ... before` で randc を検出して AddError
    - 検証: 3 件すべてで Error 検出
  - **解消 10**: `typedef_test_28__bad` (forward typedef 未解決、IEEE 1800-2017 6.18)
    - 修正 (`Verilog/ParsedDocument.cs`): `ForwardTypedefDeclaration` クラス + `ForwardTypedefs` リストを新設
    - 修正 (`Verilog/DataObjects/Typedef.cs`): `typedef identifier ;` の forward 宣言時に `ForwardTypedefs` へ登録 (prototype / partial parse は除外)
    - 修正 (`Verilog/BuildingBlocks/Root.cs`): `checkForwardTypedefs` を新設し `ParseCreateAsync` 末尾で検証 (Typedef / Class / InterfaceClass 以外は AddError)
    - 検証: `typedef_test_28__bad` で Error 検出、`typedef_test_0` (正しい forward typedef) は regression なし
  - 検証コマンド: `dotnet build SystemVerilogLanguageServer.Tests/...csproj -clp:ErrorsOnly` (0 errors) / `dotnet test --filter "FullyQualifiedName~SvTestsParserTests"` (1032 合格 / 2 失敗 = 既知 5.6.4--include 環境依存 + 24.3--program offset drift)
  - 一時ファイル: `SystemVerilogLanguageServer.Tests/DebugTypeCheckTests.cs` (検証用、コミット除外・作業ツリー残置)。`CodeEditor2AiPlugin` (modified) / `RtlEditor2.Desktop/Program.cs` は本タスク外
  - **残 NEG-NOT-REJECTED 13 件**: `11.4.14.3--unpack_stream_inv` (stream wider than target) / `6.5--variable_multiple_assignments` / `6.5--variable_mixed_assignments` (多重・混在 continuous assignment) / `18.17.6--aborting-productions-break-and-return_2_fail` / `8.26.6.3--diamond_relationship_parametrized` / `18.5.1--explicit-external-constraint_1` / `8.26.6.2--parameter_type_conflict_unresolved` / `13.4.4--fork-invalid` (function 内 fork join_any) / `10.3--proc-assignment--bad` / `14.3--clocking-block-signals-error` / `8.25.1--parametrized_class_invalid_scope_resolution` / `9.3.3--fork_return` (fork 内 return)
  - **次に着手予定だった項目 (未実装)**: `9.3.3--fork_return` (fork 内 return) / `13.4.4--fork-invalid` (function 内 fork join_any)
    - 調査済み: `Verilog/Statements/JumpStatement.cs` の `ReturnStatement.ParseCreate`、`Verilog/Statements/ParallelBlock.cs` の `JoinVariant` enum (Join / JoinAny / JoinNone) と `JoinType` プロパティ
    - 実装方針案: (1) `WordScanner` に fork 深度を追加し、`ReturnStatement.ParseCreate` で fork 内なら AddError (9.3.3)。(2) `Function` 内で `fork ... join_any` / `join` を検出したら AddError、`join_none` は許可 (13.4.4)
  - **Next**: (1) `9.3.3--fork_return` 実装 → (2) `13.4.4--fork-invalid` 実装 → (3) 残候補を順次 → (4) ビルド・sv-tests 全体 regression 確認 → (5) コミット (`DebugTypeCheckTests.cs` は除外)

- sv-tests 未実装項目 (D) assertion 系 → 分類完了・対応不要と判明 (ハーネス分類修正、コミット済み)
  - ユーザ要求: sv-tests の現状 fail している要実装項目のうち (D) assertion 系を進める
  - 調査: (D) の候補 3 件 (`16.10--property-local-var-fail` / `16.10--sequence-local-var-fail` / `16.15--property-disable-iff-fail`) はいずれも `:type: simulation` の negative test で、`should_fail_because` の理由 (pipeline increments value by 4 but property expects incrementation by 3 / disable iff uses wrong reset polarity) は**シミュレーション実行時のアサーション評価失敗**。構文・elaboration は正常なため parser で reject するのは誤り (対応する positive test は合格済み)
  - 結論: (D) は parser 実装課題ではなく、テストハーネスの negative 分類の問題だった。`:type: simulation` の negative test を `[SIMULATION-ONLY]` として `[NEG-NOT-REJECTED]` から分離
  - 修正: `SvTestsParserHarness.IsSimulationOnlyTest` 新設 (`:type: simulation` メタデータ判定)。`SvTestsParserTests.ParseSvTestFile` の negative 分岐で、errorCount==0 のとき simulation-only なら `[SIMULATION-ONLY]` を記録 (parser 実装 gap の `[NEG-NOT-REJECTED]` と区別)
  - 効果: 対象 3 件 (`16.10` x2 / `16.15`) + `11.9--tagged_union_member_access_inv` が `[SIMULATION-ONLY]` に再分類され、`[NEG-NOT-REJECTED]` (parser 未実装) の count が減少。(D) の「要実装項目」は 0 件 (全て simulation 実行時失敗で parser 対象外)
  - 検証: SystemVerilogLanguageServer.Tests.csproj ビルド 0 errors。sv-tests 全体 1083 合格 / 3 失敗 (既知のみ、regression なし)
  - コミット: メイン (SvTestsParserHarness.cs / SvTestsParserTests.cs)。コード変更なし
  - メモ: `DebugTypeCheckTests.cs` (B/C 検証ケース) は検証用のためコミットから除外 (作業ツリーに残置)

- sv-tests 未実装項目 (C) class 抽象性・制約系 → 一部実装完了 (4件解消、ビルド成功、テスト合格、コミット済み)
  - ユーザ要求: sv-tests の現状 fail している要実装項目のうち (C) class 抽象性・制約を進める
  - 背景: (C) の 6 項目 (`class_member_test_5` / `8.21--abstract_class_inst` / `8.26.6.1--name_conflict_unresolved` / `8.26.6.2--parameter_type_conflict_unresolved` / `8.26.6.3--diamond_relationship_parametrized` / `18.5.2--pure-constraint_2`) は全て `[NEG-NOT-REJECTED] 0 errors` だった
  - 解消1 (class_member_test_5): `MethodPrototype.ParseCreateWithPureVirtual` — 非 virtual class 内の `pure virtual` をエラー ("pure virtual methods can only be declared in a virtual class"、IEEE 1800-2017 8.3/8.21)。`Class.IsVirtual` を参照
  - 解消2 (8.21--abstract_class_inst): `BlockingAssignment.parseCreateClassNewAssignment` — abstract (`virtual`) class のインスタンス化 (`new`) をエラー ("an abstract class shall not be instantiated"、8.21)。`class_` を isDynamicArrayNew ブロック外で宣言するよう修正
  - 解消3 (18.5.2--pure-constraint_2): `ConstraintDeclaration.IsPure` プロパティ新設 + `MethodPrototype` の `pure constraint` 分岐 (ParseCreate で IsPure=true 登録) + `Class.checkPureConstraintsImplemented` — 非 virtual 派生 class が継承した pure constraint を実装していない場合にエラー (18.5.2)。extends チェーンを遡り、非 pure の同名 constraint 再宣言を実装とみなす
  - 解消4 (8.26.6.1--name_conflict_unresolved): `Class.checkInterfaceClassMethodNameConflict` — implements した複数 interface class で同名メソッドのシグネチャ (戻り型 + port 型/方向) が異なる場合にエラー ("unresolved interface class method name conflict"、8.26.6.1)。`EnumerateInterfaceClassAndBases` (cycle-safe BFS) + `buildMethodSignature` helper。positive の `name_conflict_resolved` (同名・同シグネチャ) はエラーにしない
  - 未対応 (今回範囲外): 8.26.6.2--parameter_type_conflict_unresolved / 8.26.6.3--diamond_relationship_parametrized。interface class extends の `#(...)` パラメータ特殊化の型同一性判定 (parameter_value_assignment の型情報保持 + 特殊化の区別) が必要で、現状 `word.SkipToKeyword(")")` で消費のみのため実装リスク高。後続課題
  - 検証: CodeEditor2VerilogPlugin.csproj / SystemVerilogLanguageServer.Tests.csproj / RtlEditor2.Desktop.csproj ビルド 0 errors。Debug_TypeCheck で解消4件のエラー生成 + name_conflict_resolved がエラーなしを確認。sv-tests 全体 1083 合格 / 3 失敗 (既知: 5.6.4--include 環境依存 / 24.3--program offset drift / InMemoryCore_CompletionFromRealParser 既存)。regression なし
  - コミット: CodeEditor2VerilogPlugin `9b9a0d4` (4 files, +199/-1)、メイン (submodule pointer 更新)
  - メモ: `DebugTypeCheckTests.cs` (C 項目の検証ケース追加) は検証用のためコミットから除外 (作業ツリーに残置)

- sv-tests 未実装項目 (B) 型チェック系 7件 → 実装完了 (ビルド成功、テスト合格、コミット済み)
  - ユーザ要求: sv-tests の現状 fail している要実装項目のうち (B) 型チェック系を実装する
  - 背景: sv_tests は loose モード (negative test は diagnostic 記録のみ、fail にしない) のため、(B) の項目は全て `[NEG-NOT-REJECTED] 0 errors` として残っていた (parser が負例を reject できていない状態)。作業ツリーに前セッションの未コミット実装 (8ファイル / 272 挿入) が存在したため、内容を精査・検証して確定
  - 解消1 (6.19--enum_value_inv): `Enum.parseItem` — sized literal constant のサイズが enum 基底型と異なる場合をエラー (IEEE 1800-2017 6.19.2)。`enum logic [2:0] { Global = 4'h2, Local = 4'h3 }` を reject (4 != 3)
  - 解消2 (6.19.3--enum_type_checking_inv): `BlockingAssignment.checkEnumAssignment` 新設 — enum 変数へのプレーン整数リテラル代入をエラー (`val = 1;` は明示 cast `e'(1)` が必要、IEEE 1800-2017 6.19.3)。enum 変数の lvalue 判定は `getAssignedEnumVariable` (DataObjectReference.OrigainalDataObject の DataType が Enum / UserDefinedType 展開後 Enum)
  - 解消3 (6.19.4--enum_numerical_expr_no_cast): 同 helper — enum 変数への代入/算術代入演算子 (`+=` / `-=` 等) をエラー (6.19.4)。`val += 1;` を reject (`++` / `--` は合法)
  - 解消4 (6.12--real_bit_select_idx): `DataObjectReference.reportRealIndexOperand` 新設 — index 式 (`[ ]` 内) が real 変数参照ならエラー (`b[a]` の a が real、IEEE 1800-2017 6.12)。probe (word.Clone) で index 式を先行解析してトークン消費に影響を与えない
  - 解消5 (variable-slice-zero): `RangeExpression.checkZeroWidthRange` 新設 — indexed part-select (`+:` / `-:`) の幅が定数 0 以下ならエラー (IEEE 1800-2017 11.5.1 / 7.4.3)。`arr_a[1+:c]` (c=parameter 0) を reject
  - 解消6 (5.10-structure-arrays-illegal): `Variable.checkStructArrayAssignmentPattern` 新設 — struct 配列への C-like 平坦 assignment pattern (`ms_t ms[1:0] = '{0, 0, 1, 1};`) をエラー (IEEE 1800-2017 5.10 / 10.9、要素ごとの nested pattern が必要)
  - 解消7 (default-value): `StructType.isMemberDefaultValueIllegal` 新設 — packed struct メンバの個別 default 値 (`bit [3:0] lo = c;`) をエラー (IEEE 1800-2017 7.2.2)。union を含む unpacked struct のメンバも同様
  - 副次解消 (同コミットの2ファイル): 5.7.1--integers-signed-illegal (Number.cs — based number の値部の符号 `8'd-6` をエラー、`-8'd6` は可) / 6.20.5--specparam_inv (Constants.cs — specparam の parameter 参照をエラー)
  - 検証: CodeEditor2VerilogPlugin.csproj / SystemVerilogLanguageServer.Tests.csproj ビルド 0 errors。Debug_TypeCheck で対象 7件すべてでエラー生成を確認。sv-tests 全体 1083 合格 / 3 失敗 (失敗3件は既知: 5.6.4--include 環境依存 / 24.3--program offset drift / InMemoryCore_CompletionFromRealParser 既存)。regression なし。(B) の 7ファイルはレポートから消滅 (NEG-NOT-REJECTED 解消)
  - コミット: CodeEditor2VerilogPlugin `d7e96e4` (8 files, +272/-10)、メイン (submodule pointer 更新)
  - メモ: `DebugTypeCheckTests.cs` は検証用のためコミットから除外 (作業ツリーに残置)。作業ツリーの `CodeEditor2AiPlugin` (modified content) / `RtlEditor2.Desktop/Program.cs` は本タスク外のため除外

- sv-tests 関連 実装項目のまとめ (`memory/svtest_summary.md`) → 作成完了 (コミット済み)
  - ユーザ要求: sv-tests に関係する実装項目をまとめる
  - 方針: `memory/state.md` に点在する sv-tests 関連の実装・修正項目 (テストハーネス / プリプロセッサ / class / constraint / assertion / array / nettype / system task / data type / statement / interface / エラー復帰) をカテゴリ別に整理
  - 成果物: `memory/svtest_summary.md` 新設 (16 セクション)
    - 現状ステータス (1032 合格 / 2 失敗)、テストハーネス、カテゴリ別実装項目、残課題一覧 (NEG-NOT-REJECTED 40件)、主要コミット履歴、メモ
  - コード変更なし (ドキュメントのみ、ビルド不要)。sv-tests に関係する実装履歴を一覧参照できるリファレンスとして整備

- sv-tests 未実装項目の優先度順解決 (第1弾: パーサ POS-ERROR 4件 + プリプロセッサ検証) → 実装完了 (ビルド成功、テスト合格、コミット済み)
  - ユーザ要求: svtest での未実装項目をまとめて、優先度順に解決する
  - 着手前の集計 (全 1034 ファイル): 合格 1028 / POS-ERROR 6 / UVM-SKIPPED 115 / NEG-NOT-REJECTED 53
  - 解消1 (5.6.1--nonescaped-access POS-ERROR): `DataObjectReference.ParseCreate` 冒頭の `ContainsDataObject(word.Text)` が escaped alias を考慮せず即 return していた。`GetDataObject(owner, name)` helper を新設し、`\cpu3` 登録 → `cpu3` 参照 (および逆) を解決 (IEEE 1800-2017 5.6.1)。宣言側キーは `\cpu3` (バックスラッシュ込み) のため `"\` + name" の代替キー参照が必要だった
  - 解消2 (chapter-7/arrays/associative/other.sv POS-ERROR): `int I[*];` (struct メンバの unsized_dimension) が unpacked dimension の式解析経路に落ちて `] expected` 連鎖。`StructType.parseMembers` に `word.NextText == "*"` 分岐を追加し `[ * ]` を消費
  - 解消3 (16.12--property-iff POS-ERROR): `assert property (@(posedge clk) a iff b)` で `iff` が keyword でないため `SequenceExpr` の `DistExpression` が識別子式として消費し "unfound object"。修正2点: (a) `SequenceExpr.ParseCreate` のループ冒頭で property 専用二項演算子 (iff / implies / until / s_until / until_with / s_until_with) を見たら break、(b) `PropertyExpr.ParseCreate` で先頭要素解析後は `ParseBinaryOperator` を SequenceExpr より先に判定
  - 解消4 (8.8--typed_constructor_param POS-ERROR): module 内 declare の class は prototype / real の2インスタンスが生成され、`nameSpace.NamedElements` には prototype 版、`BuildingBlocks` には real 版が残る。parameter port が prototype 版にのみ登録され real 版の method body から解決できず "unfound object"。修正2点: (a) `Class.ParseDeclaration` の real 分岐で prototype 要素を real インスタンスへマージ、(b) `Class.ParseCreate` の class_item 解析ループ前に同一名の先行 Class 要素をマージ、(c) `Constants.ParseCreateParamAssignmentsForPort` の real 分岐で未登録時にパラメータを登録
  - 解消5 (プリプロセッサ指令の引数検証 / NEG-NOT-REJECTED 10件): `WordScanner.parseCompilerDirective` に検証を追加
    - `` `line ``: `parseLineDirective` 新設。number は正整数、filename は文字列リテラル、level は 0/1/2 かつ必須 (22.12--line-illegal-1〜5)
    - `` `timescale ``: `validateTimescaleDirective` 新設。magnitude は 1/10/100、precision は unit 以上に精細。`1 ns / 1 ps` (5トークン) と `100ps/10ps` (1トークン) の両形式に対応 (22.7--timescale-basic-3/4)
    - `` `unconnected_drive ``: `validateUnconnectedDriveArgument` 新設。pull0/pull1 のみ許可 (22.9--unconnected_drive-invalid-1/2)
    - `` `nounconnected_drive ``: 同一行にトークンがあれば引数エラー (22.9--unconnected_drive-invalid-3)
    - `` `pragma ``: pragma_name が同一行にあるか検証 (22.11--pragma-invalid)
    - helper: `getDirectiveLineTokens` (MoveNextUntilEol の行テキストを空白分割) / `getLineEndIndex` / `tryParseTimescale`
  - 解消6 (6.12--real_edge NEG): `EventExpression.ParseCreateSingle` で edge (posedge/negedge/edge) の対象が real 型ならエラー (IEEE 1800-2017 6.12)。helper `isRealType` / `getReferencedDataObjects`
  - 解消7 (6.19--enum_xx_inv / 6.19--enum_xx_inv_order NEG): `Enum.parseItem` で 2-state 基底型 (bit/byte/shortint/int/longint) または基底型未指定 (既定 int は 4-state なので対象外) の enum 名に x/z 値、および x/z 値に続く未代入名をエラー (IEEE 1800-2017 6.19.2)。helper `isFourStateBaseType` / `containsXOrZ` (式文字列に x/z/? を含むか)
  - 解消8 (6.12--real_bit_select_idx NEG の一部): `DataObjectReference` で real 変数への bit select をエラー。helper `isRealVariable` (テスト自体は real を添字に使うケースのため未解消)
  - 解消9 (13.4.1--function-void-return NEG): `ReturnStatement.ParseCreate` で戻り値付き return のとき enclosing nameSpace が `Function` かつ `ReturnVariable == null` (void 宣言) ならエラー (IEEE 1800-2017 13.4.1)
  - 結果: sv-tests **1032 合格 / 2 失敗** (着手前 1028/6)。残る 2 件は既知 (5.6.4--compiler-directives-include は `/dev/null` の環境依存 / 24.3--program はトークナイザ offset drift)。NEG-NOT-REJECTED は **53 → 40** (13件解消)。regression なし
  - ビルド成功 (CodeEditor2VerilogPlugin.csproj / SystemVerilogLanguageServer.Tests.csproj, 0 errors)
  - コミット: CodeEditor2VerilogPlugin `3e0c73e` (POS-ERROR 4件 + プリプロセッサ検証) / `ca12ce4` (enum x/z + real edge) / `7f6cd66` (real bit select) / `df89ba8` (void function return)、メイン `cc0e562` / `33a7a60` / `7db77b3` (submodule pointer 更新)
  - 試行して撤回: 10.3--proc-assignment--bad (net への手続き代入検出)。`BlockingAssignment.ParseCreateAfterAssignmentOperator` に net チェックを入れると `10.6.1--assign-deassign` (`output q;` + `logic q;` の非ANSIポート再宣言) と `10.6.2--force-release` (`force u_flop.q`) が回帰。非ANSIポート net を変数宣言で置換する修正も prototype/real 両分岐で必要となり影響範囲が広いため、回帰ゼロを優先して撤回 (`git checkout`)。再着手時は非ANSIポート再宣言の設計から見直すこと
  - 次候補 (NEG-NOT-REJECTED 残 40件): (B) 型チェック系 (6.19.3--enum_type_checking_inv / 6.19.4--enum_numerical_expr_no_cast / 6.19--enum_value_inv / default-value.sv / variable-slice-zero.sv / 5.10-structure-arrays-illegal / 6.12--real_bit_select_idx) → (C) class 抽象性・制約 (class_member_test_5 / 8.21--abstract_class_inst / 18.5.2--pure-constraint_2 / 8.26.6.x) → (D) assertion (16.10 / 16.15) → (E) その他
  - メモ: 一時デバッグテスト (DebugClassParamTests / DebugDirectiveTests / DebugPropertyIffTests) は検証用のためコミットから除外し作業ツリーに残置。DebugNonescapedTests の追加ケースは checkout で復元

- ChatControl: native (API) tool call の UI 表示 (wait/spinner + 履歴) → 実装完了 (ビルド成功、コミット済み)
  - 症状: pseudo (message) tool call では wait 表示/履歴表示されるが、ネイティブ API tool call (MEAI function-invocation middleware) では表示されなかった
  - 原因: API tool loop は frontend 内 (`OpenRouterChat.GetStreamingResponseAsync` の `UseFunctionInvocation()` middleware) で完結するため、ChatControl が `ToolCallStarted/ToolCallEnded` を受け取れず spinner/tool-result item が生成されなかった
  - 修正1 (CodeEditor2 `ILLMChatFrontEnd.cs`): `ToolCallNotificationEventArgs` (CallId/ToolName/IsStarting/Result) と `event ToolCallNotification` を新設
  - 修正2 (CodeEditor2 `ChatControl.axaml.cs`):
    - `SetModel` で `ToolCallNotification` を購読 (旧 frontend からは解除して二重通知を防止)
    - `Chat_ToolCallNotification` ハンドラを新設: 開始で tool-result item + spinner、終了で result 追記 + spinner 停止
    - `ToolCallStarted` に `insertAboveResult` 引数を追加。native は tool call と最終応答が同一 result item に流れるため、tool-result item を result item の直上に挿入して時系列順を維持
    - `nativeToolResultItems` リストを新設し、turn 終了時に各 item へ footer (token/経過時間) を適用
  - 修正3 (CodeEditor2AiPlugin `OpenRouterChat.cs`):
    - `ToolCallNotification` イベントを実装
    - `RaiseToolCallNotifications` を新設し、streaming update の `FunctionCallContent` (名前確定時に started) / `FunctionResultContent` (finished + result) を通知
    - `FinishReason == ToolCalls` の "blank (Function Call requested)" 疑似 yield を削除 (middleware が turn を継続し最終応答を stream するため、tool call と応答の間に余計な行が挟まるのを防止)
  - ビルド成功 (CodeEditor2.csproj 0 errors / CodeEditor2AiPlugin.csproj 0 errors)。全体ビルドの MSB3027/MSB3021 は稼働中 RtlEditor2.Desktop による DLL ロックで本修正と無関係
  - Next: エディタ上で native function calling (EnableFunctionCalling=true) の tool call 実行時に spinner + tool result 履歴、footer が pseudo と同じように表示されることの確認

- module 外 (ファイルスコープ) の `` `define `` が "duplicate macro name" になる問題 → 修正完了 (ビルド成功、コミット済み)
  - 症状: ファイル先頭など module の外に `` `define A 1 `` を1つ書くだけで "duplicate macro name" エラーが出る (module 内の `` `define `` では出ない)
  - 根本原因: `WordScanner.recheckWord()` がコンパイラ指令を副作用として処理するため、1つの `` `define `` が複数回処理されていた
    - `NextText` プローブ / `MoveNext` / `WordScanner.Clone` のコンストラクタがいずれも `recheckWord()` を呼ぶ
    - 特に `Clone` は新規 `WordScanner` を生成 → コンストラクタが index=0 の新 WordPointer で `recheckWord()` を実行し先頭の `` `define `` を再処理 → 直後に `ret.wordPointer = wordPointer.Clone()` で上書きするため、この再処理は完全に無駄かつ有害
  - 修正1 (`WordScanner.cs`): `Clone` 用に `suppressInitialDirective` 引数付きの internal コンストラクタを新設し、`Clone` がこれを true で呼ぶことで先頭指令の再処理を抑止
  - 修正2 (`WordScanner.cs` / `Macro.cs`): `Macro.DefineIndex` (`` `define `` のソース index) を追加し、`parseDefine` の重複判定を「処理中の指令が既登録の定義より**厳密に後**の位置にある場合のみ "duplicate macro name"」に変更 (同一位置の再処理・前方の指令再処理は無視)。真の再定義時はエントリを置換し、二重報告を防止
  - 検証 (DebugMacroDuplicateTests / DebugMacroTraceTests 一時追加、コミット除外):
    - `` `define A 1 `` 単独 (前/後/間に module) → エラーなし
    - `` `define A 1 \n `define A 2 `` (真の再定義) → "duplicate macro name" 1件
    - `` `define A 1 \n `undef A \n `define A 2 `` → エラーなし (undef 後に再定義)
  - sv-tests: 1033 中 1027 合格 / 6 失敗 (regression なし)。失敗6件は既知 (5.6.4--include 環境依存 / other.sv / 16.12--property-iff / 5.6.1--nonescaped-access / 8.8--typed_constructor_param / 24.3--program)
  - ビルド: SystemVerilogLanguageServer.Tests.csproj / RtlEditor2.Desktop.csproj 0 errors
  - コミット: CodeEditor2VerilogPlugin `30ef362` "Fix spurious duplicate macro name at module scope"
  - メモ: `Tool/ParseHierarchy.cs` の作業ツリー変更は本タスク外のため除外

- module 本体の `BBB.CCC` (階層参照) でエラーが出ない問題 → 根本原因修正完了 (ビルド成功、コミット済み)
  - 症状: `module A; wire x; assign x = BBB.CCC; endmodule` のように未定義オブジェクト `BBB.CCC` を参照してもエラーが出ない (単独 `BBB` でも出ない)
  - 根本原因: commit `b5bd048` "add partial parse error block" で導入された `WordScanner.IsPartialParse` の条件が **反転** していた
    - `if (CompletionContext == null) return true;` → 通常の full parse (CompletionContext == null) で `IsPartialParse == true` となり、`AddError` / `AddWarning` / `AddNotice` / `ApplyRule` の `if (IsPartialParse) return;` がすべて早期 return → **full parse のエラー・警告が全抑制**
    - 一方 partial parse (autocomplete, CompletionContext != null) では `false` となりエラーが報告され得る (意図と正反対)
  - 修正: `Verilog/WordScanner.cs` の `IsPartialParse` を `return CompletionContext != null;` に修正 (partial parse のときだけ true = エラー抑制)。doc コメントも追加
  - 検証: Debug_AssignDotTests で `assign x = BBB.CCC;` が "unfound object" (index=39, CCC 位置) を報告することを確認。単独 `BBB` も "unfound object" (index=35)。`RtlEditor2.Desktop.csproj` / `SystemVerilogLanguageServer.Tests.csproj` ビルド 0 errors
  - 副作用 (本修正により表面化した既存バグ): エラー抑制が解除されたため、sv-tests が 1027 合格 / 6 失敗 に変化 (従来 1031 合格 / 2 失敗)。新規 4 失敗は以下の既存 parser バグが「(エラーが報告されないため) pass 扱い」だったもの:
    - `5.6.4--compiler-directives-include` (環境依存) / `24.3--program` (トークナイザ offset drift) は従来からの既知失敗
    - 新規: `5.6.1--nonescaped-access` (escaped id `\cpu3` を `cpu3` で参照した assign が "illegal assignment") / `16.12--property-iff` (`a iff b` の "unfound object") / `8.8--typed_constructor_param` (`int t` class param の "unfound object") / `chapter-7/arrays/associative/other.sv` (`int I[*];` struct member の associated array 構文エラー群)
    - いずれも本修正とは独立した parser 未対応 (要個別対応)
  - コミット: CodeEditor2VerilogPlugin `933dcaf` "Fix inverted IsPartialParse logic suppressing all errors in full parse"
  - メモ: `Tool/ParseHierarchy.cs` の作業ツリー変更は本タスク外のため除外

- module 本体の `AAAAAA.BBBB` のような無意味な階層参照がエラーにならない問題 → 修正完了 (ビルド成功、コミット済み)
  - 症状: `module MODULE4;\nAAAAAA.BBBB\nendmodule` のように `.` でつないだ無意味な識別子を module 本体に書いてもエラーが出ない (一方 `AAAAAA` 単独では "illegal module item" が出る)
  - 原因: `ModuleInstantiation.ParseAsync` (L257-264) の直前トークン検証が `General.IsIdentifier(word.Text)` を要求していた。module 識別子の直後トークンが identifier でない場合 (例: `.`) 条件が false になりエラーを出さず、続く while ループの `!IsIdentifier` 分岐の `SkipToKeyword(";")` がトークンを冪黙消費してしまうため、エラーが隠れていた
  - 修正: `validInstanceStart = General.IsIdentifier(word.Text) && (next == "(" || next == "[" || next == ";")` に変更し、`#` 以外でインスタンス名としての妥当な開始トークンでない場合に "illegal module item" を出す
  - 同様の脆弱性が `ProgramInstantiation.ParseAsync` (illegal program item) と `InterfaceInstance.Parse` (illegal module item) にあったため同時修正
  - 検証: デバッグテストで `AAAAAA.BBBB` が "illegal module item" になることを確認。sv-tests 全体 1031 合格 / 2 失敗 (既知: 5.6.4--compiler-directives-include 環境依存 / 24.3--program offset drift)、regression なし。RtlEditor2.Desktop.csproj ビルド 0 errors
  - コミット: CodeEditor2VerilogPlugin `e9c3b2b`、メイン (submodule pointer 更新)
  - メモ: `Tool/ParseHierarchy.cs` の作業ツリー変更は本タスク外のため除外

- NavigateNode 選択切替で CodeEditor の Caret/Scroll 位置が保持されない問題 → 修正完了 (ビルド成功、コミット済み)
  - 症状: 別 node を選択して元の node に戻ると caret/scroll が先頭 (0) に戻る
  - 原因: `CodeView.SetTextFileAsync` (CodeEditor2/CodeEditor2/Views/CodeView.axaml.cs) で
    - TextFile setter (L322-332) が `_textEditor.Document` を新 CodeDocument の TextDocument に差し替えるため caret/scroll が 0 にリセット
    - scroll は `TextFile.StoredVerticalScrollPosition` から復元していたが、caret 復元行 (`_textEditor.CaretOffset = <CodeDocument>.CaretIndex`) が commit `11b37db` (旧 `editorCodeDocument` フィールド削除) 以降コメントアウトされたままになっていた
    - 各 CodeDocument は `Caret_PositionChanged` ハンドラで `_caretIndex` を保持しているため、復元処理を戻せば解決
  - 修正: `SetTextFileAsync` の復元ブロックで `_textEditor.CaretOffset = TextFile.CodeDocument.CaretIndex;` を有効化 (コメントアウト解除 + 経緯コメント記載)。scroll 復元は既存のまま
  - ビルド: CodeEditor2.csproj 0 errors / RtlEditor2.Desktop.csproj 0 errors
  - コミット: CodeEditor2 `c686825`、メイン `01a8683` (submodule pointer 更新)
  - Next: エディタ上で NavigateNode の別 node 選択 → 元 node 復帰時に caret/scroll が保持されることの確認

- LiveMarkdown.Avalonia.DrawIo のビルド失敗修正 → 完了 (ビルド成功、コミット済み)
  - 症状: `dotnet build AjkAvaloniaLibs` で CS0246 (Avalonia / Markdig / Markdig.Syntax / List<> 等が見つからない) が 371 件
  - 原因: `LiveMarkdown.Avalonia.DrawIo.csproj` が WaveDrom と違いビルド設定・パッケージ参照を欠いていた:
    - `PackageReference` (Avalonia 12.1.3 / LiveMarkdown.Avalonia 2.4.3) が無い (Markdig は LiveMarkdown.Avalonia 経由で推移参照)
    - `Nullable` / `ImplicitUsings` / `LangVersion` が無い (ImplicitUsings 無効で List<> 等の System 型が見つからない)
    - `ProjectReference` が存在しないローカルパス `..\LiveMarkdown.Avalonia\LiveMarkdown.Avalonia.csproj` を指していた (本来は NuGet の LiveMarkdown.Avalonia を使用)
  - 修正: WaveDrom の csproj と同一構成に揃えた (PackageReference + ImplicitUsings/Nullable/LangVersion + ProjectReference 削除)。NuGet からのパッケージ取得で解決 (サブモジュール本地の LiveMarkdown.Avalonia は存在しないため)
  - ビルド: `dotnet build AjkAvaloniaLibs/AjkAvaloniaLibs/AjkAvaloniaLibs.csproj` 0 errors / `RtlEditor2.Desktop/RtlEditor2.Desktop.csproj` 0 errors
  - コミット: LiveMarkdown.Avalonia.DrawIo `cbd2e06` / AjkAvaloniaLibs `623e1f4` / メイン `3265848` (submodule pointer + RtlEditor2.sln への DrawIo プロジェクト追加)
  - メモ: `LiveMarkdownControl.axaml.cs` の DrawIoBlockNode 登録はコメントアウトのまま (ユーザ変更)

- OpenRouterChat の usage footer に cached token 表示を追加 → コミット済み (ビルド済み)
  - 変更 (CodeEditor2AiPlugin/CodeEditor2AiPlugin/OpenRouterChat.cs): FormatUsage で
    `usage.CachedInputTokenCount` があれば " cashed" を追記。total token 表示はコメントアウトで非表示化
  - コミット: CodeEditor2AiPlugin `1c4280f`

- サブモジュール pointer 更新 → コミット済み
  - CodeEditor2VerilogPlugin `aa6e941..b5bd048` ("add partial parse error block" / "fix escaped identifier bug")
  - AjkAvaloniaLibs `da01333..4e78de8` ("add markdown support")
  - メインリポジトリで submodule pointer を更新

- TextFile のセルフセーブ時に caret 位置が変わる問題 → 修正完了 (ビルド成功、コミット済み)
  - ユーザ要求: CodeEditor2/CodeEditor2/Data/TextFile.cs の更新確認機構を確認。セルフ Save 時に
    リロードがかかって caret 位置が変わることがある問題を修正
  - 調査した更新確認機構:
    - 遅延確認: `PostStatusCheck()` → `Task.Run(FileCheckAsync)`。`_fileSemaphore.WaitAsync(0)` で
      実行中なら skip (ノンブロッキング)
    - キャッシュモード: `LocalFileCasheEnable` 時は AES 暗号化キャッシュ (`.cashe` 配下) を使用。
      `LastWriteTime` 比較でキャッシュが古い場合のみ元ファイル再読込。`GetFileTextAsync`/`SaveFileAsync`
    - 外部変更: `FileCheckBackgroundAsync` でハッシュ (XxHash64) 比較。`currentFileVersion != CodeDocument.Version`
      かつ `currentFileHash != ""` のとき `ShowDialogYesNoAsync` でユーザ確認
    - Linux/Windows 両対応: `EnumerationOptions.AttributesToSkip = FileAttributes.System` (Hidden を skip
      しない)、`Item.GetItem` は `/` と `Path.DirectorySeparatorChar` の両方を受容
  - 原因 (3点):
    1. `FileCheckBackgroundAsync` の reload 分岐で、UI スレッド経路は `doc.CaretIndex` を保存・
       `SetSelection` で復元していたが、**background 経路 (Dispatcher.UIThread.InvokeAsync 内) は
       復元しておらず非対称バグ**だった
    2. Save 直後に FileCheck が走ると、OS の end-of-write タイムスタンプ確定前の過渡状態で
       ハッシュ不一致となり、書き込み途中/古いスナップショットで editor を上書きし caret が動く
    3. `NormalizeLineEndings` (Save 時 CRLF→LF 正規化) の全置換で caret がリセット/クランプされ得る
  - 修正:
    1. `FileCheckBackgroundAsync` の background 分岐でも `doc.CaretIndex` を保存し、`TextDocument.Replace`
       後に `doc.SetSelection(carletPosition, carletPosition)` で復元 (UI スレッド分岐と対称化)
    2. Save 完了時に `_lastSaveCompletedTick = Environment.TickCount64` を記録し、
       FileCheck 冒頭でセーブ後 `ReloadSuppressionMilliseconds` (500ms) 以内の spurious reload /
       conflict prompt を抑制 (hash は更新せず return し、次の check で再読込)
    3. `NormalizeLineEndings` で置換前に `doc.CaretIndex` を退避し、置換後にクランプして復元
  - 検証: `dotnet build RtlEditor2.Desktop/RtlEditor2.Desktop.csproj` 0 errors
  - コミット: CodeEditor2 `681065f`
  - メモ: Linux/Windows 共通のロジックのみを変更 (プラットフォーム分岐なし)。キャッシュ機構自体は不変

- OpenRouterChat の lastUsageInfo 収集不具合 → 修正完了 (ビルド成功、コミット済み)
  - 症状: LLM 応答後も chat.LastUsageInfo が null のまま (footer の token 情報行が出ない)
  - 原因 (OpenRouterChat.GetAsyncCollectionChatResult): ストリームループで `updates` に蓄積する条件が
    (1) `update.Text` が非空 または (2) `FunctionCallContent` を含む、に絞られていた。usage
    (UsageContent) のみを運ぶ最終チャンクは Text が空かつ FunctionCallContent も無いため取りこぼされ、
    以降の `updates.ToChatResponse()` で response.Usage が空になり `FormatUsage` が null を返していた
  - 修正: ループ先頭で全 update を無条件に `updates.Add(update)` し、重複していた条件付き Add
    (Text 時 / FunctionCallContent 時) を削除。usage 情報と tool call 履歴の両方が ChatResponse 再構築時に保持される
  - コミット: CodeEditor2AiPlugin `4f9f513`

- sv-tests 未実装項目の逐次修正 (第1弾) → 実装完了 (ビルド成功、テスト 1011 → 1028 合格 / 23 → 6 失敗、+17、regression なし)
  - ユーザ要求: 失敗ファイルを逐次修正する
  - 修正1 (Pattern matching 演算子 `matches`): BinaryOperator/InsideOperator と同様の `MatchesOperator` を新設 (`Verilog/Expressions/Operators/MatchesOperator.cs`)。`Expression.parseExpressionPrimaries` の inside 直後に `matches` 分岐を追加、RPN 評価ループに `MatchesOperator` の処理を追加。これにより `tmp matches tagged a '{4'b01zx, .v}` (if文 12.6.2) / 三項演算子 `tmp matches ... ? 1 : 2` (12.6.3) が解析可能になった (以前は `ConditionalStatement.cs` に matches 処理を追加したが Expression 経由でも消費されるようになったため不要化、削除済み)
  - 修正2 (AssociativeArray delete): `AssociativeArray.Create` で delete メソッドを登録していなかった (size/num/first/next/prev/last/exists のみ)。`ArrayMethods.AddDeleteWithOptionalIndex(associativeArray.NamedElements)` を追加し `map.delete("sad")` / `map.delete` の両方を解決
  - 修正3 (nested assignment pattern repetition): `'{2{'{3{4, 5}}}}` のような nested repetition + comma element list に対応 (`AssignmentPatternWithoutKey.parseCreate` の repetition 分岐で、count を先頭 expression ではなく `'{` の直前 expression とし、`{` 内を要素リストとして解析)。解消: 5.11-arrays-replication
  - 修正4 (`?` z_digit): 10 進数リテラルの値部で `?` を z_digit として受理 (`16'sd?` = 16'sbz)。解消: +1 (副次効果)
  - 修正5 (escaped identifier 非エスケープ参照): `General`/`NameReference` で `\cpu3` を `cpu3` で参照する alias 解決 (IEEE 1800-2017 5.6.1)。5.6.1--nonescaped-access の "unfound object" が "illegal assignment" に変化 (参照解決は改善、残る assignment 側は別要因)
  - 修正6 (`std::randomize`): `StdRandomizeCall` を新設。`std::randomize( [vars] ) [ with { constraint_block } ]` を解析し int を返す。解消: 18.12--randomization-of-scope-variables_0 / 18.12.1--adding-constraints-to-scope-variables_0
  - 修正7 (固定長 unpacked array の配列メソッド): `Variable.ParseDeclaration` で unpacked array 変数に `ArrayMethods.AppendArrayLocatorMethods` (sum/product/find/min/max/...) + size を登録。解消: 18.5.8.2--array-reduction-iterative-constraints_0
  - 修正8 (extern constraint のクラス scope 解決): `constraint ClassName::c { ... }` の body を named class の name space で解決 (class member の unfound object 解消)。解消: 18.5.14.1--soft-constraint-priorities_2
  - 修正9 (class_scope の parameter_value_assignment): NameReference で `ClassName#(...)::member` の `#(...)` を消費 (parametrized class scope resolution)。8.25.1 の "illegal expression" が "not defined here" に改善、8.8--typed_constructor_param も "illegal statement" 解消
  - 修正10 (class parameter の prototype Defined): `Constants.ParseCreateDeclaration` の prototype 分岐で `constants.Defined = true` を設定 (module-scope class の parameter は prototype のみが残る)。解消: 8.25.1--parametrized_class_scope_resolution
  - 修正11 (テストハーネス名前空間リセット): SvTestsParserHarness.ResetNameSpaces を新設し、各テスト parse 前に共有プロジェクトの ProjectProperty (DefinitionNameSpace / PackageNameSpace / UnitNameSpace / Macros) を作り直す。テストは include 解決のため単一プロセス内の共有プロジェクトを使うが、名前空間が累積して他テストのシンボル (例: 別テストの class a) が誤解決していた。project item tree は維持するため include 解決は不変。解消: 26.2--package-decl / 26.3--package-ref ほか
  - 解消テスト 計 +13: 12.6.2--if_pattern / 12.6.3--conditional_pattern / 5.11-arrays-replication / 18.12 / 18.12.1 / 18.5.8.2 / 18.5.14.1 / 8.25.1 / 26.2--package-decl / 26.3--package-ref ほか副次 +3
  - 修正12 (Debug テストの検証強化): 従来の Debug テストは `Assert.NotNull(parsed)` のみで pass 判定していたため残り 10 件が「単独では pass」と誤認していた。実際に Error メッセージ数を assert する Debug テストに書き換えたところ全件で実エラーを再現。すなわち残りは実バグだった (テストハーネス依存ではない)。**教訓: Debug テストは必ずエラー数を検証すること**
  - 修正13 (struct member の unpacked dimension): `StructType.parseMembers` で member 識別子後の `[N]` (unpacked dimension) を受理 (`int a, b[4];`)。`[m:n]` (packed range) のみ PackedArray.ParseCreate に委譲。解消: 5.10-structure-replication (433 error 解消)
  - 修正14 (BlockingAssignment の assignment pattern): `Expressions.AssignmentPattern` (旧スタブ、先頭要素のみ解析) を実使用の `DataObjects.AssignmentPattern` (nested repetition / keyed / comma list 対応) に置換。解消: 5.10-structure-replication (`'{2{'{3{'{a,'{2{b,c}}}}}}}`)
  - 修正15 (class parameter port の prototype Defined): `Constants.ParseCreateDeclarationForPort` の prototype 分岐で `constants.Defined = true`。解消: 8.5--parameters
  - 修正16 ($root と coverage task): `$root.a.b` top-level scope 参照 (`RootReference` 新設) + SystemTaskParsers に coverage 系 task ($coverage_control / $get_coverage / $set_coverage_db_name / $load_coverage_db 等) を追加。解消: 20.14--coverage
  - 修正17 (class item の parameter/localparam type): `Constants.ParseCreateDeclaration` に type parameter 分岐 (`ParseCreateTypeAssignments(NameSpace)` 新設、Typedef を class name space に登録)。解消: class_test_53 (10 errors → 0)
  - 修正18 (package-scope class type の parameter_value_assignment): `DataTypeFactory.parsePackageScopeType` で `pkg::ClassName#(N+M)` の `#(...)` を消費。解消: class_test_53 の残 1 error
  - 修正19 (parameter_port_list 形式の class parameter): `Constants.ParseCreateParamAssignmentsForPort` の prototype 分岐で `constants.Defined = true`
  - 解消テスト 計 +17: (前回分 15) + 20.14--coverage / class_test_53
  - 残 (更新: 現状 2件のみ。全体実行 `dotnet test ... --filter FullyQualifiedName~ParseSvTestFile` で失敗 2 / 合格 1031 / 全 1033):
    - 【環境依存】: 5.6.4--compiler-directives-include (`include "/dev/null"` Linux 絶対パス、Windows で解決不能。実装課題ではない)
    - 【24.3--program の決定性問題 → 原因特定 (トークナイザ offset drift)】: 実ファイル parse で `program` 後の `module top` 復帰失敗 → "illegal module item" ×2 連鎖 (+ Size mismatch warning ×2)。**先頭コメントの長さに応じてエラー数が非線形に変化**することを確認 (先頭 `// ...` 長 4→1エラー / 24→2 / 40→3 / 60→9)。bisect で drop1 (先頭行除去) で 9→1、drop2 で 0 になることから先頭 `//` 行コメントが主因。**WordPointer.fetchNext のコメント/トークン長計算 (length = nextIndex - index) と上位 parser のオフセット計算の相互作用によるトークナイザ offset drift** と判明。修正はトークナイザ本体 (WordPointer.fetchNext / MoveNext / IndexReference) の根本対応が必要で、他機能への regression リスクが高いため保留
    - **解消済み (当初 6件 → 4件が解決)**:
      - 8.8--typed_constructor_param (`a = def - t;` の `t` = class parameter port が unfound): `Constants.ParseCreateParamAssignmentsForPort` の prototype 分岐に `constants.Defined = true` を追加で解決 (commit `aa6e941`、parameter_port_list 形式)。当該テストは現状 pass
      - 5.6.1--nonescaped-access (escaped id `\cpu3` の非エスケープ参照): commit `d0710f1` "fix escaped identifier bug" で解決
      - 16.12--property-iff (`a iff b` の `b` unfound): 現状 pass
      - other.sv: 現状 pass (EnumerateSvFiles 挙動変更の影響で実ファイル確認は不要化)
  - コミット: CodeEditor2VerilogPlugin `54a0fe6` / `e2af31b` / `87f7ae4` / `921f25a` / `249e755` / `47673c9` / `a7759b1` / `9fa5758` / `faeabe2` / `fdcb48c` (5.10) / `d9eaeb8` (8.5) / `3e2f76e` (20.14) / `156abbd` (class item param type) / `64a915f` (pkg-scope class type) / `aa6e941` (param port list)、メイン `b3f1377` (ハーネス名前空間リセット) / `4672d4d` (state.md)
  - 一時ファイル: SystemVerilogLanguageServer.Tests/DebugPackageTests.cs / DebugConstructorParseTests.cs / DebugPerfScr1Tests.cs (一時解析用、コミットから除外)
  - ビルド成功 (CodeEditor2VerilogPlugin.csproj / RtlEditor2.Desktop.csproj, 0 errors)

- sv-tests type operator (type_reference: type(expr) / type(data_type)) 対応 → 実装完了 (ビルド成功、テスト 1009 → 1011 合格 / 25 → 23 失敗、+2、regression なし)
  - ユーザ要求: type operator に対応する
  - 対象テスト: 6.23--type_op (`var type(a+b) c;`) / 6.23--type_op_compare (`case(type(T))` / `if(type(T)==type(logic[12:0]))` / `parameter type T = type(logic[11:0])`) (2件)
  - 原因1 (DataTypeFactory.parseTypeReference): 閉じ括弧 `)` を消費していなかった。`parameter type T = type(logic[11:0])` で `)` が残り `( required` 連鎖
  - 原因2 (Primary.parseCreate): 式コンテキストの `type(...)` (type operator) が未対応で、`case(type(T))` / `if(type(T)==...)` の `type` が unfound object / undefined function
  - 原因3 (DataTypeFactory.parseTypeReference): data_type probe を Clone せず直接 word で行っていたため、`type(a+b)` で `a` を型として消費して位置がずれ、式 fallback が破綻。さらに probe 消費後に `)` 到達で判定するよう厳密化 (probe が `+` で止まる `a+b` を data_type と誤判定しないため)
  - 原因4 (Variable.CreateFromTypeReference): 式ベース TypeReference が未解決のとき `UserDefinedVariable.Create` が例外 (dataType.Type != UserDefined) を投げていた。未解決 TypeReference はプレースホルダ Variable として登録
  - 原因5 (Constants.ParseCreateDeclarationForPort): `parameter type T = ...` の `type` が type_reference として誤解釈されていた。`type` の直後が `(` でない場合は type parameter 宣言として ParseCreateTypeAssignmentsForPort に委譲
  - 修正: 上記5点 (DataTypeFactory.cs / Primary.cs / Variable.cs / Constants.cs)
  - 解消テスト: 6.23--type_op / 6.23--type_op_compare (2件)
  - ビルド成功 (CodeEditor2VerilogPlugin.csproj 0 errors)

- sv-tests mailbox member method (parameterized mailbox の #(type)) 対応 → 実装完了 (ビルド成功、テスト 1007 → 1009 合格 / 27 → 25 失敗、+2、regression なし)
  - ユーザ要求: mailbox member method を実装する
  - 対象テスト: 15.4--mailbox-blocking / 15.4--mailbox-non-blocking (2件)
  - 原因 (MailboxType.ParseCreate): `mailbox #(string) m;` のパラメータ付き mailbox 宣言で、`mailbox` keyword 消費後に `#(string)` (parameter_value_assignment: メッセージ型) を消費する処理が無く、`#` が変数宣言ループに残り "illegal identifier" / "illegal module item" → 以後の `m.put/get/peek/num/try_put/try_get` が未解決で "unfound object" / "undefined function" の連鎖。mailbox member method 自体 (MailboxType.AddDelete 等の NamedElements) は既に登録済みで、宣言側の #(type) 消費漏れが根本原因だった
  - 修正 (MailboxType.cs ParseCreate): `#` 検出時に `#` / `(` / data_type / `)` を消費する分岐を追加。メッセージ (element) 型を `MailboxType.ElementType` プロパティとして保持。`#(...)` 消費により後続の `m` 識別子が正しく変数名として扱われ、Mailbox 変数の NamedElements (num/put/get/try_put/try_get/peek/try_peek) が解決されるようになった
  - 解消テスト: 15.4--mailbox-blocking / 15.4--mailbox-non-blocking (2件)
  - ビルド成功 (CodeEditor2VerilogPlugin.csproj 0 errors)

- sv-tests process class member method (array 要素経由の await/kill/suspend/resume/status) 対応 → 実装完了 (ビルド成功、テスト 1004 → 1007 合格 / 30 → 27 失敗、+3、regression なし)
  - ユーザ要求: process class member method を実装する
  - 対象テスト: 9.7--process_cls_await / 9.7--process_cls_kill / 9.7--process_cls_suspend_resume (3件)
  - 原因 (NameReference.searchElement): `process job[] = new [N];` の `job[1].await()` / `job[i].status` / `job[i].kill()` で、動的配列 (DynamicArray) の NamedElements には配列操作メソッド (size/delete/...) しか無く、要素型 DataObject (ここでは ProcessType 変数) の member (await/kill/suspend/resume/status) を解決できず "unfound object" → "undefined function" → "illegal module item" の連鎖
  - 修正 (NameReference.cs searchElement): NamedElements に名前が無い場合の fallback として、nameSpace が DynamicArray / Queue / AssociativeArray のとき、その DataObject (要素型) の NamedElements に name があれば要素型を対象に searchElement を再帰呼び出しする分岐を追加。GetArrayElementDataObject helper を新設 (3種の配列から要素 DataObject を取得)
  - 解消テスト: 9.7--process_cls_await / 9.7--process_cls_kill / 9.7--process_cls_suspend_resume (3件)
  - ビルド成功 (CodeEditor2VerilogPlugin.csproj 0 errors)
  - コミット: CodeEditor2VerilogPlugin (下記)

- sv-tests interface class / class type access 系対応 → 実装完了 (ビルド成功、テスト 999 → 1004 合格 / 35 → 30 失敗、+5、regression なし)
  - ユーザ要求: interface class / class type access 系の失敗テストを修正
  - 対象: 8.26.3--type_access_implements / type_access_extends / 8.26.6.2--parameter_type_conflict / 8.26.5--cast_between_interface_classes / implemented_class_handle (5件)
  - 修正1 (InterfaceClass.cs parseTypedef): interface class 本体内の "typedef int int_t;" が interfaceClass.NamedElements に登録されておらず、pure virtual function の引数 int_t が解決できず ") required / illegal interface class item" 連鎖。parseTypedef 末尾で Typedef を interfaceClass.NamedElements に登録 (word.Active && CompletionContext==null ガード)
  - 修正2 (DataTypeFactory.cs parseInterfaceClassScopeType 新設): "ihello::int_t" の型アクセス (scope resolution) 未対応。parsePackageScopeType の package 解決失敗時に interfaceClass scope として解決するフォールバックを追加。nameSpace の upward 検索 + Class.DeclaringNameSpace 遡り (module-scope interface class は Parent が Root のため) + Root.BuildingBlocks 内 NamedElements 走査で解決。解決後 "::" 消費 + member typedef を UserDefinedType として返却
  - 修正3 (Constants.ParseCreateTypeAssignmentsForPort): interface class #(type T = logic) の type parameter が module-scope interface class の real parse で登録されない。非 prototype 分岐で未登録かつ typeDataType != null の場合に Typedef を登録
  - 修正4 (Variable.cs + InterfaceClassVariable.cs 新設): "ihello iobj;" (interface class 型の変数宣言) が Variable.ParseDeclaration の InterfaceClass 分岐で即 return され、ModuleCommonItem 経由で InterfaceInstance.Parse に落ちて "unfound module" / "( expected" / "unfound object"。DataTypeEnum.InterfaceClass 用の InterfaceClassVariable を新設 (NamedElements は DataType.AppendChiledNamedElements 経由の遅延解決) し変数宣言として登録。ReferencedUnitNameSpace に interface class 名を記録
  - 解消テスト: 上記5件すべての parser エラーが 0。sv-tests 999 → 1004 合格 / 35 → 30 失敗 (+5、regression なし)
  - ビルド成功 (CodeEditor2VerilogPlugin.csproj / RtlEditor2.Desktop.csproj、0 errors)

- sv-tests forward declaration (相互参照 class) の同一 module 内 class 解決 → 実装完了 (ビルド成功、テスト 998 → 999 合格 / 36 → 35 失敗、+1、regression なし)
  - ユーザ要求: svtest 系未実装項目の修正候補 (8.27--forward_declaration) を修正
  - 原因 (DataTypeFactory / Class): module 本体の `class C1 { C2 c; } class C2 { C1 c; }` 相互参照で `C2 c;` / `C1 c;` が "illegal class item"。class の `Parent` は常にファイル Root に固定されるため、モジュール内 class の lexical scope (enclosing module) へ到達できず sibling class を解決不能
  - 修正1 (Class.cs): `Class.DeclaringNameSpace` プロパティを新設し、`Class.ParseCreate` で宣言時の nameSpace を記録
  - 修正2 (DataTypeFactory.cs): 同一ファイル class 解決 fallback を強化。enclosing building block の BuildingBlocks / NamedElements を走査し、ネスト時に `Class.DeclaringNameSpace` を優先して lexical scope を辿る
  - 解消テスト: 8.27--forward_declaration (1件)
  - ビルド成功 (CodeEditor2VerilogPlugin.csproj 0 errors)
  - コミット: CodeEditor2VerilogPlugin `b239721`

- sv-tests for_initialization の複数 for_variable_declaration (各宣言が独自の型) 対応 → 実装完了 (ビルド成功、テスト 996 → 998 合格 / 38 → 36 失敗、+2、regression なし)
  - ユーザ要求: svtest 系未実装項目の修正候補 (class_member_test_31/32) を修正
  - 原因 (Variable.cs ParseDeclaration): `for (int shft_idx=0, bit c=1'b1; ...)` の for_initialization は `for_variable_declaration { , for_variable_declaration }` で各宣言が独自の data_type を持てるが、カンマ後の新しい型 (`bit c=1'b1`) を処理する分岐がなく `; required` / `illegal statement` / `illegal inc_or_dec_expression` 連鎖
  - 修正 (Variable.cs): for 文脈 (`nameSpace is Statements.ForStatememt`) でカンマ後のトークンが data_type 開始 (組み込み型 keyword または probe で型解決) の場合、カンマ消費 + 新 data_type 解析 + 継続する分岐を追加 (`NextStartsWithDataType` helper + `dataTypeStartKeywords` セット)
  - 解消テスト: class_member_test_31 / class_member_test_32 (2件)
  - ビルド成功 (CodeEditor2VerilogPlugin.csproj 0 errors)
  - コミット: CodeEditor2VerilogPlugin `3421a5f`
