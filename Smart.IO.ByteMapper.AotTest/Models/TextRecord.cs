namespace Smart.IO.ByteMapper.AotTest.Models;

using Smart.IO.ByteMapper;

[Map(32)]
public sealed class TextRecord
{
    [MapText(0, 10, CodePage = 932)]
    public string Name { get; set; } = default!;

    [MapDateTimeText<DateTime>(10, 8, "yyyyMMdd")]
    public DateTime Date { get; set; }

    [MapDateTimeText<DateOnly>(18, 8, "yyyyMMdd")]
    public DateOnly Day { get; set; }

    [MapDateTimeText<TimeOnly>(26, 6, "HHmmss")]
    public TimeOnly? Time { get; set; }
}
