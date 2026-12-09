// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>Tests the video packets that resynchronisation markers divide a picture into, with hand-made streams.</summary>
public sealed class Mpeg4ResynchronisationTests
{
    /// <summary>The width of a macroblock.</summary>
    private const int MacroblockSide = 16;

    /// <summary>The width of the pictures: two macroblocks.</summary>
    private const int Width = MacroblockSide * 2;

    /// <summary>The height of the pictures.</summary>
    private const int Height = MacroblockSide;

    /// <summary>The zero bits of the marker, and the one that ends it.</summary>
    private const int MarkerBits = 17;

    /// <summary>The bits of the marker of a bidirectional picture, which is one bit longer than that of a predicted one.</summary>
    private const int BidirectionalMarkerBits = 18;

    /// <summary>The zero bits of a marker that is one bit too long.</summary>
    private const int LongMarkerBits = 18;

    /// <summary>The bits of a quantiser.</summary>
    private const int QuantiserBits = 5;

    /// <summary>The quantiser a packet header codes.</summary>
    private const int Quantiser = 9;

    /// <summary>The bits of a motion vector range code.</summary>
    private const int RangeBits = 3;

    /// <summary>The bits of the coding type of a header extension.</summary>
    private const int TypeBits = 2;

    /// <summary>The bits of the intra threshold of a header extension.</summary>
    private const int ThresholdBits = 3;

    /// <summary>The bits of the displacement length code of a warping point.</summary>
    private const int LengthCodeBits = 2;

    /// <summary>The luminance constant coefficient difference the macroblocks code.</summary>
    private const int Difference = 10;

    /// <summary>The number of whole seconds a header extension codes.</summary>
    private const int ExtensionSeconds = 2;

    /// <summary>The sprite usage code of global motion.</summary>
    private const int GlobalMotion = 2;

    /// <summary>The time increment of the anchor picture after the first.</summary>
    private const int LaterIncrement = 2;

    /// <summary>The type code of a forward predicted macroblock of a bidirectional picture.</summary>
    private const int ForwardType = 3;

    /// <summary>The number of pictures the bidirectional test decodes.</summary>
    private const int FramesOfThreePictures = 3;

    /// <summary>A macroblock number that is not in the picture.</summary>
    private const int MissingMacroblock = 3;

    /// <summary>The bits of a macroblock number in a layer of three macroblocks.</summary>
    private const int MissingNumberBits = 2;

    /// <summary>The bits of a macroblock number in a layer of two macroblocks.</summary>
    private const int NumberBits = 1;

    /// <summary>The bits of the filler that ends a header that never finishes.</summary>
    private const int FillerBits = 40;

    /// <summary>Checks that an intra picture of two packets decodes, with and without a header extension.</summary>
    /// <param name="extended">Whether the second packet's header has an extension.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task Decode_IntraPictureInTwoPackets_DecodesBothMacroblocks(bool extended)
    {
        var layer = Layer();
        using var decoder = Mpeg4TestStreams.Decoder(layer);
        var plane = new Mpeg4TestPlane();
        var bits = plane.Begin(layer);
        Intra(bits, layer);
        Marker(bits, MarkerBits, 1, NumberBits, extended, static _ => { });
        Intra(bits, layer);

        var frames = Mpeg4TestStreams.Decode(decoder, Mpeg4TestStreams.Finish(bits));

        await Assert.That(frames.Count).IsEqualTo(1);
        await Assert.That(Mpeg4TestStreams.Luma(frames[0], 0, 0)).IsNotEqualTo(Mpeg4TestStreams.Luma(frames[0], MacroblockSide, 0));
    }

    /// <summary>Checks that a predicted picture of two packets decodes, with and without a header extension.</summary>
    /// <param name="extended">Whether the second packet's header has an extension.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task Decode_PredictedPictureInTwoPackets_DecodesBothMacroblocks(bool extended)
    {
        var layer = Layer();
        using var decoder = Mpeg4TestStreams.Decoder(layer);
        var anchor = Mpeg4TestStreams.Decode(decoder, IntraPicture(layer));
        var plane = new Mpeg4TestPlane { Type = Mpeg4TestPlane.Predicted };
        var bits = plane.Begin(layer);
        Inter(bits, plane);
        Marker(bits, MarkerBits, 1, NumberBits, extended, extension => extension.Write(plane.ForwardCode, RangeBits));
        Inter(bits, plane);

        var frames = Mpeg4TestStreams.Decode(decoder, Mpeg4TestStreams.Finish(bits), 1);

        await Assert.That(frames.Count).IsEqualTo(1);
        await Assert.That(Mpeg4TestStreams.Luma(frames[0], 0, 0)).IsEqualTo(Mpeg4TestStreams.Luma(anchor[0], 0, 0));
    }

    /// <summary>Checks that the header extension of a global motion picture carries the warping points again.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_GlobalMotionPictureWithAnExtension_ReadsTheWarpingPoints()
    {
        var layer = Layer() with { SpriteUsage = GlobalMotion, WarpPoints = 1 };
        using var decoder = Mpeg4TestStreams.Decoder(layer);
        _ = Mpeg4TestStreams.Decode(decoder, IntraPicture(layer));
        var plane = new Mpeg4TestPlane { Type = Mpeg4TestPlane.Sprite, Warp = Warp() };
        var bits = plane.Begin(layer);
        GlobalInter(bits, plane);
        Marker(
            bits,
            MarkerBits,
            1,
            NumberBits,
            true,
            extension =>
            {
                extension.Append(Warp());
                extension.Write(plane.ForwardCode, RangeBits);
            });
        GlobalInter(bits, plane);

        var frames = Mpeg4TestStreams.Decode(decoder, Mpeg4TestStreams.Finish(bits), 1);

        await Assert.That(frames.Count).IsEqualTo(1);
    }

    /// <summary>Checks that the header extension of a bidirectional picture repeats both range codes.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_BidirectionalPictureWithAnExtension_DecodesBothMacroblocks()
    {
        var layer = Layer() with { ControlParameters = true, LowDelay = false };
        using var decoder = Mpeg4TestStreams.Decoder(layer);
        var frames = Mpeg4TestStreams.Decode(decoder, IntraPicture(layer));
        var later = new Mpeg4TestPlane { TimeIncrement = LaterIncrement };
        var laterBits = later.Begin(layer);
        Intra(laterBits, layer);
        Marker(laterBits, MarkerBits, 1, NumberBits, false, static _ => { });
        Intra(laterBits, layer);
        frames.AddRange(Mpeg4TestStreams.Decode(decoder, Mpeg4TestStreams.Finish(laterBits), 1));
        var plane = new Mpeg4TestPlane { Type = Mpeg4TestPlane.Bidirectional, TimeIncrement = 1 };
        var bits = plane.Begin(layer);
        Forward(bits, plane);
        Marker(
            bits,
            BidirectionalMarkerBits,
            1,
            NumberBits,
            true,
            extension =>
            {
                extension.Write(plane.ForwardCode, RangeBits);
                extension.Write(plane.BackwardCode, RangeBits);
            });
        Forward(bits, plane);

        frames.AddRange(Mpeg4TestStreams.Decode(decoder, Mpeg4TestStreams.Finish(bits), LaterIncrement));
        decoder.Flush(frames, CancellationToken.None);

        await Assert.That(frames.Count).IsEqualTo(FramesOfThreePictures);
    }

    /// <summary>Checks that a marker that is too long, or that names a macroblock outside the picture, is refused.</summary>
    /// <param name="zeros">The bits of the marker.</param>
    /// <param name="number">The macroblock number the marker names.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(LongMarkerBits, 1)]
    [Arguments(MarkerBits, 0)]
    [Arguments(MarkerBits, MissingMacroblock)]
    public async Task Decode_InvalidMarker_ThrowsInvalidData(int zeros, int number)
    {
        var layer = Layer() with { Width = MacroblockSide * MissingMacroblock };
        using var decoder = Mpeg4TestStreams.Decoder(layer);
        var bits = new Mpeg4TestPlane().Begin(layer);
        Intra(bits, layer);
        Marker(bits, zeros, number, MissingNumberBits, false, static _ => { });
        Intra(bits, layer);
        var data = Mpeg4TestStreams.Finish(bits);

        await Assert.That(() => Mpeg4TestStreams.Decode(decoder, data)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that a header extension that never ends is refused as truncated.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_ExtensionThatNeverEnds_ThrowsInvalidData()
    {
        var layer = Layer();
        using var decoder = Mpeg4TestStreams.Decoder(layer);
        var bits = new Mpeg4TestPlane().Begin(layer);
        Intra(bits, layer);
        Marker(bits, MarkerBits, 1, NumberBits, true, static extension => extension.Write(-1, FillerBits));
        var data = Mpeg4TestStreams.Finish(bits);

        await Assert.That(() => Mpeg4TestStreams.Decode(decoder, data)).Throws<InvalidDataException>();
    }

    /// <summary>Makes a layer of two macroblocks side by side.</summary>
    /// <returns>The layer.</returns>
    private static Mpeg4TestLayer Layer() => new() { Width = Width, Height = Height };

    /// <summary>Makes the warping points of a sprite picture with one point: no displacement.</summary>
    /// <returns>The bits.</returns>
    private static Mpeg4TestBits Warp()
    {
        var warp = new Mpeg4TestBits();
        warp.Write(0, LengthCodeBits);
        warp.Marker();
        warp.Write(0, LengthCodeBits);
        warp.Marker();
        return warp;
    }

    /// <summary>Writes an intra macroblock of flat blocks.</summary>
    /// <param name="bits">The writer.</param>
    /// <param name="layer">The layer.</param>
    private static void Intra(Mpeg4TestBits bits, Mpeg4TestLayer layer)
    {
        var blocks = Enumerable.Repeat(Mpeg4TestBlock.Flat(Difference), Mpeg4TestMacroblocks.BlockCount).ToArray();
        Mpeg4TestMacroblocks.Intra(bits, new Mpeg4TestIntra { Blocks = blocks }, layer, true);
    }

    /// <summary>Writes an inter macroblock of a global motion picture that has its own zero vector.</summary>
    /// <param name="bits">The writer.</param>
    /// <param name="plane">The plane, which gives the range code of the vector.</param>
    private static void GlobalInter(Mpeg4TestBits bits, Mpeg4TestPlane plane)
    {
        Mpeg4TestMacroblocks.PredictedType(bits, 0, 0);
        bits.Flag(false);
        Mpeg4TestMacroblocks.InterLumaPattern(bits, 0);
        Mpeg4TestMacroblocks.Motion(bits, 0, plane.ForwardCode);
        Mpeg4TestMacroblocks.Motion(bits, 0, plane.ForwardCode);
    }

    /// <summary>Writes a forward predicted macroblock of a bidirectional picture with a zero vector and no coefficients.</summary>
    /// <param name="bits">The writer.</param>
    /// <param name="plane">The plane, which gives the range code of the vector.</param>
    private static void Forward(Mpeg4TestBits bits, Mpeg4TestPlane plane)
    {
        Mpeg4TestMacroblocks.BidirectionalType(bits, ForwardType, null);
        Mpeg4TestMacroblocks.Motion(bits, 0, plane.ForwardCode);
        Mpeg4TestMacroblocks.Motion(bits, 0, plane.ForwardCode);
    }

    /// <summary>Writes an inter macroblock with no vector and no coefficients.</summary>
    /// <param name="bits">The writer.</param>
    /// <param name="plane">The plane, which gives the range code of the vector.</param>
    private static void Inter(Mpeg4TestBits bits, Mpeg4TestPlane plane)
    {
        Mpeg4TestMacroblocks.PredictedType(bits, 0, 0);
        Mpeg4TestMacroblocks.InterLumaPattern(bits, 0);
        Mpeg4TestMacroblocks.Motion(bits, 0, plane.ForwardCode);
        Mpeg4TestMacroblocks.Motion(bits, 0, plane.ForwardCode);
    }

    /// <summary>Writes the stuffing, the resynchronisation marker and the packet header.</summary>
    /// <param name="bits">The writer.</param>
    /// <param name="markerBits">The bits of the marker, the last of which is the one that ends it.</param>
    /// <param name="number">The macroblock the packet starts at.</param>
    /// <param name="numberBits">The bits of the macroblock number.</param>
    /// <param name="extended">Whether the header has an extension.</param>
    /// <param name="finishExtension">Writes what the extension holds after the picture type and threshold.</param>
    private static void Marker(Mpeg4TestBits bits, int markerBits, int number, int numberBits, bool extended, Action<Mpeg4TestBits> finishExtension)
    {
        bits.Stuff();
        bits.Write(1, markerBits);
        bits.Write(number, numberBits);
        bits.Write(Quantiser, QuantiserBits);
        bits.Flag(extended);
        if (!extended)
        {
            return;
        }

        for (var second = 0; second < ExtensionSeconds; second++)
        {
            bits.Flag(true);
        }

        bits.Flag(false);
        bits.Marker();
        bits.Write(0, new Mpeg4TestLayer().TimeIncrementBits);
        bits.Marker();
        bits.Write(0, TypeBits);
        bits.Write(0, ThresholdBits);
        finishExtension(bits);
    }

    /// <summary>Makes an intra picture of two flat macroblocks in one packet.</summary>
    /// <param name="layer">The layer.</param>
    /// <returns>The picture.</returns>
    private static byte[] IntraPicture(Mpeg4TestLayer layer)
    {
        var bits = new Mpeg4TestPlane().Begin(layer);
        Intra(bits, layer);
        Marker(bits, MarkerBits, 1, NumberBits, false, static _ => { });
        Intra(bits, layer);
        return Mpeg4TestStreams.Finish(bits);
    }
}
