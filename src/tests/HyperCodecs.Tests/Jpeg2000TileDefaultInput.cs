// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>Assembles mixed-parameter tiles from the released grayscale codeword.</summary>
internal static class Jpeg2000TileDefaultInput
{
    /// <summary>The total length of the SOT marker and its fields, before other header markers.</summary>
    internal const int StartOfTilePartLength = (sizeof(uint) * sizeof(ushort)) + sizeof(uint);

    /// <summary>The Xsiz field in the codestream's SIZ marker.</summary>
    private const int ImageWidth = sizeof(uint) + sizeof(ushort) + sizeof(ushort);

    /// <summary>The XTsiz field in the codestream's SIZ marker.</summary>
    private const int TileWidth = ImageWidth + (sizeof(uint) * sizeof(uint));

    /// <summary>The distance from the size fields to the corresponding reference-grid origins.</summary>
    private const int XOriginOffset = sizeof(uint) + sizeof(uint);

    /// <summary>The offset to Isot in a tile-part marker.</summary>
    private const int TileIndex = sizeof(uint);

    /// <summary>The offset to Psot in a tile-part marker.</summary>
    private const int TileLength = TileIndex + sizeof(ushort);

    /// <summary>The quantizer header and two preceding marker fields.</summary>
    private const int QuantizationMarkerPrefix = sizeof(uint);

    /// <summary>Builds one tile with both overrides, or interleaves a reversible tile between parts of an irreversible tile.</summary>
    /// <param name="original">The released grayscale codestream with no decomposition.</param>
    /// <param name="mixed">Whether to include the ordinary tile to the left of the override tile.</param>
    /// <param name="token">Cancels reading the source parameters.</param>
    /// <returns>The tile targets and original fields for positive and negative tests.</returns>
    internal static Jpeg2000TileDefaultInputSample Build(ReadOnlySpan<byte> original, bool mixed, CancellationToken token)
    {
        const byte ScalarDerived = 1;
        var modified = Jpeg2000IrreversibleInput.Build(original, ScalarDerived, token);
        var changed = mixed
            ? Jpeg2000LayerInput.Build(modified, new(0, Jpeg2000Progression.ResolutionLayerComponentPosition, UseTileParts: true, ZeroLengthFirst: false), token).Data
            : modified;
        var originalLayout = Jpeg2000Header.ReadSize(original);
        var main = Jpeg2000Header.ReadMainHeader(original, originalLayout, token);
        var overrideLayout = Jpeg2000Header.ReadSize(changed);
        var alternate = Jpeg2000Header.ReadMainHeader(changed, overrideLayout, token);
        var markers = GetDefaults(changed, overrideLayout.Position, alternate);
        var output = new ArrayBufferWriter<byte>(original.Length + changed.Length);
        output.Write(original[..main.FirstTile]);
        var first = output.WrittenCount;
        var next = alternate.FirstTile;
        WritePart(output, changed, ref next, (ushort)(mixed ? 1 : 0), markers, token);
        var continuation = output.WrittenCount;
        if (mixed)
        {
            var ordinary = main.FirstTile;
            WritePart(output, original, ref ordinary, 0, [], token);
            continuation = output.WrittenCount;
            WritePart(output, changed, ref next, 1, [], token);
        }

        output.Write(original[^sizeof(ushort)..]);
        var data = output.WrittenSpan.ToArray();
        var width = (uint)originalLayout.Size.Width;

        // The second tile must start on a code-block boundary to use the original single block.
        var origin = mixed ? (uint)main.Coding.BlockSize.Width - width : 0;
        BinaryPrimitives.WriteUInt32BigEndian(data.AsSpan(ImageWidth), origin + (mixed ? width + width : width));
        BinaryPrimitives.WriteUInt32BigEndian(data.AsSpan(TileWidth), width);
        BinaryPrimitives.WriteUInt32BigEndian(data.AsSpan(ImageWidth + XOriginOffset), origin);
        BinaryPrimitives.WriteUInt32BigEndian(data.AsSpan(TileWidth + XOriginOffset), origin);
        return new(data, modified, first, continuation, markers.Length);
    }

    /// <summary>Copies parameter markers from one header into an existing tile-part.</summary>
    /// <param name="sample">The generated codestream and the location of its overrides.</param>
    /// <param name="part">The receiving SOT position.</param>
    /// <returns>A codestream with the copied markers appended immediately after SOT.</returns>
    internal static byte[] DuplicateMarkers(in Jpeg2000TileDefaultInputSample sample, int part)
    {
        var input = sample.Data;
        var insertion = part + StartOfTilePartLength;
        var output = new byte[input.Length + sample.MarkersLength];
        input.AsSpan(0, insertion).CopyTo(output);
        input.AsSpan(sample.First + StartOfTilePartLength, sample.MarkersLength).CopyTo(output.AsSpan(insertion));
        input.AsSpan(insertion).CopyTo(output.AsSpan(insertion + sample.MarkersLength));
        var size = BinaryPrimitives.ReadInt32BigEndian(input.AsSpan(part + TileLength));
        BinaryPrimitives.WriteInt32BigEndian(output.AsSpan(part + TileLength), size + sample.MarkersLength);
        return output;
    }

    /// <summary>Locates COD and QCD using the validated main header.</summary>
    /// <param name="source">The separate codestream with the new parameters.</param>
    /// <param name="afterSize">The end of the SIZ marker.</param>
    /// <param name="main">The main-header parameter ranges.</param>
    /// <returns>Two complete markers.</returns>
    private static byte[] GetDefaults(ReadOnlySpan<byte> source, int afterSize, in Jpeg2000HeaderMain main)
    {
        var coding = Jpeg2000PrecinctInput.FindCoding(source, afterSize);
        var codingLength = sizeof(ushort) + BinaryPrimitives.ReadUInt16BigEndian(source[(coding + sizeof(ushort))..]);
        var quantization = source.Slice(main.QuantizationOffset - QuantizationMarkerPrefix, main.QuantizationLength + QuantizationMarkerPrefix);
        var data = new byte[codingLength + quantization.Length];
        source.Slice(coding, codingLength).CopyTo(data);
        quantization.CopyTo(data.AsSpan(codingLength));
        return data;
    }

    /// <summary>Appends an explicitly sized tile-part, optionally placing COD and QCD after SOT.</summary>
    /// <param name="output">The destination codestream.</param>
    /// <param name="source">The single-tile codestream that contains the part.</param>
    /// <param name="start">The current SOT offset, advanced to the next part.</param>
    /// <param name="index">The part's tile index in the output grid.</param>
    /// <param name="markers">Any parameter markers to insert after SOT.</param>
    /// <param name="token">Cancels reading the part.</param>
    private static void WritePart(ArrayBufferWriter<byte> output, ReadOnlySpan<byte> source, ref int start, ushort index, ReadOnlySpan<byte> markers, CancellationToken token)
    {
        var first = start;
        _ = Jpeg2000Header.ReadTilePart(source, ref start, 1, token);
        var length = start - first + markers.Length;
        var target = output.GetSpan(length);
        source.Slice(first, StartOfTilePartLength).CopyTo(target);
        BinaryPrimitives.WriteUInt16BigEndian(target[TileIndex..], index);
        BinaryPrimitives.WriteInt32BigEndian(target[TileLength..], length);
        markers.CopyTo(target[StartOfTilePartLength..]);
        source[(first + StartOfTilePartLength)..start].CopyTo(target[(StartOfTilePartLength + markers.Length)..]);
        output.Advance(length);
    }
}
