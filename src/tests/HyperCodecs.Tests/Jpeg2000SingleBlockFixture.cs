// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>Finds the single authored compressed block used for synthetic JPEG 2000 packet layouts.</summary>
internal static class Jpeg2000SingleBlockFixture
{
    /// <summary>Reads the known grayscale fixture's geometry and its only LL packet.</summary>
    /// <param name="source">The original zero-decomposition codestream.</param>
    /// <param name="token">Cancels reading the original headers.</param>
    /// <returns>The original block and parts of its codestream layout.</returns>
    internal static Jpeg2000SingleBlockFixtureBlock Read(ReadOnlySpan<byte> source, CancellationToken token)
    {
        var layout = Jpeg2000Header.ReadSize(source);
        var main = Jpeg2000Header.ReadMainHeader(source, layout, token);
        var cursor = main.FirstTile;
        var tile = Jpeg2000Header.ReadTilePart(source, ref cursor, 1, token);
        var quantization = Jpeg2000Quantization.Read(source.Slice(main.QuantizationOffset, main.QuantizationLength), 0);
        Span<Jpeg2000Packet> original = stackalloc Jpeg2000Packet[1];
        var size = layout.Size;
        var band = new Jpeg2000TileBand(0, 0, size.Width, size.Height, Jpeg2000Tile.BandKind.Low, quantization, default);
        _ = Jpeg2000Packet.Read(source.Slice(tile.Offset, tile.Length), [band], original, requiresEndOfPacketHeader: false);
        var coding = Jpeg2000PrecinctInput.FindCoding(source, layout.Position) + sizeof(uint);
        return new(size, main.Coding.BlockSize, coding, main.FirstTile, tile.Offset, quantization.BitPlanes, original[0]);
    }
}
