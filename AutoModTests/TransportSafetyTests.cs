using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading.Tasks;
using PKHeX.Core.Injection;
using Xunit;

namespace AutoModTests;

public static class TransportSafetyTests
{
    [Theory]
    [InlineData("A0B1", true)]
    [InlineData("A0", false)]
    [InlineData("A0G1", false)]
    [InlineData("A0B100", false)]
    public static void HexDecoderRejectsIncompleteOrMalformedFrames(string hex, bool valid)
    {
        byte[] output = [0x55, 0x55];
        if (valid)
        {
            PKHeX.Core.Injection.Decoder.ConvertHexByteStringToBytes(Encoding.ASCII.GetBytes(hex), output);
            Assert.Equal(new byte[] { 0xA0, 0xB1 }, output);
        }
        else
        {
            Assert.Throws<InvalidDataException>(() => PKHeX.Core.Injection.Decoder.ConvertHexByteStringToBytes(Encoding.ASCII.GetBytes(hex), output));
            Assert.Equal(new byte[] { 0x55, 0x55 }, output);
        }
    }

    [Theory]
    [InlineData("A0B1\n", true)]
    [InlineData("A0\n", false)]
    [InlineData("A0G1\n", false)]
    [InlineData("A0B1", false)]
    public static async Task TcpRejectsShortMalformedAndUnterminatedResponses(string response, bool valid)
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var server = Task.Run(async () =>
        {
            using var client = await listener.AcceptTcpClientAsync();
            using var stream = client.GetStream();
            while (stream.ReadByte() is int b && b >= 0 && b != '\n') { }
            foreach (byte b in Encoding.ASCII.GetBytes(response))
            {
                stream.WriteByte(b);
                await Task.Delay(1);
            }
        });
        var bot = new SysBotMini { IP = "127.0.0.1", Port = ((IPEndPoint)listener.LocalEndpoint).Port };
        bot.Connect();
        try
        {
            if (valid)
                Assert.Equal(new byte[] { 0xA0, 0xB1 }, bot.ReadBytesMain(0, 2));
            else
            {
                var error = Record.Exception(() => bot.ReadBytesMain(0, 2));
                Assert.True(error is IOException or InvalidDataException or SocketException, $"Unexpected error: {error}");
                Assert.False(bot.Connected);
            }
        }
        finally { bot.Disconnect(); }
        await server;
    }

    [Fact]
    public static void ZABoxLengthMustMatchExistingRamStride()
    {
        Assert.Equal(345, GameSlotLayout.GetWritePayloadSize(LiveHeXVersion.ZA_v202));
        GameSlotLayout.ValidateBoxPayload(LiveHeXVersion.ZA_v202, 408 * 30);
        Assert.Throws<InvalidDataException>(() => GameSlotLayout.ValidateBoxPayload(LiveHeXVersion.ZA_v202, 344 * 30));
    }
}
