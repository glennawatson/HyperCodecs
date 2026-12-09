// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Bits;

namespace HyperCodecs.Tests;

/// <summary>Checks Sorenson Spark decoding, the H.263 variant Flash Video carries, against hand-built packets and FFmpeg-encoded files.</summary>
public sealed class SorensonSparkDecodingTests
{
    /// <summary>The side of a one-macroblock test picture.</summary>
    private const int Side = 16;

    /// <summary>A quantizer within the 5-bit range.</summary>
    private const int Quantizer = 4;

    /// <summary>The intra constant byte, and so the sample value, of the reference picture's luma.</summary>
    private const byte DarkLuma = 64;

    /// <summary>A second luma sample value.</summary>
    private const byte LightLuma = 200;

    /// <summary>The sample value of an intra chroma constant of 255.</summary>
    private const byte MiddleSample = 128;

    /// <summary>Checks that every picture of an FFmpeg-encoded Flash Video file matches its recorded hash.</summary>
    /// <param name="name">The fixture name, without its extension.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("flv-sorenson-qcif-aac")]
    [Arguments("flv-sorenson-odd-pcm")]
    [Arguments("flv-sorenson-escapes")]
    [Arguments("h264-b-cabac-default")]
    public Task Pictures_MatchTheReferenceSampleForSample(string name) => VideoFixtures.AssertPicturesMatchAsync(name, ".flv");

    /// <summary>Checks that constant intra blocks reconstruct to their constants in both versions.</summary>
    /// <param name="version">The format version.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    public async Task Decode_ConstantIntraPicture_FillsPlanes(int version)
    {
        using var decoder = CreateDecoder(Side, Side);
        var frame = Decode(decoder, IntraPicture(version, Side, Side, DarkLuma));
        await Assert.That(IsFilled(frame.Y, DarkLuma)).IsTrue();
        await Assert.That(IsFilled(frame.U, MiddleSample)).IsTrue();
        await Assert.That(IsFilled(frame.V, MiddleSample)).IsTrue();
        decoder.Recycle(frame);
    }

    /// <summary>Checks that the version 0 escape and both version 1 escapes carry the same level to the same picture.</summary>
    /// <param name="level">The escaped level, which fits all three layouts.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(5)]
    [Arguments(-63)]
    [Arguments(63)]
    public async Task Decode_EscapeLayouts_GiveTheSamePicture(int level)
    {
        var standard = DecodeEscaped(0, SorensonSparkEscape.Standard, level);
        var shortForm = DecodeEscaped(1, SorensonSparkEscape.Short, level);
        var longForm = DecodeEscaped(1, SorensonSparkEscape.Long, level);
        await Assert.That(shortForm.SequenceEqual(standard)).IsTrue();
        await Assert.That(longForm.SequenceEqual(standard)).IsTrue();
        await Assert.That(standard.Distinct().Count()).IsGreaterThan(1);
    }

    /// <summary>Checks that a long escape reaches levels beyond the 8-bit escape.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_LongEscapeBeyondEightBits_ChangesThePicture()
    {
        const int Level = 600;
        var small = DecodeEscaped(1, SorensonSparkEscape.Long, 1);
        var large = DecodeEscaped(1, SorensonSparkEscape.Long, Level);
        await Assert.That(large.SequenceEqual(small)).IsFalse();
    }

    /// <summary>Checks that the most negative level of each version 1 escape width is rejected, as the specification forbids it.</summary>
    /// <param name="escape">The escape layout.</param>
    /// <param name="level">The forbidden level.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(SorensonSparkEscape.Short, -64)]
    [Arguments(SorensonSparkEscape.Long, -1_024)]
    public async Task Decode_ForbiddenEscapeLevel_ThrowsInvalidData(SorensonSparkEscape escape, int level) =>
        await Assert.That(() => DecodeEscaped(1, escape, level)).Throws<InvalidDataException>();

    /// <summary>Checks that four vectors move each luma block separately, copying the reference's top-left block into all four.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_FourVectorMacroblock_MovesEachBlock()
    {
        const int Left = -16;
        const int Up = -16;
        using var decoder = CreateDecoder(Side, Side);
        decoder.Recycle(Decode(decoder, QuadrantPicture()));

        // The differences are from the Annex F predictors: zero, zero, zero and zero at the picture's top-left corner.
        var buffer = new byte[SorensonSparkPackets.PacketBytes];
        var writer = new MostSignificantBitWriter(buffer);
        SorensonSparkPackets.WriteHeader(ref writer, new(1, SorensonSparkPackets.ByteSizeCode, Side, Side, SorensonSparkPackets.InterType, Quantizer, 0));
        SorensonSparkPackets.WriteFourVectors(ref writer, [0, 0, Left, 0, 0, Up, Left, Up]);
        var frame = Decode(decoder, buffer.AsSpan(0, writer.Complete()));
        await Assert.That(IsFilled(frame.Y, DarkLuma)).IsTrue();
    }

    /// <summary>Checks that a disposable picture is shown but never becomes the reference.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_DisposablePicture_IsNotTheNextReference()
    {
        using var decoder = CreateDecoder(Side, Side);
        decoder.Recycle(Decode(decoder, IntraPicture(1, Side, Side, DarkLuma)));
        var disposable = Decode(decoder, PredictedIntraPicture(SorensonSparkPackets.DisposableType, LightLuma));
        await Assert.That(IsFilled(disposable.Y, LightLuma)).IsTrue();
        var following = Decode(decoder, SkippedPicture(Side, Side, SorensonSparkPackets.InterType));
        await Assert.That(IsFilled(following.Y, DarkLuma)).IsTrue();
        var replaced = Decode(decoder, PredictedIntraPicture(SorensonSparkPackets.InterType, LightLuma));
        await Assert.That(IsFilled(replaced.Y, LightLuma)).IsTrue();
        var afterReplacement = Decode(decoder, SkippedPicture(Side, Side, SorensonSparkPackets.InterType));
        await Assert.That(IsFilled(afterReplacement.Y, LightLuma)).IsTrue();
    }

    /// <summary>Checks that a disposable picture with a partial macroblock returns its private reconstruction surface and crops its output.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_CroppedDisposablePicture_KeepsTheReference()
    {
        const int Width = 12;
        const int Height = 10;
        using var decoder = CreateDecoder(Width, Height);
        decoder.Recycle(Decode(decoder, IntraPicture(1, Width, Height, DarkLuma)));
        var disposable = Decode(decoder, SkippedPicture(Width, Height, SorensonSparkPackets.DisposableType));
        await Assert.That(disposable.Width).IsEqualTo(Width);
        await Assert.That(disposable.Height).IsEqualTo(Height);
        await Assert.That(disposable.Y.Length).IsEqualTo(Width * Height);
        var following = Decode(decoder, SkippedPicture(Width, Height, SorensonSparkPackets.InterType));
        await Assert.That(IsFilled(following.Y, DarkLuma)).IsTrue();
    }

    /// <summary>Checks pictures wider than H.263's 2048 samples, whose vector rows come from the pool rather than the stack.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_PictureWiderThanH263Allows_UsesEveryColumn()
    {
        const int Width = 2_064;
        using var decoder = CreateDecoder(Width, Side);
        var intra = Decode(decoder, IntraPicture(1, Width, Side, DarkLuma));
        await Assert.That(IsFilled(intra.Y, DarkLuma)).IsTrue();
        decoder.Recycle(intra);
        var skipped = Decode(decoder, SkippedPicture(Width, Side, SorensonSparkPackets.InterType));
        await Assert.That(IsFilled(skipped.Y, DarkLuma)).IsTrue();
    }

    /// <summary>Checks that bytes after the last macroblock are ignored, as Flash Video packets often carry them.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_PaddingAfterLastMacroblock_IsIgnored()
    {
        var bytes = IntraPicture(0, Side, Side, DarkLuma);
        var padded = new byte[bytes.Length + Side];
        bytes.CopyTo(padded, 0);
        padded.AsSpan(bytes.Length).Fill(byte.MaxValue);
        using var decoder = CreateDecoder(Side, Side);
        var frame = Decode(decoder, padded);
        await Assert.That(IsFilled(frame.Y, DarkLuma)).IsTrue();
    }

    /// <summary>Checks that a picture cut off inside its macroblocks is rejected.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_TruncatedMacroblock_ThrowsInvalidData()
    {
        const int CutBytes = 3;
        var bytes = IntraPicture(0, Side, Side, DarkLuma);
        using var decoder = CreateDecoder(Side, Side);
        await Assert.That(() => Decode(decoder, bytes.AsSpan(0, bytes.Length - CutBytes))).Throws<InvalidDataException>();
    }

    /// <summary>Checks that a picture cut off by a few bytes is rejected.</summary>
    /// <param name="cutBytes">The bytes to cut off the end.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(1)]
    [Arguments(2)]
    public async Task Decode_PictureCutAtTheEnd_ThrowsInvalidData(int cutBytes)
    {
        var bytes = IntraPicture(0, Side, Side, DarkLuma);
        using var decoder = CreateDecoder(Side, Side);
        await Assert.That(() => Decode(decoder, bytes.AsSpan(0, bytes.Length - cutBytes))).Throws<InvalidDataException>();
    }

    /// <summary>Checks that a predicted picture with no decoded reference is rejected.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_PredictedPictureWithoutReference_ThrowsInvalidData()
    {
        using var decoder = CreateDecoder(Side, Side);
        await Assert.That(() => Decode(decoder, SkippedPicture(Side, Side, SorensonSparkPackets.InterType))).Throws<InvalidDataException>();
    }

    /// <summary>Checks the track sizes the decoder accepts and the reorder depth it reports.</summary>
    /// <param name="width">The track width.</param>
    /// <param name="height">The track height.</param>
    /// <param name="supported">Whether a decoder is made.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(162, 98, true)]
    [Arguments(0, 98, false)]
    [Arguments(70_000, 16, false)]
    public async Task Create_TrackSize_DecidesSupport(int width, int height, bool supported)
    {
        var track = new MediaTrack(0, MediaTrackKind.Video, MediaCodec.SorensonSpark, 0, 0, 0, width, height, default);
        using var decoder = VideoDecoders.Create(track);
        await Assert.That(decoder is not null).IsEqualTo(supported);
        await Assert.That(VideoDecoders.ReorderDepth(track)).IsEqualTo(supported ? 0 : -1);
    }

    /// <summary>Checks that recycled frames of odd Sorenson sizes are taken back and others are not.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Recycle_OddSizedFrame_IsReused()
    {
        const int Width = 13;
        const int Height = 7;
        using var decoder = CreateDecoder(Width, Height);
        var first = Decode(decoder, IntraPicture(1, Width, Height, DarkLuma));
        decoder.Recycle(first);
        decoder.Recycle(new(0, 0, 0));
        var second = Decode(decoder, IntraPicture(1, Width, Height, LightLuma));
        await Assert.That(ReferenceEquals(first, second)).IsTrue();
    }

    /// <summary>Makes a Sorenson Spark decoder through the public factory.</summary>
    /// <param name="width">The track width.</param>
    /// <param name="height">The track height.</param>
    /// <returns>The decoder.</returns>
    /// <exception cref="InvalidOperationException">The factory made no decoder for the size.</exception>
    private static VideoDecoder CreateDecoder(int width, int height) =>
        VideoDecoders.Create(new(0, MediaTrackKind.Video, MediaCodec.SorensonSpark, 0, 0, 0, width, height, default))
        ?? throw new InvalidOperationException("No Sorenson Spark decoder.");

    /// <summary>Decodes one packet.</summary>
    /// <param name="decoder">The decoder.</param>
    /// <param name="bytes">The packet.</param>
    /// <returns>The picture.</returns>
    private static VideoFrame Decode(VideoDecoder decoder, ReadOnlySpan<byte> bytes)
    {
        List<VideoFrame> output = [];
        decoder.Decode(SorensonSparkPackets.ToPacket(bytes), output);
        return output.Single();
    }

    /// <summary>Decodes a one-macroblock intra picture whose first luma block has an escaped coefficient.</summary>
    /// <param name="version">The format version.</param>
    /// <param name="escape">The escape layout.</param>
    /// <param name="level">The level.</param>
    /// <returns>The luma samples.</returns>
    private static byte[] DecodeEscaped(int version, SorensonSparkEscape escape, int level)
    {
        var buffer = new byte[SorensonSparkPackets.PacketBytes];
        var writer = new MostSignificantBitWriter(buffer);
        SorensonSparkPackets.WriteHeader(ref writer, new(version, SorensonSparkPackets.ByteSizeCode, Side, Side, SorensonSparkPackets.IntraType, Quantizer, 0));
        SorensonSparkPackets.WriteEscapedIntra(ref writer, escape, level);
        using var decoder = CreateDecoder(Side, Side);
        return Decode(decoder, buffer.AsSpan(0, writer.Complete())).Y.ToArray();
    }

    /// <summary>Writes an intra picture of constant macroblocks.</summary>
    /// <param name="version">The format version.</param>
    /// <param name="width">The width.</param>
    /// <param name="height">The height.</param>
    /// <param name="luma">The luma constant.</param>
    /// <returns>The packet bytes.</returns>
    private static byte[] IntraPicture(int version, int width, int height, byte luma)
    {
        var buffer = new byte[SorensonSparkPackets.PacketBytes];
        var writer = new MostSignificantBitWriter(buffer);
        SorensonSparkPackets.WriteHeader(ref writer, new(version, SorensonSparkPackets.WordSizeCode, width, height, SorensonSparkPackets.IntraType, Quantizer, 0));
        for (var macroblock = 0; macroblock < Macroblocks(width, height); macroblock++)
        {
            SorensonSparkPackets.WriteConstantIntra(ref writer, luma, SorensonSparkPackets.MiddleConstant);
        }

        return buffer.AsSpan(0, writer.Complete()).ToArray();
    }

    /// <summary>Writes a one-macroblock predicted picture whose macroblock is intra coded.</summary>
    /// <param name="pictureType">The inter or disposable picture type.</param>
    /// <param name="luma">The luma constant.</param>
    /// <returns>The packet bytes.</returns>
    private static byte[] PredictedIntraPicture(int pictureType, byte luma)
    {
        var buffer = new byte[SorensonSparkPackets.PacketBytes];
        var writer = new MostSignificantBitWriter(buffer);
        SorensonSparkPackets.WriteHeader(ref writer, new(1, SorensonSparkPackets.ByteSizeCode, Side, Side, pictureType, Quantizer, 0));
        SorensonSparkPackets.WritePredictedIntra(ref writer, luma, SorensonSparkPackets.MiddleConstant);
        return buffer.AsSpan(0, writer.Complete()).ToArray();
    }

    /// <summary>Writes a predicted picture whose macroblocks are all skipped.</summary>
    /// <param name="width">The width.</param>
    /// <param name="height">The height.</param>
    /// <param name="pictureType">The inter or disposable picture type.</param>
    /// <returns>The packet bytes.</returns>
    private static byte[] SkippedPicture(int width, int height, int pictureType)
    {
        var buffer = new byte[SorensonSparkPackets.PacketBytes];
        var writer = new MostSignificantBitWriter(buffer);
        SorensonSparkPackets.WriteHeader(ref writer, new(1, SorensonSparkPackets.WordSizeCode, width, height, pictureType, Quantizer, 0));
        for (var macroblock = 0; macroblock < Macroblocks(width, height); macroblock++)
        {
            SorensonSparkPackets.WriteSkipped(ref writer);
        }

        return buffer.AsSpan(0, writer.Complete()).ToArray();
    }

    /// <summary>Writes an intra picture whose top-left luma block is dark and whose other luma blocks are light.</summary>
    /// <returns>The packet bytes.</returns>
    private static byte[] QuadrantPicture()
    {
        const int ByteBits = 8;
        const int Blocks = 6;
        const int LumaBlocks = 4;
        var buffer = new byte[SorensonSparkPackets.PacketBytes];
        var writer = new MostSignificantBitWriter(buffer);
        SorensonSparkPackets.WriteHeader(ref writer, new(1, SorensonSparkPackets.ByteSizeCode, Side, Side, SorensonSparkPackets.IntraType, Quantizer, 0));
        writer.Write(Video.H263.H263PictureCodes.IntraBlockCodes[0], Video.H263.H263PictureCodes.IntraBlockLengths[0]);
        writer.Write(Video.H263.H263PictureCodes.LumaPatternCodes[0], Video.H263.H263PictureCodes.LumaPatternLengths[0]);
        for (var block = 0; block < Blocks; block++)
        {
            var constant = block switch
            {
                0 => DarkLuma,
                < LumaBlocks => LightLuma,
                _ => SorensonSparkPackets.MiddleConstant,
            };
            writer.Write(constant, ByteBits);
        }

        return buffer.AsSpan(0, writer.Complete()).ToArray();
    }

    /// <summary>Checks whether every sample of a plane has one value.</summary>
    /// <param name="plane">The plane.</param>
    /// <param name="value">The value.</param>
    /// <returns>Whether no sample differs.</returns>
    private static bool IsFilled(byte[] plane, byte value) => plane.AsSpan().IndexOfAnyExcept(value) < 0;

    /// <summary>Counts the macroblocks covering a picture.</summary>
    /// <param name="width">The width.</param>
    /// <param name="height">The height.</param>
    /// <returns>The macroblock count.</returns>
    private static int Macroblocks(int width, int height) => ((width + Side - 1) / Side) * ((height + Side - 1) / Side);
}
