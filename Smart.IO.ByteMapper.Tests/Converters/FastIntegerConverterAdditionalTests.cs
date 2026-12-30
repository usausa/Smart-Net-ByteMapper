namespace Smart.IO.ByteMapper.Converters;

using System;
using System.Text;

public class FastIntegerConverterAdditionalTests
{
    // ---- null書き込み ----

    [Fact]
    public void WhenIntWriteNullThenFillerFilled()
    {
        var converter = new FastIntegerConverter<int>(6, filler: 0x20);
        Span<byte> buffer = stackalloc byte[6];
        converter.Write(buffer, null);
        Assert.Equal("      ", Encoding.ASCII.GetString(buffer));
    }

    [Fact]
    public void WhenShortWriteNullThenFillerFilled()
    {
        var converter = new FastIntegerConverter<short>(4, filler: 0x20);
        Span<byte> buffer = stackalloc byte[4];
        converter.Write(buffer, null);
        Assert.Equal("    ", Encoding.ASCII.GetString(buffer));
    }

    [Fact]
    public void WhenLongWriteNullThenFillerFilled()
    {
        var converter = new FastIntegerConverter<long>(8, filler: 0x20);
        Span<byte> buffer = stackalloc byte[8];
        converter.Write(buffer, null);
        Assert.Equal("        ", Encoding.ASCII.GetString(buffer));
    }

    // ---- short ----

    [Fact]
    public void WhenShortReadValidValueThenReturnsShort()
    {
        var converter = new FastIntegerConverter<short>(5);
        var buffer = "  123"u8.ToArray().AsSpan();
        Assert.Equal((short)123, converter.Read(buffer));
    }

    [Fact]
    public void WhenShortReadEmptyThenReturnsNull()
    {
        var converter = new FastIntegerConverter<short>(4);
        var buffer = "    "u8.ToArray().AsSpan();
        Assert.Null(converter.Read(buffer));
    }

    [Fact]
    public void WhenShortRoundTripThenSameValue()
    {
        var converter = new FastIntegerConverter<short>(6);
        Span<byte> buffer = stackalloc byte[6];
        converter.Write(buffer, short.MaxValue);
        Assert.Equal(short.MaxValue, converter.Read(buffer));
    }

    // ---- long ----

    [Fact]
    public void WhenLongReadValidValueThenReturnsLong()
    {
        var converter = new FastIntegerConverter<long>(21);
        var buffer = "  1234567890123456789"u8.ToArray().AsSpan();
        Assert.Equal(1234567890123456789L, converter.Read(buffer));
    }

    [Fact]
    public void WhenLongReadEmptyThenReturnsNull()
    {
        var converter = new FastIntegerConverter<long>(6);
        var buffer = "      "u8.ToArray().AsSpan();
        Assert.Null(converter.Read(buffer));
    }

    [Fact]
    public void WhenLongRoundTripNegativeThenSameValue()
    {
        var converter = new FastIntegerConverter<long>(20);
        Span<byte> buffer = stackalloc byte[20];
        converter.Write(buffer, -1234567890123456789L);
        Assert.Equal(-1234567890123456789L, converter.Read(buffer));
    }

    // ---- 右パディング ----

    [Fact]
    public void WhenIntWriteRightPaddingThenFormattedCorrectly()
    {
        var converter = new FastIntegerConverter<int>(8, padding: Padding.Right);
        Span<byte> buffer = stackalloc byte[8];
        converter.Write(buffer, 123);
        Assert.Equal("123     ", Encoding.ASCII.GetString(buffer));
    }

    // ---- zerofill + 負数 ----

    [Fact]
    public void WhenIntWriteZerofillNegativeThenFormattedCorrectly()
    {
        var converter = new FastIntegerConverter<int>(8, zerofill: true);
        Span<byte> buffer = stackalloc byte[8];
        converter.Write(buffer, -42);
        Assert.Equal("-0000042", Encoding.ASCII.GetString(buffer));
    }

    // ---- Size ----

    [Fact]
    public void WhenSizeMatchesLength()
    {
        var converter = new FastIntegerConverter<int>(10);
        Assert.Equal(10, converter.Size);
    }

    // ---- 範囲外・数字なし ----

    [Theory]
    [InlineData("2147483647", 2147483647)]
    [InlineData("-2147483648", -2147483648)]
    [InlineData("00000000000000000000000000000042", 42)]
    [InlineData("2147483648", null)]
    [InlineData("-2147483649", null)]
    [InlineData("99999999999999999999", null)]
    [InlineData("18446744073709551616", null)]
    [InlineData("-", null)]
    [InlineData("  -  ", null)]
    public void WhenIntReadThenValueOutOfRangeIsNull(string text, int? expected)
    {
        Assert.Equal(expected, new FastIntegerConverter<int>(text.Length).Read(Encoding.ASCII.GetBytes(text)));
    }

    [Theory]
    [InlineData("32767", (short)32767)]
    [InlineData("-32768", (short)-32768)]
    [InlineData("32768", null)]
    [InlineData("-32769", null)]
    public void WhenShortReadThenValueOutOfRangeIsNull(string text, short? expected)
    {
        Assert.Equal(expected, new FastIntegerConverter<short>(text.Length).Read(Encoding.ASCII.GetBytes(text)));
    }

    [Theory]
    [InlineData("9223372036854775807", 9223372036854775807L)]
    [InlineData("-9223372036854775808", -9223372036854775808L)]
    [InlineData("00000000000000000009223372036854775807", 9223372036854775807L)]
    [InlineData("9223372036854775808", null)]
    [InlineData("-9223372036854775809", null)]
    [InlineData("18446744073709551617", null)]
    public void WhenLongReadThenValueOutOfRangeIsNull(string text, long? expected)
    {
        Assert.Equal(expected, new FastIntegerConverter<long>(text.Length).Read(Encoding.ASCII.GetBytes(text)));
    }

    [Fact]
    public void WhenTypeIsNotSupportedThenThrows()
    {
        var converter = new FastIntegerConverter<byte>(3);

        Assert.Throws<NotSupportedException>(() => converter.Read("  1"u8));
        Assert.Throws<NotSupportedException>(() => converter.Write(new byte[3], 1));
    }

    // ---- 0 と桁あふれの書き込み ----

    [Theory]
    [InlineData(0, 3, (int)Padding.Left, false, "  0")]
    [InlineData(0, 3, (int)Padding.Right, false, "0  ")]
    [InlineData(0, 3, (int)Padding.Left, true, "000")]
    [InlineData(0, 1, (int)Padding.Left, false, "0")]
    [InlineData(100, 3, (int)Padding.Left, false, "100")]
    [InlineData(-12, 3, (int)Padding.Left, false, "-12")]
    [InlineData(-12, 5, (int)Padding.Right, false, "-12  ")]
    [InlineData(-12, 5, (int)Padding.Left, true, "-0012")]
    [InlineData(12345, 3, (int)Padding.Left, false, "123")]
    [InlineData(12345, 4, (int)Padding.Right, false, "1234")]
    [InlineData(12345, 4, (int)Padding.Left, true, "1234")]
    [InlineData(-12345, 4, (int)Padding.Left, false, "-123")]
    [InlineData(-12345, 5, (int)Padding.Left, false, "-1234")]
    [InlineData(-1, 1, (int)Padding.Left, false, "-")]
    [InlineData(1, 0, (int)Padding.Left, false, "")]
    [InlineData(Int32.MinValue, 11, (int)Padding.Left, false, "-2147483648")]
    [InlineData(Int32.MinValue, 10, (int)Padding.Left, false, "-214748364")]
    [InlineData(Int32.MinValue, 13, (int)Padding.Left, true, "-002147483648")]
    public void WhenIntWriteThenLeadingCharactersAreKept(int value, int length, int padding, bool zerofill, string expected)
    {
        var converter = new FastIntegerConverter<int>(length, (Padding)padding, zerofill);
        var buffer = new byte[length + 2];
        buffer.AsSpan().Fill((byte)'#');

        converter.Write(buffer, value);

        Assert.Equal(expected + "##", Encoding.ASCII.GetString(buffer));
    }

    [Theory]
    [InlineData((short)0, 3, "  0")]
    [InlineData((short)12345, 3, "123")]
    [InlineData((short)-32768, 6, "-32768")]
    [InlineData((short)-32768, 5, "-3276")]
    public void WhenShortWriteThenLeadingCharactersAreKept(short value, int length, string expected)
    {
        var buffer = new byte[length];

        new FastIntegerConverter<short>(length).Write(buffer, value);

        Assert.Equal(expected, Encoding.ASCII.GetString(buffer));
    }

    [Theory]
    [InlineData(0L, 3, (int)Padding.Left, false, "  0")]
    [InlineData(0L, 3, (int)Padding.Right, false, "0  ")]
    [InlineData(123456789012L, 11, (int)Padding.Left, false, "12345678901")]
    [InlineData(123456789012L, 12, (int)Padding.Left, false, "123456789012")]
    [InlineData(-123456789012L, 12, (int)Padding.Left, false, "-12345678901")]
    [InlineData(-12L, 5, (int)Padding.Left, true, "-0012")]
    [InlineData(1L, 0, (int)Padding.Left, false, "")]
    [InlineData(Int64.MaxValue, 18, (int)Padding.Left, false, "922337203685477580")]
    [InlineData(Int64.MinValue, 20, (int)Padding.Left, false, "-9223372036854775808")]
    [InlineData(Int64.MinValue, 19, (int)Padding.Left, false, "-922337203685477580")]
    public void WhenLongWriteThenLeadingCharactersAreKept(long value, int length, int padding, bool zerofill, string expected)
    {
        var converter = new FastIntegerConverter<long>(length, (Padding)padding, zerofill);
        var buffer = new byte[length + 2];
        buffer.AsSpan().Fill((byte)'#');

        converter.Write(buffer, value);

        Assert.Equal(expected + "##", Encoding.ASCII.GetString(buffer));
    }

    [Fact]
    public void WhenZeroIsWrittenThenReadReturnsZero()
    {
        var converter = new FastIntegerConverter<int>(3);
        var buffer = new byte[3];

        converter.Write(buffer, 0);

        Assert.Equal(0, converter.Read(buffer));
    }
}
