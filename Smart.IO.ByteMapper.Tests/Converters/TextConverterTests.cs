// ReSharper disable RedundantArgumentDefaultValue
namespace Smart.IO.ByteMapper.Converters;

using System.Text;

public class TextConverterTests
{
    [Fact]
    public void WhenWriteAndReadThenSameString()
    {
        var converter = new TextConverter(8, true, Padding.Right, 0x20, 20127);
        var buffer = new byte[8];
        converter.Write(buffer, "Hello");
        Assert.Equal("Hello", converter.Read(buffer));
    }

    [Fact]
    public void WhenWriteShortStringThenPaddedRight()
    {
        var converter = new TextConverter(8, false, Padding.Right, 0x20, 20127);
        var buffer = new byte[8];
        converter.Write(buffer, "AB");
        // "AB      " (6 spaces)
        Assert.Equal((byte)'A', buffer[0]);
        Assert.Equal((byte)'B', buffer[1]);
        for (var i = 2; i < 8; i++)
        {
            Assert.Equal(0x20, buffer[i]);
        }
    }

    [Fact]
    public void WhenWriteShortStringThenPaddedLeft()
    {
        var converter = new TextConverter(8, false, Padding.Left, 0x20, 20127);
        var buffer = new byte[8];
        converter.Write(buffer, "AB");
        // "      AB"
        for (var i = 0; i < 6; i++)
        {
            Assert.Equal(0x20, buffer[i]);
        }
        Assert.Equal((byte)'A', buffer[6]);
        Assert.Equal((byte)'B', buffer[7]);
    }

    [Fact]
    public void WhenReadWithTrimThenStripped()
    {
        var converter = new TextConverter(8, true, Padding.Right, 0x20, 20127);
        var buffer = "Hello   "u8.ToArray();
        Assert.Equal("Hello", converter.Read(buffer));
    }

    [Fact]
    public void WhenReadWithoutTrimThenNotStripped()
    {
        var converter = new TextConverter(8, false, Padding.Right, 0x20, 20127);
        var buffer = "Hello   "u8.ToArray();
        Assert.Equal("Hello   ", converter.Read(buffer));
    }

    [Fact]
    public void WhenWriteNullThenFillerFilled()
    {
        var converter = new TextConverter(4, true, Padding.Right, 0x20, 20127);
        var buffer = new byte[4];
        converter.Write(buffer, null);
        Assert.All(buffer, b => Assert.Equal(0x20, b));
    }

    [Fact]
    public void WhenSizeMatchesLength()
    {
        var converter = new TextConverter(16, true, Padding.Right, 0x20, 20127);
        Assert.Equal(16, converter.Size);
    }

    // ---- 大きいバッファ（ArrayPool経路） ----

    [Fact]
    public void WhenWriteLargeStringThenLargeFieldRoundTrip()
    {
        var converter = new TextConverter(600, true, Padding.Right, 0x20, 20127);
        var buffer = new byte[600];
        var value = new string('X', 580);
        converter.Write(buffer, value);
        Assert.Equal(value, converter.Read(buffer));
    }

    [Fact]
    public void WhenWriteLargeStringIntoSmallFieldThenTruncated()
    {
        var converter = new TextConverter(8, false, Padding.Right, 0x20, 20127);
        var buffer = new byte[8];
        converter.Write(buffer, new string('A', 600));
        Assert.All(buffer, static b => Assert.Equal((byte)'A', b));
    }

    [Theory]
    [InlineData(5, 65001, Padding.Right, "あいう", "あ")]
    [InlineData(6, 65001, Padding.Right, "あいう", "あい")]
    [InlineData(5, 65001, Padding.Left, "あいう", "あ")]
    [InlineData(2, 65001, Padding.Right, "あ", "")]
    [InlineData(5, 65001, Padding.Right, "a😀b", "a😀")]
    [InlineData(4, 65001, Padding.Right, "a😀b", "a")]
    [InlineData(5, 932, Padding.Right, "あいう", "あい")]
    [InlineData(5, 932, Padding.Left, "あいう", "あい")]
    [InlineData(4, 932, Padding.Right, "aｱあい", "aｱあ")]
    [InlineData(3, 932, Padding.Right, "ｱｲｳｴ", "ｱｲｳ")]
    [InlineData(3, 932, Padding.Right, "熙熙", "熙")]
    [InlineData(1, 932, Padding.Right, "あ", "")]
    [InlineData(4, 932, Padding.Right, "あaいう", "あa")]
    [InlineData(4, 932, Padding.Left, "ｱあいう", "ｱあ")]
    [InlineData(4, 932, Padding.Right, "熙a熙熙", "熙a")]
    [InlineData(3, 936, Padding.Right, "汉汉", "汉")]
    [InlineData(4, 936, Padding.Right, "汉a汉汉", "汉a")]
    [InlineData(4, 949, Padding.Left, "한a한한", "한a")]
    [InlineData(4, 950, Padding.Right, "繁a繁繁", "繁a")]
    [InlineData(9, 50220, Padding.Right, "あいう", "あ")]
    [InlineData(3, 1200, Padding.Right, "😀", "")]
    [InlineData(3, 20127, Padding.Left, "abcd", "abc")]
    [InlineData(3, 1252, Padding.Right, "éàüö", "éàü")]
    [InlineData(2, 1252, Padding.Right, "a😀", "a?")]
    [InlineData(2, 1252, Padding.Right, "あいう", "??")]
    [InlineData(0, 1252, Padding.Right, "a", "")]
    [InlineData(0, 932, Padding.Right, "あ", "")]
    [InlineData(6, 932, Padding.Left, "あいうえ", "あいう")]
    [InlineData(6, 932, Padding.Left, "あaいう", "あaい")]
    [InlineData(4, 932, Padding.Right, "〜あい", "?あ")]
    public void WhenWriteExceedsSizeThenCharacterIsNotSplit(int size, int codePage, Padding padding, string value, string expected)
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        var buffer = new byte[size];
        new TextConverter(size, padding: padding, codePage: codePage).Write(buffer, value);

        var bytes = Encoding.GetEncoding(codePage).GetBytes(expected);
        var filler = Enumerable.Repeat((byte)0x20, size - bytes.Length);
        Assert.Equal(padding == Padding.Right ? bytes.Concat(filler) : filler.Concat(bytes), buffer);
    }

    [Theory]
    [InlineData(7, 65001, Padding.Right, "あい")]
    [InlineData(7, 65001, Padding.Left, "あい")]
    [InlineData(6, 65001, Padding.Left, "あい")]
    [InlineData(7, 932, Padding.Right, "あいｱ")]
    [InlineData(7, 932, Padding.Left, "あいｱ")]
    [InlineData(7, 932, Padding.Left, "abcdef")]
    [InlineData(6, 932, Padding.Right, "あいう")]
    [InlineData(7, 936, Padding.Left, "汉汉")]
    public void WhenWriteFitsThenPaddedWithinField(int size, int codePage, Padding padding, string value)
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        var buffer = Enumerable.Repeat((byte)0xEE, size + 4).ToArray();
        new TextConverter(size, padding: padding, filler: 0x40, codePage: codePage).Write(buffer, value);

        var bytes = Encoding.GetEncoding(codePage).GetBytes(value);
        var filler = Enumerable.Repeat((byte)0x40, size - bytes.Length);
        var field = padding == Padding.Right ? bytes.Concat(filler) : filler.Concat(bytes);
        Assert.Equal(field.Concat(Enumerable.Repeat((byte)0xEE, 4)), buffer);
    }

    [Theory]
    [InlineData(65001, 7, 2)]
    [InlineData(65001, 601, 200)]
    [InlineData(932, 7, 3)]
    [InlineData(932, 601, 300)]
    [InlineData(54936, 7, 3)]
    public void WhenWriteLongStringThenOnlyFieldIsWritten(int codePage, int size, int count)
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        var buffer = Enumerable.Repeat((byte)0xEE, size + 4).ToArray();
        new TextConverter(size, codePage: codePage).Write(buffer, new string('あ', 1000));

        var bytes = Encoding.GetEncoding(codePage).GetBytes(new string('あ', count));
        var filler = Enumerable.Repeat((byte)0x20, size - bytes.Length);
        Assert.Equal(bytes.Concat(filler).Concat(Enumerable.Repeat((byte)0xEE, 4)), buffer);
    }

    [Theory]
    [InlineData(5, "a\ufffd ")]
    [InlineData(3, "a  ")]
    public void WhenWriteInvalidSurrogateAsUtf8ThenReplaced(int size, string expected)
    {
        var buffer = new byte[size];
        new TextConverter(size, codePage: 65001).Write(buffer, "a\ud83d");

        Assert.Equal(Encoding.UTF8.GetBytes(expected), buffer);
    }
}
