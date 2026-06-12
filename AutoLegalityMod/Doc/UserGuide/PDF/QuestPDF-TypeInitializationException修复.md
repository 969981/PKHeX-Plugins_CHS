# QuestPDF TypeInitializationException 修复说明

更新时间: 2026-06-12

## 问题描述

PDF 导出使用 `QuestPDF` 时，初始化阶段可能抛出：

```text
The type initializer for 'QuestPDF.Settings' threw an exception.
```

当前版本中的表现是：

- `PDF 文档` 选项被禁用
- Tooltip 显示不可用原因
- 不再自动回退到其他 PDF 实现

## 根因

`QuestPDF.Settings` 的静态初始化依赖原生库：

- `QuestPdfSkia.dll`
- `qpdf.dll`
- `zlib1.dll`
- `libgcc_s_seh-1.dll`
- `libstdc++-6.dll`
- `libwinpthread-1.dll`

如果这些文件未被 `PluginLoadContext` 正确解析，初始化就会失败。

## 当前修复方案

### 1. 独立部署 `QuestPDF.dll`

`QuestPDF.dll` 不通过 Costura 嵌入，而是以独立文件形式随插件部署。

### 2. 部署 `.deps.json`

`AutoModPlugins.deps.json` 必须与插件 DLL 同目录，以便 `AssemblyDependencyResolver` 解析托管依赖和原生库路径。

### 3. 部署原生运行时目录

必须复制：

```text
runtimes/win-x64/native/
```

### 4. 启动前探测

`QuestPdfHelper` 会在 UI 初始化阶段预探测 `QuestPDF` 是否可用，并把原因记录到：

- `QuestPdfHelper_diagnostic.log`

## 排查重点

1. `QuestPDF.dll` 是否存在
2. `AutoModPlugins.deps.json` 是否存在
3. `runtimes/win-x64/native/` 是否完整
4. 插件是否复制到了 PKHeX 实际运行目录下

## 结论

这个异常不再意味着“切到别的 PDF 引擎继续导出”，而是明确表示 **当前 QuestPDF 运行环境不完整**。修复方向应聚焦在：

- 部署路径
- 原生库完整性
- `deps.json` 可用性

更多背景见：

- `QuestPDF单引擎化说明.md`
- `QuestPDF-Technical-Reference.md`
