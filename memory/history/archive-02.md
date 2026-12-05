# 作業履歴 archive-02

`memory/state.md` から移した完了済みタスクの記録です。
索引は `memory/history/README.md`。

---

- **Stage H (19) 完了: 本丸に着手 — instance 解決を契約化 / 残る阻害要因を cache key 1 点に特定** (ビルド 0 errors、テスト 1313 合格)
  - ユーザ指示: `進めて`
  - **今回の成果: 2 つの読み手を契約化 (editor 側、挙動は不変)**
    | 箇所 | 前 | 後 |
    |---|---|---|
    | `ProjectProperty.GetInstancedBuildingBlock` | `DefinitionNameSpace.GetFile(...) as Data.VerilogFile` | **`as IVerilogSourceFile`** |
    | `InstanceTextFile.ParsedDocument` | `SourceVerilogFile?.GetInstancedParsedDocument(key)` | **`SourceTextFile as IVerilogSourceFile`** |
    - どちらも「登録されたファイルを plugin 具象型に絞り込む」箇所で、ホスト自身のオブジェクトが登録されると
      解決できなくなる原因だった。契約経由にしても editor の挙動は不変 (全 1313 合格)
  - **★ 二分探索で残る阻害要因を 1 点に特定 (実測)**
    - 上記 2 つを契約化した後も、**parse の file 引数を `this` にすると 5 テストが失敗**する
      (`ParameterOverride_DoesNotReportDuplicateParameter` が `8` のまま など)
    - **原因 = instance parse の CACHE KEY の食い違い**
      - 読み手 (`InstanceTextFile`) のキーは `ParsedDocument.KeyGenerator(source, name, overrides)` で、
        先頭に **`source.VerilogProject?.Name`** が入る
      - `InstanceTextFile.VerilogProject` は **workspace プロジェクト** (名前 = フォルダ名) を返す
      - 一方 `InMemoryFile` の `IVerilogSourceFile.VerilogProject` は **共有 `ParserProjectStub`**
        (名前は `"lsp"`) を返す → **キーが一致せず、override 付きの結果が見つからない**
    - **対処**: parse の file 引数は plugin の `VerilogFile` に戻した (理由をコード内コメントに明記)。
      **契約化の前提は「`InMemoryFile.VerilogProject` を workspace プロジェクトに揃える」こと** 1 点に絞れた
  - **実測 (成果)**
    | 計測 | 前 | 後 |
    |---|---|---|
    | LSP の `pluginVerilog.` 依存 | 44 箇所 | **44 箇所** (この段は editor 側の契約化が主) |
    | **editor 側の「具象型への絞り込み」** | 2 箇所 | **0** |
  - **検証**: `CodeEditor2VerilogPlugin` / `SystemVerilogLanguageServer` / `RtlEditor2.Desktop` 0 errors /
    `dotnet test` **1313 合格 / 0 失敗**
  - **コミット**: CodeEditor2VerilogPlugin `dda9bd2` / SystemVerilogLanguageServer `80b057d`、メイン `d6a5f80`
  - **★ 追加検証 (同じセッション内で実施したが通らなかった 2 案・記録)**
    | 試したこと | 結果 | 分かったこと |
    |---|---|---|
    | `VerilogProject` を **workspace プロジェクト** (`ProjectOwner`) に変更 | 5 件失敗のまま | **キーの先頭は原因ではない**。むしろ読み手 (`InstanceTextFile.Project`) は plugin プロジェクトなので、ここを変えると**新たに不一致を作る**。**`ParseFile.VerilogProject` のままが正しい** (戻した) |
    | `RegisterInstanceParsedDocument` の書き込み先を明示的に `ParseFile` に固定 | 5 件失敗のまま | 書き込み先は既に `ParseFile` 経由だった。**書き込み側は原因ではない** |
    - **真因 (実測で確定)**: 読み手 `InstanceTextFile.ParsedDocument` は **`SourceTextFile` (plugin の
      `VerilogFile`) の表**を引く。一方 parse に `this` を渡すと、結果は **`this` の表**に入る
      (契約の `GetInstancedParsedDocument` が `ParseFile` へ委譲するため、**`this` 経由で書いても
      `ParseFile` の表に入る**はずだが、実測では読み手が別インスタンスを見ている)
    - **結論**: この 1 点は**同一インスタンス性**の問題で、契約の追加では解けない。
      `InstanceTextFile.SourceTextFile` が指す plugin `VerilogFile` と、`ParseFile` が返す plugin
      `VerilogFile` が**同一オブジェクトであることを保証する**設計 (item tree 経由の解決をやめる) が必要
  - **★ 真因を確定 (4 回目の試行で判明 / 実測)**
    - 追加で `VerilogModuleInstance.Create` の `GetEditorFile` を「契約で解決 → 絞る」に変更した
      (**この修正自体は有効なので採用**。契約だけのファイルでもインスタンスノードを作れるようになった)
    - それでも parse の file 引数を `this` にすると **5 件失敗**した
    - **真因 = item tree が editor item を要求する**
      - 階層は editor の `Updater` が作り、その全ノードは **editor item**
        (`VerilogModuleInstance` など = `CodeEditor2.Data.TextFile` を包む)
      - `VerilogModuleInstance.Create` は名前空間から宣言ファイルを引いて
        **`IVerilogRelatedFile` に絞り、`TextFile` として包む**。ここは**本質的に editor 側の処理**
      - よって名前空間にホスト自身のオブジェクトを登録すると**インスタンスノードが 1 つも作られず**、
        クリック経路が「インスタンスではない」と判定する
    - **結論**: parse の file 引数を契約化するには、**先に item tree 自体を契約化する**
      (= 階層を editor の `Updater` に依存させない) 必要がある。順序が逆では通らない
  - **★ Stage H (20): item tree の抽象化を実施 (ユーザ指示 `item treeの抽象化を避けて分離はできないのは明らかです。進めて`)**
    - **分かったこと**: 階層の**一覧**は既に `VerilogTreeBuilder` 経由だった。`Updater` 依存は
      **クリック経路 (`RebuildAsInstance`) と `PrepareItemTree` の 3 箇所だけ**だった
    - **実装**: `RebuildAsInstance` を builder に切り替え
      - `InMemoryTreeNode.InstantiatingItem` を新設 (`IBuildingBlockInstantiation?` を返す。
        `ModuleInstantiation` / `InterfaceInstantiation` を switch せずに済む)
      - `InMemoryFile.CreateTreeNode()` を新設 (一覧とクリックで同じ根を使う)
      - `GetFileForUri` を新設 (URI → `InMemoryFile`)
      - **`GetUpdatedChildren` を削除** (呼び出し元がゼロになった)
    - **実測 (成果)**
      | 計測 | 前 | 後 |
      |---|---|---|
      | LSP の `pluginVerilog.` 依存 | **44 箇所** | **34 箇所** |
      | `VerilogCommon.Updater` 依存 | 3 | **1** (`PrepareItemTree` = simulation setup 用) |
    - **★ 重要な実測**: この後 **parse の file 引数を `this` にすると失敗が 5 件 → 1 件に減った**
      - 残る 1 件 (`ParameterOverride_DrivesPortWidthCheck`): **親の再 parse 中**に
        `ModuleInstantiation.ParseAsync` → `CreateInstanceItem` → `VerilogModuleInstance.Create` が
        **editor の `TextFile` を要求**するため、契約だけのファイルではインスタンスが作れない
      - つまり **item tree の抽象化は正しい方向で、効果も出ている**。残りは
        **`CreateInstanceItem` (parser がホストにインスタンス item を作らせる口)** の扱い 1 点
    - **検証**: 全プロジェクト 0 errors / `dotnet test` **1313 合格 / 0 失敗**
    - **コミット**: SystemVerilogLanguageServer `43e7bfc` `d8452e2`、メイン `221fc5a` `b064bf6`
  - **★ Stage H (21): `SimulationSetup` を契約化 / `Updater` 依存をゼロに**
    - **新契約 `IVerilogInstanceItemSource`** (`Documents/IVerilogSourceFileInstanceCache.cs` 内):
      `object? FindInstanceItem(string name)`。`SimulationSetup` が `file.Items` を 3 箇所で読んでいた
      のを契約経由に (`VerilogFile` は自身の `Items` を返すだけ、LSP は builder の子を返す)
    - **`PrepareItemTree` を無害化** (LSP は builder から答えるので準備不要) →
      **`VerilogCommon.Updater` 依存が 3 → 0**
    - **実測 (成果)**
      | 計測 | 前 | 後 |
      |---|---|---|
      | LSP の `pluginVerilog.` 依存 | **34 箇所** | **32 箇所** |
      | `VerilogCommon.Updater` 依存 | 3 | **0** |
    - **★ parse の file 引数を `this` にすると 6 件失敗 (新たに判明)**
      | 失敗 | 症状 |
      |---|---|
      | `IncludeInsideModuleBody_Resolves` | module 本体の `` `include `` が解決しない (`illegal file`) |
      | `SimulationSetupEntry_IsOfferedAndListsTheFiles` | `files (1)` で `leaf.sv` が欠落 |
      | `InstanceClick_RegistersInstanceParsedDocuments` | `top.sv has no instance 'u_child' (items: )` |
      | `BitWidthMismatch_IsWarning` / `ParameterOverride_DrivesPortWidthCheck` | override が効かない |
      | `HierarchyNodes_CarryPresentationMetadata` | 位置が null |
      - **原因は 1 点**: `ModuleInstantiation.ParseAsync` の **`CreateInstanceItem`** が
        editor の `VerilogModuleInstance.Create` を呼び、**`TextFile` を要求**する。
        契約だけのファイルでは item が作られず、**その後の `ChildItems.AddOrUpdate` /
        `AcceptVerilogParsedDocumentAsync` が丸ごとスキップ**される
        (インスタンスの即時 parse が走らない = include も override も効かない)
    - **検証**: 全プロジェクト 0 errors / `dotnet test` **1313 合格 / 0 失敗**
    - **コミット**: SystemVerilogCore `7973ccc` / CodeEditor2VerilogPlugin `fc31b9e` /
      SystemVerilogLanguageServer `6e095b2` `d43d40d`、メイン `c975923` `d68d52e`
  - **★ Stage H (22): settings ラッパーを実装 (`CreateInstanceItem` を null に)**
    - **新規 `Server/InMemoryParserSettings.cs`**: plugin の `ProjectProperty` を包み、
      `IVerilogParserSettings` の 15 メンバを転送。**`CreateInstanceItem` だけ null を返す**
      (契約 doc に「item tree を持たないホストは null」と明記済み = 契約違反ではない)
    - `InMemoryProject.Settings` がこのラッパーを返すようにした (キャッシュして同一インスタンス)
    - **★ 実測: これだけでは parse の file 引数を契約化できなかった (6 → 4 件失敗)**
      | 失敗 | 症状 |
      |---|---|
      | `IncludeInsideModuleBody_Resolves` | module 本体の `` `include `` が解決しない |
      | `SimulationSetupEntry_IsOfferedAndListsTheFiles` | `files (1)` で `leaf.sv` 欠落 |
      | `InstanceClick_RegistersInstanceParsedDocuments` | `top.sv has no instance 'u_child'` |
      | `HierarchyNodes_CarryPresentationMetadata` | 位置が null |
      - **原因**: `ModuleInstantiation.ParseAsync` の **`CreateInstanceItem` が null を返すと、
        インスタンスの即時 parse ブロック全体がスキップされる**
        (`instance != null && baseParser != null` の中に parse と `AcceptVerilogParsedDocumentAsync` がある)
      - **試した修正**: `else` 節で parser 自身に `ParseEngine.ParseInstanceAsync` を回させる実装を入れた
        → **6 → 4 件に減少**したが緑にならず、`baseFile` (plugin ファイル) 経由では
        `InMemoryFile` 側のキャッシュに載らないため**原理的に届かない**と判断して撤回
    - **検証**: 全プロジェクト 0 errors / `dotnet test` **1313 合格 / 0 失敗**
    - **コミット**: SystemVerilogLanguageServer `6c7165f`、メイン `4c369a1`
  - **Next (設計判断が必要)**
    1. **`ModuleInstantiation.ParseAsync` の即時 parse ブロックを「ホスト非依存」に組み直す** —
       現状は「ホストが item を作る」ことが parse の前提になっている。
       **item を作らずに parse だけ行う経路**を第一級にすれば、`CreateInstanceItem` は
       **エディタの表示都合だけ**のフックになる (LSP は null のままでよい)
       - 具体的には「instance の parse」と「item tree への登録」を分離し、
         parse は常に走らせ、登録だけをホストに任せる
    2. これが通れば parse の file 引数 (約 10 箇所) を契約化でき、`_verilogFile` / `CreateVerilogFile` が消える
    3. 残る 32 箇所の内訳: item tree 構築 約 14 / parse 用 `VerilogFile` 約 12 / コメント 2
  - **★ Stage H (23): parse と item 登録を分離 (parse は常に走る)**
    - **`ModuleInstantiation.ParseAsync`** の即時 parse ブロックに **`else` 節**を追加:
      ホストが item を作らない (`CreateInstanceItem` が null) 場合も、
      **parser 自身が `ParseEngine.ParseInstanceAsync` を回す**ようにした
      — 「parse すること」と「item tree に登録すること」を分離し、**登録だけをホスト任せ**に
    - **新契約 `IVerilogInstanceItemSourceProvider.RegisterInstanceItem(name, parsed)`**:
      item tree を持たないホストが「parse したインスタンス」を名前で答えられるようにする。
      LSP は `Dictionary<string, ParsedDocument>` に記録し、
      `IVerilogInstanceItemSource.FindInstanceItem` が**記録済みを最優先**で返す
    - **検証**: 全プロジェクト 0 errors / `dotnet test` **1313 合格 / 0 失敗**
      - 途中経過: 4 件 → **parameter override 5 件は全合格** まで到達
    - **コミット**: SystemVerilogCore `a26de8b` / SystemVerilogLanguageServer `9cefe49`、メイン `a09cb3e`
  - **Next (残る 4 件の性格 = 実測済み)**
    | 失敗 | 原因 (実測) |
    |---|---|
    | `IncludeInsideModuleBody_Resolves` | `word.RootParsedDocument.File` が **plugin ファイル**なので、`instanceText` が空になり include が解決しない |
    | `InstanceClick_RegistersInstanceParsedDocuments` | テストが **plugin の item tree** (`file.Items`) を直接検証している。LSP は item tree を持たないので、**テスト側の検証方法**を契約ベースにする必要 |
    | `SimulationSetupEntry_IsOfferedAndListsTheFiles` | 同上 (item tree 経由の収集) |
    | `HierarchyNodes_CarryPresentationMetadata` | 位置が null (instance parse の descriptor) |
    - **判断**: これらは「LSP が item tree を持たない」ことを**テストがまだ前提にしていない**ため。
      実装ではなく**テストの検証方法**を契約ベースに変える必要がある (実装は正しい方向)
    - **parse の file 引数は引き続き plugin ファイル** (`word.RootParsedDocument.File` が plugin 側のため、
      instance parse のテキストがそこから取れない)
  - **★ ユーザ指摘 (Stage H (25) の設計方針・最重要)**
    > `InMemorySystemVerilogCore` 自体が Item Tree を持って、Updater も持つ。しか方法がないと思います。
    > `InMemorySystemVerilogCore` の代わりに `Data.Item` / `pluginVerilog.Data` をまるごと持ってきて
    > LSP と接続できるようにするしかないのでは
    - **指摘は正しい (実測で確認)**: LSP は**既に** `Data.Item` ツリーを持っている
      (`InMemoryProject._pluginItems` = `Dictionary<string, CodeEditor2.Data.TextFile>`、
      `RegisterPluginItem` / `GetPluginItem` で管理し、`Folder` も作って `parent.Items.AddOrUpdate` している)。
      つまり **`Data.Item` ツリー + Updater が既にあり、その上に `InMemoryTreeNode` という
      2 本目のツリーを私が作ってしまっていた**。同じものの表現が 2 つある状態
    - **だから `CreateInstanceItem` が null でも足りない**: 1 本目のツリー (`Data.Item`) を
      作らないと、`include` 解決 (item tree 経由) も `SimulationSetup` も動かない。
      2 本目 (`InMemoryTreeNode`) だけでは原理的に届かない
    - **`Data.Item` が UI 依存か実測**: `Item.cs` の Avalonia 参照は **`Remove()` の 1 箇所だけ**
      (`Dispatcher.UIThread.CheckAccess` / `Post`)。それ以外の言及はすべて経緯コメント。
      **`Item` 自体はほぼ UI フリー**なので、「まるごと持ってくる」方は現実的
  - **★ 今回の修正 (指摘に沿って戻した)**: `PrepareItemTree` を **Updater 実行に戻した**
    (`IVerilogInstanceItemSource` で builder から答える形は残すが、`Data.Item` ツリーを正とする)。
    全 1313 合格を維持
  - **Next (ユーザ指摘の設計に進むための段取り)**
    1. **`InMemoryTreeNode` (2 本目のツリー) を廃止し、`Data.Item` + Updater に一本化する**
       - 一覧 (`GetHierarchyChildren`) は `pluginFile.Items` (= Updater が作った `Data.Item`) を
         `IVerilogHierarchyNode` 経由で descriptor に変換する
       - クリック (`RebuildAsInstance`) も同じツリーを辿る
       - `IVerilogTreeNodeFactory` / `VerilogTreeBuilder` は**エディタ側の実装**として残す
         (LSP は Updater 経由で同じ結果を得る)
    2. これで `CreateInstanceItem` が**必要になる** (1 本目のツリーを作るため) ので、
       `InMemoryParserSettings` の `CreateInstanceItem` は **plugin の実装に戻す**
    3. その後 parse の file 引数を契約化できる
    4. **注意**: `Item.Remove()` の `Dispatcher` 依存は、LSP では
       `Dispatcher.UIThread.CheckAccess()` が false を返し `Post` が何もしない可能性がある
       (要確認)。必要なら `Item` 側にフックを足す
  - **注意**: この領域は**同じ失敗 (5 / 6 / 4 件、`5` が `8`) を 6 回踏んでいる**。
    変更したら必ず `--filter FullyQualifiedName~ParameterOverride` で即確認すること

- **Stage H (18) 完了: parse の file 引数の阻害要因を二分探索で確定 + instance キャッシュを契約化** (ビルド 0 errors、テスト 1313 合格)
  - ユーザ指示: `続けて`
  - **★ 二分探索で確定した事実 (推測ではなく実測)**
    - `ParseSystemVerilogAsync` の **file 引数だけ**を `this` (InMemoryFile) に変えると
      `ParameterOverride_DoesNotReportDuplicateParameter` が `5` 期待に対し **`8`** を返して失敗する。
      **この 1 引数を戻すと 1313 全合格に復帰**する
    - つまり阻害要因は「名前空間の契約」ではなく **登録されるオブジェクトの同一性** 1 点
    - 理由: parse は与えられた file を**そのまま** `DefinitionNameSpace` / `PackageNameSpace` /
      `UnitNameSpace` に登録する。読み手は登録された file を **plugin の `IVerilogRelatedFile` に絞り込む**
      (`Data/VerilogNameSpaceExtensions.GetEditorFile` 1 箇所 + `InstanceTextFile` のキャッシュ key)。
      ホスト自身のオブジェクトを登録すると、その絞り込みが全部外れる
    - **この理由をコード内コメントに明記** (再挑戦時に同じ回り道をしないため)
  - **今回の成果: instance キャッシュの無効化を契約へ**
    - `IVerilogSourceFileInstanceCache` に **`ClearInstanceParsedDocuments()`** を追加
      (editor 側は既存メソッドの明示的実装、LSP 側は `ParseFile` へ委譲)
    - `InMemorySystemVerilogCore` の `(textFile as pluginVerilog.Data.VerilogFile)?.ClearInstancedParsedDocuments()`
      を契約経由に置換
  - **実測 (成果)**
    | 計測 | 前 | 後 |
    |---|---|---|
    | LSP の `pluginVerilog.` 依存 | **45 箇所 / 2 ファイル** | **44 箇所 / 2 ファイル** |
    | うち `InMemorySystemVerilogCore.cs` | 39 | **38** |
  - **検証**: `SystemVerilogCore` / `CodeEditor2VerilogPlugin` (0 errors) /
    `SystemVerilogLanguageServer` (0 errors) / `RtlEditor2.Desktop` 0 errors /
    `dotnet test` **1313 合格 / 0 失敗**
  - **コミット**: SystemVerilogCore `0b397ac` / CodeEditor2VerilogPlugin `3721660` /
    SystemVerilogLanguageServer `8d6db77` `0128187`、メイン `25687ff` `141bb45`
  - **★ 残り 38 箇所はすべて「item tree / 名前空間の同一性」に由来する (実測で分類済み)**
    | 系統 | 箇所 | 除去に必要なこと |
    |---|---|---|
    | **plugin item tree 構築** (`VerilogFile` / `VerilogHeaderFile` / `CodeDocument` / `Plugin().Register()` / `ProjectProperty`) | 約 14 | include 解決が `IVerilogIncludeFileFactory` 経由なので**既に契約化済み**。残るのは「item を作る」こと自体 = **ホストが item tree を持たない設計**にする必要 |
    | **parse 用 `VerilogFile`** (`_verilogFile` / `CreateVerilogFile` / `GetPluginVerilogFile` / `GetPluginFileForUri`) | 約 15 | **上記の同一性 1 点**が解ければまとめて外れる |
    | **Updater 経路** (`VerilogCommon.Updater`) | 3 | item tree 自体の契約化 |
    | **simulation setup** | 6 | `SimulationSetup` の契約化 (本丸) |
    | コメント / doc | 2 | 変更不要 |
  - **判断**: これ以上進めるには **「LSP が plugin の item tree を持たない」設計変更** (include 解決を
    ホスト非依存にする + `SimulationSetup` の契約化) が必要で、**段階 3 の本丸そのもの**。
    個別の契約追加では削れない領域に到達した

- **Stage H (17) 完了: 名前空間ファイル契約を実装 (段階 3 の第 3 弾)** (ビルド 0 errors、テスト 1313 合格)
  - ユーザ指示: `続けて`
  - **やったこと**: `InMemoryFile` に **`IVerilogNameSpaceFile`** を実装
    (`FindRootNamedElement` / `Id` / `ProjectName` / `FileRelativePath` / `ParsedResult`)。
    `IVerilogNameSpaceFile` は**既に UI フリーな契約**だったので、実装を足すだけで済んだ
  - **★ 実測で分かったこと (重要・再挑戦時の注意)**: 契約を実装しても
    **parse の file 引数を契約に置換すると 8 テストが失敗**する
    | 症状 | 原因 |
    |---|---|
    | `ReparseAsInstance_AppliesParameterOverrides` が「instance として parse されない」 | instance parse の結果が **plugin 側のキャッシュ表**に入らない |
    | `ParameterOverride_DoesNotReportDuplicateParameter` が `8` のまま (期待 `5`) | instance キーが一致せず、宣言時の既定値で読まれる |
    | `BitWidthMismatch_IsWarning` / `ParameterOverride_DrivesPortWidthCheck` | 同上 (override が効かないので幅チェックが成立しない) |
    | `InstanceClick_RegistersInstanceParsedDocuments` | 同上 |
    - **原因**: parse は与えられた file を **そのまま名前空間へ登録**する。読み手
      (snippet の module 解決 / definition / `InstanceTextFile` の instance キャッシュ key) は
      登録された file を **plugin の `IVerilogRelatedFile` に絞り込む**ため、
      ホスト自身のオブジェクトを登録すると**すべての lookup が外れる**
    - **対処**: `FileRelativePath` を plugin 側の値に揃える修正は**採用** (キーのずれを防ぐ)。
      parse の file 引数は plugin の `VerilogFile` に戻した (理由をコード内に明記)
    - **教訓**: 契約を満たすだけでは足りない。**「誰が登録され、誰が読むか」の同一性**まで
      揃えないと、名前空間経由の解決が静かに壊れる
  - **実測 (成果)**: LSP の `pluginVerilog.` 依存は **45 箇所のまま** (この段は契約実装が主で、
    呼び出し箇所は減らない)。ただし **parse の file 引数を契約化する前提が整った**
    (残る阻害要因は「登録オブジェクトの同一性」1 点に絞れた)
  - **検証**: `SystemVerilogLanguageServer` / `RtlEditor2.Desktop` 0 errors /
    `dotnet test` **1313 合格 / 0 失敗**
  - **コミット**: SystemVerilogLanguageServer `443dc3c` `2d0f5a7`、メイン `582a993` `9f53865`
  - **Next (残る 39 箇所 / 前提の整理)**
    1. **登録オブジェクトの同一性**: 名前空間に登録される file を「ホスト自身」にしても
       読み手が解決できるようにする = **読み手側の絞り込み (`as IVerilogRelatedFile`) を契約へ**。
       これが済めば parse の file 引数 (約 10 箇所) を契約化できる
    2. plugin item tree 構築 (約 14) / Updater 経路 (3) / simulation setup (6) は引き続き残る

- **Stage H (16) 完了: provider を契約経由に (段階 3 の第 2 弾)** (ビルド 0 errors、テスト 1313 合格)
  - ユーザ指示: `続けて`
  - **やったこと**: `InMemoryFile` に **`IVerilogSourceFile` / `IVerilogSourceFileParseCache` /
    `IVerilogSourceFileInstanceCache`** を実装させ、provider 呼び出し 4 箇所から
    `_verilogFile ??= CreateVerilogFile()` を除去
    | 呼び出し | 前 | 後 |
    |---|---|---|
    | `CompletionProvider.GetCompletionItems` | plugin `VerilogFile` | **契約** |
    | `SignatureHelpProvider.GetSignatures` | plugin `VerilogFile` | **契約** |
    | `SnippetProvider.GetSnippets` | plugin `VerilogFile` | **契約** |
    | `ToolMenuBuilder.Build` | plugin `VerilogFile` | **契約** |
  - **★ 試して撤回した変更 (重要・再挑戦時の注意)**
    - `ParseEngine.ParseSystemVerilogAsync` / `ParseInstanceAsync` の **file 引数も契約に置換**したところ
      **48 テストが失敗**した (階層が全滅 / 全モジュールが `unfound module`)
    - **原因**: parse は building block をプロジェクトの名前空間へ登録するが、その登録は
      **`IVerilogNameSpaceFile` (plugin 側の `FindRootNamedElement`)** を要求する。
      契約だけを満たすファイルを渡すと**登録が黙ってスキップ**され、他ファイルから解決できなくなる
    - **対処**: file 引数は plugin の `VerilogFile` のまま戻した (理由をコメントに明記)。
      **契約化するには名前空間登録の契約化が前提** (未着手)
  - **実測 (成果)**
    | 計測 | 前 | 後 |
    |---|---|---|
    | LSP の `pluginVerilog.` 依存 | **49 箇所 / 2 ファイル** | **45 箇所 / 2 ファイル** |
    | うち `InMemorySystemVerilogCore.cs` | 43 | **39** |
  - **検証**: `SystemVerilogLanguageServer` / `RtlEditor2.Desktop` 0 errors /
    `dotnet test` **1313 合格 / 0 失敗**
  - **コミット**: SystemVerilogLanguageServer `34334ab`、メイン `04fbfd7`
  - **Next (残る 39 箇所)**
    | 系統 | 箇所 | 除去に必要なこと |
    |---|---|---|
    | **名前空間登録の契約化** | — | **最優先の前提**。`IVerilogNameSpaceFile` (plugin) を契約化すれば parse の file 引数も契約にできる |
    | plugin item tree 構築 | 約 14 | `VerilogFile` / `VerilogHeaderFile` / `CodeDocument` / `Plugin().Register()` / `ProjectProperty` |
    | parse 用 `VerilogFile` | 約 10 | 上記の前提が解ければまとめて外れる |
    | Updater 経路 | 3 | item tree 自体の契約化 |
    | simulation setup | 6 | `SimulationSetup` の契約化 (本丸) |

- **Stage H (15) 完了: 階層ノードを契約化 (段階 3 の第 1 弾)** (ビルド 0 errors、テスト 1313 合格)
  - ユーザ指示: `続けて`
  - **★ 契約の穴: 階層のノード種別が editor の具象型 switch だった**
    - `InMemorySystemVerilogCore` が `VerilogModuleInstance` / `InterfaceInstance` /
      `ImportedPackage` / `VerilogHeaderInstance` を **switch で判別**し、アイコン・詳細・
      展開可否・クリック時の parameter override を取り出していた (4 種類 × 5 箇所)
    - 新契約 **`SystemVerilogCore.Documents.IVerilogHierarchyNode`** を新設:
      `HierarchyNodeKind` / `HierarchyNodeName` / `InstantiatingItem` / `HierarchyParameterOverrides`
    - `InstanceTextFile` に既定実装、4 つのノード型が override (kind と名前だけ)
    - **メンバ名を変えた理由**: `InstanceName` / `ParameterOverrides` は editor の基底が既に持つため、
      再宣言すると CS0229 (曖昧) になる (state.md に記録済みの罠)
  - **置き換えた箇所 (6 メソッド)**: `GetInstantiatingItem` / `DescribeItem` / `ResolveItemIcon` /
    `ResolveItemBadge` / `ResolveItemIconColor` / `RebuildAsInstance` の switch
  - **★ 2 つ目: `EnsureInstanceParsed` を契約経由に**
    - `CreateDocumentParser(ParseModeEnum)` → **`CreateVerilogDocumentParser(VerilogParseMode)`**、
      `AcceptParsedDocumentAsync` → **`AcceptVerilogParsedDocumentAsync`**
    - `CheckDirty` / `ReparseRequested` はホスト都合なので `IVerilogRelatedFile` のまま残置 (理由をコメント化)
  - **★ 3 つ目: 階層ルートのノード生成が plugin item を 2 文字のために引いていた**
    - `GetHierarchyChildren` の `pluginFile.Name` / `RelativePath` → `InMemoryFile` から直接
      (同じ値。`RegisterPluginItem` がこの相対パスでツリーを key しているため)
  - **実測 (成果)**
    | 計測 | 前 | 後 |
    |---|---|---|
    | LSP の `pluginVerilog.` 依存 | **66 箇所 / 2 ファイル** | **49 箇所 / 2 ファイル** |
    | うち `InMemorySystemVerilogCore.cs` | 60 | **43** |
  - **検証**: `SystemVerilogCore` / `CodeEditor2VerilogPlugin` (0 errors) /
    `SystemVerilogLanguageServer` (0 errors) / `RtlEditor2.Desktop` すべて 0 errors /
    `dotnet test` **1313 合格 / 0 失敗**
  - **コミット**: SystemVerilogCore `327126f` / CodeEditor2VerilogPlugin `ea3d10e` /
    SystemVerilogLanguageServer `47096c8` `be90afa`、メイン `1d3fe84` `24d045e`
  - **Next (残る 43 箇所の内訳)**
    | 系統 | 箇所 | 内容 | 除去に必要なこと |
    |---|---|---|---|
    | **plugin item tree 構築** | 約 14 | `VerilogFile` / `VerilogHeaderFile` / `CodeDocument` の生成、`Plugin().Register()` / `ProjectProperty` | include 解決が `IVerilogItemTree` 契約経由なので、**ホスト側で item を作らせず parse 時に解決する**設計変更 |
    | **Updater 経路** | 3 | `VerilogCommon.Updater.UpdateAsync` (階層の子 / クリック経路 / `PrepareItemTree`) | **item tree 自体の契約化** (editor の `Data.Item.Items` が前提) |
    | **parse 用 `VerilogFile`** | 約 18 | `_verilogFile ??= CreateVerilogFile()` が 7 箇所、`GetPluginVerilogFile` / `GetPluginFileForUri` ほか | `IVerilogSourceFile` を満たす **UI フリーなソースファイル実装**を LSP 側に持つ (現在は editor の `VerilogFile` を借りている) |
    | **simulation setup** | 6 | `SimulationSetup.Create` / `GetAllFiles` / `GetAbsolutePath` | `SimulationSetup` の契約化 (段階 3 の本丸) |
    | コメント / doc | 2 | 経緯説明 | 変更不要 |

- **Stage H (14) 完了: 階層ノードメニューを `SystemVerilogCore.Menus` へ移設 (段階 2)** (ビルド 0 errors、テスト 1313 合格)
  - ユーザ指示: `LSPのpluginVerilogからの分離作業を進めて`
  - **移設した 4 ファイル (約 2,600 行、plugin 側は削除のみ)**
    | 旧 (plugin) | 新 (SystemVerilogCore) | 行数 |
    |---|---|---|
    | `CoreBridge/HierarchyMenuCatalog` | `Menus/HierarchyMenuCatalog` | 700 |
    | `CoreBridge/HierarchyMenuManifest` | `Menus/HierarchyMenuManifest` | 985 |
    | `CoreBridge/NavigateNodeMenuAdapter` | `Menus/NavigateNodeMenuBuilder` | 687 |
    | `CoreBridge/NavigateNodeMenuContext` | `Menus/NavigateNodeMenuContext` | 78 |
    | `CoreBridge/HierarchyMenuAdapter` | **削除** (参照ゼロの互換ファサードだった) | 157 |
  - **★ 契約の穴が見つかった: simulation setup 行の本文はホスト責務**
    - 旧 `NavigateNodeMenuAdapter.BuildSimulationSetup` が plugin の `Data.SimulationSetup` を直接呼んでいた
    - 移設先で `NavigateNodeMenuContext.SimulationSetupText` (デリゲート) を新設し、
      **「何を集めるか」は catalog、`SimulationSetup` を走らせるのはホスト**に分離
    - LSP 側は `LspHandler.HierarchyMenu.BuildSimulationSetupText` で実装 (plugin の型に触れるのはここだけ)
    - この 1 点だけが `pluginVerilog` を残す理由になった (`LspHandler.HierarchyMenu.cs` の 6 箇所)
  - **他プラグインの参照更新 (ProjectReference 追加が必要だった)**
    - `CodeEditor2IcarusVerilogPlugin` / `CodeEditor2VivadoPlugin` が `pluginVerilog.CoreBridge.HierarchyMenuCatalog` を
      直接参照していた (各 7 箇所) → `SystemVerilogCore.Menus.HierarchyMenuCatalog` に変更し、
      **両 csproj に `SystemVerilogCore` への ProjectReference を追加**
  - **生成物は不変**: `--check-hierarchy-menu-manifest` → `[ok] package.json is already up to date` + `[ok] badge icons are up to date`
  - **実測 (成果)**
    | 計測 | 前 | 後 |
    |---|---|---|
    | LSP の `pluginVerilog.` 依存 | **75 箇所 / 3 ファイル** | **66 箇所 / 2 ファイル** |
    | plugin の `CoreBridge` ファイル数 | 14 | **10** |
    | `Program.cs` の依存 | 3 | **0** |
    | `LspHandler.HierarchyMenu.cs` の依存 | 12 | **6** (simulation setup の収集のみ) |
  - **検証**: `SystemVerilogCore` / `CodeEditor2` / `CodeEditor2VerilogPlugin` / `CodeEditor2IcarusVerilogPlugin` /
    `CodeEditor2VivadoPlugin` / `SystemVerilogLanguageServer` / `RtlEditor2.Desktop` すべて 0 errors /
    `dotnet test` **1313 合格 / 0 失敗** / `--check-hierarchy-menu-manifest` → `[ok]`
  - **コミット**: SystemVerilogCore `853e437` / CodeEditor2 `feb3324` / CodeEditor2VerilogPlugin `db76b60` /
    CodeEditor2IcarusVerilogPlugin `9677a6b` / CodeEditor2VivadoPlugin `3e530e9` /
    SystemVerilogLanguageServer `00864ca`、メイン `f0776be`
  - **Next (残る段階 3 = 本丸)**
    1. `Server/InMemorySystemVerilogCore.cs` の **60 箇所**。内訳は 3 系統:
       (a) **plugin item tree の構築** (`VerilogFile` / `VerilogHeaderFile` / `Folder` / `CodeDocument`) — include 解決のため
       (b) **階層 / クリック経路** (`IVerilogRelatedFile` / `VerilogModuleInstance` / `InterfaceInstance` / `ImportedPackage` /
           `VerilogHeaderInstance` / `VerilogCommon.Updater`)
       (c) **simulation setup** (`SimulationSetup` を `LspHandler.HierarchyMenu` から呼ぶ 6 箇所)
    2. (a)(b) を外すには **item tree の契約化**が前提 (state.md 既出の判断)。`SimulationSetup` の移設も同じ前提に依存
    3. 実機確認 (Stage H (10) の `Updater` 委譲 / (13) の formatting 経路 / (14) のメニュー両ホスト)

- **Stage H (13) 完了: text edit provider を `SystemVerilogCore` へ移設 / Avalonia パッケージ参照を除去** (ビルド 0 errors、テスト 1313 合格)
  - ユーザ指示: `plugin参照を完全除去できますか` → `進めて`
  - **★ 無駄な依存を 1 つ発見・除去**: `LspHandler.Theme.cs` の `ToHex(Avalonia.Media.Color)` は
    **呼び出し元ゼロの死んだヘルパ**（パレットは既に `VerilogColorPalette.ToHex` 経由）。
    これがサーバが Avalonia 型を名指ししていた**唯一の箇所**だった
    - 削除により `AvaloniaUI.DiagnosticsSupport` **パッケージ参照ごと除去**（同梱サーバに Avalonia を引き込む経路が 1 本消えた）
  - **`FormattingAdapter` → `SystemVerilogCore.Completion.FormattingProvider`**
    - 旧実装は indent を plugin の具象 `CodeDocument.GetIndentString` から取っていた → **`SnippetBuilder.GetIndent`（契約経由）** に
  - **検証**: `SystemVerilogCore` / `CodeEditor2VerilogPlugin` (警告 0) / `SystemVerilogLanguageServer` (警告 292) /
    `RtlEditor2.Desktop` すべて 0 errors / `dotnet test` **1313 合格 / 0 失敗**
  - **残る LSP の `pluginVerilog.` 依存 (実測 3 ファイル / 75 箇所)**
    | ファイル | 件数 | 実体 |
    |---|---|---|
    | `Server/InMemorySystemVerilogCore.cs` | 60 | plugin item tree 構築 / クリック経路 / `SimulationSetup` |
    | `Server/LspHandler.HierarchyMenu.cs` | 12 | `HierarchyMenuAdapter` / `NavigateNodeMenuAdapter` |
    | `Program.cs` | 3 | `HierarchyMenuManifest` |
  - **★ 完全除去の見積り (実測ベース・4 段階)**
    | # | 対象 | 規模 | 備考 |
    |---|---|---|---|
    | 1 | `FormattingAdapter` | 小 | **完了** |
    | 2 | メニュー 3 種 (`HierarchyMenuCatalog` 700 / `NavigateNodeMenuAdapter` 687 / `HierarchyMenuManifest` 985 / `NavigateNodeMenuContext` 78 / `HierarchyMenuAdapter` 157) | **約 2,600 行** | `BuildSimulationSetup` が `Data.SimulationSetup` 依存 → simulation 行の本文だけホストへ委譲する形が要る。**加えて Icarus / Vivado プラグインが `HierarchyMenuCatalog` を直接参照**（各 7 箇所）→ 両方に `SystemVerilogCore` の ProjectReference 追加 |
    | 3 | `SimulationSetup` (1,287 行) | **大（本丸）** | `Data.Item` / `Data.IVerilogRelatedFile` / `CodeEditor2.Data.Project` / **`Global.Projects` 直参照** / `Controller.AppendLog` に依存。item ツリーの完全契約化が前提 |
    | 4 | `.csproj` から plugin 参照を外す | 小 | 1〜3 の完了後 |
  - **Next**
    1. 段階 2（メニュー移設）に着手するか、段階 3（`SimulationSetup`）を先に設計するかの判断
    2. 実機確認（Stage H (10) の `Updater` 委譲 / (13) の formatting 経路）

- **Stage H (11) 完了: 階層一覧が `Updater` を経由しなくなった** (ビルド 0 errors、テスト 1313 合格)
  - ユーザ指示: `続けて`
  - **変更**: `GetHierarchyChildren` / `GetTreeNodeChildren` が **`VerilogTreeBuilder` を直接呼ぶ**ように
    - `GetUpdatedChildren`（editor `Updater` 経由）は**クリック経路 (`RebuildAsInstance`) 専用**に縮小
      — instance path を plugin item で辿る必要があり、item が parameter override と instantiating reference を運ぶため
    - `PrepareItemTree` は `Updater` を残す（ノードメニューの simulation setup が `file.Items` を読むため）
  - **実測 (残る LSP の `pluginVerilog.` 依存は変わらず 3 ファイル)**
    | ファイル | 件数 | 実体 |
    |---|---|---|
    | `Server/InMemorySystemVerilogCore.cs` | 63 | **plugin item tree 構築** (`RegisterPluginItem` / `VerilogFile` / `VerilogHeaderFile`) と、クリック経路 / simulation setup の plugin item 参照 |
    | `Server/LspHandler.HierarchyMenu.cs` | 12 | `HierarchyMenuAdapter` / `NavigateNodeMenuAdapter` |
    | `Program.cs` | 3 | `HierarchyMenuManifest` |
  - **★ 判断: plugin 参照の完全除去は「item tree の契約化」が前提 (未着手・要判断)**
    - 残る用途は 3 つで、いずれも **plugin の具象 item** が要る:
      (a) `RegisterPluginItem`（include 解決は `IVerilogItemTree` 契約経由だが、`SimulationSetup` が `Data.Item` ツリーを辿る）
      (b) クリック経路の instance path 解決（`VerilogModuleInstance.ParameterOverrides` / `GetParentInstanciatiation`）
      (c) `SimulationSetup`（`Data.Item` / `Data.IVerilogRelatedFile` 前提）
    - 完全除去には **`SimulationSetup` を `SystemVerilogCore` へ移す**のが本丸（`Data.Item` ツリーを契約化する必要があり、
      Stage G-5 で `IVerilogItem` / `IVerilogItemList` / `IVerilogItemTree` を用意した延長線上にある）
  - **検証**: `SystemVerilogCore` / `CodeEditor2VerilogPlugin` (警告 84) / `SystemVerilogLanguageServer` (警告 30) /
    `RtlEditor2.Desktop` すべて 0 errors / `dotnet test` **1313 合格 / 0 失敗**
  - **Next**
    1. **実機確認 (最優先)**: エディタと VS Code で NavigatePanel / RTL Hierarchy の展開・クリック・
       パラメータ上書き・編集後の更新（Stage H (10) の変更が広いため）
    2. `SimulationSetup` の契約化 → plugin 参照の完全除去（本丸・要判断）

- **Stage H (10) 完了: エディタ側 `Updater` を `VerilogTreeBuilder` への委譲に置換 (二重実装の解消)** (ビルド 0 errors、テスト 1313 合格)
  - ユーザ指示: `続けて`
  - **★ 二重実装が解消**: `VerilogCommon.Updater` が **466 行 → 120 行**。規則は `SystemVerilogCore.Tree.VerilogTreeBuilder` のみ
  - **新規 2 ファイル (`Data/VerilogCommon/EditorTreeNodeFactory.cs`)**
    | 型 | 役割 |
    |---|---|
    | `EditorTreeNodeFactory` | editor の「ノードとは何か」の答え。`VerilogModuleInstance.Create` / `CreateArray` / `InterfaceInstance.Create` / block 自身の instantiation / `ImportedPackage.Create` / `VerilogHeaderInstance`（parser が作ったものをそのままノードに） |
    | `EditorTreeNode` | `Data.Item` を `IVerilogTreeNode` に適合させる薄いアダプタ。`InstanceKey` は `VerilogModuleInstance.Key` / `InterfaceInstance.Key` |
  - **`Updater` の新しい役割**: ビルダーが返した子を **editor の `Item.Items` に反映するだけ**
    - `EditorTreeNodeFactory` でノード生成 → `SemaphoreSlim` で **原子的に swap** → 置き換えた item を `Dispose`
    - 従来の「再利用して選択状態を保つ」挙動は、ビルダーが `InstanceKey` 一致で既存ノードを返し、
      factory が `Items.TryGetValue` で拾う形で維持
  - **実測 (成果)**
    | 計測 | 前 | 後 |
    |---|---|---|
    | `Updater.cs` | 466 行 | **120 行** |
    | ツリー規則の実装 | **2 つ**（editor / LSP） | **1 つ**（`SystemVerilogCore`） |
  - **検証**: `SystemVerilogCore` / `CodeEditor2VerilogPlugin` (警告 84) / `SystemVerilogLanguageServer` /
    `RtlEditor2.Desktop` すべて 0 errors / `dotnet test` **1313 合格 / 0 失敗**
  - **★ 実機確認が必要 (sv-tests では検出不可)**: エディタで
    (1) NavigatePanel の展開（ファイル / module instance / interface / package / include header）
    (2) instance array の要素が個別に出る
    (3) 複数 building block のファイルで block ごとにノードが出る
    (4) 編集 → 保存 → ツリー更新（dirty バッジ / エラーバッジ）
    (5) instance を選択 → 展開 → パラメータ上書きが反映された子
  - **Next**
    1. 上記の実機確認
    2. `SystemVerilogLanguageServer.csproj` から `CodeEditor2VerilogPlugin` 参照を外す（残る plugin 依存は
       `InMemorySystemVerilogCore` の item tree 構築 63 / `LspHandler.HierarchyMenu` 12 / `Program.cs` 3）

- **Stage H (9) 完了: building block ノードの生成をホストへ開放** (ビルド 0 errors、テスト 1313 合格)
  - ユーザ指示: `続けて`
  - **★ 契約の穴**: `VerilogTreeBuilder` が **`ModuleInstantiation` を自前で組み立てていた**（複数 block ファイルの
    「block 自身」ノード用）。これは **editor のデータモデルを UI フリー側が決めている**状態で、
    item tree を持たないホストは同じ形を作れない
  - **修正**: `IVerilogTreeNodeFactory.CreateBuildingBlockNode(parent, block)` を新設し、
    「block 自身を表すノード」の生成をホストへ委譲（`CreateSelfInstantiation` を削除）
    - LSP は「block 自身のインスタンス」としてモデル化（editor と同じ形なので子の入れ子も同じ）
  - **回帰テスト追加 (`MultiBuildingBlockFile_ListsOneNodePerBlock`)**: package + module 2 つのファイルで
    **3 ノード**（block ごと）が作られることを assert
  - **検証**: `SystemVerilogCore` / `CodeEditor2VerilogPlugin` / `SystemVerilogLanguageServer` /
    `RtlEditor2.Desktop` すべて 0 errors / `dotnet test` **1313 合格 / 0 失敗**（+1）
  - **Next (エディタ側の委譲化が次の本丸)**
    - `VerilogCommon.Updater` (466 行) は**まだ独自実装のまま**（LSP は既にビルダー経由）。
      委譲に置き換えるには `IVerilogTreeNodeFactory` の editor 実装が必要:
      `CreateModuleInstance` → `VerilogModuleInstance.Create`、`CreateModuleInstanceArray` → `CreateArray`、
      `CreateInterfaceInstance` → `InterfaceInstance.Create`、`CreateBuildingBlockNode` → block 自身の instantiation から
      `VerilogModuleInstance.Create`、`CreateImportedPackage` → `ImportedPackage.Create`、
      `CreateHeader` → `VerilogHeaderInstance`（既存の再利用ロジック含む）
    - その後 `SystemVerilogLanguageServer.csproj` から plugin 参照を外す

- **Stage H (8) 完了: LSP の RTL Hierarchy を `VerilogTreeBuilder` 経由に切り替え成功** (ビルド 0 errors、テスト 1312 合格)
  - ユーザ指示: `お願いします`
  - **★ 決定的だった原因 (前段の予測どおり 1 点)**: `InMemoryFile.RelativePath` は **`mem://top.sv`**（in-memory の id）で、
    factory が `RelativePath` から `InMemoryFile` を引き直す `FindFileByRelativePath` が一致せず null →
    `TryResolve` が null → `CreateModuleInstance` が null → **ノードが作られない**（子が空）
    - 修正: **`InMemoryTreeNode.SourceFile`（`InMemoryFile` 実体）を持たせ**、`EnsureInstanceNodeParsed` は
      パス引き直しをやめて `SourceFile` を使う。パス引き直しは実ファイル（ディスク上）用のフォールバックに降格
  - **★ 2 つ目の原因 (実測で追加発見)**: `GetInstancedBuildingBlock()` は **パラメータ上書き済みの parse** を引くため、
    上書きの無い instantiation では `KeyGenerator(file, module, {})` と `KeyGenerator(file, null, null)` が食い違い
    **null を返す**（解決できる module でもノードが消える）
    - 修正: factory に **definition namespace 経由のフォールバック**を追加（エディタの instance 生成と同じ規則）
  - **前段で解消した 2 点 (再掲)**: (a) instance ノードを **instance として parse**（`ParseEngine.ParseInstanceAsync` に
    override を渡す）(b) **クリック位置**を `InstancedBuildingBlock.NameReference` から descriptor に入れる
  - **実測 (成果)**
    | 計測 | 前 | 後 |
    |---|---|---|
    | LSP の階層テスト | 10 失敗 | **0 失敗（1312 合格）** |
    | `InMemorySystemVerilogCore` の `Updater` 経路 | 使用 | **未使用**（ビルダー経由） |
  - **検証**: `SystemVerilogCore` / `CodeEditor2VerilogPlugin` / `SystemVerilogLanguageServer` /
    `RtlEditor2.Desktop` すべて 0 errors / `dotnet test` **1312 合格 / 0 失敗**
  - **残る LSP の `pluginVerilog.` 依存 (実測、3 ファイル / 78 箇所)**
    | ファイル | 件数 | 実体 |
    |---|---|---|
    | `Server/InMemorySystemVerilogCore.cs` | 63 | **plugin の item tree 構築** (`RegisterPluginItem` / `VerilogFile` / `VerilogHeaderFile`) — 階層はもう使っていないが、include 解決と `VerilogCommon.Updater` を使う他経路が残る |
    | `Server/LspHandler.HierarchyMenu.cs` | 12 | `HierarchyMenuAdapter` / `NavigateNodeMenuAdapter` |
    | `Program.cs` | 3 | `HierarchyMenuManifest` (package.json 生成) |
  - **Next**
    1. `InMemorySystemVerilogCore` の plugin item tree 構築を外す。**階層はビルダー経由になったので、残る用途は
       include 解決 (`WordScanner` の item tree 参照) と `SimulationSetup`**。include は既に `IVerilogItemTree` 契約経由なので、
       `RegisterPluginItem` を `InMemoryItemTree` に寄せられるか実測する
    2. エディタ側 (`VerilogCommon.Updater`) を `VerilogTreeBuilder` への委譲に置き換える（現在は二重実装のまま）
    3. その後 `SystemVerilogLanguageServer.csproj` から plugin 参照を外す (Stage H の当初目的)

- **Stage H (7): LSP のツリー切り替えを再試行 → 原因を特定 (修正 1 点、緑に復帰)** (ビルド 0 errors、テスト 1312 合格)
  - ユーザ指示: `続けて`
  - **今回入れた修正 (撤回した G-6 の 3 件のうち 2 件は解消)**
    1. **instance ノードを instance として parse する** (`EnsureInstanceNodeParsed` → `ParseInstanceNode`)
       — `ParseEngine.ParseInstanceAsync` に **その instance のパラメータ上書き** を渡し、結果をノードに保持
    2. **クリック位置を descriptor に入れる** — `InstancedBuildingBlock.NameReference` から
       instanced module の宣言位置を `StartLine` / `StartCharacter` に（旧 `CreateDescriptor` と同じ規則）
  - **★ 残る失敗 10 件の原因を特定 (実測)**
    - 症状はすべて「instance の子が空」= `u_leaf` が出ない
    - **原因**: `InMemoryFile` の `RelativePath` は **`mem://top.sv`**（in-memory の id）で、
      `InMemoryTreeNodeFactory` が `RelativePath` から `InMemoryFile` を引き直す `FindFileByRelativePath` が
      **一致せず null** → `TryResolve` が null → `CreateModuleInstance` が null → ノードが作られない
    - つまり **ノードが「どのファイルから来たか」をパスで引き直しているのが誤り**。ファイル実体を持たせるべき
  - **修正方針 (次回 1 点で足りる見込み)**
    - `InMemoryTreeNode` に **`InMemoryFile? SourceFile`** を持たせ、`InMemoryTreeNodeFactory` が
      生成時に設定する。`EnsureInstanceNodeParsed` / `TryResolve` はパス引き直しをやめて `SourceFile` を使う
    - `FindFileByRelativePath` は実ファイル（ディスク上のワークスペース）用のフォールバックとして残す
  - **判断**: 原因が 1 点に絞れたので、緑（1312 合格）に戻した状態で記録し、次回その 1 点を入れる
  - **検証**: `SystemVerilogCore` / `CodeEditor2VerilogPlugin` / `SystemVerilogLanguageServer` / `RtlEditor2.Desktop` すべて 0 errors /
    `dotnet test` **1312 合格 / 0 失敗**
  - **Next**
    1. `InMemoryTreeNode.SourceFile` を追加し、factory が設定 / 消費側はパス引き直しをやめる → 切り替え再試行
    2. エディタ側 (`VerilogCommon.Updater`) を `VerilogTreeBuilder` への委譲に置き換える（現在は二重実装のまま）
    3. その後 `SystemVerilogLanguageServer.csproj` から plugin 参照を外す (Stage H の当初目的)

- **Stage H (6): item ツリーの「内容」を `SystemVerilogCore` へ移設 (規則は完成、LSP の切り替えは未達)** (ビルド 0 errors、テスト 1312 合格)
  - ユーザ指示: `itemツリーは内容を委譲してSystemVerilogCoreで保持すべきですね`
  - **方針 (ユーザ指示どおり)**: ツリーの **内容**（子は何か / どの instantiation がどのノードになるか / 既存ノードを再利用できるか）は
    parse 結果についての規則なので `SystemVerilogCore` に置き、**エディタ側は委譲**する
  - **実装 (新規 2 ファイル / `SystemVerilogCore/Tree/`)**
    | 型 | 役割 |
    |---|---|
    | `IVerilogTreeNode` | ノードの契約。`Kind` / `Name` / `RelativePath` / **`InstanceKey`** / `ParsedResult` / `Children` |
    | `IVerilogTreeNodeFactory` | ホストがノードを作る口。`FindChild` / `CreateModuleInstance` / `CreateModuleInstanceArray` / `CreateInterfaceInstance` / `CreateImportedPackage` / `CreateHeader` |
    | `VerilogTreeBuilder` | **規則そのもの**。`BuildChildren(node, factory, buildingBlockName)` |
  - **移植した規則 (`VerilogCommon.Updater` から。挙動は変えていない)**
    1. building block が 1 つのファイル → その block の instantiation を直接子に
    2. 複数 block のファイル → block ごとに 1 ノード（`addSubItemsMultiBuildingBlock`）
    3. instance → その instance が parse された block の instantiation を子に（これが階層化の本体）
    4. package は葉
    5. include header / imported package は instantiation より先
    6. instance array (`u[1:0]`) → 要素ごとに 1 ノード
    7. **既存ノードの再利用は `InstanceKey`（module 名 + parameter override）一致が条件**
       — 名前だけで再利用すると `child #(.WIDTH(4)) u` と `child u` を取り違える
  - **回帰テスト 6 件 (`VerilogTreeBuilderTests`、実パーサで検証)**: 単一 block ファイル / instance の入れ子 /
    package は葉 / 未解決 instantiation はスキップ / instance array は要素ごと / parse 結果なしのノードは子なし
  - **★ LSP の切り替えは 3 件のテスト失敗で撤回 (実測)**
    | 失敗 | 原因 |
    |---|---|
    | `InstanceNode_ExpandToken_ExpandsToItsChildren` | instance ノードの子を出すには **その instance 自身の parse（parameter override 適用）** が要る。実装は入れたが、親の parse 結果で子を出していたため空になった |
    | `ReparseAsNestedInstance_AppliesParameterOverrides` | 同上（`u_leaf` が見つからない） |
    | `HierarchyNodes_CarryPresentationMetadata` | `StartLine` / `StartCharacter`（クリック位置）を descriptor に詰めていなかった（旧 `CreateDescriptor` は instanced module の宣言位置を解決していた） |
  - **判断**: 規則は `SystemVerilogCore` に**残す**（テスト付き）。LSP の切り替えは撤回し、`InMemorySystemVerilogCore` は
    従来の `Updater` 経路のまま（テスト 1306 合格に復帰）。切り替えは次段階で
    「instance の parse を先に行い、その結果をノードに持たせる」＋「descriptor にクリック位置を入れる」を揃えてから行う
  - **検証**: `SystemVerilogCore` / `CodeEditor2VerilogPlugin` / `SystemVerilogLanguageServer` / `RtlEditor2.Desktop` すべて 0 errors /
    `dotnet test` **1312 合格 / 0 失敗**（+6）
  - **Next**
    1. LSP 切り替えの残り 2 点: (a) instance ノードを **instance として parse** し、その結果で子を出す
       (b) descriptor に **instanced module の宣言位置**（`StartLine` / `StartCharacter`）を入れる
    2. エディタ側 (`VerilogCommon.Updater`) を `VerilogTreeBuilder` への委譲に置き換える（現在は二重実装のまま）
    3. その後 `SystemVerilogLanguageServer.csproj` から plugin 参照を外す (Stage H の当初目的)

- **Stage H (5) 完了: badge icon 生成器を `SystemVerilogCore` へ移設** (ビルド 0 errors、テスト 1306 合格)
  - ユーザ指示: `つづけて`
  - **移設**: `CoreBridge/BadgeIconGenerator` (+ `BadgeIconResult`) → `Menus/BadgeIconGenerator`
    - SVG テキストを読み書きするだけで UI 依存ゼロ。`--write-hierarchy-menu-manifest` が
      `package.json` と一緒にアイコンを更新するため、LSP から plugin を参照する必要があった
  - **生成物は不変**: `--check-hierarchy-menu-manifest` → `[ok] package.json is already up to date` +
    `[ok] badge icons are up to date`
  - **メニュー 3 種の移設は見送り (実測に基づく判断)**
    - 対象は `HierarchyMenuCatalog` (700 行) / `NavigateNodeMenuContext` (78) / `NavigateNodeMenuAdapter` (687) /
      `HierarchyMenuManifest` (985) の **計 約 2,450 行**
    - **他プラグイン 2 つが `pluginVerilog.CoreBridge.HierarchyMenuCatalog` を直接参照している**
      (`CodeEditor2IcarusVerilogPlugin/Plugin.cs` 7 箇所 / `CodeEditor2VivadoPlugin/Plugin.cs` 7 箇所) ため、
      移設すると両プラグインに `SystemVerilogCore` への ProjectReference 追加が要る
    - `NavigateNodeMenuAdapter.BuildSimulationSetup` が `Data.SimulationSetup` (エディタの item tree 前提) に依存
    - 実施するなら「カタログの `Entry` を移設 + 委譲」「simulation 行をホストへ委譲」「他プラグインの参照更新」を
      1 つのまとまった変更として行う必要がある (今回は影響範囲に対して利得が小さいと判断)
  - **検証**: `SystemVerilogCore` / `CodeEditor2VerilogPlugin` (警告 0) / `SystemVerilogLanguageServer` /
    `RtlEditor2.Desktop` すべて 0 errors / `dotnet test` **1306 合格 / 0 失敗**
  - **残る LSP の `pluginVerilog.` 依存 (実測、3 ファイル / 76 箇所)**
    | ファイル | 件数 | 実体 |
    |---|---|---|
    | `Server/InMemorySystemVerilogCore.cs` | 61 | **plugin の item tree 構築** (`VerilogFile` / `VerilogHeaderFile` / `VerilogCommon.Updater`) |
    | `Server/LspHandler.HierarchyMenu.cs` | 12 | `HierarchyMenuAdapter` / `NavigateNodeMenuAdapter` |
    | `Program.cs` | 3 | `HierarchyMenuManifest` (package.json 生成) |
  - **Next (Stage H の本丸のみ残る)**
    - `InMemorySystemVerilogCore` の plugin item tree 構築を外す = `VerilogCommon.Updater` (エディタの NavigatePanel と
      同じコードでツリーを組む) の契約化。`Item` ツリー (`Items` / `ChildItems` / `Name` / `RelativePath`) を
      契約に載せ、`Updater` を `SystemVerilogCore` へ移す必要があり、**影響が最も大きい**
    - これが済むと `SystemVerilogLanguageServer.csproj` から `CodeEditor2VerilogPlugin` への参照を外せる
      (Stage H の当初目的: LSP が Avalonia を同梱しない構成)

- **Stage H (4) 完了: completion / signature help を `SystemVerilogCore` へ移設** (ビルド 0 errors、テスト 1306 合格)
  - ユーザ指示: `続けて`
  - **移設したもの**
    | 旧 (plugin) | 新 (SystemVerilogCore) |
    |---|---|
    | `CoreBridge/CompletionAdapter` | `Completion/CompletionProvider` |
    | `CoreBridge/SignatureHelpAdapter` | `Completion/SignatureHelpProvider` |
  - **★ 契約の穴が見つかった: `IVerilogSourceFile.PrepareVerilogTextDocument(text)` を新設**
    - 部分parse も **識別子チェーン走査 (`GetAutoCompleteTarget`) も `file.CodeDocument` を読む**。
      UI レスホストはバッファを持たないため、provider 側で使い捨てバッファを作っても**走査が見ない**。
      → ホストに「parse 済みテキストでバッファを用意させる」契約メソッドを足し、実装は `CreateCodeDocumentForText` (既存バッファのテキストが違えば詰め替え)
  - **★ 既存バグを発見・修正: `CompletionContext` のフィールド代入順**
    - `parsedDocument` / `item` / `index` を **バッファ有無チェックの後**に代入していたため、バッファが無いと
      `AppendAll()` が `parsedDocument.ProjectProperty` で **NRE**。`AppendAll` は parse 結果しか要らないので、
      **代入をバッファチェックの前に移動**し、コンストラクタに任意のバッファ引数を追加
  - **検証**: `SystemVerilogCore` / `CodeEditor2VerilogPlugin` (警告 0) / `SystemVerilogLanguageServer` (警告 28) /
    `RtlEditor2.Desktop` すべて 0 errors / `dotnet test` **1306 合格 / 0 失敗**
  - **残る LSP の `pluginVerilog.` 依存 (実測、3 ファイルまで減少)**
    | ファイル | 件数 | 実体 |
    |---|---|---|
    | `Server/InMemorySystemVerilogCore.cs` | 61 | **plugin の item tree 構築** (`VerilogFile` / `VerilogHeaderFile` / `VerilogCommon.Updater`) |
    | `Server/LspHandler.HierarchyMenu.cs` | 12 | `HierarchyMenuAdapter` / `NavigateNodeMenuAdapter` |
    | `Program.cs` | 5 | `pluginVerilog.Plugin` の登録 |
  - **Next (Stage H の残り 2 系統)**
    1. **メニュー 3 種** — `NavigateNodeMenuAdapter.BuildSimulationSetup` が `Data.SimulationSetup` に依存。
       「simulation setup の行だけホスト (plugin) に委譲する」形にすればカタログ + アダプタを移設できる見込み
    2. **本丸**: `InMemorySystemVerilogCore` の plugin item tree 構築。`VerilogCommon.Updater` を契約化しないと外れない
       (エディタの NavigatePanel と同じコードでツリーを組んでいるため、契約化には `Item` ツリー全体の抽象化が要る)

- **Stage H (3) 完了: auto-connect を `SystemVerilogCore` へ移設** (ビルド 0 errors、テスト 1306 合格)
  - ユーザ指示: `続けて`
  - **移設したもの**
    | 旧 (plugin) | 新 (SystemVerilogCore) |
    |---|---|
    | `CoreBridge/AutoConnectModel` (+ `AutoConnectPort`) | `AutoConnect/AutoConnectModel` |
    | `CoreBridge/AutoConnectAdapter` | `AutoConnect/AutoConnectBuilder` |
  - **★ 実測で分かったこと**: `Build` / `Apply` の **`file` 引数は両方とも未使用**だった (宣言だけで本体から参照ゼロ)。
    契約型に変えるまでもなく削除でき、`Build(parsedDocument, index)` / `Apply(parsedDocument, index, selections, indent)` になった
  - **移設の判断**: `NavigateNodeMenuAdapter` は `Data.SimulationSetup` (エディタの item tree 前提) に依存していて
    移設コストが高いため後回しにし、依存の小さい `AutoConnect` を先に処理した
  - **検証**: `SystemVerilogCore` / `CodeEditor2VerilogPlugin` (警告 0) / `SystemVerilogLanguageServer` (警告 28) /
    `RtlEditor2.Desktop` すべて 0 errors / `dotnet test` **1306 合格 / 0 失敗**
  - **残る LSP の `pluginVerilog.` 依存 (実測)**
    | ファイル | 件数 | 実体 |
    |---|---|---|
    | `Server/InMemorySystemVerilogCore.cs` | 66 | **plugin の item tree 構築** (`VerilogFile` / `VerilogHeaderFile` / `VerilogCommon.Updater` / アダプタ呼び出し) |
    | `Server/LspHandler.HierarchyMenu.cs` | 12 | `HierarchyMenuAdapter` / `NavigateNodeMenuAdapter` |
    | `Program.cs` | 5 | `pluginVerilog.Plugin` の登録 |
    | `Server/LspHandler.Unimplemented.cs` / `LspHandler.cs` | 1 / 1 | `SignatureHelpAdapter` / `CompletionAdapter` |
  - **Next (Stage H の残り)**
    1. **`CompletionAdapter` / `SignatureHelpAdapter`** — `Data.VerilogFile` を要求しているので `IVerilogSourceFile` 化が要る
       (`PrepareCompletionBuffer` は既に `Data.VerilogFile` を受けるので、そこも契約化する)
    2. **メニュー 3 種** — `NavigateNodeMenuAdapter` の `BuildSimulationSetup` が `Data.SimulationSetup` に依存。
       「simulation setup の行だけホスト (plugin) に委譲する」形にすればカタログ + アダプタを移設できる見込み
    3. **本丸**: `InMemorySystemVerilogCore` の plugin item tree 構築。`VerilogCommon.Updater` を契約化しないと外れない

- **Stage H (2) 完了: snippet / tool menu を `SystemVerilogCore` へ移設** (ビルド 0 errors、テスト 1306 合格)
  - ユーザ指示: `進めて`
  - **移設したもの (いずれも「UI フリーだが plugin 側にあった」だけ)**
    | 旧 (plugin) | 新 (SystemVerilogCore) | 備考 |
    |---|---|---|
    | `CoreBridge/SnippetTemplate` (+ `SnippetField`) | `Snippets/SnippetTemplate` | `${n}` と平文 + フィールド位置の二重描画。文字列ビルダのみ |
    | `Data/VerilogCommon/SnippetBuilder` | `Snippets/SnippetBuilder` | **`ProjectProperty` → `IVerilogParserSettings`** / **`Data.IVerilogRelatedFile` → `IVerilogSourceFile`** (どちらも既存契約) |
    | 各 Snippet クラスの `Build` 6 つ | `Snippets/{AlwaysFF,AutoFormat,ModPort,ModuleInstance,PortConnectionCreate,PortInvert}SnippetBuilder` | クラス自体は `InteractiveSnippet` 派生なので editor に残し、**`Build` だけを出して委譲** |
    | `CoreBridge/SnippetAdapter` | `Snippets/SnippetProvider` | 名前ディスパッチと wire 形状のみ |
    | `CoreBridge/ToolMenuCatalog` | `Snippets/ToolMenuCatalog` | 純データ。plugin 側は `ToolId` の const と `All` / `EditorTools` / `Find` を転送する薄いファサードに |
    | `CoreBridge/ToolMenuAdapter` | `Snippets/ToolMenuBuilder` | 可否判定は `SnippetProvider` に問い合わせる (メニューと実行が食い違わない) |
  - **★ 移設中に見つけたバグ**: `ModuleInstanceSnippet` の ctor を `base(ToolId.ModuleInstance)` に書き換えてしまい、
    `IVerilogAutocompleteItem.Label` (基底 `ToolItem.Text` を返す) が **`moduleInstance`** になった。
    module 名候補が「`leaf`」ではなく「`moduleInstance`」として出る回帰で、テスト
    `Completion_ModuleNameCandidateExpandsToAnInstantiation` が検出 (`the module name 'leaf' must be offered; got: localparam, logic, moduleInstance`)。
    **基底の text は module 名が正しい** (候補一覧に出す文字列そのもの) ので元に戻し、理由を doc コメントに明記
  - **実測 (成果)**
    | 計測 | Stage H (1) 後 | 現在 |
    |---|---|---|
    | `SystemVerilogLanguageServer` のビルド警告 | 291 | **28** |
    | LSP の `pluginVerilog.` 参照 (ファイル数) | 8 | **5** |
    | plugin の `CoreBridge` ファイル数 | 20 | **14** |
  - **残る LSP の `pluginVerilog.` 依存 (実測)**
    | ファイル | 件数 | 実体 |
    |---|---|---|
    | `Server/InMemorySystemVerilogCore.cs` | 72 | **plugin の item tree 構築** (`VerilogFile` / `VerilogHeaderFile` / `VerilogCommon.Updater` / 各アダプタ呼び出し) |
    | `Server/LspHandler.HierarchyMenu.cs` | 12 | `HierarchyMenuAdapter` / `NavigateNodeMenuAdapter` (UI フリーだが plugin 側) |
    | `Program.cs` | 5 | `pluginVerilog.Plugin` の登録 |
    | `Server/LspHandler.AutoConnect.cs` | 1 | `AutoConnectModel` (plugin 側) |
    | `Server/LspHandler.Unimplemented.cs` / `LspHandler.cs` | 1 / 1 | `SignatureHelpAdapter` / `CompletionAdapter` |
  - **検証**: `SystemVerilogCore` / `CodeEditor2VerilogPlugin` (警告 0) / `SystemVerilogLanguageServer` (警告 28) / `RtlEditor2.Desktop` すべて 0 errors / `dotnet test` **1306 合格 / 0 失敗**
  - **Next (Stage H の残り)**
    1. **メニュー 3 種** (`HierarchyMenuCatalog` / `NavigateNodeMenuContext` / `NavigateNodeMenuAdapter` / `HierarchyMenuAdapter` / `HierarchyMenuManifest`)
       - 依存は `NavigateNodeMenuContext.File` の `Data.IVerilogRelatedFile` のみ → **`IVerilogSourceFile` に変えられる**見込み。
         `HierarchyMenuCatalog.Entry.Handler` が `Action<NavigateNodeMenuContext>` なので、desktop 専用行のハンドラ closure は plugin 側に残す形になる (カタログだけ移設)
    2. **`AutoConnectModel` / `AutoConnectAdapter`** — 判定ロジックは UI フリー。`AutoConnectModel` は plugin 側 (`LspHandler.AutoConnect` が型として参照)
    3. **`CompletionAdapter` / `SignatureHelpAdapter`** — `Data.VerilogFile` を要求しているので `IVerilogSourceFile` 化が要る
    4. **本丸**: `Server/InMemorySystemVerilogCore.cs` の plugin item tree 構築。`VerilogCommon.Updater` (エディタの NavigatePanel と同じコード) を契約化しないと外れない

- **Stage H (1) 完了: 診断 / 色 / hover の補助を `SystemVerilogCore` へ移設** (ビルド 0 errors、テスト 1306 合格)
  - ユーザ指示: `続けて`
  - **移設した 4 つ (すべて「parse 結果の純関数」だった)**
    | 旧 (plugin) | 新 (SystemVerilogCore) | 中身 |
    |---|---|---|
    | `CoreBridge/DiagnosticCodeMap` | `Diagnostics/DiagnosticCodeMap` | メッセージ文字列 → LSP の `code`。入力が string だけ |
    | `CoreBridge/ColorSegmentAdapter` | `Diagnostics/ColorSegmentReader` | 契約 `GetColorSpans()` → (index, length, 色)。**戻り値の型を plugin の `CodeDrawStyle.ColorType` → 契約 `VerilogColorType` に変更** |
    | `CoreBridge/ElementLabelAdapter` | `Documents/ElementLabelReader` | 要素 → hover 用フェンス付きラベル。パレットは既存の `VerilogColorPalette` から取るので **Avalonia 参照が消えた** |
    | `CoreBridge/HoverGrammar` | `Documents/HoverGrammar` | TextMate grammar の生成 / 検証。同じくパレットを `VerilogColorPalette` から |
  - **実測 (成果)**
    | 計測 | 前 | 後 |
    |---|---|---|
    | `SystemVerilogLanguageServer` のビルド警告 | **711** | **291** |
    | LSP の `pluginVerilog.` 参照 (ファイル数) | 8 | **8** (内容は下記へ) |
    | 生成物 `syntaxes/systemverilog.tmLanguage.json` の差分 | — | **ヘッダコメント 1 行のみ** (生成元のファイル名) |
  - **残る LSP の `pluginVerilog.` 依存 (実測 `git -C SystemVerilogLanguageServer grep -c`)**
    | ファイル | 件数 | 実体 |
    |---|---|---|
    | `Server/InMemorySystemVerilogCore.cs` | 76 | **plugin の item tree を構築している** (`VerilogFile` / `VerilogHeaderFile` / `VerilogCommon.Updater` / アダプタ呼び出し)。LSP の階層がエディタの NavigatePanel と同じコードで動くための土台で、外すには `Updater` の契約化が要る |
    | `Server/LspHandler.HierarchyMenu.cs` | 12 | `HierarchyMenuAdapter` / `NavigateNodeMenuAdapter` (UI フリーだが plugin 側にある) |
    | `Program.cs` | 5 | `HoverGrammar` は解消済み。残りは `pluginVerilog.Plugin` の登録 |
    | `Server/LspHandler.Snippet.cs` / `ToolMenu.cs` | 3 / 2 | `SnippetAdapter` / `ToolMenuAdapter` (UI フリーだが plugin 側) |
    | `Server/LspHandler.AutoConnect.cs` / `Unimplemented.cs` / `LspHandler.cs` | 1 / 1 / 1 | `AutoConnectModel` / `SignatureHelpAdapter` / `CompletionAdapter` |
  - **検証**: `SystemVerilogCore` / `CodeEditor2VerilogPlugin` (警告 0) / `SystemVerilogLanguageServer` / `RtlEditor2.Desktop` すべて 0 errors /
    `dotnet test` **1306 合格 / 0 失敗** / `--check-hover-grammar` → `[ok]`
  - **Next (Stage H の残り)**: 以下の 3 系統。いずれも「UI フリーだが plugin 側にある」だけなので移設先は `SystemVerilogCore`。
    1. **snippet 一式** (`SnippetTemplate` / `SnippetField` / `SnippetAdapter` / `SnippetBuilder` / 各 Snippet の `Build` 6 つ)
       - 阻害要因は 2 つだけ (実測): (a) `SnippetAdapter` / `SnippetBuilder` が `Data.VerilogFile` / `Data.IVerilogRelatedFile` を要求 → **`IVerilogSourceFile` に変えられる** (b) `SnippetBuilder.ResolveModule` が具象 `ProjectProperty` を要求 → **`IVerilogParserSettings` に変えられる** (どちらも既に契約がある)
       - 各 Snippet クラス自体は `CodeEditor2.Snippets.InteractiveSnippet` 派生なので editor に残し、**`Build` だけを `SystemVerilogCore` の静的クラスへ出す**必要がある (クラスを動かすのではなく実装を出す)
    2. **メニュー 3 種** (`HierarchyMenuCatalog` / `NavigateNodeMenuContext` / `NavigateNodeMenuAdapter` / `ToolMenuCatalog` / `ToolMenuAdapter`) — 既に UI フリー設計 (コメントで明言) なので移設のみ
    3. **補完 / signature** (`CompletionAdapter` / `SignatureHelpAdapter`) — `Data.VerilogFile` を要求しているので 1 と同じ契約化が要る
    - 最後に `Server/InMemorySystemVerilogCore.cs` の plugin item tree 構築 (`Updater` の契約化) が残る。これが Stage H の本丸

- **Stage G-6 (5) 完了: UI フリー engine への切り替えが成立 (LSP は plugin の parse 経路を離脱)** (ビルド 0 errors、テスト 1306 合格)
  - ユーザ指示: `Stage G-6を続けて`
  - **★ 前段の「残り 6 件」はすべて解消**。`InMemorySystemVerilogCore` の parse を
    `pluginVerilog.CoreBridge.ParseEngine` → **`SystemVerilogCore.Parsing.ParseEngine`** に切り替え
    (ファイル parse / instance parse の両方)。テストは **278 合格 / 0 失敗**、sv-tests **1028 合格**、全体 **1306 合格**
  - **解消した 6 件の内訳と、それぞれ何が効いたか**
    | 失敗 | 解消の理由 |
    |---|---|
    | `CompletionAdapter` x3 | 作業バッファの準備を `ParsedDocument.PrepareCompletionBuffer` に集約。従来は「具象 `CodeDocument` からコピー」だったため UI レスホストでバッファが空のままだった。パース結果の契約 (`VerilogDocument.CreateString()`) からテキストを取るようにして解消 |
    | `Snippet_PortInvert_...` | `PortInvertSnippet.Build` が `EditorCodeDocument()` ではなく契約 `VerilogDocument` を読むように (長さと部分文字列しか要らない) |
    | `Hover_IncludesParserDetail` の NRE | `IVerilogRelatedFile.CreateCodeDocumentForParse()` を新設し、`VerilogParser` の ctor が「バッファが無い」で例外を投げる代わりに空バッファを作るように。`DocumentParser` の `CopyTextOnlyFrom` も null ガード済み |
    | `Diagnostics_CoverTheSpanTheEditorMarks` | 変更なしで解消 (診断は契約 `VerilogDocument` 経由で収集済みだった) |
  - **★ instance parse で診断が全部消えた件 (実測で発見・修正)**
    - 新 engine の `ParseInstanceAsync` は `PlainTextDocument(text, file as IVerilogDocumentFile)` を作るが、
      **editor の `VerilogFile` は `IVerilogDocumentFile` ではない** (`RelativePath` / `Name` が別 interface にあり、
      再宣言すると CS0229)。`as` が null になり、`ParsedDocument.AddHint` の `document.File == null` ガードで
      **メッセージが全部捨てられた** → `ParameterOverride_DoesNotReportDuplicateParameter` が
      「`override 5` が 1 回」で失敗 (実測 0 回)
    - 修正1: `ParseEngine.AsDocumentFile` + `SourceFileIdentity` (Id / RelativePath / Name だけのアダプタ) で包む
    - 修正2: `ParseInstanceAsync` に **ホスト文書を渡す引数**を追加し、LSP は自分のバッファを渡す
      (`ParseSystemVerilogAsync` と同じ理由 — バッファがファイルを報告しないと診断が捨てられる)
  - **マクロ展開バッファの診断が親に漏れる / 落ちる件も同時に修正**
    - `WordScanner` の 2 箇所 (`parseMacro` / `diveIntoText`) が `new ParsedDocument(..., document)` を渡しておらず、
      マクロ展開バッファが `file.VerilogTextDocument` を読もうとして **例外** (`DebugMacroDuplicateTests` が失敗)。
      `PlainTextDocument(macroText, 所有者)` を作って明示的に渡すよう修正
  - **重複実装の解消**: `pluginVerilog.CoreBridge.ParseEngine` は **`SystemVerilogCore.Parsing.ParseEngine` への薄い委譲** に縮小。
    2 つの engine は既に挙動が食い違っていた (root 要素の名前空間登録と instance キー登録が片方にしか無い)
  - **検証**
    - `dotnet build CodeEditor2VerilogPlugin.csproj` 0 errors / `SystemVerilogLanguageServer.csproj` 0 errors / `RtlEditor2.Desktop.csproj` 0 errors
    - `dotnet test --filter FullyQualifiedName!~ParseSvTestFile` **278 合格 / 0 失敗**
    - `dotnet test --filter FullyQualifiedName~ParseSvTestFile` **1028 合格 / 0 失敗**
    - `dotnet test` (全体) **1306 合格 / 0 失敗**
  - **Next**: 実機確認 (エディタで色付け・折りたたみ・診断・補完・スニペット・hover が従来どおり)。
    LSP は `pluginVerilog` をまだ参照している (補完 / スニペット / ツールメニュー / AutoConnect / 階層メニューの
    アダプタが plugin 側にあるため) ので、Stage H (LSP が plugin を参照しない構成) には
    それらアダプタの `SystemVerilogCore` 移設が残る

- **Stage G-6 (4): 色・折りたたみ・診断の経路を契約へ (切り替えは残り 6 件)** (ビルド 0 errors、テスト 1306 合格)
  - ユーザ指示: `続けて`
  - **★ 決定的なバグを発見・修正**: `InMemoryFile.SetText` が `new InMemoryCodeDocument(text)` で **`Owner` を設定し忘れていた**。`AddError` は `document.File` が null だとメッセージを捨てるため、**編集 (didChange) 後の診断が全部消えていた**。`Owner = this` を追加
    - これが 20 件 → 7 件の主因（診断系の失敗がまとめて解消）
  - **実装**
    - `IVerilogTextDocument` に **`GetFoldRegions()`** を追加 + `VerilogFoldRegion`（start / last / name）
    - `CodeDocument` が `AppendBlock` で記録して返す。`PlainTextDocument` / `InMemoryCodeDocument` も同様
    - `GetFoldingRanges` を契約経由に（`doc.Foldings.Foldings` と AvaloniaEdit 型が消えた）
    - `CollectDiagnostics` / `GetDiagnosticLength` を契約型に（具象 `CodeDocument` の narrowing が消えた）
  - **実測 (切り替え時の失敗数の推移)**
    | 段階 | 失敗テスト数 |
    |---|---|
    | 当初 | 69 |
    | `ParsedDocument` 保持 + ホスト文書 | 24 |
    | 色経路の契約化 | 21 |
    | `InMemoryFile` の `IVerilogDocumentFile` 実装 | 20 |
    | **`SetText` の `Owner` 漏れ修正** | **7** |
    | 折りたたみ + 診断の契約化 | **6** |
    | 切り替え撤回 | **0** |
  - **残る 6 件の内訳 (実測・すべて具象文書依存)**
    | 失敗 | 原因 |
    |---|---|
    | `InMemoryCore_CompletionFromRealParser` / `Completion_ModuleNameCandidateExpandsToAnInstantiation` / `InMemoryCore_CompletionNoDotIdentifierCandidates` | `CompletionAdapter` が `parsedDocument.EditorCodeDocument()` を要求 |
    | `Snippet_PortInvert_FlipsDirectionAndSuffix` | `PortInvertSnippet` が `EditorCodeDocument()` を要求 |
    | `Hover_IncludesParserDetail` | **NRE**: `DocumentParser`（editor の parser 基底）の ctor が具象 `CodeDocument.CopyTextOnlyFrom` を呼ぶ |
    | `Diagnostics_CoverTheSpanTheEditorMarks` | `Message.Length` と契約文書の長さの扱いの差（要調査） |
  - **判断**: 切り替えは**撤回**（`pluginVerilog.CoreBridge.ParseEngine`）。今回の契約・実装・バグ修正は**すべて残す**
  - **検証**: `SystemVerilogCore` / `CodeEditor2` / `CodeEditor2VerilogPlugin` / `SystemVerilogLanguageServer` / `RtlEditor2.Desktop` すべて 0 errors / `dotnet test` **1306 合格 / 0 失敗**
  - **Next**: `CompletionAdapter` / `PortInvertSnippet` を契約化（`EditorCodeDocument()` → `VerilogDocument`）、`DocumentParser` の具象依存解消（LSP は新 engine で parser を回すので、instance parse だけ plugin 経由なのを直す）

- **Stage G-6 (3): 色の経路を契約へ移設 (切り替えは残り 20 件で未達)** (ビルド 0 errors、テスト 1306 合格)
  - ユーザ指示: `続けて`
  - **やったこと**
    - `IVerilogTextDocument` に **`GetColorSpans()`** を追加 + `VerilogColorSpan` 構造体（index / length / palette index）
    - `CodeDocument` が `SetColorAt` で受けた index をそのまま記録して返す（**Avalonia 色の逆引きが不要になった**）
    - `PlainTextDocument` / `InMemoryCodeDocument` も同様に記録
    - **`ColorSegmentAdapter` を契約ベースに書き換え**: `parsedDocument.VerilogDocument.GetColorSpans()` を読むだけになり、`CodeDocument.TextColors` と Avalonia 色マッチングが消えた
    - `InMemoryCodeDocument` に **`Owner`（`IVerilogDocumentFile`）** を追加し、`InMemoryFile` が `IVerilogDocumentFile` を実装（診断がファイルに紐づくように）
  - **実測 (切り替え時の失敗数の推移)**
    | 段階 | 失敗テスト数 |
    |---|---|
    | 当初 | 69 |
    | `ParsedDocument` 保持 + ホスト文書 | 24 |
    | 色経路の契約化 (`GetColorSpans`) | **21** |
    | `InMemoryFile` の `IVerilogDocumentFile` 実装 | **20** |
    | 切り替え撤回 | **0** |
  - **残る 20 件の性格 (実測)**
    - 大半が「診断が出ない」: bit width mismatch / Size mismatch / floating input / include not found / rule.yaml の severity
    - 加えて folding range が空 / 完了候補が null / `Hover_IncludesParserDetail` で **NRE** (`DocumentParser` ctor が具象 `CodeDocument.CopyTextOnlyFrom` を呼び、ホスト文書では null)
    - **結論**: `ColorSegmentAdapter` を契約化しても、**残り 6 アダプタ**（Completion / Formatting / SignatureHelp / Snippet / ToolMenu / AutoConnect）と `DocumentParser` の具象依存が残る限り切り替えは成立しない
  - **判断**: 切り替えは**撤回**（`pluginVerilog.CoreBridge.ParseEngine`）。今回の契約・実装は**すべて残す**（色経路は完全に UI フリー化できたので、次のアダプタ移設の土台になる）
  - **検証**: `SystemVerilogCore` / `CodeEditor2` / `CodeEditor2VerilogPlugin` / `SystemVerilogLanguageServer` / `RtlEditor2.Desktop` すべて 0 errors / `dotnet test` **1306 合格 / 0 失敗**
  - **Next**: 残り 6 アダプタの契約化。特に `DocumentParser`（editor の parser 基底）が `CodeDocument` を要求する点は、LSP 側で parser を自前で回す（新 engine）前提に切り替えると解消する見込み

- **Stage G-6 (2): UI フリー engine への切り替えは「アダプタ移設が先」と実測で確定** (ビルド 0 errors、テスト 1306 合格)
  - ユーザ指示: `続けて`
  - **やったこと**
    - `IVerilogSourceFileParseCache` 契約を新設（`SetVerilogParsedResult`）。`Data.VerilogFile` が実装し、`ParsedDocument` スロットへ委譲
    - `ParseEngine.ParseSystemVerilogAsync` に **文書を渡す引数**を追加（ホストの文書に色を書かせるため）
    - `InMemoryCodeDocument` に **`IVerilogTextDocument` を実装**（`SetColorAt` は色リストへ記録、mark / folding は no-op）
    - **`SystemVerilogLanguageServer.csproj` に入れ子複製の除外を追加** — `SystemVerilogLanguageServer/SystemVerilogLanguageServer/` という**未追跡の古い複製**が存在し、SDK の既定 glob が両方をコンパイルして **384 エラー（全型の重複定義）** になっていた。`Compile Remove` で除外
  - **実測 (切り替えの阻害要因が特定できた)**
    | 段階 | 失敗テスト数 |
    |---|---|
    | 当初 (副作用なし) | **69** |
    | `ParsedDocument` 保持 + ホスト文書を渡す | **24** |
    | 切り替え撤回 | **0** |
    - 残る 24 件の内訳: 診断が出ない (bit width / Size mismatch / floating input / include) / semantic token が減る / folding range が空 / badge が null
    - **根本原因**: plugin の `CoreBridge` アダプタ（Completion / Formatting / SignatureHint / Snippet / ToolMenu / AutoConnect / ColorSegment）が parse 結果を **plugin の具象 `CodeDocument`** 経由で読む（`EditorCodeDocument()`）。ホスト文書で parse すると具象型が null になり、アダプタが空を返す
  - **判断**: **engine の切り替えは撤回**し、`pluginVerilog.CoreBridge.ParseEngine` に戻した。今回追加した契約・実装・csproj 修正は**そのまま残す**（アダプタ移設後に再度切り替えるための下準備）
  - **検証**: `SystemVerilogCore` / `CodeEditor2VerilogPlugin` / `SystemVerilogLanguageServer` / `RtlEditor2.Desktop` すべて 0 errors / `dotnet test` **1306 合格 / 0 失敗**
  - **Next (切り替えの前提条件)**: `CoreBridge` の 7 アダプタを **契約ベース**（`IVerilogTextDocument` / `ColorSegmentAdapter` 相当を `SystemVerilogCore` へ）に移す。これが済めば engine 切り替えだけで LSP の Avalonia 依存が外れる
  - **メモ**: `SystemVerilogLanguageServer/.gitmodules` と `SystemVerilogLanguageServer/SystemVerilogLanguageServer/` は**未追跡の残留物**（私の作業由来ではない）なのでコミットから除外

- **Stage G-6 (1) 完了: `SystemVerilogCore` の UI フリー性を実測で証明 + UI フリーな parse engine を新設** (ビルド 0 errors、テスト 1306 合格)
  - ユーザ指示: `SystemVerilogCore が Avalonia 非依存のままか（ProjectReference 追加で循環していないか）の確認` → 続けて `H-1`
  - **確認結果 1: `SystemVerilogCore` は UI フリー (ビルド済み DLL のアセンブリ参照で証明)**
    ```
    assembly references: 9
      System.Collections / .Concurrent / .ComponentModel.Annotations
      System.Linq / .Runtime / .Text.Encoding.Extensions / .Text.Json / .Threading
      YamlDotNet
    RESULT: UI-free (no Avalonia / editor / plugin references)
    ```
    - `SystemVerilogCore.csproj` の `ProjectReference` は **0 件**、パッケージは YamlDotNet のみ
    - ソース上の `Avalonia` / `CodeEditor2` / `pluginVerilog` の一致は**すべてコメント**（経緯説明）
  - **確認結果 2: 循環参照なし (一方向)**
    ```
    SystemVerilogCore            -> (none)
    CodeEditor2                  -> AjkAvaloniaLibs, AvaloniaEdit, CodeEditor2Plugin, SystemVerilogCore
    CodeEditor2VerilogPlugin     -> AjkAvaloniaLibs, CodeEditor2Plugin, CodeEditor2, SystemVerilogCore
    SystemVerilogLanguageServer  -> SystemVerilogCore, CodeEditor2VerilogPlugin
    ```
  - **確認結果 3 (問題の発見): LSP サーバは Avalonia を 33 アセンブリ同梱していた**
    - `SystemVerilogLanguageServer.dll` の参照に `Avalonia.Base` / `AvaloniaEdit` / `CodeEditor2` / `CodeEditor2VerilogPlugin` が並び、出力に Avalonia 一式 (SkiaSharp 含む) がコピーされる
    - 原因: サーバが `CoreBridge.ParseEngine`（plugin 内）を使うため plugin → CodeEditor2 → Avalonia へ推移的に到達
    - **Stage H（LSP が plugin を参照しない構成）は未達**と判明
  - **H-1 の実装 (UI フリーな parse engine を `SystemVerilogCore` へ)**
    - 新規 `SystemVerilogCore/Parsing/VerilogParser.cs`: 契約だけで駆動する parser。`ParsedDocument` を組み立てて `Root.ParseCreateAsync` を回す。`RegisterRootElements()` で名前空間登録も行う
    - 新規 `SystemVerilogCore/Parsing/ParseEngine.cs`: `ParseSystemVerilogAsync` / `ParseInstanceAsync`（旧 `CoreBridge.ParseEngine` の 2 パス解析とインスタンス登録を再現）
    - 新規 `Documents/IVerilogSourceFileInstanceCache.cs`: インスタンス parse 結果の**書き込み側**契約（読み取りは既存の `IVerilogSourceFile.GetInstancedParsedDocument`）
    - 新規 `Documents/VerilogColorPalette.cs`: `CodeDrawStyle`（Avalonia 依存）の色を `#RRGGBB` で持つ UI フリーなパレット
    - `ParsedDocument` に **文書を明示的に受け取るコンストラクタ**を追加（in-memory ホストは自前の文書を持たないため）
    - `PlainTextDocument` に **所有者ファイルを受け取るオーバーロード**を追加（`File == null` だと診断が全部捨てられるため）
    - `Data.VerilogFile` が `IVerilogSourceFileInstanceCache` を実装
    - `LspHandler.Theme.cs` を `VerilogColorPalette` 経由に（`pluginVerilog` 参照が 0 に）
  - **★ 実測で判明した「移設だけでは足りない」事実**
    - LSP を新 engine に切り替えると **49 テストが失敗**（診断が出ない / 階層の子が出ない / semantic token が減る）
    - 原因: 旧 `CoreBridge.ParseEngine` は parse 結果を `VerilogFile.ParsedDocument` に**代入**し、editor の `CodeDocument` に色を書かせていた。新 engine は契約だけを扱うため、その副作用が無い
    - **判断: LSP の切り替えは撤回**（`pluginVerilog.CoreBridge.ParseEngine` に戻した）。engine 自体は `SystemVerilogCore` に残置し、**挙動一致を検証してから**切り替える段取りにした
  - **検証**: `SystemVerilogCore` 0 errors / `CodeEditor2VerilogPlugin` 0 errors / `SystemVerilogLanguageServer` 0 errors / `RtlEditor2.Desktop` 0 errors / `dotnet test` **1306 合格 / 0 失敗**
  - コミット: SystemVerilogCore / CodeEditor2VerilogPlugin / SystemVerilogLanguageServer / メイン
  - **Next (LSP を plugin から切り離すために残る作業)**
    1. **新 engine の挙動一致**: parse 結果を `VerilogFile.ParsedDocument` へ代入する副作用と、editor `CodeDocument` への色書き込みをどう扱うか決める（契約に「結果を保持する」口を足すか、LSP 側で保持するか）
    2. `LspHandler.Theme.cs` 以外の `pluginVerilog` 依存 119 箇所（`InMemorySystemVerilogCore` 90 / `HierarchyMenu` 12 / `Snippet` 3 / `ToolMenu` 2 / `AutoConnect` 1 / `Unimplemented` 1 / `LspHandler` 3 / `Program` 7）
       - 大半は `CoreBridge` のアダプタ（Completion / Formatting / SignatureHelp / Snippet / ToolMenu / AutoConnect / ColorSegment / DiagnosticCodeMap）と `Data.VerilogFile` / `VerilogCommon.Updater`
    3. `Program.cs` の生成物ツール（`HierarchyMenuManifest` / `BadgeIconGenerator` / `HoverGrammar`）— 開発時のみのツールなので別アセンブリへ切り出せば本番経路から外せる

- **Stage G-5 (6) 完了: 283 ファイルを `SystemVerilogCore.Verilog` へ移設完了** (ビルド 0 errors、テスト 1306 合格 (sv-tests 1028 含む))
  - ユーザ指示: `つづけて`（前段で示した移設本体）
  - **★ サブモジュール境界のため `git mv` は使えない**: `CodeEditor2VerilogPlugin` と `SystemVerilogCore` は別リポジトリなので、`git mv` では跨げない。**コピー（新規追加）＋削除**で実施した
  - **実施内容 (一時 C# ツール `_tmp_move`、削除済み)**
    | 手順 | 内容 | 実測 |
    |---|---|---|
    | 1 | `Verilog/**` を `SystemVerilogCore/Verilog/**` へコピー + `namespace pluginVerilog.Verilog` → `SystemVerilogCore.Verilog` | **282 ファイル / 衝突 0** |
    | 2 | 移設先内の `pluginVerilog.Verilog` 参照を一括置換 | **139 ファイル**、残存参照 **0** |
    | 3 | 移設先のビルドエラーを解消 | 24 → 0 |
    | 4 | プラグイン側の旧ファイルを削除 | **282 削除 / 1 残置** |
    | 5 | プラグイン・Icarus・LSP・テストの参照を `SystemVerilogCore.Verilog` へ | 29 + 2 + 20 ファイル |
  - **ルート名前空間の 3 ファイル** (`Attribute.cs` / `General.cs` / `VerilogLabelExtensions.cs` は `namespace pluginVerilog`) も `SystemVerilogCore.Verilog` へ入れた
  - **移設で露見した不整合と対処 (実測に基づく)**
    | 問題 | 対処 |
    |---|---|
    | `WordPointer` の互換 ctor が editor の `CodeDocument` を要求 | **削除**（呼び出し元ゼロを事前実測済み） |
    | `Port.cs` の未使用 `using DynamicData;` / `ReplaceOrAdd` 拡張 | using 削除 + `List` の index 代入に置換 |
    | `WordPointer` の `unsafe` ブロック | 中身は `bool[]` の添字のみなので `unsafe` を外した |
    | `IVerilogNameSpaceFile` に parse 結果が無い | **`ParsedResult`（`IParsedDocument?`）を追加**。名前空間から宣言ファイルを引いて中身を読む経路に必要 |
    | `ProjectProperty`（plugin 型）へのダウンキャスト | 契約 `IVerilogParserSettings` へ |
    | `InterfaceInstance` の ctor が `internal` | アセンブリ跨ぎで不可 → `public` に |
    | `pluginVerilog.Verilog.RegisterNameSpace<T>` アダプタ | **削除**。`ProjectProperty` は移設先の型を直接公開し、editor 側の絞り込みは `VerilogNameSpaceExtensions.GetEditorFile<T>` に集約 |
    | プラグイン内の裸の `Verilog.X` 参照 | `GlobalUsings.cs` に **`global using Verilog = SystemVerilogCore.Verilog;`** を追加して解決 |
  - **重要な落とし穴 (記録)**: `pluginVerilog.Verilog` 名前空間を**プラグイン側に残すと、`namespace pluginVerilog` 内の `Verilog.X` が子名前空間を優先して解決し、移設先の型が見えなくなる**。アダプタを `pluginVerilog.Data` へ移して解消した
  - **成果 (実測)**
    | 計測 | 結果 |
    |---|---|
    | `SystemVerilogCore/Verilog/` | **283 ファイル**（移設 282 + 既存 9） |
    | プラグインの `Verilog/` | **0 ファイル**（ディレクトリごと消滅） |
    | ビルド | `SystemVerilogCore` 0 errors / `CodeEditor2VerilogPlugin` 0 errors / `SystemVerilogLanguageServer` 0 errors / `RtlEditor2.Desktop` **0 errors** |
    | テスト | **1306 合格 / 0 失敗**（sv-tests 1028 含む） |
  - **検証**: 上記ビルド + テスト
  - コミット: SystemVerilogCore / CodeEditor2VerilogPlugin / CodeEditor2IcarusVerilogPlugin / SystemVerilogLanguageServer / メイン
  - **Next (残作業)**: (a) `CodeEditor2VivadoPlugin` など他プラグインの参照確認 (b) `RtlEditorVscodeExtension/server` の publish 更新 (c) `SystemVerilogCore` が本当に Avalonia 非依存のままか（ProjectReference 追加で循環していないか）の確認 (d) `docs`/README の記述更新

- **Stage G-5 (5) 完了: `Verilog/` の実コード依存が `RegisterNameSpace`（アダプタ）のみに** (ビルド 0 errors、テスト 1306 合格 (sv-tests 1028 含む))
  - ユーザ指示: `続けて`（前段で提示した (a) 静的ヘルパの契約化 (b) `NameSpace` の `VerilogModuleInstance` (c) 残るキャスト）
  - **実装**
    - **(a) 静的ヘルパ 2 つを契約経由に**: `IVerilogParserSettings` に `AppendKeywordCandidates(...)` / `GetAutoCompleteTarget(...)` を追加し、`ProjectProperty` が `Data.VerilogCommon.AutoCompleteKeyword` / `AutoComplete` へ転送。`CompletionContext` は `parsedDocument.ProjectProperty?.〜` を呼ぶだけになり、**静的クラス名を名指ししなくなった**
    - **(b) `NameSpace` の `VerilogModuleInstance` を契約へ**: `GetElementFromModuleInstance(Data.VerilogModuleInstance, ...)` → **`GetElementFromInstance(IVerilogSourceFile, instanceName, name, out ...)`** に変更。判定も `elem is Data.VerilogModuleInstance` → `elem is INamedElement && elem is IVerilogSourceFile && VerilogParsedResult != null` に。**契約の「parse 結果を持つ要素」という性質だけで判定できる**ことが分かった
    - **(c) 残るキャストを契約へ**: `Object.GetSourceClass` / `VirtualInterface.GetSourceInterface` の `Data.IVerilogRelatedFile?` → `IVerilogSourceFile?`（`file.VerilogParsedDocument` → `file.VerilogParsedResult as ParsedDocument`）。`VirtualScopeNameSpace` の `is Data.IVerilogRelatedFile` 2 箇所 → `is IVerilogSourceFile`（`RelativePath` → `FileRelativePath` / `Project` → `VerilogProject` / `ProjectProperty` → `ProjectSettings as IVerilogParserSettings`）
  - **検証**: `CodeEditor2VerilogPlugin.csproj` 0 errors / `RtlEditor2.Desktop.csproj` 0 errors / `dotnet test` **1306 合格 / 0 失敗**
  - **実測 (成果)**: `Verilog/` で pluginVerilog の型を実コードで参照するのは **`Verilog/RegisterNameSpace.cs` のみ**（editor 型を呼び出し元に保つためのアダプタなので**残置が正しい**と state.md で既に判断済み）。他はすべて**コメント**（経緯説明）と**同一名前空間ツリー内の `using pluginVerilog.Verilog.*`**
  - **残っている `using pluginVerilog.Verilog.*` の性質**: 全ファイルが `pluginVerilog.Verilog` 配下の**自己参照**。移設時に `namespace` 一括変更と同時に機械置換できる
  - **ルート名前空間のファイル 3 つ**（移設時に `SystemVerilogCore` へ移す先を決める必要がある）: `Attribute.cs` / `General.cs` / `VerilogLabelExtensions.cs` は `namespace pluginVerilog`（`pluginVerilog.Verilog` ではない）
  - コミット: CodeEditor2VerilogPlugin `42c8006` / メイン `5de11a2`
  - **Next (移設本体)**: 283 ファイルの `git mv` + `namespace pluginVerilog.Verilog*` → `namespace SystemVerilogCore.Verilog*` 一括変更。**`RegisterNameSpace.cs` は plugin 側に残す**（アダプタ）。ルート名前空間の 3 ファイルは `SystemVerilogCore.Verilog` 配下へ入れるか個別判断

- **Stage G-5 (4) 完了: autocomplete 候補を契約型へ + ホスト工場化** (ビルド 0 errors、テスト 1306 合格 (sv-tests 1028 含む))
  - ユーザ指示: `すすめて`
  - **★ 前回記録の訂正 (重要)**: Stage G-5 (3) で「`Verilog/` から `pluginVerilog` の他 namespace 依存が 0 件」と記録したが、**これは誤り**。計測に使った正規表現 `pluginVerilog\.(?!Verilog\b)` は**完全修飾形しか見ておらず**、`pluginVerilog.Verilog` 名前空間からは**親名前空間経由で `Data.X` が解決される**ため、実際には依存が残っていた。正しい計測は `(^|[^A-Za-z_.])Data\.(IVerilogRelatedFile|VerilogModuleInstance|VerilogCommon|VerilogFile|...)`
  - **正しい着手前の残存依存 (実測)**
    | 依存 | ファイル | 実体 |
    |---|---|---|
    | `Data.VerilogCommon.AutoCompleteItem` | 4（実コード） | 自動補完候補の具象型・計 48 箇所 |
    | `Data.VerilogCommon.AutoComplete` / `AutoCompleteKeyword` | 1 | 候補列挙の静的ヘルパ |
    | `Data.IVerilogRelatedFile` | 4 | `Object` / `VirtualInterface` / `VirtualScopeNameSpace` / `CompletionContext` |
    | `Data.VerilogModuleInstance` | 1 | `NameSpace.cs` |
    | `Data.VerilogFile` | 1 | `RegisterNameSpace.cs`（**アダプタなので残置が正しい**） |
  - **実装 (今回)**
    - 新規 `SystemVerilogCore/Documents/VerilogAutocompleteCandidate.cs`: **parser が自前で作れる候補**（label / palette index / kind / icon path）。`InsertText` は既定で `Label`
    - `IVerilogParserSettings` に **展開を伴う候補のホスト工場**を 2 つ追加:
      - `CreateModuleInstanceCandidate(moduleName)` — module 名 → インスタンス全体（port 接続・タブストップはホストの関心事）
      - `CreateKeywordCandidate(keyword)` — block 開始キーワード → `begin`/`end` skeleton
    - `CompletionContext` の候補生成を **すべて契約型 (`IVerilogAutocompleteItem`)** に統一し、`AddCandidate` / `KindOf` ヘルパへ集約（`CompleteType` の分岐 8 箇所を廃止）
    - `CompletionContext` のコンストラクタと `item` フィールドを **`IVerilogSourceFile`** に（`item.CodeDocument` → `item.VerilogTextDocument`）
    - `AutoCompleteHandler.GetAutoCompleteTarget` に **契約版オーバーロード**を追加（`item.CodeDocument` / `VerilogParsedDocument` を使わず契約経由で同じ走査）
    - `AutoCompleteKeyword.AppendKeywordAutoCompleteItems` に `IVerilogParserSettings?` 引数を追加し、block キーワードは `CreateKeywordCandidate` 経由に。**それ以外のキーワードは `VerilogAutocompleteCandidate` を parser 側で生成**
    - `ProjectProperty` が 2 つの工場を実装（既存の `EditorAutoComplete.*` / `EditorSnippets.ModuleInstanceSnippet` を返すだけ）
    - `ListOfArguments` / `ParameterValueAssignment` の候補生成を `VerilogAutocompleteCandidate` に
  - **検証**: `CodeEditor2VerilogPlugin.csproj` 0 errors / `RtlEditor2.Desktop.csproj` 0 errors / `dotnet test` **1306 合格 / 0 失敗**
  - **残存依存 (今回の作業後に再実測。コメントを除く実コード)**
    | 依存 | 箇所 | 性質 |
    |---|---|---|
    | `Data.VerilogCommon.AutoComplete` | `CompletionContext` L51 | **候補列挙の静的ヘルパ**。契約版オーバーロードは用意済みだが、呼び出しが静的クラス名を必要とする |
    | `Data.VerilogCommon.AutoCompleteKeyword` | `CompletionContext` L514 | 同上 |
    | `Data.VerilogModuleInstance` | `NameSpace.cs` L258 / L324 | `@scope` の instance 解決で**具象型を名指し** |
    | `Data.IVerilogRelatedFile` | `Object.cs` L20 / `VirtualInterface.cs` L24 / `VirtualScopeNameSpace.cs` L47・L128 | `GetFile` の戻り値のキャスト / `is` パターン |
    | `Data.VerilogFile` / `Data.IVerilogRelatedFile` | `RegisterNameSpace.cs` | **アダプタなので残置が正しい**（state.md 既出の判断） |
  - **次の判断**: 残りは (a) 静的ヘルパ 2 つを契約へ寄せる（`IVerilogParserSettings` 経由にする） (b) `NameSpace` の `VerilogModuleInstance` を契約へ (c) `Object` / `VirtualInterface` / `VirtualScopeNameSpace` のキャストを契約へ。ここまでで `Verilog/` の実コード依存が `RegisterNameSpace`（アダプタ）だけになる

- **Stage G-5 (3) 完了: 互換ビューの consumer を Data 層へ移設** (ビルド 0 errors、テスト 1306 合格)
  - ※ この段で「`pluginVerilog` の他 namespace 依存が 0 件」と記録したが、**計測式の誤りで実際は残っていた** (上記 G-5 (4) 参照)
  - ユーザ指示: `お願い`（前段で提示した「互換ビューの consumer を Data 層へ移す」）
  - **着手前の実測**: `Verilog/ParsedDocument.cs` の `CodeDocument` 互換ビュー (get/set) と `WordPointer` の互換 ctor が最後の editor 依存。consumer は **20 箇所**（ビルドエラーで全数確定）
  - **実装**
    - 新規 `Data/VerilogCommon/ParsedDocumentCodeDocumentExtensions.cs`: `EditorCodeDocument()` 拡張 (`VerilogDocument as CodeEditor.CodeDocument`)。**絞り込みを Data 層の 1 箇所に集約**
    - `Verilog/ParsedDocument.cs` から **`CodeDocument` プロパティを削除**（経緯コメントのみ残置）
    - consumer 20 箇所を `EditorCodeDocument()` / `VerilogDocument` へ置換:
      - `Data` 層 3 箇所 (`VerilogFile` / `VerilogModuleInstance` / `InterfaceInstance` の `CopyColorMarkFrom`)
      - `CoreBridge` 4 箇所 (`ColorSegmentAdapter` / `FormattingAdapter` / `CompletionAdapter` / `SignatureHelpAdapter`)
      - `EditorSnippets/PortInvertSnippet` / `Parser/VerilogParser` 2 コンストラクタ
      - **`VerilogParser` は代入もしていた** → `parsedDocument.VerilogDocument = codeDocument` (契約の setter) に変更。読み出しは `EditorCodeDocument()`、null のときはコピーせず新規作成
      - `SystemVerilogLanguageServer` 3 箇所 (`GetFoldingRanges` / `CollectDiagnostics` / `GetTokenLength`) は `VerilogDocument as CodeEditor2.CodeEditor.CodeDocument` に
      - テスト 3 箇所 (`HintContentTests`) は `CreateString()` 目的なので **契約 `VerilogDocument` で足りた**
  - **実測 (成果)**
    | 計測 | 着手前 | 現在 |
    |---|---|---|
    | `Verilog/` → `pluginVerilog.Data` | 0 件 | **0 件** |
    | `Verilog/` → `pluginVerilog.CodeEditor` | 1 ファイル | **0 件** |
    | **`Verilog/` → `pluginVerilog` の他 namespace 全体** (`pluginVerilog.(?!Verilog\b)`) | — | **0 件** |
    | `Verilog/` の `WordPointer` 互換 ctor | 定義あり | **呼び出し元ゼロを実測**（削除は移設時にまとめて） |
  - **検証**: `CodeEditor2VerilogPlugin.csproj` 0 errors / `RtlEditor2.Desktop.csproj` 0 errors / `dotnet test` **1306 合格 / 0 失敗**
  - **次の判断**: `Verilog/` は **自分の namespace 宣言 (`namespace pluginVerilog.Verilog...`) 以外に pluginVerilog を参照していない**。283 ファイルの `git mv` + `namespace SystemVerilogCore.Verilog...` 一括変更に進める状態。残る作業は (a) namespace 一括変更 (b) 消えた `pluginVerilog.CodeEditor.CodeDocument` 依存箇所の `using` 整理 (c) 空になった `WordPointer` 互換 ctor の削除

- **Stage G-5 (2) 完了: `Verilog/` から `pluginVerilog.Data` 依存が 0 件に** (ビルド 0 errors、テスト 1306 合格 (sv-tests 1028 含む))
  - ユーザ指示: `A`（前段で提示した「`IVerilogParserSettings` にホスト工場を足す」案）
  - **着手前の実測**: `Verilog/` の `pluginVerilog.Data` 依存は **1 ファイル** (`Verilog/Items/ModuleInstantiation.cs`) の `VerilogModuleInstance.Create(moduleInstantiation)` **1 呼び出しのみ**
  - **設計判断 (なぜ新契約にしたか)**
    - `VerilogModuleInstance` は editor の item 型 (`CodeEditor2.Data.TextFile` を要求し item tree に登録する) なので parser が名指しできない
    - 契約 `IVerilogInstanceSource` を新設し、**`IVerilogSourceFile` + `IVerilogItem` の合成**にした
      - **この 2 つは共通メンバを持たない** (`Id` / `VerilogProject` / `ChildItems` 対 `Name` / `RelativePath` / `Items`) ため、`state.md` に記録済みの **CS0229 (曖昧) を踏まない**。多重継承で 2 度失敗した罠を事前に回避
      - `IVerilogSourceFile` = 即時 parse 用 (`CreateVerilogDocumentParser` / `AcceptVerilogParsedDocumentAsync`)、`IVerilogItem` = item tree 登録用 (`Name` / `Items`)。parser が必要とする両面をちょうど覆う
  - **実装**
    - 新規 `SystemVerilogCore/Projects/IVerilogInstanceSource.cs` (空の合成契約 + 設計理由を doc に明記)
    - `Verilog/IVerilogParserSettings.cs` に **`CreateInstanceItem(IBuildingBlockInstantiation)`** を追加 (parser 型を引数に取るので UI フリー契約ではなく parser 側の契約に置いた = Stage G-4 (4) の二層構造を踏襲)
    - `ProjectProperty` が明示的実装で `Data.VerilogModuleInstance.Create` に委譲 (editor 側の唯一の生成点)
    - `Data.VerilogModuleInstance` が `IVerilogInstanceSource` を実装 (基底 `InstanceTextFile` / `Item` が両面を充足)
    - `ModuleInstantiation.ParseAsync` は `sourceProjectProperty.CreateInstanceItem(moduleInstantiation)` を呼び、以降は契約経由 (`CreateVerilogDocumentParser` / `AcceptVerilogParsedDocumentAsync` / `ChildItems.AddOrUpdate`)
  - **実測 (成果)**
    | 計測 | 着手前 | 現在 |
    |---|---|---|
    | `Verilog/` の `pluginVerilog.Data` 依存 | 1 ファイル | **0 件** |
    | `Verilog/` の `pluginVerilog.CodeEditor` 依存 | 1 ファイル | **1 ファイル** (`ParsedDocument` の互換ビューのみ) |
    | `Verilog/` の `pluginVerilog.*` 全体 | 5 ファイル | **2 ファイル** |
  - **検証**: `CodeEditor2VerilogPlugin.csproj` 0 errors / `RtlEditor2.Desktop.csproj` 0 errors / `dotnet test` **1306 合格 / 0 失敗**
  - **残る `pluginVerilog.CodeEditor` 1 件の実体 (実測)**
    | 箇所 | 用途 | 解消に必要なこと |
    |---|---|---|
    | `ParsedDocument.CodeDocument` (get/set) | `verilogDocument as CodeDocument` の互換ビュー。consumer は `VerilogParser` (代入) / `ColorSegmentAdapter` (`TextColors`) / `FormattingAdapter` (`GetIndentString`) / `PortInvertSnippet` (`CreateString`) / `CompletionAdapter`・`SignatureHelpAdapter` (`CopyTextOnlyFrom`) / `Data` 層 3 箇所 (`CopyColorMarkFrom`) | `CopyColorMarkFrom` / `CopyTextOnlyFrom` が具象型引数、`GetIndentString` は plugin の `CodeDocument` だけが持つ。**すべて editor 側の consumer なので `Data` 層へ寄せられる見込み** |
    | `WordPointer(CodeEditor.CodeDocument, ...)` 互換 ctor | editor からの呼び出し口 (1 箇所) | 呼び出し元を契約版 ctor に変えれば削除可 |
  - Next: 上記 `CodeDocument` 互換ビューの consumer を `Data` 層へ移す (これで `Verilog/` の `pluginVerilog.*` 依存が 0 件になり、`git mv` の前提が整う)

- **Stage G-5 (1) 完了: `Verilog/` から `Data.*` 依存を 5 ファイル → 1 ファイルへ削減** (ビルド 0 errors、テスト 1306 合格 (sv-tests 1028 含む))
  - ユーザ指示: `pluginVerilog/Verilog → SystemVerilogCore.Verilog への移設 をつづけて`
  - **着手前の実測 (推測ではない)**
    | 計測 | 結果 |
    |---|---|
    | `git grep -ln "pluginVerilog.Data" -- Verilog` | **5 ファイル** (`ParsedDocument` / `WordScanner` / `Items/ModuleInstantiation` / `Items/ProgramInstantiation` / `Items/UdpInstantiation`) |
    | `git grep -ln "pluginVerilog.CodeEditor" -- Verilog` | **1 ファイル** (`ParsedDocument`) |
    | 移設対象 | `Verilog/` 配下 283 ファイル |
  - **今回消した依存と、その根拠**
    | 依存 | 箇所 | 解消方法 |
    |---|---|---|
    | `Data.IVerilogRelatedFile` | `ParsedDocument.File` / `TextFile` / `Message.File` / コンストラクタ / `KeyGenerator` 互換オーバーロード | **契約 `IVerilogSourceFile` へ型を差し替え**。editor 側の消費者 (`EditorContextMenu` / `Plugin` の MessageNodeFactory) が `as Data.IVerilogRelatedFile` で絞る |
    | `Data.IVerilogRelatedFile` | `WordPointer.VerilogFile` / `WordScanner` のコンストラクタ | 同上 (`IVerilogSourceFile`) |
    | `pluginVerilog.CodeEditor.CodeDocument` | `ParsedDocument.AddError/Warning/Notice/Hint` の `document.Marks.SetMarkAt` | **契約 `IVerilogTextDocument.SetMarkAt` 経由に変更**。`CodeDocument` プロパティは editor 用の互換ビューとして残置 |
    | `CodeDocument.GetWord` / `CreateLineString` | `ParsedDocument.getPopupTarget` | `IVerilogTextDocument` + **`WordPointer.FetchNext`** で同じ走査を実装 (`CodeDocument.GetWord` と同一手順) |
    | `Data.VerilogHeaderInstance.Create` フォールバック | `WordScanner.addIncludeFile` | **削除**。ホストが `IVerilogProject.IncludeFileFactory` を供給する形に一本化 |
    | `Data.IVerilogRelatedFile` | `WordScanner.diveIntoIncludeFile` / `parsePredefinedFileMacro` | 契約へ (`Id` / `FileRelativePath`) |
    | `Data.VerilogCommon.AutoCompleteItem` | `UdpInstantiation.ParseAsync` の戻り値 | 契約 `IVerilogAutocompleteItem` へ (両呼び出し元が戻り値を無視することを確認済み) |
    | `Data.VerilogCommon.AutoCompleteItem` | `ProgramInstantiation` / `UdpInstantiation` の未使用 `using` | 削除 |
    | `as VerilogFile` / `Data.IVerilogRelatedFile` | `ModuleInstantiation` の base parse 取得 / `CommentAnnotationItem` の `@scope` 対象 | 契約へ (存在チェックと parse 結果参照のみ) |
  - **契約側の追加 (SystemVerilogCore)**
    - `IVerilogSourceFile` に **`CreateVerilogDocumentParser` / `AcceptVerilogParsedDocumentAsync` を移設**。この 2 つは editor の `IVerilogRelatedFile` にしか無く、parser が「パラメータ上書きインスタンス」と「`@scope` 対象ファイル」を即時 parse するために必要だった。実装は editor 側で明示的実装の転送を書くだけ (呼び出し 0 箇所変更)
  - **見つけて直した既存バグ 2 件 (どちらも今回の変更で露見)**
    1. **`CodeDocument` の `IVerilogTextDocument.GetLineLength` が 1-based 変換をしていなかった**。`GetLineAt` / `GetLineStartIndex` は `-1` / `+1` の変換を持つが `GetLineLength` だけ素通しで、契約経由の行長が 1 行ずれた (hint の `data_bus` ラベルが空になった)。`GetLineLength(line + 1)` に修正
    2. **マクロ展開用の使い捨てバッファの診断が親へ伝播していた**。`AddError` が `ParsedDocument.File` を見ていたため、`PlainTextDocument` (File == null) のバッファでもメッセージが記録され、`returnHierarchy` が「include errors」を報告した (sv-tests `22.5.1--define-expansion_26`)。**`document.File` を見る**よう修正 (契約の意図どおり「使い捨てバッファは診断を捨てる」)
  - **エディタ側の配線漏れも発見・修正**: `Data/EditorIncludeFileFactory` は存在したが **`Project.IncludeFileFactoryFactory` に誰も設定していなかった**。parser のフォールバックを消したことで include が全滅するため、`Plugin.Register()` で設定するよう追加
  - **検証**: `CodeEditor2VerilogPlugin.csproj` 0 errors / `RtlEditor2.Desktop.csproj` 0 errors / `dotnet test` **1306 合格 / 0 失敗** (sv-tests 1028 + その他 278)
  - コミット: SystemVerilogCore / CodeEditor2 / CodeEditor2VerilogPlugin / メイン
  - **残り 1 ファイル (`Verilog/Items/ModuleInstantiation.cs`) の阻害要因 (実測)**: `VerilogModuleInstance.Create(moduleInstantiation)` の 1 呼び出しのみ。これは **editor の item 型** (`CodeEditor2.Data.TextFile` を要求し item tree に登録する) で、parser が作るべきものではない。解消には **`IVerilogParserSettings` にホスト工場 (例 `Func<IBuildingBlockInstantiation, IVerilogItem?>? CreateInstanceItem`) を足し、editor が `VerilogModuleInstance.Create` を返す**設計判断が必要 (次段階)
  - Next: 上記の工場契約を切るか、`Verilog/` 283 ファイルの `git mv` + `namespace` 一括変更に進むか

- **Stage G-4 (4) 完了: `ProjectProperty` の契約化を「別契約への切り出し」で解決** (ビルド 0 errors、テスト 278 + sv-tests 1028 合格)
  - ユーザ指示: `その方針ですすめて`（パーサ型を引数に取るメンバを**別契約**へ切り出す方針）
  - **設計 (なぜ UI フリー契約に載せられないか / どう切り出したか)**
    - `SystemVerilogCore.Projects.IVerilogProjectSettings` は UI フリーアセンブリにあるため、`WordScanner` / `NameSpace` / `IBuildingBlockInstantiation` を名指しできない
    - パーサが読む設定のうち **3 メンバだけ**がパーサ型を取る: `SystemTaskParsers` (`Func<WordScanner, NameSpace, SystemTask>`) / `SystemFunctions` (`Func<Variable, WordScanner>`) / `GetInstancedBuildingBlock(IBuildingBlockInstantiation)`
    - → **`pluginVerilog.Verilog.IVerilogParserSettings`** を新設（`Verilog/` 配下＝パーサと一緒に移設される場所）。UI フリー契約には名前空間・マクロ・注釈・ルールセット・ライブラリパスのみを残す**二層構造**
    - **メンバ形状を具象クラスと完全一致**させた（名前空間は `RegisterNameSpace<T>` の具象型、テーブルは `IReadOnlyDictionary`）。これにより**呼び出し側のコードを一切変えずに**型だけ差し替えられる
    - 追加で判明した必要メンバ: `GetRuleSet(string?)`（ディレクトリ単位の `.rule.yaml` 解決）と `AnnotationKeyValueDelimiter`（`@sync:CLK_I` の区切り）
  - **実装**
    - 新規 `Verilog/IVerilogParserSettings.cs`（13 メンバ、すべて XML コメント付き）
    - `ProjectProperty` が両契約を実装。フィールドで持っているメンバ（`Macros` / `RuleSet` / `Extenral*LibraryPath` / `AnnotationKeyValueDelimiter`）と型が違うメンバ（`SystemTaskParsers` / `SystemFunctions`）は明示的実装で転送
    - パーサ側の型を差し替え: `WordScanner.ProjectProperty` / `ParsedDocument.ProjectProperty` / `NamedItem.ProjectProperty` / `InterfaceInstance.ProjectProperty` / `FunctionCall.ProjectProperty` / `BuiltinMethodCall.ProjectProperty` / `Scope.projectProperty` / `checkPortConnection` 系 5 引数 / `SyncCheck` / 各ローカル変数
  - **成果 (実測)**: `Verilog/` 配下から **`ProjectProperty` 具象型の参照が 0 件**（`IVerilogParserSettings` 経由のみ）。`ProjectProperty` という名前は残るがすべて契約型
  - **検証**: `RtlEditor2.Desktop.csproj` 0 errors / `--filter !~ParseSvTestFile` **278 合格** / `~ParseSvTestFile` **1028 合格**
  - コミット: CodeEditor2VerilogPlugin `7cfc1ce`
  - **`Verilog/` に残る plugin 依存 (実測・次の対象)**
    | 依存 | 箇所 | 性質 |
    |---|---|---|
    | `Data.IVerilogRelatedFile` | `ParsedDocument` (多数) / `WordPointer` / `WordScanner` / `CompletionContext` / `Object` / `VirtualInterface` / `CommentAnnotationItem` / `VirtualScopeNameSpace` | **`VerilogParsedDocument` / `RelativePath` / `ID` など契約外メンバを読む**。state.md の **F-2**（`ITextFile` 継承を切る大規模リファクタ）に相当し、見送り中 |
    | `Data.VerilogFile` | `RegisterNameSpace.Register` の引数 1 箇所のみ | plugin アダプタなので残置が正しい |
  - **次の判断待ち**: 283 ファイルの `SystemVerilogCore/Verilog` への `git mv` + `namespace` 一括変更に進むか。`Data.IVerilogRelatedFile` の 8 ファイルを例外扱いにすれば移設自体は可能

## 旧: 進行中タスク (Stage A〜G-4 の記録)
  - ユーザ要求: `先々pluginVerilog/VerilogをSystemVerilogCoreに移してpluginVerilogは実装の多くをSystemVerilogCoreに委譲する構造にしたい`
  - **今回の実測で判明した重要事項 (前回の state.md の記述を修正)**
    - **`SnippetBuilder` は「エディタ専用」ではなかった**: `CoreBridge/SnippetAdapter`（LSP 経路）と `Data/VerilogCommon/EditorSnippets/*`（エディタ経路）の**両方**が使う共有実装。前回の「plugin 側へ移設すべき」は誤り。ただし `Verilog/` にありながら plugin 側の `CoreBridge.SnippetTemplate` を参照していたため、**`Data/VerilogCommon/` へ移設**した (下記)
    - **`Verilog/` の `CodeEditor2` 参照は実質ゼロ**: 残る 7 ファイルの出現はすべて**コメント**と `"CodeEditor2/Assets/Icons/*.svg"` という**アイコンパス文字列**のみ。型依存は無い
    - **`ProjectProperty` の一括契約化は不可能 (実測)**: 契約に無い 3 メンバのうち `SystemTaskParsers` / `SystemFunctions` は `Func<WordScanner, NameSpace, ...>`、`GetInstancedBuildingBlock` は `IBuildingBlockInstantiation` を引数に取る。**パーサ型を引数に取るため契約アセンブリへ移せない**（移すと SystemVerilogCore が pluginVerilog に依存する）。前回「一括置換で 57 エラー」だった原因の本体がこれ
  - **完了した作業 (今回)**
    | 作業 | 内容 | コミット |
    |---|---|---|
    | `Root.cs` + building block 6 種の契約化 | `Data.VerilogFile` / `Data.IVerilogRelatedFile` 引数を `IVerilogSourceFile` へ。`file` は `File` に代入されるだけだった | `575a56c` |
    | `VerilogParser.File` の契約化 | `WeakReference<VerilogFile>` → `WeakReference<IVerilogSourceFile>`。`if (File is not Data.VerilogFile) throw` を削除 | `575a56c` |
    | `SnippetBuilder` 移設 | `Verilog/Snippets/` → `Data/VerilogCommon/`。これで `Verilog/` から `CoreBridge` 依存が消滅 | `3e3abc5` |
  - **`Verilog/` の残存 plugin 依存 (実測)**: `using pluginVerilog.Data` が 4 ファイル (`ParsedDocument` / `WordScanner` / `ModuleInstantiation` / `ProgramInstantiation` / `UdpInstantiation`)。内訳は `ProjectProperty`（契約化不可・上記）と `Data.IVerilogRelatedFile`（include 解決 / item tree で必要）
  - **次の作業候補 (優先順・実測に基づく)**
    1. `ProjectProperty` から**パーサ型を引数に取らないメンバだけ**を契約へ寄せるのは既に完了済み。残る 3 メンバは `IVerilogProjectSettings` の**外**に置く別契約（例 `IVerilogSystemTaskTable` を parser 側に定義し、`ProjectProperty` が実装）へ切り出す設計判断が必要
    2. 283 ファイルを `SystemVerilogCore/Verilog` へ `git mv` + `namespace` 一括変更（`ProjectProperty` を plugin 側に残したままでも、`using pluginVerilog.Data` の 5 ファイルだけ例外扱いにできる）
    3. `F-2`（`IVerilogRelatedFile` の `ITextFile` 継承を切る）

## 旧: 進行中タスク (Stage A〜G-4 の記録)

- **pluginVerilog/Verilog を SystemVerilogCore へ移す Stage A〜G-4 進行中** (ビルド 0 errors、テスト 278 + sv-tests 1028 合格)
  - ユーザ要求: `先々pluginVerilog/VerilogをSystemVerilogCoreに移してpluginVerilogは実装の多くをSystemVerilogCoreに委譲する構造にしたい` / `pluginVerilog.Verilog` → **`SystemVerilogCore.Verilog`** ネームスペースへ移す方針
  - **重要な現状認識 (実測)**: `CodeEditor2VerilogPlugin/Verilog/` は **283 ファイルのまま未移設**。`SystemVerilogCore/Verilog/` にあるのは 8 ファイル (`Rule` / `RuleSet` / `Macro` / `AnnotationCommands` / `RegisterNameSpace` / `WeakReferenceDictionary` / `VerilogRelatedFileReference` / `IVerilogNameSpaceFile`) のみ。**「依存の契約化」は進んだが、移設本体は未実施**
  - **確立した移設パターン (重要・3 回実証済み)**: 契約は **`ITextFile` / `ITextFile.Items` など既存メンバと衝突しない名前だけを宣言する「加算専用」**にする。plugin 側の File は `ITextFile` 継承を維持したまま契約を実装し、`SystemVerilogCore` 側の型へ処理を委譲する。`ID`→`Id` / `Items`→`ChildItems` / `CodeDocument`→`VerilogTextDocument` / `ProjectProperty`→`ProjectSettings` / `RelativePath`→`FileRelativePath` のように**別名**にする。そうしないと全呼び出し元が CS0229 (曖昧) で壊れる
  - **完了した Stage**
    | Stage | 内容 | コミット |
    |---|---|---|
    | A | `SystemVerilogCore/Verilog` の未追跡コピー (222 エラー) を削除 | (追跡変更なし) |
    | B | 誤った `using` (AI / Playwright / DynamicData) を削除 | `3e2ed48` |
    | C | `WeakReferenceDictionary` を移設 | `33986f2` / `597b114` |
    | D | `CodeDrawStyle.ColorType` → 契約 `VerilogColorType` へ **187 ファイル / 1238 箇所**を機械置換。`AutocompleteItem` の `Color` を廃止し `colorIndex` から解決 (描画時のみ色が必要と判明) | `902646e` / `d609986` |
    | F-1 | `IVerilogSourceFile` 新設 (加算専用)。具象 `Data.VerilogFile` キャスト 7 箇所を除去 | `df54f46` / `a97e26a` |
    | G-1 | `Rule` / `RuleSet` を移設 (YamlDotNet を `SystemVerilogCore` に追加) | `df44a48` / `8853ebc` |
    | G-2 | `AnnotationCommands` を移設 (全参照がプロパティ経由で型名を名指ししていなかった) | `81561ee` / `4c63240` |
    | G-3 | `RegisterNameSpace<T>` を `IVerilogNameSpaceFile` 契約経由で移設 | `20581b9` / `3606cd1` |
    | F-2 | `ParsedDocument` コンストラクタを契約で受け / `include` パスを契約経由 / `CodeDocument` を契約の `CreateSnapshot()` 経由に | 複数 |
    | G-4 (1) | `IVerilogProjectSettings` に 8 メンバ追加 (`DefinitionNameSpace` / `PackageNameSpace` / `UnitNameSpace` / `Macros` / `AnnotationCommands` / `RuleSet` / `ExtenralModuleLibraryPath` / `ExtenralPrimitiveLibraryPath`) | `33ffe58` / `9479978` |
    | G-4 (2) | `BuildingBlock.File` を `IVerilogSourceFile` に (派生 7 クラスも)。契約に `Id` 追加 | `27a0426` / `39715b2` |
    | G-4 (3) | `IVerilogItemList` 新設。`Item.ItemList` が実装、`IVerilogItem.ChildItems` 経由で parsed instance を記録 | `3e5b542` / `68267cf` / `5a03378` / `dd18513` |
  - **失敗した試み (重要・再挑戦時は注意)**: `ProjectProperty` → `ProjectSettings` の一括置換 (35 ファイル / 154 行) を試みたが **57 エラーで収束せず撤回**
    - 原因1: 一括置換ツール (`.Get(` → `.GetElement(`) が plugin 側 `RegisterNameSpace<T>` アダプタにも適用され破壊した
    - 原因2: 契約に無いメンバ (`GetRuleSet` / `GetInstancedBuildingBlock` / `VerilogParsedDocument`) を使う箇所が混在
    - 教訓: **`RegisterNameSpace<T>` は契約実装と plugin アダプタの 2 層あり、どちらを指すかでメソッドが違う**。機械置換は不可、ファイル単位で契約の不足を確認しながら進めること
  - **残る阻害要因 (実測 47 ファイル / コメント除く)**
    | 依存 | ファイル数 | 主な内容 |
    |---|---|---|
    | `ProjectProperty` | 35 | `word.ProjectProperty` 経由。契約化済みメンバなら置換可 |
    | `pluginVerilog.Data` | 21 | `Root.cs` の `Data.VerilogFile` 引数 8 / `RegisterNameSpace` アダプタ / `AutoCompleteItem` / `NameSpace` の `Data.VerilogModuleInstance` / `SnippetBuilder` の `CoreBridge.SnippetTemplate` |
    | `CodeEditor` | 2 | `WordPointer` / `ParsedDocument` (互換のみ) |
    | `CoreBridge` | 1 | `SnippetBuilder` (**エディタ専用機能なので plugin 側へ移設すべき**) |
  - **次の作業候補 (優先順)**
    1. `SnippetBuilder` を `Data/VerilogCommon/` へ移設 (エディタ専用機能)
    2. `Root.cs` の `Data.VerilogFile` 引数 8 箇所を契約型へ
    3. `ProjectProperty` 35 ファイルを **1 ファイルずつ** 契約へ (一括置換は使わない)
    4. `SystemFunctions` / `SystemTaskParsers` / `GetInstancedBuildingBlock` を契約化 (これで `ProjectProperty` 依存が消える)
    5. 283 ファイルを `SystemVerilogCore/Verilog` へ `git mv` + `namespace` 一括変更

## 旧: 進行中タスク

- **pluginVerilog/Verilog を SystemVerilogCore へ移す Stage A〜D 完了** (ビルド 0 errors、テスト 278 + sv-tests 1028 合格)
  - ユーザ要求: `先々pluginVerilog/VerilogをSystemVerilogCoreに移してpluginVerilogは実装の多くをSystemVerilogCoreに委譲する構造にしたい。検討して。` → 段階計画を提示し、`Aから実施して` / Stage D は `D-2` を選択
  - **着手前の実測 (推測ではない)**
    | 計測 | 結果 |
    |---|---|
    | `SystemVerilogCore/Verilog` | **既に存在していたが未追跡 (`?? Verilog/`)**。plugin 側の単純コピー |
    | コピーとの差分 | `Primary.cs` の `using Microsoft.Agents.AI;` / `using OpenAI.Realtime;` の 2 行のみ |
    | その状態でのビルド | **222 エラー** |
    | `CodeDrawStyle.ColorType` の参照 | **187 ファイル / 1238 箇所** |
    | `ProjectProperty` の参照 | 33 ファイル。parser が読むのは 8 メンバのみ |
    | `RuleSet` / `Rule` | `YamlDotNet` 依存 (UI フリー)。`SystemVerilogCore.csproj` はパッケージ参照ゼロ方針 |
    | `RegisterNameSpace` | `Data.IVerilogRelatedFile` / **`Data.VerilogFile`** (plugin 具象型) に依存 |
    | `WeakReferenceDictionary` | UI フリー。使用箇所は `RegisterNameSpace` の 1 箇所のみ |
  - **Stage A (未追跡コピーの削除)**: `git -C SystemVerilogCore clean -fd Verilog` で削除し、plugin 側を唯一の正とした。追跡ファイルの変更なし
  - **Stage B (誤った using の削除、`3e2ed48`)**: `Primary.cs` (`Microsoft.Agents.AI` / `OpenAI.Realtime`) / `UdpInstantiation.cs` (`OpenAI.Realtime`) / `Delay.cs` (`Microsoft.Playwright`) / `CompletionContext.cs` (`DynamicData.Aggregation`) を削除
    - **やり直し 1 件**: `Port.cs` の `using DynamicData;` は `ReplaceOrAdd` 拡張メソッドとして**実使用**されており、削除すると CS1061 で失敗 → 戻した (「残骸」と判断したのは実測不足)
  - **Stage C (`33986f2` / `597b114`)**: `WeakReferenceDictionary` を `SystemVerilogCore/Verilog` へ移設 (`namespace SystemVerilogCore.Verilog`)。
    - `RuleSet`/`Rule` はユーザ判断で **Stage F と同時**に移設 (YamlDotNet 追加は承認済み)
    - `RegisterNameSpace` は plugin 具象型依存のため移設不可 (Stage F 待ち)
  - **Stage D (D-2 選択、`902646e` / `d609986`)**: `CodeDrawStyle.ColorType` → 契約 `VerilogColorType` の一括置換 + `Color` 依存の除去
    - **D-1**: 一時 C# ツール (`_tmp_recolor`、削除済み) で **187 ファイル / 1238 箇所**を機械置換し、`using SystemVerilogCore.Documents;` を挿入
    - **D-2**: `CodeDrawStyle.ColorIndex(x)` → `(byte)x`、`Global.CodeDrawStyle.Color(x)` 引数を削除
    - **D-3 (重要)**: `AutocompleteItem` が持っていた `Color` フィールドを**廃止**。`colorIndex` から `Global.DefaultDrawStyle.ColorPallet` を引く `protected Color Color` プロパティに変更。**`Color` は `CreatePopupMenuItem` の描画でしか使われておらず `colorIndex` と二重管理だった**ため、Avalonia 依存を parser から外せた
      - パレット外の色 (スニペット行の `Plugin.ThemeColor` = オレンジ) 用に `protected Color? colorOverride` を新設し、`EditorAutoComplete/*` 8 ファイルがそれを使う
      - `ContractAutocompleteToolItem` の重複 `ColorFor` を削除 (基底に一本化)
    - **D-4**: plugin の `CodeDrawStyle.ColorType` を**契約 enum の alias** (各メンバーを `VerilogColorType.X` で初期化) に変更し、二重定義を解消
  - 検証: `RtlEditor2.Desktop.csproj` **0 errors (警告 726 → 36 に減少)** / `--filter !~ParseSvTestFile` **278 合格** / `~ParseSvTestFile` **1028 合格**
  - コミット: CodeEditor2 `902646e` / CodeEditor2VerilogPlugin `3e2ed48` `597b114` `d609986` / SystemVerilogCore `33986f2`、メイン `3a1fb54` `f996a38` `4732342`
  - **Stage F-1 完了 (`df54f46` / `a97e26a`)**: parser から具象 `Data.VerilogFile` キャストを除去
    - **着手前の実測**: `IVerilogRelatedFile` は 22 ファイル / 約 100 箇所で使われ、うち**具象型キャストは 7 箇所** (`Object` / `VirtualInterface` / `ModuleInstantiation` / `ProgramInstantiation` / `UdpInstantiation` / `CommentAnnotationItem` / `SnippetBuilder`)。すべて同型:
      `if (file is not Data.VerilogFile) return null; Data.VerilogFile source = (Data.VerilogFile)file; ... source.GetInstancedVerilogParsedDocument(key)`
    - **設計 (重要・失敗からの修正)**: 当初 `IVerilogSourceFile` を `IVerilogDocumentFile` から**継承**させたところ **CS0229 (曖昧) が 41 箇所**発生。`ITextFile` と両方が `RelativePath` / `Name` / `Project` / `ParsedDocument` を宣言するため。`state.md` の Stage 3-1 に記録済みの罠と同一だった
    - **修正**: 契約を**加算専用**に変更。`ITextFile` が持たない `GetInstancedParsedDocument(string)` **1 メンバだけ**を宣言し、継承をやめた。これで曖昧さゼロ
    - 実装: `InstanceTextFile` は自身の `ParsedDocument` を返す（インスタンス wrapper は既に 1 インスタンス分の parse 結果）、`VerilogHeaderFile` も同様（ヘッダは parameter override で instance 化されない）
    - 7 箇所を `file.GetInstancedParsedDocument(key) as ParsedDocument` に置換し、キャストを全廃
    - 検証: `RtlEditor2.Desktop.csproj` **0 errors** / `--filter !~ParseSvTestFile` **278 合格** / `~ParseSvTestFile` **1028 合格**
  - **Stage G-1 完了 (`df44a48` / `8853ebc`)**: `Rule` / `RuleSet` を `SystemVerilogCore.Verilog` へ移設
    - **着手前の実測 (移設の阻害要因)**
      | 依存 | 規模 |
      |---|---|
      | `ProjectProperty` | **100 箇所以上 / 約 30 ファイル** |
      | `Data.IVerilogRelatedFile` | 23 ファイル |
      | `RuleSet` | 8 ファイル |
      → `ProjectProperty` が最大のため、**依存の小さい型から順に移す**方針へ変更
    - `SystemVerilogCore.csproj` に **YamlDotNet 18.1.0** を追加 (ユーザ承認済み)。「UI パッケージ参照ゼロ」方針は維持 (純マネージドのみ)
    - `Verilog/Rule.cs` / `Verilog/RuleSet.cs` を新規作成し、plugin 側を削除
    - 参照側: `ProjectProperty.cs` は `using Rule = ...` / `using RuleSet = ...` の alias で既存参照を維持。`WordScanner` / `WordReference` も alias + 契約型へ。`Data/RuleFile.cs` / `Parser/RuleFileParser.cs` / `FileTypes/RuleFile.cs` は完全修飾名へ
    - テスト 2 件更新: `RuleSetTests` の `pluginVerilog.Rule*` → `SystemVerilogCore.Verilog.Rule*` / `ParserBackedAdapterTests` の `AutoCompleteItem` 4 引数 → 3 引数 (D-3 の `Color` 除去に追随)
  - **Stage G-2 完了 (`81561ee` / `4c63240`)**: `AnnotationCommandsClass` を `SystemVerilogCore.Verilog.AnnotationCommands` へ移設
    - **着手前の実測**: 使用箇所は `Verilog/` 内 3 ファイル / 13 箇所 (`DataObjectAnnotation` / `PortAnnotation` / `CommentAnnotationItem`) と `ProjectProperty` の定義のみ。**すべて `ProjectProperty.AnnotationCommands` プロパティ経由**で型名を名指ししていないため、参照側の変更は不要だった
    - plugin 側は `public class AnnotationCommandsClass : AnnotationCommands {}` の**互換 alias** として残置 (既存参照を壊さない)
    - 検証: ビルド **0 errors** / **278 合格** / sv-tests **1028 合格**
  - **Stage G-3 完了 (`20581b9` / `3606cd1`)**: `RegisterNameSpace<T>` を `SystemVerilogCore.Verilog` へ移設
    - **ユーザ指示**: `pluginVerilogでITextFile継承するFileを持ってSystemVerilogCoreのInterfaceに実装を委譲するイメージ`
    - **着手前の実測**: `Register` の実引数はすべて `Data.VerilogFile` (`this` / `file`)。`GetFile` の戻りは `Data.IVerilogRelatedFile`。内部で使うのは `file.VerilogParsedDocument.Root.NamedElements[name]` の**1 操作だけ**だった
    - **設計**: 契約 `IVerilogNameSpaceFile` を新設し、**`ITextFile` が持たない `FindRootNamedElement(string)` 1 メンバだけ**を宣言 (F-1 と同じ「加算専用」方式。`ITextFile` と衝突する `ID` / `RelativePath` / `Name` / `Project` / `ParsedDocument` は再宣言しない → CS0229 を回避)
      - `Data.VerilogFile` が `IVerilogNameSpaceFile` を実装し、自身の `VerilogParsedDocument.Root.NamedElements` に委譲。**`ITextFile` 継承は維持**
      - `SystemVerilogCore.Verilog.RegisterNameSpace<T>` は `WeakReferenceDictionary<string, IVerilogNameSpaceFile>` で弱参照を保持
      - plugin 側 `RegisterNameSpace<T>` は**薄いアダプタ**に ( `Register` で `as IVerilogNameSpaceFile` / `GetFile` で `as Data.IVerilogRelatedFile` )。既存呼び出し 9 箇所は無変更
    - 検証: `RtlEditor2.Desktop.csproj` **0 errors** / **278 合格** / sv-tests **1028 合格**
  - **残り (未着手)**
    | Stage | 内容 | 阻害要因 |
    |---|---|---|
    | **G-4** | `ProjectProperty` の契約化 (`IVerilogProjectSettings` 拡張) | **100 箇所以上**。`DefinitionNameSpace` / `PackageNameSpace` / `UnitNameSpace` / `Macros` / `SystemTaskParsers` / `SystemFunctions` / `GetInstancedBuildingBlock` |
    | **G-5** | `Verilog/` 本体の移設 + `namespace SystemVerilogCore.Verilog` | 220 ファイル |
    | **F-2** | `IVerilogRelatedFile` の `ITextFile` 継承を切る（6 クラスの基底設計解体） | **大** (見送り中) |
    | **H** | LSP が plugin を参照しない構成へ | 中 |
  - **ユーザ方針 (確定)**: `pluginVerilog.Verilog` → **`SystemVerilogCore.Verilog`** ネームスペースへ移していく
  - **確立した移設パターン (重要)**: 契約は **`ITextFile` が持たないメンバだけを宣言する「加算専用」**にする。plugin 側の File は `ITextFile` 継承を維持したまま契約を実装し、`SystemVerilogCore` 側の型へ処理を委譲する。これで CS0229 を踏まずに済む (F-1 / G-3 で実証)
  - メモ: `M SystemVerilogCore` (サブモジュール pointer `186b843` → `a3b64a1`) は**着手前から存在**するずれで本タスク由来ではない

## 旧: 進行中タスク

- **VS Code の autoConnect で既存の bit 選択 (`AAA[2:1]`) が消える → 修正完了** (ビルド 0 errors、テスト 278 + sv-tests 1028 合格)
  - ユーザ報告: `autoconnetで接続したときに既存接続中のbit選択(AAA[2:1])のようなもののbit選択が消えます`
  - **実測 (推測ではない)**: サーバー側は正しかった。`rtl/autoConnect` の `currentConnection` は **`AAA[2:1]` を正しく返していた**
    | 計測 | 結果 |
    |---|---|
    | `currentConnection` | **`AAA[2:1]`** (bit 選択を含む) |
    | `candidates` | `AAA` (候補は**信号名のみ**で bit 選択を表現できない) |
    | デスクトップ版 | **正常**。`ConnectionItem.target` を元の式 (`expression.GetLabel()`) で初期化し、`Accept()` を押さない限りそのまま `Complete()` で書き戻す |
    | VS Code 版 | **`acceptRow` が `results[port] = candidates[0]` で上書き** → `AAA` になり bit 選択が消える |
  - **根本原因**: 候補は「モジュール内の信号名」なので `AAA[2:1]` を表現できない。`IsSettled` は「既存接続 == 候補[0]」でしか true にならず、`AAA[2:1] != AAA` のため未確定扱いになり、Accept で候補に置き換わっていた
  - 修正1 (`CoreBridge/AutoConnectModel.cs`): `AutoConnectPort.KeepsExistingConnection` を新設。「既存接続が候補で再現できない (式 / bit 選択 / 該当信号なし)」ことをサーバーが明示する
  - 修正2 (`CoreBridge/AutoConnectAdapter.cs`): `IsExpressionConnection(current, candidates)` を新設。候補のどれとも一致しない既存接続は **保持対象**とする
  - 修正3 (`SystemVerilogLanguageServer/Server/LspHandler.AutoConnect.cs`): DTO に `keepsExistingConnection` を追加して転送
  - 修正4 (`RtlEditorVscodeExtension/autoConnectView.js`): `acceptRow` が `keepsExistingConnection` の行では **`currentConnection` をそのまま保持**するよう変更。表示も `(kept as written)` を出し、候補の矢印を出さない (適用されない候補を暗示しない)
  - 回帰テスト新設 3 件 (`AutoConnectTests`):
    - `AutoConnect_KeepsBitSelectOfAnExistingConnection` — `currentConnection` が `AAA[2:1]` で `keepsExistingConnection` が true
    - `AutoConnect_PlainSignalConnection_IsNotMarkedAsKept` — 素の信号接続は false (候補で置換してよい)
    - `AutoConnectApply_KeepsBitSelectWhenTheRowIsKept` — そのまま適用すると生成テキストに `AAA[2:1]` が残る
  - 検証: `RtlEditor2.Desktop.csproj` **0 errors** / `--filter !~ParseSvTestFile` **278 合格 (+3)** / `~ParseSvTestFile` **1028 合格**
  - コミット: CodeEditor2VerilogPlugin `6af440d` / SystemVerilogLanguageServer `c893e15` / RtlEditorVscodeExtension `a420b63`、メイン `863e680` (tests)
  - **実機確認が必要**: サーバーと拡張の両方を更新する必要がある (`update-server.bat` + Reload Window)。`AAA[2:1]` で接続したインスタンスで Auto Connect を開き、Accept しても `.d(AAA[2:1])` のままであることを確認
=======

- **`wor` を multiple drive するとエラーになる → 修正完了** (ビルド 0 errors、テスト 275 + sv-tests 1028 合格)
  - ユーザ報告: `wor をmultiple driveしたときにエラー扱いになるのを修正して。worの場合はエラーにしない。`
  - **根本原因 (`checkContinuousAssignmentConflict` が net 種別を見ていなかった)**: 多重駆動チェックは `DataObject` 単位で重なりを見るだけで、**その net が wired-logic かどうかを判定していなかった**
    - `Net.NetTypeEnum` には `Wor` / `Wand` / `Trior` / `Triand` が既にあり、`parseNetType` も正しく設定していた (パースは正常)
    - しかし `Items/ContinuousAssign.cs` の `checkContinuousAssignmentConflict` は `isContinuousAssignmentOverlapped` が true なら**無条件に `AddError`** していた
    - `wor` / `wand` / `trior` / `triand` は**複数ドライバを wired 関数 (OR / AND) で解決するための net 種別**なので、複数の連続代入は仕様どおり (IEEE 1364-2005 4.4.2 / IEEE 1800-2017 6.6.7)。単一ドライバ制約 (6.5) は `wire` / `tri` などにのみ掛かる
  - 修正 (`Verilog/Items/ContinuousAssign.cs`): `IsWiredLogicNet(DataObject)` を新設し、重なり検出時の `AddError` を **wired-logic net では出さない**ように変更
    - 対象は `Wor` / `Wand` / `Trior` / `Triand` の 4 種
    - **`supply0` / `supply1` は除外** (定数ドライバであって wired logic ではない)
    - `dataObject.ContinuousAssigned = true` は従来どおり設定 (以降の判定・undriven 判定に必要)
  - 回帰テスト新設 3 件 (`AssignmentCheckTests`):
    - `Wor_DrivenByMultipleAssigns_IsNotReported`
    - `WiredLogicNets_DrivenByMultipleAssigns_AreNotReported` (`wor` / `wand` / `trior` / `triand` の 4 種をループ)
    - `Wire_DrivenByMultipleAssigns_IsStillReported` (**`wire` は引き続きエラー**であることの確認)
    - **修正を入れる前は 2 件が `[Error] 'w' has multiple continuous assignments` で失敗**することを実測
  - 検証: `RtlEditor2.Desktop.csproj` **0 errors** / `--filter !~ParseSvTestFile` **275 合格 (+3)** / `~ParseSvTestFile` **1028 合格**
  - コミット: CodeEditor2VerilogPlugin `ef45065`、メイン `4c4bd63` (tests)
  - メモ: `wor` は `unused` notice が別途出るが、これは「一度も読まれていない」ことによる妥当な notice で本件とは無関係
=======

- **`always_comb` で駆動した変数が `undriven` 扱いになる → 修正完了** (ビルド 0 errors、テスト 272 + sv-tests 1028 合格)
  - ユーザ報告: `always_combによる駆動をおこなったlogicがnot driven扱いになります`
  - **根本原因 (`AssertAssigned()` が `clockDomains != null` の内側にあった)**: `undriven` は `DataObject.AssignedMap` が埋まっているかで判定される。その map を埋める唯一の呼び出しが `AssertAssigned()` で、**代入経路ごとに置かれ方が違っていた**
    | 代入経路 | 修正前 | 結果 |
    |---|---|---|
    | `NonBlockingAssignment` (`<=`) | `clockDomains != null` の内側でのみ `AssertAssigned()` | `always @(posedge clk)` は可、**`always_comb` / `always_latch` / `initial` は不可** |
    | `BlockingAssignment` (`=`) | **`AssertAssigned()` を一切呼んでいない** (`markProceduralAssignment` は競合検出のみ) | **全経路で不可** |
    - `clockDomains` リストを生成するのは `EventControl` だけ (`ProceduralTimingControlStatement` が `new List<string>()` して渡す)。`always_comb` / `always_latch` は sensitivity list を持たないため `AlwaysConstruct` から `clockDomains = null` で渡され、`AssertAssigned()` に到達しなかった
    - つまり「`always @(...)` で駆動した変数だけが driven と認識され、`always_comb` で駆動した変数は全部 undriven」という症状
  - 修正1 (`Verilog/Statements/NonBlockingAssignment.cs`): `AssertAssigned()` を `clockDomains` の分岐から**外へ出し**、`!word.Prototype && word.CompletionContext == null` で呼ぶように変更。`addEnclosingClockDomains`（sync 検査用）だけが `clockDomains != null` の内側に残る
  - 修正2 (`Verilog/Statements/BlockingAssignment.cs`): `markProceduralAssignment` で **`lExpression.AssertAssigned()` を呼ぶ**ように追加。これまで競合検出 (`checkProceduralAssignmentConflict`) しかしておらず、blocking 代入は一度も map を埋めていなかった
  - 回帰テスト新設 4 件 (`AssignmentCheckTests`):
    - `AlwaysComb_DrivenVariable_IsNotReportedAsUndriven` (blocking)
    - `AlwaysComb_NonBlockingDrivenVariable_IsNotReportedAsUndriven` (`<=`)
    - `AlwaysLatch_DrivenVariable_IsNotReportedAsUndriven`
    - `AlwaysCombAndInitial_DrivenVariables_AreNotReportedAsUndriven`
    - **修正を stash で戻すと 3 件が `Expected: 0 / Actual: 1〜2` で失敗**することを実証
    - 注意: `undriven` のメッセージ本文は **`undriven` の 1 語だけ**（変数名は notice の付く参照が持つ）ため、テストは `CountUndriven(...)` で**件数**を見る形にした。最初 `HasContaining(messages, "Notice", "'a'")` と書いて誤って合格していた
  - 検証: `RtlEditor2.Desktop.csproj` **0 errors** / `--filter !~ParseSvTestFile` **272 合格 (+4)** / `~ParseSvTestFile` **1028 合格**
  - コミット: CodeEditor2VerilogPlugin `6e69427`、メイン `12c9d5d` (tests)
  - **作業中に発見した環境問題 (重要)**: 作業中に**外部操作でサブモジュール 5 つが古いコミット / `main` ブランチへ切り替えられ**、ビルドが 182 エラーになった
    | サブモジュール | 切り替わった先 | 復元先 |
    |---|---|---|
    | メインリポジトリ | `main` (2f08346) | `vscode` (34aa8ea) |
    | `CodeEditor2VerilogPlugin` | `main` (f0ffe70) | `vscode` (a3b5011) |
    | `CodeEditor2` | `main` (f8392dc) | `c7e8d26` |
    | `SystemVerilogCore` | `3566e1f` | `186b843` |
    | `SystemVerilogLanguageServer` | `main` (64fbe9c) | `2003b18` |
    | `RtlEditorVscodeExtension` | `main` (1e3868b) | `d2ba1b1` |
    - **`git checkout` ではなく `reflog` を見て復元**した (branch に載っていない detached HEAD のコミットがあるため)。`HoverGrammarTests` の 2 件失敗もこの切り替えが原因で、復元後に解消
=======

- **`CodeDocument` 依存を契約へ — CodeEditor2 分離 Stage 16d** (ビルド 0 errors、テスト 268 + sv-tests 1028 合格)
  - ユーザ要求: `A` (Stage 16c で提示した案A = 色・折りたたみの契約化) を選択
  - **着手前の実測**: 案A の対象は「色・折りたたみ」ではなく **`pluginVerilog.CodeEditor.CodeDocument`** そのものだった
    | 計測 | 結果 |
    |---|---|
    | `Verilog/` の `CodeEditor.CodeDocument` 参照 | **9 ファイル / 21 箇所** |
    | 内訳 | **一時バッファ生成 5** / 型宣言 8 / 互換コンストラクタ 4 / 死んだコード 2 / その他 2 |
    | `CopyColorMarkFrom` の呼び出し元 | **Data 層のみ** (`VerilogFile` / `VerilogModuleInstance` / `InterfaceInstance` / `VerilogHeaderInstance`) = **`Verilog/` の外** |
    | `Verilog/` が実際に要る `CodeDocument` メンバ | `CreateString` / `GetCharAt` / `Length` / `GetLineAt` / `GetLineStartIndex` / **`GetLineLength`** / `GetWord` の 7 つ。色・折りたたみは契約 `IVerilogTextDocument` が既にカバー |
  - **発見**: `CopyColorMarkFrom` は `Verilog/` から呼ばれていなかったため、**色テーブルの所有権を移す必要はなかった**。必要なのは「一時バッファを editor 型で作らないこと」だけだった (当初の案A の想定より小さい)
  - 修正1 (`SystemVerilogCore/Documents/IVerilogTextDocument.cs`): **`GetLineLength(int line)` を契約に追加** (0-based、行末記号を除く)。これが唯一の契約の穴だった
  - 修正2 (`CodeEditor2/CodeEditor/CodeDocument.cs`): 契約の明示的実装として `GetLineLength` を追加
  - 修正3 (**`SystemVerilogCore/Documents/PlainTextDocument.cs` 新規**): 文字列ベースの契約専用文書。色・マーク・折りたたみの書き込みは **no-op** (これらのバッファは表示されず即捨てられる)。行頭索引は遅延構築 + キャッシュ
  - 修正4 (`Verilog/ParsedDocument.cs`): 保持する文書を **`IVerilogTextDocument VerilogDocument`** に変更し、`CodeDocument` は `VerilogDocument as CodeDocument` を返す**互換ビュー**に (Data 層の `CopyColorMarkFrom` 用)。未使用の `getCodeDocument` を削除
  - 修正5 (`Verilog/WordPointer.cs` / `WordScanner.cs`): `ConcreteDocument` と `concreteDocument` 引数を **`IVerilogTextDocument`** に。契約専用のコンストラクタ 3 種を追加 (editor 型版は互換のため残置)
  - 修正6 (**一時バッファ生成 5 箇所を `PlainTextDocument` に置換**): `CompletionContext` (部分parse) / `ParsedDocument` ×2 (hint 行・要素) / `WordScanner` ×2 (マクロ展開)
  - 修正7 (`WordReference.Document` / `IndexReference.Document` / `Enum.getExpressionSourceText` / `SnippetBuilder.GetIndent` / `Expression.Create` / `CompletionContext`) を契約型に。重複していた `ContractDocument` は `Document` の別名に整理
  - **実測 (成果)**
    | 計測 | 着手前 | 現在 |
    |---|---|---|
    | `Verilog/` の `CodeEditor.CodeDocument` 参照 | 21 | **3** (いずれも editor 側から呼ぶ**互換コンストラクタの引数**) |
    | プラグインの警告 | 754 | **568** |
  - 検証: `RtlEditor2.Desktop.csproj` **0 errors** / `--filter !~ParseSvTestFile` **268 合格** / `~ParseSvTestFile` **1028 合格**
  - コミット: SystemVerilogCore `186b843` / CodeEditor2 `c7e8d26` / CodeEditor2VerilogPlugin `70edcb9` `584d0ae` `a3b5011`、メイン `9f1839a` `1eb1c3d` `c582264`
  - **残る 3 箇所の性質**: `WordPointer(CodeEditor.CodeDocument, ...)` / `WordScanner(CodeEditor.CodeDocument, ...)` ×2 は **editor 側の呼び出し口**。parser 内部はすべて契約版を使う。消すには editor 側の呼び出し元 (Data 層 / ParseEngine) を契約版へ移す必要がある
  - Next: エディタ / VS Code で (1) マクロ展開 (`define` / 引数付き) が従来どおり動くこと (2) autocomplete の部分parse が従来どおり候補を出すこと (3) hover hint が従来どおり出ること (4) 色付け・折りたたみが従来どおりであること を確認。**一時バッファを `PlainTextDocument` に変えたため、色付けは「元の文書」に書かれる点が従来と同じか要確認**
=======

- **`Verilog/` から editor 型参照を全消し — CodeEditor2 分離 Stage 16c** (ビルド 0 errors、テスト 268 + sv-tests 1028 合格)
  - ユーザ要求: `つづけて` (Stage 16b の続き)
  - **着手前の実測 (`git grep -n "CodeEditor2" -- Verilog/`)**: 実参照は **2 箇所だけ**、残りはアイコンパス文字列と経緯コメントだった
    | 箇所 | 内容 | 判定 |
    |---|---|---|
    | `Verilog/HierarchyConnection.cs` L145 | `getParentModuleInstance(CodeEditor2.Data.File)` | **宣言のみ・呼び出し元ゼロの死んだコード** |
    | `Verilog/WordScanner.cs` L2085 | `ProjectInterop.AsEditorProject(...)` → `VerilogHeaderInstance.Create` へ | include 解決の実経路 |
  - 修正1 (`Verilog/HierarchyConnection.cs`): 呼び出し元ゼロの `getParentModuleInstance` を**削除**。editor 型を運ぶだけで消費者のいないコードは依存だけを残すため、型を契約に変えるのではなく消した
  - 修正2 (`Data/VerilogHeaderInstance.cs`): `IVerilogProject`（契約）を受ける `Create` オーバーロードを新設し、その中で `ProjectInterop.AsEditorProject` により editor 型へ絞る（**ダウンキャストをデータ層に集約**）。既存の editor 型オーバーロードはそのまま
  - 修正3 (`Verilog/WordScanner.cs`): `wordPointer.ParsedDocument.Project`（契約）をそのまま渡すよう変更。`CodeEditor2.Data.Project` のローカル変数と `ProjectInterop` 呼び出しを削除
  - **実測 (成果)**: `git grep -n "CodeEditor2" -- Verilog/` の結果、**実参照 0 件**。残るのは
    - `"CodeEditor2/Assets/Icons/*.svg"` という**アイコンパス文字列**（アセット参照であって型依存ではない）
    - `// ... CodeEditor2.Data.Project ...` 等の**経緯コメント**
  - 検証: `RtlEditor2.Desktop.csproj` **0 errors** / `--filter !~ParseSvTestFile` **268 合格** / `~ParseSvTestFile` **1028 合格**
  - コミット: CodeEditor2VerilogPlugin `8464bfa`、メイン `a5bafcd` (submodule pointer)
  - **次に残る依存 (実測: 型依存ではなくインターフェース継承経由)**
    | 依存 | 実態 | 解消の見込み |
    |---|---|---|
    | `Data.IVerilogRelatedFile : CodeEditor2.Data.ITextFile` | `Verilog/` が**25 ファイル**で `IVerilogRelatedFile` を使う。型としては plugin 自身の型だが、基底が `ITextFile` なので推移的に Avalonia へ到達する | `ITextFile` 継承を切る大規模リファクタが必要 |
    | そのうち `Verilog/` が実際に読む `ITextFile` メンバ | `CodeDocument` / `Project` / `RelativePath` / `ID` / `Parent` / `Name` の **6 つだけ** | 契約に 6 つ載せれば切れる見込み |
  - **判断**: この 6 メンバを契約化する作業は `VerilogFile` / `VerilogModuleInstance` / `InterfaceInstance` / `ImportedPackage` / `VerilogHeaderFile` / `VerilogHeaderInstance` の**基底クラス設計**（`TextFile` 継承の解体）に踏み込むため、独立した Stage として切り出すのが安全。今回の Stage 16b/16c で **`Verilog/` の「型としての editor 依存」は完了**
=======

- **`DocumentParser` 中継による `ParseMode` 依存の解消 — CodeEditor2 分離 Stage 16b** (ビルド 0 errors、テスト 268 + sv-tests 1028 合格)
  - ユーザ要求: `pluginVerilog/Verilog以下をAvalonia/CodeEditorと分離したい。DocumentParserからParserの間を中継させることで、ParseModeの問題は回避できるのでは？`
  - **回答 (実測に基づく)**: **回避できる**。`Verilog/` が `DocumentParser` を**型として使っていたのは 2 箇所だけ**で、しかも触っていたのは `CreateDocumentParser` / `ParseAsync` / `ParsedDocument` の 3 メンバだけだった
    | 計測 | 結果 |
    |---|---|
    | `Verilog/` の `DocumentParser` 型参照 | **2 箇所のみ** (`Items/ModuleInstantiation.cs` L449 / `Items/CommentAnnotationItem.cs` L338)。`ParsedDocument.cs` はコメントアウト行 + `using` 行のみ |
    | 2 箇所が使うメンバ | `CreateDocumentParser` → `ParseAsync()` → `ParsedDocument` の 3 つだけ |
    | レシーバの型 | `Data.VerilogFile` / `Data.VerilogModuleInstance` (plugin 自身の型) |
    | `DocumentParser.ParseModeEnum` の実体 | 「using-alias」ではなく**値をコピーした別 enum**。だから `ToVerilogParseMode()` 変換関数が必要だった |
  - 修正1 (`SystemVerilogCore/Parsing/IVerilogDocumentParser.cs` 新規): UI フリーのパーサ契約 (`ParseMode` / `ParsedDocument` / `ParseAsync` ×2)。**契約 enum `VerilogParseMode` を使う**ので editor の別名 enum を名指ししなくて済む
  - 修正2 (`CodeEditor2/CodeEditor/Parser/DocumentParser.cs`): 契約を実装。`ParseMode` プロパティは editor の `ParseModeEnum` のまま残し、契約側は**明示的実装**で `ToVerilogParseMode(ParseMode)` を返す → editor の呼び出し 20 箇所を**無変更**に保った
  - 修正3 (`CodeEditor2/Data/TextFile.cs`): `AcceptVerilogParsedDocumentAsync(IVerilogDocumentParser)` を新設。**契約 → editor 型のダウンキャストをデータ層に集約** (parser は editor 型を名指ししない)
  - 修正4 (`Data/IVerilogRelatedFile.cs`): `CreateVerilogDocumentParser(VerilogParseMode, token)` と `AcceptVerilogParsedDocumentAsync(...)` を追加
  - 修正5 (実装 6 クラス): `VerilogFile` / `VerilogModuleInstance` / `InterfaceInstance` / `ImportedPackage` は editor 版へ委譲。`VerilogHeaderFile` / `VerilogHeaderInstance` は「EditParse のみ親ファイル経由」の既存規則を維持。`InstanceTextFile` に基底フォールバック
  - 修正6 (`Verilog/` の 2 箇所): `CreateDocumentParser` → `CreateVerilogDocumentParser`、`AcceptParsedDocumentAsync` → `AcceptVerilogParsedDocumentAsync` に差し替え。`Verilog/ParsedDocument.cs` の未使用 `using CodeEditor2.CodeEditor.Parser;` を削除
  - **実測 (成果)**: `Verilog/` 配下の `CodeEditor2.CodeEditor.Parser` / `DocumentParser.ParseModeEnum` / `CreateDocumentParser` の**実参照が 0 件** (残るのは経緯コメントのみ)。プラグインの警告が **754 → 560** に減少
  - 検証: `RtlEditor2.Desktop.csproj` **0 errors** / `--filter !~ParseSvTestFile` **268 合格** / `~ParseSvTestFile` **1028 合格**
  - コミット: SystemVerilogCore `6b5bc77` / CodeEditor2 `88d04d7` / CodeEditor2VerilogPlugin `718ae2a`、メイン `421633c` (submodule pointer)
  - **中継で消えるもの / 消えないもの (実測)**
    | 依存 | 中継で消えるか |
    |---|---|
    | `DocumentParser` / `ParseModeEnum` (型参照) | **消えた** (本 Stage) |
    | `CodeEditor2.Data.ITextFile` 継承 (`RelativePath` / `ID` / `Project` / `Items` / `CodeDocument`) | **消えない** (25 ファイル) |
    | `CodeEditor.CodeDocument` (`ConcreteDocument` 等) | **消えない** |
    | `PopupItem` / `ToolItem` / `SnippetBuilder` の `Data.VerilogFile` | **消えない** |
  - Next: エディタ / VS Code で (1) parameter override 付き instance をクリックしたとき override が反映されること (2) `// @scope` の即時解決が従来どおり動くこと (3) 階層 parse が末端まで走ること を確認
  - メモ: `CodeEditor2` / `SystemVerilogCore` サブモジュールは**元から detached HEAD** (過去 Stage のコミットが branch 未到達)。今回も同じ状態でコミットしており、ブランチへの取り込みは別途必要
=======

- **`IParsedDocumentMessagesProvider` を契約へ移設 — CodeEditor2 分離 Stage 16a** (ビルド 0 errors、テスト 268 + sv-tests 1028 合格)
  - ユーザ要求: `進めて` (Stage 15 で示した残り 3 種の解消の 1 つ目)
  - **着手前の実測**: 中身は `IReadOnlyList<object> Messages` の **1 メンバーだけ**で、要素型が `object` なのは「各プラグインが自前のメッセージ型を持ち、ホストは行ビルダー (`MessageNodeFactory`) に渡すだけ」という設計。**完全に UI フリー**
  - 修正1 (`SystemVerilogCore/Parsing/IParsedDocumentMessagesProvider.cs` 新規): 同一定義を契約アセンブリへ
  - 修正2 (`CodeEditor2/CodeEditor/IParsedDocumentMessagesProvider.cs`): **削除** (Stage 14 の `IParsedDocument` と同じく、別名では代入できないため)
  - 修正3: 参照 2 箇所を契約型に置換 — `Views/InfoView.axaml.cs` (パターンマッチ) / `Verilog/ParsedDocument.cs` (実装宣言 + 明示的実装)
  - **実測 (成果)**: `Verilog/ParsedDocument.cs` の `CodeEditor2` 依存が **`DocumentParser` のみ**に。`IParsedDocumentMessagesProvider` のための editor 参照が消えた
  - 検証: `CodeEditor2` / `CodeEditor2VerilogPlugin` / `SystemVerilogLanguageServer` / `Tests` / `RtlEditor2.Desktop` すべて **0 errors** / `--filter !~ParseSvTestFile` **268 合格** / `~ParseSvTestFile` **1028 合格**
  - **残り 2 種 (未着手)**
    | 依存 | 箇所 | 解消方法 | 難易度 |
    |---|---|---|---|
    | `DocumentParser.ParseModeEnum` | editor 18 / plugin 20 | `CreateDocumentParser` の引数を契約 enum に変える (**`override` シグネチャも同時に変わる**ため一括置換が必要) | 小〜中 |
    | `CodeEditor2.Data.Project` | include 1 箇所 | `IncludeFiles` の型を契約に。ただし editor 側が `ID` / `VerilogParsedDocument` / `Items` / `Dispose` を読むため**契約に 4 つ載せる**必要がある | 中 |
