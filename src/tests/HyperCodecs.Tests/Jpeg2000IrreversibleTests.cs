// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.InteropServices;
using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>Checks the Part 1 scalar quantizer, irreversible wavelet and colour transform.</summary>
public sealed class Jpeg2000IrreversibleTests
{
    /// <summary>A grayscale codestream whose independently verified samples have no wavelet levels.</summary>
    private const string Gray = "image-jpeg2000.j2k";

    /// <summary>The QCD style with one step size from which all other steps are derived.</summary>
    private const byte Derived = 1;

    /// <summary>The QCD style with an explicit step size for each subband.</summary>
    private const byte Expounded = 2;

    /// <summary>Checks that rounding a mantissa across a power of two advances the exponent.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task WriteStep_RoundedMantissaOverflow_MatchesNextExponent()
    {
        const int Levels = 2;
        Span<byte> rounded = stackalloc byte[Jpeg2000EncodeQuantization.MaximumLength];
        Span<byte> exact = stackalloc byte[Jpeg2000EncodeQuantization.MaximumLength];
        var length = Jpeg2000EncodeQuantization.Write(rounded, MathF.BitDecrement(1F), Levels);
        var exactLength = Jpeg2000EncodeQuantization.Write(exact, 1F, Levels);
        var identical = rounded[..length].SequenceEqual(exact[..exactLength]);
        await Assert.That(identical).IsTrue();
    }

    /// <summary>Checks different bitstream quantizers on all four bands of an odd-origin component tile.</summary>
    /// <param name="token">Cancels quantization.</param>
    /// <returns>The exact signed coefficient assertions.</returns>
    [Test]
    public async Task ApplyBands_OddTileOrigin_UsesEachSignalledStep(CancellationToken token)
    {
        const int Side = 3;
        const uint Far = 4;
        const float Coefficient = -18F;
        const float Horizontal = 2F;
        const float Vertical = 4F;
        const float Diagonal = 8F;
        Span<byte> quantization = stackalloc byte[Jpeg2000EncodeQuantization.MaximumLength];
        var length = Jpeg2000EncodeQuantization.WriteSubbandSteps(quantization, [1F, Horizontal, Vertical, Diagonal]);
        Span<int> coefficients = stackalloc int[Side * Side];
        MemoryMarshal.Cast<int, float>(coefficients).Fill(Coefficient);
        Jpeg2000EncodeQuantization.ApplyBands(coefficients, new(1, 1, Far, Far), 1, quantization[..length], token);
        ReadOnlySpan<int> expected = [-0x12, -0x09, -0x09, -0x04, -0x02, -0x02, -0x04, -0x02, -0x02];
        await Assert.That(coefficients.SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Checks that both scalar QCD forms decode through the public image API.</summary>
    /// <param name="style">The QCD style to write.</param>
    /// <param name="cancellationToken">Cancels fixture reads and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(Derived)]
    [Arguments(Expounded)]
    public async Task ScalarQcd_DecodesEveryPixelWithHalfStepRounding(byte style, CancellationToken cancellationToken)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Fixtures", Gray);
        var source = await File.ReadAllBytesAsync(path, cancellationToken).ConfigureAwait(false);
        var integer = ImageDecoders.Load(source, cancellationToken);
        var data = Jpeg2000IrreversibleInput.Build(source, style, cancellationToken);
        var output = new byte[integer.Size.RedGreenBlueAlphaByteCount + 1];
        output[^1] = byte.MaxValue;

        await Assert.That(ImageDecoders.Decode(data, output, cancellationToken)).IsEqualTo(integer.Size);
        await Assert.That(MatchesHalfStep(integer.Pixels.Span, output)).IsTrue();
        await Assert.That(output[^1]).IsEqualTo(byte.MaxValue);
    }

    /// <summary>Mutates the scalar step words and truncated headers without permitting writes beyond the canvas.</summary>
    /// <param name="cancellationToken">Cancels fixture reads and generated cases.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task MutatedQuantizationHeaders_RespectCanvasBounds(CancellationToken cancellationToken)
    {
        const string Seed = "0N0XIzNsQ0O2";
        const int Cases = 96;
        const byte Guard = 0xA7;
        var path = Path.Combine(AppContext.BaseDirectory, "Fixtures", Gray);
        var original = await File.ReadAllBytesAsync(path, cancellationToken).ConfigureAwait(false);
        var encoded = Jpeg2000IrreversibleInput.Build(original, Expounded, cancellationToken);
        var layout = Jpeg2000Header.ReadSize(encoded);
        var main = Jpeg2000Header.ReadMainHeader(encoded, layout, cancellationToken);
        var output = new byte[layout.Size.RedGreenBlueAlphaByteCount + 1];
        output[^1] = Guard;
        Gen.Select(
            Gen.Int[main.QuantizationOffset - sizeof(ushort), main.QuantizationOffset + main.QuantizationLength - 1],
            Gen.Byte[1, byte.MaxValue],
            Gen.Bool,
            static (offset, mask, trim) => new Mutation(offset, mask, trim))
            .Sample(
                mutation => ProbeQuantization(encoded, output, layout.Size, mutation, cancellationToken) && output[^1] == Guard,
                seed: Seed,
                iter: Cases,
                threads: 1);
        await Assert.That(output[^1]).IsEqualTo(Guard);
    }

    /// <summary>Checks the subband-specific gain and exponent changes in equations E-3 to E-5.</summary>
    /// <param name="subband">The zero-based band number in packet order.</param>
    /// <param name="bitPlanes">The expected magnitude depth.</param>
    /// <param name="scale">The expected reconstruction step.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0, 0x0A, 0.75F)]
    [Arguments(1, 0x0A, 1.5F)]
    [Arguments(0x03, 0x0A, 3F)]
    [Arguments(0x04, 0x09, 3F)]
    [Arguments(0x06, 0x09, 6F)]
    public async Task DerivedStep_ChangesWithOrientationAndResolution(int subband, int bitPlanes, float scale)
    {
        ReadOnlySpan<byte> data = [0x41, 0x4C, 0];
        var step = Jpeg2000Quantization.Read(data, subband);
        await Assert.That(step).IsEqualTo(new(bitPlanes, scale));
    }

    /// <summary>Checks that a final propagation pass uses a wider interval for coefficients not yet refined.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Midpoint_AfterPropagation_UsesPreviousPlaneForOldCoefficients()
    {
        const int Planes = 3;
        const int Passes = 2;
        const int Count = 9;
        ReadOnlySpan<short> values = [0, 0x02, -2, 0x04, -4, 0, 0x04, -4, 0x02];
        ReadOnlySpan<float> expected = [0, 3, -3, 6, -6, 0, 6, -6, 3];
        var output = new float[Count];
        var step = Jpeg2000QuantizationReconstruction.ForPacket(new(0, 0, Passes, Planes), 1F);
        Jpeg2000Quantization.ReconstructRow(values, output, step);
        await Assert.That(output.AsSpan().SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Compares vector and scalar synthesis against a double-precision interleaved reference.</summary>
    /// <param name="cancellationToken">Cancels sample generation and reconstruction.</param>
    [Test]
    public void Wavelet97_MatchesInterleavedReference(CancellationToken cancellationToken)
    {
        const string Seed = "0N0XIzNsQ0O2";
        const int Samples = 128;
        const int MaximumSide = 193;
        const int Magnitude = 96;
        Gen.Select(Gen.Int[1, MaximumSide], Gen.Bool, Gen.Bool, static (length, vertical, oddOrigin) => new Axis(length, vertical, oddOrigin))
            .SelectMany(static axis => Gen.Int[-Magnitude, Magnitude].Array[axis.Length].Select(input => new Signal(axis, input)))
            .Sample(signal => MatchesReference(signal, cancellationToken), seed: Seed, iter: Samples, threads: 1);
    }

    /// <summary>Checks the Annex G transform against hand-calculated RGB values, including a scalar tail.</summary>
    /// <param name="useIrreversibleColorTransform">Whether the input uses the irreversible component transform.</param>
    /// <param name="pixelHex">The expected RGBA pixel in hexadecimal.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(true, "6484B5FF")]
    [Arguments(false, "809E6CFF")]
    public async Task PackColour_RoundsOnlyAfterAnyTransform(bool useIrreversibleColorTransform, string pixelHex)
    {
        const int Pixels = 5;
        const int Channels = 3;
        const float ChromaBlue = 30F;
        const float ChromaRed = -20F;
        var planes = new float[Pixels * Channels];
        planes.AsSpan(Pixels, Pixels).Fill(ChromaBlue);
        planes.AsSpan(Pixels + Pixels).Fill(ChromaRed);
        var output = new byte[Pixels * ImageSize.PixelBytes];
        Jpeg2000Pixels.PackTile(planes, new(Pixels, 1), useIrreversibleColorTransform, output, Pixels, CancellationToken.None);
        var expected = Convert.FromHexString(pixelHex);
        for (var offset = 0; offset < output.Length; offset += ImageSize.PixelBytes)
        {
            await Assert.That(output.AsSpan(offset, ImageSize.PixelBytes).SequenceEqual(expected)).IsTrue();
        }
    }

    /// <summary>Preserves samples next to a rounding boundary when restoring their unsigned level shift.</summary>
    /// <param name="token">Cancels writing the samples.</param>
    /// <returns>The expected native samples.</returns>
    [Test]
    public async Task WritePlane_IrreversibleUnsigned_RoundsWithoutLosingHalfBoundaryPrecision(CancellationToken token)
    {
        const float Half = 0.5F;
        const float OneAndAHalf = 1.5F;
        const int Width = 5;
        const int Midpoint = 128;
        ReadOnlySpan<float> input = [MathF.BitIncrement(Half), MathF.BitDecrement(OneAndAHalf), Half, OneAndAHalf, MathF.BitIncrement(Half)];
        ReadOnlySpan<int> expected = [Midpoint + 1, Midpoint + 1, Midpoint, Midpoint + 1 + 1, Midpoint + 1];
        Span<int> output = stackalloc int[Width];
        Jpeg2000ComponentPixels.WritePlane(input, new(Width, 1), new(Jpeg2000SamplePrecision.ByteBits, false), output, Width, token);
        await Assert.That(output.SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Compares with the unit step and midpoint used by the one-band fixture.</summary>
    /// <param name="integer">The original grayscale pixels.</param>
    /// <param name="output">The irreversible RGBA8 pixels.</param>
    /// <returns>Whether the alpha and all grayscale channels match.</returns>
    private static bool MatchesHalfStep(ReadOnlySpan<byte> integer, ReadOnlySpan<byte> output)
    {
        const int Midpoint = 128;
        const float Half = 0.5F;
        for (var offset = 0; offset < integer.Length; offset += ImageSize.PixelBytes)
        {
            var source = integer[offset];
            var expected = (byte)Math.Clamp(MathF.Round(source + (Math.Sign(source - Midpoint) * Half)), 0, byte.MaxValue);
            var pixel = output.Slice(offset, ImageSize.PixelBytes);
            if (pixel[..^1].ContainsAnyExcept(expected) || pixel[^1] != byte.MaxValue)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Checks that a damaged header is either rejected or decoded into the original canvas.</summary>
    /// <param name="encoded">The irreversible codestream with a validated size header.</param>
    /// <param name="output">Reusable storage for the packed canvas and its guard byte.</param>
    /// <param name="size">The dimensions declared before the mutated fields.</param>
    /// <param name="mutation">The change to make for this case.</param>
    /// <param name="cancellationToken">Cancels parsing and decoding.</param>
    /// <returns>Whether the parser rejected the mutation or kept the original dimensions.</returns>
    private static bool ProbeQuantization(byte[] encoded, byte[] output, ImageSize size, Mutation mutation, CancellationToken cancellationToken)
    {
        var (offset, mask, trim) = mutation;
        encoded[offset] ^= mask;
        try
        {
            var data = trim ? encoded.AsMemory(0, offset + 1) : encoded.AsMemory();
            return ImageDecoders.Decode(data, output, cancellationToken) == size;
        }
        catch (Exception exception) when (exception is InvalidDataException or NotSupportedException)
        {
            return true;
        }
        finally
        {
            encoded[offset] ^= mask;
        }
    }

    /// <summary>Checks an odd or even line in either orientation.</summary>
    /// <param name="signal">The generated packed input samples.</param>
    /// <param name="cancellationToken">Cancels reconstruction.</param>
    /// <returns>Whether all results match within single-precision error.</returns>
    private static bool MatchesReference(Signal signal, CancellationToken cancellationToken)
    {
        // A small output after cancellation can inherit rounding from much larger input samples.
        const double Tolerance = 0.00015;
        var (axis, packed) = signal;
        var size = axis.Vertical ? new ImageSize(1, axis.Length) : new ImageSize(axis.Length, 1);
        var phase = axis.OddOrigin ? 1 : 0;
        var expected = ReferenceLine(packed, phase);
        var actual = Array.ConvertAll(packed, static value => (float)value);
        var left = axis.Vertical ? 0U : (uint)phase;
        var top = axis.Vertical ? (uint)phase : 0U;
        Jpeg2000Wavelet97.Reconstruct(actual, new(left, top, left + (uint)size.Width, top + (uint)size.Height), 1, cancellationToken);
        for (var index = 0; index < actual.Length; index++)
        {
            if (Math.Abs(actual[index] - expected[index]) > Tolerance)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Reconstructs an interleaved line with the double-precision Annex F equations.</summary>
    /// <param name="packed">The samples with low coefficients before high coefficients.</param>
    /// <param name="phase">The parity of the first sample's absolute coordinate.</param>
    /// <returns>The reconstructed line.</returns>
    private static double[] ReferenceLine(int[] packed, int phase)
    {
        if (packed.Length == 1)
        {
            const double Half = 0.5;
            return [phase == 0 ? packed[0] : packed[0] * Half];
        }

        const double Normalization = 1.230174104914001;
        const double Delta = 0.443506852043971;
        const double Gamma = 0.882911075530934;
        const double Beta = -0.052980118572961;
        const double Alpha = -1.586134342059924;
        const int Pair = 2;
        var result = new double[packed.Length];
        var split = (packed.Length + 1 - phase) / Pair;
        for (var index = 0; index < result.Length; index++)
        {
            var position = index / Pair;
            result[index] = (index & 1) == phase ? packed[position] * Normalization : packed[split + position] / Normalization;
        }

        ReferenceLift(result, phase, Delta);
        ReferenceLift(result, phase ^ 1, Gamma);
        ReferenceLift(result, phase, Beta);
        ReferenceLift(result, phase ^ 1, Alpha);
        return result;
    }

    /// <summary>Applies one inverse step with mirrored boundaries to a complete interleaved line.</summary>
    /// <param name="line">The signed samples.</param>
    /// <param name="parity">The parity of the indices this step changes.</param>
    /// <param name="factor">The coefficient of the neighboring sum.</param>
    private static void ReferenceLift(Span<double> line, int parity, double factor)
    {
        const int Pair = 2;
        var last = line.Length - 1;
        for (var index = parity; index < line.Length; index += Pair)
        {
            line[index] -= (line[index == 0 ? 1 : index - 1] + line[index == last ? last - 1 : index + 1]) * factor;
        }
    }

    /// <summary>The length and orientation of a generated wavelet line.</summary>
    /// <param name="Length">The number of samples.</param>
    /// <param name="Vertical">Whether the line represents a column.</param>
    /// <param name="OddOrigin">Whether the line starts at an odd reference-grid coordinate.</param>
    private readonly record struct Axis(int Length, bool Vertical, bool OddOrigin);

    /// <summary>The change to make to the quantization marker.</summary>
    /// <param name="Offset">The byte to change.</param>
    /// <param name="Mask">The bits to flip.</param>
    /// <param name="Trim">Whether to end the codestream immediately after that byte.</param>
    private readonly record struct Mutation(int Offset, byte Mask, bool Trim);

    /// <summary>A packed coefficient line and its orientation.</summary>
    /// <param name="Axis">The shape of the line.</param>
    /// <param name="Packed">The low band followed by the high band.</param>
    private sealed record Signal(Axis Axis, int[] Packed);
}
