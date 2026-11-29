# RtlEditor 側からの SystemVerilogCore 接続 — 詳細設計

> 対象: `pluginVerilog` が現状の `SystemVerilogCore` に実装を委譲し、
> **中継用 object だけを持つ**形へ移行する。
> 論点: 「`VerilogFile` の Item は保持し、**Instance は NavigateNode だけ**保持する」形が成立するか。

## 1. 結論 (要約)

| 質問 | 回答 |
|---|---|
| pluginVerilog が SystemVerilogCore に委譲し中継 object だけ持つ | **可能** |
| `VerilogFile` の Item を保持しつつ Instance は NavigateNode だけ保持 | **そのままでは不可**。ただし「instance を `VerilogItem` にする」形なら**可能** |

理由は 3 点で、いずれも実測に基づく (§3)。`NavigateNode` 単独では
(a) 階層探索の作業単位、(b) instance キーの計算、(c) エディタで開く対象、の 3 つが成立しない。

## 2. 現状構造 (実測)

### 2.1 ツリーの二重化

```
SystemVerilogCore.Data.VerilogItem            ← UI フリーのツリー (LSP が使用)
   ├─ VerilogItemFile      … ファイル
   ├─ VerilogInstanceItem  … instance (Item ではない)
   ├─ VerilogIncludeFile   … include
   ├─ VerilogItemProject   … ルート + IVerilogProject / IVerilogItemTree
   ├─ VerilogItemFactory   … ノード生成 (ホスト hook を受ける)
   ├─ VerilogTreeUpdater   … 適用 (LSP 用)
   └─ VerilogTreeBuilder   … 規則 (両ホスト共有)

CodeEditor2.Data.Item                         ← エディタのツリー
   ├─ File / Folder / TextFile
   └─ ItemList : IVerilogItemList

pluginVerilog.Data.*                          ← エディタの instance = Item かつ TextFile
   ├─ InstanceTextFile : TextFile, IVerilogRelatedFile, IVerilogHierarchyNode
   │    ├─ VerilogModuleInstance
   │    ├─ InterfaceInstance
   │    ├─ ImportedPackage
   │    └─ VerilogHeaderInstance (IVerilogIncludeFile も実装)
   └─ VerilogCommon.Updater  … 適用 (エディタ用、EditorTreeNodeFactory 経由)
```

### 2.2 ファイル別の責務 (実測行数は概算)

| ファイル | 役割 | 移行先候補 |
|---|---|---|
| `Data/InstanceTextFile.cs` | instance の基底。`_instanceName` / `_parameterOverrides` / `ParsedDocument` キー計算 / `SourceTextFile` | `VerilogInstanceItem` に統合 (情報は既にある) |
| `Data/VerilogModuleInstance.cs` | module instance。`Create` / `CreateArray` / `GetParentInstanciatiation` / `Module` | `VerilogItemFactory` + `VerilogInstanceItem` |
| `Data/InterfaceInstance.cs` | interface instance。`Create` / `GetParentInstanciatiation` | 同上 |
| `Data/ImportedPackage.cs` | package。`ParsedDocument` は source へ委譲 | `VerilogItem` (factory が既に生成) |
| `Data/VerilogHeaderInstance.cs` | include。`IVerilogIncludeFile` 実装 | `VerilogIncludeFile` (既にある) |
| `Data/VerilogCommon/Updater.cs` | エディタ item ツリーの適用 | **削除** (`VerilogTreeUpdater` に一本化) |
| `Data/VerilogCommon/EditorTreeNodeFactory.cs` | `IVerilogTreeNodeFactory` のエディタ実装 | `VerilogItem` → `NavigateNode` の factory に作り替え |
| `Data/EditorIncludeFileFactory.cs` | `IVerilogIncludeFileFactory` のエディタ実装 | `VerilogIncludeFileFactory` (既にある) |
| `Tool/ParseHierarchy.cs` | 階層 parse (Item ツリーを辿る) | `VerilogItem` ツリーを辿る形へ |

## 3. 「Instance は NavigateNode だけ」が成立しない理由 (実測)

### (a) 階層探索の作業単位が `TextFile`

```csharp
// Tool/ParseHierarchy.cs L124-128
public record ParseTask(string Id, CodeEditor2.Data.TextFile tarfgetTextFile, bool topLevel = false);

// L364-374 (parseDownwardAsync)
List<Item> items = verilogFile.Items.ToList();       // ← Item ツリーが探索の本体
foreach (var item in items)
    if (item is CodeEditor2.Data.TextFile tfile)
        EnqueueWork(new ParseTask(tfile.Key, tfile));
```

instance を `NavigateNode` だけにすると、**次階層を enqueue する対象が消える**。
`NavigateNode` は UI スレッド専用 (`VerilogModuleInstanceNode.UpdateSubNodes` に
`if (!Dispatcher.UIThread.CheckAccess()) Debugger.Break()` がある) ため、
`Task.Run` の parse ワーカーからは触れない。

### (b) instance の parse 結果は「キーで引く表」の入れ物

```csharp
// Data/InstanceTextFile.cs L177-203
public override IParsedDocument? ParsedDocument
{
    get {
        IVerilogSourceFile? source = SourceTextFile as IVerilogSourceFile;
        IParsedDocument? parsedDocument = source?.GetInstancedParsedDocument(_getKey());
        ...
    }
}

// L162-174
internal string _getKey() =>
    Verilog.ParsedDocument.KeyGenerator(this, _instanceName, _parameterOverrides);
```

キーは `module 名 + parameter overrides`。**式 (`Expression`) の保持とスレッドセーフなキー生成**が必要で、
これは `TextFile` の `ReaderWriterLockSlim` 付きプロパティとして実装されている。
`NavigateNode` に移すと UI 層にこの責務が入る。

### (c) エディタで開く対象が `TextFile`

```csharp
// CodeEditor2/Controller_CodeEditor.cs L20
public static async Task SetTextFileAsync(Data.TextFile? textFile, bool parseEntry)

// CodeEditor2/CodeEditor/Parser/ParseWorker.cs L84
DocumentParser? parser = textFile?.CreateDocumentParser(ParseDocument.ParseModeEnum.EditParse, token);
```

instance をクリックして開く操作 (`SetTextFileAsync(ModuleInstance, true)`) は `TextFile` を要求する。
`NavigateNode` だけにすると「instance を開く」経路が消える。

## 4. 成立する形 (採用案)

### 4.1 全体像

```
SystemVerilogCore.Data.VerilogItem ツリー (唯一の真実)
   ├─ VerilogItemFile      … ファイル (pluginVerilog の VerilogFile が対応)
   ├─ VerilogInstanceItem  … instance (Item ではない)
   └─ VerilogIncludeFile   … include

pluginVerilog が保持するもの
   ├─ VerilogFile : TextFile, IVerilogRelatedFile   … Item として存在 (現状維持)
   │     └─ Items … VerilogItem ツリーへの参照 (コピーしない)
   └─ NavigateNode 群 … 表示のみ。VerilogItem を weak ref で持つ

pluginVerilog が保持しないもの
   └─ InstanceTextFile / VerilogModuleInstance / InterfaceInstance /
      ImportedPackage / VerilogHeaderInstance (= Item 派生をやめる)
```

### 4.2 なぜ成立するか (阻害要因の解消)

| 阻害要因 | 解消方法 | 土台の有無 |
|---|---|---|
| (a) 階層探索が Item ツリー | `VerilogTreeBuilder` + `VerilogTreeUpdater` で `VerilogItem` を辿る | **完成済み** (LSP が実証) |
| (b) instance キーが TextFile 依存 | `VerilogInstanceItem.InstanceKey` が既に `KeyGenerator` を計算 | **完成済み** |
| (c) `SetTextFileAsync` が TextFile 必須 | **ソースの `VerilogFile` を開き、instance は「どの override で parse するか」というビューにする** | `ParseInstanceAsync(text, file, moduleName, overrides, ...)` が既にある |
| `Item.PresentationChanged` 購読 | `VerilogItem.PresentationChanged` を購読 | **完成済み** |
| `NavigateNodeFactory.Register<T> where T : Item` | ノードが `VerilogItem` を weak ref で持つ形に変える | 要変更 (1 箇所) |

**核心**: `ParseInstanceAsync` が既に「file + moduleName + overrides」で parse する形になっている。
つまり **instance を開く操作は「ファイル + オーバーライド」で表現できる**ので、
instance が `TextFile` である必要は本質的にない。

### 4.3 `VerilogFile` は `Item` のまま残す

理由 (実測):
- `CodeView.SetTextFileAsync` / `ParseWorker` / `TextFile.SaveAsync` / `FileCheckAsync` がすべて `TextFile` を要求
- buffer / dirty / 保存 / 外部変更監視はエディタ固有の責務
- `Item` は「ファイル / フォルダのツリー」としては正しい抽象

**instance だけが `Item` である必要がない**、というのが本件の核心。

## 5. 段階計画

| 段 | 内容 | 規模 | リスク | 前提 |
|---|---|---|---|---|
| **R-1** | `NavigatePanelNode` が `VerilogItem` を weak ref で持てるようにする | 小 | 低 | なし |
| **R-2** | `ParseHierarchy` の階層探索を `VerilogItem` ツリーへ。`ParseTask` を新形状に | 中 | 中 | R-1 |
| **R-3** | `VerilogCommon.Updater` を廃止し `VerilogTreeUpdater` に一本化。`EditorTreeNodeFactory` を `VerilogItem` → `NavigateNode` の factory に作り替え | 中 | 中 | R-2 |
| **R-4** | `InstanceTextFile` 系 4 型を `Item` 派生から外す (`VerilogItem` 派生に) | **大** | **高** | R-3 |
| **R-5** | `CodeView.SetTextFileAsync` を「`TextFile` + optional instance 選択」に。`ParseWorker` も同様 | 中 | 中 | R-4 |
| **R-6** | `EditorIncludeFileFactory` / `EditorTreeNodeFactory` を削除し、`SystemVerilogCore` の factory + ホスト hook に統一 | 小 | 低 | R-5 |

### ★ 実装中の実測で判明した訂正 (重要)

**当初の「R-1 → R-2 を先に」は成立しない。R-3 が R-2 の前提である。**

実測した根拠:

```csharp
// Data/VerilogCommon/Updater.cs L61-64  (エディタの Updater)
IReadOnlyList<IVerilogTreeNode> nodes = VerilogTreeBuilder.BuildChildren(
    new EditorTreeNode(parent),
    new EditorTreeNodeFactory(item),      // ← 生成物は editor の Item
    BuildingBlockNameOf(item));

// Tool/ParseHierarchy.cs L389-398  (階層探索)
List<Item> items = verilogFile.Items.ToList();   // ← Item ツリー
foreach (var item in items)
    if (item is CodeEditor2.Data.TextFile tfile)  // ← instance はここで拾われる
```

- エディタの `verilogFile.Items` は **`EditorTreeNodeFactory` が作った `Item`** で埋まる
- `VerilogTreeUpdater.Update(item, factory, ...)` は **`VerilogItem` を要求**する
  (参照元は LSP の `InMemorySystemVerilogCore` のみ。エディタからは呼ばれていない — 実測)
- したがって **「階層探索だけ `VerilogItem` に寄せる」ことはできない**。
  `VerilogItem` ツリーが存在しないため、先に**ツリー自体を `VerilogItem` にする**必要がある

→ **正しい順序: R-1 → R-3 → R-2 → R-4 → R-5 → R-6**

| 段 | 内容 | R-2 との関係 |
|---|---|---|
| **R-1** | ノードが `VerilogItem` を持てる | **完了済み** |
| **R-3** | `VerilogFile` のアダプタ `VerilogItemFile` を作り、`VerilogTreeUpdater` で子を作る | **R-2 の前提** |
| **R-2** | 階層探索を `VerilogItem` へ | R-3 の後 |
| **R-4** | instance を `Item` から外す | R-2 の後 |

### ★ さらに実測で判明: R-3 も単独では成立しない

`VerilogCommon.Updater` の呼び出し元は **6 箇所** (実測):

| 呼び出し元 | 対象 |
|---|---|
| `Data/VerilogFile.cs` L827 | ファイル |
| `Data/VerilogModuleInstance.cs` L413 | module instance |
| `Data/InterfaceInstance.cs` L339 | interface instance |
| `Data/ImportedPackage.cs` L285 | package |
| `Data/VerilogHeaderFile.cs` L170 | header file |
| `Data/VerilogHeaderInstance.cs` L482 | header instance |

`VerilogTreeUpdater.Update(VerilogItem, factory, ...)` を呼ぶには **`VerilogItem` の実体**が要る。
`TextFile` は `Item` を継承しているため `VerilogItem` を継承できず、**6 箇所すべてに
アダプタ (`VerilogItem` を内部に持つ `Item` 派生) を用意する**ことになる。
これは実質 **R-4 と同じ規模**で、R-3 と R-4 は分離できない。

**したがって R-3/R-4 は 1 つの段 (R-3') として扱う**:

| 段 | 内容 |
|---|---|
| **R-3'** | エディタの 5 型 (`VerilogFile` / `VerilogModuleInstance` / `InterfaceInstance` / `ImportedPackage` / `VerilogHeaderInstance` / `VerilogHeaderFile`) の `UpdateAsync` を、`VerilogItem` ツリーを正とする形に置き換える。`Item.Items` は**表示用の射影**として残す |
| **R-2** | 階層探索を `VerilogItem` へ (R-3' の後) |

**R-3' の設計方針 (2 つの案)**

| 案 | 内容 | 評価 |
|---|---|---|
| **A** | `Item.Items` を**廃止**し、ノードが `VerilogItem` を直接読む | 最も正しいが、`FolderNode` / `FileNode` / `Property` / `FindItems` / `SearchFile` が `Item.Items` に依存しており波及が最大 |
| **B** | `VerilogItem` ツリーを**正**とし、`Item.Items` は**その射影**として維持 (両方を同期) | 二重管理が残るが、UI 側の変更を最小にできる。**移行期中は現実的** |

**B を推奨**。理由:
- `Item.Items` は `NavigateNodeFactory.GetNode(Item)` / `FolderNode.UpdateAsync` / `ItemPropertyForm` /
  `ProjectItemTree` が使っており、廃止は `CodeEditor2` 全体の設計変更になる
- B なら「正は `VerilogItem`、`Item.Items` はその写し」と明示でき、後から A へ進める
- **R-2 の目的 (階層探索を `VerilogItem` にする) は B で達成できる**

## 6. 各段の詳細設計

### R-1: `NavigatePanelNode` が `VerilogItem` を参照できるようにする

**目的**: ノードが「Item である instance」に依存せずに済む土台を作る。

**設計**:
```csharp
// CodeEditor2/NavigatePanel/NavigatePanelNode.cs
public class NavigatePanelNode : TreeNode
{
    // 既存: Item (weak ref) — ファイル / フォルダ用に維持
    // 追加: VerilogItem を弱参照で持つ経路
    private WeakReference<SystemVerilogCore.Data.VerilogItem>? verilogItemRef;

    public SystemVerilogCore.Data.VerilogItem? VerilogItem { get; }
}
```

- `Item` は `VerilogItem` を継承させない (両者は別の階層)。ノードは**どちらか一方**を持つ
- `VerilogItem` は `PresentationChanged` / `IsDeleted` / `Items` を持つので、ノード側の
  破棄判定・購読・子の列挙は同じ形で書ける (実測で確認済み)
- `NavigateNodeFactory.Register<TItem> where TItem : Item` の制約を外し、
  `VerilogItem` 用の別オーバーロードを追加する

**検証**: ビルド 0 errors / 既存の全テスト合格 (挙動は不変)。

### R-2: `ParseHierarchy` の階層探索を `VerilogItem` へ

**目的**: 階層探索から `Item` ツリー依存を外す。これが「instance を Item にしなくてよい」ことの実証になる。

**`ParseTask` の新形状**:
```csharp
// Tool/ParseHierarchy.cs
public record ParseTask(
    string Id,
    // 探索の対象: ファイル (VerilogItemFile 相当) か instance (VerilogInstanceItem)
    SystemVerilogCore.Data.VerilogItem Target,
    // instance のとき、どの building block として parse するか
    string? BuildingBlockName,
    bool TopLevel = false);
```

**`parseDownwardAsync` の書き換え (設計)**:
```csharp
VerilogItem target = task.Target;

// 1) parse 対象のソースファイルを解決する
IVerilogSourceFile? sourceFile =
    target is VerilogInstanceItem inst
        ? ResolveSourceFile(inst)          // inst.RelativePath から
        : target as IVerilogSourceFile;

// 2) instance は「そのファイルを moduleName + overrides で parse する」
IVerilogDocumentParser? parser =
    target is VerilogInstanceItem instance
        ? sourceFile.CreateVerilogDocumentParser(BackgroundParse, token)  // ← 要拡張 (§6.2.1)
        : sourceFile.CreateVerilogDocumentParser(BackgroundParse, token);

// 3) 子を辿る (Item ではなく VerilogItem)
IReadOnlyList<IVerilogTreeNode> children =
    SystemVerilogCore.Data.VerilogTreeUpdater.Update(target, factory, buildingBlockName);
foreach (IVerilogTreeNode child in children)
    if (child is VerilogItem vi)
        EnqueueWork(new ParseTask(vi.Name, vi, BuildingBlockNameOf(vi)), ...);
```

**§6.2.1 `CreateVerilogDocumentParser` の拡張 (設計判断)**:
現状の `IVerilogSourceFile.CreateVerilogDocumentParser(parseMode, token)` は
「そのファイルを素で parse する」パーサしか作れない。instance を parse するには
`(moduleName, parameterOverrides)` が要る。

選択肢は 2 つ:

| 案 | 内容 | 評価 |
|---|---|---|
| **A** | `IVerilogSourceFile` に `CreateVerilogInstanceDocumentParser(moduleName, overrides, parseMode, token)` を追加 | **推奨**。既存 `ParseEngine.ParseInstanceAsync` と同じ引数形。契約は加算のみで CS0229 を踏まない |
| B | `ParseHierarchy` が `ParseEngine.ParseInstanceAsync` を直接呼ぶ | 既存の editor 経路 (`AcceptParsedDocumentAsync` で色をコピー) と二重になる |

**A を採用**。`IVerilogRelatedFile` が既に editor 側で実装している
`CreateDocumentParser(ParseModeEnum, token)` の instance 版オーバーロードへ委譲する。

**`PostParseAsync` の呼び出し元 (実測 5 箇所、すべて追従が必要)**:

| 呼び出し元 | 渡しているもの | R-2 後の形 |
|---|---|---|
| `NavigatePanel/VerilogFileNode.cs` L74 | `TextFile` | 変更なし (ファイル) |
| `NavigatePanel/VerilogModuleInstanceNode.cs` L100 | `ModuleInstance` | **`VerilogItem` に変更** |
| `NavigatePanel/InterfaceInstanceNode.cs` L104 | `InterfaceInstance` | **`VerilogItem` に変更** |
| `NavigatePanel/ImportedPackageNode.cs` L117 | `pkg` | **`VerilogItem` に変更** |
| `NavigatePanel/NavigatePanelMenu.cs` L107 | `verilogFile` | 変更なし (ファイル) |
| `Plugin.cs` L229 / L245 (`Parse All`) | `VerilogFile` | 変更なし (ファイル) |

→ **`PostParseAsync` のオーバーロードを 2 つ用意する**のが最小の変更:
```csharp
public static void PostParseAsync(CodeEditor2.Data.TextFile textFile, ParseMode parseMode, string cancelKey)
public static void PostParseAsync(SystemVerilogCore.Data.VerilogItem item, ParseMode parseMode, string cancelKey)
```

**検証**: ビルド 0 errors / 全テスト合格 / **実機で階層展開が末端まで辿れること**。

### R-3: `VerilogCommon.Updater` の廃止

**設計**:
- `VerilogFile.UpdateAsync` の `VerilogCommon.Updater.UpdateAsync(this, itemUpdateSemaphore)` を
  **`VerilogTreeUpdater.Update(this, factory, null)`** に置き換える
  - ここで `this` は `VerilogFile` (= `TextFile` = `Item`)。`VerilogItem` ではない
  - したがって `VerilogFile` を `VerilogItemFile` 派生にする必要がある (§6.3.1)
- `EditorTreeNodeFactory` を「`VerilogItem` → `NavigateNode`」の factory に作り替える

**§6.3.1 設計判断: `VerilogFile` を `VerilogItemFile` 派生にするか**

| 案 | 内容 | 評価 |
|---|---|---|
| **A** | `VerilogFile : TextFile, IVerilogRelatedFile` のまま、`VerilogTreeUpdater` には**アダプタ** (`VerilogItemFile` を内部に持つ) を渡す | 継承を変えないので低リスク。ただし 2 つのファイル表現が併存 |
| **B** | `VerilogFile : TextFile, IVerilogRelatedFile` かつ `VerilogItemFile` 相当のメンバを実装 (多重継承できないので `IVerilogItem` 実装で代替) | `VerilogTreeUpdater` が `VerilogItem` を要求するため不可 |

**A を採用**。`TextFile` は `Item` を継承しており、`VerilogItem` を継承できない (C# は単一継承)。
したがって「エディタのファイル」と「UI フリーのツリーノード」は**アダプタで橋渡し**する。

```
VerilogFile (TextFile = Item)  ──アダプタ──▶  VerilogItemFile (ツリーノード)
      ↑                                            ↑
  エディタが使う                                 LSP が使う
```

これが R-4 で「instance を Item から外す」ときの土台になる:
**ファイルだけが二重 (アダプタ)、instance は `VerilogItem` のみ**、という形にできる。

### R-4: `InstanceTextFile` 系 4 型を `Item` 派生から外す

**設計**:
- `VerilogModuleInstance` / `InterfaceInstance` / `ImportedPackage` / `VerilogHeaderInstance` を削除
- 対応する `NavigateNode` は `VerilogItem` を weak ref で持つ
- `VerilogItemFactory` が `VerilogInstanceItem` を生成 (LSP と同じ)
- エディタ固有の情報 (`ExternalProject` / `NameSpaceString` / `Module` / `GetParentInstanciatiation`) は
  **`VerilogInstanceItem` 側に移す**か、**ノード側で `InstantiatingItem` から導出**する

**要検証**: `VerilogInstanceItem` に `ExternalProject` を足すと UI フリー層に
エディタ固有の概念が入る。代わりに `InstantiatingItem.Project != file.Project` で導出できる
(現状の `VerilogModuleInstance.Create` L101-104 と同じ判定)。

**追加で判明した R-4 の影響範囲 (実測)**: `InstanceTextFile` を参照している箇所は 20 箇所。

| 用途 | 箇所 | R-4 後の対応 |
|---|---|---|
| `ExternalProject` 判定 | `VerilogFileNode` L185-190 / `VerilogHeaderNode` L128-132 / `ImportedPackageNode` L266 | `InstantiatingItem` から導出 (§R-4 上記) |
| `RegisterInstanceFile` / `TryGetInstanceTextFile` / `instanceDictionary` | `VerilogFile` L616-654 / `VerilogHeaderFile` L60-90 | **呼び出し元ゼロ** (実測)。削除 |
| `SetOutDated` の instance 伝搬 | `VerilogFile` L686-716 | 同上 (未接続)。削除 |
| `RegisterInstanceParsedDocument(..., InstanceTextFile?)` の第3引数 | `VerilogFile` L504 | 引数を削除 (`null` 固定で呼ばれている) |
| 型 switch | `Parser/VerilogParser` L37-38 / L127-129 / L133-135 | `VerilogItem` / `IVerilogSourceFile` ベースに |
| キャスト | `Plugin.cs` L226 のコメント | 変更なし |

→ **R-4 の実体は「4 型の削除」より「死んだコードの削除」が主**。`RegisterInstanceFile` 系は
`state.md` にも「呼び出し元ゼロ」と記録済みで、R-4 の着手時にまとめて消せる。

### R-5: `SetTextFileAsync` の形

**設計**:
```csharp
// 現状
public static async Task SetTextFileAsync(Data.TextFile? textFile, bool parseEntry)

// 新
public static async Task SetTextFileAsync(Data.TextFile? textFile, bool parseEntry)
public static async Task SetTextFileAsync(Data.TextFile? textFile, InstanceSelection? instance, bool parseEntry)
```

`InstanceSelection` は `(string ModuleName, Dictionary<string, Expression> ParameterOverrides)`。
エディタは「ソースファイルを開き、その parse 結果を instance の override で差し替える」形になる。
これは LSP の `RebuildAsInstance` / `SelectedInstance` と同じ設計 (実装済み)。

## 7. 判断が必要な点 (未決)

| # | 論点 | 選択肢 | 現時点の推奨 |
|---|---|---|---|
| 1 | `VerilogFile` を `Item` のまま残すか | 残す / `VerilogItemFile` へ移す | **残す** (§4.3) |
| 2 | ファイルとツリーノードの橋渡し | アダプタ / 継承 | **アダプタ** (§6.3.1) |
| 3 | instance parse の契約 | `IVerilogSourceFile` に加算 / `ParseEngine` 直呼び | **加算** (§6.2.1 案 A) |
| 4 | `ExternalProject` の所在 | `VerilogInstanceItem` に持つ / 導出 | **導出** (§R-4) |
| 5 | R-4 を実施するか | 実施 / R-2 で止める | **R-2 の結果を見て判断** |

## 7.1 R-4 の規模 (実測に基づく見積り)

| 項目 | 実測 |
|---|---|
| 削除対象の型 | `InstanceTextFile` / `VerilogModuleInstance` / `InterfaceInstance` / `ImportedPackage` / `VerilogHeaderInstance` の 5 型 |
| `InstanceTextFile` 参照 | 20 箇所 (うち**死んだコードが 12 箇所**: `RegisterInstanceFile` / `TryGetInstanceTextFile` / `instanceDictionary` / `SetOutDated` の instance 伝搬) |
| ノード側の追従 | 4 ノード (`VerilogModuleInstanceNode` / `InterfaceInstanceNode` / `ImportedPackageNode` / `VerilogHeaderInstanceNode`) |
| `Item` 依存の除去 | `NavigatePanelNode.Item` / `NavigateNodeFactory.Register<T> where T : Item` / `FileNode.FileItem` / `TextFileNode.TextFile` |
| 想定リスク | `CodeEditor2.Data.TextFile` の継承設計に踏み込むため、`state.md` の **F-2** と同じ壁 |

**判断材料**: R-2 完了時点で「instance を Item にしなくても階層探索が成立する」ことが実証される。
そこで初めて「R-4 で 4 型を消す価値があるか」を判断できる。R-2 が通らなければ R-4 は原理的に不可。

## 8. 参照 (実測したファイル)

| ファイル | 確認した内容 |
|---|---|
| `CodeEditor2VerilogPlugin/.../Data/InstanceTextFile.cs` | `_instanceName` / `_parameterOverrides` / `ParsedDocument` キー計算 / `SourceTextFile` |
| `CodeEditor2VerilogPlugin/.../Data/VerilogModuleInstance.cs` | `Create` / `CreateArray` / `GetParentInstanciatiation` / `ExternalProject` 判定 |
| `CodeEditor2VerilogPlugin/.../Data/ImportedPackage.cs` | `ParsedDocument` は source へ委譲 |
| `CodeEditor2VerilogPlugin/.../Data/VerilogHeaderInstance.cs` | `IVerilogIncludeFile` 実装 / `Create` の 3 オーバーロード |
| `CodeEditor2VerilogPlugin/.../Data/IVerilogRelatedFile.cs` | 契約の明示的実装群 (`IVerilogSourceFile` / `IVerilogInstanceRecorder`) |
| `CodeEditor2VerilogPlugin/.../Data/VerilogCommon/Updater.cs` | `ItemList` 固有 API (`Clear` / `ReplaceTo` / `GetSnapShot`) |
| `CodeEditor2VerilogPlugin/.../Data/VerilogCommon/EditorTreeNodeFactory.cs` | `IVerilogTreeNodeFactory` 実装。`EditorTreeNode` アダプタ |
| `CodeEditor2VerilogPlugin/.../Tool/ParseHierarchy.cs` | `ParseTask` / `parseDownwardAsync` / `parseUpwardAsync` |
| `CodeEditor2VerilogPlugin/.../Parser/VerilogParser.cs` | `ToTextFile()` / `VerilogModuleInstance` の型 switch |
| `SystemVerilogCore/Data/VerilogItem.cs` | `Items` / `Parent` / `ParsedResult` / `PresentationChanged` / `IsDeleted` / `ParseIfNeeded` |
| `SystemVerilogCore/Data/VerilogInstanceItem.cs` | `InstantiatingItem` / `InstanceKey` / `InstancedBuildingBlock` |
| `SystemVerilogCore/Data/VerilogItemFactory.cs` | `Adopt` / `CreateInstance` / `CreateBuildingBlockNode` |
| `SystemVerilogCore/Data/VerilogTreeUpdater.cs` | `Update(item, factory, buildingBlockName)` |
| `SystemVerilogCore/Tree/IVerilogTreeNode.cs` | `Kind` / `Name` / `InstanceKey` / `ParsedResult` / `Children` |
| `SystemVerilogCore/Parsing/ParseEngine.cs` | `ParseSystemVerilogAsync` / `ParseInstanceAsync` |
| `CodeEditor2/.../NavigatePanel/NavigatePanelNode.cs` | `Item` weak ref / `PresentationChanged` 購読 / `ReplaceChildNodes` |
| `CodeEditor2/.../NavigatePanel/NavigateNodeFactory.cs` | `Register<TItem> where TItem : Item` |
| `CodeEditor2/.../Data/Item.cs` | `ItemList` / `PresentationChanged` / `IsDeleted` / `Remove` |
| `CodeEditor2/.../Data/TextFile.cs` | `ParsedDocument` / `AcceptParsedDocumentAsync` / `UpdateAsync` |
| `CodeEditor2/.../Controller_CodeEditor.cs` | `SetTextFileAsync(TextFile, bool)` |
| `CodeEditor2/.../CodeEditor/Parser/ParseWorker.cs` | `Parse(TextFile)` |
