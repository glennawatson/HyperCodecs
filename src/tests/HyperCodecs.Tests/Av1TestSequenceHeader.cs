// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>Builds the payload of an AV1 sequence header OBU one field at a time, so each field can be legal or illegal.</summary>
internal sealed class Av1TestSequenceHeader
{
    /// <summary>The width of the profile field.</summary>
    private const int ProfileBits = 3;

    /// <summary>The width of the level and operating point count fields.</summary>
    private const int LevelBits = 5;

    /// <summary>The width of the layer mask.</summary>
    private const int LayerBits = 12;

    /// <summary>The width of a dimension width field.</summary>
    private const int DimensionBits = 4;

    /// <summary>The width of a clock field.</summary>
    private const int ClockBits = 32;

    /// <summary>The width of the colour description.</summary>
    private const int ColorDescriptionBits = 24;

    /// <summary>The width of the order hint width field.</summary>
    private const int OrderHintBits = 3;

    /// <summary>The first level that carries a tier bit.</summary>
    private const uint FirstTieredLevel = 8;

    /// <summary>The number of bits each frame size field uses.</summary>
    private const int SizeFieldBits = 8;

    /// <summary>The coded width and height of the default sequence.</summary>
    private const int DefaultSide = 16;

    /// <summary>Gets or sets the coded width.</summary>
    internal int Width { get; set; } = DefaultSide;

    /// <summary>Gets or sets the coded height.</summary>
    internal int Height { get; set; } = DefaultSide;

    /// <summary>Gets or sets the profile.</summary>
    internal uint Profile { get; set; }

    /// <summary>Gets or sets a value indicating whether the sequence is a still picture.</summary>
    internal bool Still { get; set; }

    /// <summary>Gets or sets a value indicating whether the header is reduced.</summary>
    internal bool Reduced { get; set; }

    /// <summary>Gets or sets a value indicating whether timing information follows.</summary>
    internal bool Timing { get; set; }

    /// <summary>Gets or sets the number of ticks per time unit.</summary>
    internal uint Ticks { get; set; } = 1;

    /// <summary>Gets or sets the time scale.</summary>
    internal uint Scale { get; set; } = 1;

    /// <summary>Gets or sets a value indicating whether an equal-picture interval follows.</summary>
    internal bool EqualPicture { get; set; }

    /// <summary>Gets or sets the number of zero bits that open the interval code.</summary>
    internal int IntervalZeros { get; set; }

    /// <summary>Gets or sets a value indicating whether decoder model information is present.</summary>
    internal bool DecoderModel { get; set; }

    /// <summary>Gets or sets a value indicating whether initial display delays are present.</summary>
    internal bool DisplayDelay { get; set; }

    /// <summary>Gets or sets the operating point count field.</summary>
    internal uint OperatingPoints { get; set; }

    /// <summary>Gets or sets the layer mask of the operating point.</summary>
    internal uint Layers { get; set; }

    /// <summary>Gets or sets the level.</summary>
    internal uint Level { get; set; }

    /// <summary>Gets or sets a value indicating whether the operating point carries its own display delay.</summary>
    internal bool OperatingDisplayDelay { get; set; }

    /// <summary>Gets or sets a value indicating whether coded frame identifiers are present.</summary>
    internal bool FrameIds { get; set; }

    /// <summary>Gets or sets a value indicating whether superblocks are 128 samples wide.</summary>
    internal bool LargeSuperblock { get; set; }

    /// <summary>Gets or sets a value indicating whether filter intra is enabled.</summary>
    internal bool FilterIntra { get; set; }

    /// <summary>Gets or sets a value indicating whether the order hint tools are enabled.</summary>
    internal bool OrderHint { get; set; }

    /// <summary>Gets or sets a value indicating whether the screen content tools are chosen per frame.</summary>
    internal bool ScreenPerFrame { get; set; } = true;

    /// <summary>Gets or sets the fixed screen content setting when it is not chosen per frame.</summary>
    internal bool ScreenValue { get; set; }

    /// <summary>Gets or sets a value indicating whether integer motion is chosen per frame.</summary>
    internal bool IntegerPerFrame { get; set; } = true;

    /// <summary>Gets or sets the fixed integer motion setting.</summary>
    internal bool IntegerValue { get; set; }

    /// <summary>Gets or sets a value indicating whether a colour description is present.</summary>
    internal bool ColorDescription { get; set; }

    /// <summary>Gets or sets a value indicating whether the samples use the full range.</summary>
    internal bool FullRange { get; set; }

    /// <summary>Gets or sets a value indicating whether the sequence is high bit depth.</summary>
    internal bool HighBitDepth { get; set; }

    /// <summary>Gets or sets a value indicating whether the sequence is monochrome.</summary>
    internal bool Monochrome { get; set; } = true;

    /// <summary>Gets or sets a value indicating whether film grain is present.</summary>
    internal bool FilmGrain { get; set; }

    /// <summary>Gets or sets a value indicating whether the trailing bit is left out.</summary>
    internal bool OmitTrailingBit { get; set; }

    /// <summary>Gets or sets a value indicating whether a nonzero byte follows the trailing bits.</summary>
    internal bool DirtyPadding { get; set; }

    /// <summary>Writes a tool that is either selected per frame or fixed.</summary>
    /// <param name="bits">The bit writer.</param>
    /// <param name="perFrame">Whether the tool is selected per frame.</param>
    /// <param name="value">The fixed value.</param>
    internal static void WriteChoice(H264BitWriter bits, bool perFrame, bool value)
    {
        bits.WriteFlag(perFrame);
        if (!perFrame)
        {
            bits.WriteFlag(value);
        }
    }

    /// <summary>Writes the sequence header payload.</summary>
    /// <returns>The payload bytes.</returns>
    internal byte[] Build()
    {
        var bits = new H264BitWriter();
        bits.WriteBits(Profile, ProfileBits);
        bits.WriteFlag(Still);
        bits.WriteFlag(Reduced);
        if (Reduced)
        {
            bits.WriteBits(0, LevelBits);
        }
        else
        {
            WriteOperatingPoint(bits);
        }

        bits.WriteBits(SizeFieldBits - 1, DimensionBits);
        bits.WriteBits(SizeFieldBits - 1, DimensionBits);
        bits.WriteBits((uint)(Width - 1), SizeFieldBits);
        bits.WriteBits((uint)(Height - 1), SizeFieldBits);
        WriteTools(bits);
        bits.WriteFlag(false);
        bits.WriteFlag(false);
        bits.WriteFlag(false);
        bits.WriteFlag(HighBitDepth);
        bits.WriteFlag(Monochrome);
        bits.WriteFlag(ColorDescription);
        if (ColorDescription)
        {
            bits.WriteBits(0, ColorDescriptionBits);
        }

        bits.WriteFlag(FullRange);
        bits.WriteFlag(FilmGrain);
        if (OmitTrailingBit)
        {
            bits.AlignWithZeros();
            return bits.ToArray();
        }

        var payload = bits.FinishWithStopBit();
        return DirtyPadding ? [.. payload, 1] : payload;
    }

    /// <summary>Writes the timing, delay and operating point fields of a full header.</summary>
    /// <param name="bits">The bit writer.</param>
    private void WriteOperatingPoint(H264BitWriter bits)
    {
        bits.WriteFlag(Timing);
        if (Timing)
        {
            bits.WriteBits(Ticks, ClockBits);
            bits.WriteBits(Scale, ClockBits);
            bits.WriteFlag(EqualPicture);
            if (EqualPicture)
            {
                for (var zero = 0; zero < IntervalZeros; zero++)
                {
                    bits.WriteFlag(false);
                }

                bits.WriteFlag(true);
                for (var skipped = 0; skipped < IntervalZeros; skipped++)
                {
                    bits.WriteFlag(false);
                }
            }

            bits.WriteFlag(DecoderModel);
        }

        bits.WriteFlag(DisplayDelay);
        bits.WriteBits(OperatingPoints, LevelBits);
        bits.WriteBits(Layers, LayerBits);
        bits.WriteBits(Level, LevelBits);
        if (Level >= FirstTieredLevel)
        {
            bits.WriteFlag(false);
        }

        if (!DisplayDelay)
        {
            return;
        }

        bits.WriteFlag(OperatingDisplayDelay);
        if (OperatingDisplayDelay)
        {
            bits.WriteBits(0, DimensionBits);
        }
    }

    /// <summary>Writes the frame identifier flag, the coding tool flags and the inter prediction options.</summary>
    /// <param name="bits">The bit writer.</param>
    private void WriteTools(H264BitWriter bits)
    {
        if (!Reduced)
        {
            bits.WriteFlag(FrameIds);
        }

        bits.WriteFlag(LargeSuperblock);
        bits.WriteFlag(FilterIntra);
        bits.WriteFlag(false);
        if (Reduced)
        {
            return;
        }

        bits.WriteFlag(false);
        bits.WriteFlag(false);
        bits.WriteFlag(false);
        bits.WriteFlag(false);
        bits.WriteFlag(OrderHint);
        if (OrderHint)
        {
            bits.WriteFlag(false);
            bits.WriteFlag(false);
        }

        WriteChoice(bits, ScreenPerFrame, ScreenValue);
        if (ScreenPerFrame || ScreenValue)
        {
            WriteChoice(bits, IntegerPerFrame, IntegerValue);
        }

        if (OrderHint)
        {
            bits.WriteBits(1, OrderHintBits);
        }
    }
}
