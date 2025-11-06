using System;

namespace PKHeX.Core.AutoMod;

/// <summary>
/// Wrapper for a <see cref="PKM"/> to provide details as if it were a <see cref="ITrainerInfo"/>
/// </summary>

/// <summary>
/// 封装一个 <see cref="PKM"/> 实例，使其表现为 <see cref="ITrainerInfo"/> 与 <see cref="IRegionOrigin"/>。
/// 用于在需要以训练家信息上下文访问或传递 PKM 时提供适配视图（例如自动化修改器中）。
/// </summary>
/// <param name="Entity">被包装的 <see cref="PKM"/> 实例。</param>
public sealed record PokeTrainerDetails(PKM Entity) : ITrainerInfo, IRegionOrigin
{
    /// <summary>
    /// 训练家 ID 的低 16 位（TID）。
    /// 只读（通过包装对象从 Entity 获取），设置器不可用并会抛出异常以防误用。
    /// </summary>
    public ushort TID16
    {
        get => Entity.TID16;
        // set => throw new ArgumentException("Setter for this object should never be called.");
        set => throw new ArgumentException("TID16设置器不应被调用。");
    }
    
    /// <summary>
    /// 训练家副号的高 16 位（SID）。
    /// 只读（通过包装对象从 Entity 获取），设置器不可用并会抛出异常以防误用。
    /// </summary>
    public ushort SID16
    {
        get => Entity.SID16;
        // set => throw new ArgumentException("Setter for this object should never be called.");
        set => throw new ArgumentException("SID16设置器不应被调用。");
    }
    
    /// <summary>
    /// 组合的 32 位训练家 ID（低 16 位为 TID， 高 16 位为 SID）。
    /// 读取时返回组合值；写入时会拆分并设置 <see cref="TID16"/> 与 <see cref="SID16"/>。
    /// </summary>
    public uint ID32
    {
        get => (uint)(TID16 | (SID16 << 16));
        set => (TID16, SID16) = ((ushort)value, (ushort)(value >> 16));
    }

    /// <summary>
    /// 返回用于显示的训练家 ID 格式（例如十进制/十六进制等）。
    /// 由扩展方法 <c>GetTrainerIDFormat</c> 计算（基于当前对象上下文）。
    /// </summary>
    public TrainerIDFormat TrainerIDDisplayFormat => this.GetTrainerIDFormat();
    
    /// <summary>
    /// 原始训练家名（OT）。
    /// 读取/写入会代理到被包装的 <see cref="PKM.OriginalTrainerName"/>。
    /// </summary>
    public string OT
    {
        get => Entity.OriginalTrainerName;
        set => Entity.OriginalTrainerName = value;
    }

    /// <summary>
    /// 原始训练家性别（字节表示）。
    /// 直接代理自被包装的 PKM。
    /// </summary>
    public byte Gender => Entity.OriginalTrainerGender;
    
    /// <summary>
    /// 与此实体关联的游戏版本枚举。
    /// 直接代理自被包装的 PKM。
    /// </summary>
    public GameVersion Version => Entity.Version;

    /// <summary>
    /// 语言 ID（整型）。
    /// 读取/写入会代理到被包装的 PKM 的语言字段。
    /// </summary>
    public int Language
    {
        get => Entity.Language;
        set => Entity.Language = value;
    }
    
    /// <summary>
    /// 国家代码（字节）。
    /// 如果被包装的 <see cref="PKM"/> 实现了 <see cref="IGeoTrack"/>，则读写代理到对应属性；
    /// 否则返回默认值 49（并且写入将被忽略）。
    /// </summary>
    public byte Country
    {
        get => Entity is IGeoTrack gt ? gt.Country : (byte)49;
        set
        {
            if (Entity is IGeoTrack gt)
                gt.Country = value;
        }
    }

    /// <summary>
    /// 区域代码（字节）。
    /// 若被包装实体实现 <see cref="IGeoTrack"/> 则对其属性进行读写，否则返回默认值 7，写入被忽略。
    /// </summary>
    public byte Region
    {
        get => Entity is IGeoTrack gt ? gt.Region : (byte)7;
        set
        {
            if (Entity is IGeoTrack gt)
                gt.Region = value;
        }
    }

    /// <summary>
    /// 主机/平台区域（字节）。
    /// 若被包装实体实现 <see cref="IGeoTrack"/> 则对其属性进行读写，否则返回默认值 1，写入被忽略。
    /// </summary>
    public byte ConsoleRegion
    {
        get => Entity is IGeoTrack gt ? gt.ConsoleRegion : (byte)1;
        set
        {
            if (Entity is IGeoTrack gt)
                gt.ConsoleRegion = value;
        }
    }

    /// <summary>
    /// 实体所属的宝可梦世代（字节）。
    /// 直接代理自被包装的 PKM。
    /// </summary>
    public byte Generation => Entity.Generation;
    
    /// <summary>
    /// 实体上下文（例如世代/子版本信息）。
    /// 直接代理自被包装的 PKM，用于确定具体的游戏上下文。
    /// </summary>
    public EntityContext Context => Entity.Context;
}
