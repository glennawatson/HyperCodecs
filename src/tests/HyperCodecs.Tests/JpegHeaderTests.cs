// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images.Jpeg;

namespace HyperCodecs.Tests;

/// <summary>Checks errors from the throwing JPEG frame and marker readers.</summary>
public sealed class JpegHeaderTests
{
    /// <summary>Checks headers without SOI, without a frame, and with duplicate or incomplete frame descriptors.</summary>
    /// <param name="hex">The invalid header in wire order.</param>
    /// <param name="cancellationToken">Cancels marker parsing.</param>
    /// <returns>A task that completes after the header error is checked.</returns>
    [Test]
    [Arguments("0000")]
    [Arguments("FFD8")]
    [Arguments("FFD8FFC00002")]
    [Arguments("FFD8FFC0000B080001000101011100FFC0000B080001000101011100")]
    public async Task Read_MalformedFrame_ThrowsInvalidData(string hex, CancellationToken cancellationToken) =>
        await Assert.That(() => JpegHeader.Read(Convert.FromHexString(hex), sizeOnly: false, cancellationToken)).Throws<InvalidDataException>();

    /// <summary>Checks that an unsupported process or precision cannot be mistaken for a supported layout.</summary>
    /// <param name="hex">The unsupported frame header.</param>
    /// <param name="cancellationToken">Cancels marker parsing.</param>
    /// <returns>A task that completes after the unsupported frame is rejected.</returns>
    [Test]
    [Arguments("FFD8FFCA000B080001000101011100")]
    [Arguments("FFD8FFC3000B110001000101011100")]
    [Arguments("FFD8FFC3000B010001000101011100")]
    public async Task Read_UnsupportedFrame_ThrowsNotSupported(string hex, CancellationToken cancellationToken) =>
        await Assert.That(() => JpegHeader.Read(Convert.FromHexString(hex), sizeOnly: true, cancellationToken)).Throws<NotSupportedException>();

    /// <summary>Checks the exact length of a DRI value.</summary>
    /// <returns>A task that completes once the truncated interval is rejected.</returns>
    [Test]
    public async Task ReadRestartInterval_ShortPayload_ThrowsInvalidData() =>
        await Assert.That(static () => JpegHeader.ReadRestartInterval([0x01])).Throws<InvalidDataException>();
}
