using System;
using System.Globalization;
using System.IO;
using System.Numerics;
using System.Text;

namespace DungeonBuilder.M0.Gameplay.DungeonSpatial
{
    /// <summary>
    /// The one way a native save writes and reads a decimal number (owner decision 2026-12-25). Only whole-number
    /// arithmetic is used, so the text depends on no engine, .NET version, platform or language setting.
    ///
    /// The rules, version 1:
    /// - Digits: the number rounded to 15 significant digits, half to even. If that does not read back as exactly the same
    ///   number, 17 digits. Zeros at the end are left out.
    /// - From 0.00001 up to, but not including, 1000000000000000 the digits are written out: 457.63424281433095, 40, 0.5.
    /// - Every other number has one digit before the point and a power of ten: 1.5e-7, 1e15.
    /// - Zero is 0 and negative zero is -0. Infinity and not-a-number are refused.
    /// - Reading takes the nearest number, half to even.
    /// </summary>
    internal static class SaveNumber
    {
        internal const string Invalid = "save.number.invalid";
        private const int ShortDigits = 15, AllDigits = 17, SmallestPlain = -5, LargestPlain = 15, MaximumText = 400;
        private const int MantissaBits = 52, LowestExponent = -1074, HighestExponent = 971, ExponentMask = 0x7ff;
        private const long HiddenBit = 1L << MantissaBits, WholeLimit = 1000000000000000L;
        private static readonly BigInteger[] Powers = Table();

        internal static string Write(double value)
        {
            long bits = BitConverter.DoubleToInt64Bits(value);
            bool negative = bits < 0;
            int field = (int)(bits >> MantissaBits) & ExponentMask;
            long mantissa = bits & (HiddenBit - 1);
            if (field == ExponentMask) throw new InvalidDataException(Invalid);
            if (field == 0 && mantissa == 0) return negative ? "-0" : "0";
            int exponent = field == 0 ? LowestExponent : field + LowestExponent - 1;
            if (field != 0) mantissa |= HiddenBit;
            // A small whole number needs no search for its digits.
            if (exponent <= 0 && exponent > -MantissaBits - 1 && (mantissa & ((1L << -exponent) - 1)) == 0)
            {
                long whole = mantissa >> -exponent;
                if (whole < WholeLimit) return (negative ? "-" : string.Empty) + whole.ToString(CultureInfo.InvariantCulture);
            }
            string digits = Digits(mantissa, exponent, ShortDigits, out int scale);
            if (Nearest(BigInteger.Parse(digits, NumberStyles.None, CultureInfo.InvariantCulture), scale - digits.Length) !=
                (bits & long.MaxValue))
                digits = Digits(mantissa, exponent, AllDigits, out scale);
            return Layout(negative, digits, scale);
        }

        /// <summary>Any JSON number, correctly rounded.</summary>
        internal static bool TryRead(string text, out double value)
        {
            value = 0;
            if (string.IsNullOrEmpty(text) || text.Length > MaximumText) return false;
            int at = 0;
            bool negative = text[0] == '-';
            if (negative) at++;
            var digits = new StringBuilder();
            int start = at, fraction = 0;
            while (at < text.Length && IsDigit(text[at])) digits.Append(text[at++]);
            if (at == start || text[start] == '0' && at > start + 1) return false;
            if (at < text.Length && text[at] == '.')
            {
                int first = ++at;
                while (at < text.Length && IsDigit(text[at])) digits.Append(text[at++]);
                fraction = at - first;
                if (fraction == 0) return false;
            }
            int power = 0;
            if (at < text.Length && (text[at] == 'e' || text[at] == 'E'))
            {
                at++;
                bool below = at < text.Length && text[at] == '-';
                if (below || at < text.Length && text[at] == '+') at++;
                int first = at;
                while (at < text.Length && IsDigit(text[at])) { if (power < 100000) power = power * 10 + (text[at] - '0'); at++; }
                if (at == first) return false;
                if (below) power = -power;
            }
            if (at != text.Length) return false;
            long bits = Nearest(BigInteger.Parse(digits.ToString(), NumberStyles.None, CultureInfo.InvariantCulture), power - fraction);
            if (bits < 0) return false;
            value = BitConverter.Int64BitsToDouble(negative ? bits | long.MinValue : bits);
            return true;
        }

        internal static double Read(string text) => TryRead(text, out double value) ? value : throw new InvalidDataException(Invalid);

        /// <summary>A number of a save: a whole number of up to 64 bits as it is, anything else in the form above.</summary>
        internal static string Canonical(string text) => IsWhole(text) ? text : Write(Read(text));

        internal static bool IsCanonical(string text) => IsWhole(text) || TryRead(text, out double value) && Write(value) == text;

        // Counts and identities are whole numbers and never pass through a decimal number.
        private static bool IsWhole(string text)
        {
            for (int i = text.Length > 0 && text[0] == '-' ? 1 : 0; i < text.Length; i++)
                if (!IsDigit(text[i])) return false;
            return text != "-0" && (long.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out _) ||
                ulong.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out _));
        }

        private static bool IsDigit(char value) => value >= '0' && value <= '9';

        // mantissa * 2^exponent as `count` digits, half to even: 0.DIGITS * 10^scale, without zeros at the end.
        private static string Digits(long mantissa, int exponent, int count, out int scale)
        {
            // An estimate of the power of ten. It is at most one too low or too high and is put right below.
            scale = (int)((BitLength(mantissa) + exponent - 1) * 1233L >> 12) + 1;
            while (true)
            {
                var number = exponent > 0 ? new BigInteger(mantissa) << exponent : mantissa;
                var divisor = exponent < 0 ? BigInteger.One << -exponent : BigInteger.One;
                int shift = count - scale;
                if (shift > 0) number *= Power(shift); else if (shift < 0) divisor *= Power(-shift);
                var digits = BigInteger.DivRem(number, divisor, out var rest);
                if (digits >= Power(count)) { scale++; continue; }
                if (digits < Power(count - 1)) { scale--; continue; }
                digits = HalfToEven(digits, rest, divisor);
                if (digits == Power(count)) { digits = Power(count - 1); scale++; }
                return digits.ToString(CultureInfo.InvariantCulture).TrimEnd('0');
            }
        }

        // The bits of the number nearest to digits * 10^power, or -1 when it is too large.
        private static long Nearest(BigInteger digits, int power)
        {
            if (digits.IsZero || power < -MaximumText - 400) return 0;
            if (power > 400) return -1;
            var number = power > 0 ? digits * Power(power) : digits;
            var divisor = power < 0 ? Power(-power) : BigInteger.One;
            int exponent = Math.Max(BitLength(number) - BitLength(divisor) - MantissaBits - 1, LowestExponent);
            while (true)
            {
                var result = BigInteger.DivRem(exponent < 0 ? number << -exponent : number,
                    exponent > 0 ? divisor << exponent : divisor, out var rest);
                if (result >= HiddenBit << 1) { exponent++; continue; }
                if (result < HiddenBit && exponent > LowestExponent) { exponent--; continue; }
                long mantissa = (long)HalfToEven(result, rest, exponent > 0 ? divisor << exponent : divisor);
                if (mantissa == HiddenBit << 1) { mantissa = HiddenBit; exponent++; }
                if (exponent > HighestExponent) return -1;
                return mantissa < HiddenBit ? mantissa : (long)(exponent - LowestExponent + 1) << MantissaBits | mantissa - HiddenBit;
            }
        }

        private static BigInteger HalfToEven(BigInteger result, BigInteger rest, BigInteger divisor)
        {
            int half = (rest << 1).CompareTo(divisor);
            return half > 0 || half == 0 && !result.IsEven ? result + 1 : result;
        }

        private static string Layout(bool negative, string digits, int scale)
        {
            var text = new StringBuilder(digits.Length + 8);
            if (negative) text.Append('-');
            // The number is 0.DIGITS * 10^scale.
            if (scale > LargestPlain || scale <= SmallestPlain)
            {
                text.Append(digits[0]);
                if (digits.Length > 1) text.Append('.').Append(digits, 1, digits.Length - 1);
                return text.Append('e').Append((scale - 1).ToString(CultureInfo.InvariantCulture)).ToString();
            }
            if (scale <= 0) return text.Append("0.").Append('0', -scale).Append(digits).ToString();
            if (scale >= digits.Length) return text.Append(digits).Append('0', scale - digits.Length).ToString();
            return text.Append(digits, 0, scale).Append('.').Append(digits, scale, digits.Length - scale).ToString();
        }

        private static int BitLength(BigInteger value)
        {
            byte[] bytes = value.ToByteArray();
            int last = bytes.Length - 1;
            if (last > 0 && bytes[last] == 0) last--;
            int length = last * 8;
            for (int top = bytes[last]; top != 0; top >>= 1) length++;
            return length;
        }

        private static BigInteger Power(int exponent) =>
            exponent < Powers.Length ? Powers[exponent] : BigInteger.Pow(10, exponent);

        private static BigInteger[] Table()
        {
            var powers = new BigInteger[350];
            powers[0] = BigInteger.One;
            for (int i = 1; i < powers.Length; i++) powers[i] = powers[i - 1] * 10;
            return powers;
        }
    }
}
