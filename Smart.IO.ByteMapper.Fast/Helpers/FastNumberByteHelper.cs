namespace Smart.IO.ByteMapper.Helpers;

using System.Globalization;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

internal static partial class FastNumberByteHelper
{
    private const byte Minus = (byte)'-';
    private const byte Num0 = (byte)'0';
    private const byte Dot = (byte)'.';
    private const byte Comma = (byte)',';
    private const int DotDiff = Dot - Num0;
    private const int CommaDiff = Comma - Num0;

    private const ulong UInt64MaxValueDiv10 = UInt64.MaxValue / 10;
    private const ulong UInt64MaxValueMod10 = UInt64.MaxValue % 10;
    private const ulong UInt64MaxValueDiv10Minus1 = UInt64MaxValueDiv10 - 1;

    private const ulong Int64MinValueMagnitude = 1UL << 63;
    private const int UInt64SafeDigits = 19;

    private const int Int64MaxLength = 20;

    private const int DecimalMaxScale = 28;
    private const int DecimalMaxDigits = 29;

    private const int NegativeBitFlag = unchecked((int)0x80000000);

    private static readonly ushort[] Digits2Table = CreateDigits2Table();

    private static ushort[] CreateDigits2Table()
    {
        var table = new ushort[100];
        for (var i = 0; i < 100; i++)
        {
            table[i] = (ushort)(((Num0 + (i / 10)) << 8) | (Num0 + (i % 10)));
        }
        return table;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int Min(int x, int y)
    {
        return x < y ? x : y;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsValidNumber(int value)
    {
        return (uint)value < 10;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static unsafe bool TryParseInt64(ReadOnlySpan<byte> bytes, int index, int length, byte filler, out long value)
    {
        value = 0L;

        fixed (byte* pBase = bytes)
        {
            var p = pBase + index;
            var pEnd = p + length;
            while ((p < pEnd) && (*p == filler))
            {
                p++;
            }

            if (p == pEnd)
            {
                return false;
            }

            var negative = *p == Minus;
            if (negative)
            {
                p++;
            }

            var pStart = p;
            var magnitude = 0UL;
            while (p < pEnd)
            {
                var num = (uint)(*p - Num0);
                if (num > 9)
                {
                    break;
                }

                magnitude = (magnitude * 10) + num;
                p++;
            }

            var count = p - pStart;
            if (((ulong)(count - 1) >= UInt64SafeDigits) && !IsSafeDigits(pStart, p))
            {
                return false;
            }

            while (p < pEnd)
            {
                if (*p != filler)
                {
                    return false;
                }

                p++;
            }

            if ((magnitude > Int64.MaxValue) && !(negative && (magnitude == Int64MinValueMagnitude)))
            {
                return false;
            }

            value = negative ? -(long)magnitude : (long)magnitude;
            return true;
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static unsafe bool IsSafeDigits(byte* p, byte* pEnd)
    {
        if (p == pEnd)
        {
            return false;
        }

        while ((pEnd - p > UInt64SafeDigits) && (*p == Num0))
        {
            p++;
        }

        return pEnd - p <= UInt64SafeDigits;
    }

    public static bool TryParseInt32(ReadOnlySpan<byte> bytes, int index, int length, byte filler, out int value)
    {
        if (TryParseInt64(bytes, index, length, filler, out var result) && (result == (int)result))
        {
            value = (int)result;
            return true;
        }

        value = 0;
        return false;
    }

    public static unsafe void FormatInt32(Span<byte> bytes, int index, int length, int value, Padding padding, bool zerofill, byte filler)
    {
        ref var pTable = ref MemoryMarshal.GetArrayDataReference(Digits2Table);

        fixed (byte* pBase = bytes)
        {
            var pBytes = pBase + index;
            var i = length - 1;

            var negative = value < 0;
            var rest = negative ? 0 - (uint)value : (uint)value;

            while ((i >= 1) && (rest >= 10))
            {
                var q = rest / 100;
                var r = rest - (q * 100);
                var pair = Unsafe.Add(ref pTable, r);
                *(pBytes + i--) = (byte)pair;
                *(pBytes + i--) = (byte)(pair >> 8);
                rest = q;
            }

            if ((rest > 0) || (i == length - 1))
            {
                if ((rest >= 10) || (i < 0))
                {
                    WriteOverflow(bytes, index, length, value);
                    return;
                }

                *(pBytes + i--) = (byte)(Num0 + rest);
            }

            if (negative)
            {
                if (i < 0)
                {
                    WriteOverflow(bytes, index, length, value);
                    return;
                }

                if (zerofill)
                {
                    while (i > 0)
                    {
                        *(pBytes + i--) = Num0;
                    }
                }

                *(pBytes + i--) = Minus;
            }

            if (zerofill)
            {
                while (i >= 0)
                {
                    *(pBytes + i--) = Num0;
                }
            }
            else if (padding == Padding.Left)
            {
                while (i >= 0)
                {
                    *(pBytes + i--) = filler;
                }
            }
            else
            {
                if (i >= 0)
                {
                    var size = length - (i + 1);
                    Buffer.MemoryCopy(pBytes + i + 1, pBytes, size, size);

                    for (var j = size; j < length; j++)
                    {
                        *(pBytes + j) = filler;
                    }
                }
            }
        }
    }

    public static unsafe void FormatInt64(Span<byte> bytes, int index, int length, long value, Padding padding, bool zerofill, byte filler)
    {
        ref var pTable = ref MemoryMarshal.GetArrayDataReference(Digits2Table);

        fixed (byte* pBase = bytes)
        {
            var pBytes = pBase + index;
            var i = length - 1;

            var negative = value < 0;
            var rest = negative ? 0 - (ulong)value : (ulong)value;

            while ((i >= 1) && (rest >= 10))
            {
                var q = rest / 100;
                var r = rest - (q * 100);
                var pair = Unsafe.Add(ref pTable, (int)r);
                *(pBytes + i--) = (byte)pair;
                *(pBytes + i--) = (byte)(pair >> 8);
                rest = q;
            }

            if ((rest > 0) || (i == length - 1))
            {
                if ((rest >= 10) || (i < 0))
                {
                    WriteOverflow(bytes, index, length, value);
                    return;
                }

                *(pBytes + i--) = (byte)(Num0 + rest);
            }

            if (negative)
            {
                if (i < 0)
                {
                    WriteOverflow(bytes, index, length, value);
                    return;
                }

                if (zerofill)
                {
                    while (i > 0)
                    {
                        *(pBytes + i--) = Num0;
                    }
                }

                *(pBytes + i--) = Minus;
            }

            if (zerofill)
            {
                while (i >= 0)
                {
                    *(pBytes + i--) = Num0;
                }
            }
            else if (padding == Padding.Left)
            {
                while (i >= 0)
                {
                    *(pBytes + i--) = filler;
                }
            }
            else
            {
                if (i >= 0)
                {
                    var size = length - (i + 1);
                    Buffer.MemoryCopy(pBytes + i + 1, pBytes, size, size);

                    for (var j = size; j < length; j++)
                    {
                        *(pBytes + j) = filler;
                    }
                }
            }
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void WriteOverflow(Span<byte> bytes, int index, int length, long value)
    {
        Span<byte> buffer = stackalloc byte[Int64MaxLength];
        value.TryFormat(buffer, out _, default, CultureInfo.InvariantCulture);
        buffer[..length].CopyTo(bytes[index..]);
    }

    private struct DecimalMantissa
    {
        private ulong lomid;

        private long hi;

        public readonly int Lo => (int)(lomid & 0xFFFFFFFF);

        public readonly int Mid => (int)((lomid >> 32) & 0xFFFFFFFF);

        public readonly int Hi => (int)hi;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public bool Multiply10AndAdd(ulong value)
        {
            if (hi == 0)
            {
                if (lomid < UInt64MaxValueDiv10Minus1)
                {
                    lomid = (lomid * 10) + value;
                    return true;
                }

                if ((lomid == UInt64MaxValueDiv10) && (value <= UInt64MaxValueMod10))
                {
                    lomid = (lomid * 10) + value;
                    return true;
                }
            }

            var carry2 = (uint)((lomid >> 63) & 0x00000001);
            var carry8 = (uint)((lomid >> 61) & 0x00000007);

            var shift3 = lomid << 3;
            var shift1 = lomid << 1;

            var overflow = IsOverflow(shift3, shift1);
            lomid = shift1 + shift3;

            var addCarry = !overflow && IsOverflow(lomid, value);
            lomid += value;

            hi = (hi << 3) + (hi << 1) + carry2 + carry8;

            if (overflow)
            {
                hi++;
            }
            else if (addCarry)
            {
                hi++;
            }

            return hi <= UInt32.MaxValue;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static bool IsOverflow(ulong value1, ulong value2)
        {
            return UInt64.MaxValue - value1 < value2;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public bool Increment()
        {
            if (lomid < UInt64.MaxValue)
            {
                lomid++;
            }
            else
            {
                lomid = 0;
                hi++;
            }

            return hi <= UInt32.MaxValue;
        }
    }

    public static unsafe bool TryParseDecimal(ReadOnlySpan<byte> bytes, int index, int length, byte filler, out decimal value)
    {
        value = 0m;

        var mantissa = default(DecimalMantissa);
        fixed (byte* pBase = bytes)
        {
            var pBytes = pBase + index;
            var i = 0;
            while ((i < length) && (*(pBytes + i) == filler))
            {
                i++;
            }

            if (i == length)
            {
                return false;
            }

            var negative = *(pBytes + i) == '-';
            i += negative ? 1 : 0;

            var zeroStart = i;
            while ((i < length) && (*(pBytes + i) == Num0))
            {
                i++;
            }

            var hasZero = i > zeroStart;
            var count = 0;
            var dotPos = -1;
            while (i < length)
            {
                var num = *(pBytes + i) - 0x30;
                if (IsValidNumber(num))
                {
                    if (!mantissa.Multiply10AndAdd((ulong)num))
                    {
                        return false;
                    }

                    count++;
                }
                else if (num == DotDiff)
                {
                    dotPos = count;
                    i++;
                    break;
                }
                else if (*(pBytes + i) == filler)
                {
                    i++;
                    while ((i < length) && (*(pBytes + i) == filler))
                    {
                        i++;
                    }

                    if (i != length)
                    {
                        return false;
                    }

                    break;
                }
                else if (num != CommaDiff)
                {
                    return false;
                }

                i++;
            }

            if (dotPos != -1)
            {
                var limit = Min(DecimalMaxDigits, dotPos + DecimalMaxScale);
                while (i < length)
                {
                    var num = *(pBytes + i) - 0x30;
                    if (IsValidNumber(num))
                    {
                        if (count >= limit)
                        {
                            if ((num > 4) && !mantissa.Increment())
                            {
                                return false;
                            }

                            do
                            {
                                i++;
                            }
                            while ((i < length) && IsValidNumber(*(pBytes + i) - 0x30));

                            continue;
                        }

                        // 29 digits can exceed the 96-bit mantissa; overflow must fail like the integer loop.
                        // 29桁は96bit仮数を超え得るため、整数部ループと同様にオーバーフローで失敗させる。
                        if (!mantissa.Multiply10AndAdd((ulong)num))
                        {
                            return false;
                        }

                        count++;
                    }
                    else if (*(pBytes + i) == filler)
                    {
                        i++;
                        while ((i < length) && (*(pBytes + i) == filler))
                        {
                            i++;
                        }

                        if (i != length)
                        {
                            return false;
                        }

                        break;
                    }
                    else
                    {
                        return false;
                    }

                    i++;
                }
            }

            if ((count == 0) && !hasZero)
            {
                return false;
            }

            value = new decimal(
                mantissa.Lo,
                mantissa.Mid,
                mantissa.Hi,
                negative,
                (byte)(dotPos == -1 ? 0 : (count - dotPos)));
            return true;
        }
    }

    public static unsafe void FormatDecimal(
        Span<byte> bytes,
        int index,
        int length,
        decimal value,
        byte scale,
        int groupingSize,
        Padding padding,
        bool zerofill,
        byte filler)
    {
        Span<int> bits = stackalloc int[4];
        Decimal.GetBits(value, bits);
        var negative = (bits[3] & NegativeBitFlag) != 0;
        var decimalScale = (bits[3] >> 16) & 0x7F;

        var lo = 0L;
        var hi = 0L;

        var bit = bits[0];
        if (bit != 0)
        {
            AddBitBlockValue(ref lo, ref hi, 0, bit & 0b11111111);
            AddBitBlockValue(ref lo, ref hi, 1, (bit >> 8) & 0b11111111);
            AddBitBlockValue(ref lo, ref hi, 2, (bit >> 16) & 0b11111111);
            AddBitBlockValue(ref lo, ref hi, 3, (bit >> 24) & 0b11111111);
        }

        bit = bits[1];
        if (bit != 0)
        {
            AddBitBlockValue(ref lo, ref hi, 4, bit & 0b11111111);
            AddBitBlockValue(ref lo, ref hi, 5, (bit >> 8) & 0b11111111);
            AddBitBlockValue(ref lo, ref hi, 6, (bit >> 16) & 0b11111111);
            AddBitBlockValue(ref lo, ref hi, 7, (bit >> 24) & 0b11111111);
        }

        bit = bits[2];
        if (bit != 0)
        {
            AddBitBlockValue(ref lo, ref hi, 8, bit & 0b11111111);
            AddBitBlockValue(ref lo, ref hi, 9, (bit >> 8) & 0b11111111);
            AddBitBlockValue(ref lo, ref hi, 10, (bit >> 16) & 0b11111111);
            AddBitBlockValue(ref lo, ref hi, 11, (bit >> 24) & 0b11111111);
        }

        var work = stackalloc byte[30];
        var workSize = 0;
        var workPointer = 0;

        var rest = (ulong)lo;
        while (rest > 0)
        {
            var q = rest / 10;
            work[workSize++] = (byte)(rest - (q * 10));
            rest = q;
        }

        if (hi > 0)
        {
            workSize = 15;
            rest = (ulong)hi;
            while (rest > 0)
            {
                var q = rest / 10;
                work[workSize++] = (byte)(rest - (q * 10));
                rest = q;
            }
        }

        if (scale < decimalScale)
        {
            workPointer = decimalScale - scale;
            if (work[workPointer - 1] > 4)
            {
                var i = workPointer;
                var carry = true;
                while (carry && (i < workSize))
                {
                    if (work[i] == 9)
                    {
                        work[i++] = 0;
                    }
                    else
                    {
                        work[i] += 1;
                        carry = false;
                    }
                }

                if (carry)
                {
                    workSize++;
                    work[i] = 1;
                }
            }
        }

        if (workPointer >= workSize)
        {
            workPointer = workSize;
            negative = false;
        }

        var integerDigits = Math.Max(workSize - workPointer - Min(scale, decimalScale), 1);
        var required = (negative ? 1 : 0) + integerDigits + (scale > 0 ? scale + 1 : 0);
        if (groupingSize > 0)
        {
            required += (integerDigits - 1) / groupingSize;
        }

        if (required > length)
        {
            WriteOverflow(bytes, index, length, value, scale, groupingSize, required);
            return;
        }

        fixed (byte* pBase = bytes)
        {
            var pBytes = pBase + index;
            var i = length - 1;

            if (scale > 0)
            {
                var limit = scale - decimalScale;
                for (var j = 0; j < limit; j++)
                {
                    *(pBytes + i--) = Num0;
                }

                limit = Min(scale, decimalScale);
                for (var j = 0; j < limit; j++)
                {
                    if (workPointer < workSize)
                    {
                        *(pBytes + i--) = (byte)(Num0 + work[workPointer++]);
                    }
                    else
                    {
                        *(pBytes + i--) = Num0;
                    }
                }

                *(pBytes + i--) = Dot;
            }

            var groupingCount = 0;

            if (workPointer == workSize)
            {
                *(pBytes + i--) = Num0;
                groupingCount++;
            }
            else if (groupingSize <= 0)
            {
                var limit = workSize - workPointer;
                for (var j = 0; j < limit; j++)
                {
                    *(pBytes + i--) = (byte)(Num0 + work[workPointer++]);
                }
            }
            else
            {
                while (workPointer < workSize)
                {
                    if (groupingCount == groupingSize)
                    {
                        *(pBytes + i--) = Comma;
                        groupingCount = 0;
                    }

                    *(pBytes + i--) = (byte)(Num0 + work[workPointer++]);
                    groupingCount++;
                }
            }

            if (zerofill)
            {
                var end = negative ? 1 : 0;
                while (i >= end)
                {
                    if (groupingCount == groupingSize)
                    {
                        *(pBytes + i--) = Comma;
                        groupingCount = 0;
                    }
                    else
                    {
                        *(pBytes + i--) = Num0;
                        groupingCount++;
                    }
                }

                if (negative)
                {
                    *pBytes = Minus;
                }
            }
            else
            {
                if (negative)
                {
                    *(pBytes + i--) = Minus;
                }

                if (padding == Padding.Left)
                {
                    while (i >= 0)
                    {
                        *(pBytes + i--) = filler;
                    }
                }
                else if (i >= 0)
                {
                    var size = length - (i + 1);
                    Buffer.MemoryCopy(pBytes + i + 1, pBytes, size, size);

                    for (var j = size; j < length; j++)
                    {
                        *(pBytes + j) = filler;
                    }
                }
            }
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void WriteOverflow(Span<byte> bytes, int index, int length, decimal value, byte scale, int groupingSize, int required)
    {
        Span<byte> buffer = stackalloc byte[required];
        FormatDecimal(buffer, 0, required, value, scale, groupingSize, Padding.Left, false, 0);
        buffer[..length].CopyTo(bytes[index..]);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void AddBitBlockValue(ref long lo, ref long hi, int block, int bits)
    {
        var baseIndex = (block << 9) + (bits << 1);

        int carry;
        var value = lo + Table[baseIndex];
        if (value >= 1000000000000000L)
        {
            lo = value - 1000000000000000L;
            carry = 1;
        }
        else
        {
            lo = value;
            carry = 0;
        }

        hi = hi + Table[baseIndex + 1] + carry;
    }
}
