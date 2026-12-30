namespace Smart.IO.ByteMapper.Converters;

using System.Text;

public class FastDateTimeOffsetConverterTests
{
    [Fact]
    public void WhenReadValidDateThenReturnsDateTimeOffset()
    {
        var converter = new FastDateTimeOffsetConverter("yyyyMMdd");
        var buffer = "20240315"u8.ToArray().AsSpan();
        var result = converter.Read(buffer);
        Assert.NotNull(result);
        Assert.Equal(2024, result.Value.Year);
        Assert.Equal(3, result.Value.Month);
        Assert.Equal(15, result.Value.Day);
    }

    [Fact]
    public void WhenReadEmptyThenReturnsNull()
    {
        var converter = new FastDateTimeOffsetConverter("yyyyMMdd");
        var buffer = "        "u8.ToArray().AsSpan();
        Assert.Null(converter.Read(buffer));
    }

    [Fact]
    public void WhenWriteNullThenFillsFiller()
    {
        var converter = new FastDateTimeOffsetConverter("yyyyMMdd");
        Span<byte> buffer = stackalloc byte[8];
        converter.Write(buffer, null);
        Assert.Equal("        ", Encoding.ASCII.GetString(buffer));
    }

    [Fact]
    public void WhenWriteWithUtcKindThenFormattedCorrectly()
    {
        var converter = new FastDateTimeOffsetConverter("yyyyMMddHHmmss", DateTimeKind.Utc);
        var dto = new DateTimeOffset(2024, 6, 1, 12, 0, 0, TimeSpan.Zero);
        Span<byte> buffer = stackalloc byte[14];
        converter.Write(buffer, dto);
        Assert.Equal("20240601120000", Encoding.ASCII.GetString(buffer));
    }

    [Fact]
    public void WhenReadWithUtcKindThenOffsetIsZero()
    {
        var converter = new FastDateTimeOffsetConverter("yyyyMMddHHmmss", DateTimeKind.Utc);
        var buffer = "20240601120000"u8.ToArray().AsSpan();
        var result = converter.Read(buffer);
        Assert.NotNull(result);
        Assert.Equal(TimeSpan.Zero, result.Value.Offset);
    }

    [Fact]
    public void WhenSizeMatchesFormatLength()
    {
        var converter = new FastDateTimeOffsetConverter("yyyyMMddHHmmss");
        Assert.Equal(14, converter.Size);
    }

    [Theory]
    [InlineData(DateTimeKind.Unspecified)]
    [InlineData(DateTimeKind.Utc)]
    [InlineData(DateTimeKind.Local)]
    public void WhenRoundTripThenInstantIsSame(DateTimeKind kind)
    {
        var converter = new FastDateTimeOffsetConverter("yyyyMMddHHmmss", kind);
        var value = new DateTimeOffset(2024, 6, 1, 12, 0, 0, TimeSpan.FromHours(5));
        var buffer = new byte[14];
        converter.Write(buffer, value);

        Assert.Equal(value, converter.Read(buffer));
    }

    [Fact]
    public void WhenWriteWithLocalKindThenLocalTimeIsWritten()
    {
        var converter = new FastDateTimeOffsetConverter("yyyyMMddHHmmss", DateTimeKind.Local);
        var value = new DateTimeOffset(2024, 6, 1, 12, 0, 0, TimeSpan.FromHours(5));
        var buffer = new byte[14];
        converter.Write(buffer, value);

        Assert.Equal(value.LocalDateTime.ToString("yyyyMMddHHmmss", System.Globalization.CultureInfo.InvariantCulture), Encoding.ASCII.GetString(buffer));
    }

    [Theory]
    [InlineData("000101", 2000)]
    [InlineData("490101", 2049)]
    [InlineData("500101", 1950)]
    [InlineData("990101", 1999)]
    public void WhenReadTwoDigitYearThenSameAsCore(string text, int year)
    {
        var buffer = Encoding.ASCII.GetBytes(text);
        var expected = new DateTime(year, 1, 1);

        Assert.Equal(expected, new FastDateTimeConverter("yyMMdd").Read(buffer));
        Assert.Equal(expected, new DateTimeTextConverter<DateTime>(6, "yyMMdd").Read(buffer));
        Assert.Equal(new DateTimeOffset(expected, TimeSpan.Zero), new FastDateTimeOffsetConverter("yyMMdd").Read(buffer));
    }

    [Theory]
    [InlineData("xx0101")]
    [InlineData("  0101")]
    [InlineData("1x0101")]
    public void WhenReadInvalidTwoDigitYearThenReturnsNull(string text)
    {
        Assert.Null(new FastDateTimeConverter("yyMMdd").Read(Encoding.ASCII.GetBytes(text)));
    }

    [Theory]
    [InlineData("HHmm", "1234", DateTimeKind.Unspecified, 0, 0)]
    [InlineData("HHmmssfff", "123456789", DateTimeKind.Local, 56, 789)]
    public void WhenReadTimeOnlyThenDateIsToday(string format, string text, DateTimeKind kind, int second, int millisecond)
    {
        var buffer = Encoding.ASCII.GetBytes(text);
        var before = DateTime.Today;

        var value = new FastDateTimeConverter(format, kind).Read(buffer);
        var offsetValue = new FastDateTimeOffsetConverter(format, kind).Read(buffer);

        var after = DateTime.Today;
        var time = new TimeSpan(0, 12, 34, second, millisecond);
        Assert.InRange(value!.Value, before + time, after + time);
        Assert.Equal(kind, value.Value.Kind);
        Assert.InRange(offsetValue!.Value.DateTime, before + time, after + time);
    }

    [Theory]
    [InlineData("MMdd", "0304", 3, 4)]
    [InlineData("dd", "05", 1, 5)]
    [InlineData("MM", "07", 7, 1)]
    public void WhenReadWithoutYearThenYearIsCurrent(string format, string text, int month, int day)
    {
        var before = DateTime.Today.Year;

        var value = new FastDateTimeConverter(format).Read(Encoding.ASCII.GetBytes(text));

        Assert.InRange(value!.Value.Year, before, DateTime.Today.Year);
        Assert.Equal(month, value.Value.Month);
        Assert.Equal(day, value.Value.Day);
    }
}
