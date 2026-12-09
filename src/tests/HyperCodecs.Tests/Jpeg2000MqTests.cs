// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>Checks the MQ decoder at the end of a segment.</summary>
public sealed class Jpeg2000MqTests
{
    /// <summary>Moves into padding when a segment ends with 0xFF followed by the appended marker.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Constructor_SegmentEndingWithFullByte_ReachesPadding() =>
        await Assert.That(CreatePadded()).IsTrue();

    /// <summary>Creates a decoder over a single 0xFF byte.</summary>
    /// <returns>Whether the decoder is in padding.</returns>
    private static bool CreatePadded()
    {
        var decoder = new Jpeg2000Mq([0xFF]);
        return decoder.IsPadding;
    }
}
