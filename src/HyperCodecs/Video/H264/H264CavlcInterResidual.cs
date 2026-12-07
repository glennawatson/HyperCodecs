// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;
using HyperCodecs.Bits;

namespace HyperCodecs.H264;

/// <summary>Reads the coded block pattern, quantiser change and residual of an inter macroblock coded with CAVLC, and adds the residual to its prediction.</summary>
[DebuggerDisplay("H264CavlcInterResidual: qp {Qp}")]
internal sealed class H264CavlcInterResidual
{
    /// <summary>The picture being decoded.</summary>
    private H264Picture _picture = null!;

    /// <summary>The macroblock being decoded.</summary>
    private H264CurrentMb _macroblock = null!;

    /// <summary>The number of the slice.</summary>
    private int _slice;

    /// <summary>Whether the pictures may use the 8x8 transform.</summary>
    private bool _transform8x8Allowed;

    /// <summary>Makes the samples of the macroblocks.</summary>
    private H264IntraReconstructor _reconstructor = null!;

    /// <summary>Gets or sets the luma quantiser of the macroblock before.</summary>
    internal int Qp { get; set; }

    /// <summary>Points the reader at a slice, so one object serves every slice of a worker.</summary>
    /// <param name="picture">The picture to decode into.</param>
    /// <param name="macroblock">The macroblock being decoded.</param>
    /// <param name="slice">The number of the slice.</param>
    /// <param name="reconstructor">Makes the samples of the macroblocks.</param>
    /// <param name="transform8x8Allowed">Whether the pictures may use the 8x8 transform.</param>
    internal void Bind(H264Picture picture, H264CurrentMb macroblock, int slice, H264IntraReconstructor reconstructor, bool transform8x8Allowed)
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
    internal void Read(ref MsbBitReader reader, bool allow8x8)
    {
        var code = (int)ExpGolomb.ReadUe(ref reader);
        if (code > H264CodedBlockPattern.MaxCodeNumber)
        {
            throw new InvalidDataException("An H.264 coded block pattern is not valid.");
        }

        var pattern = H264CodedBlockPattern.Lookup(code, false);
        _macroblock.CbpLuma = pattern & H264CodedBlockPattern.LumaMask;
        _macroblock.CbpChroma = pattern >> H264CodedBlockPattern.ChromaShift;
        if (pattern != 0)
        {
            if (_transform8x8Allowed && allow8x8 && _macroblock.CbpLuma != 0)
            {
                _macroblock.Transform8x8 = reader.ReadBit();
                _picture.Transform8x8[_macroblock.Address] = _macroblock.Transform8x8;
            }

            Qp = (Qp + ExpGolomb.ReadSe(ref reader) + H264Layout.QpRange) % H264Layout.QpRange;
            H264CavlcResidual.Read(ref reader, _picture, _macroblock, _slice);
            _reconstructor.AddInterResidual(_macroblock, Qp);
        }

        _picture.Qp[_macroblock.Address] = (sbyte)Qp;
    }
}
