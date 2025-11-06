using System;
using System.Threading;

namespace PKHeX.Core.Injection;

/// <summary>
/// 表示通过 NTR 协议与目标设备通信的客户端实现，继承自 <see cref="ICommunicator"/>。
/// 提供连接/断开、读写内存等基本功能，并使用内部锁保证线程安全。
/// </summary>
public sealed class NTRClient : ICommunicator
{
    /// <summary>
    /// 默认目标设备 IP 地址。
    /// </summary>
    private string IP = "192.168.1.106";
    /// <summary>
    /// 默认目标设备端口号。
    /// </summary>
    private int Port = 8000;
    /// <summary>
    /// 静态 NTR 实例用于实际底层通信。
    /// </summary>
    private static readonly NTR clientNTR = new();

    /// <summary>
    /// 超时（秒）常量，用于等待操作完成的轮询次数计算。
    /// </summary>
    private const int timeout = 10;
    /// <summary>
    /// 表示当前连接状态的布尔值（已连接 = true）。
    /// </summary>
    private bool Connected;

    /// <summary>
    /// 用于序列化对底层通信的访问的锁对象，保证多线程时操作的互斥。
    /// </summary>
    private readonly Lock _sync = new();
    /// <summary>
    /// 存储最近一次读取到的内存数据（供 ReadBytes 返回）。
    /// </summary>
    private byte[]? _lastMemoryRead;

    /// <summary>
    /// 建立与目标设备的连接。若成功则设置 <see cref="Connected"/> 为 true。
    /// </summary>
    public void Connect()
    {
        clientNTR.Connect(IP, Port);
        if (clientNTR.IsConnected)
            Connected = true;
    }

    /// <summary>
    /// 显式实现：获取或设置连接状态（ICommunicator 接口成员）。
    /// </summary>
    bool ICommunicator.Connected
    {
        get => Connected;
        set => Connected = value;
    }
    
    /// <summary>
    /// 显式实现：获取或设置端口号（ICommunicator 接口成员）。
    /// </summary>
    int ICommunicator.Port
    {
        get => Port;
        set => Port = value;
    }
    
    /// <summary>
    /// 显式实现：获取或设置目标 IP（ICommunicator 接口成员）。
    /// </summary>
    string ICommunicator.IP
    {
        get => IP;
        set => IP = value;
    }

    /// <summary>
    /// 断开与目标设备的连接，并在锁内进行操作以保证线程安全。
    /// </summary>
    public void Disconnect()
    {
        lock (_sync)
        {
            clientNTR.Disconnect();
            Connected = false;
        }
    }

    /// <summary>
    /// 内部回调函数：处理来自 NTR 的内存读取回调，将数据保存到 <see cref="_lastMemoryRead"/>。
    /// </summary>
    /// <param name="argsObj">回调参数，应为 <see cref="DataReadyWaiting"/> 实例。</param>
    private void HandleMemoryRead(object argsObj)
    {
        DataReadyWaiting args = (DataReadyWaiting)argsObj;
        _lastMemoryRead = args.Data;
    }
    
    /// <summary>
    /// 从远端设备读取指定偏移处的字节数据。此方法会在内部加锁，并在必要时自动连接。
    /// 它使用轮询等待底层 NTR 标记为完成（通过 Lastlog 包含 "finished" 判定）。
    /// </summary>
    /// <param name="offset">要读取的内存偏移（64 位地址）。</param>
    /// <param name="length">要读取的字节长度。</param>
    /// <returns>返回读取到的字节数据（Span&lt;byte&gt;）。若未获得数据返回空数组。</returns>
    public Span<byte> ReadBytes(ulong offset, int length)
    {
        lock (_sync)
        {
            if (!Connected)
                Connect();

            WriteLastLog("");
            DataReadyWaiting myArgs = new(new byte[length], HandleMemoryRead, null);
            while (clientNTR.PID == -1)
                Thread.Sleep(10);
            clientNTR.AddWaitingForData(clientNTR.Data((uint)offset, (uint)length, clientNTR.PID), myArgs);

            for (int readcount = 0; readcount < timeout * 100; readcount++)
            {
                Thread.Sleep(10);
                if (CompareLastLog("finished"))
                    break;
            }

            byte[] result = _lastMemoryRead ?? [];
            _lastMemoryRead = null;
            return result;
        }
    }

    /// <summary>
    /// 将指定字符串写入底层 NTR 的 Lastlog（静态辅助方法）。
    /// </summary>
    /// <param name="str">写入的字符串。</param>
    private static void WriteLastLog(string str) => clientNTR.Lastlog = str;

    /// <summary>
    /// 检查底层 NTR 的 Lastlog 是否包含给定子串（静态辅助方法）。
    /// </summary>
    /// <param name="str">要匹配的子串。</param>
    /// <returns>若包含则返回 true，否则 false。</returns>
    private static bool CompareLastLog(string str) => clientNTR.Lastlog.Contains(str);
    
    /// <summary>
    /// 将给定数据写入远端设备的指定内存偏移处。该方法在内部加锁并等待底层写入完成信号。
    /// </summary>
    /// <param name="data">要写入的数据切片。</param>
    /// <param name="offset">目标内存偏移（64 位地址）。</param>
    public void WriteBytes(ReadOnlySpan<byte> data, ulong offset)
    {
        lock (_sync)
        {
            if (!Connected)
                Connect();

            while (clientNTR.PID == -1)
                Thread.Sleep(10);
            clientNTR.Write((uint)offset, data, clientNTR.PID);
            int waittimeout;
            for (waittimeout = 0; waittimeout < timeout * 100; waittimeout++)
            {
                WriteLastLog("");
                Thread.Sleep(10);
                if (CompareLastLog("finished"))
                    break;
            }
        }
    }
}
