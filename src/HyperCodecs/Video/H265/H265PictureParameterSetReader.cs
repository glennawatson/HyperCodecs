// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Bits;

namespace HyperCodecs.H265;

/// <summary>Reads picture parameter sets (7.3.2.3).</summary>
internal static class H265PictureParameterSetReader
{
    /// <summary>The largest picture parameter set number.</summary>
    private const int MaximumIdentifier = 63;

    /// <summary>The largest sequence parameter set number.</summary>
    private const int MaximumSequenceParameterSetIdentifier = 15;

    /// <summary>The bits of the number of reserved slice header bits.</summary>
    private const int ExtraBitsBits = 3;

    /// <summary>The quantiser every slice starts from before the coded offset.</summary>
    private const int BaseQuantiser = 26;

    /// <summary>The offset added to the coded parallel merge level.</summary>
    private const int ParallelMergeBase = 2;

    /// <summary>The offset added to the coded smallest transform skip size.</summary>
    private const int TransformSkipBase = 2;

    /// <summary>The most tile columns or rows a picture may have.</summary>
    private const int MaximumTiles = 20;

    /// <summary>The most entries a chroma quantiser offset list may have.</summary>
    private const int MaximumOffsetList = 6;

    /// <summary>The bits of the extension flags that follow the first four.</summary>
    private const int ExtensionBits = 4;

    /// <summary>The largest reference picture count in a list.</summary>
    private const int MaximumReferenceIndex = 15;

    /// <summary>Reads a picture parameter set.</summary>
    /// <param name="rawByteSequencePayload">The payload of the NAL unit, without its header and emulation prevention bytes.</param>
    /// <returns>The set.</returns>
    /// <exception cref="InvalidDataException">The set is damaged.</exception>
    /// <exception cref="NotSupportedException">The set uses a feature this decoder does not read.</exception>
    internal static H265PictureParameterSet Read(ReadOnlySpan<byte> rawByteSequencePayload)
    {
        var reader = new MostSignificantBitReader(rawByteSequencePayload);
        var identifier = (int)ExponentialGolomb.ReadUnsigned(ref reader);
        var sequenceParameterSetIdentifier = (int)ExponentialGolomb.ReadUnsigned(ref reader);
        var dependent = reader.ReadBit();
        var outputFlag = reader.ReadBit();
        var extraBits = (int)reader.Read(ExtraBitsBits);
        var signHiding = reader.ReadBit();
        var cabacInitialization = reader.ReadBit();
        var listZeroCount = 1 + (int)ExponentialGolomb.ReadUnsigned(ref reader);
        var listOneCount = 1 + (int)ExponentialGolomb.ReadUnsigned(ref reader);
        var initialQuantizer = BaseQuantiser + ExponentialGolomb.ReadSigned(ref reader);
        var constrained = reader.ReadBit();
        var transformSkip = reader.ReadBit();
        var quantization = ReadQuantization(ref reader, initialQuantizer, out var sliceChroma, out var weighted);
        var transformQuantization = reader.ReadBit();
        var tiles = ReadTiles(ref reader, out var sync);
        var loopFilter = reader.ReadBit();
        var deblocking = ReadDeblocking(ref reader);
        var scaling = reader.ReadBit() ? H265ScalingLists.Read(ref reader) : null;
        var listsModification = reader.ReadBit();
        var parallelMerge = ParallelMergeBase + (int)ExponentialGolomb.ReadUnsigned(ref reader);
        var headerExtension = reader.ReadBit();
        var range = ReadExtensions(ref reader, transformSkip);
        var flags = new H265PictureParameterSetFlags(
            dependent,
            outputFlag,
            signHiding,
            cabacInitialization,
            constrained,
            transformSkip,
            sliceChroma,
            weighted.Prediction,
            weighted.BidirectionalPrediction,
            transformQuantization,
            sync,
            loopFilter,
            listsModification,
            headerExtension);
        var pictureParameterSet = new H265PictureParameterSet(
            identifier,
            sequenceParameterSetIdentifier,
            flags,
            extraBits,
            listZeroCount,
            listOneCount,
            quantization,
            tiles,
            deblocking,
            scaling,
            parallelMerge,
            range);
        Validate(pictureParameterSet, reader.IsOverrun);
        return pictureParameterSet;
    }

    /// <summary>Reads the quantiser settings and the weighted prediction flags that sit among them.</summary>
    /// <param name="reader">The bits.</param>
    /// <param name="initialQuantizer">The initial quantiser.</param>
    /// <param name="sliceChroma">Receives whether slice headers carry chroma quantiser offsets.</param>
    /// <param name="weighted">Receives the weighted prediction flags.</param>
    /// <returns>The settings.</returns>
    private static H265PictureParameterSetQuantization ReadQuantization(ref MostSignificantBitReader reader, int initialQuantizer, out bool sliceChroma, out H265WeightedFlags weighted)
    {
        var deltaEnabled = reader.ReadBit();
        var depth = deltaEnabled ?(int)ExponentialGolomb.ReadUnsigned(ref reader) : 0;
        var chromaBlue = ExponentialGolomb.ReadSigned(ref reader);
        var chromaRed = ExponentialGolomb.ReadSigned(ref reader);
        sliceChroma = reader.ReadBit();
        weighted = new(reader.ReadBit(), reader.ReadBit());
        return new(initialQuantizer, deltaEnabled, depth, chromaBlue, chromaRed);
    }

    /// <summary>Reads the tile layout and the entropy coding sync flag that precedes it.</summary>
    /// <param name="reader">The bits.</param>
    /// <param name="sync">Receives the entropy coding sync flag.</param>
    /// <returns>The tile layout.</returns>
    /// <exception cref="InvalidDataException">The layout has too many tiles.</exception>
    private static H265TileSpec ReadTiles(ref MostSignificantBitReader reader, out bool sync)
    {
        var enabled = reader.ReadBit();
        sync = reader.ReadBit();
        if (!enabled)
        {
            return new(false, 1, 1, true, [], [], true);
        }

        var columns = 1 + (int)ExponentialGolomb.ReadUnsigned(ref reader);
        var rows = 1 + (int)ExponentialGolomb.ReadUnsigned(ref reader);
        if (columns > MaximumTiles || rows > MaximumTiles)
        {
            throw new InvalidDataException("The H.265 picture parameter set has too many tiles.");
        }

        var uniform = reader.ReadBit();
        var widths = new int[uniform ? 0 : columns - 1];
        var heights = new int[uniform ? 0 : rows - 1];
        for (var index = 0; index < widths.Length; index++)
        {
            widths[index] = 1 + (int)ExponentialGolomb.ReadUnsigned(ref reader);
        }

        for (var outerIndex = 0; outerIndex < heights.Length; outerIndex++)
        {
            heights[outerIndex] = 1 + (int)ExponentialGolomb.ReadUnsigned(ref reader);
        }

        return new(true, columns, rows, uniform, widths, heights, reader.ReadBit());
    }

    /// <summary>Reads the deblocking filter settings.</summary>
    /// <param name="reader">The bits.</param>
    /// <returns>The settings.</returns>
    private static H265PictureParameterSetDeblocking ReadDeblocking(ref MostSignificantBitReader reader)
    {
        if (!reader.ReadBit())
        {
            return default;
        }

        var overrideEnabled = reader.ReadBit();
        var disabled = reader.ReadBit();
        var beta = 0;
        var clippingThreshold = 0;
        if (!disabled)
        {
            beta = ExponentialGolomb.ReadSigned(ref reader);
            clippingThreshold = ExponentialGolomb.ReadSigned(ref reader);
        }

        return new(overrideEnabled, disabled, beta, clippingThreshold);
    }

    /// <summary>Reads the extension flags and the range extension.</summary>
    /// <param name="reader">The bits.</param>
    /// <param name="transformSkip">Whether transform skip is enabled, which decides whether the range extension carries a size.</param>
    /// <returns>The range settings.</returns>
    /// <exception cref="NotSupportedException">The set uses an extension this decoder does not read.</exception>
    private static H265PictureParameterSetRange ReadExtensions(ref MostSignificantBitReader reader, bool transformSkip)
    {
        var none = new H265PictureParameterSetRange(TransformSkipBase, false, false, 0, [], [], 0, 0);
        if (!reader.ReadBit())
        {
            return none;
        }

        var range = reader.ReadBit();
        var multilayer = reader.ReadBit();
        var extension3d = reader.ReadBit();
        var screenContent = reader.ReadBit();
        reader.Skip(ExtensionBits);
        if (multilayer || extension3d || screenContent)
        {
            throw new NotSupportedException("Multilayer, 3D and screen content extensions of H.265 are not supported.");
        }

        return range ? ReadRangeExtension(ref reader, transformSkip) : none;
    }

    /// <summary>Reads the range extension.</summary>
    /// <param name="reader">The bits.</param>
    /// <param name="transformSkip">Whether transform skip is enabled.</param>
    /// <returns>The settings.</returns>
    /// <exception cref="InvalidDataException">The chroma offset list is too long.</exception>
    private static H265PictureParameterSetRange ReadRangeExtension(ref MostSignificantBitReader reader, bool transformSkip)
    {
        var skipSize = transformSkip ? TransformSkipBase + (int)ExponentialGolomb.ReadUnsigned(ref reader) : TransformSkipBase;
        var crossComponent = reader.ReadBit();
        var listEnabled = reader.ReadBit();
        var depth = 0;
        var chromaBlue = Array.Empty<int>();
        var chromaRed = Array.Empty<int>();
        if (listEnabled)
        {
            depth = (int)ExponentialGolomb.ReadUnsigned(ref reader);
            var length = 1 + (int)ExponentialGolomb.ReadUnsigned(ref reader);
            if (length > MaximumOffsetList)
            {
                throw new InvalidDataException("The H.265 chroma quantiser offset list is too long.");
            }

            chromaBlue = new int[length];
            chromaRed = new int[length];
            for (var index = 0; index < length; index++)
            {
                chromaBlue[index] = ExponentialGolomb.ReadSigned(ref reader);
                chromaRed[index] = ExponentialGolomb.ReadSigned(ref reader);
            }
        }

        var scaleLuma = (int)ExponentialGolomb.ReadUnsigned(ref reader);
        var scaleChroma = (int)ExponentialGolomb.ReadUnsigned(ref reader);
        return new(skipSize, crossComponent, listEnabled, depth, chromaBlue, chromaRed, scaleLuma, scaleChroma);
    }

    /// <summary>Checks the values of a set.</summary>
    /// <param name="pictureParameterSet">The set.</param>
    /// <param name="overrun">Whether the bits ran out.</param>
    /// <exception cref="InvalidDataException">A value is out of range.</exception>
    private static void Validate(H265PictureParameterSet pictureParameterSet, bool overrun)
    {
        if (overrun
            || pictureParameterSet.Identifier > MaximumIdentifier
            || pictureParameterSet.SequenceParameterSetIdentifier > MaximumSequenceParameterSetIdentifier
            || pictureParameterSet.NumberReferenceIndexL0Default > MaximumReferenceIndex
            || pictureParameterSet.NumberReferenceIndexL1Default > MaximumReferenceIndex)
        {
            throw new InvalidDataException("The H.265 picture parameter set is damaged or out of range.");
        }
    }
}
