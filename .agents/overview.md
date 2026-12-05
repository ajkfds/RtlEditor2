# RtlEditor2

A lightweight, modular Integrated Development Environment (IDE) for RTL design, built with **Avalonia UI**.

> **Beta Version Notice**: This project is currently in the early prototype stage.

## 設計方針 (確定・全作業の前提)

> データ保持の基盤は **SystemVerilogCore** に持たせる。`SystemVerilogCore.VerilogItem` が
> 全ての VerilogFile / Instance 類を Tree 状に保持する。**Updater も SystemVerilogCore 内**に持つ。
> これらのデータへのアクセスは**スレッドフリー**に行えるようにする。
>
> ここへのアクセスは **SystemVerilogLanguageServer からのアクセスをベースに設計**する。
> SystemVerilogLanguageServer は**自前でデータ保持せず**、SystemVerilogCore から取得する。
>
> RtlEditor 側からのアクセスは**専用のアクセス経路をもたせず**、SystemVerilogLanguageServer からの
> アクセスに準じる。よってこちらの実装は**後回し**とする。
> RtlEditor は内部実装として `Data.Item` と `NavigateNode` を持ち、SystemVerilogCore と
> **二重になる箇所は残る**が、内部機構は SystemVerilogCore に**委譲**し、
> SystemVerilogCore の内容を**反映する機構にとどめる**。

### 層と責務

| 層 | 責務 | 禁止事項 |
|---|---|---|
| **SystemVerilogCore** | データ (item ツリー)・更新規則 (`VerilogTreeBuilder`)・適用 (`VerilogTreeUpdater`)・ノード生成 (`VerilogItemFactory`)。**UI フリー** | Avalonia / CodeEditor2 を参照しない |
| **SystemVerilogLanguageServer** | **基準実装**。SystemVerilogCore から取得して LSP に変換するだけ | **自前でデータ保持しない** |
| **pluginVerilog** | エディタ側の**アクセス実装**。LSP と同じ経路で SystemVerilogCore に接続する | **専用アクセス経路を作らない**・規則を再実装しない |
| **RtlEditor (CodeEditor2)** | 表示のみ。内部に `Data.Item` / `NavigateNode` を持つが、機構は `pluginVerilog` 経由で委譲 | 上記の二重実装を増やさない |

**RtlEditor は SystemVerilogLanguageServer を介さない。** 両者は独立したホストで、
それぞれが `pluginVerilog` / LSP アダプタを通して **同じ SystemVerilogCore の契約**に接続する。
基準となるのは LSP 側のアクセス形であり、エディタ側はそれに**準じる**（専用経路を作らない）。

### スレッドフリー性

- ツリーと parse 結果は**複数スレッドから参照・更新**できること (UI スレッドを要求しない)。
- 変更は**通知のみ** (`VerilogItem.PresentationChanged`)。**どう反映するかは購読側の責務**。
- データ層から `Dispatcher` / UI 型を参照しない。反映は購読側 (エディタ = `NavigatePanelNode`、
  LSP = `LspHandler` の `rtl/hierarchyInvalidated` push) が行う。

### アクセス経路 (LSP を基準に決める)

2 つのホストが**並列**に、同じ契約へ接続する。**RtlEditor は LSP を介さない**。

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
| **pluginVerilog → SystemVerilogCore** | 基準に**準じる**。同じ契約・同じ規則を使い、専用経路を作らない |
| **RtlEditor → pluginVerilog** | 表示のみ。`Data.Item` / `NavigateNode` は内部実装として残るが、機構は委譲し内容を反映するだけ |

**新機能は LSP のアクセス形を先に決める**。エディタ都合の API を先に作らない。
詳細な違反箇所と段階計画は `memory/state.md` の「設計方針 (確定・遵守)」を参照。

## Key Features

- **Hierarchy Awareness**: Built-in Verilog/SystemVerilog parser that understands `parameter` and `generate` blocks.
- **Tree Navigation**: Visualize and navigate through complex module instance hierarchies.
- **Intelligent Completion**: Context-aware code completion based on the parsed RTL structure.
- **Cross-Platform**: Powered by Avalonia UI, supporting both **Linux** and **Windows**.
- **Modular Architecture**: Highly customizable through a plugin-based system.

## Language Support

- **Verilog (IEEE 1364)**: Core features fully supported.
- **SystemVerilog (IEEE 1800)**: Partial support (Active development in progress).

## Project Structure

```
RtlEditor2/                                # Main repository (git add/commit here)
├── RtlEditor2.Desktop/                    # Main desktop application
├── AjkAvaloniaLibs/                        # Utility library (submodule)
├── AjkLibs/                                # Utility library (submodule)
├── AvaloniaEdit/                           # Text editor control (submodule)
├── CodeEditor2/                            # Core editor component (submodule)
│   └── CodeEditor2/CodeEditor2/           # CodeDocument, Parser, Views, etc.
├── CodeEditor2Plugin/                      # Base plugin interface (submodule)
├── CodeEditor2VerilogPlugin/               # Verilog/SystemVerilog language support (submodule)
├── CodeEditor2AiPlugin/                    # AI integration plugin (submodule)
├── CodeEditor2AiAssistant/                 # AI Assistant (submodule)
├── CodeEditor2DrawIoPlugin/                # Draw.io diagram support (submodule)
├── CodeEditor2IcarusVerilogPlugin/         # Icarus Verilog simulation integration (submodule)
├── CodeEditor2LiveMarkdownPlugin/          # Live Markdown support (submodule)
├── CodeEditor2MarkdownPlugin/              # Markdown support (submodule)
├── CodeEditor2VivadoPlugin/                # Xilinx Vivado integration (submodule)
├── ajkCefGlue/                             # CEF support (submodule)
├── SystemVerilogCore/                      # UI-free data / rules / parser (submodule)
├── SystemVerilogLanguageServer/            # LSP server (submodule)
├── SystemVerilogLanguageServerWrapper/     # Configures + extends the server (submodule)
├── RtlEditorVscodeExtension/               # VS Code extension (submodule)
└── TemplateEngineHost/                     # Template engine
```

> The VS Code extension spawns **`SystemVerilogLanguageServerWrapper`**, which
> runs the language server in-process after applying `wrapper.settings.yaml`.
> The LSP protocol is unchanged; see `SystemVerilogLanguageServerWrapper/README.md`
> and `memory/wrapper_architecture.md`.

### サブモジュール一覧

| サブモジュール | URL | 用途 |
|---------------|-----|------|
| `CodeEditor2` | git@github.com:ajkfds/CodeEditor2.git | コアエディタコンポーネント |
| `CodeEditor2Plugin` | git@github.com:ajkfds/CodeEditor2Plugin.git | ベースプラグインインターフェース |
| `CodeEditor2VerilogPlugin` | git@github.com:ajkfds/CodeEditor2VerilogPlugin.git | Verilog/SystemVerilog言語サポート |
| `CodeEditor2AiPlugin` | git@github.com:ajkfds/CodeEditor2AiPlugin.git | AI統合プラグイン |
| `CodeEditor2AiAssistant` | git@github.com:ajkfds/CodeEditor2AiAssistant.git | AIアシスタント |
| `CodeEditor2MarkdownPlugin` | git@github.com:ajkfds/CodeEditor2MarkdownPlugin.git | Markdownサポート |
| `CodeEditor2LiveMarkdownPlugin` | git@github.com:ajkfds/CodeEditor2LiveMarkdownPlugin.git | ライブMarkdownサポート |
| `CodeEditor2DrawIoPlugin` | git@github.com:ajkfds/CodeEditor2DrawIoPlugin.git | Draw.io図形サポート |
| `CodeEditor2IcarusVerilogPlugin` | git@github.com:ajkfds/CodeEditor2IcarusVerilogPlugin.git | Icarus Verilogシミュレーション統合 |
| `CodeEditor2VivadoPlugin` | git@github.com:ajkfds/CodeEditor2VivadoPlugin.git | Xilinx Vivado統合 |
| `AjkAvaloniaLibs` | git@github.com:ajkfds/AjkAvaloniaLibs.git | Avalonia UIユーティリティライブラリ |
| `AjkLibs` | https://github.com/ajkfds/AjkLibs.git | 汎用ユーティリティライブラリ |
| `AvaloniaEdit` | git@github.com:ajkfds/AvaloniaEdit.git | テキストエディタコントロール |
| `ajkCefGlue` | git@github.com:ajkfds/ajkCefGlue.git | CEF (Chromium Embedded Framework) サポート |
| `SystemVerilogCore` | git@github.com:ajkfds/SystemVerilogCore.git | UI フリーなデータ / 規則 / パーサ |
| `SystemVerilogLanguageServer` | git@github.com:ajkfds/SystemVerilogLanguageServer.git | LSP サーバ |
| `SystemVerilogLanguageServerWrapper` | https://github.com/ajkfds/SystemVerilogLanguageServerWrapper.git | サーバの設定・メニュー拡張（拡張が起動するバイナリ） |
| `RtlEditorVscodeExtension` | https://github.com/ajkfds/RtlEditorVscodeExtension.git | VS Code 拡張 |

### コミット時の注意

**サブモジュール内のファイルを変更した場合**:
```bash
git -C <サブモジュール名>/<サブモジュール名> add <変更ファイルのパス>
git -C <サブモジュール名>/<サブモジュール名> commit -m "<メッセージ>"
```

**メインディレクトリのファイルを変更した場合**:
```bash
git add <パス>
git commit -m "<メッセージ>"
```

## build方法

ワーニングが大量にあるので、build時にはerrorのみ参照してください。

```
dotnet build -clp:ErrorsOnly
```

全体build
```
dotnet build "RtlEditor2.Desktop.csproj" -clp:ErrorsOnly
```

plugin単位のbuild
```xml
<execute_command>
<command>dotnet build CodeEditor2VerilogPlugin/CodeEditor2VerilogPlugin/CodeEditor2VerilogPlugin/CodeEditor2VerilogPlugin.sln -clp:ErrorsOnly</command>
</execute_command>
```

---

## Git Commit手順 (重要)

このプロジェクトは**サブモジュール構造**を使用している。コミット前にパスを確認すること。

### 変更のあるファイルの場所を特定

```xml
<execute_command>
<command>git status</command>
</execute_command>
```

### 出力例:
```
modified:   CodeEditor2VerilogPlugin (new commits, modified content)
```

`(new commits, modified content)`はサブモジュール内の変更を示す。

### サブモジュール内の変更をコミットする場合

**正しい方法** (`git -C` を使用):
```xml
<execute_command>
<command>git -C CodeEditor2VerilogPlugin/CodeEditor2VerilogPlugin add <変更ファイルのパス> && git -C CodeEditor2VerilogPlugin/CodeEditor2VerilogPlugin commit -m "コミットメッセージ"</command>
</execute_command>
```

**例**: PortInvertSnippet.cs をコミットする場合:
```xml
<execute_command>
<command>git -C CodeEditor2VerilogPlugin/CodeEditor2VerilogPlugin add CodeEditor2VerilogPlugin/Verilog/Snippets/PortInvertSnippet.cs && git -C CodeEditor2VerilogPlugin/CodeEditor2VerilogPlugin commit -m "Fix PortInvertSnippet..."</command>
</execute_command>
```

### よくある間違い

❌ `git add CodeEditor2VerilogPlugin/...` - メインディレクトリからサブモジュールのファイルへアクセスできない
❌ `cd CodeEditor2VerilogPlugin && git add ...` - `cd` コマンドは許可されていない
❌ `git -C CodeEditor2VerilogPlugin add CodeEditor2VerilogPlugin/...` - パスが二重になる

✅ `git -C CodeEditor2VerilogPlugin/CodeEditor2VerilogPlugin add CodeEditor2VerilogPlugin/...`

### サブモジュールの構造

```
RtlEditor2/                          # メインディレクトリ (git add/commitはここに)
└── CodeEditor2VerilogPlugin/        # サブモジュール
    └── CodeEditor2VerilogPlugin/    # 実際のコード (git -C で这里を指す)
        └── CodeEditor2VerilogPlugin/
            └── Verilog/
                └── Snippets/
                    └── PortInvertSnippet.cs
```

### ワークフロー

1. **ビルド**: エラーがないか確認
2. **git status**: 変更のあるファイルを確認
3. **サブモジュール内のファイルを変更した場合**:
   - `git -C CodeEditor2VerilogPlugin/CodeEditor2VerilogPlugin add <パス>`
   - `git -C CodeEditor2VerilogPlugin/CodeEditor2VerilogPlugin commit -m "<メッセージ>"`
4. **メインディレクトリのファイルを変更した場合**:
   - `git add <パス>`
   - `git commit -m "<メッセージ>"`



### 呼び出しフロー (現在)

```
ParseHierarchy.runParallel() [Background Task - 複数ワーカー並列実行]
    ↓
各Worker: parseTextFile() → parser.ParseAsync()
    ↓
await verilogFile.AcceptParsedDocumentAsync(parser) [Background]
    ├→ ParsedDocument設定
    ├→ await VerilogFile.updateIncludeFilesAsync() [再帰処理]
    └→ await UpdateAsync()
              ↓
        VerilogFile.UpdateAsync()
              ├→ await base.UpdateAsync()
              └→ await VerilogCommon.Updater.UpdateAsync()
                    ↓
                    // UI thread check → false (Background Taskなので)
                    // ↓ そのまま処理続行
                    await _semaphore.WaitAsync() ←── ★ Worker Aがsemaphore保持中
                          ↓
                          // → Worker B, C, D...がここでブロック!
                    Items更新処理
```

---

## License

MIT License
