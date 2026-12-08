// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>Builds the VP9 section 6.2 uncompressed header bit by bit so each field can be set to a legal or an illegal value.</summary>
internal sealed class Vp9TestHeader
{
    /// <summary>The wire value of the frame marker.</summary>
    private const uint FrameMarker = 2;

    /// <summary>The wire value of the keyframe sync word.</summary>
    private const uint CorrectSyncWord = 0x49_83_42;

    /// <summary>The bits of a marker, profile or small field.</summary>
    private const int PairBits = 2;

    /// <summary>The bits of the sync word.</summary>
    private const int SyncBits = 24;

    /// <summary>The bits of a color space or reference slot index.</summary>
    private const int TripleBits = 3;

    /// <summary>The bits of a dimension or size field.</summary>
    private const int SizeBits = 16;

    /// <summary>The bits of the loop filter level and delta magnitude fields.</summary>
    private const int LevelBits = 6;

    /// <summary>The bits of the quantizer.</summary>
    private const int QuantizerBits = 8;

    /// <summary>The bits of a quantizer delta magnitude.</summary>
    private const int QuantizerDeltaBits = 4;

    /// <summary>The color space value for YCbCr BT.601.</summary>
    private const uint YCbCrColorSpace = 2;

    /// <summary>The color space value that signals RGB and carries no chroma layout.</summary>
    private const uint RedGreenBlueColorSpace = 7;

    /// <summary>The wire value of profile 1.</summary>
    private const uint ProfileOneBits = 2;

    /// <summary>The number of loop filter delta slots.</summary>
    private const int FilterDeltaSlots = 6;

    /// <summary>The number of skip probability contexts.</summary>
    private const int SkipContexts = 3;

    /// <summary>The number of quantizer delta slots.</summary>
    private const int QuantizerDeltaSlots = 3;

    /// <summary>The default frame width.</summary>
    private const int DefaultSide = 16;

    /// <summary>Gets or sets the two-bit profile field, which carries the low profile bit first.</summary>
    internal uint ProfileBits { get; set; }

    /// <summary>Gets or sets a value indicating whether the packet displays an existing reference.</summary>
    internal bool ShowExisting { get; set; }

    /// <summary>Gets or sets a value indicating whether the frame is not a keyframe.</summary>
    internal bool NonKeyframe { get; set; }

    /// <summary>Gets or sets a value indicating whether the frame is displayed.</summary>
    internal bool Show { get; set; } = true;

    /// <summary>Gets or sets a value indicating whether error resilient mode is on.</summary>
    internal bool Resilient { get; set; }

    /// <summary>Gets or sets the sync word.</summary>
    internal uint SyncWord { get; set; } = CorrectSyncWord;

    /// <summary>Gets or sets the three-bit color space.</summary>
    internal uint ColorSpace { get; set; } = YCbCrColorSpace;

    /// <summary>Gets or sets the horizontal chroma shift bit of profile 1.</summary>
    internal bool HorizontalShift { get; set; } = true;

    /// <summary>Gets or sets the vertical chroma shift bit of profile 1.</summary>
    internal bool VerticalShift { get; set; } = true;

    /// <summary>Gets or sets a value indicating whether the reserved bit of profile 1 is set.</summary>
    internal bool ReservedBit { get; set; }

    /// <summary>Gets or sets the coded width.</summary>
    internal int Width { get; set; } = DefaultSide;

    /// <summary>Gets or sets the coded height.</summary>
    internal int Height { get; set; } = DefaultSide;

    /// <summary>Gets or sets a value indicating whether separate render dimensions follow.</summary>
    internal bool RenderSize { get; set; }

    /// <summary>Gets or sets the loop filter level.</summary>
    internal uint FilterLevel { get; set; }

    /// <summary>Gets or sets a value indicating whether loop filter deltas are enabled.</summary>
    internal bool DeltaEnabled { get; set; }

    /// <summary>Gets or sets a value indicating whether the loop filter deltas are updated.</summary>
    internal bool DeltaUpdate { get; set; }

    /// <summary>Gets or sets the quantizer index.</summary>
    internal uint Quantizer { get; set; }

    /// <summary>Gets or sets a value indicating whether the quantizer deltas are present.</summary>
    internal bool QuantizerDeltas { get; set; }

    /// <summary>Gets or sets a value indicating whether segmentation is enabled.</summary>
    internal bool Segmentation { get; set; }

    /// <summary>Gets or sets the raw tile column increment bits.</summary>
    internal List<bool> TileColumnBits { get; } = [];

    /// <summary>Gets or sets the number of tile row bits, from 0 to 2.</summary>
    internal int TileRowBits { get; set; }

    /// <summary>Gets or sets the size field of the compressed header.</summary>
    internal int CompressedSize { get; set; } = 1;

    /// <summary>Gets or sets a value indicating whether the byte alignment padding holds a one bit.</summary>
    internal bool BadPadding { get; set; }

    /// <summary>Gets or sets a value indicating whether the header stops after the sync word.</summary>
    internal bool StopAfterSync { get; set; }

    /// <summary>Writes the header, a compressed header that changes no probability, and the given tile bytes.</summary>
    /// <param name="tiles">The bytes that follow the compressed header.</param>
    /// <returns>The whole frame.</returns>
    internal byte[] BuildFrame(ReadOnlySpan<byte> tiles)
    {
        const int UnchangedProbability = 252;
        var compressed = new Vp9TestBoolWriter();
        compressed.WriteBit(false);
        for (var skip = 0; skip < SkipContexts; skip++)
        {
            compressed.Write(false, UnchangedProbability);
        }

        var probabilities = compressed.Finish();
        CompressedSize = probabilities.Length;
        return [.. Build(), .. probabilities, .. tiles];
    }

    /// <summary>Writes the header, byte aligned.</summary>
    /// <returns>The header bytes.</returns>
    internal byte[] Build()
    {
        var bits = new H264BitWriter();
        bits.WriteBits(FrameMarker, PairBits);
        bits.WriteBits(ProfileBits, PairBits);
        bits.WriteFlag(ShowExisting);
        if (ShowExisting)
        {
            bits.WriteBits(0, TripleBits);
            return bits.ToArray();
        }

        bits.WriteFlag(NonKeyframe);
        bits.WriteFlag(Show);
        bits.WriteFlag(Resilient);
        bits.WriteBits(SyncWord, SyncBits);
        if (StopAfterSync)
        {
            bits.AlignWithZeros();
            return bits.ToArray();
        }

        WriteColor(bits);
        WriteGeometryAndCoding(bits);
        foreach (var bit in TileColumnBits)
        {
            bits.WriteFlag(bit);
        }

        bits.WriteFlag(TileRowBits > 0);
        if (TileRowBits > 0)
        {
            bits.WriteBits((uint)(TileRowBits - 1), 1);
        }

        bits.WriteBits((uint)CompressedSize, SizeBits);
        if (BadPadding && !bits.IsAligned)
        {
            bits.WriteFlag(true);
        }

        bits.AlignWithZeros();
        return bits.ToArray();
    }

    /// <summary>Writes the color space and, for profile 1, the explicit chroma layout.</summary>
    /// <param name="bits">The bit writer.</param>
    private void WriteColor(H264BitWriter bits)
    {
        bits.WriteBits(ColorSpace, TripleBits);
        if (ColorSpace == RedGreenBlueColorSpace)
        {
            return;
        }

        bits.WriteFlag(false);
        if (ProfileBits != ProfileOneBits)
        {
            return;
        }

        bits.WriteFlag(HorizontalShift);
        bits.WriteFlag(VerticalShift);
        bits.WriteFlag(ReservedBit);
    }

    /// <summary>Writes the dimensions and every coding field the decoder skips or rejects.</summary>
    /// <param name="bits">The bit writer.</param>
    private void WriteGeometryAndCoding(H264BitWriter bits)
    {
        bits.WriteBits((uint)(Width - 1), SizeBits);
        bits.WriteBits((uint)(Height - 1), SizeBits);
        bits.WriteFlag(RenderSize);
        if (RenderSize)
        {
            bits.WriteBits(0, SizeBits + SizeBits);
        }

        bits.WriteBits(0, Resilient ? PairBits : PairBits + PairBits);
        bits.WriteBits(FilterLevel, LevelBits);
        bits.WriteBits(0, TripleBits);
        bits.WriteFlag(DeltaEnabled);
        if (DeltaEnabled)
        {
            bits.WriteFlag(DeltaUpdate);
            for (var slot = 0; DeltaUpdate && slot < FilterDeltaSlots; slot++)
            {
                bits.WriteFlag(slot % PairBits == 0);
                if (slot % PairBits == 0)
                {
                    bits.WriteBits(0, LevelBits + 1);
                }
            }
        }

        bits.WriteBits(Quantizer, QuantizerBits);
        for (var slot = 0; slot < QuantizerDeltaSlots; slot++)
        {
            bits.WriteFlag(QuantizerDeltas);
            if (QuantizerDeltas)
            {
                bits.WriteBits(0, QuantizerDeltaBits + 1);
            }
        }

        bits.WriteFlag(Segmentation);
    }
}
