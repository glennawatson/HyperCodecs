// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images;
using HyperCodecs.Images.Jbig2;

namespace HyperCodecs.Tests;

/// <summary>Checks that the arithmetic encoder stops once it has passed the byte budget.</summary>
public sealed class Jbig2EncoderLimitTests
{
    /// <summary>The width of a row that is wider than the budget check interval.</summary>
    private const int WideWidth = 8192;

    /// <summary>The width of a narrow row.</summary>
    private const int NarrowWidth = 64;

    /// <summary>The number of rows of the narrow image.</summary>
    private const int NarrowRows = 16;

    /// <summary>A budget that any noisy row passes.</summary>
    private const long SmallBudget = 10;

    /// <summary>The multiplier that spreads the byte values of the noise.</summary>
    private const int Spread = 37;

    /// <summary>The staging capacity of the payload.</summary>
    private const int Staging = 512;

    /// <summary>Stops in the middle of a row that is wider than the check interval.</summary>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>A task that completes after the budget is checked.</returns>
    [Test]
    public async Task TryEncodeArithmeticPayload_WideRowOverBudget_ReturnsFalse(CancellationToken cancellationToken) =>
        await Assert.That(Encode(WideWidth, 1, SmallBudget, cancellationToken)).IsFalse();

    /// <summary>Stops at the start of a row after earlier rows used the budget.</summary>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>A task that completes after the budget is checked.</returns>
    [Test]
    public async Task TryEncodeArithmeticPayload_LaterRowOverBudget_ReturnsFalse(CancellationToken cancellationToken) =>
        await Assert.That(Encode(NarrowWidth, NarrowRows, SmallBudget, cancellationToken)).IsFalse();

    /// <summary>Completes when the budget is not limiting.</summary>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>A task that completes after the budget is checked.</returns>
    [Test]
    public async Task TryEncodeArithmeticPayload_UnlimitedBudget_ReturnsTrue(CancellationToken cancellationToken) =>
        await Assert.That(Encode(WideWidth, 1, long.MaxValue, cancellationToken)).IsTrue();

    /// <summary>Encodes a noisy image with the byte budget.</summary>
    /// <param name="width">The width in pixels.</param>
    /// <param name="height">The height in rows.</param>
    /// <param name="limit">The byte budget.</param>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>Whether the image fit the budget.</returns>
    private static bool Encode(int width, int height, long limit, CancellationToken cancellationToken)
    {
        var size = new ImageSize(width, height);
        var pixels = new byte[BilevelBitmap.GetLength(size)];
        for (var index = 0; index < pixels.Length; index++)
        {
            pixels[index] = (byte)(index * Spread);
        }

        var payload = new FaxPayloadStorage(Staging);
        try
        {
            return Jbig2Encoder.TryEncodeArithmeticPayload(pixels, size, ref payload, limit, cancellationToken);
        }
        finally
        {
            payload.Release();
        }
    }
}
