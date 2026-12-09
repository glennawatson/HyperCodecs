// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.ProRes;

namespace HyperCodecs.Tests;

/// <summary>Tests how the staging buffer of the ProRes picture writer grows.</summary>
public sealed class ProResPictureWriterTests
{
    /// <summary>The bytes already used when the buffer is too small.</summary>
    private const int Used = 16;

    /// <summary>The bytes of the small buffer.</summary>
    private const int SmallBuffer = 64;

    /// <summary>The largest length an array can have, less a little, which a slice cannot be added to.</summary>
    private const int NearlyTheLimit = 0x7FFF_FFC7;

    /// <summary>Checks that a buffer with room is left as it is.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ReserveSlice_BufferWithRoom_IsUnchanged()
    {
        var buffer = new byte[ProResSliceWriter.MaximumSliceBytes + Used];
        var original = buffer;
        ProResPictureWriter.ReserveSlice(Used, ref buffer);
        await Assert.That(buffer).IsSameReferenceAs(original);
    }

    /// <summary>Checks that a buffer without room is replaced by a larger one that keeps what was used.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ReserveSlice_BufferWithoutRoom_GrowsAndKeepsTheBytes()
    {
        var buffer = new byte[SmallBuffer];
        buffer.AsSpan(0, Used).Fill(1);
        ProResPictureWriter.ReserveSlice(Used, ref buffer);
        await Assert.That(buffer.Length - Used).IsGreaterThanOrEqualTo(ProResSliceWriter.MaximumSliceBytes);
        await Assert.That(buffer.AsSpan(0, Used).ToArray().All(static value => value == 1)).IsTrue();
    }

    /// <summary>Checks that a frame that cannot fit in one array is refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ReserveSlice_FrameBeyondTheLargestArray_ThrowsArgumentOutOfRange() =>
        await Assert.That(static () =>
        {
            var buffer = new byte[SmallBuffer];
            ProResPictureWriter.ReserveSlice(NearlyTheLimit, ref buffer);
        }).ThrowsExactly<ArgumentOutOfRangeException>();
}
