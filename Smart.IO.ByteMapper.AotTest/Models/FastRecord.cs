namespace Smart.IO.ByteMapper.AotTest.Models;

using Smart.IO.ByteMapper;

[Map(58)]
public sealed class FastRecord
{
    [MapFastInteger<int>(0, 10)]
    public int? Id { get; set; }

    [MapFastDecimal(10, 12, Scale = 2)]
    public decimal? Amount { get; set; }

    [MapFastDateTime(22, "yyyyMMdd")]
    public DateTime? Date { get; set; }

    [MapFastDateTimeOffset(30, "yyyyMMdd")]
    public DateTimeOffset? Stamp { get; set; }

    [MapFastUnicode(38, 20)]
    public string Name { get; set; } = default!;
}
