// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using HyperCodecs.Bits;
using HyperCodecs.Video.H263;

namespace HyperCodecs.Tests;

/// <summary>Checks H.263 Annex J filtering and retention of the filtered reference.</summary>
public sealed class H263DeblockingTests
{
    /// <summary>The length of one luma macroblock edge.</summary>
    private const int Height = H263Format.MacroblockSide;

    /// <summary>The width of two complete luma macroblocks.</summary>
    private const int Width = Height + Height;

    /// <summary>The luma quantizer for the flat pictures.</summary>
    private const int Quantizer = 15;

    /// <summary>Shows that the Annex J filter crosses an Annex K slice edge without Annex R.</summary>
    /// <param name="separateSlices">Whether the two macroblocks occupy different slices.</param>
    /// <param name="cancellationToken">Cancels encoding or decoding.</param>
    /// <returns>The four independently calculated Annex J sample checks.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task Decode_IntraEdge_FiltersAcrossAdjacentMacroblocks(bool separateSlices, CancellationToken cancellationToken)
    {
        const int FirstChangedSample = 14;
        const int ChangedSamples = 4;
        byte[] expected = [97, 99, 101, 103];
        var frame = MakePicture();
        var options = new H263EncoderOptions(H263MotionMode.ExtendedBounded, default, default, false, H263IntraPrediction.Disabled)
        {
            UseDeblockingFilter = true,
            Slices = separateSlices ? new(1, 0, false) : default,
        };
        var encoder = H263Encoder.Create(Width, Height, Quantizer, options);
        var output = new ArrayBufferWriter<byte>();
        _ = encoder.Encode(frame, false, output, cancellationToken);
        using var decoder = CreateDecoder();
        var decoded = Decode(decoder, output.WrittenSpan, cancellationToken);
        await Assert.That(decoded.Y.AsSpan(FirstChangedSample, ChangedSamples).SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Checks that an exact copy of the filtered picture can be encoded entirely as skips.</summary>
    /// <param name="cancellationToken">Cancels encoding or decoding the dependent picture.</param>
    /// <returns>The predicted picture, skip syntax, and reference checks.</returns>
    [Test]
    public async Task Encode_InputMatchesFilteredReference_UsesOnlySkipFlags(CancellationToken cancellationToken)
    {
        var options = new H263EncoderOptions(H263MotionMode.ExtendedBounded, default, default, false, H263IntraPrediction.Disabled) { UseDeblockingFilter = true };
        var encoder = H263Encoder.Create(Width, Height, Quantizer, options);
        var output = new ArrayBufferWriter<byte>();
        _ = encoder.Encode(MakePicture(), false, output, cancellationToken);
        using var decoder = CreateDecoder();
        var filtered = Decode(decoder, output.WrittenSpan, cancellationToken);
        output.ResetWrittenCount();
        var isIntra = encoder.Encode(filtered, false, output, cancellationToken);
        var reader = new MostSignificantBitReader(output.WrittenSpan);
        var header = H263PictureHeader.Read(ref reader, default, cancellationToken);
        var firstSkipped = reader.ReadBit();
        var secondSkipped = reader.ReadBit();
        H263PictureHeader.VerifyEnd(ref reader, true, cancellationToken);
        var predicted = Decode(decoder, output.WrittenSpan, cancellationToken);
        await Assert.That(isIntra).IsFalse();
        await Assert.That(header.Motion.UsesDeblockingFilter).IsTrue();
        await Assert.That(firstSkipped).IsTrue();
        await Assert.That(secondSkipped).IsTrue();
        await Assert.That(predicted.Y.AsSpan().SequenceEqual(filtered.Y)).IsTrue();
        await Assert.That(predicted.U.AsSpan().SequenceEqual(filtered.U)).IsTrue();
        await Assert.That(predicted.V.AsSpan().SequenceEqual(filtered.V)).IsTrue();
    }

    /// <summary>Builds two flat macroblocks separated by a gentle luma and chroma step.</summary>
    /// <returns>The two-block source frame.</returns>
    private static VideoFrame MakePicture()
    {
        var frame = new VideoFrame(Width, Height, 0);
        FillPlane(frame.Y, frame.Width);
        FillPlane(frame.U, frame.ChromaWidth);
        FillPlane(frame.V, frame.ChromaWidth);
        return frame;
    }

    /// <summary>Fills the two macroblocks with constant samples on opposite sides of their edge.</summary>
    /// <param name="plane">The picture plane to fill.</param>
    /// <param name="stride">The samples per row.</param>
    private static void FillPlane(Span<byte> plane, int stride)
    {
        const byte Dark = 96;
        const byte Light = 104;
        const int BlocksAcross = 2;
        var middle = stride / BlocksAcross;
        for (var offset = 0; offset < plane.Length; offset += stride)
        {
            var row = plane.Slice(offset, stride);
            row[..middle].Fill(Dark);
            row[middle..].Fill(Light);
        }
    }

    /// <summary>Creates the decoder through the public video dispatch.</summary>
    /// <returns>The decoder for the test picture.</returns>
    private static H263Decoder CreateDecoder() => (H263Decoder)Required.Value(VideoDecoders.Create(new(0, MediaTrackKind.Video, MediaCodec.H263, 0, 0, 0, Width, Height, default)));

    /// <summary>Decodes one packet without recycling the displayed picture.</summary>
    /// <param name="decoder">The decoder and its retained reference.</param>
    /// <param name="bytes">The encoded picture payload.</param>
    /// <param name="cancellationToken">Cancels decoding the picture.</param>
    /// <returns>The displayed frame.</returns>
    private static VideoFrame Decode(H263Decoder decoder, ReadOnlySpan<byte> bytes, CancellationToken cancellationToken)
    {
        var packet = new MediaPacket();
        bytes.CopyTo(packet.Begin(0, bytes.Length, 0, 1, false));
        List<VideoFrame> pictures = [];
        decoder.Decode(packet, pictures, cancellationToken);
        return pictures[0];
    }
}
