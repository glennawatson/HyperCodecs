// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using HyperCodecs.Images.Icc;

namespace HyperCodecs.Tests;

/// <summary>Writes original reverse ICC tags with independently predictable colour geometry.</summary>
internal static class IccOutputTestProfile
{
    /// <summary>The count of profile connection space inputs in a reverse lookup.</summary>
    private const int Inputs = IccLookupColorLookupTable.ProfileConnectionSpaceChannels;

    /// <summary>The byte count of one common ICC element header.</summary>
    private const int Element = IccProfileTagWriter.ElementHeaderBytes;

    /// <summary>The first B stage offset in a v4 lookup table.</summary>
    private const int BCurveOffset = 32;

    /// <summary>The end of a triplet with one square curve and two identity curves.</summary>
    private const int Curves = 40;

    /// <summary>The size of one identity curve.</summary>
    private const int Identity = 12;

    /// <summary>The size of a lookup table affine matrix.</summary>
    private const int Affine = 48;

    /// <summary>The size of the v4 colour lookup table prefix.</summary>
    private const int ColorLookupTableHeader = 20;

    /// <summary>The number of nodes in the v4 three-by-two-by-two grid.</summary>
    private const int ModernNodes = 12;

    /// <summary>The byte count of an ICC legacy tag with fixed table lengths.</summary>
    private const int LegacyHeader = 48;

    /// <summary>The byte offset of the first channel count in the lookup payload.</summary>
    private const int ChannelField = 8;

    /// <summary>Constructs a cyan-magenta-yellow-black or five-colour profile with both forward and reverse tables.</summary>
    /// <param name="modern">Whether to use the multi-stage v4 reverse tag.</param>
    /// <param name="wide">Whether the lookup writes 16-bit or 8-bit nodes.</param>
    /// <param name="lab">Whether the profile connection space is Lab.</param>
    /// <param name="channels">The output channel count.</param>
    /// <returns>The original ICC profile.</returns>
    internal static byte[] Create(bool modern, bool wide, bool lab, int channels)
    {
        var precision = wide ? sizeof(ushort) : 1;
        var reverse = modern ? CreateModern(precision, channels) : CreateLegacy(precision, channels);
        var forward = channels == IccDeviceSpace.InkChannels ? IccLookupTestInput.Create(wide, lab) : [];
        var device = channels == IccDeviceSpace.InkChannels ? "CMYK"u8 : "5CLR"u8;
        return Assemble(reverse, forward, device, lab);
    }

    /// <summary>Creates the legal curve-only reverse tag for a red-green-blue destination.</summary>
    /// <param name="lab">Whether the profile connection space is Lab.</param>
    /// <returns>The original red-green-blue profile with an unadorned B curve triplet.</returns>
    internal static byte[] CreateBOnly(bool lab)
    {
        var tag = new byte[BCurveOffset + (Inputs * Identity)];
        WriteModernHeader(tag, Inputs);
        for (var index = 0; index < Inputs; index++)
        {
            "curv"u8.CopyTo(tag.AsSpan(BCurveOffset + (index * Identity)));
        }

        return Assemble(tag, [], "RGB "u8, lab);
    }

    /// <summary>Constructs an ICC profile around the independent reverse and optional forward tags.</summary>
    /// <param name="reverse">The independently generated profile connection space-to-device tag.</param>
    /// <param name="forward">A legacy ICC file holding a forward tag, or empty.</param>
    /// <param name="device">The destination colour space signature.</param>
    /// <param name="lab">Whether to declare profile connection space Lab.</param>
    /// <returns>The profile containing the supplied tags.</returns>
    private static byte[] Assemble(ReadOnlySpan<byte> reverse, ReadOnlySpan<byte> forward, ReadOnlySpan<byte> device, bool lab)
    {
        const int PairTags = 2;
        var count = forward.IsEmpty ? PairTags : PairTags + 1;
        var template = IccLookupTestInput.CreateProfile(0, device, lab);
        var length = (int)IccProfileTagWriter.Align(reverse.Length);
        var forwardLength = forward.IsEmpty ? 0 : BinaryPrimitives.ReadInt32BigEndian(forward[(IccLookupTestInput.TagOffset - sizeof(int))..]);
        const int WhiteBytes = Element + IccProfileWriteElements.XyzBytes;
        var output = new byte[IccTagTable.EntriesOffset + (count * IccTagTable.EntryBytes) + length + (int)IccProfileTagWriter.Align(forwardLength) + WhiteBytes];
        template.AsSpan(0, IccTagTable.CountOffset).CopyTo(output);
        BinaryPrimitives.WriteInt32BigEndian(output, output.Length);
        var writer = new IccProfileTagWriter(output, count);
        reverse[Element..].CopyTo(writer.Append("B2A0"u8, reverse[..sizeof(uint)], reverse.Length - Element));
        if (!forward.IsEmpty)
        {
            var tag = forward.Slice(IccLookupTestInput.TagOffset, forwardLength);
            tag[Element..].CopyTo(writer.Append("A2B0"u8, tag[..sizeof(uint)], tag.Length - Element));
        }

        var white = writer.Append("wtpt"u8, "XYZ "u8, IccProfileWriteElements.XyzBytes);
        IccProfileWriteElements.WriteXyz(white, IccRenderingTestProfile.MediaWhite);
        return output;
    }

    /// <summary>Writes every reverse stage, with the square response used at distinct points in the pipeline.</summary>
    /// <param name="precision">The bytes in a colour lookup table code.</param>
    /// <param name="outputs">The output device channel count.</param>
    /// <returns>The complete lutBToAType tag.</returns>
    private static byte[] CreateModern(int precision, int outputs)
    {
        const int MatrixOffset = BCurveOffset + Curves;
        const int MiddleOffset = MatrixOffset + Affine;
        const int GridOffset = MiddleOffset + Curves;
        var colorLookupTableLength = ModernNodes * outputs * precision;
        var outputOffset = (int)IccProfileTagWriter.Align(GridOffset + ColorLookupTableHeader + colorLookupTableLength);
        var tag = new byte[outputOffset + Curves + ((outputs - Inputs) * Identity)];
        WriteModernHeader(tag, outputs);
        const int FirstOffsetField = 12;
        ReadOnlySpan<int> offsets = [MatrixOffset, MiddleOffset, GridOffset, outputOffset];
        for (var index = 0; index < offsets.Length; index++)
        {
            BinaryPrimitives.WriteInt32BigEndian(tag.AsSpan(FirstOffsetField + ((index + 1) * sizeof(int))), offsets[index]);
        }

        WriteCurves(tag.AsSpan(BCurveOffset), Inputs);
        WriteMatrix(tag.AsSpan(MatrixOffset, Affine));
        WriteCurves(tag.AsSpan(MiddleOffset), Inputs);
        WriteCurves(tag.AsSpan(outputOffset), outputs);
        var colorLookupTable = tag.AsSpan(GridOffset, ColorLookupTableHeader + colorLookupTableLength);
        const byte EndpointCount = 2;
        colorLookupTable[0] = Inputs;
        colorLookupTable[1] = EndpointCount;
        colorLookupTable[Inputs - 1] = EndpointCount;
        colorLookupTable[ColorLookupTableHeader - sizeof(int)] = (byte)precision;
        WriteGrid(colorLookupTable[ColorLookupTableHeader..], precision, outputs, ModernNodes);
        return tag;
    }

    /// <summary>Writes the common lutBToAType header and mandatory B curve offset.</summary>
    /// <param name="tag">The reverse stage storage.</param>
    /// <param name="outputs">The number of device channels.</param>
    private static void WriteModernHeader(Span<byte> tag, int outputs)
    {
        "mBA "u8.CopyTo(tag);
        tag[ChannelField] = Inputs;
        tag[ChannelField + 1] = (byte)outputs;
        BinaryPrimitives.WriteInt32BigEndian(tag[(ChannelField + sizeof(int))..], BCurveOffset);
    }

    /// <summary>Writes a legacy lookup with identity tone tables and a two-point grid.</summary>
    /// <param name="precision">The bytes in each entry.</param>
    /// <param name="outputs">The device channel count.</param>
    /// <returns>The complete lut8Type or lut16Type tag.</returns>
    private static byte[] CreateLegacy(int precision, int outputs)
    {
        const int Points = 2;
        const int Nodes = 1 << Inputs;
        var wide = precision != 1;
        var header = wide ? LegacyHeader + sizeof(int) : LegacyHeader;
        var samples = wide ? Points : byte.MaxValue + 1;
        var table = samples * precision;
        var grid = Nodes * outputs * precision;
        var tag = new byte[header + ((Inputs + outputs) * table) + grid];
        (wide ? "mft2"u8 : "mft1"u8).CopyTo(tag);
        tag[ChannelField] = Inputs;
        tag[ChannelField + 1] = (byte)outputs;
        tag[ChannelField + sizeof(ushort)] = Points;
        WriteMatrix(tag.AsSpan(LegacyHeader - (Inputs * Inputs * sizeof(int)), Inputs * Inputs * sizeof(int)));
        if (wide)
        {
            BinaryPrimitives.WriteUInt16BigEndian(tag.AsSpan(LegacyHeader), Points);
            BinaryPrimitives.WriteUInt16BigEndian(tag.AsSpan(LegacyHeader + sizeof(ushort)), Points);
        }

        var data = tag.AsSpan(header);
        WriteIdentityTables(data[..(Inputs * table)], table, precision);
        WriteGrid(data.Slice(Inputs * table, grid), precision, outputs, Nodes);
        WriteIdentityTables(data[((Inputs * table) + grid)..], table, precision);
        return tag;
    }

    /// <summary>Writes identity matrix coefficients and, for the affine tag only, a positive X bias.</summary>
    /// <param name="matrix">The exact bytes of the matrix stage.</param>
    private static void WriteMatrix(Span<byte> matrix)
    {
        const int One = 0x10000;
        const int Bias = One / 8;
        for (var lane = 0; lane < Inputs; lane++)
        {
            BinaryPrimitives.WriteInt32BigEndian(matrix[((lane * (Inputs + 1)) * sizeof(int))..], One);
        }

        if (matrix.Length == Affine)
        {
            BinaryPrimitives.WriteInt32BigEndian(matrix[(Inputs * Inputs * sizeof(int))..], Bias);
        }
    }

    /// <summary>Writes a square first curve and identity curves for the remaining channels.</summary>
    /// <param name="data">The stage starting at the first curve.</param>
    /// <param name="channels">The count of curves in this stage.</param>
    private static void WriteCurves(Span<byte> data, int channels)
    {
        const int Squared = 0x20000;
        "para"u8.CopyTo(data);
        BinaryPrimitives.WriteInt32BigEndian(data[Identity..], Squared);
        var rest = data[(Identity + sizeof(int))..];
        for (var index = 1; index < channels; index++)
        {
            "curv"u8.CopyTo(rest[((index - 1) * Identity)..]);
        }
    }

    /// <summary>Writes a grid whose channels depend on distinct grid axes.</summary>
    /// <param name="grid">The complete colour lookup table sample storage.</param>
    /// <param name="precision">The byte width of each code.</param>
    /// <param name="outputs">The number of device channels.</param>
    /// <param name="points">The total number of nodes.</param>
    private static void WriteGrid(Span<byte> grid, int precision, int outputs, int points)
    {
        const int Step = 64;
        const int Base = 16;
        const int InkBase = 128;
        const int XShift = 2;
        var steps = (points >> XShift) - 1;
        Span<int> codes = stackalloc int[IccDeviceSpace.InkChannels + 1];
        for (var node = 0; node < points; node++)
        {
            var x = (node >> XShift) * Step / steps;
            codes[0] = Base + x;
            codes[1] = ((node >> 1) & 1) * Step;
            codes[Inputs - 1] = (node & 1) * Step;
            codes[Inputs] = InkBase + x;
            codes[^1] = (node & 1) * x * Base / Step;
            for (var channel = 0; channel < outputs; channel++)
            {
                WriteCode(grid, precision, codes[channel]);
                grid = grid[precision..];
            }
        }
    }

    /// <summary>Writes evenly spaced identity samples for one or more legacy tone curves.</summary>
    /// <param name="data">The table storage beginning at the first sample.</param>
    /// <param name="stride">The length of each table in bytes.</param>
    /// <param name="precision">The bytes in one sample.</param>
    private static void WriteIdentityTables(Span<byte> data, int stride, int precision)
    {
        var entries = stride / precision;
        for (var offset = 0; offset < data.Length; offset += stride)
        {
            for (var index = 0; index < entries; index++)
            {
                WriteCode(data[(offset + (index * precision))..], precision, index * byte.MaxValue / (entries - 1));
            }
        }
    }

    /// <summary>Writes an exact normalized byte number at either precision.</summary>
    /// <param name="data">The start of the output code.</param>
    /// <param name="precision">The bytes in one sample.</param>
    /// <param name="value">The normalized byte number.</param>
    private static void WriteCode(Span<byte> data, int precision, int value)
    {
        if (precision == 1)
        {
            data[0] = (byte)value;
            return;
        }

        const int Factor = ushort.MaxValue / byte.MaxValue;
        BinaryPrimitives.WriteUInt16BigEndian(data, (ushort)(value * Factor));
    }
}
