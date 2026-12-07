// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using HyperCodecs.Images;
using HyperCodecs.Platform.Images;

namespace HyperCodecs.Tests;

/// <summary>Checks system image codec contracts independently of native availability.</summary>
public sealed class PlatformImageCodecsTests
{
    /// <summary>Unsupported sources and output formats return reasons without claiming success.</summary>
    /// <param name="cancellationToken">Cancels the API calls.</param>
    /// <returns>A task that completes after the native result assertions.</returns>
    [Test]
    public async Task UnsupportedRequests_ReportReasons(CancellationToken cancellationToken)
    {
        var output = new ArrayBufferWriter<byte>();
        var supportedSize = PlatformImageCodecs.TryGetSize([], out var size, out var sizeReason, cancellationToken);
        var supportedDecode = PlatformImageCodecs.TryDecode([], [], out var decoded, out var decodeReason, cancellationToken);
        var supportedEncode = PlatformImageCodecs.TryEncode(ImageFileFormat.Unknown, [0, 0, 0, 0], new(1, 1), output, out var encodeReason, cancellationToken);
        await Assert.That(supportedSize || supportedDecode || supportedEncode).IsFalse();
        await Assert.That(size == default && decoded == default).IsTrue();
        await Assert.That(sizeReason).IsNotNull();
        await Assert.That(decodeReason).IsNotNull();
        await Assert.That(encodeReason).IsNotNull();
        await Assert.That(output.WrittenCount).IsEqualTo(0);
    }

    /// <summary>Caller mistakes are reported before the operating system sees the input.</summary>
    /// <param name="cancellationToken">Cancels the API calls.</param>
    /// <returns>A task that completes after both argument guards are checked.</returns>
    [Test]
    public async Task CallerErrors_UseArgumentExceptions(CancellationToken cancellationToken)
    {
        byte[] pixels = [0, 0, 0, 0];
        var output = new ArrayBufferWriter<byte>();
        await Assert.That(() => PlatformImageCodecs.TryDecode(pixels, pixels, out _, out _, cancellationToken)).Throws<ArgumentException>();
        await Assert.That(() => PlatformImageCodecs.TryEncode(ImageFileFormat.Png, [], new(1, 1), output, out _, cancellationToken)).Throws<ArgumentOutOfRangeException>();
    }
}
