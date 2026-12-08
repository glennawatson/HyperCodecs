// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.InteropServices;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>Exercises guarded row destinations and mixed precision fallback paths.</summary>
public sealed class Jpeg2000RowBoundsTests
{
    /// <summary>The width of a row large enough for vector output.</summary>
    private const int Width = 17;

    /// <summary>Checks the vector rounding and its tail at every possible unsigned sixteen-bit value.</summary>
    /// <param name="token">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task CopyRow_AllSixteenBitSamples_MatchesExactRoundedMagnitude(CancellationToken token)
    {
        const int Range = ushort.MaxValue + 1;
        const int Half = Range / 2;
        const int Ratio = ushort.MaxValue / byte.MaxValue;
        var size = new ImageSize(Range + 1, 1);
        var precision = new Jpeg2000SamplePrecision(Jpeg2000SamplePrecision.WordBits, true);
        var raw = JpxMetadataInput.Codestream([precision], token);
        var metadata = Jpeg2000Decoder.GetFileMetadata(raw, token);
        var samples = new int[size.Width];
        for (var index = 0; index < Range; index++)
        {
            samples[index] = index - Half;
        }

        samples[^1] = 0;
        Span<Jpeg2000ComponentPlane> planes = [new(size, 0, 0, 0, 1, 1, precision)];
        var rows = Jpeg2000SampleRows.Create(metadata, new(size, 1, samples.Length, 0, 0), planes, samples, [], token);
        var output = new byte[size.Width];
        rows.CopyRow(0, [0], output, token);
        var matches = output[^1] == (Half + (Ratio >> 1)) / Ratio;
        for (var index = 0; index < Range; index++)
        {
            matches &= output[index] == (index + (Ratio >> 1)) / Ratio;
        }

        await Assert.That(matches).IsTrue();
    }

    /// <summary>Checks edge extension and row selection when the reference and component origins differ on both axes.</summary>
    /// <param name="token">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task CopyRow_SubsampledWithOffset_UsesTheReducedComponentGrid(CancellationToken token)
    {
        const int Spacing = 2;
        const int Extent = 5;
        const int Last = Extent - 1;
        var precision = new Jpeg2000SamplePrecision(Jpeg2000SamplePrecision.ByteBits, false);
        var raw = JpxMetadataInput.Codestream([precision], token);
        var metadata = Jpeg2000Decoder.GetFileMetadata(raw, token);
        var layout = new Jpeg2000PlanarInformation(new(Extent, Extent), 1, Spacing * Spacing, 1, 1);
        Span<Jpeg2000ComponentPlane> planes = [new(new(Spacing, Spacing), 0, 1, 1, Spacing, Spacing, precision)];
        ReadOnlySpan<int> native = [0x11, 0x22, 0x33, 0x44];
        var rows = Jpeg2000SampleRows.Create(metadata, layout, planes, native, [], token);
        Span<byte> output = stackalloc byte[Extent];
        rows.CopyRow(0, [0], output, token);
        var matches = output.SequenceEqual<byte>([0x11, 0x11, 0x11, 0x22, 0x22]);
        rows.CopyRow(Last, [0], output, token);
        matches &= output.SequenceEqual<byte>([0x33, 0x33, 0x33, 0x44, 0x44]);
        await Assert.That(matches).IsTrue();
    }

    /// <summary>Routes containing a non-byte plane use correct native scaling even with three or four selected channels.</summary>
    /// <param name="wideChannel">The channel that stores sixteen-bit samples.</param>
    /// <param name="token">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(2)]
    [Arguments(3)]
    public async Task CopyRow_MixedPrecision_FallsBackWithoutDroppingChannels(int wideChannel, CancellationToken token)
    {
        const byte Middle = 128;
        const int MiddleWide = 32_768;
        var size = new ImageSize(Width, 1);
        var precision = new Jpeg2000SamplePrecision(Jpeg2000SamplePrecision.ByteBits, false);
        var wide = new Jpeg2000SamplePrecision(Jpeg2000SamplePrecision.WordBits, false);
        Span<Jpeg2000SamplePrecision> precisions = [precision, precision, precision, precision];
        precisions[wideChannel] = wide;
        var raw = JpxMetadataInput.Codestream(precisions, token);
        var metadata = Jpeg2000Decoder.GetFileMetadata(raw, token);
        var samples = new int[size.RedGreenBlueAlphaSampleCount];
        var planes = new Jpeg2000ComponentPlane[ImageSize.PixelBytes];
        PreparePlanes(precisions, planes, samples, Middle, MiddleWide);
        var rows = Jpeg2000SampleRows.Create(metadata, new(size, ImageSize.PixelBytes, samples.Length, 0, 0), planes, samples, [], token);
        var color = new byte[size.RedGreenBlueAlphaSampleCount];
        var mask = new byte[Width];
        rows.CopyRow(0, [0, 1, 0x02, 0x03], color, token);
        rows.CopyChromaKeyMask(0, mask, token);
        var matches = color.AsSpan().IndexOfAnyExcept(Middle) < 0 && mask.AsSpan().IndexOfAnyExcept(byte.MaxValue) < 0;
        await Assert.That(matches).IsTrue();
    }

    /// <summary>Checks distinct modes of overlap between the ordered channel list and the two destinations.</summary>
    /// <param name="target">The input that aliases one of the row outputs.</param>
    /// <param name="token">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(2)]
    public async Task CopyRow_AliasedMaskOrChannelList_RejectsBeforeWriting(int target, CancellationToken token)
    {
        var source = JpxMetadataInput.Codestream([new(Jpeg2000SamplePrecision.ByteBits, false)], token);
        await Assert.That(() => WriteOverlapping(source, target, token)).Throws<ArgumentException>();
    }

    /// <summary>Checks a pre-cancelled request before any output can be written.</summary>
    /// <param name="token">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task CopyRow_Cancelled_ThrowsBeforeWriting(CancellationToken token)
    {
        var source = JpxMetadataInput.Codestream([new(Jpeg2000SamplePrecision.ByteBits, false)], token);
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(token);
        await cancellation.CancelAsync();
        await Assert.That(() => WriteCancelled(source, token, cancellation.Token)).Throws<OperationCanceledException>();
    }

    /// <summary>Fills each plane with a sample and its equivalent at the alternative precision.</summary>
    /// <param name="precisions">The depth of each plane.</param>
    /// <param name="planes">The component descriptions to assign.</param>
    /// <param name="samples">The entire native sample buffer.</param>
    /// <param name="middle">The eight-bit sample.</param>
    /// <param name="middleWide">The equivalent sixteen-bit sample.</param>
    private static void PreparePlanes(ReadOnlySpan<Jpeg2000SamplePrecision> precisions, Span<Jpeg2000ComponentPlane> planes, Span<int> samples, int middle, int middleWide)
    {
        var size = new ImageSize(Width, 1);
        for (var index = 0; index < planes.Length; index++)
        {
            var offset = index * Width;
            var depth = precisions[index];
            planes[index] = new(size, offset, 0, 0, 1, 1, depth);
            samples.Slice(offset, Width).Fill(depth.Bits == Jpeg2000SamplePrecision.ByteBits ? middle : middleWide);
        }
    }

    /// <summary>Writes into an output that aliases either the other output or the channel indices.</summary>
    /// <param name="source">The raw codestream.</param>
    /// <param name="target">The location of the alias.</param>
    /// <param name="token">Cancels copying.</param>
    private static void WriteOverlapping(byte[] source, int target, CancellationToken token)
    {
        const int ColorChannelAlias = 2;
        var metadata = Jpeg2000Decoder.GetFileMetadata(source, token);
        Span<Jpeg2000ComponentPlane> planes = stackalloc Jpeg2000ComponentPlane[1];
        var layout = Jpeg2000Decoder.GetPlanarInformation(source, planes, token);
        Span<int> samples = [1];
        Span<int> channels = [0];
        var channelBytes = MemoryMarshal.AsBytes(channels);
        Span<byte> color = [0];
        Span<byte> mask = [0];
        var rows = Jpeg2000SampleRows.Create(metadata, layout, planes, samples, [], token);
        rows.CopyRow(0, channels, target == ColorChannelAlias ? channelBytes : color, 0, false, target switch { 0 => color, 1 => channelBytes, _ => mask }, token);
    }

    /// <summary>Attempts to copy using a cancelled token after creating a valid reader.</summary>
    /// <param name="source">The raw codestream.</param>
    /// <param name="setup">Cancels parsing and layout reads.</param>
    /// <param name="cancelled">The already-cancelled row token.</param>
    private static void WriteCancelled(byte[] source, CancellationToken setup, CancellationToken cancelled)
    {
        var metadata = Jpeg2000Decoder.GetFileMetadata(source, setup);
        Span<Jpeg2000ComponentPlane> planes = stackalloc Jpeg2000ComponentPlane[1];
        var layout = Jpeg2000Decoder.GetPlanarInformation(source, planes, setup);
        Span<byte> destination = [0];
        var rows = Jpeg2000SampleRows.Create(metadata, layout, planes, new int[1], [], setup);
        rows.CopyRow(0, [0], destination, cancelled);
    }
}
