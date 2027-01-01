# 实现状态

状态日期：2027-01-01。
本文记录代码实际做到什么，以及它与架构设计、路线图的差异。设计目标仍以 [architecture.md](architecture.md) 和 ADR 为准，但不要假设尚未完成的部分已经存在。

## 已实现

### 本地存储与数据

- `Microsoft.Data.Sqlite` 11.0.1，模式版本 1，WAL。
- 首次启动自动建库、迁移并写入 12 个起始类别。
- `BilibiliStore` 提供类别、视频、标签、embedding、统计和设置访问。
- 数据目录默认由 `AppPaths` 计算，可用 `BILITAGE_V2_DATA_DIR` 覆盖。

### V1 合并 JSON 导入

- `V1HistoryImporter` 只读解析 V1 `merged_history_with_tags.json` 数组。
- 仅保留 `business=archive` 且 `bvid` 非空的记录；同一文件内重复 BV 以后一条为准。
- 兼容字符串数组和 `{tag_name}` 对象数组两种 `detail_tags`。
- 导入写入 V2 SQLite；不修改 V1 目录。视频库支持按标题、BV 号、分区搜索并最多显示 200 条。

### 类别管理

- 支持新增、编辑名称/描述/颜色。
- 名称唯一、忽略大小写；名称长度 1–24；名称不能含换行、顿号、竖线；描述最长 500 字符。
- 系统兜底“其他”（`system-other`）不能改名或归档；可以编辑描述和颜色。
- 类别归档已写入存储层，但当前界面未提供归档按钮。

### Embedding 与零样本

- `OnnxEmbeddingService` 使用 `Microsoft.ML.OnnxRuntime` 1.32.0 与 `Microsoft.ML.Tokenizers` 3.0.0，CPU 推理。
- 针对 BGE-small-zh-v1.5 的 ONNX 导出：WordPiece 分词、CLS 池化、L2 归一化、最长 512 token、批大小 16；不启用 GPU。
- 模型清单只通过目录文件约定识别，不读取任意模型架构；需要 `vocab.txt` 与 `model_quantized.onnx` 或 `model.onnx`。
- 视频文本模板 `video-text.v1` 只使用标题、分区、标签；标签去重后按 Ordinal 排序，最多 30 个，封面不进入 embedding。
- 模型权重不入库。设置页可保存模型目录；`BILITAGE_V2_EMBEDDING_MODEL_DIR` 可作为备选；默认目录为 `<应用数据>/models/bge-small-zh-v1.5`。
- `ZeroShotService` 只重算缺失或内容哈希变化的向量；类别原型按名称和描述生成。自动标签来源为 `zero_shot`，不覆盖 `manual` 或 `llm`。
- 真实模型在 17 条合成视频上完成了端到端运行；没有测量准确率、校准、GPU 加速或大样本吞吐。

### 相似视频

- `VectorSearchService` 取查询视频已保存的向量，对同模型向量做精确 Top-K（当前最多 10 条返回给界面，接口参数可到 100），排除查询自身。
- 检索不调用 LLM；不依赖当前是否加载着 ONNX 模型，使用查询视频已有向量的模型 ID。
- “采用最相似邻居的类别”把目标视频写成 `manual` 标签，并在 `source_ref` 记录 `similarity:<邻居视频ID>`。
- 当前每次检索都从 SQLite 读取同模型向量，没有常驻内存矩阵缓存、批量自动应用或 ANN。

### 界面

- 总览显示视频、类别、向量数量与后续路径状态。
- 视频库：文件选择导入、搜索、列表。
- 类别管理：列表、编辑、新增、保存。
- 智能分类：真实零样本运行、进度、取消和汇总。
- 相似视频：BV 号检索、Top-10 结果、采用最相似邻居类别。
- 分析：视频量、向量量、已归类数、平均原始分数、类别/来源/月份分布（原生进度条，不使用 LiveCharts2）。
- 设置：数据目录显示、模型目录编辑/选择/保存、模型状态。
- 总览、视频库、类别、智能分类、相似视频、分析、设置都已使用真实数据检查；模型训练页和 LLM 卡片仍是占位。

### 测试

- 20 个测试，覆盖类别/路径、文本模板、向量数学、V1 导入、SQLite 存储、零样本、相似检索与真实 ONNX 冒烟。
- 真实 ONNX 测试只在设置 `BILITAGE_TEST_MODEL_DIR` 时执行实际推理，否则直接返回。
- Debug 与 Release 构建均要求 0 警告、0 错误。CI 使用普通 `dotnet test`，当前环境的命名管道限制使它需直接运行测试程序，但 CI 运行通过。

## 与设计文档暂不一致的地方

1. **标签表承担“有效标签”角色。** 当前 `labels` 的 `origin` 支持 `manual`、`llm`、`zero_shot`、`model`、`similarity`；没有单独的 `predictions` 表、`runs` 表、`category_versions` 表、`model_artifacts` 表或 LLM 缓存表。训练过滤规则必须只接受 `manual` 和 `llm`。详细表结构以 `BilibiliStore.SchemaV1` 为准。
2. **零样本未做概率校准与低置信度阈值。** 界面显示原始余弦相似度；所有能输出分数的视频都会得到一个零样本有效标签。没有自动的“未分类”阈值。
3. **向量检索未常驻索引。** 当前每次查询从 SQLite 读取向量；内存矩阵快照和 ANN 评估尚未实现。
4. **可视化未使用 LiveCharts2。** 当前用 Avalonia 原生进度条显示分布；README 与路线图已相应注明。
5. **LLM 与分类头训练尚未实现。** `Microsoft.ML` 6.0.0 已引用，但训练、模型持久化、应用训练分类头、LLM 客户端、封面处理、LLM 缓存与提示词版本管理仍未落地。
6. **类别归档按钮未接线。** 存储层可归档非系统类别，界面只提供新增/编辑。
7. **视频库无分页。** 只显示最多 200 条匹配记录；需要搜索缩小范围。

## 下一阶段

1. 版本化 `prompts/v3-vision` 与纯解析器、请求体构造器。
2. DeepSeek/OpenAI 兼容多模态客户端：封面下载与缩放、批次、重试、失败分类、结果缓存；API Key 只从环境变量/会话读取。
3. 训练数据集（仅 `manual`/`llm`）、分层切分、ML.NET 线性分类头、指标、模型版本与过期策略；界面支持训练与应用当前模型。
4. 真实数据上的性能基准与验收；再决定是否引入内存索引、GPU 或 ANN。

发现此处状态与代码不一致时，先修文档；需要改变已记录的决策时，新增 ADR。
