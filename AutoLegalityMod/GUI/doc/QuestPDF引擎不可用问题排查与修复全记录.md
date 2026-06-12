# QuestPDF 不可用问题排查与修复记录

更新时间: 2026-06-12

## 当前行为

盒子报告的 PDF 导出现在只使用 `QuestPDF`。

如果 `QuestPDF` 在当前插件环境中不可用：

- `PDF 文档` 选项会被禁用
- 对应 Tooltip 会显示失败原因
- 不再回退到其他 PDF 实现

## 典型现象

- `PDF 文档` 复选框不可选
- Tooltip 提示原生库初始化失败
- 插件目录下生成 `QuestPdfHelper_diagnostic.log`

常见异常：

```text
The type initializer for 'QuestPDF.Settings' threw an exception.
```

或：

```text
DllNotFoundException: Unable to load DLL 'QuestPdfSkia'
```

## 根因分类

### 1. `QuestPDF.dll` 没有部署到插件目录

表现：

- `QuestPDF.dll exists: False`

### 2. `AutoModPlugins.deps.json` 缺失

表现：

- `deps.json exists: False`

### 3. `runtimes/win-x64/native/` 原生库不完整

表现：

- `Native dir exists: False`
- 或目录存在但缺少 `QuestPdfSkia.dll`

### 4. PKHeX 插件加载上下文无法解析原生库

表现：

- 文件都存在，但 `QuestPDF.Settings` 初始化仍失败

## 当前修复基线

当前项目已经采用以下修复策略：

1. `QuestPDF.dll` 不再被 Costura 嵌入
2. `QuestPDF.dll` 与 `AutoModPlugins.deps.json` 一起复制到插件目录
3. 原生库随 `runtimes/win-x64/native/` 一起部署
4. `QuestPdfHelper` 在 UI 初始化时预探测可用性

## 排查步骤

### 步骤 1：查看诊断日志

文件位置：

- 与 `AutoModPlugins.dll` 同目录的 `QuestPdfHelper_diagnostic.log`

优先关注：

- `QuestPDF.dll exists`
- `deps.json exists`
- `Native dir exists`
- 最后的异常信息

### 步骤 2：检查插件目录结构

应至少包含：

```text
plugins/santacrab2/
├── AutoModPlugins.dll
├── AutoModPlugins.deps.json
├── QuestPDF.dll
└── runtimes/win-x64/native/
    ├── QuestPdfSkia.dll
    ├── qpdf.dll
    ├── zlib1.dll
    ├── libgcc_s_seh-1.dll
    ├── libstdc++-6.dll
    └── libwinpthread-1.dll
```

### 步骤 3：确认实际运行目录

如果 PKHeX 使用了 RID 输出，实际运行位置通常在：

- `net10.0-windows\win-x64\`

要确认插件是复制到了 **PKHeX 实际运行目录** 下的 `plugins\`，不是只复制到上层构建目录。

## 相关文档

- `Doc/UserGuide/PDF/PDF导出引擎指南.md`
- `Doc/UserGuide/PDF/QuestPDF-Technical-Reference.md`
- `Doc/UserGuide/PDF/QuestPDF-TypeInitializationException修复.md`
- `Doc/UserGuide/PDF/QuestPDF单引擎化说明.md`
