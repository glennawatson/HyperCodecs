// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>Splits the authored single codeword between two layers without changing its final quality.</summary>
internal static class Jpeg2000LayerInput
{
    /// <summary>The distance to the quality-layer count from the start of COD's payload.</summary>
    private const int LayerOffset = sizeof(ushort);

    /// <summary>The distance to the code-block style byte from the start of COD's payload.</summary>
    private const int StyleOffset = 8;

    /// <summary>The offset of Psot from SOT.</summary>
    private const int PartLength = sizeof(uint) + sizeof(ushort);

    /// <summary>The number of nonempty packet headers written around the original codeword.</summary>
    private const int Contributions = 2;

    /// <summary>The size of one SIZ component descriptor.</summary>
    private const int ComponentDescriptor = 3;

    /// <summary>Builds a layered image with the original cumulative pass count and encoded bytes.</summary>
    /// <param name="source">The released single-block codestream.</param>
    /// <param name="options">The delay, progression and tile-part layout.</param>
    /// <param name="token">Cancels building the layout.</param>
    /// <returns>The rewritten codestream and packet offsets.</returns>
    internal static Jpeg2000LayerInputSample Build(ReadOnlySpan<byte> source, Jpeg2000LayerInputOptions options, CancellationToken token)
    {
        var original = Jpeg2000SingleBlockFixture.Read(source, token);
        var contribution = original.Contribution;
        var body = source.Slice(original.PacketStart + contribution.Offset, contribution.Length);
        var split = options.ZeroLengthFirst ? 0 : FindSplit(body);
        var lengthBits = Jpeg2000Packet.InitialLengthBits;
        var first = WriteFirstHeader(original, options.FirstLayer, split, ref lengthBits);
        var second = WriteContinuationHeader(contribution.Passes - 1, body.Length - split, ref lengthBits);
        var start = original.PacketStart + options.FirstLayer;
        var secondPart = start + first.Length + split;
        var extra = options.UseTileParts ? original.PacketStart - original.FirstTile : 0;
        var refinement = secondPart + extra;
        var data = new byte[refinement + second.Length + body.Length - split + sizeof(ushort)];
        source[..original.PacketStart].CopyTo(data);
        first.CopyTo(data.AsSpan(start));
        body[..split].CopyTo(data.AsSpan(start + first.Length));
        second.CopyTo(data.AsSpan(refinement));
        body[split..].CopyTo(data.AsSpan(refinement + second.Length));
        source[^sizeof(ushort)..].CopyTo(data.AsSpan(data.Length - sizeof(ushort)));
        WriteTileHeaders(source, data, original, secondPart, options.UseTileParts);
        var layers = original.Coding + LayerOffset;
        data[original.Coding + 1] = (byte)options.Progression;
        BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(layers), (ushort)(options.FirstLayer + Contributions));
        return new(data, layers, start, refinement);
    }

    /// <summary>Limits the one-block image to its first arithmetic cleanup pass.</summary>
    /// <param name="source">The released single-block codestream.</param>
    /// <param name="style">The code-block flags to put in the COD marker.</param>
    /// <param name="token">Cancels reading the original headers.</param>
    /// <returns>The codestream and the offsets for packet and coding-style mutations.</returns>
    internal static Jpeg2000LayerInputInitialPass BuildInitialPass(ReadOnlySpan<byte> source, Jpeg2000BlockStyle style, CancellationToken token)
    {
        var original = Jpeg2000SingleBlockFixture.Read(source, token);
        var packet = original.Contribution;
        var body = source.Slice(original.PacketStart + packet.Offset, packet.Length);
        var lengthBits = Jpeg2000Packet.InitialLengthBits;
        var header = WriteFirstHeader(original, 0, body.Length, ref lengthBits);
        var data = new byte[original.PacketStart + header.Length + body.Length + sizeof(ushort)];
        source[..original.PacketStart].CopyTo(data);
        header.CopyTo(data.AsSpan(original.PacketStart));
        body.CopyTo(data.AsSpan(original.PacketStart + header.Length));
        source[^sizeof(ushort)..].CopyTo(data.AsSpan(data.Length - sizeof(ushort)));
        WriteTileHeaders(source, data, original, 0, useTileParts: false);
        var styleAt = original.Coding + StyleOffset;
        data[styleAt] = (byte)style;
        return new(data, styleAt, original.PacketStart);
    }

    /// <summary>Builds distinct layer histories for the red, green and blue components of one tile.</summary>
    /// <param name="source">The original grayscale codestream.</param>
    /// <param name="progression">Whether the layers or the components come first.</param>
    /// <param name="token">Cancels building the codestream.</param>
    /// <returns>A codestream whose red and green match the original and whose blue is empty.</returns>
    internal static byte[] BuildColor(ReadOnlySpan<byte> source, Jpeg2000Progression progression, CancellationToken token)
    {
        const int SizeLength = sizeof(uint);
        const int NewDescriptors = ComponentDescriptor + ComponentDescriptor;
        const byte Components = 3;
        const int EmptyPackets = 3;
        var red = Build(source, new(0, progression, UseTileParts: false, ZeroLengthFirst: false), token);
        var green = Jpeg2000MultiBlockInput.Build(source, new(1, 1), 1, token);
        var sizes = Jpeg2000Header.ReadSize(source);
        var main = Jpeg2000Header.ReadMainHeader(source, sizes, token);
        ReadOnlySpan<byte> first = red.Data.AsSpan(red.InitialPacket, red.RefinementPacket - red.InitialPacket);
        ReadOnlySpan<byte> refine = red.Data.AsSpan(red.RefinementPacket, red.Data.Length - red.RefinementPacket - sizeof(ushort));
        ReadOnlySpan<byte> delayed = green.Data.AsSpan(green.PacketOffset, green.Data.Length - green.PacketOffset - sizeof(ushort));
        var start = red.InitialPacket + NewDescriptors;
        var data = new byte[start + first.Length + refine.Length + delayed.Length + EmptyPackets + sizeof(ushort)];
        red.Data.AsSpan(0, sizes.Position).CopyTo(data);
        var descriptor = sizes.Position - ComponentDescriptor;
        data[descriptor - 1] = Components;
        source.Slice(descriptor, ComponentDescriptor).CopyTo(data.AsSpan(sizes.Position));
        source.Slice(descriptor, ComponentDescriptor).CopyTo(data.AsSpan(sizes.Position + ComponentDescriptor));
        var length = BinaryPrimitives.ReadUInt16BigEndian(data.AsSpan(SizeLength));
        BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(SizeLength), (ushort)(length + NewDescriptors));
        red.Data.AsSpan(sizes.Position, red.InitialPacket - sizes.Position).CopyTo(data.AsSpan(sizes.Position + NewDescriptors));
        var startOfTilePart = main.FirstTile + NewDescriptors;
        BinaryPrimitives.WriteInt32BigEndian(data.AsSpan(startOfTilePart + PartLength), data.Length - startOfTilePart - sizeof(ushort));
        WriteColorPackets(data.AsSpan(start), first, refine, delayed, progression > Jpeg2000Progression.ResolutionLayerComponentPosition);
        source[^sizeof(ushort)..].CopyTo(data.AsSpan(data.Length - sizeof(ushort)));
        return data;
    }

    /// <summary>Writes the six packet headers in layer-major or component-major order for one precinct and resolution.</summary>
    /// <param name="destination">The packet area, already zeroed for empty packets.</param>
    /// <param name="first">The first red packet.</param>
    /// <param name="refine">The red refinement packet.</param>
    /// <param name="delayed">The green packet in its second layer.</param>
    /// <param name="componentFirst">Whether both red packets precede the green and blue packets.</param>
    private static void WriteColorPackets(Span<byte> destination, ReadOnlySpan<byte> first, ReadOnlySpan<byte> refine, ReadOnlySpan<byte> delayed, bool componentFirst)
    {
        const int FirstLayerEmpty = 2;
        first.CopyTo(destination);
        var at = first.Length + (componentFirst ? 0 : FirstLayerEmpty);
        refine.CopyTo(destination[at..]);
        delayed.CopyTo(destination[(at + refine.Length + (componentFirst ? 1 : 0))..]);
    }

    /// <summary>Finds a boundary at which the first codeword contribution does not end in FF.</summary>
    /// <param name="body">The complete original codeword.</param>
    /// <returns>The number of bytes before the boundary.</returns>
    private static int FindSplit(ReadOnlySpan<byte> body)
    {
        var split = body.Length >> 1;
        while (split > 0 && body[split - 1] == byte.MaxValue)
        {
            split--;
        }

        return split;
    }

    /// <summary>Writes the first packet's inclusion tree, zero-plane tree, and initial contribution.</summary>
    /// <param name="original">The block's magnitude depth and coding data.</param>
    /// <param name="layer">The first layer containing coding passes.</param>
    /// <param name="length">The number of bytes in the first contribution.</param>
    /// <param name="lengthBits">The Lblock field shared with subsequent packets.</param>
    /// <returns>The packed header.</returns>
    private static ReadOnlySpan<byte> WriteFirstHeader(in Jpeg2000SingleBlockFixtureBlock original, int layer, int length, ref int lengthBits)
    {
        var bits = new Jpeg2000PacketHeaderWriter();
        bits.Write(1, 1);
        bits.Write(0, layer);
        bits.Write(1, 1);
        bits.Write(0, original.NominalPlanes - original.Contribution.BitPlanes);
        bits.Write(1, 1);
        bits.WriteContribution(1, length, ref lengthBits);
        return bits.Complete();
    }

    /// <summary>Writes the single inclusion bit and refinement lengths using the previous Lblock.</summary>
    /// <param name="passes">The number of remaining coding passes.</param>
    /// <param name="length">The number of refinement bytes.</param>
    /// <param name="lengthBits">The existing Lblock state.</param>
    /// <returns>The packed header.</returns>
    private static ReadOnlySpan<byte> WriteContinuationHeader(int passes, int length, ref int lengthBits)
    {
        var bits = new Jpeg2000PacketHeaderWriter();
        bits.Write(1, 1);
        bits.Write(1, 1);
        bits.WriteContribution(passes, length, ref lengthBits);
        return bits.Complete();
    }

    /// <summary>Updates the original SOT and optionally inserts a second part at the packet boundary.</summary>
    /// <param name="source">The original codestream and tile-part header.</param>
    /// <param name="destination">The rewritten codestream.</param>
    /// <param name="original">The original header offsets.</param>
    /// <param name="second">The position where the second packet or part begins.</param>
    /// <param name="useTileParts">Whether to write a separate part for the refinement.</param>
    private static void WriteTileHeaders(ReadOnlySpan<byte> source, Span<byte> destination, in Jpeg2000SingleBlockFixtureBlock original, int second, bool useTileParts)
    {
        var firstEnd = useTileParts ? second : destination.Length - sizeof(ushort);
        var first = destination[original.FirstTile..];
        BinaryPrimitives.WriteInt32BigEndian(first[PartLength..], firstEnd - original.FirstTile);
        if (!useTileParts)
        {
            return;
        }

        source[original.FirstTile..original.PacketStart].CopyTo(destination[second..]);
        var refinementHeader = destination[second..];
        first[Jpeg2000TilePartInput.CountOffset] = Contributions;
        refinementHeader[Jpeg2000TilePartInput.NumberOffset] = 1;
        refinementHeader[Jpeg2000TilePartInput.CountOffset] = Contributions;
        BinaryPrimitives.WriteInt32BigEndian(refinementHeader[PartLength..], 0);
    }
}
