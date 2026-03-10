using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
using System.Threading;
using LibUsbDotNet;
using LibUsbDotNet.Main;
using static System.Buffers.Binary.BinaryPrimitives;

namespace PKHeX.Core.Injection;

/// <summary>
/// A miniature bot controller interacting via USB, supporting NX protocol.
/// 通过 USB 交互的微型机器人控制器，支持 NX 协议。
/// </summary>
public sealed class UsbBotMini : ICommunicatorNX, IPokeBlocks
{
    private const int MaximumTransferSize = 468; // byte limitation of USB-Botbase over Android for ACNHMS, assumed same here.

    public string IP = string.Empty;
    public int Port;
    public InjectorCommunicationType Protocol = InjectorCommunicationType.USB;

    private UsbDevice? SwDevice;
    private UsbEndpointReader? reader;
    private UsbEndpointWriter? writer;

    public bool Connected;

    private readonly Lock _sync = new();

    InjectorCommunicationType ICommunicatorNX.Protocol
    {
        get => Protocol;
        set => Protocol = value;
    }
    bool ICommunicator.Connected
    {
        get => Connected;
        set => Connected = SwDevice is not null;
    }
    int ICommunicator.Port
    {
        get => Port;
        set => Port = value;
    }
    string ICommunicator.IP
    {
        get => IP;
        set => IP = value;
    }

    /// <summary>
    /// Soft connect USB reader and writer, no persistent connection will be active due to limitations of USB-Botbase.
    /// 软连接 USB 读取器和写入器，由于 USB-Botbase 的限制，不会有持久连接处于活动状态。
    /// </summary>
    public void Connect()
    {
        lock (_sync)
        {
            // Find and open the usb device.
            foreach (UsbRegistry ur in UsbDevice.AllDevices.Cast<UsbRegistry>())
            {
                if (ur.Vid != 0x057E)
                    continue;

                if (ur.Pid != 0x3000)
                    continue;

                ur.DeviceProperties.TryGetValue("Address", out object? addr);
                if (Port.ToString() != addr?.ToString())
                    continue;

                SwDevice = ur.Device;
            }

            // If the device is open and ready
            if (SwDevice == null)
                throw new Exception("USB device not found.");

            if (SwDevice is not IUsbDevice usb)
                throw new Exception("Device is using a WinUSB driver. Use libusbK and create a filter.");

            if (!usb.UsbRegistryInfo.IsAlive)
                usb.ResetDevice();

            if (SwDevice.IsOpen)
                SwDevice.Close();

            SwDevice.Open();

            if (SwDevice is IUsbDevice wholeUsbDevice)
            {
                // This is a "whole" USB device. Before it can be used,
                // the desired configuration and interface must be selected.

                // Select config #1
                wholeUsbDevice.SetConfiguration(1);

                // Claim interface #0.
                bool resagain = wholeUsbDevice.ClaimInterface(0);
                if (!resagain)
                {
                    wholeUsbDevice.ReleaseInterface(0);
                    wholeUsbDevice.ClaimInterface(0);
                }
            }
            else
            {
                Disconnect();
                throw new Exception("Device is using WinUSB driver. Use libusbK and create a filter");
            }

            // open read write endpoints 1.
            reader = SwDevice.OpenEndpointReader(ReadEndpointID.Ep01);
            writer = SwDevice.OpenEndpointWriter(WriteEndpointID.Ep01);

            Connected = true;
        }
    }

    /// <summary>
    /// Disconnects the USB device.
    /// 断开 USB 设备连接。
    /// </summary>
    public void Disconnect()
    {
        lock (_sync)
        {
            if (SwDevice is { IsOpen: true })
            {
                if (SwDevice is IUsbDevice wholeUsbDevice)
                    wholeUsbDevice.ReleaseInterface(0);

                SwDevice.Close();
            }

            reader?.Dispose();
            writer?.Dispose();
            SwDevice = null;
            Connected = false;
        }
    }

    /// <summary>
    /// Reads bytes from the heap default.
    /// 默认从堆读取字节。
    /// </summary>
    public Span<byte> ReadBytes(ulong offset, int length) => ReadBytesUSB(offset, length, RWMethod.Heap);

    /// <summary>
    /// Writes bytes to the heap default.
    /// 默认向堆写入字节。
    /// </summary>
    public void WriteBytes(ReadOnlySpan<byte> data, ulong offset) => WriteBytesUSB(data, offset, RWMethod.Heap);

    /// <summary>
    /// Reads bytes from main memory.
    /// 从主内存读取字节。
    /// </summary>
    public byte[] ReadBytesMain(ulong offset, int length) => ReadBytesUSB(offset, length, RWMethod.Main);

    /// <summary>
    /// Writes bytes to main memory.
    /// 向主内存写入字节。
    /// </summary>
    public void WriteBytesMain(ReadOnlySpan<byte> data, ulong offset) => WriteBytesUSB(data, offset, RWMethod.Main);

    /// <summary>
    /// Reads bytes from absolute memory address.
    /// 从绝对内存地址读取字节。
    /// </summary>
    public byte[] ReadBytesAbsolute(ulong offset, int length) => ReadBytesUSB(offset, length, RWMethod.Absolute);

    /// <summary>
    /// Writes bytes to absolute memory address.
    /// 向绝对内存地址写入字节。
    /// </summary>
    public void WriteBytesAbsolute(ReadOnlySpan<byte> data, ulong offset) => WriteBytesUSB(data, offset, RWMethod.Absolute);

    /// <summary>
    /// Reads multiple absolute memory ranges.
    /// 读取多个绝对内存范围。
    /// </summary>
    public byte[] ReadBytesAbsoluteMulti(Dictionary<ulong, int> offsets) => ReadAbsoluteMultiUSB(offsets);

    /// <summary>
    /// Gets the heap base address.
    /// 获取堆基地址。
    /// </summary>
    /// <returns>The heap base address. / 堆基地址。</returns>
    public ulong GetHeapBase()
    {
        var cmd = SwitchCommand.GetHeapBase();
        SendInternal(cmd);
        var buffer = new byte[(8 * 2) + 1];
        _ = ReadInternal(buffer);
        if (buffer.Length < sizeof(ulong))
        {
            Debug.WriteLine($"{nameof(GetHeapBase)}: Invalid response length");
            return 0;
        }
        return ReadUInt64LittleEndian(buffer);
    }

    /// <summary>
    /// Gets the current Title ID.
    /// 获取当前 Title ID。
    /// </summary>
    /// <returns>The Title ID string. / Title ID 字符串。</returns>
    public string GetTitleID()
    {
        SendInternal(SwitchCommand.GetTitleID(false));
        byte[] baseBytes = ReadBulkUSB();
        if (baseBytes.Length == 0)
        {
            Debug.WriteLine($"{nameof(GetTitleID)}: Invalid response");
            return string.Empty;
        }
        return ReadUInt64LittleEndian(baseBytes).ToString("X16").Trim();
    }

    /// <summary>
    /// Gets the botbase version.
    /// 获取 botbase 版本。
    /// </summary>
    /// <returns>The version string. / 版本字符串。</returns>
    public string GetBotbaseVersion()
    {
        SendInternal(SwitchCommand.GetBotbaseVersion(false));
        byte[] baseBytes = ReadBulkUSB();
        if (baseBytes.Length == 0)
        {
            Debug.WriteLine($"{nameof(GetBotbaseVersion)}: Invalid response");
            return string.Empty;
        }
        return Encoding.UTF8.GetString(baseBytes).Trim('\0');
    }

    /// <summary>
    /// Gets specific game information.
    /// 获取特定游戏信息。
    /// </summary>
    /// <param name="info">The info key to retrieve. / 要检索的信息键。</param>
    /// <returns>The info value. / 信息值。</returns>
    public string GetGameInfo(string info)
    {
        SendInternal(SwitchCommand.GetGameInfo(info, false));
        byte[] baseBytes = ReadBulkUSB();
        if (baseBytes.Length == 0)
        {
            Debug.WriteLine($"{nameof(GetGameInfo)}: Invalid response");
            return string.Empty;
        }
        return Encoding.UTF8.GetString(baseBytes).Trim('\0');
    }

    /// <summary>
    /// Checks if a program is running.
    /// 检查程序是否正在运行。
    /// </summary>
    /// <param name="pid">The process ID. / 进程 ID。</param>
    /// <returns>True if running, false otherwise. / 如果正在运行则为 true，否则为 false。</returns>
    public bool IsProgramRunning(ulong pid)
    {
        SendInternal(SwitchCommand.IsProgramRunning(pid, false));
        byte[] baseBytes = ReadBulkUSB();
        if (baseBytes.Length == 0)
        {
            Debug.WriteLine($"{nameof(IsProgramRunning)}: Invalid response");
            return false;
        }
        return baseBytes.Length == 1 && BitConverter.ToBoolean(baseBytes, 0);
    }

    private int ReadInternal(byte[] buffer)
    {
        try
        {
            byte[] sizeOfReturn = new byte[4];
            if (reader == null)
                throw new Exception("USB device not found or not connected.");

            var ec = reader.Read(sizeOfReturn, 5000, out int ret);
            if (ec != ErrorCode.None && ret == 0)
                throw new Exception(UsbDevice.LastErrorString);

            ec = reader.Read(buffer, 5000, out var lenVal);
            if (ec != ErrorCode.None)
                throw new Exception(UsbDevice.LastErrorString);

            return lenVal;
        }
        catch (Exception ex)
        {
            // Win32Error is returned when the device aborts a transfer, which happens when, for example, readMem() is called with an invalid address.
            // As such, we ignore it to avoid log spam, log other exceptions, and return 0 to maintain connection.
            var lastError = UsbDevice.LastErrorNumber;
            if (lastError is not (int)ErrorCode.Win32Error)
                Debug.WriteLine($"{nameof(ReadInternal)} failed: {ex.Message}");
            return 0;
        }
    }


    private int SendInternal(byte[] buffer)
    {
        try
        {
            if (writer == null)
                throw new Exception("USB device not found or not connected.");

            uint pack = (uint)buffer.Length + 2;
            var ec = writer.Write(BitConverter.GetBytes(pack), 2000, out int ret);
            if (ec != ErrorCode.None && ret == 0)
                throw new Exception(UsbDevice.LastErrorString);

            ec = writer.Write(buffer, 2000, out var l);
            if (ec != ErrorCode.None)
                throw new Exception(UsbDevice.LastErrorString);

            return l;
        }
        catch (Exception ex)
        {
            // Win32Error is returned when the device aborts a transfer, which happens when, for example, readMem() is called with an invalid address.
            // As such, we ignore it to avoid log spam, log other exceptions, and return 0 to maintain connection.
            var lastError = UsbDevice.LastErrorNumber;
            if (lastError is not (int)ErrorCode.Win32Error)
                Debug.WriteLine($"{nameof(SendInternal)} failed: {ex.Message}");
            return 0;
        }
    }

    /// <summary>
    /// Reads data into the buffer.
    /// 将数据读取到缓冲区中。
    /// </summary>
    /// <param name="buffer">The buffer to store read data. / 用于存储读取数据的缓冲区。</param>
    /// <returns>The number of bytes read. / 读取的字节数。</returns>
    public int Read(byte[] buffer)
    {
        lock (_sync)
        {
            return ReadInternal(buffer);
        }
    }

    /// <summary>
    /// Reads bytes via USB from a specific offset using a specified method.
    /// 使用指定方法通过 USB 从特定偏移量读取字节。
    /// </summary>
    /// <param name="offset">The memory offset. / 内存偏移量。</param>
    /// <param name="length">The length of bytes to read. / 要读取的字节长度。</param>
    /// <param name="method">The read method (Heap, Main, Absolute). / 读取方法（堆、主内存、绝对地址）。</param>
    /// <returns>The read data. / 读取的数据。</returns>
    public byte[] ReadBytesUSB(ulong offset, int length, RWMethod method)
    {
        lock (_sync)
        {
            var cmd = method switch
            {
                RWMethod.Heap => SwitchCommand.Peek(offset, length, false),
                RWMethod.Main => SwitchCommand.PeekMain(offset, length, false),
                RWMethod.Absolute => SwitchCommand.PeekAbsolute(offset, length, false),
                _ => SwitchCommand.Peek(offset, length, false),
            };

            SendInternal(cmd);
            return ReadBulkUSB();
        }
    }

    /// <summary>
    /// Reads multiple absolute memory ranges via USB.
    /// 通过 USB 读取多个绝对内存范围。
    /// </summary>
    /// <param name="offsets">A dictionary of offsets and their lengths. / 偏移量及其长度的字典。</param>
    /// <returns>The combined read data. / 合并的读取数据。</returns>
    public byte[] ReadAbsoluteMultiUSB(Dictionary<ulong, int> offsets)
    {
        lock (_sync)
        {
            var cmd = SwitchCommand.PeekAbsoluteMulti(offsets, false);
            SendInternal(cmd);
            return ReadBulkUSB();
        }
    }

    private byte[] ReadBulkUSB()
    {
        // Give it time to push back.
        Thread.Sleep(1);

        lock (_sync)
        {
            try
            {
                if (reader == null)
                    throw new Exception("USB device not found or not connected.");

                // Let usb-botbase tell us the response size.
                byte[] sizeOfReturn = new byte[4];
                var ec = reader.Read(sizeOfReturn, 5000, out int ret);
                if (ec != ErrorCode.None && ret == 0)
                    throw new Exception(UsbDevice.LastErrorString);

                int size = BitConverter.ToInt32(sizeOfReturn, 0);
                byte[] buffer = new byte[size];

                // Loop until we have read everything.
                int transfSize = 0;
                while (transfSize < size)
                {
                    Thread.Sleep(1);
                    ec = reader.Read(buffer, transfSize, Math.Min(reader.ReadBufferSize, size - transfSize), 5000, out int lenVal);
                    if (ec != ErrorCode.None)
                        throw new Exception(UsbDevice.LastErrorString);

                    transfSize += lenVal;
                }
                return buffer;
            }
            catch (Exception ex)
            {
                // Win32Error is returned when the device aborts a transfer, which happens when, for example, readMem() is called with an invalid address.
                // As such, we ignore it to avoid log spam but still return a zero-buffer to avoid crashing the caller, and to maintain connection.
                var lastError = UsbDevice.LastErrorNumber;
                if (lastError is not (int)ErrorCode.Win32Error)
                    Debug.WriteLine($"{nameof(ReadBulkUSB)} failed: {ex.Message}");
                return [0];
            }
        }
    }

    /// <summary>
    /// Writes bytes via USB to a specific offset using a specified method.
    /// 使用指定方法通过 USB 将字节写入特定偏移量。
    /// </summary>
    /// <param name="data">The data to write. / 要写入的数据。</param>
    /// <param name="offset">The memory offset. / 内存偏移量。</param>
    /// <param name="method">The write method. / 写入方法。</param>
    public void WriteBytesUSB(ReadOnlySpan<byte> data, ulong offset, RWMethod method)
    {
        if (data.Length > MaximumTransferSize)
        {
            WriteBytesLarge(data, offset, method);
        }
        else
        {
            WriteSmall(data, offset, method);
        }
    }

    /// <summary>
    /// Writes small chunks of bytes via USB (helper method).
    /// 通过 USB 写入小块字节（辅助方法）。
    /// </summary>
    /// <param name="data">The data to write. / 要写入的数据。</param>
    /// <param name="offset">The memory offset. / 内存偏移量。</param>
    /// <param name="method">The write method. / 写入方法。</param>
    public void WriteSmall(ReadOnlySpan<byte> data, ulong offset, RWMethod method)
    {
        lock (_sync)
        {
            var cmd = method switch
            {
                RWMethod.Heap => SwitchCommand.Poke(offset, data, false),
                RWMethod.Main => SwitchCommand.PokeMain(offset, data, false),
                RWMethod.Absolute => SwitchCommand.PokeAbsolute(offset, data, false),
                _ => SwitchCommand.Poke(offset, data, false),
            };

            SendInternal(cmd);
            Thread.Sleep(1);
        }
    }

    private void WriteBytesLarge(ReadOnlySpan<byte> data, ulong offset, RWMethod method)
    {
        int byteCount = data.Length;
        for (int i = 0; i < byteCount; i += MaximumTransferSize)
        {
            var slice = SliceSafe(data, i, MaximumTransferSize);
            WriteBytesUSB(slice, offset + (ulong)i, method);
        }
    }

    // Taken from SysBot.
    private static ReadOnlySpan<byte> SliceSafe(ReadOnlySpan<byte> src, int offset, int length)
    {
        var delta = src.Length - offset;
        if (delta < length)
        {
            length = delta;
        }

        return src.Slice(offset, length);
    }
}
