# 如何将 PKHeX 源码集成到项目中

本文档详细说明如何将 PKHeX 的源代码直接集成到当前解决方案 (`PKHeX-Plugins-santacrab2`) 中，替代原有的 NuGet 包 (`.dll`) 引用。通过这种方式，您可以直接调试和修改 PKHeX 的核心代码。

## 1. 准备工作

确保您已安装：
- Git
- .NET 8.0/9.0 SDK（根据 PKHeX 最新版本要求）
- Visual Studio 2022 或 VS Code

## 2. 获取 PKHeX 源码

建议将 PKHeX 源码克隆到与当前解决方案平级的目录，或者直接放在解决方案文件夹内。

**推荐目录结构**：
```
e:\Github\Pokemon\SaveEditor\
├── PKHeX-Plugins-santacrab2\  (当前项目)
│   ├── PKHeX.Avalonia\
│   └── ...
└── PKHeX\                     (新克隆的 PKHeX 源码)
```

**操作步骤**：

1. 打开终端（PowerShell 或 CMD）。
2. 导航到上级目录：
   ```powershell
   cd e:\Github\Pokemon\SaveEditor\
   ```
3. 克隆 PKHeX 仓库：
   ```powershell
   git clone https://github.com/kwsch/PKHeX.git
   ```

## 3. 将 PKHeX 项目添加到解决方案

我们需要将 PKHeX 的核心项目（主要是 `PKHeX.Core`，可能还需要 `PKHeX.Drawing`）添加到当前的 `.sln` 或 `.slnx` 解决方案中。

**使用 dotnet CLI**：
```powershell
cd e:\Github\Pokemon\SaveEditor\PKHeX-Plugins-santacrab2
dotnet sln add ..\PKHeX\PKHeX.Core\PKHeX.Core.csproj
dotnet sln add ..\PKHeX\PKHeX.Drawing\PKHeX.Drawing.csproj
```
*(注意：如果使用的是 .slnx 文件，可能需要手动编辑或使用 VS 预览版)*

## 4. 替换项目引用

现在需要修改不仅是 `PKHeX.Avalonia`，还有 `SysBot.Base` 等项目，将对 `PKHeX.Core` 的 NuGet 引用替换为项目引用。

**需要修改的文件**：
- `PKHeX.Avalonia\PKHeX.Avalonia.csproj`
- `SysBot.Base\SysBot.Base.csproj`
- 其他引用了 PKHeX 的项目

**修改方法**：

1. 打开 `.csproj` 文件。
2. 找到类似的 `PackageReference`：
   ```xml
   <PackageReference Include="PKHeX.Core" Version="24.1.13" />
   ```
3. **删除**或**注释**掉上述行。
4. 添加 `ProjectReference`：
   ```xml
   <ProjectReference Include="..\..\PKHeX\PKHeX.Core\PKHeX.Core.csproj" />
   ```
   *(路径根据实际目录结构调整，如果是同级目录可能是 `..\..\PKHeX\PKHeX.Core\PKHeX.Core.csproj`)*

## 5. 处理依赖与兼容性

- **Nuget 还原**：完成修改后，运行 `dotnet restore`。
- **构建错误**：由于 PKHeX 源码更新频繁（Bleeding Edge），可能会有一些 API 变动导致当前插件代码报错。需要根据编译错误手动修复代码。
- **资源文件**：如果使用了 `PKHeX.Drawing`，确保相关资源文件能正确加载。

## 6. 验证

重新编译整个解决方案：

```powershell
dotnet build
```

如果编译成功，您现在就可以在调试时直接步入（Step Into）PKHeX 的源代码了。
