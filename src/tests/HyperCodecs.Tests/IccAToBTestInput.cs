// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;

namespace HyperCodecs.Tests;

/// <summary>Writes original ICC v4 test pipelines with an analytically predictable colour lookup table.</summary>
internal static class IccAToBTestInput
{
    /// <summary>The stored byte precision and channel layout for the colour lookup table.</summary>
    private const int GridHeader = 20;

    /// <summary>The size of a curveType with no samples.</summary>
    private const int Identity = 12;

    /// <summary>The size of a gamma-only parametricCurveType.</summary>
    private const int Gamma = 16;

    /// <summary>The size of a sampled curveType with three samples and padding.</summary>
    private const int Sampled = 20;

    /// <summary>The offset of the profile connection space channel count.</summary>
    private const int OutputsOffset = 9;

    /// <summary>The position of the B curves after the header.</summary>
    private const int BCurveOffset = 32;

    /// <summary>The position following the B set.</summary>
    private const int AfterB = BCurveOffset + Gamma + Identity + Identity;

    /// <summary>The byte length of the three matrix rows and translations.</summary>
    private const int MatrixLength = 48;

    /// <summary>The byte length of the M curves.</summary>
    private const int MLength = Identity + Sampled + Identity;

    /// <summary>The number of profile connection space channels.</summary>
    private const int Outputs = IccLookupTestInput.Outputs;

    /// <summary>The number of device channels with a colour lookup table.</summary>
    private const int Channels = IccLookupTestInput.Channels;

    /// <summary>The number of entries in each precision of the colour lookup table.</summary>
    private const int GridCodes = 24 * Outputs;

    /// <summary>The position of the B curve's offset field.</summary>
    private const byte FirstOffsetField = 12;

    /// <summary>Gets the header positions of the B, matrix, M, colour lookup table and A offsets.</summary>
    internal static ReadOnlySpan<byte> StageFields => [
        FirstOffsetField,
        FirstOffsetField + sizeof(uint),
        FirstOffsetField + sizeof(ulong),
        FirstOffsetField + sizeof(ulong) + sizeof(uint),
        FirstOffsetField + sizeof(ulong) + sizeof(ulong),
    ];

    /// <summary>Creates a cyan-magenta-yellow-black pipeline with variable grid geometry and optional matrix stages.</summary>
    /// <param name="wide">Whether the colour lookup table stores 16-bit values.</param>
    /// <param name="matrix">Whether to include the M curves and affine matrix.</param>
    /// <param name="lab">Whether the profile connection space encodes neutral Lab.</param>
    /// <returns>The complete ICC file.</returns>
    internal static byte[] Create(bool wide, bool matrix, bool lab)
    {
        var precision = wide ? sizeof(ushort) : 1;
        var gridOffset = matrix ? AfterB + MatrixLength + MLength : AfterB;
        var inputOffset = gridOffset + GridHeader + (GridCodes * precision);
        var profile = IccLookupTestInput.CreateProfile(inputOffset + Gamma + (Identity * Outputs), "CMYK"u8, lab);
        var tag = profile.AsSpan(IccLookupTestInput.TagOffset);
        WriteHeader(tag, Channels, matrix, gridOffset, inputOffset);
        WriteCurves(tag[inputOffset..], square: !lab, Channels);
        WriteCurves(tag[BCurveOffset..], square: !lab, Outputs);
        WriteGrid(tag[gridOffset..inputOffset], precision, lab);
        return profile;
    }

    /// <summary>Creates a three-channel tag with no A curves or colour lookup table.</summary>
    /// <param name="matrix">Whether the tag includes matrix and M stages.</param>
    /// <returns>The complete ICC file.</returns>
    internal static byte[] CreateRedGreenBlue(bool matrix)
    {
        var length = matrix ? AfterB + MatrixLength + MLength : AfterB;
        var profile = IccLookupTestInput.CreateProfile(length, "RGB "u8, lab: false);
        var tag = profile.AsSpan(IccLookupTestInput.TagOffset);
        WriteHeader(tag, Outputs, matrix, 0, 0);
        WriteCurves(tag[BCurveOffset..], square: true, Outputs);
        return profile;
    }

    /// <summary>Writes the tag header and, when present, the M curves and matrix.</summary>
    /// <param name="tag">The ICC payload.</param>
    /// <param name="inputs">The device colour channel count.</param>
    /// <param name="matrix">Whether to write the M curves and matrix.</param>
    /// <param name="grid">The colour lookup table start, or zero.</param>
    /// <param name="input">The A curve start, or zero.</param>
    private static void WriteHeader(Span<byte> tag, byte inputs, bool matrix, int grid, int input)
    {
        "mAB "u8.CopyTo(tag);
        tag[OutputsOffset - 1] = inputs;
        tag[OutputsOffset] = Outputs;
        ReadOnlySpan<int> offsets = [BCurveOffset, matrix ? AfterB : 0, matrix ? AfterB + MatrixLength : 0, grid, input];
        for (var index = 0; index < offsets.Length; index++)
        {
            BinaryPrimitives.WriteInt32BigEndian(tag[StageFields[index]..], offsets[index]);
        }

        if (matrix)
        {
            WriteMatrix(tag[AfterB..]);
        }
    }

    /// <summary>Writes a matrix that adds offsets and M curves that double the second lane.</summary>
    /// <param name="stage">The concatenated matrix and M stages.</param>
    private static void WriteMatrix(Span<byte> stage)
    {
        const int One = 0x10000;
        const int Eighth = One / 8;
        const int ThirdCurve = MatrixLength + Identity + Sampled;
        ReadOnlySpan<int> entries = [One, 0, 0, 0, One, 0, 0, 0, One, Eighth, 0, -Eighth];
        for (var index = 0; index < entries.Length; index++)
        {
            BinaryPrimitives.WriteInt32BigEndian(stage[(index * sizeof(int))..], entries[index]);
        }

        var curves = stage[MatrixLength..];
        "curv"u8.CopyTo(curves);
        var middle = curves[Identity..];
        "curv"u8.CopyTo(middle);
        BinaryPrimitives.WriteUInt32BigEndian(middle[(Identity - sizeof(uint))..], Outputs);
        BinaryPrimitives.WriteUInt16BigEndian(middle[(Identity + sizeof(ushort))..], ushort.MaxValue);
        BinaryPrimitives.WriteUInt16BigEndian(middle[(Sampled - sizeof(uint))..], ushort.MaxValue);
        "curv"u8.CopyTo(stage[ThirdCurve..]);
    }

    /// <summary>Writes a set with an optional square curve in the first channel.</summary>
    /// <param name="stage">The storage for the curves.</param>
    /// <param name="square">Whether to square the first input.</param>
    /// <param name="count">The number of curves to write.</param>
    private static void WriteCurves(Span<byte> stage, bool square, int count)
    {
        if (square)
        {
            const int Squared = 0x20000;
            "para"u8.CopyTo(stage);
            BinaryPrimitives.WriteInt32BigEndian(stage[Identity..], Squared);
            stage = stage[Gamma..];
            count--;
        }

        for (var index = 0; index < count; index++)
        {
            "curv"u8.CopyTo(stage[(index * Identity)..]);
        }
    }

    /// <summary>Writes the 3-by-2-by-2-by-2 grid in last-input-fastest order.</summary>
    /// <param name="grid">The colour lookup table element.</param>
    /// <param name="precision">The number of bytes in each sample.</param>
    /// <param name="lab">Whether to write neutral Lab chroma.</param>
    private static void WriteGrid(Span<byte> grid, int precision, bool lab)
    {
        const int PrecisionOffset = GridHeader - sizeof(uint);
        const int CyanShift = 3;
        const int MagentaShift = 2;
        const int CyanStep = 20;
        const int BlackStep = 16;
        const int MagentaStep = 51;
        const int YellowStep = 55;
        const int Neutral = 128;
        const int Endpoints = 2;
        ReadOnlySpan<byte> sizes = [Outputs, Endpoints, Endpoints, Endpoints];
        sizes.CopyTo(grid);
        grid[PrecisionOffset] = (byte)precision;
        for (var node = 0; node < GridCodes / Outputs; node++)
        {
            var values = grid[(GridHeader + (node * Outputs * precision))..];
            WriteCode(values, precision, ((node >> CyanShift) * CyanStep) + ((node & 1) * BlackStep));
            WriteCode(values[precision..], precision, lab ? Neutral : ((node >> MagentaShift) & 1) * MagentaStep);
            WriteCode(values[(precision + precision)..], precision, lab ? Neutral : ((node >> 1) & 1) * YellowStep);
        }
    }

    /// <summary>Writes an 8-bit value normalized to the selected colour lookup table precision.</summary>
    /// <param name="destination">The location of the sample.</param>
    /// <param name="precision">The number of storage bytes.</param>
    /// <param name="code">The normalized 8-bit value.</param>
    private static void WriteCode(Span<byte> destination, int precision, int code)
    {
        if (precision == 1)
        {
            destination[0] = (byte)code;
        }
        else
        {
            const int WideFactor = ushort.MaxValue / byte.MaxValue;
            BinaryPrimitives.WriteUInt16BigEndian(destination, (ushort)(code * WideFactor));
        }
    }
}
