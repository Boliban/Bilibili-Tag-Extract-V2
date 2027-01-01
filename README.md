# Bilibili Tag Extract V2

哔哩哔哩观看历史的本地分类桌面程序。V2 从 V1 的命令行流程改为图形界面，支持用户自定义类别，并围绕三类能力设计：预训练 embedding 分类、相似视频向量检索，以及用 LLM 标注结果训练分类头。

> **当前状态：v0.1 界面骨架。** 已包含 Avalonia 桌面壳、导航、只读起始类别和基础文档；导入、SQLite 持久化、embedding、向量检索、LLM 调用、模型训练与图表分析尚未实现。界面中的“待接入”和禁用按钮用于标明这些边界。

![当前界面骨架：总览页，空数据状态](docs/images/ui-overview.png)

## 已决定的技术方案

| 部分 | 方案 | 当前状态 |
| --- | --- | --- |
| 运行时与语言 | .NET 10、C# | 已使用 |
| 桌面界面 | Avalonia 12.2.2、Fluent2 主题、CommunityToolkit.Mvvm 8.4.2 | 已用于界面骨架 |
| 测试 | xUnit v3 4.0.4、Microsoft.Testing.Platform | 已用于 6 个单元测试 |
| 本地存储 | SQLite，计划通过 `Microsoft.Data.Sqlite` 访问 | 未接入；当前仅有数据目录约定 |
| 文本 embedding | ONNX Runtime，候选起始模型 `BAAI/bge-small-zh-v1.5`；模型权重不随仓库分发 | 未接入 |
| 分类头训练 | ML.NET，冻结 embedding，训练轻量多分类头 | 未接入 |
| LLM | 兼容 OpenAI 对话补全的多模态接口；DeepSeek 默认模型 `deepseek-flash`，使用 V2 专用 `v3-vision` 提示词 | 未接入 |
| 可视化 | 计划使用 LiveCharts2 的 Avalonia 适配包 | 未接入 |

选择理由与替代方案见 [架构说明](docs/architecture.md) 和 [决策记录](docs/decisions/index.md)。

## 设计要点

- **类别由用户维护**：类别有稳定 ID、名称、描述、颜色和排序。描述既用于界面展示，也将作为零样本分类的类别语义来源。
- **向量只生成一次，后续复用**：视频向量由标题、分区和标签生成，不包含封面。embedding 模型和文本内容不变时，不重复计算；调整类别或重新训练分类头时，复用已有向量。
- **零样本与训练分类头分开评估**：零样本通过视频向量和类别描述向量的相似度分类；训练分类头使用 LLM 暂定标签和人工标签，不把模型自己的预测当作训练标签。
- **相似视频检索不调用 LLM**：先在内存中对已保存的向量做精确余弦检索，再按邻居标签生成归类建议。当前规模的设计不以引入 ANN 向量库为前提，是否需要 ANN 由基准测试决定。
- **LLM 同时使用标题和封面**：V2 的 `v3-vision` 保留 V1 v3 的数组输出格式和判定规则，删除“标题刻意不提供”的限制，并加入封面。封面缩放后以 base64 data URL 发送；缺少封面或模型不支持图像时，记录实际输入模态。
- **结果保留来源**：人工、LLM、零样本、分类头和相似检索的结果分开记录，预测不会自动覆盖人工标签。
- **性能以测量为准**：设计上采用缓存、批处理、受限并发、SIMD 精确检索和后台任务。仓库目前没有吞吐或延迟的实测数据；性能目标与测试方案见 [性能说明](docs/performance.md)。

## 环境与运行

要求：

- Windows 10/11、Linux 或 macOS 上可用的 .NET 10 SDK。仓库通过 [global.json](global.json) 固定到 10.0.401，并允许向前滚动到同一主版本的更高 SDK 功能带。
- 首次还原依赖时需要访问 NuGet。使用 LLM 或下载 embedding 模型时还需要网络，但本阶段不会发起这些调用。

在仓库根目录执行：

```powershell
dotnet restore BilibiliTagExtractV2.slnx
dotnet build BilibiliTagExtractV2.slnx
dotnet run --project src/BilibiliTagExtract.App/BilibiliTagExtract.App.csproj
dotnet test BilibiliTagExtractV2.slnx
```

当前只在 Windows 上验证过构建与界面渲染；Avalonia 具备跨平台能力，但 Linux 和 macOS 的构建、包分发与界面表现尚未验证。测试项目使用 Microsoft.Testing.Platform；如果所在环境禁止命名管道，`dotnet test` 可能报访问被拒绝，此时可运行 `dotnet run --project tests/BilibiliTagExtract.Tests/BilibiliTagExtract.Tests.csproj --no-build` 直接执行测试程序。

## 仓库结构

```text
.
├─ src/
│  ├─ BilibiliTagExtract.Core/            领域模型、纯算法与接口
│  ├─ BilibiliTagExtract.Infrastructure/  SQLite、ONNX、LLM、训练等实现（待接入）
│  └─ BilibiliTagExtract.App/             Avalonia 视图、视图模型与资源
├─ tests/
│  └─ BilibiliTagExtract.Tests/           单元测试
├─ docs/                                  架构、ADR、开发与安全文档
├─ prompts/                               版本化提示词文件（待接入）
└─ .github/workflows/ci.yml               GitHub Actions 构建与测试
```

`prompts/` 当前尚未创建；V2 的提示词契约先记录在 [v3-vision 设计文档](docs/prompt-v3-vision.md) 中，接入运行时再落到独立文件并纳入版本管理。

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

## 与 V1 的关系

- V1 仓库：[Boliban/Bilibili-Tag-Extract](https://github.com/Boliban/Bilibili-Tag-Extract)。V1 是 .NET 命令行程序，支持历史合并、标签抓取、CSV 统计、规则预分类与 LLM 分类。
- V2 是独立实现。参考了 V1 的数据字段、`merged_history_with_tags.json` 结构、标签抓取经验与 v3 提示词的判定规则，但不复制 V1 的运行配置。
- V2 当前的输入设计以 V1 合并后的带标签文件为主。V1 的历史合并、标签抓取、CSV 统计、预匹配规则编辑器不在首轮核心范围内，见 [路线图](docs/roadmap.md)。
- 修改 V2 时不要改动 V1 目录。V1 的 `config.json` 含 API Key 与 Cookie，不进入 V2 仓库、文档、日志或截图。

## 边界与待定事项

- 本仓库尚未声明开源许可证。在许可证确定前，默认保留全部权利；第三方依赖与模型仍有各自的许可证。
- 不包含真实观看历史、封面缓存、模型权重、API Key 或 Cookie。演示或测试数据使用合成夹具。
- 实际模型效果、LLM 标注准确率、吞吐和延迟尚未测量，文档中不写推测性的“已提升”结论。
- 打包、安装器、自动更新和遥测不在本阶段范围内。
