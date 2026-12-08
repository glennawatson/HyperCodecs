// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using HyperCodecs.ProRes;

namespace HyperCodecs.Tests;

/// <summary>Tests the headers that start a ProRes frame.</summary>
public sealed class ProResFrameHeadersTests
{
    /// <summary>The bytes of the test frame, which are enough for the headers.</summary>
    private const int FrameBytes = 64;

    /// <summary>The index of the slice count within the picture header.</summary>
    private const int SliceCountAt = 5;

    /// <summary>The width of the test picture.</summary>
    private const int Width = 64;

    /// <summary>The height of the test picture.</summary>
    private const int Height = 32;

    /// <summary>The quantizer index of the test picture.</summary>
    private const int Quantizer = 4;

    /// <summary>Checks that the slice count is written as it is when it fits in 16 bits and as zero when it does not.</summary>
    /// <param name="sliceCount">The slice count.</param>
    /// <param name="written">The count the 16 bit field holds.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(12, 12)]
    [Arguments(ushort.MaxValue, ushort.MaxValue)]
    [Arguments(ushort.MaxValue + 1, 0)]
    public async Task Write_SliceCount_FillsTheLegacyField(int sliceCount, int written)
    {
        var frame = new byte[FrameBytes];
        ProResFrameHeaders.Write(frame, new(Width, Height, Quantizer), sliceCount);
        var field = BinaryPrimitives.ReadUInt16BigEndian(frame.AsSpan(ProResFrameHeaders.FramePrefixBytes + ProResFrameHeaders.FrameHeaderBytes + SliceCountAt));
        await Assert.That((int)field).IsEqualTo(written);
    }
}
