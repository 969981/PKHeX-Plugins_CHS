# QuestPDF TypeInitializationException 修复说明

## 问题描述

使用 QuestPDF 引擎导出 PDF 时，抛出以下异常：

```
导出失败: The type initializer for 'QuestPDF.Settings' threw an exception.
```

QuestPDF 选项在对话框中显示为灰色"不可用"，只能使用 PdfSharpCore 引擎。

---

## 根因分析

### 异常链

```
TypeInitializationException
  └→ QuestPDF.Settings 静态构造函数
       └→ QuestPdfSkia.dll P/Invoke 失败
            └→ DllNotFoundException — 原生库不在 .NET 的默认探测路径中
```

### 为什么在 PKHeX 插件环境中失败？

PKHeX 使用自定义 `PluginLoadContext`（继承 `AssemblyLoadContext`）加载插件：

```csharp
// PKHeX.WinForms/Util/Plugins/PluginLoadContext.cs（修复前）
public sealed class PluginLoadContext(string pluginPath) : AssemblyLoadContext(isCollectible: true)
{
    private readonly AssemblyDependencyResolver Resolver = new(pluginPath);

    protected override Assembly? Load(AssemblyName assemblyName) { ... } // ✅ 托管程序集

    // ❌ 没有 override LoadUnmanagedDll — 原生库无法解析！
}
```

**问题**：`PluginLoadContext` 重写了 `Load()`（托管程序集解析）但**没有**重写 `LoadUnmanagedDll()`（原生库解析）。

`.NET 的原生库解析流程`：
1. `NativeLibrary.SetDllImportResolver` 回调
2. **`AssemblyLoadContext.LoadUnmanagedDll()`** ← 没被重写，返回 `IntPtr.Zero`
3. 默认探测：应用程序基目录 → 找不到！

```
插件目录:
plugins/santacrab2/
├── AutoModPlugins.dll
├── AutoModPlugins.deps.json     ← 包含原生库路径信息
└── runtimes/win-x64/native/
    ├── QuestPdfSkia.dll         ← 文件在这里
    └── ...

.NET 默认只搜索:
PKHeX.WinForms/bin/.../          ← 应用程序基目录（没有原生库）

AssemblyDependencyResolver 能解析路径，但没人调用它！
```

---

## 修复方案

### 核心修复：`PluginLoadContext.LoadUnmanagedDll()` （5 行代码）

```csharp
// PKHeX.WinForms/Util/Plugins/PluginLoadContext.cs
protected override nint LoadUnmanagedDll(string unmanagedDllName)
{
    var path = Resolver.ResolveUnmanagedDllToPath(unmanagedDllName);
    if (path != null)
        return LoadUnmanagedDllFromPath(path);
    return nint.Zero;
}
```

**工作原理**：
1. `AssemblyDependencyResolver` 读取插件的 `.deps.json` 文件
2. `ResolveUnmanagedDllToPath("QuestPdfSkia")` → `runtimes/win-x64/native/QuestPdfSkia.dll`
3. `LoadUnmanagedDllFromPath()` 加载原生库
4. QuestPDF 的 P/Invoke 成功

### 必要条件：部署 deps.json

```xml
<!-- AutoModPlugins.csproj -->
<Copy SourceFiles="$(OutputPath)$(AssemblyName).deps.json"
      DestinationFolder="$(PluginOutDir)" />
```

---

## 修改的文件

| 文件 | 变更 | 项目 |
|------|------|------|
| `PluginLoadContext.cs` | 添加 `LoadUnmanagedDll()` 重写 | PKHeX.WinForms |
| `AutoModPlugins.csproj` | 复制 `deps.json` 到插件目录 | 插件 |
| `QuestPdfHelper.cs` | 简化为安全探测 + 缓存 | 插件 |
| `FodyWeavers.xml` | 移除 `IncludeUnmanaged="true"` | 插件 |

---

## 之前的尝试为什么失败

| 方案 | 问题 |
|------|------|
| `NativeLibrary.TryLoad()` 预加载 | P/Invoke 通过 ALC 解析，不查已加载模块 |
| `SetDllImportResolver()` 注册 | Costura 懒加载，时机无法保证 |
| `Costura IncludeUnmanaged` | 与 .NET 10 不兼容 |

**正确方案**：让 `AssemblyLoadContext` 自己处理 — 这是 .NET 的标准机制。

---

## 部署结构

```
plugins/santacrab2/
├── AutoModPlugins.dll           ← Costura 嵌入托管 DLL
├── AutoModPlugins.deps.json     ← ★ 关键
└── runtimes/win-x64/native/
    ├── QuestPdfSkia.dll
    ├── qpdf.dll
    ├── zlib1.dll
    ├── libgcc_s_seh-1.dll
    ├── libstdc++-6.dll
    └── libwinpthread-1.dll
```
