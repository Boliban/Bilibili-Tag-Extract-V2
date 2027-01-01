# ADR-0005：通过 OpenAI 兼容多模态接口调用 DeepSeek

- 状态：已采纳
- 日期：2027-01-01
- 相关文档：[架构说明](../architecture.md)、[v3-vision 提示词契约](../prompt-v3-vision.md)

## 背景

用户指出 DeepSeek V4 已能识别图片，因此 V2 的 LLM 通道应直接使用 DeepSeek 的图像输入，而不是仅以标题文本作为降级方案。DeepSeek 官方文档在 2027-01-01 的“图像理解”页面写明：`deepseek-flash` 支持图片输入，旧的 `deepseek-v4-flash-vision-exp` 已下线，其请求由最新 Flash 模型承接；接口使用 OpenAI 兼容的 `image_url` 块，支持 base64 data URL。模型名与能力会变化，不能把文档日期当作永久事实。

## 决策

- LLM 客户端抽象为 OpenAI 兼容的 Chat Completions 调用；DeepSeek 是默认配置。
- 默认 Base URL `https://api.deepseek.com`，路径 `/chat/completions`，默认模型 `deepseek-flash`。Base URL、模型和是否启用图像输入可配置；更换端点时重新验证能力。
- API Key 只从 `DEEPSEEK_API_KEY` 环境变量读取；后续可改为操作系统凭据存储。密钥不写入仓库、日志或导出物。
- 封面先由本地下载、验证实际内容、缩放并转成 JPEG，再作为 base64 data URL 发送；默认不把 B 站 URL 交给服务端抓取，也不在首轮引入 Files API。
- 提示词按 ADR-0002 拆分为静态 `system` 与动态 `user`；每个条目的文本块后紧跟该条封面块。没有可用封面时明确记录“未提供”，不把文本模型结果当成已使用封面。
- 初始多图批次配置建议值为 5 条/请求；接入前用验证集比较 1/5/10 条的配对正确率、解析失败率、成本与延迟。多数指标不佳时默认退回单条请求。
- 结果缓存键包含模型、提示词正文哈希、类别集合哈希、文本哈希、封面内容哈希、图像模式与图像预处理版本。失败与部分结果不作为成功缓存。
- 只解析为类别枚举与结构化元数据，不执行模型输出中的代码或工具指令。失败区分空内容、截断、非法 JSON、缺序号、非法类别、图片错误、审核拒答和限流。

## 备选方案

| 方案 | 结论 |
| --- | --- |
| 只使用 DeepSeek 私有 SDK | 不选；会绑定提供商升级与 SDK 版本。用稳定 HTTP 契约并隔离供应商响应差异更易测试 |
| 只发标题、不使用封面 | 不满足用户要求；仅在无封面或模型不支持图像时作为明确记录的降级 |
| 直接把封面 URL 交给模型 | 首轮不选；B 站外链访问、防盗链与 URL 可达性不由本应用控制 |
| Files API | 首轮不选；引入跨请求文件状态、过期管理与额外 API。图不大时 base64 更简单 |
| 一条视频一次请求 | 作为批次实验不通过时的默认回退；不把多图批次的性能假设当作结论 |

## 后果

- 接口与模型名称可能随服务商升级变化；文档必须保留核对日期，实现要处理模型不支持图像、拒答与计费差异。
- 封面上传会产生额外网络请求、图片 token 与费用，不能把图片视为免费输入。
- 模型、提示词、类别或封面变化会使缓存失效；缓存设计必须覆盖这些字段。
- 默认不需要用户提供 B 站 Cookie；LLM 依赖是否可用由用户自己的 API Key 和端点决定。
- 当前尚未实现客户端、封面处理或外部请求；以上是已确认的接口边界。

## 参考

- 图像理解：<https://api-docs.deepseek.com/zh-cn/guides/vision/>
- JSON Output：<https://api-docs.deepseek.com/zh-cn/guides/json_mode/>
- V4-Flash-Vision-Exp 上线公告（2026-08-21，历史背景）：<https://api-docs.deepseek.com/zh-cn/news/news260821/>
