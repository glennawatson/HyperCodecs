// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>Checks the growth limits of the quality-layer workspace.</summary>
public sealed class Jpeg2000LayerBufferTests
{
    /// <summary>Rejects a request larger than a managed array.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Scratch_LargerThanAnArray_Throws() =>
        await Assert.That(RequestTooMuch).Throws<InvalidDataException>();

    /// <summary>Requests int.MaxValue items from an empty buffer.</summary>
    private static void RequestTooMuch()
    {
        var buffer = new Jpeg2000LayerBuffer<byte>([]);
        try
        {
            _ = buffer.Scratch(int.MaxValue);
        }
        finally
        {
            buffer.Dispose();
        }
    }
}
