# 开发指南

状态：适用于当前 v0.1 骨架及后续实现。日期：2027-01-01。
开工前还应阅读 [AGENTS.md](../AGENTS.md)；这里补充具体命令与改动流程。

## 1. 环境

- .NET SDK 10.0.401 或同一主版本内可由 `global.json` 接受的更高功能带。
- 支持 .NET 10 的操作系统。当前仅在 Windows 上验证过构建与界面渲染。
- 访问 NuGet 的网络。调用 LLM、下载模型时另外需要对应网络访问。
- 不需要数据库服务、Python 或 Node.js 运行时。

仓库根目录是 `BilibiliTagExtractV2.slnx` 所在目录。以下命令均从该目录执行。

## 2. 构建、运行与测试

```powershell
dotnet restore BilibiliTagExtractV2.slnx
dotnet build BilibiliTagExtractV2.slnx
dotnet run --project src/BilibiliTagExtract.App/BilibiliTagExtract.App.csproj
dotnet test BilibiliTagExtractV2.slnx
```

Release 构建：

```powershell
dotnet build BilibiliTagExtractV2.slnx --configuration Release
dotnet test BilibiliTagExtractV2.slnx --configuration Release --no-build
```

当前测试项目使用 xUnit v3 的 Microsoft.Testing.Platform（MTP）模式，`global.json` 中设置了：

```json
{
  "test": {
    "runner": "Microsoft.Testing.Platform"
  }
}
```

不要在没有验证的情况下同时切回 VSTest。MTP 会启动测试程序并通过命名管道连接；如果运行环境禁止命名管道，`dotnet test` 可能报访问被拒绝，此时直接运行测试程序即可验证同一组测试：

```powershell
dotnet run --project tests/BilibiliTagExtract.Tests/BilibiliTagExtract.Tests.csproj --no-build
```

CI 使用普通 GitHub runner 的 `dotnet test`，不要为了让本地受限环境通过而修改测试框架模式。

当前测试覆盖：

- 类别与路径：起始类别、唯一性、系统兜底、数据目录覆盖、可写目录创建与模型默认目录；
- 纯算法：embedding 文本模板与哈希、向量归一化/点积/Top-K；
- 存储与导入：V1 JSON 两种标签格式、重复 BV、类别规则、模式初始化、统计；
- 零样本与相似检索：向量缓存复用、人工标签不被覆盖、Top-K 排除自身与人工采用邻居类别；
- 真实模型冒烟：仅设置 `BILITAGE_TEST_MODEL_DIR` 时执行 BGE ONNX 推理。
- LLM：v3-vision 提示词/解析/缓存键、批次与拆批回退、模拟 HTTP 的请求体与空响应处理、封面缩放。
- 训练：人工/LLM 标签筛选、ML.NET 训练、测试集指标、模型产物与应用自动标签。
- 界面数据：视频分页、封面/标签查询、PCA 向量地图投影与类别着色。

## 3. 依赖管理

版本集中在 [Directory.Packages.props](../Directory.Packages.props)，通过 `ManagePackageVersionsCentrally` 启用集中包管理。项目文件中的实际依赖只写 `Include`，不写 `Version`。

当前实际依赖：

| 依赖 | 版本 | 用途 |
| --- | --- | --- |
| Avalonia | 12.2.2 | 桌面 UI |
| Avalonia.Desktop | 12.2.2 | 桌面平台 |
| Avalonia.Fonts.Inter | 12.2.2 | UI 字体 |
| Avalonia.Themes.Fluent2 | 12.2.2 | Fluent2 主题 |
| CommunityToolkit.Mvvm | 8.4.2 | MVVM 基类与源生成 |
| Microsoft.Data.Sqlite | 11.0.1 | SQLite 访问 |
| Microsoft.ML.OnnxRuntime | 1.32.0 | ONNX 推理 |
| Microsoft.ML.Tokenizers | 3.0.0 | BERT WordPiece 分词 |
| Microsoft.ML | 6.0.0 | 分类头训练与预测 |
| SkiaSharp | 3.119.4 | 封面解码、缩放与 JPEG 编码 |
| SkiaSharp.NativeAssets.Linux | 3.119.4 | 仅测试项目引用，供 Linux CI 加载 Skia 原生库 |
| xunit.v3 | 4.0.4 | 测试框架与 MTP 集成 |

后续候选依赖（2027-01-01 查询 nuget.org 的稳定版；未加入项目，兼容性未验证）：

| 候选包 | 查询到的版本 | 预计用途 |
| --- | --- | --- |
| `LiveChartsCore.SkiaSharpView.Avalonia` | 2.2.0 | 图表；先验证 Avalonia 12 兼容性 |
| `Avalonia.Controls.DataGrid` | 12.1.2 | 如需表格控件；与 12.2 核心包的兼容性需测试 |

添加依赖的步骤：

1. 在 `Directory.Packages.props` 增加一个 `PackageVersion`。
2. 在需要的项目文件里添加不带版本的 `PackageReference`。
3. 还原后构建并运行测试；如果引入原生库，分别验证支持的平台。
4. 若新增模型、图片解码或 GPU 执行库，记录许可证、体积和部署影响。
5. 不提交本地 NuGet 源、离线包、`.nuget` 目录或特定机器的还原配置。

## 4. 代码约定

- 文件使用 UTF-8；代码与 XAML 使用 LF；C# 使用文件范围的命名空间。
- nullable 已开启。不要用无依据的 `!` 掩盖可空问题；跨层 DTO 明确缺失字段的含义。
- I/O、推理、训练与网络方法接受 `CancellationToken`；不要在 UI 线程同步等待。
- 先写纯逻辑并测试，再接 SQLite、ONNX、ML.NET 或 HTTP。特别是提示词解析、标签策略、余弦、投票和切分，不应只能在真实服务上验证。
- 不捕获异常后返回空结果。失败需要区分“无数据”“低置信度”“请求失败”“解析失败”“用户取消”，并在任务记录与界面中可见。
- 后台任务要限制并发与内存；不要对每个视频启动无界任务，也不要吞掉取消。
- 训练与分类的版本标识不可使用可变的“最新”。写入不可变版本或哈希。
- 不使用未被测量的魔法常量作为产品承诺；阈值来自验证集，并记录用于选择的依据。

## 5. 典型改动流程

### 5.1 新增或修改界面页面

1. 在 `src/BilibiliTagExtract.App/ViewModels/` 新增继承 `PageViewModel` 的视图模型，或修改现有视图模型。
2. 在 `src/BilibiliTagExtract.App/Views/` 新增同名 `*View.axaml` 与代码隐藏文件；`ViewLocator` 按 `ViewModel` → `View` 的名称替换查找。
3. 在 `MainViewModel` 注册导航；视图根元素写 `x:DataType`，保持编译绑定。
4. 颜色、字体层级、卡片、按钮样式优先写入 `Styles/Theme.axaml` 和 `Styles/Controls.axaml`，避免每页硬编码大量重复样式。
5. 运行应用，至少检查 1320×860 默认窗口和 1120×720 最小窗口；重点看 Grid 的行列归属、卡片是否重叠、长文本是否换行。骨架阶段已出现过遗漏 `Grid.Column`/`Grid.Row` 导致卡片叠在一起的问题。
6. 更新 README 的当前状态；若页面展示了新功能，只有在处理器、错误与取消路径都接入后才能解除禁用。

当前 `docs/images/ui-overview.png` 是空数据骨架的界面记录，不是自动化截图测试的基线。修改 UI 后可手动更新，必须使用空数据或合成数据。

### 5.2 修改类别模型

1. 先改 `Core/Categories/` 的领域对象或规则并补测试。
2. 在 Infrastructure 增加数据库迁移与映射；不要只改当前数据库文件。
3. 更新 App 中的展示投影（如 `CategoryCardItem`），不要把 Avalonia 的 Brush 类型放进 Core。
4. 检查类别快照、零样本分数、LLM 缓存与分类头过期规则是否仍成立。
5. 更新架构中的类别与存储章节。涉及用户可见行为或迁移代价时补 ADR。

起始类别的显示名称可改，但类别 ID 一旦用于持久化或预测记录就不应复用或静默重命名。当前代码中的 `system-other` 将作为固定兜底类别 ID；其余起始 ID 也只作为首次初始化数据。

### 5.3 新增导入器

- 输入解析与校验放在 `Infrastructure/Import/`，不得引用 V1 的项目或配置。
- 用合成的 `merged_history*` 夹具覆盖：`business` 过滤、缺失字段、空标签、两种 `detail_tags` 形式、重复 `bvid`、非法日期与异常封面 URL。
- 大文件采用流式读取；写入启用事务和批次提交。导入失败不得部分覆盖已有数据。
- 默认只读源文件；不要把源路径写死为开发机路径。

### 5.4 接入 embedding 模型

1. 固定模型清单：ID、修订、维度、最大 token、分词器、池化、归一化、文件 SHA-256、许可证。
2. 用模型提供方的参考实现或少量固定输入验证输出维度、数值范围与分词截断行为，并保存小型合成测试向量或在测试中用容差校验。
3. 在 `Core/Embeddings/Text/` 固定文本模板与规范化；变更模板必须改变版本并失效旧缓存。
4. 在 Infrastructure 实现分批、长度分桶、取消和错误状态；模型下载/导入必须校验哈希，不提交权重。
5. 先在 CPU 上测基线，再评估 GPU、量化和线程数。记录模型、批大小、序列长度、线程数、设备与样本量。

### 5.5 修改提示词或 LLM 调用

1. 先读 [prompt-v3-vision.md](prompt-v3-vision.md)、ADR-0002 与 ADR-0005。
2. 提示词按修订保存为独立文件，运行时不要读取 `docs/`。在代码中计算正文哈希并写入缓存键和预测元数据。
3. 输出解析器与提示词一起改；保留 V3 的数组输出格式，直到有新的明确决策。
4. 补齐失败路径：空内容、截断、非法 JSON、缺序号、重复序号、越界、非法类别、图片下载失败、审核拒答、限流与超时。
5. 为解析器和缓存键写纯测试。对外请求测试必须显式开启，使用合成视频与测试数据，不允许在默认测试中花钱或上传真实历史。
6. 任何批次/模型对比都记录模型、日期、价格口径、提示词修订、类别集合和输入样本，不能只写“效果更好”。

### 5.6 添加数据库迁移

- 使用只增不改的迁移序列；已应用的迁移不原地改写。
- 每个迁移在空库与上一版本库上测试；需要重建表时先备份并显式事务。
- 启动时检查模式版本；版本高于程序支持范围时拒绝写入，而不是冒险改表。
- 对真实数据目录的备份、恢复和迁移演练由用户显式触发；测试只用临时目录。

### 5.7 调整检索或训练

- 先读 ADR-0003、ADR-0004 与性能文档。
- 精确检索的结果也是 ANN 的对照基线。引入近似算法前必须给出召回率、p95 延迟、内存和索引构建时间，不只看“更快”。
- 训练改动要同时报告总体指标与宏平均 F1；比较超参数时固定切分与标签集，避免测试集泄漏。
- 标签来源、切分、阈值、数据指纹与模型版本必须写入产物元数据。

## 6. 测试策略

- 默认测试完全离线、确定性、使用合成数据，在临时目录运行。
- 集成测试使用独立的临时数据库；测试结束后清理。不要连接用户默认数据目录。
- 外部 LLM、真实模型和网络测试使用环境变量显式开启，失败时给出“未配置”而不是偷偷跳过重要断言。
- 浮点比较使用容差；余弦、Top-K 同分、空向量、零向量必须单独测试。
- 导入器、迁移、缓存键与解析器是回归高风险区，新增行为必须带测试。
- 不把 UI 截图对比作为逻辑测试的替代品；固定几项关键渲染检查即可。

## 7. CI 与提交

[CI 工作流](../.github/workflows/ci.yml) 在 push 到 `main` 和 pull request 时运行还原、Release 构建和测试；runner 为 `ubuntu-latest`。它不覆盖 Windows 原生窗口、GPU、真实 LLM 或模型权重。CI 没有模型和密钥，因此不能代替性能与模型质量验证。

提交前最少做到：构建无错误；测试通过；`git diff --check` 通过；文档同步；暂存区没有密钥、个人数据、临时文件和本机配置。
