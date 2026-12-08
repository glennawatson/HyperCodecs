// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>Verifies JPEG 2000 row output from native planes and JPX metadata.</summary>
public sealed class Jpeg2000SampleRowsTests
{
    /// <summary>The dimensions for a one-pixel row input.</summary>
    private static readonly ImageSize SinglePixel = new(1, 1);

    /// <summary>Checks channel order, a vector tail, a second row and a separate mask against the original input.</summary>
    /// <param name="token">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task CopyRow_PackedJpx_ReadsRequestedChannelsAndSeparateOpacity(CancellationToken token)
    {
        const int Width = 35;
        const int Height = 2;
        var size = new ImageSize(Width, Height);
        var packed = new byte[size.RedGreenBlueAlphaSampleCount];
        for (var index = 0; index < packed.Length; index++)
        {
            packed[index] = (byte)SequenceSample(index);
        }

        var encoded = new ArrayBufferWriter<byte>();
        Jpeg2000Encoder.EncodePackedJpx(
            packed,
            new(size, ImageSize.PixelBytes, Jpeg2000SamplePrecision.ByteBits),
            Jpeg2000EncodingOptions.Default,
            new(Jpeg2000ColorSpace.Srgb, Jpeg2000AlphaAssociation.Straight, default),
            encoded,
            token);
        var metadata = Jpeg2000Decoder.GetFileMetadata(encoded.WrittenSpan, token);
        var planes = new Jpeg2000ComponentPlane[ImageSize.PixelBytes];
        var layout = Jpeg2000Decoder.GetPlanarInformation(metadata.Codestream, planes, token);
        var samples = new int[layout.SampleCount];
        _ = Jpeg2000Decoder.DecodePlanar(metadata.Codestream, samples, token);
        var rows = Jpeg2000SampleRows.Create(metadata, layout, planes, samples, [], token);
        var opacity = rows.Size == size && MatchesPackedRows(rows, packed, token);
        await Assert.That(opacity).IsTrue();
    }

    /// <summary>Checks a signed palette value wider than 32 bits and clamps a native index to the last entry.</summary>
    /// <param name="token">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task CopyRow_WidePalette_DoesNotTruncateAndClipsIndices(CancellationToken token)
    {
        var raw = JpxMetadataInput.Codestream([new(Jpeg2000SamplePrecision.ByteBits, false)], token);
        var file = Jp2PaletteInput.Wrap(raw, true, JpxMetadataInput.WidePalette, JpxMetadataInput.MixedMapping, []);
        var metadata = Jpeg2000Decoder.GetFileMetadata(file, token);
        Span<Jpeg2000ComponentPlane> planes = stackalloc Jpeg2000ComponentPlane[1];
        var layout = Jpeg2000Decoder.GetPlanarInformation(metadata.Codestream, planes, token);
        const int PaletteValues = 4;
        Span<long> palette = stackalloc long[PaletteValues + 1];
        palette[^1] = long.MaxValue;
        Span<int> samples = stackalloc int[1];
        Span<byte> destination = stackalloc byte[Jpeg2000Header.ColorComponents];
        _ = Jpeg2000Decoder.DecodePlanar(metadata.Codestream, samples, token);
        var rows = Jpeg2000SampleRows.Create(metadata, layout, planes, samples, palette, token);
        rows.CopyRow(0, [0, 1, 0x02], destination, token);
        var clipped = destination.SequenceEqual<byte>([byte.MaxValue, 0, 0x80]);
        samples[0] = 0;
        rows.CopyRow(0, [0, 1, 0x02], destination, token);
        var mapped = destination.SequenceEqual<byte>([0x7F, 0x12, 0]);
        Span<byte> alpha = stackalloc byte[1];
        rows.CopyRow(0, [1, 0], destination, 0, true, alpha, token);
        var straight = destination[..^1].SequenceEqual<byte>([0x24, byte.MaxValue]) && alpha[0] == 0x7F;
        var extra = palette[^1];
        await Assert.That(clipped && mapped && straight && extra == long.MaxValue).IsTrue();
    }

    /// <summary>Preserves raw component indices for a caller's external palette, even when the file supplies its own palette.</summary>
    /// <param name="token">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task CopyIndexRow_WrappedSignedSamples_SkipsFileMappingAndClipsWithoutScaling(CancellationToken token)
    {
        const int Width = 4;
        const int Precision = 10;
        var size = new ImageSize(Width, 1);
        var depth = new Jpeg2000SamplePrecision(Precision, true);
        Jpeg2000ComponentPlane[] planes = [new(size, 0, 0, 0, 1, 1, depth)];
        int[] native = [-1, 0, 0x2B, 0x101];
        var raw = Encode(size, native, planes, token);
        var file = Jp2PaletteInput.Wrap(raw, true, JpxMetadataInput.WidePalette, JpxMetadataInput.MixedMapping, []);
        var metadata = Jpeg2000Decoder.GetFileMetadata(file, token);
        var layout = Jpeg2000Decoder.GetPlanarInformation(metadata.Codestream, planes, token);
        _ = Jpeg2000Decoder.DecodePlanar(metadata.Codestream, native, token);
        const int PaletteValues = 4;
        Span<long> palette = stackalloc long[PaletteValues];
        var rows = Jpeg2000SampleRows.Create(metadata, layout, planes, native, palette, token);
        Span<byte> indices = [0, 0, 0, 0, 1];
        rows.CopyIndexRow(0, 0, indices, token);
        var matches = indices.SequenceEqual<byte>([0, 0, 0x2B, byte.MaxValue, 1]);
        await Assert.That(matches).IsTrue();
    }

    /// <summary>Divides associated opacity before it would round to zero in a byte mask.</summary>
    /// <param name="token">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task CopyRow_DeepAssociatedAlpha_UnassociatesBeforeQuantizing(CancellationToken token)
    {
        const int Width = 4;
        var size = new ImageSize(Width, 1);
        var precision = new Jpeg2000SamplePrecision(Jpeg2000SamplePrecision.MaximumNativeBits, false);
        Jpeg2000ComponentPlane[] planes = [new(size, 0, 0, 0, 1, 1, precision), new(size, Width, 0, 0, 1, 1, precision)];
        int[] native = [1, 1, 0, precision.Maximum, 0x02, 0, 0x02, 1];
        var raw = Encode(size, native, planes, token);
        var metadata = Jpeg2000Decoder.GetFileMetadata(raw, token);
        var layout = Jpeg2000Decoder.GetPlanarInformation(metadata.Codestream, planes, token);
        _ = Jpeg2000Decoder.DecodePlanar(metadata.Codestream, native, token);
        var rows = Jpeg2000SampleRows.Create(metadata, layout, planes, native, [], token);
        Span<byte> color = stackalloc byte[Width];
        Span<byte> alpha = stackalloc byte[Width];
        rows.CopyRow(0, [0], color, 1, true, alpha, token);
        var matches = color.SequenceEqual<byte>([0x80, 0, 0, byte.MaxValue]) && alpha.SequenceEqual<byte>([0, 0, 0, 0]);
        await Assert.That(matches).IsTrue();
    }

    /// <summary>Preserves both native ranges when colour and opacity use different precisions.</summary>
    /// <param name="token">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task CopyRow_MixedDepthOpacity_NormalizesBothNativeRanges(CancellationToken token)
    {
        const int Width = 3;
        const int Middle = 128;
        var size = new ImageSize(Width, 1);
        var colorDepth = new Jpeg2000SamplePrecision(Jpeg2000SamplePrecision.MaximumNativeBits, false);
        var alphaDepth = new Jpeg2000SamplePrecision(Jpeg2000SamplePrecision.ByteBits, false);
        Jpeg2000ComponentPlane[] planes = [new(size, 0, 0, 0, 1, 1, colorDepth), new(size, Width, 0, 0, 1, 1, alphaDepth)];
        int[] native = [colorDepth.Midpoint, colorDepth.Maximum, 1, Middle, Middle, 0];
        var raw = Encode(size, native, planes, token);
        var metadata = Jpeg2000Decoder.GetFileMetadata(raw, token);
        var layout = Jpeg2000Decoder.GetPlanarInformation(metadata.Codestream, planes, token);
        _ = Jpeg2000Decoder.DecodePlanar(metadata.Codestream, native, token);
        var rows = Jpeg2000SampleRows.Create(metadata, layout, planes, native, [], token);
        Span<byte> color = stackalloc byte[Width];
        Span<byte> alpha = stackalloc byte[Width];
        rows.CopyRow(0, [0], color, 1, true, alpha, token);
        var matches = color.SequenceEqual<byte>([byte.MaxValue - 1, byte.MaxValue, 0]) && alpha.SequenceEqual<byte>([Middle, Middle, 0]);
        await Assert.That(matches).IsTrue();
    }

    /// <summary>Compares chroma keys at native precision rather than comparing rounded bytes.</summary>
    /// <param name="token">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task CopyChromaKeyMask_DepthExceedsByte_OnlyMasksTheExactSample(CancellationToken token)
    {
        const int Width = 2;
        var size = new ImageSize(Width, 1);
        var precision = new Jpeg2000SamplePrecision(Jpeg2000SamplePrecision.MaximumNativeBits, false);
        Jpeg2000ComponentPlane[] planes = [new(size, 0, 0, 0, 1, 1, precision)];
        int[] native = [1, 0x02];
        var raw = Encode(size, native, planes, token);
        var file = JpxMetadataInput.WrapOpacity(raw, [0x02, 1, 0, 0, 1]);
        var metadata = Jpeg2000Decoder.GetFileMetadata(file, token);
        var layout = Jpeg2000Decoder.GetPlanarInformation(metadata.Codestream, planes, token);
        _ = Jpeg2000Decoder.DecodePlanar(metadata.Codestream, native, token);
        var rows = Jpeg2000SampleRows.Create(metadata, layout, planes, native, [], token);
        Span<byte> color = stackalloc byte[Width];
        Span<byte> alpha = stackalloc byte[Width + 1];
        alpha[^1] = 1;
        rows.CopyRow(0, [0], color, token);
        rows.CopyChromaKeyMask(0, alpha, token);
        var matches = color.SequenceEqual<byte>([0, 0]) && alpha.SequenceEqual<byte>([0, byte.MaxValue, 1]);
        await Assert.That(matches).IsTrue();
    }

    /// <summary>Generates decoded sample lattices of different sizes, phases and spacings.</summary>
    /// <param name="token">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task CopyRow_GeneratedNativeGrids_MatchesReferenceIndexing(CancellationToken token)
    {
        const int MaximumWidth = 65;
        const int MaximumPhase = 7;
        const int Cases = 256;
        var input = JpxMetadataInput.Codestream([new(Jpeg2000SamplePrecision.ByteBits, true)], token);
        var grids = Gen.Select(
            Gen.Int[1, MaximumWidth],
            Gen.Int[0, MaximumPhase],
            Gen.Int[1, MaximumPhase],
            Gen.Bool,
            static (width, left, step, empty) => new RowGrid(width, left, step, empty));
        grids.Sample(grid => MatchesGrid(input, grid, token), iter: Cases, threads: 1);
        await Assert.That(input.Length).IsGreaterThan(0);
    }

    /// <summary>Checks that a destination cannot overwrite source samples.</summary>
    /// <param name="token">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task CopyRow_OverlappingOutput_RejectsBeforeWriting(CancellationToken token)
    {
        var source = JpxMetadataInput.Codestream([new(Jpeg2000SamplePrecision.ByteBits, false)], token);
        await Assert.That(() => WriteAliased(source, token)).Throws<ArgumentException>();
    }

    /// <summary>Gets one sample from a pattern that crosses byte and vector boundaries.</summary>
    /// <param name="index">The sample index.</param>
    /// <returns>A native value fitting in one byte.</returns>
    private static int SequenceSample(int index)
    {
        const int Multiplier = 23;
        return (index * Multiplier) & byte.MaxValue;
    }

    /// <summary>Compares three- and four-channel output with second-row source values.</summary>
    /// <param name="rows">The native row reader.</param>
    /// <param name="packed">The original full image in RGBA order.</param>
    /// <param name="token">Cancels the test.</param>
    /// <returns>Whether channel selection, vector packing and mask match the input.</returns>
    private static bool MatchesPackedRows(Jpeg2000SampleRows rows, ReadOnlySpan<byte> packed, CancellationToken token)
    {
        const int Blue = 2;
        const int Alpha = 3;
        const byte Extra = 0xF3;
        var width = rows.Size.Width;
        var count = width * ImageSize.PixelBytes;
        var original = packed.Slice(count, count);
        var color = new byte[count + 1];
        var alpha = new byte[width + 1];
        color[^1] = Extra;
        alpha[^1] = Extra;
        rows.CopyRow(1, [Blue, 1, 0], color, Alpha, false, alpha, token);
        var matches = MatchesPixels(original, color, [Blue, 1, 0]) && alpha[^1] == Extra;
        for (var x = 0; x < width; x++)
        {
            matches &= alpha[x] == original[(x * ImageSize.PixelBytes) + Alpha];
        }

        rows.CopyRow(1, [Alpha, Blue, 1, 0], color, token);
        return matches && color[^1] == Extra && MatchesPixels(original, color, [Alpha, Blue, 1, 0]);
    }

    /// <summary>Compares each packed output byte to the selected channel of the caller's original pixel.</summary>
    /// <param name="source">The original four-channel row.</param>
    /// <param name="destination">The output with the requested channels.</param>
    /// <param name="channels">The indices selected from each source pixel.</param>
    /// <returns>Whether every requested sample matches.</returns>
    private static bool MatchesPixels(ReadOnlySpan<byte> source, ReadOnlySpan<byte> destination, ReadOnlySpan<int> channels)
    {
        var matches = true;
        for (var x = 0; x < source.Length / ImageSize.PixelBytes; x++)
        {
            for (var index = 0; index < channels.Length; index++)
            {
                matches &= destination[(x * channels.Length) + index] == source[(x * ImageSize.PixelBytes) + channels[index]];
            }
        }

        return matches;
    }

    /// <summary>Compares generated signed rows to a reference built from the SIZ sample grid.</summary>
    /// <param name="source">An original codestream providing the component metadata.</param>
    /// <param name="grid">The generated coordinate system.</param>
    /// <param name="token">Cancels the case.</param>
    /// <returns>Whether the row matches the independently selected native samples.</returns>
    private static bool MatchesGrid(byte[] source, RowGrid grid, CancellationToken token)
    {
        const int Bias = 128;
        var metadata = Jpeg2000Decoder.GetFileMetadata(source, token);
        var size = new ImageSize(grid.Width, 1);
        var origin = ((grid.Left + grid.Step) - 1) / grid.Step;
        var nativeCount = grid.Empty ? 0 : 1 + Math.Max(0, (((grid.Left + grid.Width) - 1) / grid.Step) - origin);
        var planes = new Jpeg2000ComponentPlane[] { new(new(nativeCount, 1), 0, (uint)origin, 0, grid.Step, 1, new(Jpeg2000SamplePrecision.ByteBits, true)) };
        var native = new int[nativeCount];
        for (var index = 0; index < native.Length; index++)
        {
            native[index] = SequenceSample(index) - Bias;
        }

        var rows = Jpeg2000SampleRows.Create(metadata, new(size, 1, nativeCount, (uint)grid.Left, 0), planes, native, [], token);
        var output = new byte[grid.Width];
        rows.CopyRow(0, [0], output, token);
        for (var x = 0; x < output.Length; x++)
        {
            var index = Math.Clamp(((x + grid.Left) / grid.Step) - origin, 0, Math.Max(0, nativeCount - 1));
            if (output[x] != (grid.Empty ? Bias : native[index] + Bias))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Produces a raw codestream containing the exact independent component values.</summary>
    /// <param name="size">The image size.</param>
    /// <param name="native">The component sample data.</param>
    /// <param name="planes">The native grid and precision descriptions.</param>
    /// <param name="token">Cancels coding.</param>
    /// <returns>The completed codestream.</returns>
    private static byte[] Encode(ImageSize size, ReadOnlySpan<int> native, ReadOnlySpan<Jpeg2000ComponentPlane> planes, CancellationToken token)
    {
        var output = new ArrayBufferWriter<byte>();
        Jpeg2000Encoder.EncodePlanarCodestream(native, size, planes, Jpeg2000EncodingOptions.Default, output, token);
        return output.WrittenSpan.ToArray();
    }

    /// <summary>Attempts to write opacity over a native source sample.</summary>
    /// <param name="source">The codestream.</param>
    /// <param name="token">Cancels the test.</param>
    private static void WriteAliased(byte[] source, CancellationToken token)
    {
        var metadata = Jpeg2000Decoder.GetFileMetadata(source, token);
        Span<Jpeg2000ComponentPlane> planes = [new(SinglePixel, 0, 0, 0, 1, 1, new(Jpeg2000SamplePrecision.ByteBits, false))];
        Span<int> samples = [1];
        var rows = Jpeg2000SampleRows.Create(metadata, new(SinglePixel, 1, 1, 0, 0), planes, samples, [], token);
        rows.CopyChromaKeyMask(0, System.Runtime.InteropServices.MemoryMarshal.AsBytes(samples), token);
    }

    /// <summary>Describes a generated one-row component grid.</summary>
    /// <param name="Width">The width in reference samples.</param>
    /// <param name="Left">The reference origin.</param>
    /// <param name="Step">The horizontal sample spacing.</param>
    /// <param name="Empty">Whether no samples survived reduction.</param>
    private readonly record struct RowGrid(int Width, int Left, int Step, bool Empty);
}
