// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Writes scalar expounded steps and applies the T.800 E-9 dead-zone quantizer.</summary>
internal static class Jpeg2000EncodeQuantization
{
    /// <summary>The smallest step whose band's coded precision fits the 14-plane coefficient workspace.</summary>
    internal const float MinimumStep = 0.125F;

    /// <summary>The largest selectable step representable in every band.</summary>
    internal const float MaximumStep = 256F;

    /// <summary>The maximum SQcd and scalar expounded step lengths.</summary>
    internal const int MaximumLength = 1 + (sizeof(ushort) * (1 + (Jpeg2000Header.MaximumDecodedLevels * Jpeg2000Subbands.DetailBands)));

    /// <summary>The maximum SQcd and reversible step lengths.</summary>
    internal const int MaximumReversibleLength = 1 + 1 + (Jpeg2000Header.MaximumDecodedLevels * Jpeg2000Subbands.DetailBands);

    /// <summary>The number of fractional bits in an expounded step (T.800 Table A.30).</summary>
    private const int MantissaBits = 11;

    /// <summary>The denominator of the mantissa term in equation E-3.</summary>
    private const int MantissaUnit = 1 << MantissaBits;

    /// <summary>Bounds the samples processed between cancellation checks.</summary>
    private const int SamplesPerChunk = 4096;

    /// <summary>The QCD style byte for expounded steps and two guard bits.</summary>
    private const byte ExpoundedWithTwoGuardBits = 0x42;

    /// <summary>Checks the explicit scalar step table before any output is written.</summary>
    /// <param name="steps">The requested steps in QCD order, or empty for uniform quantization.</param>
    /// <param name="levels">The number of decompositions.</param>
    /// <param name="defaultStep">The uniform step, which is zero for the reversible transform.</param>
    internal static void ValidateSubbandSteps(ReadOnlySpan<float> steps, int levels, float defaultStep)
    {
        if (steps.IsEmpty)
        {
            return;
        }

        ArgumentOutOfRangeException.ThrowIfZero(defaultStep, nameof(Jpeg2000EncodingOptions.QuantizationStep));
        ArgumentOutOfRangeException.ThrowIfNotEqual(steps.Length, 1 + (levels * Jpeg2000Subbands.DetailBands), nameof(Jpeg2000EncodingOptions.SubbandQuantizationSteps));
        foreach (var step in steps)
        {
            const string Name = nameof(Jpeg2000EncodingOptions.SubbandQuantizationSteps);
            ArgumentOutOfRangeException.ThrowIfEqual(float.IsFinite(step), false, Name);
            ArgumentOutOfRangeException.ThrowIfLessThan(step, MinimumStep, Name);
            ArgumentOutOfRangeException.ThrowIfGreaterThan(step, MaximumStep, Name);
        }
    }

    /// <summary>Derives the reversible exponent for each subband from native precision (T.800 E-2 and E-4).</summary>
    /// <param name="output">The reversible quantizer table.</param>
    /// <param name="bits">The source sample precision.</param>
    /// <param name="levels">The decomposition count.</param>
    internal static void WriteReversible(Span<byte> output, int bits, int levels)
    {
        const int ExponentShift = 3;
        const byte FourGuardBits = 0x80;
        const byte SevenGuardBits = 0xE0;
        const int MaximumExponentField = 0xF8;
        var template = Jpeg2000EncodeHeaders.QuantizationFor(levels);
        var delta = (bits - Jpeg2000SamplePrecision.ByteBits) << ExponentShift;
        output[0] = bits > Jpeg2000SamplePrecision.MaximumNativeBits + 1 ? SevenGuardBits : FourGuardBits;
        for (var index = 1; index < template.Length; index++)
        {
            // A reversible step is always one. Its exponent and guard bits signal the available magnitude planes.
            output[index] = (byte)Math.Min(template[index] + delta, MaximumExponentField);
        }
    }

    /// <summary>Writes the nearest representable step for each subband and two guard bits.</summary>
    /// <param name="output">The QCD payload.</param>
    /// <param name="step">The requested positive quantizer step in sample units.</param>
    /// <param name="levels">The number of decompositions.</param>
    /// <returns>The occupied QCD payload length.</returns>
    internal static int Write(Span<byte> output, float step, int levels)
    {
        output[0] = ExpoundedWithTwoGuardBits;
        var word = EncodeStep(step, 0);
        var offset = 1;
        Put(output, ref offset, word);
        const int Axis = 1 << MantissaBits;
        const int Diagonal = Axis + Axis;
        for (var level = 0; level < levels; level++)
        {
            Put(output, ref offset, word + Axis);
            Put(output, ref offset, word + Axis);
            Put(output, ref offset, word + Diagonal);
        }

        return offset;
    }

    /// <summary>Writes one expounded quantization word for each requested subband step.</summary>
    /// <param name="output">The QCD payload.</param>
    /// <param name="steps">The positive steps in LL, HL, LH and HH order from coarsest to finest.</param>
    /// <returns>The occupied QCD payload length.</returns>
    internal static int WriteSubbandSteps(Span<byte> output, ReadOnlySpan<float> steps)
    {
        const int Diagonal = Jpeg2000Subbands.DetailBands - 1;
        const int DiagonalGain = 2;
        output[0] = ExpoundedWithTwoGuardBits;
        var offset = 1;
        Put(output, ref offset, EncodeStep(steps[0], 0));
        for (var index = 1; index < steps.Length; index++)
        {
            var gain = (uint)(index - 1) % Jpeg2000Subbands.DetailBands == Diagonal ? DiagonalGain : 1;
            Put(output, ref offset, EncodeStep(steps[index], gain));
        }

        return offset;
    }

    /// <summary>Quantizes all coefficients using the uniform step represented by the QCD entries.</summary>
    /// <typeparam name="T">The signed quantized coefficient type.</typeparam>
    /// <param name="source">The packed floating-point coefficients.</param>
    /// <param name="target">The packed signed integer coefficients.</param>
    /// <param name="quantization">The generated QCD step table.</param>
    /// <param name="token">Cancels quantization between coefficient chunks.</param>
    internal static void Apply<T>(
        ReadOnlySpan<float> source,
        Span<T> target,
        ReadOnlySpan<byte> quantization,
        CancellationToken token)
        where T : unmanaged, IBinaryInteger<T>
    {
        // The signalled exponent includes each band's gain, so E-3 resolves to the same step for every band.
        var scale = 1F / Jpeg2000Quantization.Read(quantization, 0).Scale;
        while (!source.IsEmpty)
        {
            token.ThrowIfCancellationRequested();
            var length = Math.Min(source.Length, SamplesPerChunk);
            QuantizeChunk(source[..length], target[..length], scale);
            source = source[length..];
            target = target[length..];
        }
    }

    /// <summary>Applies the signalled quantizer to a double-precision plane in place.</summary>
    /// <param name="source">The normalized wavelet coefficients.</param>
    /// <param name="target">The same storage as signed quantized coefficients.</param>
    /// <param name="quantization">The expounded table with a common normalized step.</param>
    /// <param name="token">Cancels between sample chunks.</param>
    internal static void Apply(ReadOnlySpan<double> source, Span<long> target, ReadOnlySpan<byte> quantization, CancellationToken token)
    {
        var scale = 1D / Jpeg2000Quantization.Read(quantization, 0).Scale;
        for (var start = 0; start < source.Length; start += SamplesPerChunk)
        {
            token.ThrowIfCancellationRequested();
            var end = start + Math.Min(source.Length - start, SamplesPerChunk);
            for (var index = start; index < end; index++)
            {
                target[index] = (long)(source[index] * scale);
            }
        }
    }

    /// <summary>Quantizes the transformed plane in place with each band's own signalled step.</summary>
    /// <typeparam name="T">The integer storage type, currently holding transformed floating-point samples.</typeparam>
    /// <param name="coefficients">The packed coefficient plane.</param>
    /// <param name="bounds">The component tile's absolute sample bounds.</param>
    /// <param name="levels">The number of decompositions.</param>
    /// <param name="quantization">The scalar expounded QCD steps.</param>
    /// <param name="token">Cancels between coefficient rows.</param>
    internal static void ApplyBands<T>(Span<T> coefficients, Jpeg2000Bounds bounds, int levels, ReadOnlySpan<byte> quantization, CancellationToken token)
        where T : unmanaged, IBinaryInteger<T>
    {
        Span<Jpeg2000TileBand> bands = stackalloc Jpeg2000TileBand[Jpeg2000Subbands.DetailBands];
        var stride = bounds.Size.Width;
        for (var resolution = 0; resolution <= levels; resolution++)
        {
            token.ThrowIfCancellationRequested();
            var count = Jpeg2000Subbands.Prepare(bounds.Reduce(levels - resolution), resolution, quantization, new(1, 1), bands);
            foreach (ref readonly var band in bands[..count])
            {
                QuantizeBand(coefficients, stride, band, token);
            }
        }
    }

    /// <summary>Rounds a step to the nearest Part 1 exponent and mantissa.</summary>
    /// <param name="step">The step in eight-bit units.</param>
    /// <param name="gain">The band's nominal dynamic-range adjustment.</param>
    /// <returns>The packed expounded step word.</returns>
    private static int EncodeStep(float step, int gain)
    {
        var power = MathF.ILogB(step);
        var fraction = (int)MathF.Round((MathF.ScaleB(step, -power) - 1F) * MantissaUnit);
        if (fraction == MantissaUnit)
        {
            fraction = 0;
            power++;
        }

        var exponent = Jpeg2000SamplePrecision.ByteBits + gain - power;
        return (exponent << MantissaBits) | fraction;
    }

    /// <summary>Quantizes the samples of one clipped subband.</summary>
    /// <typeparam name="T">The signed coefficient type.</typeparam>
    /// <param name="coefficients">The shared floating-point input and integer output.</param>
    /// <param name="stride">The coefficient plane width.</param>
    /// <param name="band">The subband bounds and signalled quantizer.</param>
    /// <param name="token">Cancels between rows.</param>
    private static void QuantizeBand<T>(Span<T> coefficients, int stride, in Jpeg2000TileBand band, CancellationToken token)
        where T : unmanaged, IBinaryInteger<T>
    {
        if (band.Width == 0 || band.Height == 0)
        {
            return;
        }

        var scale = 1D / band.Quantization.Scale;
        var offset = (band.Top * stride) + band.Left;
        for (var row = 0; row < band.Height; row++)
        {
            token.ThrowIfCancellationRequested();
            var samples = coefficients.Slice(offset, band.Width);
            if (typeof(T) == typeof(long))
            {
                var floating = MemoryMarshal.Cast<T, double>(samples);
                var target = MemoryMarshal.Cast<T, long>(samples);
                for (var index = 0; index < target.Length; index++)
                {
                    target[index] = (long)(floating[index] * scale);
                }
            }
            else
            {
                QuantizeChunk(MemoryMarshal.Cast<T, float>(samples), samples, (float)scale);
            }

            offset += stride;
        }
    }

    /// <summary>Packs one exponent and mantissa in big-endian order.</summary>
    /// <param name="output">The QCD payload.</param>
    /// <param name="offset">The offset advanced past the step.</param>
    /// <param name="word">The packed exponent and mantissa.</param>
    private static void Put(Span<byte> output, ref int offset, int word)
    {
        BinaryPrimitives.WriteUInt16BigEndian(output[offset..], (ushort)word);
        offset += sizeof(ushort);
    }

    /// <summary>Truncates both signs toward zero as specified by the dead zone.</summary>
    /// <typeparam name="T">The signed quantized coefficient type.</typeparam>
    /// <param name="source">The source coefficient chunk.</param>
    /// <param name="target">The signed quantized chunk.</param>
    /// <param name="inverseStep">The reciprocal of the signalled step.</param>
    private static void QuantizeChunk<T>(ReadOnlySpan<float> source, Span<T> target, float inverseStep)
        where T : unmanaged, IBinaryInteger<T>
    {
        var index = 0;
        if (Vector128.IsHardwareAccelerated)
        {
            index = typeof(T) == typeof(short)
                ? QuantizeShortVectors(source, MemoryMarshal.Cast<T, short>(target), inverseStep)
                : QuantizeIntegerVectors(source, MemoryMarshal.Cast<T, int>(target), inverseStep);
        }

        for (; index < source.Length; index++)
        {
            target[index] = T.CreateTruncating((int)(source[index] * inverseStep));
        }
    }

    /// <summary>Quantizes and packs two vectors for the eight-bit raster path.</summary>
    /// <param name="source">The source coefficients.</param>
    /// <param name="target">The quantized coefficients.</param>
    /// <param name="inverseStep">The reciprocal quantization step.</param>
    /// <returns>The number of coefficients processed in complete vectors.</returns>
    private static int QuantizeShortVectors(ReadOnlySpan<float> source, Span<short> target, float inverseStep)
    {
        var scale = Vector128.Create(inverseStep);
        var index = 0;
        for (; index <= source.Length - Vector128<short>.Count; index += Vector128<short>.Count)
        {
            var low = Vector128.ConvertToInt32Native(Vector128.LoadUnsafe(in source[index]) * scale);
            var high = Vector128.ConvertToInt32Native(Vector128.LoadUnsafe(in source[index + Vector128<float>.Count]) * scale);
            Vector128.Narrow(low, high).StoreUnsafe(ref target[index]);
        }

        return index;
    }

    /// <summary>Quantizes without narrowing native coefficients.</summary>
    /// <param name="source">The source coefficients.</param>
    /// <param name="target">The quantized coefficients.</param>
    /// <param name="inverseStep">The reciprocal quantization step.</param>
    /// <returns>The number of coefficients processed in complete vectors.</returns>
    private static int QuantizeIntegerVectors(ReadOnlySpan<float> source, Span<int> target, float inverseStep)
    {
        var scale = Vector128.Create(inverseStep);
        var index = 0;
        for (; index <= source.Length - Vector128<int>.Count; index += Vector128<int>.Count)
        {
            Vector128.ConvertToInt32Native(Vector128.LoadUnsafe(in source[index]) * scale).StoreUnsafe(ref target[index]);
        }

        return index;
    }
}
