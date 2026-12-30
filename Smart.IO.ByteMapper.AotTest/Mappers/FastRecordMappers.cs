namespace Smart.IO.ByteMapper.AotTest.Mappers;

using Smart.IO.ByteMapper;
using Smart.IO.ByteMapper.AotTest.Models;

internal static partial class FastRecordMappers
{
    [ByteReader]
    public static partial FastRecord Read(ReadOnlySpan<byte> source);

    [ByteWriter]
    public static partial byte[] Write(FastRecord source);
}
