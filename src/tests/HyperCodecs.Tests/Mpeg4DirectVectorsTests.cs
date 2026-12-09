// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Video.Mpeg4;

namespace HyperCodecs.Tests;

/// <summary>Tests <see cref="Mpeg4DirectVectors"/>.</summary>
public sealed class Mpeg4DirectVectorsTests
{
    /// <summary>The time from the previous anchor to the next anchor.</summary>
    private const int AnchorTime = 4;

    /// <summary>The time from the previous anchor to the bidirectional picture.</summary>
    private const int BidirectionalTime = 2;

    /// <summary>The horizontal component of the anchor vector the frame tests scale.</summary>
    private const int AnchorX = 10;

    /// <summary>The vertical component of the anchor vector the frame tests scale.</summary>
    private const int AnchorY = -6;

    /// <summary>The horizontal component of the anchor vector, scaled to the forward direction.</summary>
    private const int ForwardX = 5;

    /// <summary>The vertical component of the anchor vector, scaled to the forward direction.</summary>
    private const int ForwardY = -3;

    /// <summary>The horizontal component of the anchor vector, scaled to the backward direction.</summary>
    private const int BackwardX = -5;

    /// <summary>The vertical component of the anchor vector, scaled to the backward direction.</summary>
    private const int BackwardY = 3;

    /// <summary>The coded horizontal correction.</summary>
    private const int DeltaX = 1;

    /// <summary>The coded vertical correction.</summary>
    private const int DeltaY = 2;

    /// <summary>A component outside the range whose scaling the reference decoder caches.</summary>
    private const int FarComponent = 100;

    /// <summary>A time that only matches <see cref="AnchorTime"/> in its low 16 bits.</summary>
    private const int WrappedAnchorTime = 0x10000 + AnchorTime;

    /// <summary>A time that only matches <see cref="BidirectionalTime"/> in its low 16 bits.</summary>
    private const int WrappedBidirectionalTime = 0x10000 + BidirectionalTime;

    /// <summary>The forward component of <see cref="FarComponent"/> when the low 16 bits of the times are used.</summary>
    private const int FarForward = 50;

    /// <summary>The forward component of <see cref="AnchorX"/> when the whole times are used.</summary>
    private const int NearForward = 9;

    /// <summary>The luminance blocks of a macroblock.</summary>
    private const int Blocks = 4;

    /// <summary>The horizontal component of the anchor vector of the top field.</summary>
    private const int TopFieldX = 8;

    /// <summary>The horizontal component of the anchor vector of the bottom field.</summary>
    private const int BottomFieldX = 10;

    /// <summary>The distance between the anchors in field periods.</summary>
    private const int AnchorFields = 4;

    /// <summary>The distance to the bidirectional picture in field periods.</summary>
    private const int BidirectionalFields = 2;

    /// <summary>Checks that a frame macroblock scales the anchor vector in both directions.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Derive_FrameMacroblock_ScalesTheAnchorVector()
    {
        var context = Context(new(), Mpeg4MacroblockFlags.None);
        SetVector(Required.Value(context.Next), AnchorX, AnchorY);

        Mpeg4DirectVectors.Derive(context, 0, 0);

        var vectors = context.Macroblock.Vectors;
        await Assert.That(context.Macroblock.PredictionType).IsEqualTo(Mpeg4PredictionType.Frame);
        await Assert.That(vectors[Blocks - 1]).IsEqualTo(new(ForwardX, ForwardY));
        await Assert.That(vectors[Mpeg4Constants.VectorsPerMacroblock]).IsEqualTo(new(BackwardX, BackwardY));
    }

    /// <summary>Checks that a coded correction is added to the forward vector, and the backward vector is the forward vector less the anchor vector.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Derive_WithCorrection_AddsItToTheForwardVector()
    {
        var context = Context(new() { QuarterSample = true }, Mpeg4MacroblockFlags.None);
        SetVector(Required.Value(context.Next), AnchorX, AnchorY);

        Mpeg4DirectVectors.Derive(context, DeltaX, DeltaY);

        var vectors = context.Macroblock.Vectors;
        await Assert.That(context.Macroblock.PredictionType).IsEqualTo(Mpeg4PredictionType.FourVectors);
        await Assert.That(vectors[0]).IsEqualTo(new(ForwardX + DeltaX, ForwardY + DeltaY));
        await Assert.That(vectors[Mpeg4Constants.VectorsPerMacroblock]).IsEqualTo(new(ForwardX + DeltaX - AnchorX, ForwardY + DeltaY - AnchorY));
    }

    /// <summary>Checks that components outside the cached range are scaled with the low 16 bits of the times.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Derive_ComponentsOutsideTheCachedRange_UseTheLowBitsOfTheTimes()
    {
        var context = Context(new(), Mpeg4MacroblockFlags.None);
        context.AnchorTime = WrappedAnchorTime;
        context.BidirectionalTime = WrappedBidirectionalTime;
        SetVector(Required.Value(context.Next), FarComponent, AnchorX);

        Mpeg4DirectVectors.Derive(context, 0, 0);

        await Assert.That(context.Macroblock.Vectors[0]).IsEqualTo(new(FarForward, NearForward));
    }

    /// <summary>Checks that a macroblock whose anchor has four vectors gets four vectors.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Derive_FourVectorAnchor_GivesFourVectors()
    {
        var context = Context(new(), Mpeg4MacroblockFlags.FourVectors);
        SetVector(Required.Value(context.Next), AnchorX, AnchorY);

        Mpeg4DirectVectors.Derive(context, 0, 0);

        await Assert.That(context.Macroblock.PredictionType).IsEqualTo(Mpeg4PredictionType.FourVectors);
        await Assert.That(context.Macroblock.Vectors[0]).IsEqualTo(new(ForwardX, ForwardY));
    }

    /// <summary>Checks that the fields of a field macroblock are scaled by the field distances, whichever field comes first.</summary>
    /// <param name="topFieldFirst">Whether the top field comes first.</param>
    /// <param name="bottomForward">The expected forward horizontal component of the bottom field.</param>
    /// <param name="bottomBackward">The expected backward horizontal component of the bottom field.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(true, 6, -4)]
    [Arguments(false, 3, -6)]
    public async Task Derive_FieldAnchor_ScalesEachFieldByTheFieldDistances(bool topFieldFirst, int bottomForward, int bottomBackward)
    {
        var context = Context(new() { Interlaced = true }, Mpeg4MacroblockFlags.Field);
        context.Header = context.Header with { TopFieldFirst = topFieldFirst };
        Required.Value(context.Next).FieldVectorX[0] = TopFieldX;
        context.Next.FieldVectorX[1] = BottomFieldX;

        Mpeg4DirectVectors.Derive(context, 0, 0);

        var vectors = context.Macroblock.Vectors;
        await Assert.That(context.Macroblock.PredictionType).IsEqualTo(Mpeg4PredictionType.Field);
        await Assert.That(vectors[0].X).IsEqualTo(ForwardX - 1);
        await Assert.That(vectors[1].X).IsEqualTo(bottomForward);
        await Assert.That(vectors[Mpeg4Constants.VectorsPerMacroblock + 1].X).IsEqualTo(bottomBackward);
    }

    /// <summary>Checks that a correction of a field macroblock is added to the forward vector of each field.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Derive_FieldAnchorWithCorrection_AddsItToTheForwardVectors()
    {
        var context = Context(new() { Interlaced = true }, Mpeg4MacroblockFlags.Field);
        context.Header = context.Header with { TopFieldFirst = true };
        Required.Value(context.Next).FieldVectorX[0] = TopFieldX;

        Mpeg4DirectVectors.Derive(context, DeltaX, DeltaY);

        var vectors = context.Macroblock.Vectors;
        await Assert.That(vectors[0].X).IsEqualTo(ForwardX - 1 + DeltaX);
        await Assert.That(vectors[Mpeg4Constants.VectorsPerMacroblock].X).IsEqualTo(ForwardX - 1 + DeltaX - TopFieldX);
        await Assert.That(vectors[Mpeg4Constants.VectorsPerMacroblock].Y).IsEqualTo(DeltaY);
    }

    /// <summary>Stores a vector for the first block of the first macroblock of a picture.</summary>
    /// <param name="picture">The picture.</param>
    /// <param name="x">The horizontal component.</param>
    /// <param name="y">The vertical component.</param>
    private static void SetVector(Mpeg4Picture picture, int x, int y)
    {
        for (var block = 0; block < Blocks; block++)
        {
            var index = picture.BlockIndex(block & 1, block >> 1);
            picture.VectorX[index] = x;
            picture.VectorY[index] = y;
        }
    }

    /// <summary>Makes the state of a bidirectional picture whose next anchor has a macroblock of a kind at the first position.</summary>
    /// <param name="source">The layer.</param>
    /// <param name="flags">The kind of macroblock the anchor has.</param>
    /// <returns>The state.</returns>
    private static Mpeg4PictureContext Context(Mpeg4TestLayer source, Mpeg4MacroblockFlags flags)
    {
        var layer = Required.Value(Mpeg4LayerFinder.Find(source.ToBytes()));
        var context = new Mpeg4PictureContext(layer, new(layer.MacroblockColumns, layer.MacroblockRows))
        {
            Next = new(layer.MacroblockColumns, layer.MacroblockRows),
            AnchorTime = AnchorTime,
            BidirectionalTime = BidirectionalTime,
            AnchorFieldTime = AnchorFields,
            BidirectionalFieldTime = BidirectionalFields,
        };
        context.Next.Flags[context.Next.MacroblockIndex(0, 0)] = (byte)flags;
        return context;
    }
}
