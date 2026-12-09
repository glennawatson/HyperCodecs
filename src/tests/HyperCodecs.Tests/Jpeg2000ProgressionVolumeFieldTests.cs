// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>Checks every field check of a progression order change record.</summary>
public sealed class Jpeg2000ProgressionVolumeFieldTests
{
    /// <summary>The packet grid used to clip the records.</summary>
    private static readonly Jpeg2000ProgressionVolumesLimits Limits = new(0x3, 0x3, 0x3);

    /// <summary>Rejects a record with an empty or out-of-range resolution, component or layer span, or an unknown order.</summary>
    /// <param name="record">The record bytes in hexadecimal.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("01000001010100")]
    [Arguments("00000001FF0100")]
    [Arguments("00050001010300")]
    [Arguments("00000000010100")]
    [Arguments("00000001010109")]
    [Arguments("000000000101FFFF00")]
    public async Task ReadVolume_InvalidRecord_Throws(string record)
    {
        var data = Convert.FromHexString(record);

        await Assert.That(() => Jpeg2000ProgressionVolumes.ReadVolume(data, Limits)).Throws<InvalidDataException>();
    }

    /// <summary>Reads a valid record.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ReadVolume_ValidRecord_ReadsTheLayerBound()
    {
        var data = Convert.FromHexString("00000001010100");

        await Assert.That(Jpeg2000ProgressionVolumes.ReadVolume(data, Limits).EndLayer).IsEqualTo(1);
    }
}
