// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Video.H263;

namespace HyperCodecs.Tests;

/// <summary>Tests the decoding of video packets that split their macroblock data into partitions, with hand-made streams.</summary>
public sealed class Mpeg4PartitionTests
{
    /// <summary>The bits of the marker that ends the first partition of an intra picture.</summary>
    private const int ConstantMarkerBits = 19;

    /// <summary>The marker that ends the first partition of an intra picture.</summary>
    private const int ConstantMarker = 0x6B001;

    /// <summary>The bits of the marker that ends the first partition of a predicted picture.</summary>
    private const int MotionMarkerBits = 17;

    /// <summary>The marker that ends the first partition of a predicted picture.</summary>
    private const int MotionMarker = 0x1F001;

    /// <summary>The macroblock type symbol that stuffs an intra picture's first partition.</summary>
    private const int IntraStuffing = 8;

    /// <summary>The macroblock type symbol that stuffs a predicted picture's first partition.</summary>
    private const int PredictedStuffing = 20;

    /// <summary>The luminance constant coefficient difference the pictures code.</summary>
    private const int Difference = 10;

    /// <summary>The luminance sample of the first block, which has its constant coefficient and one escaped coefficient.</summary>
    private const int CodedSample = 152;

    /// <summary>The width of a macroblock.</summary>
    private const int MacroblockSide = 16;

    /// <summary>The width of a block.</summary>
    private const int BlockSide = 8;

    /// <summary>The coded flags of the luminance blocks with only the first block coded.</summary>
    private const int FirstBlockOnly = 8;

    /// <summary>The group of the predicted macroblock types that have a quantiser change.</summary>
    private const int QuantiserGroup = 1;

    /// <summary>The group of the predicted macroblock types with four vectors.</summary>
    private const int FourVectorGroup = 2;

    /// <summary>The group of the predicted macroblock types that are intra coded.</summary>
    private const int IntraGroup = 3;

    /// <summary>The group of the predicted macroblock types that are intra coded and have a quantiser change.</summary>
    private const int IntraQuantiserGroup = 4;

    /// <summary>The coordinates of a vector.</summary>
    private const int Coordinates = 2;

    /// <summary>The number of macroblock type symbols in a group.</summary>
    private const int GroupSize = 4;

    /// <summary>The number of macroblocks in the wide pictures.</summary>
    private const int WideMacroblocks = 3;

    /// <summary>The bits of an undefined type code.</summary>
    private const int UndefinedBits = 12;

    /// <summary>The bits of a quantiser change.</summary>
    private const int QuantiserChangeBits = 2;

    /// <summary>The quantiser change code the pictures code.</summary>
    private const int QuantiserChange = 3;

    /// <summary>The first intra macroblock type symbol that has a quantiser change.</summary>
    private const int IntraQuantiserType = 4;

    /// <summary>The number of macroblock columns of the pictures with two rows.</summary>
    private const int TwoByTwo = 2;

    /// <summary>The sprite usage code of global motion.</summary>
    private const int GlobalMotion = 2;

    /// <summary>Checks that an intra picture with reversible codes decodes its constants and its escaped coefficients.</summary>
    /// <param name="reversible">Whether the layer uses reversible codes.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task Decode_PartitionedIntraPicture_GivesTheConstants(bool reversible)
    {
        var layer = Layer(1, 1, reversible);
        using var decoder = Mpeg4TestStreams.Decoder(layer);

        var frames = Mpeg4TestStreams.Decode(decoder, IntraPicture(layer, reversible, false, false));

        await Assert.That(frames.Count).IsEqualTo(1);
        await Assert.That(Mpeg4TestStreams.Luma(frames[0], 0, 0)).IsEqualTo((byte)CodedSample);
    }

    /// <summary>Checks that stuffing codes in the first partition are skipped and that quantiser changes are read.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_StuffingAndQuantiserChangeInTheFirstPartition_AreRead()
    {
        var layer = Layer(WideMacroblocks, 1, true);
        using var decoder = Mpeg4TestStreams.Decoder(layer);

        var frames = Mpeg4TestStreams.Decode(decoder, IntraPicture(layer, true, true, true));

        await Assert.That(frames.Count).IsEqualTo(1);
        await Assert.That(Mpeg4TestStreams.Luma(frames[0], 0, 0)).IsNotEqualTo((byte)0);
    }

    /// <summary>Checks that a predicted picture with skipped, inter, four vector and intra macroblocks decodes.</summary>
    /// <param name="reversible">Whether the layer uses reversible codes.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task Decode_PartitionedPredictedPicture_GivesFramesForEveryMacroblockKind(bool reversible)
    {
        const int Columns = 4;
        var layer = Layer(Columns, 1, reversible);
        using var decoder = Mpeg4TestStreams.Decoder(layer);
        var anchor = Mpeg4TestStreams.Decode(decoder, IntraPicture(layer, reversible, false, false));

        var frames = Mpeg4TestStreams.Decode(decoder, PredictedPicture(layer, reversible), 1);

        await Assert.That(anchor.Count).IsEqualTo(1);
        await Assert.That(frames.Count).IsEqualTo(1);
        await Assert.That(Mpeg4TestStreams.Luma(frames[0], 0, 0)).IsEqualTo(Mpeg4TestStreams.Luma(anchor[0], 0, 0));
        await Assert.That(Mpeg4TestStreams.Luma(frames[0], BlockSide, BlockSide)).IsEqualTo(Mpeg4TestStreams.Luma(anchor[0], BlockSide, BlockSide));
    }

    /// <summary>Checks that a packet that spans two rows with stuffing and quantiser changes decodes.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_PartitionedPacketOverTwoRows_ReadsQuantiserChangesAndPredictionFlags()
    {
        var layer = Layer(TwoByTwo, TwoByTwo, false);
        using var decoder = Mpeg4TestStreams.Decoder(layer);
        _ = Mpeg4TestStreams.Decode(decoder, IntraPicture(layer, false, false, false));
        var plane = new Mpeg4TestPlane { Type = Mpeg4TestPlane.Predicted };
        var bits = plane.Begin(layer);
        bits.Flag(false);
        bits.Code(H263PictureCodes.PredictedBlockLengths, H263PictureCodes.PredictedBlockCodes, PredictedStuffing);
        Mpeg4TestMacroblocks.PredictedType(bits, QuantiserGroup, 0);
        Mpeg4TestMacroblocks.Motion(bits, 0, plane.ForwardCode);
        Mpeg4TestMacroblocks.Motion(bits, 0, plane.ForwardCode);
        Mpeg4TestMacroblocks.PredictedType(bits, IntraQuantiserGroup, 0);
        bits.Flag(true);
        Mpeg4TestMacroblocks.PredictedType(bits, 0, 0);
        Mpeg4TestMacroblocks.Motion(bits, 0, plane.ForwardCode);
        Mpeg4TestMacroblocks.Motion(bits, 0, plane.ForwardCode);
        bits.Write(MotionMarker, MotionMarkerBits);
        Mpeg4TestMacroblocks.InterLumaPattern(bits, 0);
        bits.Write(QuantiserChange, QuantiserChangeBits);
        bits.Flag(true);
        bits.Code(H263PictureCodes.LumaPatternLengths, H263PictureCodes.LumaPatternCodes, 0);
        bits.Write(QuantiserChange, QuantiserChangeBits);
        WriteConstants(bits);
        Mpeg4TestMacroblocks.InterLumaPattern(bits, 0);

        var frames = Mpeg4TestStreams.Decode(decoder, Mpeg4TestStreams.Finish(bits), 1);

        await Assert.That(frames.Count).IsEqualTo(1);
    }

    /// <summary>Checks that skipped and inter macroblocks of a global motion picture follow the global motion or their own vectors.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_PartitionedGlobalMotionPicture_FollowsTheGlobalMotion()
    {
        var layer = Layer(WideMacroblocks, 1, false) with { SpriteUsage = GlobalMotion, WarpPoints = 1 };
        using var decoder = Mpeg4TestStreams.Decoder(layer);
        var anchor = Mpeg4TestStreams.Decode(decoder, IntraPicture(layer, false, false, false));
        var warp = new Mpeg4TestBits();
        warp.Write(0, QuantiserChangeBits);
        warp.Marker();
        warp.Write(0, QuantiserChangeBits);
        warp.Marker();
        var plane = new Mpeg4TestPlane { Type = Mpeg4TestPlane.Sprite, Warp = warp };
        var bits = plane.Begin(layer);
        bits.Flag(true);
        Mpeg4TestMacroblocks.PredictedType(bits, 0, 0);
        bits.Flag(true);
        Mpeg4TestMacroblocks.PredictedType(bits, 0, 0);
        bits.Flag(false);
        Mpeg4TestMacroblocks.Motion(bits, 0, plane.ForwardCode);
        Mpeg4TestMacroblocks.Motion(bits, 0, plane.ForwardCode);
        bits.Write(MotionMarker, MotionMarkerBits);
        Mpeg4TestMacroblocks.InterLumaPattern(bits, 0);
        Mpeg4TestMacroblocks.InterLumaPattern(bits, 0);

        var frames = Mpeg4TestStreams.Decode(decoder, Mpeg4TestStreams.Finish(bits), 1);

        await Assert.That(anchor.Count).IsEqualTo(1);
        await Assert.That(frames.Count).IsEqualTo(1);
        await Assert.That(Mpeg4TestStreams.Luma(frames[0], 0, 0)).IsEqualTo(Mpeg4TestStreams.Luma(anchor[0], 0, 0));
    }

    /// <summary>Checks that a first partition with no macroblock is refused.</summary>
    /// <param name="intra">Whether the picture is an intra picture.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task Decode_PartitionWithNoMacroblocks_ThrowsInvalidData(bool intra)
    {
        var layer = Layer(1, 1, true);
        using var decoder = Mpeg4TestStreams.Decoder(layer);
        _ = Mpeg4TestStreams.Decode(decoder, IntraPicture(layer, true, false, false));
        var bits = new Mpeg4TestPlane { Type = intra ? Mpeg4TestPlane.Intra : Mpeg4TestPlane.Predicted }.Begin(layer);
        bits.Write(intra ? ConstantMarker : MotionMarker, intra ? ConstantMarkerBits : MotionMarkerBits);
        var data = Mpeg4TestStreams.Finish(bits);

        await Assert.That(() => Mpeg4TestStreams.Decode(decoder, data, 1)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that a first partition that does not end with its marker is refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_MissingMarker_ThrowsInvalidData()
    {
        var layer = Layer(1, 1, true);
        using var decoder = Mpeg4TestStreams.Decoder(layer);
        var bits = new Mpeg4TestPlane().Begin(layer);
        bits.Code(H263PictureCodes.IntraBlockLengths, H263PictureCodes.IntraBlockCodes, 0);
        WriteConstants(bits);
        bits.Write(0, ConstantMarkerBits);
        var data = Mpeg4TestStreams.Finish(bits);

        await Assert.That(() => Mpeg4TestStreams.Decode(decoder, data)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that undefined macroblock type codes are refused.</summary>
    /// <param name="intra">Whether the picture is an intra picture.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task Decode_UndefinedTypeCode_ThrowsInvalidData(bool intra)
    {
        var layer = Layer(1, 1, true);
        using var decoder = Mpeg4TestStreams.Decoder(layer);
        _ = Mpeg4TestStreams.Decode(decoder, IntraPicture(layer, true, false, false));
        var bits = new Mpeg4TestPlane { Type = intra ? Mpeg4TestPlane.Intra : Mpeg4TestPlane.Predicted }.Begin(layer);
        bits.Write(0, UndefinedBits);
        var data = Mpeg4TestStreams.Finish(bits);

        await Assert.That(() => Mpeg4TestStreams.Decode(decoder, data, 1)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that an undefined block pattern in the second partition is refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_UndefinedBlockPattern_ThrowsInvalidData()
    {
        var layer = Layer(1, 1, true);
        using var decoder = Mpeg4TestStreams.Decoder(layer);
        var bits = new Mpeg4TestPlane().Begin(layer);
        bits.Code(H263PictureCodes.IntraBlockLengths, H263PictureCodes.IntraBlockCodes, 0);
        WriteConstants(bits);
        bits.Write(ConstantMarker, ConstantMarkerBits);
        bits.Flag(false);
        bits.Write(0, UndefinedBits);
        var data = Mpeg4TestStreams.Finish(bits);

        await Assert.That(() => Mpeg4TestStreams.Decode(decoder, data)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that partitioning with interlacing is refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_PartitionedInterlacedPicture_ThrowsNotSupported()
    {
        var layer = Layer(1, 1, false) with { Interlaced = true };
        using var decoder = Mpeg4TestStreams.Decoder(layer);

        await Assert.That(() => Mpeg4TestStreams.Decode(decoder, IntraPicture(layer, false, false, false))).Throws<NotSupportedException>();
    }

    /// <summary>Makes a layer that partitions its data.</summary>
    /// <param name="columns">The width in macroblocks.</param>
    /// <param name="rows">The height in macroblocks.</param>
    /// <param name="reversible">Whether the layer uses reversible codes.</param>
    /// <returns>The layer.</returns>
    private static Mpeg4TestLayer Layer(int columns, int rows, bool reversible) =>
        new() { Width = columns * MacroblockSide, Height = rows * MacroblockSide, DataPartitioning = true, Reversible = reversible, ResynchronisationMarkersDisabled = true };

    /// <summary>Writes the constant coefficient differences of the six blocks of a macroblock, all zero.</summary>
    /// <param name="bits">The writer.</param>
    private static void WriteConstants(Mpeg4TestBits bits)
    {
        for (var block = 0; block < Mpeg4TestMacroblocks.BlockCount; block++)
        {
            Mpeg4TestMacroblocks.Constant(bits, 0, block < Mpeg4TestMacroblocks.LuminanceBlockCount);
        }
    }

    /// <summary>Makes the escaped coefficient that the first block of a macroblock has.</summary>
    /// <param name="reversible">Whether the coefficient uses the reversible escape.</param>
    /// <returns>The event.</returns>
    private static Mpeg4TestEvent Escaped(bool reversible) => reversible ? Mpeg4TestEvent.Reversible(true, 0, 1) : Mpeg4TestEvent.Third(true, 0, 1);

    /// <summary>Writes the first, second and third partitions of an intra picture of macroblocks in raster order.</summary>
    /// <param name="layer">The layer.</param>
    /// <param name="reversible">Whether the layer uses reversible codes.</param>
    /// <param name="stuffed">Whether stuffing codes come before each macroblock.</param>
    /// <param name="quantised">Whether each macroblock has a quantiser change.</param>
    /// <returns>The picture.</returns>
    private static byte[] IntraPicture(Mpeg4TestLayer layer, bool reversible, bool stuffed, bool quantised)
    {
        var count = layer.Columns * layer.Rows;
        var table = reversible ? Mpeg4TestMacroblocks.ReversibleIntraTable : Mpeg4TestMacroblocks.IntraTable;
        var bits = new Mpeg4TestPlane().Begin(layer);
        for (var index = 0; index < count; index++)
        {
            if (stuffed)
            {
                bits.Code(H263PictureCodes.IntraBlockLengths, H263PictureCodes.IntraBlockCodes, IntraStuffing);
            }

            bits.Code(H263PictureCodes.IntraBlockLengths, H263PictureCodes.IntraBlockCodes, quantised ? IntraQuantiserType : 0);
            if (quantised)
            {
                bits.Write(QuantiserChange, QuantiserChangeBits);
            }

            for (var block = 0; block < Mpeg4TestMacroblocks.BlockCount; block++)
            {
                Mpeg4TestMacroblocks.Constant(bits, Difference, block < Mpeg4TestMacroblocks.LuminanceBlockCount);
            }
        }

        bits.Write(ConstantMarker, ConstantMarkerBits);
        for (var index = 0; index < count; index++)
        {
            bits.Flag(false);
            bits.Code(H263PictureCodes.LumaPatternLengths, H263PictureCodes.LumaPatternCodes, FirstBlockOnly);
        }

        for (var index = 0; index < count; index++)
        {
            Mpeg4TestMacroblocks.Events(bits, table, [Escaped(reversible)]);
        }

        return Mpeg4TestStreams.Finish(bits);
    }

    /// <summary>Writes a predicted picture of a skipped, an inter, a four vector and an intra macroblock.</summary>
    /// <param name="layer">The layer.</param>
    /// <param name="reversible">Whether the layer uses reversible codes.</param>
    /// <returns>The picture.</returns>
    private static byte[] PredictedPicture(Mpeg4TestLayer layer, bool reversible)
    {
        var plane = new Mpeg4TestPlane { Type = Mpeg4TestPlane.Predicted };
        var bits = plane.Begin(layer);
        var escaped = Escaped(reversible);
        bits.Flag(true);
        Mpeg4TestMacroblocks.PredictedType(bits, 0, 0);
        Mpeg4TestMacroblocks.Motion(bits, 0, plane.ForwardCode);
        Mpeg4TestMacroblocks.Motion(bits, 0, plane.ForwardCode);
        Mpeg4TestMacroblocks.PredictedType(bits, FourVectorGroup, 0);
        for (var vector = 0; vector < Mpeg4TestMacroblocks.LuminanceBlockCount * Coordinates; vector++)
        {
            Mpeg4TestMacroblocks.Motion(bits, 0, plane.ForwardCode);
        }

        bits.Flag(false);
        bits.Code(H263PictureCodes.PredictedBlockLengths, H263PictureCodes.PredictedBlockCodes, IntraGroup * GroupSize);
        bits.Flag(false);
        bits.Code(H263PictureCodes.PredictedBlockLengths, H263PictureCodes.PredictedBlockCodes, PredictedStuffing);
        bits.Write(MotionMarker, MotionMarkerBits);
        Mpeg4TestMacroblocks.InterLumaPattern(bits, FirstBlockOnly);
        Mpeg4TestMacroblocks.InterLumaPattern(bits, 0);
        bits.Flag(false);
        bits.Code(H263PictureCodes.LumaPatternLengths, H263PictureCodes.LumaPatternCodes, FirstBlockOnly);
        for (var block = 0; block < Mpeg4TestMacroblocks.BlockCount; block++)
        {
            Mpeg4TestMacroblocks.Constant(bits, Difference, block < Mpeg4TestMacroblocks.LuminanceBlockCount);
        }

        Mpeg4TestMacroblocks.Events(bits, reversible ? Mpeg4TestMacroblocks.ReversibleInterTable : Mpeg4TestMacroblocks.InterTable, [escaped]);
        Mpeg4TestMacroblocks.Events(bits, reversible ? Mpeg4TestMacroblocks.ReversibleIntraTable : Mpeg4TestMacroblocks.IntraTable, [escaped]);
        return Mpeg4TestStreams.Finish(bits);
    }
}
