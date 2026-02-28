# 项目依赖管理机制

为了确保 PKHeX-Plugins 能够在不同的开发环境（独立克隆插件仓库 vs 与 PKHeX 核心项目位于同一相对路径）中顺利编译，我们引入了条件项目引用 (Conditional Project References) 机制。

## 机制说明

在解决方案的各个 `.csproj` 中（例如 `AutoModPlugins.csproj`, `PKHeX.Core.AutoMod.csproj` 等），我们使用 MSBuild 的 `Condition` 语句来动态决定引用方式：

1. **源码引用 (Project Reference)**: 
   系统会自动检查 `..\..\..\PKHeX.Core\PKHeX.Core.csproj` 等项目文件是否存在。如果存在，底层会直接使用项目引用，这非常方便直接跨项目重构和联合调试。
   
2. **DLL 引用 (Reference)**: 
   如果找不到相对应的核心项目源文件（例如你只下载了这个插件的仓库），系统会自动退后使用预编译的 DLL 进行引用（所有 DLL 都会放置于 `PKHeX.Core.AutoMod\deps\` 目录下）。

### 自动同步更新 `deps` 目录

为了防止 `deps` 目录下的 DLL 文件由于长期未更新而与最新代码不兼容，我们在 `PKHeX.Core.AutoMod.csproj` 中添加了一个名为 `CopyDeps` 的自定义生成事件（在构建成功后触发 `AfterTargets="Build"`）。

在源码引用模式下构建解决方案时，系统会在构建完成后，自动将最新编译出的下列 DLL 文件及 PDB 符号文件复制到 `PKHeX.Core.AutoMod\deps\` 文件夹中：
- `PKHeX.Core.dll`
- `PKHeX.Drawing.dll`
- `PKHeX.Drawing.Misc.dll`
- `PKHeX.Drawing.PokeSprite.dll`

确保了 DLL 始终跟随着源码的更新而自动迭代。

## 开发方式说明

1. **全功能联合开发（推荐）**
   确保以相同的结构拉取 `PKHeX` 与此插件代码仓库（即让它们的根目录保持正确的相对层级），开启开发环境即可直接进行项目引用开发。
   
2. **仅插件开发**
   直接克隆本仓库即可，MSBuild 将无缝回退为 `deps` 下的本地程序集引用，无需手动配置。
