// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using HyperCodecs.Audio;

namespace HyperCodecs.Tests;

/// <summary>Checks the storage overlap test for sample spans too long to view as one span of bytes.</summary>
public sealed class LinearPcmBufferTests
{
    /// <summary>The most samples that fit in one span of bytes.</summary>
    private const int Limit = int.MaxValue / sizeof(short);

    /// <summary>The samples past the first span of bytes.</summary>
    private const int Tail = 16;

    /// <summary>The bytes into the span where the data starts.</summary>
    private const int Inside = 4;

    /// <summary>Checks that data inside the first part, inside a later part, or outside the samples is told apart.</summary>
    /// <param name="offset">The byte offset of the data from the start of the samples.</param>
    /// <param name="overlaps">Whether the data is inside the samples.</param>
    /// <returns>The pending assertions.</returns>
    [Test]
    [Arguments(Inside, true)]
    [Arguments(((long)Limit * sizeof(short)) + Inside, true)]
    [Arguments(((long)(Limit + Tail) * sizeof(short)) + Tail, false)]
    public async Task Overlaps_SamplesLongerThanOneSpanOfBytes_ComparesEveryPart(long offset, bool overlaps)
    {
        // Spans are only ever compared by address, so they can describe memory this test never reads.
        var anchor = new short[1];
        var samples = MemoryMarshal.CreateReadOnlySpan(ref anchor[0], Limit + Tail);
        var data = MemoryMarshal.CreateReadOnlySpan(ref Unsafe.AddByteOffset(ref Unsafe.As<short, byte>(ref anchor[0]), (nint)offset), Tail);
        await Assert.That(LinearPcmBuffer.Overlaps(samples, data)).IsEqualTo(overlaps);
    }
}
