// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Numerics;
using HyperCodecs.Images;

namespace HyperCodecs.Tests;

/// <summary>Checks the integer extrema optimization through the public preview API.</summary>
public sealed class FitsIntegerPreviewBoundsTests
{
    /// <summary>Matches an explicit window with extrema in a later batch and in the scalar tail.</summary>
    /// <param name="token">Cancels encoding and rendering.</param>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task Decode_AutomaticIntegerWindowMatchesExplicit(CancellationToken token)
    {
        await Assert.That(WindowMatches(short.MinValue, short.MaxValue, token)).IsTrue();
        await Assert.That(WindowMatches(int.MinValue, int.MaxValue, token)).IsTrue();
        await Assert.That(WindowMatches(long.MinValue, long.MaxValue, token)).IsTrue();
    }

    /// <summary>Renders a native integer array with automatic and explicit projection.</summary>
    /// <typeparam name="T">The exact FITS integer type.</typeparam>
    /// <param name="minimum">The smallest stored sample.</param>
    /// <param name="maximum">The largest stored sample.</param>
    /// <param name="token">Cancels processing.</param>
    /// <returns>Whether both projections produce the same red-green-blue-alpha bytes.</returns>
    private static bool WindowMatches<T>(T minimum, T maximum, CancellationToken token)
        where T : unmanaged, IBinaryInteger<T>
    {
        const int Count = 1123;
        var samples = new T[Count];
        samples[0] = T.One;
        samples[Count / sizeof(short)] = minimum;
        samples[^1] = maximum;
        var writer = new ArrayBufferWriter<byte>();
        FitsImages.EncodeSamples(samples, [Count], FitsScaling.Identity, writer, token);
        var automatic = new byte[Count * ImageSize.PixelBytes];
        var explicitWindow = new byte[automatic.Length];
        _ = FitsImages.Decode(writer.WrittenSpan, automatic, token);
        _ = FitsImages.Decode(writer.WrittenSpan, explicitWindow, new(0, 0), new(double.CreateChecked(minimum), double.CreateChecked(maximum)), token);
        return automatic.AsSpan().SequenceEqual(explicitWindow);
    }
}
