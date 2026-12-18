// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Reads the Part 1 coefficient precisions and inverse quantization steps.</summary>
internal static class Jpeg2000Quantization
{
    /// <summary>The magnitude precision used by the encoder and the decoder's Maxshift tagged workspace.</summary>
    internal const int MaximumBitPlanes = 14;

    /// <summary>The largest nominal depth from five exponent bits and three guard bits, less the sign.</summary>
    internal const int MaximumNominalBitPlanes = 37;

    /// <summary>The number of high-pass bands added per decomposition.</summary>
    private const int DetailBands = 3;

    /// <summary>The mask for the style in the QCD header.</summary>
    private const int StyleMask = 0x1F;

    /// <summary>The shift of the guard bits in the QCD header.</summary>
    private const int GuardBitShift = 5;

    /// <summary>The shift of a reversible exponent in its byte (T.800 Table A.29).</summary>
    private const int ReversibleExponentShift = 3;

    /// <summary>The number of mantissa bits in a lossy step word (T.800 Table A.30).</summary>
    private const int MantissaBits = 11;

    /// <summary>The wire code for scalar derived steps.</summary>
    private const int Derived = 1;

    /// <summary>The wire code for scalar expounded steps.</summary>
    private const int Expounded = 2;

    /// <summary>Validates QCD syntax when its steps may not apply to the COD wavelet or decomposition count.</summary>
    /// <param name="data">The complete QCD payload.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void ValidateSyntax(ReadOnlySpan<byte> data) =>
        Validate(data, default(Jpeg2000HeaderCoding) with { Irreversible = !data.IsEmpty && (data[0] & StyleMask) != 0 });

    /// <summary>Validates the QCD fields against the transform and decomposition count.</summary>
    /// <param name="data">The complete QCD payload.</param>
    /// <param name="coding">The wavelet and number of decomposition levels from COD.</param>
    /// <exception cref="InvalidDataException">The style or length is invalid.</exception>
    internal static void Validate(ReadOnlySpan<byte> data, in Jpeg2000HeaderCoding coding)
    {
        if (data.IsEmpty)
        {
            throw new InvalidDataException("Empty JPEG 2000 quantization marker.");
        }

        var bands = 1 + (DetailBands * coding.Levels);
        var style = data[0] & StyleMask;
        var stepBytes = style switch
        {
            0 when !coding.Irreversible => 1,
            Derived or Expounded when coding.Irreversible => sizeof(ushort),
            _ => throw new InvalidDataException("The JPEG 2000 quantization style does not match the wavelet."),
        };
        if (!HasEnoughSteps(style, data.Length - 1, stepBytes, bands))
        {
            throw new InvalidDataException("Invalid JPEG 2000 quantization marker length.");
        }

        // A band's nominal depth includes leading zero planes. Check the actual depth at each code-block.
    }

    /// <summary>Reads a band's coded magnitude depth and inverse scale (T.800 E.1).</summary>
    /// <param name="data">The validated QCD payload.</param>
    /// <param name="band">The subband index in resolution order.</param>
    /// <returns>The number of bit planes and scale; a zero scale marks integer coefficients.</returns>
    internal static Jpeg2000QuantizationParameters Read(ReadOnlySpan<byte> data, int band)
    {
        var guard = data[0] >> GuardBitShift;
        var style = data[0] & StyleMask;
        if (style == 0)
        {
            return new(Math.Max(0, guard + (data[band + 1] >> ReversibleExponentShift) - 1), 0);
        }

        const int Diagonal = DetailBands - 1;
        const int DiagonalGain = 2;
        var word = BinaryPrimitives.ReadUInt16BigEndian(data[(1 + ((style == Derived ? 0 : band) * sizeof(ushort)))..]);
        var exponent = word >> MantissaBits;
        if (style == Derived && band != 0)
        {
            exponent -= (band - 1) / DetailBands;
        }

        var gain = 0;
        if (band != 0)
        {
            gain = (uint)(band - 1) % DetailBands == Diagonal ? DiagonalGain : 1;
        }

        const int Denominator = 1 << MantissaBits;
        var fraction = (word & (Denominator - 1)) * (1F / Denominator);

        // Keep float planes in eight-bit units. Palette mapping restores the SIZ precision after lifting.
        var scale = MathF.ScaleB(1F + fraction, Jpeg2000SamplePrecision.ByteBits + gain - exponent);
        return new(Math.Max(0, guard + exponent - 1), scale);
    }

    /// <summary>Applies the midpoint form of the inverse scalar quantizer (T.800 E-6).</summary>
    /// <param name="samples">The signed magnitudes decoded so far.</param>
    /// <param name="target">The floating-point coefficients before inverse lifting.</param>
    /// <param name="step">The scale and the midpoint corrections for the available planes.</param>
    internal static void ReconstructRow(ReadOnlySpan<short> samples, Span<float> target, Jpeg2000QuantizationReconstruction step)
    {
        var index = 0;
        if (Vector128.IsHardwareAccelerated)
        {
            for (; index <= samples.Length - Vector128<short>.Count; index += Vector128<short>.Count)
            {
                var values = Vector128.LoadUnsafe(in samples[index]);
                ReconstructVector(Vector128.WidenLower(values), step).StoreUnsafe(ref target[index]);
                ReconstructVector(Vector128.WidenUpper(values), step).StoreUnsafe(ref target[index + Vector128<float>.Count]);
            }
        }

        for (; index < samples.Length; index++)
        {
            target[index] = ReconstructSample(samples[index], step);
        }
    }

    /// <summary>Reconstructs wide quantized coefficients without narrowing their magnitude (T.800 E-6).</summary>
    /// <param name="samples">The decoded signed magnitudes.</param>
    /// <param name="target">The coefficients before inverse lifting.</param>
    /// <param name="step">The inverse quantizer scale and midpoint correction.</param>
    internal static void ReconstructRow(ReadOnlySpan<int> samples, Span<float> target, Jpeg2000QuantizationReconstruction step)
    {
        var index = 0;
        if (Vector128.IsHardwareAccelerated)
        {
            for (; index <= samples.Length - Vector128<int>.Count; index += Vector128<int>.Count)
            {
                ReconstructVector(Vector128.LoadUnsafe(in samples[index]), step).StoreUnsafe(ref target[index]);
            }
        }

        for (; index < samples.Length; index++)
        {
            target[index] = ReconstructSample(samples[index], step);
        }
    }

    /// <summary>Dequantizes one signed magnitude using its available bit planes.</summary>
    /// <param name="value">The signed magnitude.</param>
    /// <param name="step">The scale and the midpoint corrections.</param>
    /// <returns>The reconstructed coefficient.</returns>
    internal static float ReconstructSample(int value, Jpeg2000QuantizationReconstruction step)
    {
        var midpoint = Math.Abs(value) >= step.UnrefinedThreshold ? step.UnrefinedThreshold : step.Midpoint;
        return ((value + value) + (Math.Sign(value) * midpoint)) * step.HalfScale;
    }

    /// <summary>Dequantizes four magnitudes with a separately selected midpoint in each lane.</summary>
    /// <param name="values">The signed magnitudes decoded so far.</param>
    /// <param name="midpoints">The midpoint of the last available plane in each lane.</param>
    /// <param name="threshold">The thresholds for coefficients missing the current refinement.</param>
    /// <param name="halfScale">The common half-step quantizer scale.</param>
    /// <returns>The reconstructed coefficients.</returns>
    internal static Vector128<float> ReconstructVector(Vector128<int> values, Vector128<int> midpoints, Vector128<int> threshold, float halfScale)
    {
        const int SignBit = 31;
        var sign = (values >> SignBit) | (Vector128.GreaterThan(values, Vector128<int>.Zero) & Vector128.Create(1));
        var known = Vector128.GreaterThanOrEqual(Vector128.Abs(values), threshold);
        var midpoint = Vector128.ConditionalSelect(known, threshold, midpoints);
        return Vector128.ConvertToSingle(values + values + (sign * midpoint)) * Vector128.Create(halfScale);
    }

    /// <summary>Allows a QCD table to retain steps for detail resolutions omitted from the tile (T.800 A.6.4).</summary>
    /// <param name="style">The quantization mode from Sqcd.</param>
    /// <param name="size">The combined byte count of all step sizes.</param>
    /// <param name="stepBytes">The length of a single step size.</param>
    /// <param name="bands">The number of subbands that require step sizes.</param>
    /// <returns>Whether all steps are present with no partial entries.</returns>
    private static bool HasEnoughSteps(int style, int size, int stepBytes, int bands) => style == Derived
        ? size == stepBytes
        : size >= bands * stepBytes && size <= (1 + (DetailBands * Jpeg2000Header.MaximumDecodedLevels)) * stepBytes
            && (size - stepBytes) % (DetailBands * stepBytes) == 0;

    /// <summary>Dequantizes four signed magnitudes without rounding to integer pixels.</summary>
    /// <param name="values">The signed magnitudes decoded so far.</param>
    /// <param name="step">The scale and midpoint corrections.</param>
    /// <returns>The reconstructed coefficients.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<float> ReconstructVector(Vector128<int> values, Jpeg2000QuantizationReconstruction step) =>
        ReconstructVector(values, Vector128.Create(step.Midpoint), Vector128.Create(step.UnrefinedThreshold), step.HalfScale);
}
