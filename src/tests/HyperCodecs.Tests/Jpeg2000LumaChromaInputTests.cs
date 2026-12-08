// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>Verifies palette expansion and invalid inputs at the JPEG 2000 YCC boundaries.</summary>
public sealed class Jpeg2000LumaChromaInputTests
{
    /// <summary>The third logical YCC channel.</summary>
    private const int Red = Jpeg2000Header.ColorComponents - 1;

    /// <summary>The opacity channel after the three YCC components.</summary>
    private const int Alpha = ImageSize.PixelBytes - 1;

    /// <summary>Performs a native palette lookup before interpreting the three values as sYCC.</summary>
    /// <param name="token">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_SyccPalette_ConvertsTheMappedValues(CancellationToken token)
    {
        const int Width = 5;
        var size = new ImageSize(Width, 1);
        var depth = new Jpeg2000SamplePrecision(Jpeg2000SamplePrecision.ByteBits, false);
        Span<int> native = stackalloc int[Width];
        native.Fill(depth.Midpoint);
        var raw = new ArrayBufferWriter<byte>();
        Jpeg2000Encoder.EncodePlanarCodestream(native, size, [new(size, 0, 0, 0, 1, 1, depth)], Jpeg2000EncodingOptions.Default, raw, token);
        var entries = Jp2PaletteInput.BuildBytePalette(byte.MaxValue + 1);
        var file = Jp2PaletteInput.WrapColor(raw.WrittenSpan, [1, 0, 0, 0, 0, 0, (byte)Jpeg2000ColorSpace.Sycc], entries, Jp2PaletteInput.IndexedRedGreenBlue, []);
        Span<byte> output = stackalloc byte[Width * ImageSize.PixelBytes];
        var correct = ImageDecoders.Decode(file, output, token) == size;
        for (var x = 0; x < Width; x++)
        {
            var pixel = output.Slice(x * ImageSize.PixelBytes, ImageSize.PixelBytes);
            correct &= pixel.SequenceEqual<byte>([0x7F, 0xAD, 0, byte.MaxValue]);
        }

        await Assert.That(correct).IsTrue();
    }

    /// <summary>Rejects signed luma, chroma or opacity in an unsigned YCC presentation.</summary>
    /// <param name="signed">The logical channel carrying signed samples.</param>
    /// <param name="token">Cancels coding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(2)]
    [Arguments(3)]
    public async Task CopyLumaChromaRowAsRedGreenBlue_SignedChannel_RejectsThePresentation(int signed, CancellationToken token)
    {
        var source = Codestream(signed, token);
        await Assert.That(() => Copy(source, Jpeg2000ColorSpace.Sycc, false, token)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects an enumeration that is not a supported YCC representation.</summary>
    /// <param name="token">Cancels coding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task CopyLumaChromaRowAsRedGreenBlue_NonLumaChromaEnumeration_RejectsThePresentation(CancellationToken token)
    {
        var source = Codestream(-1, token);
        await Assert.That(() => Copy(source, Jpeg2000ColorSpace.Srgb, false, token)).Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>Rejects overlapping output rows before writing either row.</summary>
    /// <param name="token">Cancels coding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task CopyLumaChromaRowAsRedGreenBlue_AliasedMask_RejectsTheOutput(CancellationToken token)
    {
        var source = Codestream(-1, token);
        await Assert.That(() => Copy(source, Jpeg2000ColorSpace.Sycc, true, token)).Throws<ArgumentException>();
    }

    /// <summary>Rejects the JPX-only e-sYCC enumeration in a JP2 file.</summary>
    /// <param name="token">Cancels encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task EncodePackedJp2_ExtendedSycc_RejectsTheEnumeration(CancellationToken token)
    {
        var size = new ImageSize(1, 1);
        var layout = new Jpeg2000PackedLayout(size, Jpeg2000Header.ColorComponents, Jpeg2000SamplePrecision.ByteBits);
        var file = new Jpeg2000FileOptions(Jpeg2000ColorSpace.ExtendedSycc, default, default);
        await Assert.That(() => Jpeg2000Encoder.EncodePackedJp2([0, 0, 0], layout, Jpeg2000EncodingOptions.Default, file, new ArrayBufferWriter<byte>(), token))
            .Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>Constructs luma, chroma and opacity components with a selected signed channel.</summary>
    /// <param name="signed">The index of the single signed channel, or -1 for entirely unsigned.</param>
    /// <param name="token">Cancels encoding.</param>
    /// <returns>The original raw codestream.</returns>
    private static byte[] Codestream(int signed, CancellationToken token)
    {
        Span<Jpeg2000SamplePrecision> depths = stackalloc Jpeg2000SamplePrecision[ImageSize.PixelBytes];
        for (var index = 0; index < depths.Length; index++)
        {
            depths[index] = new(Jpeg2000SamplePrecision.ByteBits, index == signed);
        }

        return JpxMetadataInput.Codestream(depths, token);
    }

    /// <summary>Attempts the requested conversion into two controlled output spans.</summary>
    /// <param name="source">The raw codestream.</param>
    /// <param name="space">The presentation selected by the caller.</param>
    /// <param name="overlap">Whether the alpha and colour spans alias.</param>
    /// <param name="token">Cancels the attempt.</param>
    private static void Copy(byte[] source, Jpeg2000ColorSpace space, bool overlap, CancellationToken token)
    {
        var metadata = Jpeg2000Decoder.GetFileMetadata(source, token);
        Span<Jpeg2000ComponentPlane> planes = stackalloc Jpeg2000ComponentPlane[ImageSize.PixelBytes];
        var layout = Jpeg2000Decoder.GetPlanarInformation(source, planes, token);
        Span<int> native = stackalloc int[ImageSize.PixelBytes];
        _ = Jpeg2000Decoder.DecodePlanar(source, native, token);
        var rows = Jpeg2000SampleRows.Create(metadata, layout, planes, native, [], token);
        Span<byte> output = stackalloc byte[PackedRedGreenBlueSamples.PixelBytes];
        Span<byte> mask = stackalloc byte[1];
        rows.CopyLumaChromaRowAsRedGreenBlue(0, new(space, 0, 1, Red), output, Alpha, false, overlap ? output[..1] : mask, token);
    }
}
