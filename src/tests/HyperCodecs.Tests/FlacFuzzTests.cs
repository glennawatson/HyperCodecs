// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using CsCheck;

namespace HyperCodecs.Tests;

/// <summary>Checks that damaged FLAC files and frames fail only with <see cref="InvalidDataException"/>, or not at all.</summary>
public sealed class FlacFuzzTests
{
    /// <summary>The seed that makes the generated cases repeatable.</summary>
    private const string Seed = "0N0XIzNsQ0O4";

    /// <summary>The cases tried for each test.</summary>
    private const int Cases = 300;

    /// <summary>The most bytes a case changes.</summary>
    private const int MostChanges = 8;

    /// <summary>The frames of the sound of the files.</summary>
    private const int Frames = 9000;

    /// <summary>The bytes at the start of the file where the metadata and first frame headers are.</summary>
    private const int StartBytes = FlacContainerFiles.InformationEnd + 400;

    /// <summary>The most bytes of a random file.</summary>
    private const int MostRandomBytes = 400;

    /// <summary>Checks that files with bytes changed and their ends cut off open or not, and decode or fail with invalid data.</summary>
    /// <param name="cancellationToken">Cancels the encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_DamagedFile_OpensOrFailsAsInvalidData(CancellationToken cancellationToken)
    {
        var file = FlacContainerFiles.Encode(Frames, cancellationToken);
        var changes = Gen.Select(Gen.Int[0, file.Length - 1], Gen.Byte, static (position, value) => (position, value)).Array[1, MostChanges];
        Gen.Select(changes, Gen.Int[1, file.Length], static (edits, length) => (edits, length))
            .Sample(damage => ReadEverything(Damage(file, damage.edits, damage.length)), seed: Seed, iter: Cases, threads: 1);
        await Assert.That(file.Length).IsGreaterThan(0);
    }

    /// <summary>Checks that damage inside the metadata and the first frames, where the structure is, opens or not and decodes or fails as invalid data.</summary>
    /// <param name="cancellationToken">Cancels the encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_DamagedStart_OpensOrFailsAsInvalidData(CancellationToken cancellationToken)
    {
        var file = FlacContainerFiles.Encode(Frames, cancellationToken);
        var changes = Gen.Select(Gen.Int[0, StartBytes], Gen.Byte, static (position, value) => (position, value)).Array[1, MostChanges];
        changes.Sample(edits => ReadEverything(Damage(file, edits, file.Length)), seed: Seed, iter: Cases, threads: 1);
        await Assert.That(file.Length).IsGreaterThan(StartBytes);
    }

    /// <summary>Checks that random bytes after a good header are read without anything but invalid data.</summary>
    /// <param name="cancellationToken">Cancels the encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_RandomBytesAfterTheMetadata_FailsOnlyAsInvalidData(CancellationToken cancellationToken)
    {
        var file = FlacContainerFiles.Encode(Frames, cancellationToken);
        var head = file.AsSpan(0, FlacContainerFiles.InformationEnd).ToArray();
        Gen.Byte.Array[0, MostRandomBytes].Sample(body => ReadEverything([.. head, .. body]), seed: Seed, iter: Cases, threads: 1);
        await Assert.That(head.Length).IsEqualTo(FlacContainerFiles.InformationEnd);
    }

    /// <summary>Copies a file with bytes changed and the end cut off.</summary>
    /// <param name="file">The file.</param>
    /// <param name="edits">The positions and values of the changes.</param>
    /// <param name="length">The length to keep.</param>
    /// <returns>The damaged copy.</returns>
    private static byte[] Damage(byte[] file, (int Position, byte Value)[] edits, int length)
    {
        var copy = file.AsSpan(0, Math.Min(length, file.Length)).ToArray();
        foreach (var (position, value) in edits)
        {
            if (position < copy.Length)
            {
                copy[position] = value;
            }
        }

        return copy;
    }

    /// <summary>Opens a file, reads every packet and decodes it, accepting only invalid data as a failure.</summary>
    /// <param name="file">The bytes.</param>
    /// <returns>Always <see langword="true"/> when nothing but invalid data was thrown.</returns>
    private static bool ReadEverything(byte[] file)
    {
        using var container = FlacContainerFiles.Open(file);
        if (container is null)
        {
            return true;
        }

        using var decoder = AudioDecoders.Create(container.Tracks[0]);
        var packet = new MediaPacket();
        var output = new PcmBuffer();
        while (container.ReadPacket(packet))
        {
            try
            {
                decoder?.Decode(packet, output);
            }
            catch (InvalidDataException)
            {
                // Damage is allowed to make a frame invalid.
            }
        }

        return true;
    }
}
