
# 作業状態 (State)

## 設計方針 (確定・遵守)

> ユーザ指示 (2026-XX-XX、全作業の前提。個別タスクより優先する):
> データ保持の基盤は SystemVerilogCore に持たせる。SystemVerilogCore.VerilogItem が
> 全ての VerilogFile, Instance 類を Tree 状に保持する。Updater も SystemVerilogCore 内に持つ。
> これらのデータへのアクセスはスレッドフリーに行えるようにする。
> ここへのアクセスは SystemVerilogLanguageServer からのアクセスをベースに設計する。
> SystemVerilogLanguageServer は自前でデータ保持せず、SystemVerilogCore から取得する。
> RtlEditor 側からのアクセスは専用のアクセス経路をもたせず、SystemVerilogLanguageServer からの
> アクセスに準じる。よってこちらの実装は後回しとする。
> RtlEditor は内部実装としては Data.Item と NavigateNode を持ち、SystemVerilogCore と二重になる箇所は
> 残るが、内部機構は SystemVerilogCore に委譲し、SystemVerilogCore の内容を反映する機構にとどめる。

### 1. データの所在 (単一の真実)

| 対象 | 所在 | 禁止事項 |
|---|---|---|
| VerilogFile / Instance / Include / Package の**ツリー** | `SystemVerilogCore.Data.VerilogItem` (基底) / `VerilogItemFile` / `VerilogInstanceItem` / `VerilogIncludeFile` / `VerilogItemProject` | ホスト側に同じ構造を別に持たない |
| ツリーの**更新規則** | `SystemVerilogCore.Tree.VerilogTreeBuilder` (内容) + `SystemVerilogCore.Data.VerilogTreeUpdater` (適用) | ホスト側に更新規則を再実装しない |
| ツリーの**ノード生成** | `SystemVerilogCore.Data.VerilogItemFactory` (UI フリー) | ホストが独自 factory を作らない (editor の `EditorTreeNodeFactory` は委譲のみ) |
| parse 結果 / buffer / インスタンス表 | 各 item (`VerilogItem.ParsedResult` ほか) | ホストが別に保持しない |

### 2. スレッドフリー性

- ツリーと parse 結果は**複数スレッドから参照・更新できる**こと (UI スレッドを要求しない)。
- 変更は**通知のみ**行う (`VerilogItem.PresentationChanged` / `NotifyPresentationChanged`)。
  **どう反映するかは購読側の責務**。データ層から `Dispatcher` を呼ばない。
- 反映は購読側が行う: エディタ = `NavigatePanelNode` が UI スレッドへ Post、
  LSP = `LspHandler` が `rtl/hierarchyInvalidated` を push。

### 3. アクセス経路 (LSP を基準に設計する)

**2 つのホストが並列に、同じ契約へ接続する。RtlEditor は LSP を介さない。**

```
        SystemVerilogCore (データ + 規則 + Updater、スレッドフリー)
                ↑                       ↑
   同じ経路に準じる                 基準となる経路
   (専用経路を作らない)            (契約 = SystemVerilogCore.*)
                │                       │
          pluginVerilog         SystemVerilogLanguageServer
                ↑                       (自前でデータを持たない)
          RtlEditor                       ↑
     (Data.Item / NavigateNode)      VS Code クライアント
     ← 後回し。委譲 + 反映のみ
```

| 経路 | 位置づけ |
|---|---|
| **SystemVerilogLanguageServer → SystemVerilogCore** | **基準**。この形を先に決める |
| **pluginVerilog → SystemVerilogCore** | 基準に**準じる**。同じ契約・同じ規則を使う。**専用経路を作らない** |
| **RtlEditor → pluginVerilog** | 表示のみ。`Data.Item` / `NavigateNode` は内部実装として残るが、機構は委譲し内容を反映するだけ |

- **新機能を設計するときは LSP のアクセス形を先に決める**。エディタ都合の API を先に作らない。
- 契約は **UI フリー** (`SystemVerilogCore` は Avalonia / CodeEditor2 を参照しない)。
- **RtlEditor は SystemVerilogLanguageServer を経由しない** (別プロセスの LSP を挟まない)。
  両者は独立したホストで、`pluginVerilog` と LSP アダプタがそれぞれ SystemVerilogCore に接続する。

### 4. RtlEditor の扱い (後回し・二重は許容)

- RtlEditor は `Data.Item` と `NavigateNode` を内部実装として持ち続ける (**二重管理は残る**)。
- ただし **内部機構は SystemVerilogCore に委譲**し、**SystemVerilogCore の内容を反映する機構にとどめる**
  (規則・ツリー内容をエディタ側で再実装しない)。
- **専用のアクセス経路を作らない**。LSP と同じ契約・同じ規則を使う。
- したがって **エディタ側の整備は LSP 側が完成してから**行う。

### 5. この方針に照らした現在の違反箇所 (実測・未解消)

| 違反 | 場所 | 解消の方向 |
|---|---|---|
| ツリーの二重保持 | LSP の `_pluginItems` (plugin の `VerilogFile`) と `InMemoryFile` (VerilogItem 派生) が並存。`InMemoryFile` は基底 `Items` を持つのに契約で `null` を返す | plugin item tree を廃し、`InMemoryFile` の `Items` を唯一のツリーにする |
| parse 結果 / buffer の二重保持 | `InMemoryFile` が `_codeDocument` / `_parsedDocument` を持ちながら、契約メンバが `ParseFile` (plugin ファイル) へ委譲 | 契約メンバを自己完結にする (段階 A) |
| 設定の二重保持 | `ProjectSettings` が plugin `ProjectProperty` へ委譲。plugin 側は `ProjectProperties[StaticID]` を要求するため、委譲を外すと parse が throw | 名前空間等を契約へ寄せる (段階 B) |
| シンボル表の写し | `_allElements` / `_byName` / `_buildingBlocks` / `_members` が parse 結果の写し | parse 結果から直接読む形へ (段階 C) |
| エディタ側の独自 factory | `EditorTreeNodeFactory` / `EditorTreeNode` | 委譲のみ残す (LSP 完成後) |

### 6. 作業上の禁止事項 (この方針から導かれるもの)

- **ホスト側にツリー・parse 結果・buffer の新しい保持場所を追加しない**
- **エディタ専用のアクセス経路・専用 API を新設しない**
- **データ層から `Dispatcher` / UI 型を参照しない**
- 変更を反映する必要があるときは **通知 + 購読側の反映** にする

## 進行中タスク (最新・完了)

- **`SystemVerilogLanguageServerWrapper` を拡張とサーバの間に介在させた → 実装完了**
  (ビルド 0 errors、テスト **378 合格 / 1 失敗 (既知・本作業と無関係)**、コミット済み)
  - ユーザ要求: `SystemVerilogLanguageServerとRtlEditorVscodeExtensionの間にSystemVerilogLanguageServerWrapperを介在させたい。
    WrapperでSystemVerilogLanguageServerの各種設定を行ってSystemVerilogLanguageServerを触らずにユーザがメニュー等の機能を拡張できるようにしたい。`
  - **確定した方針 (ユーザ決定)**: 案 A (インプロセス・ホスト) / ユーザ設定ディレクトリを含む / YAML の action は既存
    `ActionKind` 限定 / ツールメニューも拡張対象 / 実行ファイル名は `SystemVerilogLanguageServerWrapper`
  - **詳細は `memory/wrapper_architecture.md`** (本ファイルは要約)
  - **★ 案 A を選んだ理由 (案 B = プロキシとの比較)**: メニュー行の可否判定は**parse 済みノード**から決まる
    (そのファイルに parse 結果があるか、instance path があるか) ため、wire JSON しか見えないプロキシには判定できない。
    さらに `package.json` 生成は**繊細なテキスト splice** (`HierarchyMenuManifest.WriteToPackageJson`) で、
    複製がドリフトすると **Wrapper の行が無音でネイティブメニューに出ない**
  - **サーバ側の継ぎ目 (1 回だけ・挙動不変)**
    | 追加 | 内容 |
    |---|---|
    | `Server/LspServerOptions` | `MaxEagerParseFiles` (既定 200 = 旧 private const) / `ServerName` / `ServerVersion` / `Log` / `MenuContribution`。**既定はすべて旧ハードコード値** |
    | `Server/IMenuContribution` | ホスト固有の行。id が自分のものでなければ **null を返しサーバの既定処理へ** (= 追加のみ可、組み込み行の再定義は不可) |
    | `Server/LspServerHost` | `RunStdioAsync` / `RunTcpServerAsync` / `RunLoopAsync` (そのまま移設) |
    | `Server/LspServerSelfTest` / `Server/LspManifestTools` | `--selftest` と生成 CLI の本体 (Wrapper からも実行できるように) |
    | `Program.cs` | 上記を呼ぶ薄い殻。**引数・出力は完全互換** |
    | `LspHandler` | `Options` プロパティ (settable = 既存 `new LspHandler(core)` は既定のまま) / `MaxEagerParseFiles` を const から移動 / `serverInfo` を Options から / `rtl/toolMenu`・`rtl/hierarchyMenu` に `contributedByHost` |
  - **SystemVerilogCore 側 (UI フリーのまま)**
    - `HierarchyMenuCatalog.Entry.ContributedByHost` / `ToolMenuCatalog.Entry.ContributedByHost` = ホストが実行する行。
      `Register` は**組み込み行を置換できない** (両ホストが共有する行を片方だけ再定義するとメニューが食い違う)
    - `ToolMenuCatalog` に **`Register` / `Unregister` を新設** (従来は拡張点が無かった)
    - フックは**デリゲート** (`NavigateNodeMenuBuilder.ContributedRowReason` / `ContributedRowInvoker` /
      `ToolMenuBuilder.ContributedToolReason`)。SystemVerilogCore はサーバの型を知らないため。
      フックが null なら「どのホストも実行できない」= **行を出さずに unavailable として報告**
  - **Wrapper (`SystemVerilogLanguageServerWrapper`、サブモジュール)**
    | ファイル | 内容 |
    |---|---|
    | `Program.cs` | CLI (`--settings` を消費して残りを転送) + トランスポート選択 + `--wrapper-tool-commands` / `--write-sample-settings` |
    | `WrapperSettings` / `WrapperSettingsLoader` | 設定の形と探索順。**探索順: `--settings` → `SVLSP_WRAPPER_SETTINGS` → 実行ファイル隣 → ユーザ設定ディレクトリ** |
    | `WrapperMenuContribution` | 設定 → カタログ登録 + `IMenuContribution` の応答。**parse 結果 / ツリー / buffer は保持しない** |
    | `WrapperServerOptions` | 設定 → `LspServerOptions`。**未設定はサーバ既定のまま** (0 や "" を書くと挙動が変わる) |
  - **★ ユーザ設定ディレクトリを探索に入れた理由**: `<extension>/server/` は publish 出力で `update-server` が毎回空にする。
    そこに置いた設定ファイルは次の更新で消えるため、実用の設定場所にならない
  - **★ 壊れた設定でサーバを止めない**: 読めない / YAML 不正 / 未知キーは**既定値で起動**し 1 行ログ (`.setup.yaml` と同じ方針)
  - **★ 実装中に踏んだ罠 1 (YAML の `: `)**: `label: Wrapper: Show Files` は plain scalar の途中に `: ` があるため
    YAML が壊れる → **引用符で囲む**。サンプル設定もその形にした
  - **★ 実装中に踏んだ罠 2 (アイコンのキー名)**: `CamelCaseNamingConvention` は先頭だけ小文字化するので
    `VsCodeIcon` のキーは `vsCodeIcon` になる。`IgnoreUnmatchedProperties` のため `vscodeIcon` と書いても
    **受理されて無音で無視**された → プロパティ名を **`icon`** に変更し、回帰テストで固定
  - **★ 実装中に踏んだ罠 3 (自分のガードに弾かれた)**: 当初「行を `ContributedByHost = false` で再登録 → 実行 → 戻す」で
    組み込み action を実行していたが、**戻す再登録が「組み込み行は置換不可」ガードに弾かれ**、行がマーカーを失った。
    → カタログを書き換えず `NavigateNodeMenuBuilder.Invoke(..., runContributed: false)` で実行する形に変更
  - **拡張側 (`RtlEditorVscodeExtension`)**
    - `resolveServerCommand` / `resolveDebugServerCommand` が **Wrapper 優先**、素のサーバは後方互換でフォールバック
    - `--wrapper-tool-commands` で**設定由来の id → command 表**を起動時に取得 (JS 側に写しを持たない)
    - `systemverilogLsp.wrapperSettings` 設定 → `--settings`。**引数で渡す** (デバッグ起動でも同じ挙動にするため)
    - `hierarchy.js` / `messageView.js` / `uiView.js` / `uiRenderer.js` は **無変更** (wire 不変)
  - **スクリプト**: `bundle-server.js` / `make-vsix.js` / `update-server.bat` / `update-server.sh` (作業ツリーで削除されていたため復元) /
    生成 3 本 (`generate-hierarchy-menu` / `generate-hover-grammar` / `generate-badge-icons`) を Wrapper に。
    **publish 後に Wrapper と Server の両 DLL の存在を検証** (片方だけの束は起動するが何も答えない)
  - **回帰テスト新設 (`WrapperSettingsTests`, 35 件)**: 設定の解析 / 既定値 / 設定→カタログ / 設定→サーバオプション /
    登録 (組み込み行を置換できない・冪等) / 実行 (サーバの action 経由・再帰しない) / ツール行
  - **検証**: `dotnet build RtlEditor2.sln` **0 errors** / `dotnet test` **378 合格 / 1 失敗**
    (失敗は `HoverContent_BuildsModuleSignature` = **作業ツリーの `HoverContent.cs` の未コミット変更**
    「`_Defined in:` をコメントアウト」が原因。本作業と無関係)
  - **実測 (Wrapper を stdio で起動)**: `--selftest` が LSP 応答を返す / `--settings` の `server.name` が
    `serverInfo.name` に反映 / 設定に足した行が `--hierarchy-menu-manifest` の `commands` と
    `view/item/context` に現れる (icon も反映) / `--check-hierarchy-menu-manifest`・`--check-hover-grammar` が `[ok]`
  - **コミット**: SystemVerilogCore `4bea917` / SystemVerilogLanguageServer `b4c5396` /
    SystemVerilogLanguageServerWrapper `3a6f4e4` / RtlEditorVscodeExtension `bd34150` / メイン `b7775bf`
  - **Next (実機確認)**
    | # | 内容 |
    |---|---|
    | 1 | VS Code を完全終了 → `update-server.bat` (Wrapper が publish される) → Reload Window |
    | 2 | 階層 / hover / 補完 / snippet / AutoConnect / Messages が従来どおり |
    | 3 | `%APPDATA%\RtlEditor2\wrapper.settings.yaml` に 1 行足す → `Show Menu...` に即出る |
    | 4 | `npm run generate-menu` → Reload → **ネイティブ右クリックメニュー**にも出る |
    | 5 | F5 (compound) で Wrapper の C# にブレークポイントが張れる |
  - **既知の制約**: ネイティブメニューは `package.json` の再生成が必要 (VS Code が `contributes` を読み込み時に 1 回だけ読む)。
    `Show Menu...` は再生成なしで即反映される


## 進行中タスク: language server customize 4 要求 (S-1 完了)

- **ユーザ合意済みの 4 要求** (S-1〜S-4 の順で実装)
  | 段 | 要求 | 状態 |
  |---|---|---|
  | **S-1** | パラメータ別依存の収集 | **完了** (`1feca85` / テスト `5280d6a`) |
  | **S-2** | 再解析 API の改善・公開 | **完了** (`a7e586f` / テスト `fa4a5d3`) |
  | **S-3** | 起動タイムアウト対策 | **完了** (`0578e23` + `6ef60b7` / テスト `89fe05b`) |
  | **S-4** | プロジェクト設定の拡張口 | **完了** (`55d6ba0` / Wrapper `b2ccaa0` / テスト `6ea8448`) |

- **S-4 完了内容**: `IProjectInitializer` を継ぎ目として追加
  - `IProjectInitializer.ProjectInitialized(IVerilogProject)` を
    `LspServerOptions.ProjectInitializer` で渡す。**`GetOrCreateProject` が実際に
    生成したときだけ 1 回**呼ぶ (既存プロジェクトの再取得では呼ばない =
    生きている parse 結果を設定変更で壊さない)
  - **★ なぜ設定ファイルではなく C# か**: systemtask パーサは**デリゲート**なので
    YAML に書けない。宣言的な部分(区切り文字・コマンド語・タスク名)は YAML、
    デリゲートは C# という分担にした (既存の「宣言的設定はデータ、ロジックは C#」と同じ)
  - Wrapper: `projects:` セクション (`"*"` が既定、プロジェクト名が上書き、
    **フィールド単位でマージ**)。`WrapperProjectInitializer` が適用
  - **★ 罠**: `AnnotationCommands` のフィールドは `Unused` / `ToolOption` があり、
    `Project` は**無い**。ロール名の対応を実装と突き合わせて修正
  - **★ 無音で効かないのを防ぐ**: 未知のロール名・存在しないプロジェクト名は
    **警告ログ**を出す
  - 設定は**プロジェクト生成時のみ**適用。変更にはサーバ再起動が必要 (仕様として明記)
  - **検証**: `ProjectInitializerTests` **8 合格** / 全体 **423 合格 / 8 失敗**
    (既知の環境依存のみ、regression なし)

- **S-3 完了内容**: 走査待ちと parse 待ちを分離
  - `WorkspaceAnalysisState`(idle/scanning/parsing/ready/failed + file 数)と
    `rtl/workspaceStateChanged` 通知。`initialized` 後に push 開始
    (応答前の push は VS Code が捨てるため。古い "scanning" が後から届くより届かない方がましなので、
    キューに積まず現在状態を 1 回送る)
  - **★ 設計の核心**: **2 種類の待ちを分けた**
    | 待ち | 対象 | コスト | 使う場面 |
    |---|---|---|---|
    | **`WaitForScan`** | `project.Files` が揃うまで | 安い(ディレクトリ列挙) | `rtl/hierarchy` のツリー構築 |
    | **`PrepareAsync`** | 全ファイルの parse 完了 | 高い | `rtl/prepareAnalysis`、setup 行 |
  - **★ 最初の試みが 12 件のテストを壊した理由**: 両者を混同した。
    ツリー側で parse を待つと**元のブロッキングが 1 リクエスト後に戻る**。
    setup 側で走査だけ待つと**短いファイル一覧を無音で返す**
  - **★ 罠 1 (`_scanSettled` の設定漏れ)**: `_workspaceRoots` が空のとき
    (rootUri 無しで単一ファイルを開いた場合)は**走査の前に return** するため、
    フラグが立たず**全ツリー要求が 30 秒タイムアウト**した
    (`TopLevel_IsFast_EvenWithManySourceFiles` が 533ms → 30s)。
    **テストで発見**。`finally` と no-roots 経路の両方で設定するよう修正
  - **★ 罠 2 (走査中の例外)**: 走査が例外を投げると同じ形でタイムアウトする。
    同じく `finally` で保証
  - **検証**: 全体 **413 合格 / 8 失敗**(既知の環境依存のみ、**regression なし**)。
    新テスト 2 件: 260 ファイル(閾値超え)でもツリーが 3 秒以内 /
    root 無しでもブロックしない
  - コミット: SystemVerilogLanguageServer `0578e23` + `6ef60b7` / Tests `89fe05b`

- **S-2 完了内容**: `rtl/prepareAnalysis` を新設し、解析待ちを 1 箇所に集約
  - `Server/AnalysisPreparation.cs` (新規): `(project, scope)` をキーにした
    **in-flight タスク表**で合流。`GetOrAdd` の「作ったか/合流したか」で
    **owner だけがエントリを削除**する (他人のエントリを消すと 3 人目が重複起動する)
  - `rtl/prepareAnalysis { uri, scope }` → `{ state, filesTotal, filesParsed, filesPending, durationMs }`。
    **state を推測せず報告**する (`partial` を返せることが重要:
    不完全な file list を完全であるかのように出さないため)
  - `ResolveHierarchyMenuFile` も `AnalysisPreparation` 経由に変更
    → 標準 setup 行と wrapper 独自行が**同じ pass を共有**
  - **★ 二重走査しないことを「構造」で保証**: `EnsureProjectBuilt` の呼び出し元は
    **`AnalysisPreparation.cs` と定義元 `InMemorySystemVerilogCore.cs` の 2 つだけ**。
    テスト `WorkspaceParse_HasASingleCallSite` がこれを固定し、
    **`LspHandler.cs` に呼び出しを足すと失敗する**ことを実証済み
  - `WrapperContribution_HasNoParsePassOfItsOwn`: wrapper 側が独自の parse 管理を
    持たないことも構造で固定
  - **★ 挙動テストでは検出できない種類の要求**だった (2 つの待ちが両方成功し
    file list も正しくなるため、症状は「無駄な仕事」だけ) → 構造テストが必要
  - **検証**: `PrepareAnalysisTests` **6 合格** / 全体 **413 合格 / 8 失敗**
    (8 件は S-1 と同じ既知の環境依存のみ、regression なし)
  - コミット: SystemVerilogLanguageServer `a7e586f` / Tests `fa4a5d3`

- **S-1 完了内容**: `SimulationSetup` のメモ化キーにパラメータ上書きを追加
  - **原因**: `visitedKey` が「プロジェクト + ファイル + モジュール名」だけで、
    `sub #(.WIDTH(4))` と `sub #(.WIDTH(8))` が同一視され 2 つ目の subtree が skip された
  - **★ 実装中に判明した重要事実 (前提が変わった)**: `GenerateBlock` は
    **非選択分岐をパースせず読み飛ばす** (`GenerateBlock.cs` L125-145、
    `word.Active == false` で `Inactivated` を塗って `MoveNext` するだけ)。
    つまり **base parse には既定値側の分岐しか存在しない**。
    → 「パラメータ違いのモジュール」を拾うには **instance parse が必須**で、
    `ParseInstanceAsync` が作った結果を `GetInstancedParsedDocument` から引く形にした
  - **★ 罠**: instance キャッシュは **ファイルオブジェクト単位**。テストで
    新しい `VerilogFile` を作って登録しても、名前空間が持つファイルからは引けない
    (1 往復デバッグを要した)
  - 変更: `BuildVisitedKey`(キー生成)/ `FindInstanceParsedDocument`(キャッシュ引き)/
    `SearchHier` に `instanceParse` 引数追加。**ホスト型を一切名指ししない**
  - **検証**: `SimulationSetupTests` **6 合格**。**修正を戻すと wide.sv が欠けて失敗**することを実証。
    全体 **407 合格 / 8 失敗** (8 件は既知の環境依存のみ、regression なし)
  - コミット: SystemVerilogCore `1feca85` / Tests `5280d6a`

## 直近の修正 (完了・SimpleLLMAgent)

- **SimpleLLMAgent にワークスペース設定・セッション保存・左右ペインを追加 → 完了**
  (ビルド 0 errors、ストレージ層は使い捨てプローブで 26 項目検証、コミット済み)
  - ユーザ要求: `.agent/.setup` に agentSetting.json 形式で設定 / ワークスペース履歴をドロップダウンで選択 /
    左ペインにフォルダ・ファイルツリー (RtlEditor の NavigateView を参考) / 右ペインにセッションリスト /
    1 chat = 1 セッションで `.agent/sessions` 下に保存 / セッションクリックで履歴切替・途中から継続
  - **★ 設計判断 (ワークスペース履歴だけはワークスペース内に置けない)**: ドロップダウンは
    **ワークスペースを選ぶ前に**埋める必要があるため、履歴は `%APPDATA%\SimpleLLMAgent\agentSetting.json`
    (同一スキーマ) に置き、`.agent` 側はそのワークスペース固有の設定に使う
  - **★ `StartSessionAsync` を新設した理由**: 既存 `ResetAsync` は base prompt を
    **実際の LLM turn として送信**する。新規セッションでこれをやると **1 リクエスト無駄に消費**し、
    偽の turn が履歴に残る。→ base prompt を**バックエンド履歴に直接 seed** し、表示だけする
  - **★ `OpenSessionAsync` は tool call id の続き番号を復元する**: `AdvanceCounterFromToolResults` を
    読み込んだメッセージに適用。しないと再起動後に id が 0 に戻り単調増加が壊れる
  - **★ セッションフォルダに `session.json` が無くても一覧に出す**: メッセージは無事なのに
    メタデータだけ壊れた場合、隠すと会話が無音で失われる
  - **★ 壊れた設定でアプリを止めない**: 読めない / JSON 不正は既定値 + 1 行ログ (`.setup.yaml` と同じ方針)
  - **★ ツリーは stock `TreeView` + 遅延読み込み**: NavigateView の `TreeControl` は
    `AjkAvaloniaLibs` 依存を持ち込むため、`FileTreeNode.IsExpanded` で子を読む形に置き換え。
    プレースホルダ子ノードは展開矢印を描かせるためだけに存在し、行は非表示にする
  - ファイル: `Storage/AgentPaths|AgentSettings|AgentSettingsStore|AgentSession|AgentSessionStore.cs` /
    `Views/WorkspaceTreeView.axaml(.cs)` / `Views/SessionListView.axaml(.cs)` /
    `MainWindow.axaml(.cs)` 全面更新 / `LLM/ChatControl.axaml.cs` (StartSessionAsync・OpenSessionAsync・
    ClearItems・InputText・MessagesSaved・UserCommandSent)
  - **検証の実際**: `dotnet build` **0 errors** (12 警告は既存ファイル由来で本作業と無関係)。
    ストレージ層は Avalonia 非依存なので使い捨てコンソールプロジェクトで直接実行し **26 項目すべて PASS**
    (パス配置 / 履歴 20 件上限・重複排除・先頭移動 / 設定ラウンドトリップ / 破損ファイルのフォールバック /
    セッション作成・一覧順・孤立フォルダ / タイトル短縮 / メタデータラウンドトリップ)。プローブは削除済み
  - コミット: SimpleLLMAgent `d43c7c0`
  - **未検証**: 実機 (GUI) での動作確認。次は (1) 起動時に `.agent/.setup/agentSetting.json` が出来る
    (2) ドロップダウンに前回のワークスペースが出る (3) `+ New` → 送信 → 再起動してセッションクリックで継続
    を確認する

- **左ペイン (WorkspaceTreeView) の行間が広すぎる → 修正完了 (実測 32px → 15px)**
  - 原因は **2 つ**。stock `TreeView` の Fluent 既定 (タッチ向けの
    `Padding` / `MinHeight` / 1px `BorderThickness`) と、**遅延読み込み用プレースホルダ行が
    空白行として見えていた**こと (折り畳みフォルダの下に毎回 1 行空く)
  - **★ 罠**: `BorderThickness` は **`TreeViewItem` 自身**で 0 にする必要がある。
    テンプレートの `Border#PART_LayoutRoot` を狙った Setter は **`TemplateBinding` に負けて無音で無視**
    される (2px 残って気づいた)
  - 参考元 `NavigateView` は `ListBox` + `RowHeight = FontSize * 1.2` (=14.4px) で詰めている
  - **実測 (Avalonia.Headless プローブ)**: リーフ行 **32.0px → 15.0px**、プレースホルダ行 0、
    参考元の 14.4px にほぼ一致。プローブは削除済み
  - コミット: SimpleLLMAgent `c26dbe1`

- **★ 罠 (自分で作った MSB3541 で VS のビルドを壊した) → 復旧済み**
  - **症状**: Visual Studio だけが
    `MSB3541: Files は無効な値 "D:\...\SimpleLLMAgent\SourceSimpleLLMSimpleLLMAgent....checkbuild_tmp3 -p:BaseIntermediateOutputPath=...\net10.0\Avalonia.Base.dll" を含んでいます`
    で失敗。`dotnet build` は **0 errors** で通る
  - **原因**: 実行中アプリが `bin` をロックしていたため `-p:OutputPath=...` に退避してビルドしたが、
    途中で **シェルのクォートが壊れたコマンド** を実行し、
    `D:SourceSimpleLLM...` という **`:` を含む不正な名前のパス**が出力先として解釈された。
    MSBuild はそれを `obj/Debug/net10.0/SimpleLLMAgent.csproj.FileListAbsolute.txt` に
    **出力済みファイル一覧として 131 行記録**した
  - **★ なぜ `dotnet build` では再現しないか**: `FileListAbsolute.txt` は `IncrementalClean` が
    「過去に生成した出力」を覚えるための記録で、**古いエントリがビルドをまたいで残る**。
    VS は `AssignTargetPaths` でこの一覧を評価するため、不正パスで MSB3541 になる
  - **復旧**: `git -C SimpleLLMAgent clean -xfd -- obj` で `obj` を捨てて再生成。
    壊れた文字列は**このファイル 1 つにしか存在しない**ことを検索で確認済み
  - **検証**: Debug/Release 両方で `-t:Rebuild` **0 errors**、`obj` に壊れた文字列が**再発しない**ことを確認
  - **★ 教訓**: 稼働中アプリのロックを避けるための `-p:OutputPath=` 退避は、
    **必ず引用符なしの単純な値**で 1 回だけ実行する。値に `:` や空白が入ると不正パスになり、
    `obj` の `FileListAbsolute.txt` に**永続的なゴミとして残る**
  - **暫定防御**: `SimpleLLMAgent/.gitignore` に `....checkbuild_tmp*/` を追加済み (スクラッチ出力を追跡しない)

## 直近の修正 (完了)

- **複数 module ファイルを他ファイルから instance 化すると、全 instance が invalid 表示になり
  expand/collapse 状態も共有される** → 修正完了 (ビルド 0 errors、テスト 400 合格 / 8 失敗 (既知)、コミット済み)
  - ユーザ報告: `複数module A,B,Cが定義されている１ファイルがあったとき、別のファイルのmodule Dから、
    instance A,B,Cをつくった時の挙動がおかしい。instance A,B,Cのすべてのmoduleがinvalidハイライトになっており、
    Aのシンタックスハイライトが生きているよう。blockのexpand/collapse状態も同じものが使われている。`
  - **根本原因 (1 つで 2 症状)**: パーサは colour span / fold region を **append するだけ**で、
    ホストが所有するバッファを再 parse すると **前のパスの分が残る**
    | 症状 | 機序 |
    |---|---|
    | B, C が invalid / A だけ生きている | `ParseInstanceAsync` が `CreateDocument` 経由で **ファイルの live buffer** を掴み、instance として parse した。multi-block ファイルでは **skip した兄弟 block を `Inactivated` で塗る**ため、その灰が live buffer に残った (A は実際に parse された block なので生きていた) |
    | expand/collapse 状態が共有される | fold region も append のみ。instance を辿るたびに積み上がり、全 instance が同じ merged list を見ていた |
  - **修正1 (`SystemVerilogCore/Parsing/ParseEngine.cs`)**: `ParseInstanceAsync` は
    `hostDocument` が渡されない限り **`file.VerilogTextDocument` にフォールバックしない** (捨てバッファを使う)。
    instance の色は instance のもので、ファイルのものではない
  - **修正2 (同 `ResetPaint`)**: live buffer を再 parse する前に、これから置き換える paint を消す
  - **修正3 (`SystemVerilogCore/Documents/EditableTextDocument.cs`)**: `ResetPaint()` 新設 (`Colors` / `FoldRegions` を Clear)
  - **修正4 (`SystemVerilogLanguageServer/Server/InMemorySystemVerilogCore.cs` `ParseInstanceItem`)**:
    階層展開の instance parse に live buffer を渡さない (子を知るためだけの parse)
  - **★ クリック経路 (`ParseAndApplyInstance`) は逆で、live buffer を渡したまま**。
    開いている文書を「その instance として」表示するケースなので、`ResetPaint` で積み上がりだけ防ぐ
  - **★ エディタ (`CodeDocument`) は変更不要と確認**: parse ごとに別 document に塗り、
    `CopyColorMarkFrom` が `TextColors.LineInformation` を **代入で置換**する (merge しない) ため蓄積しない
  - **回帰テスト新設 (`WorkspaceHierarchyTests.MultiModuleFile_KeepsHighlighting_WhenOneBlockIsInstantiated`)**:
    A/B/C + D の構成で instance を 3 回クリックし、paint が **1 回分**であることを assert
    - **修正を戻すと span 数が 16 → 30 に増えて失敗**することを実証
  - 検証: `dotnet build RtlEditor2.sln -clp:ErrorsOnly` **0 errors** /
    `dotnet test --filter FullyQualifiedName!~ParseSvTestFile` **400 合格 / 8 失敗**
    (8 件は環境依存のみ: sv_tests コーパス無し 5 / 同梱サーバ未 publish 1 / `HoverContent` の既知 1 ほか。
    修正前も同じ 8 件で **regression なし**、合格数は新規テスト分 +1) /
    `WorkspaceHierarchyTests` **48 合格 / 0 失敗**
  - コミット: SystemVerilogCore `f8ba5b9` / SystemVerilogLanguageServer `008fc5b` / メイン `6a5e509`

## 直近の修正 (完了・第2弾)

- **複数 module ファイルの instance で「A 以外が常に invalid」「expand/collapse が共有」→ 修正完了**
  - 前回 (`6a5e509` / `f8ba5b9`) は **蓄積** を止めたが、**症状の本体は残っていた**
  - **真の原因 (`skipBlock`)**: `TargetBuildingBlockName` 指定時 (= 1 block だけを parse する
    instance parse) に、**skip した兄弟 block を `Inactivated` で塗り**、
    `AppendBlock(..., defaultClose: true)` で **fold region まで登録**していた
    | 症状 | 機序 |
    |---|---|
    | 常に A 以外が invalid | 制限 parse の結果は **その block のもの**。兄弟の灰が
      表示中の document に載り、parse された block だけ色が残る |
    | expand/collapse が共有 | 兄弟ごとに `defaultClose: true` の region ができるため、
      同じファイルの全 instance が同じ折り畳み状態になる |
  - **修正 (`SystemVerilogCore/Verilog/BuildingBlocks/Root.cs`)**: `skipBlock` は
    **色を塗らない・fold region を作らない**。全体 parse の `generate` 無効化の灰は別経路なので影響なし
  - 回帰テスト: クリックした block がハイライトされること (常に先頭でないこと)、
    兄弟が fold region でないことを assert。**修正を戻すと失敗**することを実証

- **SystemVerilog Messages が wait のままで何も表示されない → 修正完了**
  - **原因 (webview handshake 欠落)**: レンダラーは `ready` を送っておらず、
    `messageView.js` は `ready` を受けるまで `rtl/ui/open` を呼ばない設計だった。
    さらに webview の script 実行前に届いた `postMessage` は VS Code が **破棄**するため、
    初回 tree が失われて **永久に空** のまま (サーバ側は正常応答)
  - **修正**: `uiRenderer.js` が初回描画後に `{ type: 'ready' }` を post。
    `messageView.js` はその handshake を受けてから取得する
    (`uiView.js` は tree を document に埋め込むため元々 race しない)
  - 回帰テスト新設 (`WebviewScriptTests.Renderer_AnnouncesReadinessAndTheMessagesPaneWaitsForIt`)。
    **修正を戻すと失敗**することを実証
  - 検証: `dotnet build RtlEditor2.sln` **0 errors** /
    `dotnet test --filter FullyQualifiedName!~ParseSvTestFile` **401 合格 / 8 失敗** (既知の環境依存のみ)
  - コミット: SystemVerilogCore `37b9a00` / RtlEditorVscodeExtension `668c017` / メイン `dc234b7`

## 直近の修正 (完了・第3弾)

- **実測で原因を特定した (推測をやめた)**。`SystemVerilogLanguageServer.Tests/MultiModuleInstanceResolutionTests.cs`
  相当のプローブで **サーバの応答を実際に観測** した結果:
  `u_a` クリック → colouredModules=[a] / `u_b` → [b] / `u_c` → [c]。
  **サーバ側は正しく instance ごとに解決していた** = 原因はクライアント側だった

- **複数 module ファイルの instance が「常に A 以外 invalid」→ 修正完了**
  - **真の原因 (semantic token の再要求が無い)**: 拡張は
    `registerDocumentSemanticTokensProvider` を登録していたが、
    `onDidChangeSemanticTokens` を **公開していなかった**。
    VS Code は「文書のテキストが変わった」ときしか provider に再問い合わせしないため、
    `rtl/reparse` でサーバの parse 結果が変わっても **エディタの色は最初の parse のまま固定**。
    結果、どの instance をクリックしても **最初に parse された module の色** が残り、
    「A だけハイライトが生きている」ように見えていた
  - **修正 (`RtlEditorVscodeExtension/extension.js`)**: `semanticTokensChanged` (EventEmitter) を新設し、
    provider に `onDidChangeSemanticTokens: semanticTokensChanged.event` を渡す
  - **発火点**: (1) instance クリック後 (`hierarchy.js` の `reparseAndRefresh` が
    `onParsed` コールバックで通知) (2) `rtl/hierarchyInvalidated` push (保存 / 外部変更)
  - **★ 重要**: `rtl/reparse` はテキストを変えないので、**この通知が無いと色は絶対に更新されない**
  - 回帰テスト: `WebviewScriptTests.SemanticTokens_AreRefreshedAfterAnInstanceReparse`
    (**修正を戻すと失敗**することを実証)

- **SystemVerilog Messages が wait のまま → handshake を追加 (実機確認待ち)**
  - 前回 `uiRenderer.js` に `{ type: 'ready' }` の post を追加済み。
    サーバ側 (`rtl/ui/open` messages) は `UiProtocolTests` 7 件 + `MessageListControllerTests` で正常を確認済み
  - **追加の防御**: `resolveWebviewView` 末尾の `this.refresh()` を維持し、
    handshake が来なくても初回取得することを回帰テストで固定
    (`Renderer_AnnouncesReadinessAndTheMessagesPaneWaitsForIt`)

- 検証: `dotnet build RtlEditor2.sln -clp:ErrorsOnly` **0 errors** /
  `dotnet test --filter FullyQualifiedName!~ParseSvTestFile` **403 合格 / 8 失敗** (既知の環境依存のみ)
- コミット: RtlEditorVscodeExtension `4f64fa9` / Tests `c05ee06` / メイン `b25fc6e`

## 直近の修正 (完了・第4弾)

- **実測で切り分けをやり直した**。プローブで **サーバの実応答を確認**:
  `rtl/ui/open (kind=messages)` は `scope=active` / `scope=workspace` の両方で
  **正しい tree を返す** (counts / sev / loc / text 行つき)。`UiProtocolTests` 7 件も合格。
  → **Messages の不具合はサーバではなくクライアント**と確定

- **SystemVerilog Messages が空のまま → 修正完了 (未検証・実機確認が必要)**
  - **原因1 (無音失敗)**: `messageView.js` の `refresh()` が失敗経路をすべて
    `return` で終えていた。**ペインが空**なのか**リクエスト失敗**なのか区別できず、
    診断不能だった → `showProblem()` で **理由をペインに描画** するよう変更
  - **原因2 (webview ロード競合)**: サーバ応答をそのまま `postMessage` していた。
    VS Code は **webview の script 実行前の postMessage を破棄**するため、
    サーバが速いと tree が失われる → **`pendingTree` に保留し、`ready` handshake で flush**
  - **原因3 (`const` の TDZ)**: `semanticTokensChanged` を `wireClient` より **下** で
    `const` 宣言していた。`wireClient` が参照するため **TDZ で throw** しうる
    → `var` + provider 登録時に生成 + null ガード

- **複数 module の instance ハイライト → 前回の semantic token 修正を維持**
  - サーバ側は `MultiModuleInstanceResolutionTests` で **instance ごとに正しく解決**することを実測済み
  - `onDidChangeSemanticTokens` + `fireSemanticTokensChanged()` で再要求する実装は前回のまま

- 検証: `dotnet build RtlEditor2.sln -clp:ErrorsOnly` **0 errors** /
  `dotnet test --filter FullyQualifiedName!~ParseSvTestFile` **404 合格 / 8 失敗** (既知の環境依存のみ) /
  `WebviewScriptTests` **24 合格**
- コミット: RtlEditorVscodeExtension `914bafb` / Tests `81407a6` / メイン `038f9cc`
- **★ 未解決**: 実機での動作確認ができていない。次にやるべきは
  `Reload Window` 後の (1) Messages ペインに **理由のテキストが出るか**
  (2) instance クリックでハイライトが切り替わるか の確認

## 未解決課題

- **VS Code で拡張と C# の両方をデバッグする (compound 起動)** → 整備完了
  - ユーザ要求: `vscodeでVscodeExtensionを実行しつつ、vscodeでC#のコードのデバッグもしたい。`
  - **仕組み**: `SVLSP_SERVER_PORT` が設定されていると、拡張はサーバを **spawn せず TCP で接続**する。
    C# 側は `--port <n>` で待ち受ける。これで compound 起動
    (`Launch: SystemVerilog Language Server (C#)` + `Run Extension (connect to C# debug server) [compound only]`)
    が「C# をデバッガ所有で起動 + 拡張ホスト起動」の形で成立する
  - **★ 実測 (このターン)**: Wrapper を `--port 9250` で起動 → 127.0.0.1:9250 へ接続 →
    `initialize` (capabilities あり) / `didOpen` / `rtl/hierarchy` がすべて応答。**TCP 経路は動作する**
  - **★ 実測 (起動時間)**: Wrapper が listen するまで **約 520 ms** (デバッガなし 3 回計測: 535/507/523 ms)
  - **★ 修正1 (リポジトリ直下の `.vscode/launch.json` が素のサーバを指していた)**:
    `RtlEditorVscodeExtension/.vscode` と `RtlEditor2.code-workspace` は前回 Wrapper に直したが、
    **リポジトリをフォルダとして開いた場合に使われる** `.vscode/launch.json` が
    `SystemVerilogLanguageServer.dll` のままだった → **拡張が spawn しないバイナリをデバッグする**状態。
    `program` / `cwd` / `build-server` タスクを Wrapper に統一
  - **★ 修正2 (接続待ち 4 秒は短すぎた)**: デバッガなしで 0.52 秒なので 4 秒でも足りるが、
    **C# デバッガ配下はシンボル読み込みで遅い**。足りないと拡張は**無音で同梱サーバの spawn に
    フォールバック**し、セッションは動くが **C# ブレークポイントが張れない** (まさに避けたい症状)。
    → 既定を **20 秒**へ。`SVLSP_SERVER_CONNECT_TIMEOUT_MS` で上書き可。
    エラーメッセージにも「C# 側がポートを bind できていない可能性」を追記
  - **★ 修正3 (ポート使用中が無言で落ちていた)**: `TcpListener.Start()` の `SocketException` が
    そのまま throw され、生のスタックトレースだけが出ていた。→ **どのポートが取れなかったか**と
    **どうすればよいか (前のセッションを止める / 別ポート)** をログに出す
  - **★ 修正4 (connect 設定の名前がファイル間で不揃い)**: 直下の `.vscode/launch.json` だけ
    `[compound only]` が無く、単体起動を誘発しやすかった → 3 ファイルで統一
  - **回帰テスト新設 (`DebugLaunchConfigTests`, 15 件)**: 3 つの launch 定義ファイル
    (直下 / 拡張 / `.code-workspace`) について、C# 構成が **Wrapper を起動すること** /
    両者の**ポートが一致すること** / `stopAll` が `false` であること /
    connect 側の名前に `compound` が入っていること / `build-server` が Wrapper をビルドすること /
    接続待ちが 10 秒以上であること
    - **検証**: 直下の `launch.json` を stash で戻すと **2 件が失敗**することを実証
  - **検証**: `dotnet build` 3 プロジェクト **0 errors** (ソリューション全体の 24 エラーは
    稼働中の RtlEditor2.Desktop / Visual Studio による DLL ロック MSB3027/MSB3021 で本件と無関係) /
    `dotnet test` **378 合格 / 1 失敗** (失敗は作業ツリーの `HoverContent.cs` 未コミット変更由来・既知)
  - **Next (実機確認)**: VS Code で `RtlEditor2.code-workspace` を開く → `Ctrl+Shift+B` で
    `build-server` → `Ctrl+Shift+D` で **Extension + Language Server** を選び `F5` →
    (1) Extension Development Host が起動し RTL Hierarchy / hover / 補完が動く
    (2) **C# 側のブレークポイント (例: `LspHandler.HandleInitialize`) で止まる**
    (3) Extension Development Host で Reload Window しても再接続する
  - **★ 追加 (Visual Studio で C# をデバッグする方法)**: ユーザ質問
    `C#部をvisual studioでdebugする方法はある？` → **可能**。輸送路は同じで
    「誰がサーバを起動するか」だけが変わる
    | 手順 | 内容 |
    |---|---|
    | 1 | **Visual Studio** で `RtlEditor2.sln` を開き、スタートアッププロジェクトを `SystemVerilogLanguageServerWrapper` にし、起動プロファイル **Wrapper (debug with the VS Code extension)** で `F5` (`--port 9250` で待ち受け) |
    | 2 | **VS Code** で `RtlEditorVscodeExtension` を開き、**Run Extension (C# server started from Visual Studio)** で `F5` |
    - **★ 注意**: この場合 **compound は使わない** (2 つ目のサーバがポートを取り合う)
    - **新規 `SystemVerilogLanguageServerWrapper/Properties/launchSettings.json`**: 2 プロファイル
      - `Wrapper (debug with the VS Code extension)` = `--port 9250` (VS Code から接続する用)
      - `Wrapper (stdio)` = 引数なし。**最初の LSP 要求より前に走るコード**
        (引数解析 / 設定読み込み) に BP を置きたいとき用
    - **VS Code 側に専用構成を追加**: `Run Extension (C# server started from Visual Studio)`
      (ドロップダウンで「VS 主導」が分かるようにするため。既存の compound only と同内容 + 同じポート)
    - **実測 (両プロファイル)**: `--port 9250` → クライアント接続 + `initialize` 応答 /
      引数なし → stdin に framed `initialize` を書くと応答が返る。**両方とも動作**
    - **回帰テスト追加 (`DebugLaunchConfigTests` 18 件へ)**: `--port` を渡すプロファイルの存在 /
      stdio プロファイルの存在 / VS 用 VS Code 構成の存在とポート一致
      - **検証**: VS Code 側の構成を stash で戻すと 1 件失敗することを実証
    - **既知の制限**: **Edit and Continue は不可** (要求ハンドラはメッセージループ内で走り、
      プロセスがポートを保持する)。停止 → 再ビルド → `F5` (拡張は Reload Window で再接続)
    - **代替**: `dotnet run --project SystemVerilogLanguageServerWrapper -- --port 9250` で起動し、
      Visual Studio の **Debug > Attach to Process** で `SystemVerilogLanguageServerWrapper` を選ぶ
    - **ブレークポイントは両アセンブリで有効** (Wrapper が Server を参照して同一プロセスで
      LSP ループを回すため、VS が両方のシンボルを読み込む)
  - **★ launch.json の重複を解消 (ユーザ要求: 「必要なものだけに絞りたい」)**
    - **着手前の実測**: launch 定義が **3 ファイルに重複**していた
      (リポジトリ直下 `.vscode/launch.json` / `RtlEditorVscodeExtension/.vscode/launch.json` /
      `RtlEditor2.code-workspace` の `launch` ブロック)。
      しかも**内容がドリフト**していた (`[compound only]` の有無、4s/20s の記述、
      `Run Extension (C# server started from Visual Studio)` が拡張側にしか無い等)
    - **新しい分担 (目的で分ける)**
      | ファイル | 役割 | 内容 |
      |---|---|---|
      | **`<repo>/.vscode/launch.json`** | **デバッグ用 (唯一の定義元)** | 3 シナリオ: `Run Extension` / `Extension + Language Server` (compound) / `Run Extension (connect to C# server :9250)` |
      | **`RtlEditorVscodeExtension/.vscode/launch.json`** | **リリース確認用** | `Run Extension` 1 件のみ。**デバッグ輸送を設定しない** = インストール済み `.vsix` と同じ挙動 |
      | **`RtlEditor2.code-workspace`** | `launch` ブロックを**削除** | ワークスペースを開いても直下のファイルが読まれるため、3 つ目のコピーになる |
    - **`Run Extension (C# server started from Visual Studio)` を削除**: 接続専用の
      `Run Extension (connect to C# server :9250)` と**同一内容**だったため。
      接続はどのプロセスがサーバを起動したかに関係なく同じ仕事なので、
      名前だけ違う 2 件はドロップダウンを長くするだけだった
    - **`Run Extension (connect to C# debug server) [compound only]` を
      `Run Extension (connect to C# server :9250)` に改名**: 「やってはいけないこと」ではなく
      「何をするか (9250 に接続する)」を名前にした
    - **回帰テスト (`DebugLaunchConfigTests` 14 件へ再構成)**:
      - **`DebugConfigurations_LiveInOneFileOnly`**: `.code-workspace` に `launch` が**無いこと** /
        直下ファイルが 3 シナリオと compound を持つこと / 拡張側は **`Run Extension` 1 件のみで
        compound も `env` も無いこと**
      - `ReleaseCheck_HasNoDebugTransport`: リリース確認用が `SVLSP_SERVER_PORT` を設定しないこと
      - 既存: Wrapper を起動 / ポート一致 / `stopAll` false / 接続専用の名前にポートが入る /
        `build-server` が Wrapper / 接続待ち 10 秒以上 / VS プロファイル 2 種
      - **検証**: `.code-workspace` に launch を戻すと `must not carry a launch block` で**失敗**することを実証
    - **検証**: `dotnet test` **406 合格 / 1 失敗** (失敗は `HoverContent.cs` の未コミット変更由来・既知)

- **AutoConnect の計算ロジックが二重管理になっている (デスクトップ版と LSP 版)** → 未着手
  - 現状: `CodeEditor2VerilogPlugin/CoreBridge/AutoConnectAdapter.cs` (LSP 用・UI フリー) と `CodeEditor2VerilogPlugin/Views/AutoConnectWindow.axaml.cs` の `ConnectionItem.GetCantidates()` (デスクトップ用・Avalonia) が **同じ照合規則を別実装で持っている**
    - 規則: ポート名と完全一致、または `_I` / `_O` / `_IO` を除いた名前と一致 (大文字小文字無視)
    - 片方だけ直すとデスクトップ版と VS Code 版で候補がずれる (ドリフト源)
  - 修正方針: `AutoConnectWindow` を `AutoConnectAdapter.Build()` の結果 (`AutoConnectModel`) を描画するだけに痩せさせる
    - `AutoConnectWindow(AutoConnectModel model)` コンストラクタに変更し、`ConnectionItem` は `AutoConnectPort` を保持して表示のみ担当
    - `Complete()` は `AutoConnectAdapter.Apply()` 相当の処理を呼ぶ (または選択結果を返して呼び出し側で適用)
    - 注意: `AutoConnectWindow` は `ColorLabel` で色付き表示しているため、`AutoConnectPort` に色情報 (または `ColorType`) を持たせるか、表示側で名前から色を決める必要がある
  - 検証方法: デスクトップ版で AutoConnect を開き、LSP 版 (`rtl/autoConnect`) と同じ候補が出ることを確認。`AutoConnectTests` の 5 件が引き続き合格すること
  - 関連コミット: SystemVerilogCore `f580251` / CodeEditor2VerilogPlugin `36f328e` / SystemVerilogLanguageServer `84b04d9` / メイン `378af10`

- **AutoConnect の Webview が Avalonia 版の対話キー操作を再現していない** → 仕様 (対応不要)
  - Avalonia 版: ↑↓ で行移動、Space/← で Accept、→ で Reject、Enter で確定、Escape でキャンセル
  - Webview 版: 各行の `<select>` で候補を選び、Apply / Cancel ボタンで確定
  - 意図的な差異 (LSP にキー操作を持ち込まない方針)。ただし「キーボードだけで完結させたい」要望が出たら Webview 内に JS のキーハンドラを追加すれば再現可能

- **AutoConnect の Webview がポートの型・ビット幅を表示していない** → 未着手 (任意)
  - Avalonia 版も表示していないため機能差はないが、`AutoConnectPort` に `DataType` / `BitWidth` を足せば Webview 側で表示できる (接続ミスの発見に有用)
  - 実装箇所: `SystemVerilogCore/AutoConnect/AutoConnectModel.cs` にフィールド追加 → `AutoConnectAdapter.Build()` で `port.DataObject?.DataType` から設定 → `autoConnectView.js` の `buildHtml` で列追加

- sv-tests 最新状況 (確認) → 全 1033 件で失敗 2 / 合格 1031 / regression なし
  - 計測: `dotnet test SystemVerilogLanguageServer.Tests/SystemVerilogLanguageServer.Tests.csproj --no-build --filter "FullyQualifiedName~ParseSvTestFile"`
  - 失敗 2 件の内訳: 5.6.4--compiler-directives-include (環境依存・対応不要) / 24.3--program (トークナイザ offset drift・保留)
  - ユーザ要求「8.8--typed_constructor_param を修正」への対応: **既に解決済み**。コード修正は不要 (該当テストは pass)
    - 当初 6 件あった POS-ERROR のうち 4 件 (8.8--typed_constructor_param / 5.6.1--nonescaped-access / 16.12--property-iff / other.sv) は後続コミット (`aa6e941` parameter_port_list 形式の class parameter を prototype で Defined 化 / `d0710f1` escaped identifier bug 修正 等) で解消済み
    - 現状の注目残課題は 24.3--program (WordPointer offset drift) のみ


## メモ

- `.agents/rules.md`と`.agents/overview.md`を参照すること
- サブモジュール構造のため、コミット時は`git -C`を使用すること
- ビルド確認は`dotnet build "RtlEditor2.Desktop.csproj" -clp:ErrorsOnly`


## 履歴の場所

完了済みタスクの記録 (経緯・原因・実測値・コミットハッシュ) は `memory/history/` にあります。
索引は `memory/history/README.md`。**このファイルには現在の状態だけを書く**
(タスクが完了したら、要約を 1 行ここに残して詳細は history へ移す)。
