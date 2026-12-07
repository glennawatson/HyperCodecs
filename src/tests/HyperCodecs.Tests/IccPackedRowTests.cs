// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Images.Icc;

namespace HyperCodecs.Tests;

/// <summary>Checks compact, high-precision, and alpha-bearing ICC image rows.</summary>
public sealed class IccPackedRowTests
{
    /// <summary>The number of source components in the original CMYK profiles.</summary>
    private const int Channels = IccLookupTestInput.Channels;

    /// <summary>The number of bits in a byte of sample storage.</summary>
    private const int ByteBits = 8;

    /// <summary>The four bytes in one BGRA pixel.</summary>
    private const int Bgra = ImageSize.PixelBytes;

    /// <summary>The number of bytes in one RGB pixel.</summary>
    private const int Rgb = IccLookupTestInput.Outputs;

    /// <summary>Compares packed legacy and v4 lookup rows against independent unpacking and the existing single-colour transform.</summary>
    /// <param name="depth">The width of each source component.</param>
    /// <param name="modern">Whether to use a v4 multi-stage transform.</param>
    /// <param name="token">Cancels profile parsing or conversion.</param>
    [Test]
    [Arguments(1, false)]
    [Arguments(2, true)]
    [Arguments(4, false)]
    [Arguments(8, true)]
    [Arguments(16, false)]
    [Arguments(16, true)]
    public void TransformToBgra_GeneratedPackedRows_MatchNormalizedDeviceInput(int depth, bool modern, CancellationToken token)
    {
        const int Cases = 90;
        const int Pixels = 5;
        var profile = IccRenderingTestProfile.CreateLookup(modern, lab: true, relative: true);
        Gen.UShort.Array[Pixels * Channels].Sample(codes => CheckGeneratedRow(codes, depth, profile, token), iter: Cases, threads: 1);
    }

    /// <summary>Keeps the low byte of a big-endian grayscale sample and does not premultiply the output.</summary>
    /// <param name="token">Cancels profile parsing or conversion.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task TransformToBgra_Gray16WithOpacity_KeepsLowByte(CancellationToken token)
    {
        const int Depth = 16;
        const int Pixels = 2;
        const int EncodedRed = Bgra + Bgra - sizeof(ushort);
        const byte Marker = 81;
        const byte Blue = 13;
        byte[] source = [0, 0, 0, byte.MaxValue];
        byte[] alpha = [byte.MaxValue, 0];
        byte[] output = [0, 0, 0, 0, 0, 0, 0, 0, Marker];
        var bytes = IccRenderingTestProfile.CreateGray(lab: false);
        var transform = IccMatrixTransform.Read(IccProfile.Read(bytes, token), token);
        transform.TransformToBgra(new(source, Pixels, Depth, [], alpha), output, token);
        await Assert.That(output[EncodedRed]).IsEqualTo(Blue);
        await Assert.That(output[Bgra - 1]).IsEqualTo(byte.MaxValue);
        await Assert.That(output[^sizeof(ushort)]).IsEqualTo((byte)0);
        await Assert.That(output[^1]).IsEqualTo(Marker);
    }

    /// <summary>Reads RGB components across nibble and byte boundaries while ignoring the final padding bits.</summary>
    /// <param name="token">Cancels profile parsing or conversion.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task TransformToBgra_NibbleRgbAndInvertedDecode_MatchesExpandedRgb(CancellationToken token)
    {
        const int Depth = 4;
        const int Pixels = 3;
        const byte Mid = 0x77;
        byte[] packed = [0xF0, 0x70, 0xF0, 0x00, 0xFF];
        byte[] expanded = [0, 0, Mid, byte.MaxValue, byte.MaxValue, 0, byte.MaxValue, 0, byte.MaxValue];
        var transform = IccMatrixTransform.Read(IccProfile.Read(IccRenderingTestProfile.CreateMatrix(token), token), token);
        var output = new byte[Pixels * Bgra];
        var reference = new byte[output.Length];
        transform.TransformToBgra(new(packed, Pixels, Depth, [1, 0, 0, 1, 0, 1], []), output, token);
        transform.TransformToBgra(new(expanded, Pixels, ByteBits), reference, token);
        await Assert.That(output.AsSpan().SequenceEqual(reference)).IsTrue();
    }

    /// <summary>Rejects short sample buffers and invalid metadata before publishing any pixel.</summary>
    /// <param name="token">Cancels profile parsing or conversion.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task TransformToBgra_InvalidRow_DoesNotWrite(CancellationToken token)
    {
        const byte Marker = 53;
        byte[] destination = [Marker, Marker, Marker, Marker];
        var profile = IccRenderingTestProfile.CreateMatrix(token);
        await Assert.That(() => RenderMatrix(profile, [0], destination, ByteBits, [], token)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => RenderMatrix(profile, [0, 0, 0], destination, Rgb, [], token)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => RenderMatrix(profile, [0, 0, 0], destination, ByteBits, [1], token)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => RenderMatrix(profile, [0, 0, 0], destination, ByteBits, [float.NaN, 1, 0, 1, 0, 1], token)).Throws<ArgumentException>();
        await Assert.That(() => RenderMatrix(profile, destination, destination, ByteBits, [], token)).Throws<ArgumentException>();
        await Assert.That(destination.AsSpan().ContainsAnyExcept(Marker)).IsFalse();
    }

    /// <summary>Decodes a binary gray row across SIMD boundaries without treating pad bits as visible pixels.</summary>
    /// <param name="withOpacity">Whether the row carries separate straight alpha.</param>
    /// <param name="token">Cancels profile parsing or conversion.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task TransformToBgra_BinaryGrayTail_MatchesExpandedInput(bool withOpacity, CancellationToken token)
    {
        const int Pixels = 21;
        byte[] input = [0x9D, 0xA7, 0xBF];
        var opacity = withOpacity ? new byte[Pixels] : [];
        var unpacked = new byte[Pixels];
        var destination = new byte[Pixels * Bgra];
        var expected = new byte[destination.Length];
        var transform = IccMatrixTransform.Read(IccProfile.Read(IccRenderingTestProfile.CreateGray(lab: false), token), token);
        for (var i = 0; i < Pixels; i++)
        {
            unpacked[i] = (input[i / ByteBits] & (1 << (ByteBits - 1 - (i % ByteBits)))) == 0 ? byte.MaxValue : (byte)0;
        }

        transform.TransformToBgra(new(input, Pixels, 1, [1, 0], opacity), destination, token);
        transform.TransformToBgra(new(unpacked, Pixels, ByteBits, [], opacity), expected, token);
        await Assert.That(destination.AsSpan().SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Checks the compact matrix path's projection against individual unexpanded pixels.</summary>
    /// <param name="token">Cancels profile parsing or conversion.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task TransformToBgra_LongNibbleMatrixRow_MatchesIndividualPixels(CancellationToken token)
    {
        const int Depth = 4;
        const int Pixels = 117;
        const int Seed = 891;
        var source = new byte[((Pixels * Rgb * Depth) + ByteBits - 1) / ByteBits];
        new SeededRandom(Seed).NextBytes(source);
        var actual = new byte[Pixels * Bgra];
        var expected = new byte[actual.Length];
        var transform = IccMatrixTransform.Read(IccProfile.Read(IccRenderingTestProfile.CreateMatrix(token), token), token);
        transform.TransformToBgra(new(source, Pixels, Depth), actual, token);
        CheckMatrixPixels(transform, source, expected, token);
        await Assert.That(actual.AsSpan().SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Uses the same ICC output with and without alpha on long legacy and modern byte rows.</summary>
    /// <param name="modern">Whether to use a multi-stage rather than legacy lookup.</param>
    /// <param name="token">Cancels profile parsing or conversion.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task TransformToBgra_PreparedByteLookup_MatchesRgbAndOpacity(bool modern, CancellationToken token)
    {
        const int Pixels = 537;
        const int Seed = 321;
        var device = new byte[Pixels * Channels];
        var opacity = new byte[Pixels];
        var output = new byte[Pixels * Bgra];
        var expected = new byte[Pixels * Rgb];
        var random = new SeededRandom(Seed);
        random.NextBytes(device);
        random.NextBytes(opacity);
        var profile = IccRenderingTestProfile.CreateLookup(modern, lab: true, relative: true);
        var transform = IccLookupTransform.Read(IccProfile.Read(profile, token), token);
        transform.TransformToBgra(new(device, Pixels, ByteBits, [], opacity), output, token);
        transform.TransformToRgb(device, expected, token);
        await Assert.That(HasChannels(output, expected, opacity)).IsTrue();
    }

    /// <summary>Reads the source nibbles individually and renders each reference pixel.</summary>
    /// <param name="transform">The borrowed matrix transform.</param>
    /// <param name="source">The original compact samples.</param>
    /// <param name="expected">Receives the independently expanded reference.</param>
    /// <param name="token">Cancels the reference conversion.</param>
    private static void CheckMatrixPixels(scoped IccMatrixTransform transform, ReadOnlySpan<byte> source, Span<byte> expected, CancellationToken token)
    {
        const int PerByte = 2;
        const int LowShift = 4;
        const int NibbleMask = 0xF;
        Span<byte> data = stackalloc byte[Rgb];
        var offset = 0;
        while (!expected.IsEmpty)
        {
            for (var channel = 0; channel < Rgb; channel++)
            {
                var code = source[offset / PerByte];
                var nibble = ((offset & 1) == 0 ? code >> LowShift : code) & NibbleMask;
                data[channel] = (byte)(nibble * (byte.MaxValue / NibbleMask));
                offset++;
            }

            transform.TransformToBgra(new(data, 1, ByteBits), expected, token);
            expected = expected[Bgra..];
        }
    }

    /// <summary>Checks that BGRA contains the expected straight opacity and swapped RGB bytes.</summary>
    /// <param name="bgra">The packed BGRA pixels to check.</param>
    /// <param name="rgb">The packed RGB reference.</param>
    /// <param name="opacity">The unmodified alpha codes.</param>
    /// <returns>Whether each channel matches.</returns>
    private static bool HasChannels(ReadOnlySpan<byte> bgra, ReadOnlySpan<byte> rgb, ReadOnlySpan<byte> opacity)
    {
        foreach (var alpha in opacity)
        {
            if (bgra[0] != rgb[Rgb - 1] || bgra[1] != rgb[1] || bgra[Rgb - 1] != rgb[0] || bgra[Bgra - 1] != alpha)
            {
                return false;
            }

            bgra = bgra[Bgra..];
            rgb = rgb[Rgb..];
        }

        return true;
    }

    /// <summary>Renders one pixel from the specified caller buffers.</summary>
    /// <param name="profile">The source ICC profile.</param>
    /// <param name="source">The packed colour bytes.</param>
    /// <param name="destination">The BGRA output.</param>
    /// <param name="depth">The packed sample width.</param>
    /// <param name="decode">The optional device endpoints.</param>
    /// <param name="token">Cancels parsing or conversion.</param>
    private static void RenderMatrix(byte[] profile, byte[] source, byte[] destination, int depth, float[] decode, CancellationToken token) =>
        IccMatrixTransform.Read(IccProfile.Read(profile, token), token).TransformToBgra(new(source, 1, depth, decode, []), destination, token);

    /// <summary>Checks a generated row against individual normalized samples with inverted and clipped endpoints.</summary>
    /// <param name="codes">The generated device codes before limiting them to the selected depth.</param>
    /// <param name="depth">The source precision.</param>
    /// <param name="profile">The original ICC profile.</param>
    /// <param name="token">Cancels parsing or conversion.</param>
    /// <returns>Whether all emitted colours and opacity bytes agree.</returns>
    private static bool CheckGeneratedRow(ushort[] codes, int depth, byte[] profile, CancellationToken token)
    {
        const float Quarter = 0.25F;
        const float ThreeQuarters = 0.75F;
        const float AboveOne = 2F;
        ReadOnlySpan<float> decode = [1, 0, Quarter, ThreeQuarters, -1, AboveOne, 0, 1];
        ReadOnlySpan<byte> opacity = [0, 0x40, 0x7F, 0x9F, byte.MaxValue];
        var count = codes.Length / Channels;
        var output = new byte[count * Bgra];
        var input = Pack(codes, depth);
        var transform = IccLookupTransform.Read(IccProfile.Read(profile, token), token);
        transform.TransformToBgra(new(input, count, depth, decode, opacity), output, token);
        return CheckColours(transform, codes, depth, output, decode, opacity, token);
    }

    /// <summary>Writes the bits of each capped source code one by one in high-bit-first order.</summary>
    /// <param name="codes">The independent integer samples, capped in place.</param>
    /// <param name="depth">The number of meaningful bits per code.</param>
    /// <returns>The padded packed scanline.</returns>
    private static byte[] Pack(Span<ushort> codes, int depth)
    {
        var output = new byte[((codes.Length * depth) + ByteBits - 1) / ByteBits];
        var mask = (1 << depth) - 1;
        var position = 0;
        for (var i = 0; i < codes.Length; i++)
        {
            var code = codes[i] & mask;
            codes[i] = (ushort)code;
            for (var bit = depth - 1; bit >= 0; bit--)
            {
                output[position / ByteBits] |= (byte)(((code >> bit) & 1) << (ByteBits - 1 - (position % ByteBits)));
                position++;
            }
        }

        return output;
    }

    /// <summary>Checks the expected blue, green, red and opacity bytes in profile order.</summary>
    /// <param name="transform">The borrowed ICC lookup.</param>
    /// <param name="codes">The exact original integer codes.</param>
    /// <param name="depth">The number of bits per code.</param>
    /// <param name="output">The packed output to check.</param>
    /// <param name="decode">The device endpoints.</param>
    /// <param name="opacity">The expected alpha bytes.</param>
    /// <param name="token">Cancels reference colour conversion.</param>
    /// <returns>Whether every component matches.</returns>
    private static bool CheckColours(
        scoped IccLookupTransform transform,
        ReadOnlySpan<ushort> codes,
        int depth,
        ReadOnlySpan<byte> output,
        ReadOnlySpan<float> decode,
        ReadOnlySpan<byte> opacity,
        CancellationToken token)
    {
        const int Pair = 2;
        var maximum = (1 << depth) - 1;
        Span<float> normalized = stackalloc float[Channels];
        Span<byte> rgb = stackalloc byte[Rgb];
        foreach (var alpha in opacity)
        {
            for (var channel = 0; channel < normalized.Length; channel++)
            {
                var low = (double)decode[channel * Pair];
                var high = (double)decode[(channel * Pair) + 1];
                normalized[channel] = (float)Math.Clamp(low + ((high - low) * codes[channel] / maximum), 0, 1);
            }

            IccSrgb.WriteRgb(transform.ToXyz(normalized, token), rgb);
            if (output[0] != rgb[^1] || output[1] != rgb[1] || output[Rgb - 1] != rgb[0] || output[Bgra - 1] != alpha)
            {
                return false;
            }

            output = output[Bgra..];
            codes = codes[Channels..];
        }

        return output.IsEmpty;
    }
}
