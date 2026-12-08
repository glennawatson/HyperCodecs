// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>Refuses damaged JPEG 2000 file, size, quantization and packet header fields, each with its own small input.</summary>
public sealed class Jpeg2000HeaderRefusalTests
{
    /// <summary>The reserved precision descriptor, which declares more bits than the format allows.</summary>
    private const byte ReservedPrecision = 0x7F;

    /// <summary>The COD wavelet and decomposition count used for quantization checks.</summary>
    private const int Levels = 1;

    /// <summary>Rejects a size marker that stops before the component fields.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ReadSize_SizeMarkerWithoutComponentFields_IsRefused()
    {
        const byte SegmentLength = 4;
        byte[] source = [.. Jpeg2000Image.CodestreamSignature, 0, SegmentLength, 0, 0];

        await Assert.That(() => Jpeg2000Header.ReadSize(source)).Throws<InvalidDataException>().WithMessageContaining("Truncated JPEG 2000 image size marker");
    }

    /// <summary>Rejects a component whose size-marker precision is reserved.</summary>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetPlanarInformation_ReservedPrecisionInSizeMarker_IsRefused(CancellationToken token)
    {
        const int Width = 2;
        var writer = new ArrayBufferWriter<byte>();
        Jpeg2000Encoder.EncodePackedCodestream(new byte[Width], new(new(Width, 1), 1, Jpeg2000SamplePrecision.ByteBits), Jpeg2000EncodingOptions.Default, writer, token);
        var source = writer.WrittenSpan.ToArray();
        source[Jp2PaletteInput.FirstPrecision] = ReservedPrecision;

        await Assert.That(() => Jpeg2000Decoder.GetPlanarInformation(source, new Jpeg2000ComponentPlane[1], token)).Throws<InvalidDataException>().WithMessageContaining("reserved precision");
    }

    /// <summary>Rejects a JP2 file whose first box after the signature is not the File Type box.</summary>
    /// <param name="token">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetSize_FirstBoxIsNotFileType_IsRefused(CancellationToken token)
    {
        var output = new ArrayBufferWriter<byte>();
        output.Write(Jpeg2000Image.Jp2Signature);
        Jp2OpacityInput.WriteBox(output, "free"u8, [0]);
        var source = output.WrittenSpan.ToArray();

        await Assert.That(() => ImageDecoders.GetSize(source, token)).Throws<InvalidDataException>().WithMessageContaining("no File Type box");
    }

    /// <summary>Rejects a packet header codeword whose run of ones is longer than the limit.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ReadUnary_RunPastTheLimit_IsRefused()
    {
        const int Limit = 3;
        await Assert.That(RunIsRefused([byte.MaxValue, 0x7F], Limit)).IsTrue();
        await Assert.That(RunIsRefused([0x70], Limit)).IsFalse();
    }

    /// <summary>Checks which channel layouts the ordinary opaque packing path can handle.</summary>
    /// <param name="components">The codestream component count.</param>
    /// <param name="red">The red channel component.</param>
    /// <param name="blue">The blue channel component.</param>
    /// <param name="expected">Whether the layout is the default one.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(1, 0, 0, true)]
    [Arguments(2, 0, 0, false)]
    [Arguments(3, 0, 2, true)]
    [Arguments(3, 2, 0, false)]
    [Arguments(4, 0, 2, false)]
    public async Task IsDefault_ChannelLayout_MatchesTheOrdinaryPackingPath(int components, byte red, byte blue, bool expected)
    {
        var channels = new Jp2Channels(components, red, 1, blue, 0, false);

        await Assert.That(channels.IsDefault).IsEqualTo(expected);
    }

    /// <summary>Rejects quantization steps whose count does not fit the declared style and decomposition levels.</summary>
    /// <param name="style">The Sqcd style.</param>
    /// <param name="stepBytes">The number of step bytes after Sqcd.</param>
    /// <param name="valid">Whether the marker is accepted.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(1, 2, true)]
    [Arguments(1, 4, false)]
    [Arguments(2, 8, true)]
    [Arguments(2, 6, false)]
    [Arguments(2, 10, false)]
    [Arguments(2, 200, false)]
    public async Task Validate_StepCount_MatchesTheStyle(byte style, int stepBytes, bool valid)
    {
        var data = new byte[1 + stepBytes];
        data[0] = style;
        var coding = default(Jpeg2000HeaderCoding) with { Levels = Levels, Irreversible = true };

        await Assert.That(AcceptsQuantization(data, coding)).IsEqualTo(valid);
    }

    /// <summary>Reads a run of ones and reports whether it was refused as overlong.</summary>
    /// <param name="header">The packet header bytes.</param>
    /// <param name="limit">The longest run allowed.</param>
    /// <returns>Whether the reader refused the run.</returns>
    private static bool RunIsRefused(byte[] header, int limit)
    {
        var bits = new Jpeg2000PacketHeaderBits(header);
        try
        {
            _ = bits.ReadUnary(1, limit);
            return false;
        }
        catch (InvalidDataException)
        {
            return true;
        }
    }

    /// <summary>Validates a quantization marker and reports whether it was accepted.</summary>
    /// <param name="data">The marker payload.</param>
    /// <param name="coding">The wavelet and levels.</param>
    /// <returns>Whether the marker was accepted.</returns>
    private static bool AcceptsQuantization(byte[] data, in Jpeg2000HeaderCoding coding)
    {
        try
        {
            Jpeg2000Quantization.Validate(data, in coding);
            return true;
        }
        catch (InvalidDataException)
        {
            return false;
        }
    }
}
