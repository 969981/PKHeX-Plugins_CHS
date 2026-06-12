# PdfSharpCore / ImageSharp 升级兼容性记录

更新时间: 2026-06-12

## 问题背景

在盒子报告导出器中，用户选择 `QuestPDF` 导出 PDF 时，运行期出现了以下错误：

```text
Method not found: 'SixLabors.ImageSharp.Image`1<!0> SixLabors.ImageSharp.Image.Load(System.String, SixLabors.ImageSharp.Formats.IImageFormat ByRef)'
```

堆栈最终落在：

- `PdfSharpCore.Utils.ImageSharpImageSource<T>.FromFileImpl`
- `PdfSharpCore.Drawing.XImage.FromFile`
- `BoxReportGenerator.GenerateImagePDF`

这说明实际出错的是 `PdfSharpCore` 的图片模式，而不是 `QuestPDF` 本身的 API。

## 根因

`PdfSharpCore 1.3.67` 仍然依赖旧版 `ImageSharp` API。

项目之前显式引用了：

```xml
<PackageReference Include="SixLabors.ImageSharp" Version="3.1.12" />
```

这会把运行期 `ImageSharp` 提升到 3.x，导致 `PdfSharpCore` 在调用旧签名时触发 `MissingMethodException`。

## 升级路线评估

### 路线 A：回退到 `ImageSharp 1.0.4`

优点：

- 与 `PdfSharpCore 1.3.67` 的原始依赖完全一致
- 能立即消除运行时 `MissingMethodException`

缺点：

- `1.0.4` 在 NuGet 恢复时会报多条安全告警
- 不是理想的长期版本

### 路线 B：升级到 `ImageSharp 2.1.13`

实测结果：

- 在独立最小复现项目中，`PdfSharpCore 1.3.67 + ImageSharp 2.1.13` 的 `XImage.FromFile(...)` 可以正常工作
- 主项目中盒子报告的 `PdfSharpCore` 图片模式与原生模式测试均通过

结论：

- `2.1.13` 是当前项目的最佳折中版本
- 既避免了 `1.0.4` 的旧漏洞告警，也避免了 `3.x` 的 API 断裂

### 路线 C：升级到 `ImageSharp 4.0.0`

结论：当前不适合直接采用。

原因：

1. `ImageSharp 4.0.0` 作为**直接依赖**会触发 Six Labors 的构建期许可证校验。
2. 即使解决许可证问题，`PdfSharpCore` 上游目前也没有正式声明支持 `ImageSharp 4.x`。

## 最终方案

将插件项目中的显式依赖改为：

```xml
<PackageReference Include="SixLabors.ImageSharp" Version="2.1.13" />
```

并移除测试项目中不必要的直接 `ImageSharp` 引用，避免测试侧再次把版本抬高到不兼容区间。

## 代码改动

### 1. 插件项目

文件：

- `AutoLegalityMod/AutoModPlugins.csproj`

调整：

- `SixLabors.ImageSharp` 从 `3.1.12` 改为 `2.1.13`

### 2. 测试项目

文件：

- `AutoModTests/AutoModTests.csproj`

调整：

- 删除测试项目中不需要的 `SixLabors.ImageSharp` 直接引用

### 3. 回归测试

文件：

- `AutoModTests/BoxReportGeneratorTests.cs`

新增测试：

- `GenerateReport_PDF_PdfSharpCoreImageMode_CreatesFile`
- `GenerateReport_PDF_PdfSharpCoreNativeMode_CreatesFile`

## 验证结果

### 定向测试

执行：

```powershell
dotnet test AutoModTests.csproj --filter "GenerateReport_PDF_PdfSharpCoreImageMode_CreatesFile|GenerateReport_PDF_PdfSharpCoreNativeMode_CreatesFile|GenerateReport_PDF_CreatesFile"
```

结果：

- 3/3 通过

### BoxReport 全量测试

执行：

```powershell
dotnet test AutoModTests.csproj --filter "FullyQualifiedName~BoxReportGeneratorTests"
```

结果：

- 30/30 通过

### Release 构建

执行：

```powershell
dotnet build AutoLegalityMod/AutoModPlugins.csproj -c Release
```

结果：

- 构建成功
- 0 警告
- 0 错误

## 后续建议

1. `PdfSharpCore` 仍然是此链路里最脆弱的依赖，后续若上游支持 `ImageSharp 3/4`，应优先重新评估升级。
2. 如果未来业务允许，优先引导用户使用 `QuestPDF`；`PdfSharpCore` 保留为兼容性备选。
3. 若未来需要直接依赖 `ImageSharp 4.x`，需提前确认 Six Labors 许可证策略与构建流程。

## 参考资料

- PdfSharpCore NuGet: https://www.nuget.org/packages/PdfSharpCore/
- ImageSharp 2.1.13 NuGet: https://www.nuget.org/packages/SixLabors.ImageSharp/2.1.13
- ImageSharp 文档（4.0 起直接依赖需要构建期许可证）: https://docs.sixlabors.com/articles/imagesharp/
- Six Labors 许可证变更说明: https://sixlabors.com/posts/licence-enforcement-changes/
- PdfSharpCore issue: Support ImageSharp 3: https://github.com/ststeiger/PdfSharpCore/issues/343
- PdfSharpCore issue: Dependency issue with new version of ImageSharp: https://github.com/ststeiger/PdfSharpCore/issues/426
