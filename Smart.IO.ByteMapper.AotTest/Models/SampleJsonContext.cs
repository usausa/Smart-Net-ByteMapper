namespace Smart.IO.ByteMapper.AotTest.Models;

using System.Text.Json.Serialization;

[JsonSerializable(typeof(SampleRecord))]
[JsonSerializable(typeof(SampleRecord[]))]
internal sealed partial class SampleJsonContext : JsonSerializerContext;
