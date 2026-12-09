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
    private const ulong OneByteMaximum = 126;

    /// <summary>The last known size in a two-byte VINT.</summary>
    private const ulong TwoByteMaximum = 16_382;

    /// <summary>Checks that finite sizes never use any reserved all-one data patterns.</summary>
    /// <param name="size">The EBML body size.</param>
    /// <param name="expected">The element header bytes in hexadecimal.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Test]
    [Arguments(0UL, "A380")]
    [Arguments(OneByteMaximum, "A3FE")]
    [Arguments(OneByteMaximum + 1, "A3407F")]
    [Arguments(TwoByteMaximum, "A37FFE")]
    [Arguments(TwoByteMaximum + 1, "A3203FFF")]
    [Arguments(EbmlOutput.MaximumElementSize, "A301FFFFFFFFFFFFFE")]
    public async Task WriteHeader_KnownSize_UsesMinimumNonReservedLength(ulong size, string expected)
    {
        var writer = new ArrayBufferWriter<byte>();
        EbmlOutput.WriteHeader(writer, MatroskaIdentifiers.SimpleBlock, size);
        await Assert.That(Convert.ToHexString(writer.WrittenSpan)).IsEqualTo(expected);
        await Assert.That(EbmlOutput.ElementLength(MatroskaIdentifiers.SimpleBlock, size)).IsEqualTo(size + (ulong)writer.WrittenCount);
    }
}
