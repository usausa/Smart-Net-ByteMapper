namespace Smart.IO.ByteMapper.Converters;

using System.Buffers;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Unicode;

#pragma warning disable IDE0032
public sealed class TextConverter
{
    private readonly int size;
    private readonly bool trim;
    private readonly Padding padding;
    private readonly byte filler;
    private readonly Encoding encoding;
    private readonly int codePage;
    private readonly bool isSingleByte;
    private readonly bool isDoubleByte;
    private readonly int directLength;

    public int Size => size;

    public TextConverter(int length, bool trim = true, Padding padding = Padding.Right, byte filler = 0x20, int codePage = CodePages.Ascii)
    {
        size = length;
        encoding = ByteMapperHelpers.ResolveEncoding(codePage);
        this.codePage = encoding.CodePage;
        isSingleByte = encoding.IsSingleByte;
        isDoubleByte = this.codePage is 932 or 936 or 949 or 950;
        directLength = isSingleByte ? size : isDoubleByte ? size / 2 : 0;
        this.trim = trim;
        this.padding = padding;
        this.filler = filler;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public string Read(ReadOnlySpan<byte> source)
    {
        var start = 0;
        var count = size;
        if (trim)
        {
            ByteMapperHelpers.TrimRange(source, ref start, ref count, padding, filler);
        }
        if (count == 0)
        {
            return string.Empty;
        }

        return encoding.GetString(source.Slice(start, count));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Write(Span<byte> destination, string? value)
    {
        if (String.IsNullOrEmpty(value))
        {
            destination[..size].Fill(filler);
            return;
        }

        if (codePage == CodePages.Utf8)
        {
            Utf8.FromUtf16(value, destination[..size], out _, out var written);
            FillPadding(destination[..size], written);
            return;
        }

        if (value.Length <= directLength)
        {
            FillPadding(destination[..size], encoding.GetBytes(value, destination));
            return;
        }

        WriteLong(destination, value);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void WriteLong(Span<byte> destination, ReadOnlySpan<char> source)
    {
        if (isSingleByte)
        {
            encoding.GetBytes(source[..size], destination);
            return;
        }

        if (isDoubleByte)
        {
            if (((size & 1) == 0) && (size > 0) && IsWide(source[0]) && IsWide(source[(size / 2) - 1]) &&
                (encoding.GetBytes(source[..(size / 2)], destination) == size))
            {
                return;
            }

            if (source.Length > size)
            {
                source = source[..size];
            }
        }

        var maxByteCount = encoding.GetMaxByteCount(source.Length);
        if (maxByteCount <= ByteMapperHelpers.StackallocByteThreshold)
        {
            WriteCore(destination, source, stackalloc byte[maxByteCount]);
        }
        else
        {
            WriteWithPooledBuffer(destination, source, maxByteCount);
        }
    }

    private static bool IsWide(char value) => value is >= '\u3000' and < '\ud800';

    private void FillPadding(Span<byte> destination, int count)
    {
        if (count == destination.Length)
        {
            return;
        }

        if (padding == Padding.Right)
        {
            destination[count..].Fill(filler);
        }
        else
        {
            var pad = destination.Length - count;
            destination[..count].CopyTo(destination[pad..]);
            destination[..pad].Fill(filler);
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void WriteCore(Span<byte> destination, ReadOnlySpan<char> value, Span<byte> encoded)
    {
        var count = encoding.GetBytes(value, encoded);
        if (count > size)
        {
            count = isDoubleByte && (count == value.Length * 2) ? size & ~1 : TruncateCharacter(value, encoded);
        }

        ByteMapperHelpers.CopyWithPadding(encoded[..count], destination, size, padding, filler);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private int TruncateCharacter(ReadOnlySpan<char> value, Span<byte> encoded)
    {
        if (!isDoubleByte)
        {
            return encoding.GetBytes(value[..FindFitLength(value)], encoded);
        }

        var start = size;
        while ((start > 0) && IsLeadByte(codePage, encoded[start - 1]))
        {
            start--;
        }

        return size - ((size - start) & 1);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsLeadByte(int codePage, byte value) =>
        (value >= 0x81) && ((codePage == 932) ? value is < 0xA0 or (>= 0xE0 and <= 0xFC) : value <= 0xFE);

    private int FindFitLength(ReadOnlySpan<char> value)
    {
        var low = 0;
        var high = Math.Min(value.Length, size + 1);
        while (high - low > 1)
        {
            var middle = (low + high) / 2;
            if (encoding.GetByteCount(value[..middle]) <= size)
            {
                low = middle;
            }
            else
            {
                high = middle;
            }
        }

        return (low > 0) && Char.IsSurrogatePair(value[low - 1], value[low]) ? low - 1 : low;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void WriteWithPooledBuffer(Span<byte> destination, ReadOnlySpan<char> value, int maxByteCount)
    {
        var encoded = ArrayPool<byte>.Shared.Rent(maxByteCount);
        try
        {
            WriteCore(destination, value, encoded.AsSpan(0, maxByteCount));
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(encoded);
        }
    }
}
#pragma warning restore IDE0032
