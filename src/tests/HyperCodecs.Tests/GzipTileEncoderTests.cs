// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Compat;

namespace HyperCodecs.Tests;

/// <summary>Tests the compressor that writes one gzip member into a space the caller sized.</summary>
public sealed class GzipTileEncoderTests
{
    /// <summary>The bytes of the data in the tests.</summary>
    private const int Length = 800;

    /// <summary>The space that holds any member of the test data.</summary>
    private const int Roomy = Length + Length;

    /// <summary>The bytes before the member in the output.</summary>
    private const int Offset = 5;

    /// <summary>The space that cannot hold a member.</summary>
    private const int TinyCapacity = 8;

    /// <summary>Checks that the member written into the output inflates to the input.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Encode_RoomyOutput_WritesAMemberThatInflatesToTheInput()
    {
        var data = CompatTestStreams.Data(Length);
        var output = new byte[Offset + Roomy];
        using var encoder = GzipTileEncoder.Open();
        var size = GzipTileEncoder.Encode(encoder, data, output, Offset, Roomy);
        var inflated = new byte[Length];
        using var decoder = BoundedGzip.Open();
        BoundedGzip.Decode(decoder, output.AsSpan(Offset, size), inflated, CancellationToken.None);
        await Assert.That(inflated.AsSpan().SequenceEqual(data)).IsTrue();
    }

    /// <summary>Checks that a space too small for the member is reported.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Encode_OutputTooSmall_ThrowsInvalidOperation()
    {
        var output = new byte[Offset + TinyCapacity];
        await Assert.That(() => GzipTileEncoder.Encode(GzipTileEncoder.Open(), CompatTestStreams.Data(Length), output, Offset, TinyCapacity)).Throws<InvalidOperationException>();
    }
}
