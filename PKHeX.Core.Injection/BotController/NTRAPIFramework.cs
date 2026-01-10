using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Sockets;
using System.Text;
using System.Threading;

namespace PKHeX.Core.Injection;

/// <summary>
/// Represents a request to read memory, optionally dumping to a file or handling via callback.
/// 表示读取内存的请求，可选择转储到文件或通过回调处理。
/// </summary>
/// <param name="IsCallback">Whether to handle data via callback. / 是否通过回调处理数据。</param>
/// <param name="FileName">The filename to dump data to (optional). / 要将数据转储到的文件名（可选）。</param>
public record ReadMemRequest(bool IsCallback = true, string? FileName = null);

/// <summary>
/// Event arguments for when data is ready.
/// 数据就绪时的事件参数。
/// </summary>
/// <param name="Seq">The sequence number of the request. / 请求的序列号。</param>
/// <param name="Data">The received data. / 接收到的数据。</param>
public record DataReadyEventArgs(uint Seq, byte[] Data);

/// <summary>
/// Event arguments for when information is ready.
/// 信息就绪时的事件参数。
/// </summary>
/// <param name="Info">The information string. / 信息字符串。</param>
public record InfoReadyEventArgs(string Info);

/// <summary>
/// Represents a waiting data request with its handler.
/// 表示带有处理程序的等待数据请求。
/// </summary>
/// <param name="Data">The buffer to store received data. / 用于存储接收数据的缓冲区。</param>
/// <param name="Handler">The handler to execute when data is ready. / 数据就绪时要执行的处理程序。</param>
/// <param name="Arguments">Optional arguments for the handler. / 处理程序的可选参数。</param>
public record DataReadyWaiting(byte[] Data, DataReadyWaiting.DataHandler Handler, object? Arguments)
{
    public delegate void DataHandler(object dataArguments);
}

/// <summary>
/// Client for communicating with the NTR debugger on the 3DS.
/// 用于与 3DS 上的 NTR 调试器进行通信的客户端。
/// </summary>
public sealed class NTR
{
    private string _host = "192.168.1.106";
    private int _port = 8000;

    public bool IsConnected;
    private TcpClient? _tcp;

    // Initialized on Connect
    private NetworkStream? _netStream;
    private Thread? _packetRecvThread;
    private Thread? _heartbeatThread;

    private int _heartbeatSendable;
    private readonly Lock _syncLock = new();

    public event EventHandler<DataReadyEventArgs> DataReady = null!;
    public event EventHandler Connected = null!;
    public event EventHandler<InfoReadyEventArgs> InfoReady = null!;

    private readonly Dictionary<uint, DataReadyWaiting> _waitingForData = [];
    private readonly Dictionary<uint, ReadMemRequest> _pendingReadMem = [];

    private delegate void LogDelegate(string l);
    private readonly LogDelegate _delLastLog;
    public string Lastlog = "";

    public int PID = -1;
    private uint _currentSeq;

    /// <summary>
    /// Initializes a new instance of the <see cref="NTR"/> class.
    /// 初始化 <see cref="NTR"/> 类的新实例。
    /// </summary>
    public NTR()
    {
        DataReady += HandleDataReady;
        Connected += ConnectCheck;
        InfoReady += GetGame;
        _delLastLog = LastLog;
    }

    private void LastLog(string l) => Lastlog = l;

    private void OnDataReady(DataReadyEventArgs e) => DataReady.Invoke(this, e);

    private void OnConnected(EventArgs e) => Connected.Invoke(this, e);

    private void OnInfoReady(InfoReadyEventArgs e) => InfoReady.Invoke(this, e);

    private static string ByteToHex(byte[] datBuf) => datBuf.Aggregate("", (current, b) => current + (b.ToString("X2") + " "));

    /// <summary>
    /// Adds a request to the waiting queue for data retrieval.
    /// 将请求添加到等待队列以进行数据检索。
    /// </summary>
    /// <param name="newkey">The sequence number key. / 序列号键。</param>
    /// <param name="newvalue">The waiting data object. / 等待的数据对象。</param>
    public void AddWaitingForData(uint newkey, DataReadyWaiting newvalue) => _waitingForData.Add(newkey, newvalue);

    /// <summary>
    /// Sends a request to list running processes.
    /// 发送列出正在运行进程的请求。
    /// </summary>
    public void ListProcess() => SendEmptyPacket(5);

    /// <summary>
    /// Reads memory from a specific address.
    /// 从特定地址读取内存。
    /// </summary>
    /// <param name="addr">The memory address to start reading from. / 开始读取的内存地址。</param>
    /// <param name="size">The number of bytes to read. / 要读取的字节数。</param>
    /// <param name="pid">The process ID. / 进程 ID。</param>
    /// <returns>The sequence number of the request. / 请求的序列号。</returns>
    public uint Data(uint addr, uint size = 0x100, int pid = -1) => SendReadMemPacket(addr, size, (uint)pid);

    /// <summary>
    /// Writes data to a specific memory address.
    /// 将数据写入特定内存地址。
    /// </summary>
    /// <param name="addr">The memory address to write to. / 要写入的内存地址。</param>
    /// <param name="buf">The data buffer to write. / 要写入的数据缓冲区。</param>
    /// <param name="pid">The process ID. / 进程 ID。</param>
    public void Write(uint addr, ReadOnlySpan<byte> buf, int pid = -1) => SendWriteMemPacket(addr, (uint)pid, buf);

    /// <summary>
    /// Connects to the NTR server at the specified host and port.
    /// 连接到指定主机和端口的 NTR 服务器。
    /// </summary>
    /// <param name="host">The hostname or IP address. / 主机名或 IP 地址。</param>
    /// <param name="port">The port number. / 端口号。</param>
    public void Connect(string host, int port)
    {
        SetServer(host, port);
        ConnectToServer();
    }

    private static int ReadNetworkStream(Stream stream, byte[] buf, int length)
    {
        var index = 0;
        do
        {
            var len = stream.Read(buf, index, length - index);
            if (len == 0)
                return 0;

            index += len;
        } while (index < length);
        return length;
    }

    private void SendHeartBeat()
    {
        var hbstarted = false;
        do
        {
            Thread.Sleep(1000);
            if (!IsConnected)
                continue;

            SendHeartbeatPacket();
            hbstarted = true;
        } while (!hbstarted || IsConnected);
    }

    private void PacketRecvThreadStart()
    {
        var buf = new byte[84];
        var args = new uint[16];
        var stream = _netStream ?? throw new ArgumentNullException(nameof(_netStream));

        while (true)
        {
            try
            {
                var ret = ReadNetworkStream(stream, buf, buf.Length);
                if (ret == 0)
                    break;

                var magic = BitConverter.ToUInt32(buf, 0);
                var seq = BitConverter.ToUInt32(buf, 4);

                var cmd = BitConverter.ToUInt32(buf, 12);
                var t = 12;
                for (var i = 0; i < args.Length; i++)
                {
                    t += 4;
                    args[i] = BitConverter.ToUInt32(buf, t);
                }
                var dataLen = BitConverter.ToUInt32(buf, t + 4);
                if (cmd != 0)
                    Log($"packet: cmd = {cmd}, dataLen = {dataLen}");

                if (magic != 0x12345678)
                {
                    Log($"broken protocol: magic = {magic}, seq = {seq}");
                    break;
                }

                if (cmd == 0)
                {
                    if (dataLen != 0)
                    {
                        var dataBuf = new byte[dataLen];
                        ReadNetworkStream(stream, dataBuf, dataBuf.Length);
                        var logMsg = Encoding.UTF8.GetString(dataBuf);
                        OnInfoReady(new InfoReadyEventArgs(logMsg));
                        Log(logMsg);
                    }
                    lock (_syncLock)
                        _heartbeatSendable = 1;
                    continue;
                }
                if (dataLen != 0)
                {
                    var dataBuf = new byte[dataLen];
                    ReadNetworkStream(stream, dataBuf, dataBuf.Length);
                    HandlePacket(cmd, seq, dataBuf);
                }
            }
            catch (Exception e)
            {
                Log(e.Message);
                break;
            }
        }

        Log("Server disconnected.");
        Disconnect(false);
    }

    private void HandleReadMem(uint seq, byte[] dataBuf)
    {
        if (!_pendingReadMem.Remove(seq, out var requestDetails))
        {
            Log("seq not in pending readmems, ignored");
            return;
        }

        if (requestDetails.FileName != null)
        {
            string fileName = requestDetails.FileName;
            FileStream fs = new(fileName, FileMode.Create);
            fs.Write(dataBuf, 0, dataBuf.Length);
            fs.Close();
            Log("dump saved into " + fileName + " successfully");
        }
        else if (requestDetails.IsCallback)
        {
            // Copies the data, truncates if necessary
            var dataBufCopy = new byte[dataBuf.Length];
            dataBuf.CopyTo(dataBufCopy, 0);
            var e = new DataReadyEventArgs(seq, dataBufCopy);
            OnDataReady(e);
        }
        else
        {
            Log(ByteToHex(dataBuf));
        }
    }

    private void HandlePacket(uint cmd, uint seq, byte[] dataBuf)
    {
        if (cmd == 9)
            HandleReadMem(seq, dataBuf);
    }

    private void SetServer(string serverHost, int serverPort)
    {
        _host = serverHost;
        _port = serverPort;
    }

    private void ConnectToServer()
    {
        if (_tcp != null)
            Disconnect();

        try
        {
            _tcp = new TcpClient { NoDelay = true };
            _tcp.Connect(_host, _port);
            _currentSeq = 0;
            _netStream = _tcp.GetStream();
            _heartbeatSendable = 1;
            _packetRecvThread = new Thread(PacketRecvThreadStart);
            _packetRecvThread.Start();
            _heartbeatThread = new Thread(SendHeartBeat);
            _heartbeatThread.Start();
            Log("Server connected.");
            OnConnected(EventArgs.Empty);
            IsConnected = true;
        }
        catch
        {
            Console.WriteLine("Could not connect, make sure the IP is correct, you're running NTR and you're online in-game!");
        }
    }

    /// <summary>
    /// Disconnects from the NTR server.
    /// 断开与 NTR 服务器的连接。
    /// </summary>
    /// <param name="waitPacketThread">Whether to wait for the packet receiving thread to finish. / 是否等待数据包接收线程完成。</param>
    public void Disconnect(bool waitPacketThread = true)
    {
        try
        {
            _tcp?.Close();
            if (waitPacketThread)
            {
                _packetRecvThread?.Join();
                _heartbeatThread?.Join();
            }
        }
        catch (Exception ex)
        {
            Log(ex.Message);
        }
        _tcp = null;
        IsConnected = false;
    }

    private void SendPacket(uint type, uint cmd, Span<uint> args, uint dataLen)
    {
        _currentSeq += 1000;
        var buf = new byte[84];
        var t = 12;
        BitConverter.GetBytes(0x12345678).CopyTo(buf, 0);
        BitConverter.GetBytes(_currentSeq).CopyTo(buf, 4);
        BitConverter.GetBytes(type).CopyTo(buf, 8);
        BitConverter.GetBytes(cmd).CopyTo(buf, 12);
        for (var i = 0; i < 16; i++)
        {
            t += 4;
            uint arg = 0;
            if (args.Length != 0)
                arg = args[i];

            BitConverter.GetBytes(arg).CopyTo(buf, t);
        }
        BitConverter.GetBytes(dataLen).CopyTo(buf, t + 4);
        var stream = _netStream ?? throw new ArgumentNullException(nameof(_netStream));
        stream.Write(buf, 0, buf.Length);
    }

    private uint SendReadMemPacket(uint addr, uint size, uint pid)
    {
        SendEmptyPacket(9, pid, addr, size);
        _pendingReadMem.Add(_currentSeq, new ReadMemRequest());
        return _currentSeq;
    }

    private void SendWriteMemPacket(uint addr, uint pid, ReadOnlySpan<byte> buf)
    {
        Span<uint> args = stackalloc uint[16];
        args[0] = pid;
        args[1] = addr;
        args[2] = (uint)buf.Length;
        SendPacket(1, 10, args, args[2]);
        var stream = _netStream ?? throw new ArgumentNullException(nameof(_netStream));
        stream.Write(buf);
    }

    private void SendHeartbeatPacket()
    {
        if (_tcp == null)
            return;

        lock (_syncLock)
        {
            if (_heartbeatSendable != 1)
                return;

            _heartbeatSendable = 0;
            SendPacket(0, 0, null, 0);
        }
    }

    private void SendEmptyPacket(uint cmd, uint arg0 = 0, uint arg1 = 0, uint arg2 = 0)
    {
        var args = new uint[16];

        args[0] = arg0;
        args[1] = arg1;
        args[2] = arg2;
        SendPacket(0, cmd, args, 0);
    }

    private void Log(string msg)
    {
        try
        {
            _delLastLog(msg);
        }
        catch (Exception ex)
        {
            Console.WriteLine(ex);
        }
    }

    private static readonly string[] pnamestr =
    [
        "kujira-1",
        "kujira-2",
        "sango-1",
        "sango-2",
        "salmon",
        "niji_loc",
        "momiji",
    ];

    private void GetGame(object? sender, InfoReadyEventArgs e)
    {
        string? pname;
        string log = e.Info;
        if ((pname = Array.Find(pnamestr, log.Contains)) == null)
        {
            return;
        }

        pname = ", pname:" + pname.PadLeft(9);
        string pidaddr = log.Substring(log.IndexOf(pname, StringComparison.Ordinal) - 10, 10);
        PID = Convert.ToInt32(pidaddr, 16);

        // NFC patch to keep connection on. Write the last byte only.
        // NFC ON: E3A01001, NFC OFF: E3A01000
        uint offset = 0;
        if (log.Contains("niji_loc"))
        {
            offset = 0x3E14C0; // Sun and Moon
        }
        else if (log.Contains("momiji"))
        {
            if (log.Contains("1b5100"))
                offset = 0x3F3428; // Ultra Moon 
            else
                offset = 0x3F3424; // Ultra Sun
        }
        else
        {
            return;
        }
        Write(offset, [0], PID);
    }

    private void HandleDataReady(object? sender, DataReadyEventArgs e)
    {
        // We move data processing to a separate thread. This way even if processing takes a long time, the netcode doesn't hang.
        if (_waitingForData.TryGetValue(e.Seq, out DataReadyWaiting? args))
        {
            Array.Copy(e.Data, args.Data, Math.Min(e.Data.Length, args.Data.Length));
#pragma warning disable CS8622 // Nullability of reference types in type of parameter doesn't match the target delegate (possibly because of nullability attributes).
            Thread t = new(new ParameterizedThreadStart(args.Handler));
#pragma warning restore CS8622 // Nullability of reference types in type of parameter doesn't match the target delegate (possibly because of nullability attributes).
            t.Start(args);
            _waitingForData.Remove(e.Seq);
        }
    }

    private void ConnectCheck(object? sender, EventArgs e)
    {
        ListProcess();
        IsConnected = true;
    }
}
