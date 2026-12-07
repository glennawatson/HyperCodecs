// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using HyperCodecs.Matroska;

namespace HyperCodecs.Tests;

/// <summary>Checks known-size EBML encoding at reserved VINT boundaries.</summary>
public sealed class EbmlOutputTests
{
    /// <summary>The last known size in a one-byte VINT.</summary>
    private const ulong OneByteMax = 126;

    /// <summary>The last known size in a two-byte VINT.</summary>
    private const ulong TwoByteMax = 16_382;

    /// <summary>Checks that finite sizes never use any reserved all-one data patterns.</summary>
    /// <param name="size">The EBML body size.</param>
    /// <param name="expected">The element header bytes in hexadecimal.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Test]
    [Arguments(0UL, "A380")]
    [Arguments(OneByteMax, "A3FE")]
    [Arguments(OneByteMax + 1, "A3407F")]
    [Arguments(TwoByteMax, "A37FFE")]
    [Arguments(TwoByteMax + 1, "A3203FFF")]
    [Arguments(EbmlOutput.MaxElementSize, "A301FFFFFFFFFFFFFE")]
    public async Task WriteHeader_KnownSize_UsesMinimumNonReservedLength(ulong size, string expected)
    {
        var writer = new ArrayBufferWriter<byte>();
        EbmlOutput.WriteHeader(writer, MatroskaIds.SimpleBlock, size);
        await Assert.That(Convert.ToHexString(writer.WrittenSpan)).IsEqualTo(expected);
        await Assert.That(EbmlOutput.ElementLength(MatroskaIds.SimpleBlock, size)).IsEqualTo(size + (ulong)writer.WrittenCount);
    }
}
