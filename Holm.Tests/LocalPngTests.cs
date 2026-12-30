using System;
using System.Buffers.Binary;

namespace WinNotch.Tests;

public sealed class LocalPngTests
{
    [Theory]
    [InlineData(3840, 2160, true)]
    [InlineData(7680, 4320, true)]
    [InlineData(10000, 10000, false)]
    [InlineData(0, 40, false)]
    [InlineData(1, 20000, false)]
    [InlineData(-1, 5, false)]
    public void Checks_header_and_size_before_decoding(int w, int h, bool accepted)
    {
        byte[] raw = Convert.FromHexString("89504E470D0A1A0A0000000D494844520000000000000000");
        BinaryPrimitives.WriteInt32BigEndian(raw.AsSpan(16), w);
        BinaryPrimitives.WriteInt32BigEndian(raw.AsSpan(20), h);
        Assert.Equal(accepted, LocalPng.Dimensions(raw, out _, out _));
        Assert.False(LocalPng.Dimensions(raw.AsSpan(0, 23), out _, out _));
        raw[15] = 0;
        Assert.False(LocalPng.Dimensions(raw, out _, out _));
    }
}
