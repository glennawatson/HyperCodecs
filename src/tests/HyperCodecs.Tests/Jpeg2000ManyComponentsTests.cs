// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.InteropServices;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>Checks component counts beyond the stack-backed limit and destination overlap checks.</summary>
public sealed class Jpeg2000ManyComponentsTests
{
    /// <summary>One more component than the native fast path supports.</summary>
    private const int ComponentCount = Jpeg2000Header.MaximumNativeComponents + 1;

    /// <summary>Decodes more components than the native fast path supports through the planar path.</summary>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DecodeComponents_MoreThanTheNativeLimit_UsesThePlanarPath(CancellationToken token)
    {
        var samples = new int[ComponentCount];
        var raw = Jpeg2000DecorrelationInput.EncodeSigned(samples, new(1, 1), new(1, 1), ComponentCount, token);
        var decoded = new int[ComponentCount];

        var information = Jpeg2000Decoder.DecodeComponents(raw, decoded, token);

        await Assert.That(information.Components).IsEqualTo(ComponentCount);
    }

    /// <summary>Rejects a wide destination that overlaps the encoded bytes.</summary>
    /// <param name="token">Cancels encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DecodeWidePlanar_DestinationOverlapsInput_Throws(CancellationToken token)
    {
        var source = Jpeg2000HeaderInput.Baseline(token);

        await Assert.That(() => DecodeOverlapping(source, token)).Throws<ArgumentException>();
    }

    /// <summary>Decodes into a buffer that holds the encoded bytes.</summary>
    /// <param name="source">The codestream.</param>
    /// <param name="token">Cancels decoding.</param>
    private static void DecodeOverlapping(byte[] source, CancellationToken token)
    {
        var samples = new long[source.Length];
        var bytes = MemoryMarshal.AsBytes(samples.AsSpan());
        source.CopyTo(bytes);
        _ = Jpeg2000Decoder.DecodeWidePlanar(bytes[..source.Length], samples, token);
    }
}
