namespace Smart.IO.ByteMapper.Converters;

using System.Text;

public class FastDecimalConverterAdditionalTests
{
    // ---- null書き込み ----

    [Fact]
    public void WhenWriteNullThenFillerFilled()
    {
        var converter = new FastDecimalConverter(10, filler: 0x20);
        Span<byte> buffer = stackalloc byte[10];
        converter.Write(buffer, null);
        Assert.Equal("          ", Encoding.ASCII.GetString(buffer));
    }

    // ---- 右パディング ----

    [Fact]
    public void WhenWriteRightPaddingThenFormattedCorrectly()
    {
        var converter = new FastDecimalConverter(10, scale: 2, padding: Padding.Right);
        Span<byte> buffer = stackalloc byte[10];
        converter.Write(buffer, 12.34m);
        Assert.Equal("12.34     ", Encoding.ASCII.GetString(buffer));
    }

    // ---- groupingSize ----

    [Fact]
    public void WhenWriteWithGroupingSizeThenFormattedCorrectly()
    {
        var converter = new FastDecimalConverter(14, scale: 2, groupingSize: 3, padding: Padding.Left);
        Span<byte> buffer = stackalloc byte[14];
        converter.Write(buffer, 1234567.89m);
        Assert.Equal("  1,234,567.89", Encoding.ASCII.GetString(buffer));
    }

    // ---- 負数 ----

    [Fact]
    public void WhenReadNegativeThenReturnsNegativeDecimal()
    {
        var converter = new FastDecimalConverter(12);
        var buffer = "     -999.99"u8.ToArray().AsSpan();
        Assert.Equal(-999.99m, converter.Read(buffer));
    }

    [Fact]
    public void WhenWriteNegativeThenFormattedCorrectly()
    {
        var converter = new FastDecimalConverter(10, scale: 2, padding: Padding.Left);
        Span<byte> buffer = stackalloc byte[10];
        converter.Write(buffer, -12.34m);
        Assert.Equal("    -12.34", Encoding.ASCII.GetString(buffer));
    }

    // ---- zerofill ----

    [Fact]
    public void WhenReadWithZerofillThenCorrectValue()
    {
        var converter = new FastDecimalConverter(10, scale: 2);
        var buffer = "0000012.34"u8.ToArray().AsSpan();
        Assert.Equal(12.34m, converter.Read(buffer));
    }

    // ---- Size ----

    [Fact]
    public void WhenSizeMatchesLength()
    {
        var converter = new FastDecimalConverter(12);
        Assert.Equal(12, converter.Size);
    }

    // ---- 桁数の境界 ----

    [Theory]
    [InlineData(".11111111111111111111111111111", "0.1111111111111111111111111111")]
    [InlineData(".00000000000000000000000000005", "0.0000000000000000000000000001")]
    [InlineData("0.11111111111111111111111111116", "0.1111111111111111111111111112")]
    [InlineData("0000000000000000000000000000001.50", "1.50")]
    [InlineData("-.5", "-0.5")]
    [InlineData("5.", "5")]
    [InlineData("0", "0")]
    [InlineData(".1111111111111111111111111111x", null)]
    [InlineData(".11111111111111111111111111111x", null)]
    [InlineData("79228162514264337593543950335.5", null)]
    [InlineData("-", null)]
    [InlineData(".", null)]
    public void WhenReadThenDigitsAreRoundedOrRejected(string text, string? expected)
    {
        var result = new FastDecimalConverter(text.Length).Read(System.Text.Encoding.ASCII.GetBytes(text));

        Assert.Equal(expected, result?.ToString(System.Globalization.CultureInfo.InvariantCulture));
    }

    // ---- 0 と桁あふれの書き込み ----

    [Theory]
    [InlineData("0", 6, 0, 0, false, "     0")]
    [InlineData("0", 6, 2, 0, false, "  0.00")]
    [InlineData("0.04", 6, 0, 0, false, "     0")]
    [InlineData("0.0001", 6, 2, 0, false, "  0.00")]
    [InlineData("-0.001", 6, 2, 0, false, "  0.00")]
    [InlineData("-0.005", 6, 2, 0, false, " -0.01")]
    [InlineData("0.5", 6, 0, 0, false, "     1")]
    [InlineData("0", 7, 0, 3, true, "000,000")]
    [InlineData("0.4", 9, 0, 3, true, "0,000,000")]
    [InlineData("-1234", 10, 0, 3, true, "-0,001,234")]
    [InlineData("12345", 3, 0, 0, false, "123")]
    [InlineData("0.5", 2, 1, 0, false, "0.")]
    [InlineData("-0.5", 4, 1, 0, false, "-0.5")]
    [InlineData("123", 3, 0, 3, false, "123")]
    [InlineData("12345", 5, 0, 3, false, "12,34")]
    [InlineData("12345", 6, 0, 3, false, "12,345")]
    [InlineData("-1.23", 4, 2, 0, false, "-1.2")]
    [InlineData("-1.23", 5, 2, 0, false, "-1.23")]
    [InlineData("-1.23", 4, 2, 0, true, "-1.2")]
    [InlineData("99.995", 5, 2, 0, false, "100.0")]
    [InlineData("1.5", 5, 6, 0, false, "1.500")]
    [InlineData("1", 0, 0, 0, false, "")]
    [InlineData("-79228162514264337593543950335", 30, 0, 0, false, "-79228162514264337593543950335")]
    [InlineData("-79228162514264337593543950335", 29, 0, 0, false, "-7922816251426433759354395033")]
    [InlineData("1000000000000000", 17, 0, 0, false, " 1000000000000000")]
    [InlineData("9000000000000001.05", 19, 2, 0, false, "9000000000000001.05")]
    public void WhenWriteThenLeadingCharactersAreKept(string value, int length, byte scale, int groupingSize, bool zerofill, string expected)
    {
        var converter = new FastDecimalConverter(length, scale, groupingSize, zerofill: zerofill);
        var buffer = new byte[length + 2];
        buffer.AsSpan().Fill((byte)'#');

        converter.Write(buffer, Decimal.Parse(value, System.Globalization.CultureInfo.InvariantCulture));

        Assert.Equal(expected + "##", Encoding.ASCII.GetString(buffer));
    }

    [Theory]
    [InlineData("12345", 3, "123")]
    [InlineData("0.04", 3, "0  ")]
    public void WhenWriteWithRightPaddingThenLeadingCharactersAreKept(string value, int length, string expected)
    {
        var buffer = new byte[length];

        new FastDecimalConverter(length, padding: Padding.Right).Write(buffer, Decimal.Parse(value, System.Globalization.CultureInfo.InvariantCulture));

        Assert.Equal(expected, Encoding.ASCII.GetString(buffer));
    }
}
