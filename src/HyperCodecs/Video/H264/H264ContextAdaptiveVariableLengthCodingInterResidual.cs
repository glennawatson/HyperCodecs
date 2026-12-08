// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;
using HyperCodecs.Bits;

namespace HyperCodecs.H264;

/// <summary>Reads the coded block pattern, quantiser change and residual of an inter macroblock coded with CAVLC, and adds the residual to its prediction.</summary>
[DebuggerDisplay("H264ContextAdaptiveVariableLengthCodingInterResidual: quantiser {Quantiser}")]
internal sealed class H264ContextAdaptiveVariableLengthCodingInterResidual
{
    /// <summary>The picture being decoded.</summary>
    private H264Picture? _picture;

    /// <summary>The macroblock being decoded.</summary>
    private H264CurrentMacroblock? _macroblock;

    /// <summary>The number of the slice.</summary>
    private int _slice;

    /// <summary>Whether the pictures may use the 8x8 transform.</summary>
    private bool _transform8x8Allowed;

    /// <summary>Makes the samples of the macroblocks.</summary>
    private H264IntraReconstructor? _reconstructor;

    /// <summary>Gets or sets the luma quantiser of the macroblock before.</summary>
    internal int Quantiser { get; set; }

    /// <summary>Gets Makes the samples of the macroblocks.</summary>
    private H264IntraReconstructor Reconstructor => RequiredState.Value(_reconstructor);

    /// <summary>Gets the macroblock being decoded.</summary>
    private H264CurrentMacroblock Macroblock => RequiredState.Value(_macroblock);

    /// <summary>Gets the picture being decoded.</summary>
    private H264Picture Picture => RequiredState.Value(_picture);

    /// <summary>Points the reader at a slice, so one object serves every slice of a worker.</summary>
    /// <param name="picture">The picture to decode into.</param>
    /// <param name="macroblock">The macroblock being decoded.</param>
    /// <param name="slice">The number of the slice.</param>
    /// <param name="reconstructor">Makes the samples of the macroblocks.</param>
    /// <param name="transform8x8Allowed">Whether the pictures may use the 8x8 transform.</param>
    internal void Bind(H264Picture picture, H264CurrentMacroblock macroblock, int slice, H264IntraReconstructor reconstructor, bool transform8x8Allowed)
    {
        _picture = picture;
        _macroblock = macroblock;
        _slice = slice;
        _reconstructor = reconstructor;
        _transform8x8Allowed = transform8x8Allowed;
    }

    /// <summary>Reads the residual of the macroblock whose motion has been read, and adds it to the prediction.</summary>
    /// <param name="reader">The bits.</param>
    /// <param name="allow8x8">Whether every partition of the macroblock is at least 8x8, so it may use the 8x8 transform.</param>
    /// <exception cref="InvalidDataException">The coded block pattern is not valid.</exception>
    internal void Read(ref MostSignificantBitReader reader, bool allow8x8)
    {
        var code = (int)ExponentialGolomb.ReadUnsigned(ref reader);
        if (code > H264CodedBlockPattern.MaxCodeNumber)
        {
            throw new InvalidDataException("An H.264 coded block pattern is not valid.");
        }

        var pattern = H264CodedBlockPattern.Lookup(code, false);
        Macroblock.CodedBlockPatternLuma = pattern & H264CodedBlockPattern.LumaMask;
        Macroblock.CodedBlockPatternChroma = pattern >> H264CodedBlockPattern.ChromaShift;
        if (pattern != 0)
        {
            if (_transform8x8Allowed && allow8x8 && Macroblock.CodedBlockPatternLuma != 0)
            {
                Macroblock.Transform8x8 = reader.ReadBit();
                Picture.Transform8x8[Macroblock.Address] = Macroblock.Transform8x8;
            }

            Quantiser = H264Layout.NextQuantizer(Quantiser, ExponentialGolomb.ReadSigned(ref reader));
            H264ContextAdaptiveVariableLengthCodingResidual.Read(ref reader, Picture, Macroblock, _slice);
            Reconstructor.AddInterResidual(Macroblock, Quantiser);
        }

        Picture.Quantiser[Macroblock.Address] = (sbyte)Quantiser;
    }
}
