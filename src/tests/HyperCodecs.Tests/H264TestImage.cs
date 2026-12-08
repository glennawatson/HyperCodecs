// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>The 4:2:0 picture a test expects a decoder to give, built from the I_PCM macroblocks the test wrote.</summary>
internal sealed class H264TestImage
{
    /// <summary>The luma samples along the side of a macroblock.</summary>
    private const int MacroblockSize = 16;

    /// <summary>The chroma samples along the side of a macroblock.</summary>
    private const int ChromaSide = 8;

    /// <summary>The distance between the lines of a field, in lines of the frame.</summary>
    private const int FieldStep = 2;

    /// <summary>The number of luma samples for each sample of a chroma plane.</summary>
    private const int LumaPerChroma = 4;

    /// <summary>The number of the second chroma plane.</summary>
    private const int SecondPlane = 2;

    /// <summary>Initializes a new instance of the <see cref="H264TestImage"/> class.</summary>
    /// <param name="width">The width in luma samples.</param>
    /// <param name="height">The height in luma samples.</param>
    internal H264TestImage(int width, int height)
    {
        Width = width;
        Height = height;
        Luma = new byte[width * height];
        FirstChroma = new byte[width * height / LumaPerChroma];
        SecondChroma = new byte[width * height / LumaPerChroma];
    }

    /// <summary>Gets the width in luma samples.</summary>
    internal int Width { get; }

    /// <summary>Gets the height in luma samples.</summary>
    internal int Height { get; }

    /// <summary>Gets the luma samples.</summary>
    internal byte[] Luma { get; }

    /// <summary>Gets the samples of the first chroma plane.</summary>
    internal byte[] FirstChroma { get; }

    /// <summary>Gets the samples of the second chroma plane.</summary>
    internal byte[] SecondChroma { get; }

    /// <summary>Makes the picture a bidirectional prediction gives from two pictures that are the same size: each sample is the average of the two, rounded up.</summary>
    /// <param name="first">The first picture.</param>
    /// <param name="second">The second picture.</param>
    /// <returns>The average.</returns>
    internal static H264TestImage Average(H264TestImage first, H264TestImage second)
    {
        var average = new H264TestImage(first.Width, first.Height);
        AverageInto(first.Luma, second.Luma, average.Luma);
        AverageInto(first.FirstChroma, second.FirstChroma, average.FirstChroma);
        AverageInto(first.SecondChroma, second.SecondChroma, average.SecondChroma);
        return average;
    }

    /// <summary>Puts the samples of an I_PCM macroblock into the picture.</summary>
    /// <param name="seed">The seed the macroblock was written with.</param>
    /// <param name="column">The column of the macroblock.</param>
    /// <param name="lumaFirstLine">The line of the first row of the macroblock's luma.</param>
    /// <param name="lumaStep">The distance between the lines of its luma rows: 1 for a frame macroblock, 2 for a field macroblock.</param>
    /// <param name="chromaFirstLine">The line of the first row of the macroblock's chroma.</param>
    internal void PutMacroblock(int seed, int column, int lumaFirstLine, int lumaStep, int chromaFirstLine)
    {
        for (var row = 0; row < MacroblockSize; row++)
        {
            for (var x = 0; x < MacroblockSize; x++)
            {
                Luma[((lumaFirstLine + (row * lumaStep)) * Width) + (column * MacroblockSize) + x] = H264TestSlice.LumaOf(seed, row, x);
            }
        }

        var chromaWidth = Width / FieldStep;
        for (var row = 0; row < ChromaSide; row++)
        {
            for (var x = 0; x < ChromaSide; x++)
            {
                var index = ((chromaFirstLine + (row * lumaStep)) * chromaWidth) + (column * ChromaSide) + x;
                FirstChroma[index] = H264TestSlice.ChromaOf(seed, 1, row, x);
                SecondChroma[index] = H264TestSlice.ChromaOf(seed, SecondPlane, row, x);
            }
        }
    }

    /// <summary>Puts a macroblock of a progressive frame, or of a frame macroblock pair, into the picture.</summary>
    /// <param name="seed">The seed the macroblock was written with.</param>
    /// <param name="column">The column of the macroblock.</param>
    /// <param name="row">The row of the macroblock in the frame.</param>
    internal void PutFrameMacroblock(int seed, int column, int row) => PutMacroblock(seed, column, row * MacroblockSize, 1, row * ChromaSide);

    /// <summary>Puts a macroblock of a field picture into the picture.</summary>
    /// <param name="seed">The seed the macroblock was written with.</param>
    /// <param name="column">The column of the macroblock.</param>
    /// <param name="row">The row of the macroblock in the field.</param>
    /// <param name="bottom">Whether the field is the bottom field.</param>
    internal void PutFieldMacroblock(int seed, int column, int row, bool bottom)
    {
        var parity = bottom ? 1 : 0;
        PutMacroblock(seed, column, parity + (row * MacroblockSize * FieldStep), FieldStep, parity + (row * ChromaSide * FieldStep));
    }

    /// <summary>Puts a macroblock of a field pair of a frame of macroblock pairs into the picture.</summary>
    /// <param name="seed">The seed the macroblock was written with.</param>
    /// <param name="column">The column of the pair.</param>
    /// <param name="pairRow">The row of the pair.</param>
    /// <param name="bottom">Whether the macroblock is the bottom one of the pair, which holds the bottom field lines.</param>
    internal void PutPairFieldMacroblock(int seed, int column, int pairRow, bool bottom) => PutFieldMacroblock(seed, column, pairRow, bottom);

    /// <summary>Checks that a decoded picture holds the same luma samples.</summary>
    /// <param name="frame">The decoded picture.</param>
    /// <returns>Whether the size and every luma sample match.</returns>
    internal bool MatchesLuma(VideoFrame frame) => frame.Width == Width && frame.Height == Height && frame.Y.AsSpan().SequenceEqual(Luma);

    /// <summary>Checks that a decoded picture holds the same samples.</summary>
    /// <param name="frame">The decoded picture.</param>
    /// <returns>Whether the size and every sample match.</returns>
    internal bool Matches(VideoFrame frame) => frame.Width == Width && frame.Height == Height
        && frame.Y.AsSpan().SequenceEqual(Luma) && frame.U.AsSpan().SequenceEqual(FirstChroma) && frame.V.AsSpan().SequenceEqual(SecondChroma);

    /// <summary>Averages two planes of samples with rounding up.</summary>
    /// <param name="first">The first plane.</param>
    /// <param name="second">The second plane.</param>
    /// <param name="destination">Receives the averages.</param>
    private static void AverageInto(byte[] first, byte[] second, byte[] destination)
    {
        for (var index = 0; index < destination.Length; index++)
        {
            destination[index] = (byte)((first[index] + second[index] + 1) >> 1);
        }
    }
}
