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
    /// <summary>The number of source components in the original cyan-magenta-yellow-black profiles.</summary>
    private const int Channels = IccLookupTestInput.Channels;

    /// <summary>The number of bits in a byte of sample storage.</summary>
    private const int ByteBits = 8;

    /// <summary>The four bytes in one blue-green-red-alpha pixel.</summary>
    private const int BlueGreenRedAlpha = ImageSize.PixelBytes;

    /// <summary>The number of bytes in one red-green-blue pixel.</summary>
    private const int RedGreenBlue = IccLookupTestInput.Outputs;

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
    public void TransformToBlueGreenRedAlpha_GeneratedPackedRows_MatchNormalizedDeviceInput(int depth, bool modern, CancellationToken token)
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
    public async Task TransformToBlueGreenRedAlpha_Gray16WithOpacity_KeepsLowByte(CancellationToken token)
    {
        const int Depth = 16;
        const int Pixels = 2;
        const int EncodedRed = BlueGreenRedAlpha + BlueGreenRedAlpha - sizeof(ushort);
        const byte Marker = 81;
        const byte Blue = 13;
        byte[] source = [0, 0, 0, byte.MaxValue];
        byte[] alpha = [byte.MaxValue, 0];
        byte[] output = [0, 0, 0, 0, 0, 0, 0, 0, Marker];
        var bytes = IccRenderingTestProfile.CreateGray(lab: false);
        var transform = IccMatrixTransform.Read(IccProfile.Read(bytes, token), token);
        transform.TransformToBlueGreenRedAlpha(new(source, Pixels, Depth, [], alpha), output, token);
        await Assert.That(output[EncodedRed]).IsEqualTo(Blue);
        await Assert.That(output[BlueGreenRedAlpha - 1]).IsEqualTo(byte.MaxValue);
        await Assert.That(output[^sizeof(ushort)]).IsEqualTo((byte)0);
        await Assert.That(output[^1]).IsEqualTo(Marker);
    }

    /// <summary>Reads red-green-blue components across nibble and byte boundaries while ignoring the final padding bits.</summary>
    /// <param name="token">Cancels profile parsing or conversion.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task TransformToBlueGreenRedAlpha_NibbleRedGreenBlueAndInvertedDecode_MatchesExpandedRedGreenBlue(CancellationToken token)
    {
        const int Depth = 4;
        const int Pixels = 3;
        const byte Mid = 0x77;
        byte[] packed = [0xF0, 0x70, 0xF0, 0x00, 0xFF];
        byte[] expanded = [0, 0, Mid, byte.MaxValue, byte.MaxValue, 0, byte.MaxValue, 0, byte.MaxValue];
        var transform = IccMatrixTransform.Read(IccProfile.Read(IccRenderingTestProfile.CreateMatrix(token), token), token);
        var output = new byte[Pixels * BlueGreenRedAlpha];
        var reference = new byte[output.Length];
        transform.TransformToBlueGreenRedAlpha(new(packed, Pixels, Depth, [1, 0, 0, 1, 0, 1], []), output, token);
        transform.TransformToBlueGreenRedAlpha(new(expanded, Pixels, ByteBits), reference, token);
        await Assert.That(output.AsSpan().SequenceEqual(reference)).IsTrue();
    }

    /// <summary>Rejects short sample buffers and invalid metadata before publishing any pixel.</summary>
    /// <param name="token">Cancels profile parsing or conversion.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task TransformToBlueGreenRedAlpha_InvalidRow_DoesNotWrite(CancellationToken token)
    {
        const byte Marker = 53;
        byte[] destination = [Marker, Marker, Marker, Marker];
        var profile = IccRenderingTestProfile.CreateMatrix(token);
        await Assert.That(() => RenderMatrix(profile, [0], destination, ByteBits, [], token)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => RenderMatrix(profile, [0, 0, 0], destination, RedGreenBlue, [], token)).Throws<ArgumentOutOfRangeException>();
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
    public async Task TransformToBlueGreenRedAlpha_BinaryGrayTail_MatchesExpandedInput(bool withOpacity, CancellationToken token)
    {
        const int Pixels = 21;
        byte[] input = [0x9D, 0xA7, 0xBF];
        var opacity = withOpacity ? new byte[Pixels] : [];
        var unpacked = new byte[Pixels];
        var destination = new byte[Pixels * BlueGreenRedAlpha];
        var expected = new byte[destination.Length];
        var transform = IccMatrixTransform.Read(IccProfile.Read(IccRenderingTestProfile.CreateGray(lab: false), token), token);
        for (var index = 0; index < Pixels; index++)
        {
            unpacked[index] = (input[index / ByteBits] & (1 << (ByteBits - 1 - (index % ByteBits)))) == 0 ? byte.MaxValue : (byte)0;
        }

        transform.TransformToBlueGreenRedAlpha(new(input, Pixels, 1, [1, 0], opacity), destination, token);
        transform.TransformToBlueGreenRedAlpha(new(unpacked, Pixels, ByteBits, [], opacity), expected, token);
        await Assert.That(destination.AsSpan().SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Checks the compact matrix path's projection against individual unexpanded pixels.</summary>
    /// <param name="token">Cancels profile parsing or conversion.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task TransformToBlueGreenRedAlpha_LongNibbleMatrixRow_MatchesIndividualPixels(CancellationToken token)
    {
        const int Depth = 4;
        const int Pixels = 117;
        const int Seed = 891;
        var source = new byte[((Pixels * RedGreenBlue * Depth) + ByteBits - 1) / ByteBits];
        new SeededRandom(Seed).NextBytes(source);
        var actual = new byte[Pixels * BlueGreenRedAlpha];
        var expected = new byte[actual.Length];
        var transform = IccMatrixTransform.Read(IccProfile.Read(IccRenderingTestProfile.CreateMatrix(token), token), token);
        transform.TransformToBlueGreenRedAlpha(new(source, Pixels, Depth), actual, token);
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
    public async Task TransformToBlueGreenRedAlpha_PreparedByteLookup_MatchesRedGreenBlueAndOpacity(bool modern, CancellationToken token)
    {
        const int Pixels = 537;
        const int Seed = 321;
        var device = new byte[Pixels * Channels];
        var opacity = new byte[Pixels];
        var output = new byte[Pixels * BlueGreenRedAlpha];
        var expected = new byte[Pixels * RedGreenBlue];
        var random = new SeededRandom(Seed);
        random.NextBytes(device);
        random.NextBytes(opacity);
        var profile = IccRenderingTestProfile.CreateLookup(modern, lab: true, relative: true);
        var transform = IccLookupTransform.Read(IccProfile.Read(profile, token), token);
        transform.TransformToBlueGreenRedAlpha(new(device, Pixels, ByteBits, [], opacity), output, token);
        transform.TransformToRedGreenBlue(device, expected, token);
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
        Span<byte> data = stackalloc byte[RedGreenBlue];
        var offset = 0;
        while (!expected.IsEmpty)
        {
            for (var channel = 0; channel < RedGreenBlue; channel++)
            {
                var code = source[offset / PerByte];
                var nibble = ((offset & 1) == 0 ? code >> LowShift : code) & NibbleMask;
                data[channel] = (byte)(nibble * (byte.MaxValue / NibbleMask));
                offset++;
            }

            transform.TransformToBlueGreenRedAlpha(new(data, 1, ByteBits), expected, token);
            expected = expected[BlueGreenRedAlpha..];
        }
    }

    /// <summary>Checks that blue-green-red-alpha contains the expected straight opacity and swapped red-green-blue bytes.</summary>
    /// <param name="blueGreenRedAlpha">The packed blue-green-red-alpha pixels to check.</param>
    /// <param name="redGreenBlue">The packed red-green-blue reference.</param>
    /// <param name="opacity">The unmodified alpha codes.</param>
    /// <returns>Whether each channel matches.</returns>
    private static bool HasChannels(ReadOnlySpan<byte> blueGreenRedAlpha, ReadOnlySpan<byte> redGreenBlue, ReadOnlySpan<byte> opacity)
    {
        foreach (var alpha in opacity)
        {
            if (blueGreenRedAlpha[0] != redGreenBlue[RedGreenBlue - 1]
                || blueGreenRedAlpha[1] != redGreenBlue[1]
                || blueGreenRedAlpha[RedGreenBlue - 1] != redGreenBlue[0]
                || blueGreenRedAlpha[BlueGreenRedAlpha - 1] != alpha)
            {
                return false;
            }

            blueGreenRedAlpha = blueGreenRedAlpha[BlueGreenRedAlpha..];
            redGreenBlue = redGreenBlue[RedGreenBlue..];
        }

        return true;
    }

    /// <summary>Renders one pixel from the specified caller buffers.</summary>
    /// <param name="profile">The source ICC profile.</param>
    /// <param name="source">The packed colour bytes.</param>
    /// <param name="destination">The blue-green-red-alpha output.</param>
    /// <param name="depth">The packed sample width.</param>
    /// <param name="decode">The optional device endpoints.</param>
    /// <param name="token">Cancels parsing or conversion.</param>
    private static void RenderMatrix(byte[] profile, byte[] source, byte[] destination, int depth, float[] decode, CancellationToken token) =>
        IccMatrixTransform.Read(IccProfile.Read(profile, token), token).TransformToBlueGreenRedAlpha(new(source, 1, depth, decode, []), destination, token);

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
        var output = new byte[count * BlueGreenRedAlpha];
        var input = Pack(codes, depth);
        var transform = IccLookupTransform.Read(IccProfile.Read(profile, token), token);
        transform.TransformToBlueGreenRedAlpha(new(input, count, depth, decode, opacity), output, token);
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
        for (var index = 0; index < codes.Length; index++)
        {
            var code = codes[index] & mask;
            codes[index] = (ushort)code;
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
        Span<byte> redGreenBlue = stackalloc byte[RedGreenBlue];
        foreach (var alpha in opacity)
        {
            for (var channel = 0; channel < normalized.Length; channel++)
            {
                var low = (double)decode[channel * Pair];
                var high = (double)decode[(channel * Pair) + 1];
                normalized[channel] = (float)Math.Clamp(low + ((high - low) * codes[channel] / maximum), 0, 1);
            }

            IccSrgb.WriteRedGreenBlue(transform.ToXyz(normalized, token), redGreenBlue);
            if (output[0] != redGreenBlue[^1] || output[1] != redGreenBlue[1] || output[RedGreenBlue - 1] != redGreenBlue[0] || output[BlueGreenRedAlpha - 1] != alpha)
            {
                return false;
            }

            output = output[BlueGreenRedAlpha..];
            codes = codes[Channels..];
        }

        return output.IsEmpty;
    }
}
