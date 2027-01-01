# ADR-0001：桌面技术栈采用 .NET 10 + Avalonia

- 状态：已采纳
- 日期：2027-01-01
- 相关文档：[架构说明](../architecture.md)、[开发指南](../development.md)

## 背景

V1 是 C#/.NET 命令行程序，用户要求 V2 提供图形界面，并把性能放在第一位。目标功能同时需要 SQLite、本地 ONNX embedding 推理、ML.NET 训练、HTTP 调用和图表。用户在本轮直接选择了 .NET 10 + Avalonia。

## 决策

- 使用单一 .NET 10 C# 解决方案，分为 Core、Infrastructure、App 与测试项目。
- UI 使用 Avalonia 12.2.2 和 Fluent2 主题，MVVM 使用 CommunityToolkit.Mvvm 8.4.2。
- 保持 Core 不依赖 UI 或基础设施；App 作为组合根，视图采用编译绑定。
- 后续存储、向量、训练和图表分别使用 SQLite、ONNX Runtime、ML.NET 与 LiveCharts2 的适配包。
- 首轮只在 Windows 上验收；跨平台目标由 Avalonia 提供，不在没有验证时声称已支持 Linux/macOS。

## 备选方案

| 方案 | 优点 | 未选原因 |
| --- | --- | --- |
| .NET 10 + WPF | Windows 桌面生态成熟、控件与图表选择多 | 仅 Windows，不能满足后续跨平台目标 |
| Python + PySide6 | AI 生态直接，原型快 | 与 V1 的 C# 代码和类型系统分离，需要两套运行时；打包和性能调优成本更高 |
| Web 前端 + 本地服务 | 可视化生态丰富 | 需要额外进程、通信和安全边界，增加首轮复杂度 |

Avalonia 的代价是第三方控件/图表兼容性与 WPF 不同，早期需要逐页验证布局和无头渲染。已在当前骨架中验证应用与 8 个页面可构建并渲染；Linux/macOS 尚未验证。

## 后果

- 可以继续使用 C# 类型与 .NET 工具链，同时保持 UI 与算法分层。
- 性能瓶颈主要在 ONNX 推理、向量比较、SQLite 批量操作和 HTTP 并发；这些都可以在进程内优化，不依赖跨进程通信。
- 新依赖必须验证与 Avalonia 12.2.2 / .NET 10 的兼容性，并更新集中版本文件。
- 若未来要求原生移动端或跨平台发布包，需要另立决策评估打包和原生库支持。
