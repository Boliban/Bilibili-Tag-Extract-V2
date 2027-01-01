# 开工指南

本文件面向后续开发者与编码助手。开始修改前先读本文件，再按下面的顺序阅读相关文档。用户当前明确提出的要求优先于仓库内既有设计；如果需要改变已记录的决策，应新增或更新 ADR，而不是只改代码。

## 当前基线

- 日期：2027-01-01。
- 版本：`v0.3` 核心 MVP（含界面交互增强）。已包含 SQLite、V1 合并 JSON 导入、类别新增/编辑、BGE-small-zh-v1.5 ONNX embedding、零样本分类、相似视频检索、`v3-vision` LLM 客户端与缓存、ML.NET 分类头训练与应用、分析与设置界面、可折叠侧栏、900×620 最小窗口、视频库大/小图标视图与封面标签、视频库与相似结果分页、分类/分析页 PCA 向量地图和界面显示设置。
- 未实现：零样本概率校准/低阈值、常驻内存向量索引与 ANN、混淆矩阵、模型过期自动标记、类别归档界面、独立 `prompts/` 文件、性能基准与打包。真实 LLM API 未用真实密钥调用；视频封面未做磁盘缓存，地图不提供点选/悬浮详情。
- 已有验证：Debug/Release 构建通过；41 个测试通过；真实 BGE 模型与合成数据完成导入→向量化→零样本→相似检索；合成 LLM 标签上训练并应用 ML.NET 分类头；LLM HTTP 客户端使用模拟 HTTP 响应测试；8 个页面用无头渲染检查，并在 900×620、侧栏折叠/展开状态下检查布局；不可写 AppData 时数据目录会回退到可写位置。真实 ONNX 冒烟只在提供 `BILITAGE_TEST_MODEL_DIR` 时执行。

不要把规划中的能力写成已经实现的能力。性能结论必须来自本仓库或明确标注来源的实测。

## 开工前阅读顺序

1. [README](README.md)：当前状态、运行命令、仓库结构。
2. 本文件：约束、文件位置与完成标准。
3. [实现状态](docs/implementation-status.md)：实际完成范围、实际表结构、与设计差异和未完成项。
4. [架构说明](docs/architecture.md)：边界、数据流与目标模型。
5. [开发指南](docs/development.md)：依赖、测试和常见改动流程。
6. [决策记录](docs/decisions/index.md) 中与任务相关的 ADR。
7. 按任务追加阅读：
   - 修改 LLM、提示词或缓存键：先读 [v3-vision 提示词契约](docs/prompt-v3-vision.md) 与 [ADR-0002](docs/decisions/0002-prompt-v3-vision.md)、[ADR-0005](docs/decisions/0005-llm-vision-provider.md)。
   - 修改 embedding、检索或训练：先读 [ADR-0003](docs/decisions/0003-embedding-and-vector-search.md)、[ADR-0004](docs/decisions/0004-training-label-provenance.md) 与 [性能说明](docs/performance.md)。
   - 涉及导入、日志、密钥、封面或对外请求：先读 [安全与隐私](docs/security-and-privacy.md)。
   - 调整范围或里程碑：先读 [路线图](docs/roadmap.md)。

## 不可违反的约束

1. **V1 目录只读。** 本机的 V1 位于仓库外；不得在 V1 目录内创建、修改、删除或格式化文件，也不得让脚本把缓存、数据库或构建产物写回 V1。需要复用数据时，只读导入到 V2 自己的数据目录。
2. **不复制 V1 凭证。** V1 的 `config.json` 含 API Key 与 Cookie。API Key 只从环境变量或后续的操作系统凭据存储读取；不得写入仓库、日志、导出物、错误信息或截图。
3. **不提交个人数据。** 不提交真实观看历史、封面、数据库、embedding 缓存、模型权重或日志。测试使用合成夹具；个人数据默认写入应用数据目录。
4. **V2 使用 `v3-vision`。** 保留 V1 v3 的类别判定和 `{"results":[{"i":1,"c":"类别"}]}` 输出契约；加入标题与封面；不要改回 V1 当前默认的 v4 紧凑格式。V1 的 v3 文件不改。
5. **提示词变更必须升版本或修订号。** 静态前缀、类别列表、输出格式或数据行格式变化时，更新提示词版本/哈希，并使相关分类缓存失效。
6. **标签来源不得混用。** 零样本、分类头和相似检索的预测不能自动成为训练标签；训练默认只使用 LLM 暂定标签与人工标签。修正 LLM 标签时保留原始来源与确认记录。
7. **先正确使用缓存，再谈提速。** 缓存键必须覆盖输入、模型/提示词/类别版本等会改变结果的字段。不要为了命中率复用语义上不同的结果。
8. **性能结论必须有证据。** 未测量前使用“目标”“待验证”等表述。不要在 README 或界面中放虚构的吞吐、准确率、成本或提升百分比。
9. **界面只能展示真实状态。** 空状态不得填入编造的数据；未接入的按钮保持禁用并标明“尚未接入”，直到实际处理器、错误状态与取消路径都已实现。
10. **不要绕过审批或沙箱。** 不提交本地 NuGet 源、离线缓存、临时脚本或本机环境修补配置到仓库；需要新依赖时只改项目依赖声明。

## 每件事写到哪里

下表同时适用于当前骨架和后续实现。实现时再创建相应目录与类型，不要为了占位创建无内容的文件。

| 要做的事 | 主要文件位置 | 测试或配套位置 | 必须同步的文档 |
| --- | --- | --- | --- |
| 类别字段、默认类别、类别规则 | `src/BilibiliTagExtract.Core/Categories/` | `tests/BilibiliTagExtract.Tests/` 中增加类别测试 | 架构“类别模型” |
| 纯分类规则、标签来源策略、kNN 投票、校准计算 | `src/BilibiliTagExtract.Core/Classification/` | 对应的 Core 单元测试 | 架构、相关 ADR |
| V1 JSON 导入与规范化 | `src/BilibiliTagExtract.Infrastructure/Import/V1HistoryImporter.cs`；不要写入 V1 目录 | 合成 JSON 测试 | 架构、开发指南、路线图 |
| SQLite 连接、模式、迁移、仓储 | `src/BilibiliTagExtract.Infrastructure/Storage/BilibiliStore.cs`、`VectorBlob.cs` | 临时目录数据库测试 | 实现状态、开发指南 |
| embedding 文本模板与哈希 | `src/BilibiliTagExtract.Core/Embeddings/EmbeddingTextBuilder.cs` | 文本规范化与哈希稳定性测试 | 架构、实现状态 |
| ONNX 会话、分词器、模型清单与批处理 | `src/BilibiliTagExtract.Infrastructure/Embeddings/OnnxEmbeddingService.cs`、`EmbeddingModelLocator.cs` | 模型冒烟测试；模型文件不入库 | 架构、ADR-0003、实现状态 |
| 零样本与类别原型 | `src/BilibiliTagExtract.Core/Classification/`、`Infrastructure/Classification/ZeroShotService.cs` | 零样本测试 | 实现状态、性能说明 |
| 向量持久化、精确检索、ANN 评估 | `src/BilibiliTagExtract.Infrastructure/Retrieval/VectorSearchService.cs`；纯算法在 `Core/Embeddings/VectorMath.cs` | 余弦、Top-K 测试 | ADR-0003、性能说明、实现状态 |
| 向量地图（PCA） | `Core/Embeddings/EmbeddingMapProjector.cs`、`Infrastructure/Retrieval/VectorMapService.cs`、`App/Controls/VectorMapControl.cs`、`App/Views/VectorMapPanel.axaml` | 投影与地图服务测试；无头渲染检查 | 实现状态、性能说明 |
| LLM 请求、封面下载/缩放、响应解析、重试与缓存 | 纯解析与提示词在 `Core/Llm/V3VisionPrompt.cs`；网络与图片处理在 `Infrastructure/Llm/` | 提示词、解析器、缓存键、HTTP 与封面测试；真实调用需显式启用 | v3-vision 文档、ADR-0005、实现状态 |
| 训练数据集、分类头、评估、模型产物 | `Infrastructure/Training/TrainingService.cs`；产物在 `<数据目录>/models/` | 标签筛选、切分、指标、应用测试 | ADR-0004、性能说明、实现状态 |
| 应用路径与本地配置 | `src/BilibiliTagExtract.Infrastructure/Storage/AppPaths.cs` | `AppPathsTests` | 安全与隐私 |
| Avalonia 页面与交互 | `src/BilibiliTagExtract.App/Views/`、`ViewModels/`；导航在 `MainViewModel.cs` | 至少编译检查；必要时用无头渲染检查 | 开发指南、README 状态 |
| 主题、颜色、字体与控件样式 | `src/BilibiliTagExtract.App/Styles/Theme.axaml`、`Controls.axaml` | 逐页渲染检查对比度与溢出 | 开发指南界面约定 |
| 重大技术选择 | 新增 `docs/decisions/NNNN-*.md`，并更新索引 | ADR 中写清备选方案与代价 | 架构与 README 的入口链接 |
| 操作步骤、构建、测试与依赖 | `docs/development.md` | 验证命令可执行 | README 命令同步 |
| 性能目标、基准与结果 | `docs/performance.md` | 基准项目与结果文件 | ADR 与路线图中的目标同步 |
| 发布范围与验收 | `docs/roadmap.md` | 每个里程碑完成后补验证记录 | README 当前状态 |

## 写文档的要素与口径

新增或改写文档时，按适用性包含以下内容：

1. **目的与读者**：这份文档解决什么问题、谁需要读。
2. **状态与日期**：区分“已实现”“已决策”“计划”“待验证”；日期使用 `YYYY-MM-DD`。
3. **范围**：写清包含与不包含的内容。
4. **事实依据**：命令、测试结果、版本号、官方链接或有日期的本地观察。不要把推断写成事实。
5. **决策与后果**：重大决策写入 ADR；至少包含背景、决策、备选方案、代价与后续条件。
6. **可执行步骤**：命令、路径、前置条件与预期结果。
7. **注意事项与未决项**：已知限制、失败模式、回滚方式、需要用户确认的问题。

语言要求：

- 用直接、可核对的陈述。不要用“极致”“革命性”“全面领先”“完美解决”等夸大表述。
- 没有测量就写“尚未测量”或“目标”；写了数字就注明来源、环境与统计口径。
- 新增命令先实际运行；无法在本机验证的步骤要明确标为“未验证”。
- UI 截图只使用空数据或合成数据，文件名与说明写清是骨架还是最终界面。
- 修改行为时同步文档；只改文档时不要声称改了程序。

## 改完后的最低检查

在仓库根目录执行并记录结果：

```powershell
dotnet build BilibiliTagExtractV2.slnx --no-restore
dotnet test BilibiliTagExtractV2.slnx
git status --short
git diff --check
```

另外确认：

- 没有把 V1 路径、个人历史、API Key、Cookie、数据库、模型权重或真实封面加入暂存区；
- 新页面在默认窗口大小和最小窗口（当前为 900×620）下没有遮挡；侧栏折叠/展开两种状态都要检查；
- 新增依赖只出现在项目文件/集中版本文件中，没有本地路径或离线源；
- 改动涉及的文档与 ADR 已更新；
- 若环境限制导致某个命令不能执行，在交付说明中区分“未运行”“环境受阻”和“测试失败”，不要用未验证的结论代替结果。

## 提交约定

- 提交信息用祈使句概括改动，例如 `feat: add vector search`、`docs: record LLM provider decision`、`fix: correct grid layout`。
- 一个提交解决一件事；大型改动拆成可构建的步骤。
- 未经用户明确要求，不重写已有提交历史，不改仓库可见性，不添加许可证。
