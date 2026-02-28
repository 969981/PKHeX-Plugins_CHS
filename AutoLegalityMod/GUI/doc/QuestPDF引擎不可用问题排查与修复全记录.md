# QuestPDF 引擎不可用 — 问题排查与修复全记录

> **适用版本**：PKHeX DreamHome 插件 v2.2.0+  
> **涉及技术**：.NET 10、AssemblyLoadContext、Costura.Fody、NuGet 原生库部署、MSBuild  
> **最终状态**：QuestPDF 引擎在 PKHeX 插件环境中成功初始化 ✅

---

## 一、问题现象

打开「宝可梦报告生成器」对话框后，PDF 引擎选项中：

- **QuestPDF** 显示灰色，标注 `(不可用)`
- 只能使用 **PdfSharpCore** 引擎
- Tooltip 提示原因为原生库加载失败

诊断日志 `QuestPdfHelper_diagnostic.log` 中的典型错误：

```
[ERROR] TypeInitializationException: ...
  → DllNotFoundException: Unable to load DLL 'QuestPdfSkia'
```

或：

```
[ERROR] FileNotFoundException: Could not load file or assembly 'QuestPDF, ...'
QuestPDF.dll exists: False
deps.json exists: False
Native dir exists: False
```

---

## 二、技术背景

### 2.1 PKHeX 插件加载机制

PKHeX 使用自定义 `PluginLoadContext`（继承 `AssemblyLoadContext`）在隔离环境中加载插件：

```
PKHeX.exe 启动
  └→ 扫描 plugins/ 目录
       └→ 为每个插件创建 PluginLoadContext(pluginPath)
            ├→ Load()           — 解析托管程序集 (.dll)
            └→ LoadUnmanagedDll() — 解析原生库 (.dll/.so/.dylib)
```

`PluginLoadContext` 通过 `AssemblyDependencyResolver` 读取插件的 `.deps.json` 文件来定位依赖：

```csharp
// PKHeX.WinForms/Util/Plugins/PluginLoadContext.cs
public sealed class PluginLoadContext(string pluginPath) : AssemblyLoadContext(isCollectible: true)
{
    private readonly AssemblyDependencyResolver Resolver = new(pluginPath);

    protected override Assembly? Load(AssemblyName assemblyName)
    {
        var assemblyPath = Resolver.ResolveAssemblyToPath(assemblyName);
        if (assemblyPath != null)
            return LoadFromAssemblyPath(assemblyPath);
        // ... fallback to default context
    }

    protected override nint LoadUnmanagedDll(string unmanagedDllName)
    {
        var path = Resolver.ResolveUnmanagedDllToPath(unmanagedDllName);
        if (path != null)
            return LoadUnmanagedDllFromPath(path);
        return nint.Zero;
    }
}
```

### 2.2 QuestPDF 的依赖关系

```
QuestPDF.dll (托管)
  └→ P/Invoke → QuestPdfSkia.dll (原生)
                   └→ 依赖: qpdf.dll, zlib1.dll, libstdc++-6.dll,
                             libgcc_s_seh-1.dll, libwinpthread-1.dll
```

QuestPDF 在 `QuestPDF.Settings` 静态构造函数中进行 P/Invoke 调用，如果原生库找不到，立即抛出 `TypeInitializationException`。

### 2.3 Costura.Fody 的作用

Costura.Fody 将所有托管依赖 DLL 压缩嵌入到 `AutoModPlugins.dll` 的资源中，使插件部署只需一个 DLL 文件。它通过挂钩 `AppDomain.CurrentDomain.AssemblyResolve` 事件，在运行时使用 `Assembly.Load(byte[])` 从嵌入资源中解压并加载程序集。

### 2.4 PKHeX 的 RuntimeIdentifier 配置

```xml
<!-- PKHeX.WinForms.csproj -->
<RuntimeIdentifier>win-x64</RuntimeIdentifier>
<PublishSingleFile>true</PublishSingleFile>
```

这导致 PKHeX 构建输出在 `net10.0-windows\win-x64\` 子目录下，而非通常的 `net10.0-windows\`。

---

## 三、问题的三层根因

本问题涉及三个独立的根因，需要全部解决才能使 QuestPDF 可用。

### 根因 1：PluginLoadContext 缺少 `LoadUnmanagedDll()` 重写

**问题**：早期版本的 `PluginLoadContext` 只重写了 `Load()`（托管程序集解析），没有重写 `LoadUnmanagedDll()`（原生库解析）。

**影响**：

```
QuestPDF.Settings 静态构造函数
  → P/Invoke → QuestPdfSkia
    → PluginLoadContext.LoadUnmanagedDll("QuestPdfSkia")
      → 未重写，返回 IntPtr.Zero
        → 默认探测：只搜索应用程序基目录
          → 找不到！→ DllNotFoundException
```

**修复**：在 `PluginLoadContext.cs` 中添加 `LoadUnmanagedDll` 重写：

```csharp
protected override nint LoadUnmanagedDll(string unmanagedDllName)
{
    var path = Resolver.ResolveUnmanagedDllToPath(unmanagedDllName);
    if (path != null)
        return LoadUnmanagedDllFromPath(path);
    return nint.Zero;
}
```

**状态**：✅ 已修复（PKHeX 当前版本已包含此重写）

---

### 根因 2：Costura.Fody 将 QuestPDF.dll 嵌入导致 ALC 错误

**问题**：Costura 将 QuestPDF.dll 嵌入 AutoModPlugins.dll 的资源中。运行时，Costura 通过 `Assembly.Load(byte[])` 加载 QuestPDF，这将其放入 **Default ALC** 而非 **PluginLoadContext**。

**影响**：

```
                        ┌────────────────────────┐
                        │    Default ALC          │
                        │                        │
                        │  QuestPDF.dll ← Costura│
                        │    ↓ P/Invoke          │
                        │    LoadUnmanagedDll()   │
                        │    → 未重写！→ 失败 ❌  │
                        └────────────────────────┘

                        ┌────────────────────────┐
                        │  PluginLoadContext      │
                        │                        │
                        │  AutoModPlugins.dll     │
                        │  LoadUnmanagedDll() ✅  │
                        │  → 但 QuestPDF 不在这！ │
                        └────────────────────────┘
```

**解释**：
1. Costura 使用 `Assembly.Load(byte[])` 将 QuestPDF 加载到 Default ALC
2. QuestPDF 的 P/Invoke 通过 Default ALC 的 `LoadUnmanagedDll()` 解析
3. Default ALC 没有重写 `LoadUnmanagedDll()`，无法解析 `QuestPdfSkia.dll`
4. PluginLoadContext 有正确的 `LoadUnmanagedDll()` 实现，但 QuestPDF 不在其中
5. 结果：`DllNotFoundException`

**为什么之前的 `SetDllImportResolver` 方案也失败**：

我们尝试过在 `AppDomain.AssemblyLoad` 事件中为 QuestPDF 注册 `NativeLibrary.SetDllImportResolver`。但 `AssemblyLoad` 事件在程序集加载**之后**才触发。如果 QuestPDF 使用模块初始化器（`[ModuleInitializer]`），P/Invoke 在 `AssemblyLoad` 事件触发之前就已经执行了。

**修复**：在 `FodyWeavers.xml` 中将 QuestPDF 排除出 Costura 嵌入：

```xml
<Weavers xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance"
         xsi:noNamespaceSchemaLocation="FodyWeavers.xsd">
  <Costura>
    <ExcludeAssemblies>
      QuestPDF
    </ExcludeAssemblies>
  </Costura>
</Weavers>
```

同时在 csproj 中确保 QuestPDF.dll 作为独立文件复制到插件目录。这样 PluginLoadContext 通过 `deps.json` 正确加载 QuestPDF，原生库解析经过 PluginLoadContext 的 `LoadUnmanagedDll()`。

**正确的加载流程**：

```
PluginLoadContext.Load("AutoModPlugins")
  → 代码引用 QuestPDF 类型
    → PluginLoadContext.Load("QuestPDF")
      → deps.json 解析 → 加载 QuestPDF.dll（在 PluginLoadContext 中！）
        → QuestPDF P/Invoke → QuestPdfSkia
          → PluginLoadContext.LoadUnmanagedDll("QuestPdfSkia")
            → deps.json 解析 → runtimes/win-x64/native/QuestPdfSkia.dll
              → ✅ 成功！
```

**状态**：✅ 已修复

---

### 根因 3：插件部署路径不匹配 PKHeX 的 RID 输出目录

**问题**：PKHeX 的 csproj 配置了 `<RuntimeIdentifier>win-x64</RuntimeIdentifier>`，导致构建输出在 `net10.0-windows\win-x64\` 子目录下。但插件的 `CopyPluginToPKHeX` MSBuild target 只复制到 `net10.0-windows\plugins\santacrab2\`。

**影响**：

```
PKHeX.WinForms/bin/Debug/net10.0-windows/
├── plugins/santacrab2/           ← csproj 复制到这里
│   ├── AutoModPlugins.dll        ✅
│   ├── AutoModPlugins.deps.json  ✅
│   ├── QuestPDF.dll              ✅
│   └── runtimes/win-x64/native/  ✅
│
└── win-x64/                      ← PKHeX.exe 实际运行位置
    ├── PKHeX.exe                 ← 在这里！
    └── plugins/santacrab2/       ← PKHeX 实际加载的插件目录
        └── AutoModPlugins.dll    ← 只有这一个文件！
                                  ❌ QuestPDF.dll 缺失
                                  ❌ deps.json 缺失
                                  ❌ runtimes/ 缺失
```

`QuestPdfHelper_diagnostic.log` 清楚记录了这个问题：

```
Plugin location: .../win-x64/plugins/santacrab2/AutoModPlugins.dll
QuestPDF.dll exists: False
deps.json exists: False
Native dir exists: False
[ERROR] FileNotFoundException: Could not load file or assembly 'QuestPDF, ...'
```

**修复**：csproj 的 `CopyPluginToPKHeX` target 同时复制到两个目录：

```xml
<PropertyGroup>
  <PluginOutDir>...\net10.0-windows\plugins\santacrab2</PluginOutDir>
  <PluginOutDirRid>...\net10.0-windows\win-x64\plugins\santacrab2</PluginOutDirRid>
</PropertyGroup>

<!-- 两个目录都复制 -->
<Copy SourceFiles="..." DestinationFolder="$(PluginOutDir)" />
<Copy SourceFiles="..." DestinationFolder="$(PluginOutDirRid)" />
```

**状态**：✅ 已修复

---

## 四、排查方法论

### 4.1 第一步：查看诊断日志

`QuestPdfHelper_diagnostic.log` 位于插件 DLL 同级目录，包含完整的探测信息：

```
=== QuestPdfHelper Diagnostic Log (2026-03-01 01:15:31) ===
Runtime: 10.0.3
Architecture: X64
Plugin assembly: AutoModPlugins
Plugin location: .../plugins/santacrab2/AutoModPlugins.dll
QuestPDF.dll path: .../plugins/santacrab2/QuestPDF.dll
QuestPDF.dll exists: True/False        ← 关键检查项
deps.json exists: True/False           ← 关键检查项
Native dir exists: True/False          ← 关键检查项
  QuestPdfSkia.dll (6503424 bytes)     ← 原生库列表
--- Attempting QuestPDF initialization ---
[OK] / [ERROR] ...                     ← 初始化结果
```

**根据日志判断问题类型**：

| 日志特征 | 根因 | 修复方向 |
|----------|------|----------|
| `QuestPDF.dll exists: False` | 根因 2 或 3 | 检查部署配置 |
| `deps.json exists: False` | 根因 3 | 检查 csproj 复制路径 |
| `Native dir exists: False` | 根因 3 | 检查原生库复制路径 |
| 所有 exists=True 但仍 ERROR | 根因 1 或 2 | 检查 ALC 和 Costura |
| `Location: '(empty - likely Costura embedded!)'` | 根因 2 | 检查 FodyWeavers.xml |

### 4.2 第二步：确认文件部署完整性

使用 PowerShell 检查插件目录：

```powershell
# 找到 PKHeX.exe 实际位置
Get-ChildItem "PKHeX.WinForms\bin" -Recurse -Filter "PKHeX.exe"

# 检查该位置的插件目录
$pluginDir = "<PKHeX.exe所在目录>\plugins\santacrab2"
Get-ChildItem $pluginDir -Recurse | Select-Object FullName, Length
```

**必须存在的文件清单**：

```
plugins/santacrab2/
├── AutoModPlugins.dll           ← 插件主程序集
├── AutoModPlugins.deps.json     ← 依赖解析配置
├── QuestPDF.dll                 ← QuestPDF 托管程序集（不能被 Costura 嵌入）
└── runtimes/win-x64/native/
    ├── QuestPdfSkia.dll         ← QuestPDF 原生渲染引擎
    ├── qpdf.dll                 ← PDF 处理库
    ├── zlib1.dll                ← 压缩库
    ├── libgcc_s_seh-1.dll       ← GCC 运行时
    ├── libstdc++-6.dll          ← C++ 标准库
    └── libwinpthread-1.dll      ← 线程库
```

### 4.3 第三步：验证 Costura 嵌入状态

检查 QuestPDF 是否被 Costura 错误嵌入：

```powershell
$bytes = [System.IO.File]::ReadAllBytes("$pluginDir\AutoModPlugins.dll")
$asm = [System.Reflection.Assembly]::Load($bytes)
$quest = $asm.GetManifestResourceNames() | Where-Object { $_ -match "quest" }
if ($quest) { "BAD: QuestPDF 仍被 Costura 嵌入: $quest" }
else { "OK: QuestPDF 未被嵌入" }
```

### 4.4 第四步：模拟 PluginLoadContext 测试

项目中包含 `QuestPdfDiagnosticTests.cs`，其中 `Test_QuestPDF_InPluginLoadContext` 测试模拟了 PKHeX 的插件加载环境：

```bash
dotnet test AutoModTests --filter "Test_QuestPDF_InPluginLoadContext" -v n
```

此测试创建自定义 `TestPluginLoadContext`（与 PKHeX 的 PluginLoadContext 行为相同），通过反射调用 `QuestPdfHelper.IsAvailable`，验证在隔离 ALC 中 QuestPDF 是否可用。

---

## 五、修复方案汇总

### 修改文件清单

| 文件 | 修改内容 | 解决的根因 |
|------|----------|------------|
| `PKHeX.WinForms/Util/Plugins/PluginLoadContext.cs` | 添加 `LoadUnmanagedDll()` 重写 | 根因 1 |
| `AutoLegalityMod/FodyWeavers.xml` | `<ExcludeAssemblies>QuestPDF</ExcludeAssemblies>` | 根因 2 |
| `AutoLegalityMod/AutoModPlugins.csproj` | `CopyPluginToPKHeX` target 增加 `PluginOutDirRid` | 根因 3 |
| `AutoLegalityMod/GUI/BoxReport/QuestPdfHelper.cs` | 简化为纯探测+诊断日志（移除旧 hack） | 代码清理 |

### 完整加载流程（修复后）

```
PKHeX.exe 启动 (win-x64\ 目录)
  └→ 扫描 plugins/santacrab2/
       └→ 创建 PluginLoadContext("AutoModPlugins.dll")
            │
            ├→ Load("AutoModPlugins") → LoadFromAssemblyPath()
            │     AutoModPlugins.dll 加载到 PluginLoadContext ✅
            │
            ├→ Costura 初始化 → 嵌入的依赖(PKHeX.Core.AutoMod等)
            │     通过 AssemblyResolve 加载到 Default ALC
            │     （QuestPDF 已排除，不会被 Costura 处理）
            │
            ├→ BoxReportDialog 构造 → QuestPdfHelper.IsAvailable
            │     └→ Probe() → InitializeQuestPdf()
            │          └→ 引用 QuestPDF.Settings
            │               └→ PluginLoadContext.Load("QuestPDF")
            │                    └→ deps.json 解析
            │                         └→ QuestPDF.dll（PluginLoadContext 中！）✅
            │
            └→ QuestPDF.Settings 静态构造函数
                 └→ P/Invoke → "QuestPdfSkia"
                      └→ PluginLoadContext.LoadUnmanagedDll("QuestPdfSkia")
                           └→ deps.json 解析
                                └→ runtimes/win-x64/native/QuestPdfSkia.dll ✅
```

---

## 六、经验总结

### 6.1 核心教训

| 编号 | 教训 | 关键结论 |
|------|------|----------|
| 1 | **Costura 与原生依赖不兼容** | 有 P/Invoke 依赖的程序集**必须**排除出 Costura 嵌入，否则会加载到错误的 ALC |
| 2 | **RID 影响输出路径** | `<RuntimeIdentifier>win-x64</RuntimeIdentifier>` 使输出目录增加 `win-x64\` 子目录，部署脚本必须适配 |
| 3 | **deps.json 是原生库解析的关键** | `AssemblyDependencyResolver` 依赖 deps.json 定位原生库，必须与插件 DLL 同目录部署 |
| 4 | **诊断日志是排查利器** | `QuestPdfHelper_diagnostic.log` 记录所有关键信息，两秒定位问题 |
| 5 | **测试要模拟真实环境** | 单元测试默认在 Default ALC 中运行，必须创建自定义 ALC 才能复现插件加载问题 |

### 6.2 .NET 插件系统中原生库加载的黄金法则

```
 ┌─────────────────────────────────────────────────────────────┐
 │                  原生库加载成功的三个必要条件                    │
 ├─────────────────────────────────────────────────────────────┤
 │                                                             │
 │  ① 托管程序集在正确的 ALC 中                                  │
 │     → 不能被 Costura 嵌入（会进入 Default ALC）               │
 │     → 排除: FodyWeavers.xml <ExcludeAssemblies>             │
 │                                                             │
 │  ② ALC 重写了 LoadUnmanagedDll()                            │
 │     → 使用 AssemblyDependencyResolver.ResolveUnmanagedDll   │
 │     → 需要 deps.json 提供路径信息                             │
 │                                                             │
 │  ③ 文件部署到正确的目录                                       │
 │     → 托管 DLL + deps.json + 原生库 都在插件目录下             │
 │     → 注意 RID 子目录: net10.0-windows\win-x64\              │
 │                                                             │
 │  三者缺一不可！                                               │
 └─────────────────────────────────────────────────────────────┘
```

### 6.3 排查清单（Checklist）

当 QuestPDF（或任何有原生依赖的 NuGet 包）在插件中不可用时：

- [ ] 检查 `QuestPdfHelper_diagnostic.log` 的错误信息
- [ ] 确认 PKHeX.exe 所在目录下的 `plugins/santacrab2/` 包含完整文件
- [ ] 确认 `QuestPDF.dll` 未被 Costura 嵌入（检查 `GetManifestResourceNames()`）
- [ ] 确认 `FodyWeavers.xml` 包含 `<ExcludeAssemblies>QuestPDF</ExcludeAssemblies>`
- [ ] 确认 `AutoModPlugins.deps.json` 存在且包含 `QuestPDF/2026.2.2` 条目
- [ ] 确认 `runtimes/win-x64/native/QuestPdfSkia.dll` 存在
- [ ] 确认 `PluginLoadContext` 包含 `LoadUnmanagedDll()` 重写
- [ ] 确认 csproj 的 `CopyPluginToPKHeX` 复制到正确的 RID 目录

---

## 七、相关文档

- [PDF导出引擎指南](../../../Doc/UserGuide/PDF/PDF导出引擎指南.md)
- [QuestPDF-Technical-Reference](../../../Doc/UserGuide/PDF/QuestPDF-Technical-Reference.md)
- [PdfSharpCore-Technical-Reference](../../../Doc/UserGuide/PDF/PdfSharpCore-Technical-Reference.md)
- [QuestPDF-TypeInitializationException修复](../../../Doc/UserGuide/PDF/QuestPDF-TypeInitializationException修复.md)
- [BoxReport 功能文档](BoxReport_Documentation.md)
