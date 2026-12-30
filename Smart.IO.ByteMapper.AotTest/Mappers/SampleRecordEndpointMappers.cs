namespace Smart.IO.ByteMapper.AotTest.Mappers;

using Smart.IO.ByteMapper;
using Smart.IO.ByteMapper.AotTest.Models;
using Smart.IO.ByteMapper.AspNetCore;

[ByteMapperEndpoint]
internal static partial class SampleRecordEndpointMappers
{
    [ByteReader]
    public static partial void Read(ReadOnlySpan<byte> source, SampleRecord target);

    [ByteWriter]
    public static partial void Write(Span<byte> destination, SampleRecord source);

    [ByteReader(Profile = typeof(SampleRecordProfile))]
    public static partial void ReadProfile(ReadOnlySpan<byte> source, SampleRecord target);

    [ByteWriter(Profile = typeof(SampleRecordProfile))]
    public static partial void WriteProfile(Span<byte> destination, SampleRecord source);
}
