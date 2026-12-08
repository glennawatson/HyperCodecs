// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Runtime.InteropServices;
using HyperCodecs.Images;
using HyperCodecs.Images.Jbig2;

namespace HyperCodecs.Tests;

/// <summary>Checks the size limits that stop a damaged declaration from needing an array beyond the runtime limit.</summary>
public sealed class Jbig2SizeLimitTests
{
    /// <summary>The width and height of the halftone region, in pixels.</summary>
    private const uint RegionSide = 8192;

    /// <summary>The width and height of the halftone grid, which is exactly sixteen cells for each region pixel.</summary>
    private const uint GridSide = 32_768;

    /// <summary>The number of patterns, which needs twenty Gray-coded bitplanes.</summary>
    private const int PatternCount = (1 << 19) + 1;

    /// <summary>The length of the region header and its flags byte.</summary>
    private const int RegionLength = SegmentPayloads.GenericHeaderLength;

    /// <summary>The length of the grid header.</summary>
    private const int GridLength = 20;

    /// <summary>The offset of the grid width in the payload.</summary>
    private const int GridWidthOffset = RegionLength;

    /// <summary>The offset of the grid height in the payload.</summary>
    private const int GridHeightOffset = RegionLength + sizeof(uint);

    /// <summary>Rejects a halftone whose bitplanes need more bytes than one array can hold.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task that completes after the region is rejected.</returns>
    [Test]
    public async Task Decode_HalftoneBitplanesBeyondArrayLimit_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        var payload = new byte[RegionLength + GridLength];
        Jbig2TestStream.Region(RegionSide, RegionSide, 0, 0, 0).CopyTo(payload, 0);
        BinaryPrimitives.WriteUInt32BigEndian(payload.AsSpan(GridWidthOffset), GridSide);
        BinaryPrimitives.WriteUInt32BigEndian(payload.AsSpan(GridHeightOffset), GridSide);
        var page = new PageInformation(new((int)RegionSide, (int)RegionSide), false, 0, false, 0);
        var dictionary = new PatternDictionary(new(1, 1), PatternCount, 0, []);
        await Assert.That(() => HalftoneRegions.Decode(payload, page, dictionary, Jbig2PdfReadMode.Strict, cancellationToken)).Throws<InvalidDataException>().WithMessageContaining("bitplanes");
    }

    /// <summary>Rejects a dictionary append that would pass the largest array.</summary>
    /// <returns>A task that completes after the append is rejected.</returns>
    [Test]
    public async Task AddRange_BeyondArrayLimit_ThrowsInvalidData() =>
        await Assert.That(static () => AppendBeyondLimit()).Throws<InvalidDataException>();

    /// <summary>Rejects bitmap dimensions that are empty or too large for one buffer.</summary>
    /// <param name="width">The width.</param>
    /// <param name="height">The height.</param>
    /// <returns>A task that completes after the size is rejected.</returns>
    [Test]
    [Arguments(0, 1)]
    [Arguments(-1, 1)]
    [Arguments(1, 0)]
    [Arguments(1, -1)]
    [Arguments(int.MaxValue, int.MaxValue)]
    public async Task GetLength_InvalidDimensions_ThrowsInvalidData(int width, int height) =>
        await Assert.That(() => BilevelBitmap.GetLength(new(width, height))).Throws<InvalidDataException>();

    /// <summary>Appends a span that claims more entries than any array can hold, without touching its memory.</summary>
    private static void AppendBeyondLimit()
    {
        byte single = 0;
        DictionaryScratch<byte> scratch = default;
        try
        {
            scratch.AddRange(MemoryMarshal.CreateReadOnlySpan(ref single, int.MaxValue));
        }
        finally
        {
            scratch.Release();
        }
    }
}
