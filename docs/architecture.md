# 架构说明

状态：设计基线。日期：2027-01-01。
适用范围：V2 的核心分类、类别、向量检索、LLM 标注与训练功能。当前核心流程均已有实现；实际表结构、已知差异与限制见 [实现状态](implementation-status.md)。

## 1. 目标与边界

V2 的首要目标是让用户在自己的 B 站观看历史上维护一套可编辑的类别体系，并用三种可复用的方式获得类别：

1. 预训练 embedding 的零样本分类；
2. 带标题、封面、分区和标签的 LLM 提示词分类；
3. 用 LLM 暂定标签和人工修正训练的轻量分类头。

相似视频搜索独立于分类模型，直接复用已保存的向量和已有标签。所有功能默认在本机运行，只有调用 LLM 时把配置允许的字段和封面发送给所选服务商。

首轮核心范围内的内容：

- 导入 V1 生成的 `merged_history_with_tags.json`；
- 类别的新增、编辑、归档与取舍；
- embedding 生成、缓存、零样本分类和相似检索；
- 使用 DeepSeek 或兼容接口的 `v3-vision` 标注；
- 训练、评估和启用线性分类头；
- 类别分布、来源、置信度和时间趋势分析。

首轮不包含：

- B 站历史合并、登录 Cookie、再次抓取详细标签和 CSV 统计；
- 多标签分类、多用户、云同步、移动端或 Web 端；
- 微调 embedding 模型；
- 在没有基准结果前引入 ANN 向量库、分布式服务或消息队列；
- 安装器、自动更新、遥测和遥测数据上传。

## 2. 技术栈

| 层 | 选择 | 状态与说明 |
| --- | --- | --- |
| 语言与运行时 | .NET 10（`net10.0`）、C# | 已落地；版本由 `global.json` 约束 |
| 桌面 UI | Avalonia 12.2.2、Fluent2 主题 | 已落地；视图使用编译绑定 |
| MVVM | CommunityToolkit.Mvvm 8.4.2 | 已落地；导航项和页面使用 `ObservableObject` |
| 测试 | xUnit v3 4.0.4、Microsoft.Testing.Platform | 已落地；6 个测试 |
| 存储 | SQLite（候选包 `Microsoft.Data.Sqlite`） | 计划；先使用单文件、WAL |
| Embedding | ONNX Runtime（候选包 `Microsoft.ML.OnnxRuntime`） | 计划；CPU 为基线，GPU 执行提供程序作为可选优化 |
| 分词 | `Microsoft.ML.Tokenizers` 的 BERT WordPiece 支持，具体 API 在接入时验证 | 计划 |
| 训练 | ML.NET 的线性多分类器 | 计划；只训练分类头 |
| 图表 | LiveCharts2 的 Avalonia 适配包 | 计划；接入前验证与 Avalonia 12.2 的兼容性 |
| LLM | 兼容 OpenAI Chat Completions 的多模态 HTTP 接口 | 计划；DeepSeek 默认模型 `deepseek-flash` |

候选包的版本是 2027-01-01 在 nuget.org 上看到的最新稳定版，不代表已经验证了互相兼容或与当前代码兼容。实现时先在集中版本文件中锁定，再运行测试与基准。

## 3. 项目边界与依赖方向

```text
            ┌───────────────────────────────┐
            │ BilibiliTagExtract.App        │
            │ Avalonia 视图、视图模型、组合根 │
            └──────────────┬────────────────┘
                           │
             ┌─────────────┴─────────────┐
             ▼                           ▼
┌──────────────────────────┐   ┌────────────────────────────────┐
│ BilibiliTagExtract.Core  │   │ BilibiliTagExtract.Infrastructure │
│ 领域模型、纯算法、端口接口 │◄──│ SQLite、ONNX、LLM、训练实现       │
└──────────────────────────┘   └────────────────────────────────┘
```

当前 Infrastructure 已引用 Core 并包含 SQLite、导入、ONNX 与检索实现；App 通过 `AppServices` 组合这些实现并注入视图模型，不把 SQL、HTTP 或 ONNX 细节写进视图。

Core 不依赖 Avalonia、SQLite、HTTP 或 ONNX。这样可以单独测试文本规范化、输出解析、标签策略、余弦计算和投票逻辑。Infrastructure 负责 I/O 和第三方库，所有外部调用都要支持取消与可观察错误。

测试项目当前覆盖 Core 与 Infrastructure 的纯逻辑。需要外部模型或网络的测试必须显式启用，不能成为默认测试套件的前置条件。

## 4. 数据流

### 4.1 导入与规范化

输入是 V1 的合并数组 JSON。首轮只导入 `business == "archive"` 的记录，按 `bvid` 去重。字段至少包括：

- `bvid`、`title`、`tag_name`（分区名）、`cover`、`detail_tags`、`view_at`；
- 可选：`author_name`、`duration`、`cid`、`uri`。

`detail_tags` 需要兼容 V1 的两种写入形式：字符串数组，以及 `{ "tag_name": "..." }` 对象数组。这个兼容性由导入器的合成夹具覆盖，不直接照搬 V1 的转换器实现。

导入过程只读源文件，把规范化结果写入 V2 的 SQLite。重复导入同一 BV 时更新元数据，不创建重复视频记录；已存在的 embedding 与标签是否保留由内容哈希和用户选择决定。任何情况下都不向 V1 目录写入。

```mermaid
flowchart LR
    A[V1 合并 JSON] -->|只读| B[导入与字段规范化]
    B --> C[(SQLite: videos / video_tags)]
    C --> D[文本模板与哈希]
    D --> E[ONNX embedding 批次]
    E --> F[(SQLite: embeddings)]
    F --> G[内存精确检索矩阵]
```

### 4.2 Embedding 与分类

embedding 的文本只包含标题、分区和标签，不包含封面、观看时间、作者或观看进度。文本模板必须有版本号，例如：

```text
标题：{title}
分区：{partition}
标签：{tag1}，{tag2}，...
```

空字段使用统一占位符；标签先去空白、去重，再按稳定顺序拼接。标签顺序变化不应无故改变内容或缓存命中。模板版本、规范化规则或 embedding 模型变化都会改变 `text_hash`，从而触发重新生成。

视频向量与模型标识一起保存。模型清单至少描述：模型 ID、修订号、向量维度、最大 token 数、分词器、池化方式（候选模型采用 CLS）、是否 L2 归一化、文件哈希和许可证信息。候选起始模型是 [`BAAI/bge-small-zh-v1.5`](https://huggingface.co/BAAI/bge-small-zh-v1.5)：上游模型卡标注 MIT 许可、24M 参数、512 维向量、最大 512 token。上游仓库不直接提供可直接使用的 ONNX 产物，ONNX 版本需要自行导出或采用可核验的转换产物；模型权重不进入 Git。

生成 embedding 时按长度排序后分批送入 ONNX Runtime，减少填充浪费；当前批大小为 16。CPU 是默认路径；CUDA 或 DirectML 尚未实现，是否引入取决于实测。

### 4.3 零样本分类

每个类别由名称和描述构造一个或多个类别原型文本，用同一个 embedding 模型编码并归一化。视频向量与类别原型的点积等价于余弦相似度。

零样本得分是“视频与类别描述有多接近”的信号，不等于概率。当前实现直接保存并显示原始余弦相似度，尚未做校准或低置信度阈值；“其他”只作为普通类别和 LLM 兜底。后续校准与阈值仍按设计目标评估。

“其他”是 V3 提示词的兜底类别，V2 保留一个系统兜底类别 `其他`（稳定 ID 可为 `system-other`），不因用户创建新类别而消失。零样本的“未分类”和 LLM 的“其他”含义不同，分别记录。类别名称、描述或列表变化时，只重算类别原型与零样本得分；视频向量仍可复用。

### 4.4 相似视频与邻居归类

向量以归一化 FP32 存储。默认使用所有视频中与当前 embedding 模型匹配、哈希有效且未失效的行，构建连续的内存矩阵。查询时计算点积、维护 Top-K 小顶堆；若查询视频自身在索引中，应排除自身。排序需要处理同分情况，返回结果必须稳定可复现。

对邻居做类别建议时：

1. 只取具有有效最终标签的邻居；
2. 使用正相似度作为权重，加权方式与指数在验证集上确定；
3. 如果最高票数占比或最高相似度低于阈值，不给出自动建议；
4. 建议写入预测表并记录邻居、权重、阈值和索引版本，不覆盖人工标签。

当前实现中，用户可以对一条查询点击“采用最相似邻居的类别”，结果写为 `manual` 标签并记录 `source_ref=similarity:<邻居ID>`。自动写入、批量建议与阈值评估尚未实现。

```mermaid
flowchart LR
    Q[查询视频] --> E[已有向量]
    E --> I[内存矩阵/精确 Top-K]
    I --> N[带标签的邻居]
    N --> V[加权投票与阈值]
    V --> S[归类建议/人工接受]
    E -.不调用.-> X[Embedding 模型]
    N -.不调用.-> L[LLM]
```

### 4.5 LLM 多模态标注

LLM 通道读取 V2 的 `v3-vision` 提示词，详情见 [prompt-v3-vision.md](prompt-v3-vision.md)。默认服务为 DeepSeek：

- Base URL：`https://api.deepseek.com`；
- 路径：`/chat/completions`；
- 模型：`deepseek-flash`（2027-01-01 官方图像理解文档标注其支持图像输入）；
- 认证：`DEEPSEEK_API_KEY` 环境变量，之后可改为操作系统凭据存储；
- 请求：OpenAI 兼容 `messages.content` 块数组，封面在下载、验证和缩放后以 `data:image/jpeg;base64,...` 发送；
- 输出：V3 的 `{"results":[{"i":1,"c":"类别"}]}`，客户端校验序号与类别。

提示词拆成两部分：稳定规则放在 `system` 消息的最前面，用户附加要求紧随其后；数据文本、标题和封面块放在 `user` 消息中。每个条目的文本块之后紧跟该条封面图片，图片顺序与条目序号一一对应。用户正文不包含时间戳、批次号或不稳定字段，以便服务端复用静态前缀。

封面获取顺序：

1. 读取或下载 B 站封面，限制大小、超时与重定向次数；
2. 校验图片实际内容，解码后缩放并转成 JPEG（计划最长边 512 px，保持比例）；
3. 以内容哈希缓存处理后的缩略图，不把原始大图反复上传；
4. 发送时使用 data URL，并在请求元数据中记录“使用了封面”或“封面不可用/未启用”。

默认不启用 Files API，也不把 B 站 URL 直接交给模型服务下载：前者增加跨请求状态，后者受外链访问和防盗链影响。若以后需要节省重复上传带宽，可在 `Infrastructure/Llm` 中增加可替换的封面提供者，不改变提示词契约。

当前实现批次大小可配置（1–20，默认 5），每条图文配对清楚；批次失败时二分拆批重试到单条。当前按批顺序发送，没有并发或退避，真实模型上的批次对比仍是待做验证。

响应处理：

- 空 `content`、非法 JSON、序号缺失、重复或越界、类别不在枚举内、图片未通过审核等，都进入可观察的失败状态；
- 截断（`finish_reason = length`）时拆批重试；普通网络/限流错误使用有上限的指数退避；
- 每个请求记录模型、提示词哈希、类别集合哈希、批次输入哈希、是否使用封面、重试次数和用量信息，不记录 API Key；
- LLM 返回的类别默认保存为暂定标签（`origin=llm`），供人工复核与训练使用，不伪装成人工标签。

### 4.6 训练分类头

embedding 模型保持冻结。分类头以视频向量为输入；当前实现使用 ML.NET `SdcaMaximumEntropy` 多项逻辑分类头，只支持 512 维 BGE 向量，测试集报告准确率与宏平均 F1。训练与激活流程如下：

```mermaid
flowchart LR
    L[LLM 暂定标签 + 人工标签] --> D[去重与标签策略]
    D --> S[分层切分 train/val/test]
    S --> T[训练线性分类头]
    T --> E[验证：准确率/宏 F1/对数损失]
    E --> C[校准与阈值]
    C --> M[不可变模型版本]
    M --> A[用户启用为当前模型]
```

训练默认只读取有效标签为 `origin=llm` 或 `origin=manual` 的视频。零样本、分类头和相似检索产生的结果不是训练真值；用户接受模型预测时，把确认后的标签以 `origin=manual` 写入，并在原始预测上保留来源关联。数据按类别分层切分，测试集在使用前不可参与调参；可选按 `view_at` 的时间切分用于检查跨时间泛化。

指标至少报告总体准确率、宏平均 F1、对数损失、每类精确率/召回率/F1 与混淆矩阵。类别不平衡时报告每类样本数，并考虑类别权重。训练产物是不可变版本；类别集合、标签策略、数据指纹或 embedding 模型变化后，模型标记为过期，不能静默替换当前模型。

## 5. 存储模型

数据库默认位于 `%LOCALAPPDATA%\BilibiliTagExtractV2\bilitage.db`（Windows），其他系统由 `AppPaths` 解析本地应用数据目录。`BILITAGE_V2_DATA_DIR` 可以覆盖数据根目录。模型、封面缓存、日志和备份是数据根目录下的独立子目录，不写入仓库。

计划采用 SQLite WAL 模式、外键、参数化语句和显式事务。模式变更通过版本化迁移执行，不在启动时静默改表。

以下是设计目标表；当前实际模式版本 2 包含 `schema_migrations`、`categories`、`videos`、`video_tags`、`embeddings`、`labels`、`settings`、`llm_cache`、`model_artifacts`，其中 `labels` 保存所有来源的有效标签。`predictions`、`runs`、`category_versions` 仍是设计扩展。实际列以 `BilibiliStore.SchemaV1` 与 `MigrationV2` 为准，差异见 [实现状态](implementation-status.md)。

| 表 | 作用 | 关键字段 |
| --- | --- | --- |
| `schema_migrations` | 模式版本 | `version`、`applied_at` |
| `videos` | 视频主数据 | `id`、`bvid` 唯一、`title`、`partition_name`、`cover_url`、`view_at`、`duration_seconds`、`author_name`、`imported_at`、`source_file` |
| `video_tags` | 标签明细，便于筛选 | `video_id`、`position`、`tag` |
| `categories` | 用户类别与系统兜底 | `id`、`name`、`description`、`color_hex`、`sort_order`、`created_at`、`updated_at`、`archived_at`、`is_system` |
| `category_versions` | 类别集合快照，用于解释分类结果 | `id`、`hash`、`snapshot_json`、`created_at` |
| `embeddings` | 视频向量缓存 | `video_id`、`model_id`、`dimension`、`text_hash`、`vector`（归一化 FP32 小端 BLOB）、`created_at` |
| `runs` | 导入、分类、标注、训练任务 | `id`、`kind`、`status`、`started_at`、`finished_at`、`config_hash`、`metrics_json`、`error` |
| `predictions` | 候选结果与来源 | `id`、`run_id`、`video_id`、`method`、`category_id`、`score`、`confidence`、`model_version`、`prompt_version`、`metadata_json`、`created_at` |
| `labels` | 每个视频的有效标签 | `video_id` 主键、`category_id`、`origin`（`manual` / `llm`）、`source_prediction_id`、`confirmed_at`、`updated_at` |
| `model_artifacts` | 训练产物与指标 | `id`、`kind`、`version`、`artifact_path`、`embedding_model_id`、`category_set_hash`、`dataset_hash`、`metrics_json`、`status`、`created_at`、`activated_at` |
| `llm_cache` | LLM 结果缓存 | `cache_key` 主键、`result_json`、`model`、`prompt_hash`、`created_at` |

索引至少包括：`videos(bvid)` 唯一、`video_tags(video_id)`、`predictions(video_id, method)`、`labels(category_id, origin)`、`embeddings(model_id)`。是否还保留其他索引由实际查询与基准决定。

`category_versions` 的哈希与运行、预测、训练产物关联。旧预测即使遇到类别改名或归档，仍能通过快照解释当时使用的类别列表。

## 6. 类别模型

类别包含稳定 ID、显示名称、描述、颜色、排序和归档时间。ID 不随重命名改变；名称在未归档类别中唯一（比较时去除首尾空白并忽略大小写）。颜色只是展示信息，不参与分类。

系统兜底类别 `其他` 为 V3 提示词保留，不能删除或改名；可以调整描述与颜色。其他类别由用户新增、编辑与归档。归档类别不再进入提示词、零样本原型或新训练，但旧标签和预测仍保留引用。

类别描述写入零样本原型并影响 LLM 的类别语义。修改名称或描述后要生成新的类别快照，并使相关零样本结果、LLM 缓存键和训练产物状态失效；视频 embedding 默认保留。

## 7. 提示词与版本

提示词版本标识为 `v3-vision`，当前修订只存在于设计文档中。运行时提示词应作为版本化资源放在 `prompts/`，由代码读取或编译为资源；不要从 `docs/` 动态读取。每次修改静态前缀、类别列表顺序、字段定义、图片配对说明或输出格式，都必须提升修订号并写入变更记录。

LLM 缓存键由至少以下内容组成：提示词内容哈希、模型标识、类别集合哈希、批次内每条文本哈希、每条封面内容哈希（或“无封面”）、图像预处理版本和输出模式。不包含 API Key、请求时间或运行 ID。

## 8. 界面信息架构

| 导航 | 作用 | 当前骨架 |
| --- | --- | --- |
| 总览 | 数据量、向量量、类别数与处理入口 | 空数据概览与流程说明 |
| 视频库 | 导入、搜索、筛选、查看单条视频 | 工具条与空状态 |
| 类别管理 | 编辑类别名称、描述、颜色与排序 | 12 个只读起始类别 |
| 智能分类 | 选择零样本、LLM 或已训练分类头 | 两种方式的输入输出说明 |
| 相似视频 | 输入 BV 或选择视频，查看 Top-K 邻居与建议 | 空状态 |
| 模型训练 | 选择标签来源、训练、评估、启用 | 流程与指标占位 |
| 分析 | 类别分布、时间趋势、来源分布、置信度与校准 | 四个图表槽位，无假数据 |
| 设置 | 数据目录、模型、接口与版本 | 只读路径和设计值 |

界面使用左侧导航和右侧内容区，主色为深绿灰与青绿色，B 站粉仅作品牌点缀。新增页面沿用 `PageViewModel` 与 `ViewLocator` 命名约定，在 `MainViewModel` 注册。所有长任务在后台运行并显示进度、取消和错误；UI 线程不执行模型推理、网络请求或批量数据库操作。

当前界面补充：侧栏支持 236 px 展开 / 92 px 折叠；窗口最小 900×620；视频库以 24 条/页在卡片与紧凑列表间切换，列表读取封面地址与标签但封面不持久化；相似检索最多取前 100 条，10 条/页；分类与分析页共用 PCA 向量地图面板，默认最多 1500 点。地图是只读可视化，不参与模型计算，显示开关与最多点数保存在 `settings` 表中。

图表接入时优先保证可读性：显示样本数、时间范围和数据来源；分布图不截断坐标轴误导比较；明确空状态与“数据不足”状态；分析查询不触发 LLM 或 embedding。

## 9. 性能与并发

详见 [performance.md](performance.md)。核心结构是：

- 视频文本与模型不变时复用 embedding；
- 类别变化时只重算类别向量和得分；
- 相似检索只比较已有向量；
- LLM 静态前缀置于最前，数据与图片放在后面；
- 后台任务使用有界并发、批处理和取消令牌；
- 内存中的精确矩阵避免把当前规模的数据搬到另一个服务。

## 10. V1 迁移与兼容性

| V1 内容 | V2 处理 |
| --- | --- |
| `merged_history_with_tags.json` | 首轮输入格式；按字段映射，不反向修改文件 |
| `detail_tags` 字符串/对象兼容 | 由独立导入器实现，合成夹具测试 |
| v3 提示词 | 以 `v3-vision` 扩展，保留输出数组格式与判定规则；V1 v3 不改 |
| V1 当前默认 v4 提示词 | 不沿用；这是用户明确选择 |
| 预匹配规则与编辑器 | 暂不进入首轮核心；后续可评估作为确定性前置层 |
| 标签抓取、登录 Cookie、风控退避 | 首轮不包含；相关经验供后续标签补全功能参考 |
| 历史合并、CSV 统计 | 首轮不包含；输入使用 V1 已合并结果 |
| 配置中的 API Key、Cookie | 不复制到 V2；V2 只从环境变量/凭据存储读取 |

## 11. 未决项

以下事项没有在本阶段确定，实现前需要验证或由用户决定：

- 数值性能目标与参考机结果（见性能文档）；
- 候选 ONNX 模型的导出方式、量化程度、许可证文件与可复现的文件哈希；
- 多图批次、标题注入与 v3-vision 的实际效果，以及在验证集上的准确率、成本和延迟；
- 分类头训练器的最终选择与类别不平衡处理；
- 分类头、提示词、缓存和 ANN 的引入阈值；
- 仓库开源许可证；
- 如果后续要求 V2 替代 V1 的全部历史管理功能，标签抓取与统计的排期和边界。
