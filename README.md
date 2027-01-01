# Bilibili Tag Extract V2

哔哩哔哩观看历史的本地分类桌面程序。V2 从 V1 的命令行流程改为图形界面，支持用户自定义类别，并围绕三类能力设计：预训练 embedding 分类、相似视频向量检索，以及用 LLM 标注结果训练分类头。

> **当前状态：v0.3 核心 MVP（含界面交互增强）。** 已接入 SQLite、V1 合并 JSON 导入、类别新增与编辑、BGE-small-zh-v1.5 ONNX 向量、零样本分类、相似视频检索、`v3-vision` 多模态 LLM 标注、ML.NET 线性分类头训练与应用、原生分布分析、视频向量地图、模型与界面设置。视频库支持大图标卡片与小图标列表、封面、标签摘要和分页；相似结果分页；侧栏可折叠，最小窗口为 900×620。LLM HTTP 客户端使用模拟 HTTP 响应与本地图片处理测试验证；没有使用真实 API Key 发起付费调用，也没有测量真实 LLM 标注准确率。

![当前界面：总览页，使用合成数据运行零样本分类后的状态](docs/images/ui-overview.png)

视频库的大图标卡片视图（截图中的封面为本地生成的合成图像）：![视频库：大图标卡片、封面与标签摘要](docs/images/ui-videos-cards.png)

分析页的向量地图（同一批合成数据）：![分析页：PCA 视频向量地图](docs/images/ui-analytics.png)

当前实现与设计文档的差异、实际数据库表和未完成项见 [实现状态](docs/implementation-status.md)。

## 已决定的技术方案

| 部分 | 方案 | 当前状态 |
| --- | --- | --- |
| 运行时与语言 | .NET 10、C# | 已使用 |
| 桌面界面 | Avalonia 12.2.2、Fluent2 主题、CommunityToolkit.Mvvm 8.4.2 | 已使用 |
| 测试 | xUnit v3 4.0.4、Microsoft.Testing.Platform | 41 个测试；其中真实 ONNX 验证需显式提供模型目录 |
| 本地存储 | SQLite，通过 `Microsoft.Data.Sqlite` 访问 | 已接入；模式版本 2，WAL |
| 文本 embedding | ONNX Runtime 1.32.0、`Microsoft.ML.Tokenizers` 3.0.0；BGE-small-zh-v1.5 | 已接入真实模型推理；模型权重不随仓库分发 |
| 分类头训练 | ML.NET 6.0.0，冻结 embedding，训练轻量多分类头 | 已接入训练、测试集指标、模型保存与应用当前模型；只支持 512 维 BGE 向量 |
| LLM | 兼容 OpenAI 对话补全的多模态接口；DeepSeek 默认模型 `deepseek-flash`，使用 V2 专用 `v3-vision` 提示词 | 客户端、封面缩放转 base64、批次回退、缓存与标签入库已实现；默认测试不调用真实 API |
| 可视化 | 原生进度条展示类别、来源与月份分布；自绘控件展示 PCA 向量地图 | 已用于分析页与分类页；未引入图表库 |

选择理由与替代方案见 [架构说明](docs/architecture.md) 和 [决策记录](docs/decisions/index.md)。

## 设计要点

- **类别由用户维护**：类别有稳定 ID、名称、描述、颜色和排序。名称与描述作为零样本分类的类别语义来源。系统兜底类别“其他”使用固定 ID `system-other`，不能改名或归档。
- **向量只生成一次，后续复用**：视频向量由标题、分区和标签生成，不包含封面。embedding 模型和文本内容不变时，不重复计算；调整类别或重新训练分类头时，复用已有向量。
- **零样本与训练分类头分开评估**：零样本通过视频向量和类别描述向量的相似度分类；分类头只使用 LLM 暂定标签和人工标签，不把模型自己的预测当作训练标签。零样本不会覆盖 LLM 或人工标签。
- **相似视频检索不调用 LLM**：直接比较已保存的向量做精确余弦检索，按邻居标签生成归类建议。已实现精确检索与人工采用最相似邻居类别；自动阈值、ANN 与后续优化尚未实现。
- **LLM 同时使用标题和封面**：V2 的 `v3-vision` 保留 V1 v3 的数组输出格式和判定规则，删除“标题刻意不提供”的限制，并加入封面。封面缩放后以 base64 data URL 发送；缺少封面或模型不支持图像时，记录实际输入模态。
- **结果保留来源**：`labels` 表保存有效标签及来源；人工标签不会被自动方法覆盖，LLM 可以覆盖零样本或旧 LLM 标签，分类头只替换自动标签。训练只读取 `manual` 与 `llm`。
- **向量地图只做可视化**：分类页与分析页的散点图取当前模型最多 1500 条向量（可在设置中调整到 100–5000），按 PCA 前两主成分投影，颜色取有效标签的类别颜色。它不参与分类、相似检索或训练。设置可以关闭地图；侧栏可折叠，视频库布局可在设置或页面内切换。
- **性能以测量为准**：设计上采用缓存、批处理、受限并发、SIMD 精确检索和后台任务。仓库目前没有吞吐或延迟的实测数据；性能目标与测试方案见 [性能说明](docs/performance.md)。

## 环境与运行

要求：

- Windows 10/11、Linux 或 macOS 上可用的 .NET 10 SDK。仓库通过 [global.json](global.json) 固定到 10.0.401，并允许向前滚动到同一主版本的更高 SDK 功能带。
- 首次还原依赖时需要访问 NuGet。零样本需要准备 BGE-small-zh-v1.5 的 ONNX 模型目录（见下）；LLM 标注需要用户自己的 API Key，并会把标题、分区、标签和可用封面发送到配置的服务地址。

在仓库根目录执行：

```powershell
dotnet restore BilibiliTagExtractV2.slnx
dotnet build BilibiliTagExtractV2.slnx
dotnet run --project src/BilibiliTagExtract.App/BilibiliTagExtract.App.csproj
dotnet test BilibiliTagExtractV2.slnx
```

当前只在 Windows 上验证过构建与界面渲染；Avalonia 具备跨平台能力，但 Linux 和 macOS 的构建、包分发与界面表现尚未验证。测试项目使用 Microsoft.Testing.Platform；如果所在环境禁止命名管道，`dotnet test` 可能报访问被拒绝，此时可运行 `dotnet run --project tests/BilibiliTagExtract.Tests/BilibiliTagExtract.Tests.csproj --no-build` 直接执行测试程序。

### 准备 embedding 模型

模型权重不进入仓库。把 BGE-small-zh-v1.5 的 ONNX 导出文件放到一个本地目录，至少包含：

```text
<模型目录>/
├─ model_quantized.onnx   或 model.onnx
├─ vocab.txt
└─ config.json            （可选；缺失时使用 512 维、512 token 默认值）
```

默认目录是 `<当前数据目录>/models/bge-small-zh-v1.5`。也可以启动后到“设置 → 模型目录”选择文件夹并保存，或设置环境变量 `BILITAGE_V2_EMBEDDING_MODEL_DIR`。当前实现只支持 BGE-small-zh-v1.5 的 BERT/CLS 池化输出；模型卡标注 MIT，但 ONNX 转换文件与分词器文件的实际许可需要自行核对。

数据目录优先使用 `%LOCALAPPDATA%\BilibiliTagExtractV2`。如果该位置不可写，应用会依次尝试 Roaming AppData、Documents、可执行文件旁的 `data` 目录和当前工作目录的 `data` 目录；“设置”页会显示实际使用的路径。显式设置 `BILITAGE_V2_DATA_DIR` 时不会静默切换，目标不可写会直接报错。这解决了受限运行环境中默认 AppData 目录被拒绝时无法启动的问题。

本次开发用合成数据验证了真实模型的零样本推理。合成数据与模型文件都没有提交。

### 配置 LLM

默认接口为 `https://api.deepseek.com/chat/completions`，默认模型 `deepseek-flash`。在启动应用前设置环境变量 `DEEPSEEK_API_KEY`，或在应用“设置 → 多模态接口”中填写会话密钥（仅在本次运行内有效，不写入 SQLite）。同一页还可以修改 Base URL、模型、每请求条数（1–20，默认 5）和附加要求。

调用时应用会向该接口发送标题、分区、标签、类别列表和可用封面（最长边约 512 px 的 JPEG，base64 data URL）。缺少封面的视频仍可分类并明确标记封面未提供。默认测试套件不会调用真实 LLM；本仓库使用模拟 HTTP 响应验证了请求体、认证头、空响应处理和响应解析，但没有用真实密钥做准确性或费用验证。

## 仓库结构

```text
.
├─ src/
│  ├─ BilibiliTagExtract.Core/            领域模型、纯算法与接口
│  ├─ BilibiliTagExtract.Infrastructure/  SQLite、导入、ONNX、检索、LLM 客户端与 ML.NET 训练
│  └─ BilibiliTagExtract.App/             Avalonia 视图、视图模型与资源
├─ tests/
│  └─ BilibiliTagExtract.Tests/           单元测试
├─ docs/                                  架构、ADR、开发与安全文档
└─ .github/workflows/ci.yml               GitHub Actions 构建与测试
```

当前 `v3-vision` 提示词由 `src/BilibiliTagExtract.Core/Llm/V3VisionPrompt.cs` 构造，版本号为 `v3-vision.1`；契约与变更规则见 [v3-vision 设计文档](docs/prompt-v3-vision.md)。把提示词迁移到独立 `prompts/` 文件仍是后续重构项，修改正文时必须同步提升版本并失效缓存。

## 文档入口

| 文档 | 用途 |
| --- | --- |
| [AGENTS.md](AGENTS.md) | 开工前阅读顺序、必须遵守的约束、每类改动应写入的文件 |
| [docs/architecture.md](docs/architecture.md) | 组件边界、数据流、存储模型、分类与训练流程 |
| [docs/development.md](docs/development.md) | 常用命令、依赖管理、测试方式、典型改动流程 |
| [docs/performance.md](docs/performance.md) | 性能原则、缓存键、复杂度与基准测试计划 |
| [docs/security-and-privacy.md](docs/security-and-privacy.md) | 数据位置、密钥、对外发送内容与仓库卫生 |
| [docs/prompt-v3-vision.md](docs/prompt-v3-vision.md) | V2 的 v3-vision 提示词契约与输入输出格式 |
| [docs/roadmap.md](docs/roadmap.md) | 分阶段范围与验收条件 |
| [docs/decisions/index.md](docs/decisions/index.md) | 架构决策记录索引 |
| [docs/implementation-status.md](docs/implementation-status.md) | 已实现范围、实际表结构、与设计差异和未完成项 |

## 与 V1 的关系

- V1 仓库：[Boliban/Bilibili-Tag-Extract](https://github.com/Boliban/Bilibili-Tag-Extract)。V1 是 .NET 命令行程序，支持历史合并、标签抓取、CSV 统计、规则预分类与 LLM 分类。
- V2 是独立实现。参考了 V1 的数据字段、`merged_history_with_tags.json` 结构、标签抓取经验与 v3 提示词的判定规则，但不复制 V1 的运行配置。
- V2 当前的输入设计以 V1 合并后的带标签文件为主。V1 的历史合并、标签抓取、CSV 统计、预匹配规则编辑器不在首轮核心范围内，见 [路线图](docs/roadmap.md)。
- 修改 V2 时不要改动 V1 目录。V1 的 `config.json` 含 API Key 与 Cookie，不进入 V2 仓库、文档、日志或截图。

## 边界与待定事项

- 本仓库尚未声明开源许可证。在许可证确定前，默认保留全部权利；第三方依赖与模型仍有各自的许可证。
- 不包含真实观看历史、封面缓存、模型权重、API Key 或 Cookie。演示或测试数据使用合成夹具。
- 实际模型效果、LLM 标注准确率、吞吐和延迟尚未测量；合成数据上分类头的 100% 测试集指标只说明小样本流程可运行，不代表真实效果。文档中不写推测性的“已提升”结论。
- 分类头目前只支持 512 维 BGE-small-zh-v1.5 向量，验证集尚未用于超参数选择或概率校准；没有混淆矩阵、过期模型自动标记或归档按钮。
- 打包、安装器、自动更新和遥测不在本阶段范围内。
