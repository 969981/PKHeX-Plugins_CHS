# PDFsharp vs PdfSharpCore：历史与核心差异

在 C# 生态中，你经常会看到 `PDFsharp` 和 `PdfSharpCore` 这两个名字极其相似的库。了解它们的关系，就能明白为什么像 PKHeX 这样现代的 C# 项目会选择使用 `PdfSharpCore`。

## 1. 原版：PDFsharp
**PDFsharp** 是由 *empira Software GmbH* 开发和维护的最正统、老牌的开源 PDF 库。

- **历史背景**：诞生于 .NET Framework 时代（近 20 年历史）。
- **底层依赖问题**：在很长的一段时间里（1.50 及更早版本），PDFsharp 是**强依赖于 Windows 操作系统**的。它的文字渲染、图像处理和图形绘制严重依赖于 Windows 的底层 GDI+（即著名的 `System.Drawing.Common` 库）或者是 WPF 引擎。
- **跨平台困境**：当整个微软生态向 .NET Core 和 .NET 5/6+ 转型，主打“跨平台（Linux、macOS、Docker）”时，原版 PDFsharp 陷入了尴尬的境地。微软在 .NET 6 之后正式宣布 `System.Drawing.Common` 仅支持 Windows，在这之上运行 Linux 容器会直接抛出平台不支持的异常（`PlatformNotSupportedException`）。这导致原版 PDFsharp 在很长一段时间内无法在 Linux/Mac 环境下正常使用。

## 2. 社区救星：PdfSharpCore
**PdfSharpCore** 是开源社区为了解决原版 PDFsharp 无法跨平台的问题，而硬生生“Fork（派生）”并魔改出来的一个分支版本。

- **核心改变**：社区开发者动手剔除了原版中所有关于 `System.Drawing.Common`（Windows GDI+）的依赖。
- **引入替代品**：他们引入了完全跨平台、纯 C# 实现的现代图像库 **`SixLabors.ImageSharp`** 和字体解析库，来接管之前由 Windows 底层负责的图像绘制和文字渲染工作。
- **巅峰时期**：在 .NET Core 2.1 到 .NET 7 这个跨平台大爆发的阶段，由于原版官方迟迟没有推出好用的全平台版本，**`PdfSharpCore` 成为了几乎所有需要跨平台生成 PDF 的 .NET 开发者的唯一选择**。当前您的项目（PKHeX 插件生态）使用的正是它。

## 3. 当前的生态现状 (2024 - 今)

虽然 `PdfSharpCore` 功不可没，但目前的情况发生了微妙的转变：

1. **原版 PDFsharp 杀回来了**：
   官方终于在前两年推出了彻底重构的 **PDFsharp 6.x**。官方版 6.x 终于摆脱了 Windows 依赖，他们现在也有一套自己的跨平台渲染机制了。
2. **PdfSharpCore 开始显露颓势**：
   由于是社区维护，`PdfSharpCore` 更新变慢了。最典型的隐患是：它固化依赖了一个**带有已知安全漏洞的旧版本 `SixLabors.ImageSharp` (1.0.4)**（这也是之前您在插件加载修复文档中注意到的那个安全警告！因为 ImageSharp 后来改了商业授权协议变成了收费库，PdfSharpCore 就不敢随意升级依赖了）。

## 💡 总结与建议

| 特性 | **PDFsharp (官方)** | **PdfSharpCore (社区)** |
| :--- | :--- | :--- |
| **出身** | 官方正统，近期升级到了 6.x | 社区派生，为解决跨平台而生 |
| **底层依赖** | 早期依赖 Win GDI+，6.0 后自研跨平台 | 依赖 `SixLabors.ImageSharp` |
| **跨平台性** | 旧版(1.50)仅限Win，新版(6.x)全平台 | 全平台（Linux/Mac/Windows 均可） |
| **活跃度** | 官方持续大力维护中 | 更新缓慢，有旧版依赖包的漏洞隐患 |

**针对 PKHeX-Plugins 项目：**
- **当前状态**：使用 `PdfSharpCore` 是历史遗留也是早年最正确的选择，保证了跨平台兼容。
- **未来重构方向**：鉴于 `PdfSharpCore` 带来的 `SixLabors.ImageSharp 1.0.4` 安全漏洞和体积冗余，**长远来看建议迁移**：
  - 如果只需要简单的合并替换，建议迁回正统且已经支持跨平台的 **PDFsharp 6.x**。
  - 如果有很多复杂的排版操作和盒子报告，强烈建议直接迁移到现代化的 **QuestPDF**。
