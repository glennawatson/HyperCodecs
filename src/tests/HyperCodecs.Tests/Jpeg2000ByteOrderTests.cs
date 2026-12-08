// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>Checks the byte order choices for both little-endian and big-endian platforms.</summary>
public sealed class Jpeg2000ByteOrderTests
{
    /// <summary>Uses vectors only on a little-endian platform with hardware acceleration.</summary>
    /// <param name="littleEndian">Whether the platform is little-endian.</param>
    /// <param name="accelerated">Whether vectors are hardware accelerated.</param>
    /// <param name="expected">Whether the vector path is used.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(true, true, true)]
    [Arguments(true, false, false)]
    [Arguments(false, true, false)]
    [Arguments(false, false, false)]
    public async Task UsesVectors_PlatformFacts_RequiresBoth(bool littleEndian, bool accelerated, bool expected) =>
        await Assert.That(Jpeg2000ByteOrder.UsesVectors(littleEndian, accelerated)).IsEqualTo(expected);

    /// <summary>Keeps a little-endian pixel and reverses it for a big-endian platform.</summary>
    /// <param name="littleEndian">Whether the platform is little-endian.</param>
    /// <param name="expected">The pixel in platform byte order.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(true, 0x11223344U)]
    [Arguments(false, 0x44332211U)]
    public async Task Native_PlatformByteOrder_ReversesOnlyOnBigEndian(bool littleEndian, uint expected) =>
        await Assert.That(Jpeg2000ByteOrder.Native(0x11223344U, littleEndian)).IsEqualTo(expected);
}
