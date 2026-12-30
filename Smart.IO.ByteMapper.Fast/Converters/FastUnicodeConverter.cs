namespace Smart.IO.ByteMapper.Converters;

using System.Runtime.InteropServices;

// UTF-16LE（.NET 内部表現）文字列コンバーター。
#pragma warning disable IDE0032
public sealed class FastUnicodeConverter
{
    private readonly int size;
    private readonly bool trim;
    private readonly Padding padding;
    private readonly char filler;

    public int Size => size;

    public FastUnicodeConverter(int length, bool trim = true, Padding padding = Padding.Right, char filler = ' ')
    {
        if (length % 2 != 0)
        {
            throw new ArgumentException($"Length must be even. length=[{length}]", nameof(length));
        }

        size = length;
        this.trim = trim;
        this.padding = padding;
        this.filler = filler;
    }

    public string Read(ReadOnlySpan<byte> buffer)
    {
        var chars = MemoryMarshal.Cast<byte, char>(buffer[..size]);
        if (trim)
        {
            if (padding == Padding.Left)
            {
                var idx = chars.IndexOfAnyExcept(filler);
                if (idx < 0)
                {
                    return string.Empty;
                }

                chars = chars[idx..];
            }
            else
            {
                var idx = chars.LastIndexOfAnyExcept(filler);
                if (idx < 0)
                {
                    return string.Empty;
                }

                chars = chars[..(idx + 1)];
            }
        }

        return chars.Length == 0 ? string.Empty : new string(chars);
    }

    public void Write(Span<byte> buffer, string? value)
    {
        var destination = buffer[..size];
        if (String.IsNullOrEmpty(value))
        {
            MemoryMarshal.Cast<byte, char>(destination).Fill(filler);
            return;
        }

        var source = value.AsSpan();
        if (source.Length > size / 2)
        {
            source = source[..(size / 2)];
            if ((source.Length > 0) && Char.IsHighSurrogate(source[^1]) && Char.IsLowSurrogate(value[source.Length]))
            {
                source = source[..^1];
            }
        }

        var text = MemoryMarshal.AsBytes(source);
        if (text.Length == size)
        {
            text.CopyTo(destination);
        }
        else if (padding == Padding.Right)
        {
            text.CopyTo(destination);
            MemoryMarshal.Cast<byte, char>(destination[text.Length..]).Fill(filler);
        }
        else
        {
            var pad = size - text.Length;
            MemoryMarshal.Cast<byte, char>(destination[..pad]).Fill(filler);
            text.CopyTo(destination[pad..]);
        }
    }
}
#pragma warning restore IDE0032
