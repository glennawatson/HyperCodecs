// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Images.Tiff;

namespace HyperCodecs.Tests;

/// <summary>Checks shared byte-row restoration for memory and seekable TIFF decoding.</summary>
public sealed class TiffPredictorTests
{
    /// <summary>Checks per-channel reconstruction, byte wraparound, and a single-pixel row.</summary>
    /// <param name="encoded">The row after horizontal differencing.</param>
    /// <param name="channels">The number of interleaved channels.</param>
    /// <param name="expected">The original row in hexadecimal.</param>
    /// <returns>A task representing the assertion.</returns>
    [Test]
    [Arguments("FF02FF02", 1, "FF010002")]
    [Arguments("FA010507FF020A0100", 3, "FA01050100070B0107")]
    [Arguments("ABCDEF", 3, "ABCDEF")]
    public async Task ReverseBytes_RestoresEachChannel(string encoded, int channels, string expected)
    {
        var row = Convert.FromHexString(encoded);
        TiffPredictor.ReverseBytes(row, channels);
        await Assert.That(Convert.ToHexString(row)).IsEqualTo(expected);
    }

    /// <summary>Checks byte wraparound, vector carry, and incomplete final pixels across generated rows.</summary>
    /// <param name="cancellationToken">Cancels sampling and prediction.</param>
    [Test]
    public void ReverseBytes_InterleavedGeneratedRows_RestoresEveryByte(CancellationToken cancellationToken)
    {
        const int MaximumLength = 263;
        const int Iterations = 256;
        Gen.SelectMany(Gen.Int[1, MaximumLength], static length => Gen.Byte.Array[length]).Sample(
            row => RoundTrip(row, TiffRedGreenBlue8.Components, cancellationToken) && RoundTrip(row, ImageSize.PixelBytes, cancellationToken),
            iter: Iterations,
            threads: 1);
    }

    /// <summary>Computes independent byte differences and compares their decoded bytes.</summary>
    /// <param name="original">The generated row before prediction.</param>
    /// <param name="channels">The byte distance between corresponding samples.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>Whether prediction left every sample unchanged after round trip.</returns>
    private static bool RoundTrip(byte[] original, int channels, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var differences = (byte[])original.Clone();
        for (var index = channels; index < differences.Length; index++)
        {
            differences[index] = unchecked((byte)(original[index] - original[index - channels]));
        }

        TiffPredictor.ReverseBytes(differences, channels);
        return differences.AsSpan().SequenceEqual(original);
    }
}
