# APILegality Class Documentation

## Overview

The `APILegality` class is the core component of PKHeX's AutoMod system, responsible for automatically generating legal Pokémon from battle templates (such as Showdown sets). It leverages PKHeX Core's `EncounterMovesetGenerator` to create legitimate Pokémon that pass legality checks.

## Key Features

- **Automatic Legalization**: Converts battle templates into legal Pokémon
- **Multi-Generation Support**: Handles Pokémon from Generation 1 through 9
- **Advanced RNG Handling**: Implements proper XOROSHIRO algorithms for modern games
- **Encounter Matching**: Finds appropriate encounters for requested specifications
- **Edge Case Management**: Handles special cases like Tera Raids, shiny mechanics, and form variations

## Configuration Properties

### Core Settings
```csharp
public static bool UseTrainerData { get; set; } = true;
public static bool SetMatchingBalls { get; set; } = true;
public static bool ForceSpecifiedBall { get; set; }
public static bool SetAllLegalRibbons { get; set; } = true;
public static bool UseCompetitiveMarkings { get; set; }
public static bool UseMarkings { get; set; } = true;
```

### Version Control
```csharp
public static GameVersionPriorityType GameVersionPriority { get; set; } = GameVersionPriorityType.NewestFirst;
public static List<GameVersion> PriorityOrder { get; set; } = [];
```

### Performance Settings
```csharp
public static int Timeout { get; set; } = 15;
public static bool EnableDevMode { get; set; }
```

## Main Methods

### GetLegalFromTemplate
**Purpose**: Main legalization function that converts a battle template into a legal Pokémon.

**Signature**:
```csharp
public static PKM GetLegalFromTemplate(this ITrainerInfo dest, PKM template, IBattleTemplate set, out LegalizationResult satisfied, IEncounterable? ogenc = null)
```

**Parameters**:
- `dest`: Destination trainer information
- `template`: Base PKM with initial values
- `set`: Battle template (Showdown set)
- `satisfied`: Output parameter indicating success/failure
- `ogenc`: Optional original encounter to prioritize

**Process Flow**:
1. Apply set details to template
2. Filter game versions based on criteria
3. Generate possible encounters
4. For each encounter:
   - Validate compatibility
   - Generate PKM with proper RNG
   - Apply final details and modifications
   - Verify legality
   - Return if valid

### Generation 9 Tera Raid Handling

#### FindTeraPIDIV
Specialized method for handling Generation 9 Tera Raid encounters with proper XOROSHIRO RNG implementation.

**Key Features**:
- Seed validation and encounter checking
- Shiny determination with proper correlation
- Flawless IV distribution according to encounter rules
- Ability assignment based on encounter permissions
- Gender calculation with species ratio consideration
- Nature assignment with Toxtricity form handling
- Scale generation for size variants
- Tera Type determination and modification

**RNG Process**:
```csharp
var rand = new Xoroshiro128Plus(seed);
pk.EncryptionConstant = (uint)rand.NextInt(uint.MaxValue);
var fakeTID = (uint)rand.NextInt();
uint pid = (uint)rand.NextInt();
```

### Generation 8 Wild Pokémon Handling

#### FindWildPIDIV8
Handles Generation 8 wild Pokémon with overworld correlation requirements.

**RNG Sequence**:
1. Encryption Constant
2. PID
3. Flawless IV rolls
4. Non-flawless IVs
5. Height scalar
6. Weight scalar

## Encounter Validation System

### IsEncounterValid
Comprehensive validation system that checks:

- **Level Compatibility**: Ensures encounter minimum level ≤ requested level
- **Ball Validity**: Validates Poké Ball compatibility with encounter
- **Shiny Compatibility**: Matches shiny requirements with encounter capabilities
- **Alpha Status**: Validates Alpha Pokémon requests (PLA)
- **Gender Matching**: Ensures gender compatibility for fixed-gender encounters
- **Hidden Ability Availability**: Checks HA availability across generations
- **Form Compatibility**: Validates form requests for species like Pikachu
- **EV Limitations**: Enforces EV sum limits (≤510 for most games)

### Species-Specific Validations

#### Ball Validation
```csharp
public static bool IsRequestedBallValid(IBattleTemplate set, IEncounterTemplate enc)
{
    if (set is RegenTemplate rt && enc.FixedBall != Ball.None && ForceSpecifiedBall)
    {
        var reqball = rt.Regen.Extra.Ball;
        if (reqball != enc.FixedBall && reqball != Ball.None)
            return false;
    }
    return true;
}
```

#### Shiny Validation
```csharp
public static bool IsRequestedShinyValid(IBattleTemplate set, IEncounterTemplate enc)
{
    // Don't process if shiny value doesn't match
    if (set.Shiny && enc.Shiny == Shiny.Never)
        return false;

    if (!set.Shiny && enc.Shiny.IsShiny())
        return false;
    
    // Additional shiny type filtering for RegenTemplate
    // ...
}
```

## Advanced Features

### Batch Command Support
Supports batch editing commands for advanced customization:
```csharp
if (batchedit)
{
    pk.RefreshChecksum();
    var b = regen.Batch;
    BatchEditing.ScreenStrings(b.Filters);
    BatchEditing.ScreenStrings(b.Instructions);
    var modified = BatchEditing.TryModify(pk, b.Filters, b.Instructions);
    // ...
}
```

### Timeout Handling
Asynchronous operations with configurable timeouts:
```csharp
public static AsyncLegalizationResult GetLegalFromTemplateTimeout(this ITrainerInfo dest, PKM template, IBattleTemplate set, IEncounterable? enc = null)
{
    var task = Task.Run(GetLegal);
    var first = task.TimeoutAfter(new TimeSpan(0, 0, 0, Timeout))?.Result;
    return first ?? new AsyncLegalizationResult(template, LegalizationResult.Timeout);
}
```

### Egg Generation
Specialized egg generation with proper inheritance:
```csharp
public static PKM GenerateEgg(this ITrainerInfo dest, RegenTemplate set, out LegalizationResult result)
{
    // Filter to egg encounters only
    encounters = encounters.Where(z => z.IsEgg);
    
    // Set egg-specific properties
    raw.IsEgg = true;
    raw.SetEggMoves(set, enc);
    raw.CurrentFriendship = (byte)EggStateLegality.GetMinimumEggHatchCycles(raw);
    // ...
}
```

## Edge Case Handling

### Special Pokémon
- **Unown**: Form-specific encounter matching for Generation 3
- **Wurmple**: Evolution line determination based on PID
- **Toxtricity**: Form-based nature restrictions
- **Vivillon**: Regional pattern validation
- **Manaphy**: Shiny egg handling

### Version-Specific Corrections
- **Virtual Console**: Region locking based on language
- **Colosseum/XD**: Gender restrictions (male trainer only)
- **Generation 1/2**: EXP zeroing for proper encounter generation

## Performance Optimizations

### Encounter Filtering
```csharp
if (regen.EncounterFilters.Any())
    encounters = encounters.Where(enc => BatchEditing.IsFilterMatch(regen.EncounterFilters, enc));

if (regen.SeedFilters.Any())
    encounters = encounters.Where(enc => enc is (IGenerateSeed32 or IGenerateSeed64));
```

### Early Termination
The system implements early termination for invalid encounters to improve performance:
- Level validation before processing
- Ball compatibility checks
- Shiny requirement verification
- Form compatibility validation

## Return Types

### LegalizationResult Enumeration
- `Regenerated`: Successfully created legal Pokémon
- `Failed`: Unable to create legal Pokémon
- `Timeout`: Operation exceeded time limit
- `VersionMismatch`: Version compatibility issues

### AsyncLegalizationResult
```csharp
public sealed record AsyncLegalizationResult(PKM Created, LegalizationResult Status);
```

## Usage Examples

### Basic Usage
```csharp
var trainer = GetTrainerInfo();
var template = EntityBlank.GetBlank(trainer);
var showdownSet = new ShowdownSet("Pikachu @ Light Ball\nAbility: Static\nLevel: 50\n- Thunderbolt");

var result = trainer.GetLegalFromTemplate(template, showdownSet, out var status);
if (status == LegalizationResult.Regenerated)
{
    // Legal Pokémon generated successfully
    Console.WriteLine($"Generated legal {result.Species}");
}
```

### Asynchronous Generation
```csharp
var asyncResult = await trainer.GetLegalFromTemplateTimeoutAsync(template, showdownSet);
if (asyncResult.Status == LegalizationResult.Regenerated)
{
    // Handle successful generation
    var legalPokemon = asyncResult.Created;
}
```

## Dependencies

- **PKHeX.Core**: Core Pokémon data structures and legality checking
- **PKHeX.Core.AutoMod**: Extended functionality for automation
- **System.Threading.Tasks**: Asynchronous operation support

## Thread Safety

The class uses static properties for configuration, which may require synchronization in multi-threaded environments. Consider using appropriate locking mechanisms when modifying settings concurrently.


---


# APILegality 类文档（中英文对照）

## 概述 Overview

`APILegality` 类是 PKHeX 自动化合法性系统的核心组件，负责根据对战模板（如 Showdown set）自动生成合法宝可梦。它利用 PKHeX Core 的 `EncounterMovesetGenerator` 来创建通过合法性校验的宝可梦。

`APILegality` class is the core of PKHeX's AutoMod system, responsible for automatically generating legal Pokémon from battle templates (such as Showdown sets). It leverages PKHeX Core's `EncounterMovesetGenerator` to create legitimate Pokémon that pass legality checks.

---

## 主要功能 Key Features

- **自动合法化**：将对战模板转化为合法宝可梦。
- **多世代支持**：支持第1至第9世代宝可梦。
- **高级随机数算法**：实现现代游戏所需的 XOROSHIRO 算法。
- **遭遇匹配**：根据需求找到合适的遭遇。
- **特殊情况处理**：支持太晶团战、闪光判定、形态变化等。

- **Automatic Legalization**: Converts battle templates into legal Pokémon
- **Multi-Generation Support**: Handles Pokémon from Generation 1 through 9
- **Advanced RNG Handling**: Implements proper XOROSHIRO algorithms for modern games
- **Encounter Matching**: Finds appropriate encounters for requested specifications
- **Edge Case Management**: Handles special cases like Tera Raids, shiny mechanics, and form variations

---

## 配置属性 Configuration Properties

### 核心设置 Core Settings
```csharp
public static bool UseTrainerData { get; set; } = true;
public static bool SetMatchingBalls { get; set; } = true;
public static bool ForceSpecifiedBall { get; set; }
public static bool SetAllLegalRibbons { get; set; } = true;
public static bool UseCompetitiveMarkings { get; set; }
public static bool UseMarkings { get; set; } = true;
```

### 版本控制 Version Control
```csharp
public static GameVersionPriorityType GameVersionPriority { get; set; } = GameVersionPriorityType.NewestFirst;
public static List<GameVersion> PriorityOrder { get; set; } = [];
```

### 性能设置 Performance Settings
```csharp
public static int Timeout { get; set; } = 15;
public static bool EnableDevMode { get; set; }
```

---

## 主要方法 Main Methods

### GetLegalFromTemplate
**用途 Purpose**：主合法化函数，将对战模板转换为合法宝可梦。

**签名 Signature**：
```csharp
public static PKM GetLegalFromTemplate(this ITrainerInfo dest, PKM template, IBattleTemplate set, out LegalizationResult satisfied, IEncounterable? ogenc = null)
```

**参数 Parameters**：
- `dest`：目标训练师信息 Destination trainer information
- `template`：基础宝可梦对象 Base PKM with initial values
- `set`：对战模板 Battle template (Showdown set)
- `satisfied`：输出参数，表示成功/失败 Output parameter indicating success/failure
- `ogenc`：可选优先遭遇 Optional original encounter to prioritize

**流程 Process Flow**：
1. 应用模板细节 Apply set details to template
2. 过滤版本 Filter game versions based on criteria
3. 生成遭遇 Generate possible encounters
4. 对每次遭遇 For each encounter:
    - 校验兼容性 Validate compatibility
    - 生成宝可梦 Generate PKM with proper RNG
    - 应用最终细节 Apply final details and modifications
    - 校验合法性 Verify legality
    - 合法则返回 Return if valid

---

### 第九世代太晶团战处理 Gen 9 Tera Raid Handling

#### FindTeraPIDIV
处理第九世代太晶团战遭遇，使用 XOROSHIRO 随机数算法。

Specialized method for handling Generation 9 Tera Raid encounters with proper XOROSHIRO RNG implementation.

**要点 Key Features**：
- 种子校验与遭遇检查 Seed validation and encounter checking
- 闪光判定 Shiny determination with proper correlation
- 完美个体分布 Flawless IV distribution according to encounter rules
- 特性分配 Ability assignment based on encounter permissions
- 性别计算 Gender calculation with species ratio consideration
- 性格分配 Nature assignment with Toxtricity form handling
- 尺寸比例生成 Scale generation for size variants
- 太晶属性确定与修改 Tera Type determination and modification

---

### 第八世代野外宝可梦处理 Gen 8 Wild Pokémon Handling

#### FindWildPIDIV8
处理第八世代野外宝可梦，支持地图相关要求。

Handles Generation 8 wild Pokémon with overworld correlation requirements.

**流程 RNG Sequence**：
1. 加密常数 Encryption Constant
2. PID
3. 完美个体值 Flawless IV rolls
4. 非完美个体值 Non-flawless IVs
5. 高度比例 Height scalar
6. 体重比例 Weight scalar

---

## 遭遇校验系统 Encounter Validation System

### IsEncounterValid
综合校验系统，检查如下内容：

Comprehensive validation system that checks:

- **等级兼容性 Level Compatibility**：遭遇最低等级 ≤ 请求等级
- **球兼容性 Ball Validity**：校验精灵球兼容性
- **闪光兼容性 Shiny Compatibility**：匹配闪光需求
- **头目状态 Alpha Status**：PLA/ZA 头目宝可梦校验
- **性别匹配 Gender Matching**：固定性别遭遇的性别兼容性
- **隐藏特性 Hidden Ability Availability**：跨世代隐藏特性获取
- **形态兼容 Form Compatibility**：如皮卡丘等的形态兼容性
- **努力值限制 EV Limitations**：努力值总和（大多≤510）

---

## 高级功能 Advanced Features

### 批量命令支持 Batch Command Support
支持批量编辑命令，实现高级自定义。
Supports batch editing commands for advanced customization.

### 超时处理 Timeout Handling
支持异步操作与超时设置。
Asynchronous operations with configurable timeouts.

### 蛋生成 Egg Generation
支持蛋宝可梦的合法生成与遗传。
Specialized egg generation with proper inheritance.

---

## 特殊情况处理 Edge Case Handling

### 特殊宝可梦 Special Pokémon
- **未知图腾 Unown**：三代形态遭遇匹配
- **刺尾虫 Wurmple**：根据 PID 决定进化分支
- **颤弦蝾螈 Toxtricity**：根据形态限制性格
- **彩粉蝶 Vivillon**：地区图案合法性校验
- **玛纳霏 Manaphy**：闪光蛋处理

### 版本相关纠正 Version-Specific Corrections
- **虚拟主机 VC**：按语言锁定地区
- **斗士/暗之旋风 Colosseum/XD**：性别限制（仅男性训练师）
- **一二世代 Gen 1/2**：经验值归零以便遭遇生成

---

## 性能优化 Performance Optimizations

### 遭遇过滤 Encounter Filtering
提前过滤无效遭遇以提升效率。
Early termination for invalid encounters to improve performance.

---

## 返回类型 Return Types

### LegalizationResult 枚举 Enumeration
- `Regenerated`：成功生成合法宝可梦
- `Failed`：生成失败
- `Timeout`：操作超时
- `VersionMismatch`：版本不兼容

### AsyncLegalizationResult
```csharp
public sealed record AsyncLegalizationResult(PKM Created, LegalizationResult Status);
```

---

## 使用示例 Usage Examples

### 基本用法 Basic Usage
```csharp
var trainer = GetTrainerInfo();
var template = EntityBlank.GetBlank(trainer);
var showdownSet = new ShowdownSet("Pikachu @ Light Ball\nAbility: Static\nLevel: 50\n- Thunderbolt");
var result = trainer.GetLegalFromTemplate(template, showdownSet, out var status);
if (status == LegalizationResult.Regenerated)
{
    // 生成成功 Successfully generated
    Console.WriteLine($"Generated legal {result.Species}");
}
```

### 异步生成 Asynchronous Generation
```csharp
var asyncResult = await trainer.GetLegalFromTemplateTimeoutAsync(template, showdownSet);
if (asyncResult.Status == LegalizationResult.Regenerated)
{
    // 处理成功 Handle successful generation
    var legalPokemon = asyncResult.Created;
}
```

---

## 依赖 Dependencies
- **PKHeX.Core**：核心宝可梦数据结构与合法性校验
- **PKHeX.Core.AutoMod**：自动化扩展功能
- **System.Threading.Tasks**：异步操作支持

---

## 线程安全 Thread Safety
本类使用静态属性做配置，多线程环境下修改时需考虑同步。
The class uses static properties for configuration, which may require synchronization in multi-threaded environments.

---

（如需补充详细 API 注释，请留言）
(If you need more detailed API doc comments, please leave a message.)



