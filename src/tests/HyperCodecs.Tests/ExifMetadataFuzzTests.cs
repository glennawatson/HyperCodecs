// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images;

namespace HyperCodecs.Tests;

/// <summary>Exercises bounded input mutations against JPEG and TIFF Exif entry points.</summary>
public sealed class ExifMetadataFuzzTests
{
    /// <summary>The number of repeatable mutations for each seed format.</summary>
    private const int MutationCount = 256;

    /// <summary>The seed for the mutation sequence.</summary>
    private const int RandomSeed = 2710;

    /// <summary>The interval between truncation trials.</summary>
    private const int TruncationInterval = 2;

    /// <summary>Checks that opening and reading mutated metadata only returns bounded data or rejects the input.</summary>
    /// <param name="jpeg">Whether to exercise JPEG framing around an Exif block.</param>
    /// <param name="cancellationToken">Cancels fixture reads or the mutation loop.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task ExifReaders_BoundedDeterministicMutations(bool jpeg, CancellationToken cancellationToken)
    {
        var seed = jpeg
            ? await File.ReadAllBytesAsync(Path.Combine(AppContext.BaseDirectory, "Fixtures", ExifMetadataReaderTests.ExifJpeg), cancellationToken)
            : Convert.FromHexString(ExifMetadataReaderTests.UncompressedThumbnail);
        var random = new SeededRandom(RandomSeed);
        var buffer = new byte[seed.Length];
        var valid = 0;
        for (var trial = 0; trial < MutationCount; trial++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            seed.AsSpan().CopyTo(buffer);
            var length = trial % TruncationInterval == 0 ? random.Next(seed.Length) : seed.Length;
            buffer[random.Next(seed.Length)] ^= (byte)random.Next(1, byte.MaxValue + 1);
            if (ExerciseMetadata(buffer.AsMemory(0, length), jpeg, cancellationToken))
            {
                valid++;
            }
        }

        await Assert.That(valid).IsGreaterThan(0);
        await Assert.That(valid).IsLessThan(MutationCount);
    }

    /// <summary>Visits the tag and thumbnail paths touched by the seed inputs.</summary>
    /// <param name="data">The mutated bytes.</param>
    /// <param name="jpeg">Whether the bytes are framed as a JPEG.</param>
    /// <param name="cancellationToken">Cancels metadata parsing.</param>
    /// <returns>Whether the bytes still open and their fields can be read.</returns>
    private static bool ExerciseMetadata(ReadOnlyMemory<byte> data, bool jpeg, CancellationToken cancellationToken)
    {
        try
        {
            if (!TryOpen(data, jpeg, cancellationToken, out var metadata))
            {
                return false;
            }

            const ushort CameraMake = 0x010F;
            const ushort ExposureTime = 0x829A;
            _ = metadata.TryGetTag(ExifDirectory.Primary, CameraMake, cancellationToken, out _);
            _ = metadata.TryGetTag(ExifDirectory.Exif, ExposureTime, cancellationToken, out _);
            _ = metadata.TryGetTag(ExifDirectory.GlobalPositioningSystem, 1, cancellationToken, out _);
            _ = metadata.TryGetTag(ExifDirectory.Interoperability, 1, cancellationToken, out _);
            for (var index = 0; index < metadata.ThumbnailStripCount; index++)
            {
                _ = metadata.GetThumbnailStrip(index, cancellationToken);
            }

            return true;
        }
        catch (InvalidDataException)
        {
            return false;
        }
    }

    /// <summary>Opens a metadata view using the selected entry point.</summary>
    /// <param name="data">The mutated bytes.</param>
    /// <param name="jpeg">Whether the bytes are framed as a JPEG.</param>
    /// <param name="cancellationToken">Cancels metadata parsing.</param>
    /// <param name="metadata">The Exif view, if found.</param>
    /// <returns>Whether an Exif block was present.</returns>
    private static bool TryOpen(ReadOnlyMemory<byte> data, bool jpeg, CancellationToken cancellationToken, out ExifMetadata metadata)
    {
        if (jpeg)
        {
            return ExifMetadataReader.TryReadJpeg(data, cancellationToken, out metadata);
        }

        metadata = ExifMetadataReader.Read(data, cancellationToken);
        return true;
    }
}
