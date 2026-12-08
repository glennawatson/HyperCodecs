// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Text;
using HyperCodecs.Images;
using HyperCodecs.Images.Webp;

namespace HyperCodecs.Tests;

/// <summary>Checks VP8L transform ordering and the predictor and colour-index inverse transforms.</summary>
public sealed class WebpLosslessStructureTests
{
    /// <summary>The length of a RIFF chunk header.</summary>
    private const int HeaderBytes = 8;

    /// <summary>The width in bits of the measured field.</summary>
    private const int MeasuredFieldBits = 3;

    /// <summary>The VP8L signature byte.</summary>
    private const byte Signature = 0x2F;

    /// <summary>The bits of two identical subtract-green transform markers, least significant bit first.</summary>
    private const byte RepeatedSubtractGreen = 0x2D;

    /// <summary>The predictor mode that RFC 9649 leaves undefined.</summary>
    private const uint InvalidMode = 0x0F00;

    /// <summary>The green value that points past a one-entry palette.</summary>
    private const uint OutOfRangeIndex = 0x0500;

    /// <summary>The only palette colour.</summary>
    private const uint Colour = 0x11223344;

    /// <summary>Rejects a lossless image that applies the same transform twice.</summary>
    /// <param name="token">Cancels decoding.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    public async Task Decode_RepeatedTransform_Throws(CancellationToken token)
    {
        byte[] payload = [Signature, 0, 0, 0, 0, RepeatedSubtractGreen, 0, 0, 0, 0, 0, 0];
        var chunk = new byte[HeaderBytes + payload.Length];
        _ = Encoding.ASCII.GetBytes("VP8L", chunk);
        BinaryPrimitives.WriteInt32LittleEndian(chunk.AsSpan(sizeof(uint)), payload.Length);
        payload.CopyTo(chunk, HeaderBytes);
        var file = new byte[HeaderBytes + sizeof(uint) + chunk.Length];
        "RIFF"u8.CopyTo(file);
        BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(sizeof(uint)), file.Length - HeaderBytes);
        "WEBP"u8.CopyTo(file.AsSpan(HeaderBytes));
        chunk.CopyTo(file, HeaderBytes + sizeof(uint));
        var output = new byte[ImageSize.PixelBytes];
        await Assert.That(() => ImageDecoders.Decode(file, output, token)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects a colour cache size outside one to eleven bits.</summary>
    /// <param name="bitsByte">The byte holding the no-transform, cache and exponent bits.</param>
    /// <param name="token">Cancels decoding.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    [Arguments((byte)0x02)]
    [Arguments((byte)0x32)]
    public async Task Decode_InvalidColourCacheSize_Throws(byte bitsByte, CancellationToken token)
    {
        byte[] payload = [Signature, 0, 0, 0, 0, bitsByte, 0, 0, 0, 0, 0, 0];
        var file = Wrap(payload);
        var output = new byte[ImageSize.PixelBytes];
        await Assert.That(() => ImageDecoders.Decode(file, output, token)).Throws<InvalidDataException>();
    }

    /// <summary>Counts bits without output when the destination is absent.</summary>
    /// <returns>The pending assertion.</returns>
    [Test]
    public async Task Measure_Finish_KeepsTheCount() => await Assert.That(MeasureBits()).IsEqualTo(MeasuredFieldBits);

    /// <summary>Rejects a prediction mode that is not defined.</summary>
    /// <param name="token">Cancels the work.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    public async Task Undo_UndefinedPredictionMode_Throws(CancellationToken token)
    {
        const int Edge = 2;
        const int BlockBits = 2;
        var pixels = new uint[Edge * Edge];
        await Assert.That(() => WebpPredictor.Undo(pixels, new(Edge, Edge), [InvalidMode], BlockBits, token)).Throws<InvalidDataException>();
    }

    /// <summary>Maps an index past the palette to transparent black.</summary>
    /// <param name="token">Cancels the work.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    public async Task Undo_IndexPastPalette_IsTransparentBlack(CancellationToken token)
    {
        uint[] pixels = [OutOfRangeIndex, 0];
        WebpColorIndex.Undo(pixels, new(pixels.Length, 1), [Colour], 0, token);
        await Assert.That(pixels[0]).IsEqualTo(0U);
        await Assert.That(pixels[1]).IsEqualTo(Colour);
    }

    /// <summary>Writes one field to a measuring bit writer, finishes it and advances its output.</summary>
    /// <returns>The measured bit count.</returns>
    private static int MeasureBits()
    {
        var bits = new WebpEncodeBits(default);
        bits.Write(1, MeasuredFieldBits);
        bits.Finish();
        default(WebpEncodeOutput).Advance(0);
        return bits.MeasuredBits;
    }

    /// <summary>Wraps a VP8L payload in a RIFF WebP form.</summary>
    /// <param name="payload">The VP8L payload.</param>
    /// <returns>The file.</returns>
    private static byte[] Wrap(byte[] payload)
    {
        var chunk = new byte[HeaderBytes + payload.Length];
        _ = Encoding.ASCII.GetBytes("VP8L", chunk);
        BinaryPrimitives.WriteInt32LittleEndian(chunk.AsSpan(sizeof(uint)), payload.Length);
        payload.CopyTo(chunk, HeaderBytes);
        var file = new byte[HeaderBytes + sizeof(uint) + chunk.Length];
        "RIFF"u8.CopyTo(file);
        BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(sizeof(uint)), file.Length - HeaderBytes);
        "WEBP"u8.CopyTo(file.AsSpan(HeaderBytes));
        chunk.CopyTo(file, HeaderBytes + sizeof(uint));
        return file;
    }
}
