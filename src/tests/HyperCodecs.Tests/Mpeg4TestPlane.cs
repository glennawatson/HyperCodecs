// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>The fields of a hand-made MPEG-4 video object plane header.</summary>
internal sealed record Mpeg4TestPlane
{
    /// <summary>The start code of a video object plane.</summary>
    internal const byte StartCode = 0xB6;

    /// <summary>The coding type of an intra plane.</summary>
    internal const int Intra = 0;

    /// <summary>The coding type of a predicted plane.</summary>
    internal const int Predicted = 1;

    /// <summary>The coding type of a bidirectional plane.</summary>
    internal const int Bidirectional = 2;

    /// <summary>The coding type of a sprite plane, which uses global motion in the layers this decoder reads.</summary>
    internal const int Sprite = 3;

    /// <summary>The bits of the coding type.</summary>
    private const int TypeBits = 2;

    /// <summary>The bits of the intra constant coefficient threshold code.</summary>
    private const int ThresholdBits = 3;

    /// <summary>The bits of a motion vector range code.</summary>
    private const int RangeBits = 3;

    /// <summary>Gets the coding type.</summary>
    internal int Type { get; init; }

    /// <summary>Gets the number of whole seconds since the previous plane's second.</summary>
    internal int ModuloTimeBase { get; init; }

    /// <summary>Gets the time increment.</summary>
    internal int TimeIncrement { get; init; }

    /// <summary>Gets a value indicating whether the plane has data.</summary>
    internal bool Coded { get; init; } = true;

    /// <summary>Gets the rounding control flag of predicted planes.</summary>
    internal bool NoRounding { get; init; }

    /// <summary>Gets the number of complexity estimate bits the layer adds to this plane's header; they are written as zeros.</summary>
    internal int ComplexityFieldBits { get; init; }

    /// <summary>Gets the code of the intra constant coefficient threshold.</summary>
    internal int ThresholdCode { get; init; }

    /// <summary>Gets a value indicating whether the top field comes first, in an interlaced layer.</summary>
    internal bool TopFieldFirst { get; init; }

    /// <summary>Gets a value indicating whether the alternate vertical scan is used, in an interlaced layer.</summary>
    internal bool AlternateScan { get; init; }

    /// <summary>Gets the warping point trajectory bits of a global motion plane, or <see langword="null"/> for none.</summary>
    internal Mpeg4TestBits? Warp { get; init; }

    /// <summary>Gets the quantiser.</summary>
    internal int Quantiser { get; init; } = 8;

    /// <summary>Gets the forward motion vector range code.</summary>
    internal int ForwardCode { get; init; } = 1;

    /// <summary>Gets the backward motion vector range code.</summary>
    internal int BackwardCode { get; init; } = 1;

    /// <summary>Writes the header, with its start code.</summary>
    /// <param name="layer">The layer the plane belongs to.</param>
    /// <returns>The writer, ready for macroblock data.</returns>
    internal Mpeg4TestBits Begin(Mpeg4TestLayer layer)
    {
        var bits = new Mpeg4TestBits();
        bits.StartCode(StartCode);
        bits.Write(Type, TypeBits);
        for (var second = 0; second < ModuloTimeBase; second++)
        {
            bits.Flag(true);
        }

        bits.Flag(false);
        bits.Marker();
        bits.Write(TimeIncrement, layer.TimeIncrementBits);
        bits.Marker();
        bits.Flag(Coded);
        if (!Coded)
        {
            return bits;
        }

        if (Type == Predicted || Type == Sprite)
        {
            bits.Flag(NoRounding);
        }

        bits.Write(0, ComplexityFieldBits);
        bits.Write(ThresholdCode, ThresholdBits);
        if (layer.Interlaced)
        {
            bits.Flag(TopFieldFirst);
            bits.Flag(AlternateScan);
        }

        if (Warp is not null)
        {
            bits.Append(Warp);
        }

        bits.Write(Quantiser, layer.QuantiserBits);
        if (Type != Intra)
        {
            bits.Write(ForwardCode, RangeBits);
        }

        if (Type == Bidirectional)
        {
            bits.Write(BackwardCode, RangeBits);
        }

        return bits;
    }
}
