// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;
using HyperCodecs.Bits;

namespace HyperCodecs.H264;

/// <summary>Reads the macroblocks of intra slices coded with CAVLC and has them reconstructed.</summary>
[DebuggerDisplay("H264IntraSliceDecoder")]
internal sealed class H264IntraSliceDecoder
{
    /// <summary>The largest chroma prediction mode.</summary>
    private const int MaxChromaMode = 3;

    /// <summary>Makes the samples of the macroblocks.</summary>
    private readonly H264IntraReconstructor _reconstructor = new();

    /// <summary>The picture being decoded.</summary>
    private H264Picture? _picture;

    /// <summary>The picture parameter set.</summary>
    private H264PictureParameterSet? _pictureParameterSet;

    /// <summary>The number of the slice being decoded.</summary>
    private int _slice;

    /// <summary>The macroblock being decoded.</summary>
    private H264CurrentMacroblock? _macroblock;

    /// <summary>The luma quantiser of the macroblock before.</summary>
    private int _quantizer;

    /// <summary>Gets or sets the luma quantiser of the macroblock before.</summary>
    internal int Quantiser
    {
        get => _quantizer;
        set => _quantizer = value;
    }

    /// <summary>Gets the macroblock being decoded.</summary>
    private H264CurrentMacroblock Macroblock => RequiredState.Value(_macroblock);

    /// <summary>Gets the picture parameter set.</summary>
    private H264PictureParameterSet PictureParameterSet => RequiredState.Value(_pictureParameterSet);

    /// <summary>Gets the picture being decoded.</summary>
    private H264Picture Picture => RequiredState.Value(_picture);

    /// <summary>Points the decoder at a slice, so one object serves every slice of a worker.</summary>
    /// <param name="picture">The picture to decode into.</param>
    /// <param name="pictureParameterSet">The picture parameter set.</param>
    /// <param name="scale">The level scale factors.</param>
    /// <param name="slice">The number of the slice.</param>
    /// <param name="startingQuantizer">The quantiser the slice starts from.</param>
    /// <param name="macroblock">The macroblock to decode into, which the decoder keeps from slice to slice.</param>
    internal void Bind(H264Picture picture, H264PictureParameterSet pictureParameterSet, H264LevelScale scale, int slice, int startingQuantizer, H264CurrentMacroblock macroblock)
    {
        _macroblock = macroblock;
        _picture = picture;
        _pictureParameterSet = pictureParameterSet;
        _reconstructor.Bind(picture, pictureParameterSet, scale);
        _slice = slice;
        _quantizer = startingQuantizer;
    }

    /// <summary>Decodes the macroblocks of a slice.</summary>
    /// <param name="rawByteSequencePayload">The payload of the slice's NAL unit.</param>
    /// <param name="dataBit">The bit index where the slice data starts.</param>
    /// <param name="firstMacroblock">The address of the slice's first macroblock.</param>
    /// <exception cref="InvalidDataException">The slice data is damaged.</exception>
    /// <exception cref="NotSupportedException">The slice uses a feature this decoder does not read.</exception>
    internal void Decode(ReadOnlySpan<byte> rawByteSequencePayload, long dataBit, int firstMacroblock)
    {
        var reader = new MostSignificantBitReader(rawByteSequencePayload);
        reader.Seek(dataBit);
        var stop = ExponentialGolomb.StopBit(rawByteSequencePayload);
        var total = Picture.MacroblockWidth * Picture.MacroblockHeight;
        var address = firstMacroblock;
        do
        {
            if (address >= total)
            {
                throw new InvalidDataException("An H.264 slice has more macroblocks than the picture.");
            }

            DecodeMacroblock(ref reader, address, (int)ExponentialGolomb.ReadUnsigned(ref reader));
            H264Deblocking.MacroblockDecoded(Picture, address);
            address++;
        }
        while (ExponentialGolomb.MoreData(reader.BitPosition, stop) && !reader.IsOverrun);
        if (reader.IsOverrun)
        {
            throw new InvalidDataException("An H.264 slice is cut short.");
        }
    }

    /// <summary>Reads and reconstructs one macroblock whose mb_type has been read.</summary>
    /// <param name="reader">The bits.</param>
    /// <param name="address">The macroblock's address.</param>
    /// <param name="type">The macroblock type, 0 to 25 as in an I slice.</param>
    /// <exception cref="InvalidDataException">The macroblock is damaged.</exception>
    /// <exception cref="NotSupportedException">The macroblock uses a feature this decoder does not read.</exception>
    internal void DecodeMacroblock(ref MostSignificantBitReader reader, int address, int type)
    {
        var macroblock = Macroblock;
        macroblock.Address = address;
        macroblock.X = address % Picture.MacroblockWidth;
        macroblock.Y = address / Picture.MacroblockWidth;
        macroblock.ClearCoefficients();
        Picture.SliceOfMacroblock[address] = _slice;
        Array.Clear(Picture.Counts, address * H264Picture.CountsPerMacroblock, H264Picture.CountsPerMacroblock);
        Picture.ClearMotion(address);
        macroblock.Neighbours = H264Availability.ForIntra(Picture, macroblock.X, macroblock.Y, _slice, PictureParameterSet.ConstrainedIntraPrediction);
        if (type > H264IntraMacroblockType.PulseCodeModulation)
        {
            throw new InvalidDataException("An H.264 macroblock type is not valid for an intra slice.");
        }

        if (type == H264IntraMacroblockType.PulseCodeModulation)
        {
            H264PulseCodeModulationSamples.Read(Picture, macroblock, ref reader);
            return;
        }

        ReadHeader(ref reader, type);
        Picture.Kinds[address] = macroblock.Kind;
        if (macroblock.Kind == H264MacroblockKind.Intra16x16 || macroblock.CodedBlockPatternLuma != 0 || macroblock.CodedBlockPatternChroma != 0)
        {
            _quantizer = H264Layout.NextQuantizer(_quantizer, ExponentialGolomb.ReadSigned(ref reader));
            H264ContextAdaptiveVariableLengthCodingResidual.Read(ref reader, Picture, macroblock, _slice);
        }

        Picture.Quantiser[address] = (sbyte)_quantizer;
        _reconstructor.Reconstruct(macroblock, _quantizer);
    }

    /// <summary>Reads the chroma prediction mode.</summary>
    /// <param name="reader">The bits.</param>
    /// <returns>The mode.</returns>
    /// <exception cref="InvalidDataException">The mode is not valid.</exception>
    private static int ReadChromaMode(ref MostSignificantBitReader reader)
    {
        var mode = (int)ExponentialGolomb.ReadUnsigned(ref reader);
        return mode <= MaxChromaMode ? mode : throw new InvalidDataException("An H.264 chroma prediction mode is not valid.");
    }

    /// <summary>Reads the macroblock header that follows the macroblock type.</summary>
    /// <param name="reader">The bits.</param>
    /// <param name="type">The macroblock type.</param>
    private void ReadHeader(ref MostSignificantBitReader reader, int type)
    {
        if (type == H264IntraMacroblockType.IntraNxN)
        {
            ReadIntra4x4(ref reader);
            return;
        }

        H264IntraMacroblockType.ApplyIntra16x16(Picture, Macroblock, type);
        Macroblock.ChromaMode = ReadChromaMode(ref reader);
    }

    /// <summary>Reads the macroblock header of an Intra 4x4 macroblock: the prediction modes and the coded block pattern.</summary>
    /// <param name="reader">The bits.</param>
    /// <exception cref="InvalidDataException">The coded block pattern is not valid.</exception>
    private void ReadIntra4x4(ref MostSignificantBitReader reader)
    {
        var macroblock = Macroblock;
        macroblock.Kind = H264MacroblockKind.Intra4x4;
        macroblock.Transform8x8 = PictureParameterSet.Transform8x8 && reader.ReadBit();
        Picture.Transform8x8[macroblock.Address] = macroblock.Transform8x8;
        var blocks = macroblock.Transform8x8 ? H264IntraModes.Blocks8x8 : H264Layout.LumaBlocks;
        for (var block = 0; block < blocks; block++)
        {
            var predicted = H264IntraModes.Predict(Picture, macroblock, block);
            var mode = predicted;
            if (!reader.ReadBit())
            {
                var remaining = (int)reader.Read(H264Layout.RemainingModeBits);
                mode = remaining < predicted ? remaining : remaining + 1;
            }

            H264IntraModes.Store(Picture, macroblock, block, mode);
        }

        macroblock.ChromaMode = ReadChromaMode(ref reader);
        var code = (int)ExponentialGolomb.ReadUnsigned(ref reader);
        if (code > H264CodedBlockPattern.MaxCodeNumber)
        {
            throw new InvalidDataException("An H.264 coded block pattern is not valid.");
        }

        var pattern = H264CodedBlockPattern.Lookup(code, true);
        macroblock.CodedBlockPatternLuma = pattern & H264CodedBlockPattern.LumaMask;
        macroblock.CodedBlockPatternChroma = pattern >> H264CodedBlockPattern.ChromaShift;
    }
}
