namespace Smart.IO.ByteMapper.AotTest.Models;

using Smart.IO.ByteMapper;

[MapProfile(14)]
[MapTextMember(nameof(SampleRecord.Code), 0, 8)]
[MapNumberTextMember<int>(nameof(SampleRecord.Qty), 8, 6)]
public sealed class SampleRecordProfile;
