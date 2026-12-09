// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images;

namespace HyperCodecs.Tests;

/// <summary>Exercises bounded truncation and byte mutation of small valid DNG seeds.</summary>
public sealed class DngImagesFuzzerTests
{
    /// <summary>The fixed seed for repeatable byte mutation masks.</summary>
    private const int Seed = 0x0D46;

    /// <summary>The number of thumbnail pixels in the fixture.</summary>
    private const int PreviewWidth = 2;

    /// <summary>Tries each file prefix and one deterministic mutation at each byte position.</summary>
    /// <param name="bigTiff">Whether the seed uses 64-bit TIFF offsets.</param>
    /// <param name="losslessJpeg">Whether the seed's raw strip is lossless JPEG.</param>
    /// <param name="cancellationToken">Cancels the exercise.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    [Arguments(false, false)]
    [Arguments(true, false)]
    [Arguments(false, true)]
    public async Task Decode_MutatedDirectoriesAndPayloads_BoundsEveryRead(bool bigTiff, bool losslessJpeg, CancellationToken cancellationToken)
    {
        var input = DngFixture.Create(!bigTiff, bigTiff, losslessJpeg);
        var mutation = input.AsSpan().ToArray();
        var samples = new uint[DngFixture.Width * DngFixture.Height];
        var preview = new byte[new ImageSize(PreviewWidth, 1).RedGreenBlueAlphaByteCount];
        var random = new SeededRandom(Seed);
        for (var index = 0; index < input.Length; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Exercise(input.AsMemory(0, index), samples, preview, cancellationToken);
            mutation[index] ^= (byte)random.Next(1, byte.MaxValue + 1);
            Exercise(mutation, samples, preview, cancellationToken);
            mutation[index] = input[index];
        }

        await Assert.That(DngImages.Matches(mutation, cancellationToken)).IsTrue();
        await Assert.That(DngImages.DecodeRaw(mutation, samples, cancellationToken).SampleCount).IsEqualTo(samples.Length);
    }

    /// <summary>Allows format errors and short caller buffers, but not incidental bounds exceptions.</summary>
    /// <param name="input">The truncated or mutated encoded file.</param>
    /// <param name="samples">The fixed-size output for raw samples.</param>
    /// <param name="preview">The fixed-size output for rendered red-green-blue-alpha.</param>
    /// <param name="cancellationToken">Cancels metadata and pixel decoding.</param>
    private static void Exercise(ReadOnlyMemory<byte> input, uint[] samples, byte[] preview, CancellationToken cancellationToken)
    {
        _ = DngImages.Matches(input.Span, cancellationToken);
        TryReadMetadata(input.Span, cancellationToken);
        TryDecodeRaw(input.Span, samples, cancellationToken);
        TryDecodePreview(input, preview, cancellationToken);
    }

    /// <summary>Exercises DNG metadata independently of pixel decoding.</summary>
    /// <param name="source">The truncated or mutated encoded file.</param>
    /// <param name="cancellationToken">Cancels metadata parsing.</param>
    private static void TryReadMetadata(ReadOnlySpan<byte> source, CancellationToken cancellationToken)
    {
        try
        {
            _ = DngImages.ReadMetadata(source, cancellationToken);
        }
        catch (Exception exception) when (exception is InvalidDataException or NotSupportedException)
        {
            // Unsupported metadata and invalid data are part of the format contract.
        }
    }

    /// <summary>Exercises raw decoding with a bounded caller buffer.</summary>
    /// <param name="source">The truncated or mutated encoded file.</param>
    /// <param name="destination">The fixed-size destination for raw samples.</param>
    /// <param name="cancellationToken">Cancels raw decoding.</param>
    private static void TryDecodeRaw(ReadOnlySpan<byte> source, Span<uint> destination, CancellationToken cancellationToken)
    {
        try
        {
            _ = DngImages.DecodeRaw(source, destination, cancellationToken);
        }
        catch (Exception exception) when (IsExpectedDecodeFailure(exception))
        {
            // Mutations can also describe a valid image that does not fit this buffer.
        }
    }

    /// <summary>Exercises preview decoding with a bounded caller buffer.</summary>
    /// <param name="source">The truncated or mutated encoded file.</param>
    /// <param name="destination">The fixed-size destination for red-green-blue-alpha pixels.</param>
    /// <param name="cancellationToken">Cancels preview decoding.</param>
    private static void TryDecodePreview(ReadOnlyMemory<byte> source, Span<byte> destination, CancellationToken cancellationToken)
    {
        try
        {
            _ = DngImages.DecodePreview(source, destination, cancellationToken);
        }
        catch (Exception exception) when (IsExpectedDecodeFailure(exception))
        {
            // Mutations can also describe a valid preview that does not fit this buffer.
        }
    }

    /// <summary>Distinguishes reported format or buffer failures from runtime bounds errors.</summary>
    /// <param name="exception">The exception produced by the decoder.</param>
    /// <returns>Whether the exception reports a supported kind of format or buffer rejection.</returns>
    private static bool IsExpectedDecodeFailure(Exception exception) =>
        exception is InvalidDataException or NotSupportedException or ArgumentOutOfRangeException { ParamName: "destination" };
}
