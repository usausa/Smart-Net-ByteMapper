namespace Smart.IO.ByteMapper.AotTest.Mappers;

using Smart.IO.ByteMapper;
using Smart.IO.ByteMapper.AotTest.Models;

internal static partial class TextRecordMappers
{
    [ByteReader]
    public static partial TextRecord Read(ReadOnlySpan<byte> source);

    [ByteWriter]
    public static partial byte[] Write(TextRecord source);
}
