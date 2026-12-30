namespace Smart.IO.ByteMapper.Converters;

using System.Globalization;
using System.Text;

public class NumberTextConverterTests
{
    // ---- int ----

    [Fact]
    public void WhenIntReadValidValueThenReturnsInt()
    {
        var converter = new NumberTextConverter<int>(8);
        var buffer = "    1234"u8.ToArray();
        Assert.Equal(1234, converter.Read(buffer));
    }

    [Fact]
    public void WhenIntReadAllFillerThenReturnsNull()
    {
        var converter = new NumberTextConverter<int>(4);
        var buffer = "    "u8.ToArray();
        Assert.Null(converter.Read(buffer));
    }

    [Fact]
    public void WhenIntWriteNullThenFillerFilled()
    {
        var converter = new NumberTextConverter<int>(4);
        var buffer = new byte[4];
        converter.Write(buffer, null);
        Assert.Equal("    ", Encoding.ASCII.GetString(buffer));
    }

    [Fact]
    public void WhenIntNullRoundTripThenNull()
    {
        var converter = new NumberTextConverter<int>(4);
        var buffer = new byte[4];
        converter.Write(buffer, null);
        Assert.Null(converter.Read(buffer));
    }

    [Fact]
    public void WhenIntWriteThenFormattedCorrectly()
    {
        var converter = new NumberTextConverter<int>(8, padding: Padding.Left);
        var buffer = new byte[8];
        converter.Write(buffer, 42);
        Assert.Equal("      42", Encoding.ASCII.GetString(buffer));
    }

    [Fact]
    public void WhenIntRoundTripThenSameValue()
    {
        var converter = new NumberTextConverter<int>(10);
        var buffer = new byte[10];
        converter.Write(buffer, -9999);
        Assert.Equal(-9999, converter.Read(buffer));
    }

    // ---- long ----

    [Fact]
    public void WhenLongReadValidValueThenReturnsLong()
    {
        var converter = new NumberTextConverter<long>(21);
        var buffer = "  1234567890123456789"u8.ToArray();
        Assert.Equal(1234567890123456789L, converter.Read(buffer));
    }

    [Fact]
    public void WhenLongRoundTripThenSameValue()
    {
        var converter = new NumberTextConverter<long>(21);
        var buffer = new byte[21];
        converter.Write(buffer, long.MaxValue);
        Assert.Equal(long.MaxValue, converter.Read(buffer));
    }

    // ---- short ----

    [Fact]
    public void WhenShortRoundTripThenSameValue()
    {
        var converter = new NumberTextConverter<short>(6);
        var buffer = new byte[6];
        converter.Write(buffer, short.MaxValue);
        Assert.Equal(short.MaxValue, converter.Read(buffer));
    }

    // ---- 既定の Style ----

    [Theory]
    [InlineData("      12.5")]
    [InlineData("  1,234.56")]
    [InlineData("     -0.25")]
    public void WhenStyleIsOmittedThenDecimalPointCanBeRead(string text)
    {
        var buffer = Encoding.ASCII.GetBytes(text);

        Assert.Equal(Decimal.Parse(text, CultureInfo.InvariantCulture), new NumberTextConverter<decimal>(10).Read(buffer));
        Assert.Equal(Double.Parse(text, CultureInfo.InvariantCulture), new NumberTextConverter<double>(10).Read(buffer));
        Assert.Equal(Single.Parse(text, CultureInfo.InvariantCulture), new NumberTextConverter<float>(10).Read(buffer));
    }

    [Fact]
    public void WhenStyleIsOmittedThenExponentCanBeRead()
    {
        var buffer = new byte[10];
        var converter = new NumberTextConverter<double>(10);

        converter.Write(buffer, 1.5E+20);

        Assert.Equal(1.5E+20, converter.Read(buffer));
        Assert.Throws<FormatException>(() => new NumberTextConverter<decimal>(10).Read(buffer));
    }

    [Fact]
    public void WhenStyleIsOmittedThenIntegerRejectsDecimalPoint()
    {
        Assert.Throws<FormatException>(() => new NumberTextConverter<int>(4).Read(" 1.0"u8));
        Assert.Throws<FormatException>(() => new NumberTextConverter<long>(5).Read("1,234"u8));
        Assert.Throws<FormatException>(() => new NumberTextConverter<short>(5).Read("1,234"u8));
    }

    [Fact]
    public void WhenStyleIsSpecifiedThenSpecifiedStyleIsUsed()
    {
        Assert.Throws<FormatException>(() => new NumberTextConverter<decimal>(4, style: NumberStyles.Integer).Read("12.5"u8));
    }

    // ---- decimal ----

    [Fact]
    public void WhenDecimalReadValidValueThenReturnsDecimal()
    {
        var converter = new NumberTextConverter<decimal>(12, style: NumberStyles.Number);
        var buffer = "    1234.56 "u8.ToArray();
        Assert.Equal(1234.56m, converter.Read(buffer));
    }

    [Fact]
    public void WhenDecimalRoundTripThenSameValue()
    {
        var converter = new NumberTextConverter<decimal>(14, style: NumberStyles.Number);
        var buffer = new byte[14];
        converter.Write(buffer, 9999.99m);
        Assert.Equal(9999.99m, converter.Read(buffer));
    }

    [Fact]
    public void WhenDecimalReadAllFillerThenReturnsNull()
    {
        var converter = new NumberTextConverter<decimal>(12, style: NumberStyles.Number);
        var buffer = "            "u8.ToArray();
        Assert.Null(converter.Read(buffer));
    }

    [Fact]
    public void WhenDecimalWriteNullThenFillerFilled()
    {
        var converter = new NumberTextConverter<decimal>(12, style: NumberStyles.Number);
        var buffer = new byte[12];
        converter.Write(buffer, null);
        Assert.Equal("            ", Encoding.ASCII.GetString(buffer));
    }

    // ---- right padding ----

    [Fact]
    public void WhenIntWriteRightPaddingThenFormattedCorrectly()
    {
        var converter = new NumberTextConverter<int>(8, padding: Padding.Right);
        var buffer = new byte[8];
        converter.Write(buffer, 100);
        Assert.Equal("100     ", Encoding.ASCII.GetString(buffer));
    }

    // ---- 大きいフィールド（ArrayPool経路） ----

    [Fact]
    public void WhenLargeFieldIntRoundTripThenSameValue()
    {
        var converter = new NumberTextConverter<int>(300);
        var buffer = new byte[300];
        converter.Write(buffer, -123456);
        Assert.Equal(-123456, converter.Read(buffer));
    }

    [Fact]
    public void WhenLargeFieldDecimalRoundTripThenSameValue()
    {
        var converter = new NumberTextConverter<decimal>(300, style: NumberStyles.Number);
        var buffer = new byte[300];
        converter.Write(buffer, 12345.67m);
        Assert.Equal(12345.67m, converter.Read(buffer));
    }

    // ---- Size ----

    [Fact]
    public void WhenSizeMatchesLength()
    {
        var converter = new NumberTextConverter<int>(10);
        Assert.Equal(10, converter.Size);
    }

    // ---- culture ----

    [Theory]
    [InlineData(Culture.Current, "     1,5")]
    [InlineData(Culture.Invariant, "     1.5")]
    public void WhenCultureIsChangedThenCurrentCultureIsUsed(Culture culture, string expected)
    {
        var original = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("en-US");
            var converter = new NumberTextConverter<decimal>(8, culture: culture);
            var buffer = new byte[8];
            converter.Write(buffer, 1.5m);
            Assert.Equal("     1.5", Encoding.ASCII.GetString(buffer));

            CultureInfo.CurrentCulture = new CultureInfo("de-DE");
            converter.Write(buffer, 1.5m);

            Assert.Equal(expected, Encoding.ASCII.GetString(buffer));
            Assert.Equal(1.5m, converter.Read(buffer));
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }
}
