// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using HyperCodecs.Bits;

namespace HyperCodecs.Flac;

/// <summary>Reads the ways a FLAC subframe can be coded into a plane of samples.</summary>
internal static class FlacSubframes
{
    /// <summary>The bits in the subframe type field.</summary>
    private const int TypeBits = 6;

    /// <summary>The type of a constant block.</summary>
    private const uint ConstantType = 0;

    /// <summary>The type of an unencoded block.</summary>
    private const uint VerbatimType = 1;

    /// <summary>The first type of a fixed predictor.</summary>
    private const uint FixedFirst = 8;

    /// <summary>The last type of a fixed predictor.</summary>
    private const uint FixedLast = 12;

    /// <summary>The first type of a linear predictor.</summary>
    private const uint LinearFirst = 32;

    /// <summary>The order field of a linear predictor.</summary>
    private const uint LinearOrderMask = 0x1F;

    /// <summary>The bit width of an ordinary sample.</summary>
    private const int WordBits = 32;

    /// <summary>The bit width of a signed extended sample.</summary>
    private const int LongBits = 64;

    /// <summary>The bits of the precision of the coefficients.</summary>
    private const int PrecisionBits = 4;

    /// <summary>The precision field value that is not allowed.</summary>
    private const int InvalidPrecision = 16;

    /// <summary>The bits of the shift of a linear predictor.</summary>
    private const int ShiftBits = 5;

    /// <summary>Decodes any subframe from RFC 9639 §9.2, including a 33-bit side channel.</summary>
    /// <typeparam name="T">The signed decoding lane type, int or long.</typeparam>
    /// <param name="reader">The bits at the start of the subframe.</param>
    /// <param name="plane">The output samples including predictor padding.</param>
    /// <param name="bits">The coded sample depth before removing wasted bits.</param>
    /// <param name="coefficients">Reusable storage for linear predictor weights.</param>
    /// <returns>Whether the bits describe a supported subframe.</returns>
    internal static bool Read<T>(ref MostSignificantBitReader reader, Span<T> plane, int bits, Span<int> coefficients)
        where T : unmanaged, IBinaryInteger<T>
    {
        if (reader.ReadBit())
        {
            return false;
        }

        var type = reader.Read(TypeBits);
        var wasted = reader.ReadBit() ? reader.ReadUnaryLong() + 1 : 0;
        if (wasted >= bits)
        {
            return false;
        }

        var coded = bits - (int)wasted;
        var samples = plane[FlacPredictors.Padding..];
        var succeeded = type switch
        {
            ConstantType => ReadConstant(ref reader, samples, coded),
            VerbatimType => ReadVerbatim(ref reader, samples, coded),
            >= FixedFirst and <= FixedLast => ReadFixed(ref reader, samples, coded, (int)(type - FixedFirst)),
            >= LinearFirst => ReadLinear(ref reader, plane, coded, coefficients[..((int)(type & LinearOrderMask) + 1)]),
            _ => false,
        };
        if (succeeded && wasted > 0)
        {
            FlacPredictors.RestoreWastedBits(samples, (int)wasted);
        }

        return succeeded && !reader.IsOverrun;
    }

    /// <summary>Reads a block of one repeated value.</summary>
    /// <typeparam name="T">The signed decoding lane type.</typeparam>
    /// <param name="reader">The bits.</param>
    /// <param name="samples">Receives the samples.</param>
    /// <param name="bits">The bits of the value.</param>
    /// <returns>Always <see langword="true"/>.</returns>
    private static bool ReadConstant<T>(ref MostSignificantBitReader reader, Span<T> samples, int bits)
        where T : unmanaged, IBinaryInteger<T>
    {
        samples.Fill(ReadSample<T>(ref reader, bits));
        return true;
    }

    /// <summary>Reads a block stored without prediction.</summary>
    /// <typeparam name="T">The signed decoding lane type.</typeparam>
    /// <param name="reader">The bits.</param>
    /// <param name="samples">Receives the samples.</param>
    /// <param name="bits">The bits of each sample.</param>
    /// <returns>Always <see langword="true"/>.</returns>
    private static bool ReadVerbatim<T>(ref MostSignificantBitReader reader, Span<T> samples, int bits)
        where T : unmanaged, IBinaryInteger<T>
    {
        for (var index = 0; index < samples.Length; index++)
        {
            samples[index] = ReadSample<T>(ref reader, bits);
        }

        return true;
    }

    /// <summary>Reads a block coded with a fixed predictor.</summary>
    /// <typeparam name="T">The signed decoding lane type.</typeparam>
    /// <param name="reader">The bits.</param>
    /// <param name="samples">Receives the samples.</param>
    /// <param name="bits">The bits of each sample.</param>
    /// <param name="order">The order of the predictor.</param>
    /// <returns><see langword="false"/> when the block is shorter than the order or the residual is bad.</returns>
    private static bool ReadFixed<T>(ref MostSignificantBitReader reader, Span<T> samples, int bits, int order)
        where T : unmanaged, IBinaryInteger<T>
    {
        if (!ReadWarmUp(ref reader, samples, bits, order) || !FlacResidual.Read(ref reader, samples.Length, order, samples[order..]))
        {
            return false;
        }

        FlacPredictors.RestoreFixed(samples, order);
        return true;
    }

    /// <summary>Reads a block coded with a linear predictor.</summary>
    /// <typeparam name="T">The signed decoding lane type.</typeparam>
    /// <param name="reader">The bits.</param>
    /// <param name="plane">Receives the samples after predictor padding.</param>
    /// <param name="bits">The bits of each sample.</param>
    /// <param name="coefficients">The exact number of weights.</param>
    /// <returns><see langword="false"/> when the block is shorter than the order or anything is bad.</returns>
    private static bool ReadLinear<T>(ref MostSignificantBitReader reader, Span<T> plane, int bits, Span<int> coefficients)
        where T : unmanaged, IBinaryInteger<T>
    {
        var order = coefficients.Length;
        var samples = plane[FlacPredictors.Padding..];
        if (!ReadWarmUp(ref reader, samples, bits, order))
        {
            return false;
        }

        var precision = (int)reader.Read(PrecisionBits) + 1;
        var shift = reader.ReadSigned(ShiftBits);
        if (precision == InvalidPrecision || shift < 0)
        {
            return false;
        }

        for (var tap = 0; tap < order; tap++)
        {
            coefficients[tap] = reader.ReadSigned(precision);
        }

        if (!FlacResidual.Read(ref reader, samples.Length, order, samples[order..]))
        {
            return false;
        }

        if (typeof(T) == typeof(int))
        {
            FlacPredictors.RestoreLinear(MemoryMarshal.Cast<T, int>(plane), samples.Length, coefficients, shift, bits);
        }
        else
        {
            FlacPredictors.RestoreLinearScalar(samples, coefficients, shift);
        }

        return true;
    }

    /// <summary>Reads the samples a predictor starts from, which are stored without prediction.</summary>
    /// <typeparam name="T">The signed decoding lane type.</typeparam>
    /// <param name="reader">The bits.</param>
    /// <param name="samples">Receives the samples.</param>
    /// <param name="bits">The bits of each sample.</param>
    /// <param name="order">The number of warm-up samples.</param>
    /// <returns><see langword="false"/> when the block is shorter than the warm-up.</returns>
    private static bool ReadWarmUp<T>(ref MostSignificantBitReader reader, Span<T> samples, int bits, int order)
        where T : unmanaged, IBinaryInteger<T>
    {
        if (order > samples.Length)
        {
            return false;
        }

        for (var index = 0; index < order; index++)
        {
            samples[index] = ReadSample<T>(ref reader, bits);
        }

        return true;
    }

    /// <summary>Reads a PCM sample with sign extension from its stored width.</summary>
    /// <typeparam name="T">The signed decoding lane type, int or long.</typeparam>
    /// <param name="reader">The bits at the start of the sample.</param>
    /// <param name="bits">The PCM width after removing wasted bits.</param>
    /// <returns>The signed sample.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static T ReadSample<T>(ref MostSignificantBitReader reader, int bits)
        where T : unmanaged, IBinaryInteger<T>
    {
        if (typeof(T) == typeof(int) || bits <= WordBits)
        {
            return T.CreateTruncating(reader.ReadSigned(bits));
        }

        var shift = LongBits - bits;
        return T.CreateTruncating((long)(reader.ReadLong(bits) << shift) >> shift);
    }
}
