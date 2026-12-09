// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.TestImages;

namespace HyperCodecs.Tests;

/// <summary>Checks that damaged JPEG XT files are decoded or rejected with the documented exceptions only.</summary>
public sealed class JpegXtFuzzTests
{
    /// <summary>The seed that makes the generated cases repeatable.</summary>
    private const string Seed = "0N0XIzNsQ0O2";

    /// <summary>The cases tried for each test.</summary>
    private const int Cases = 1024;

    /// <summary>The most bytes a case changes.</summary>
    private const int MostChanges = 6;

    /// <summary>Checks that an alpha file with bytes changed and its end cut off decodes or is rejected.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_DamagedAlphaFile_DecodesOrThrowsDocumentedException(CancellationToken cancellationToken)
    {
        var file = JpegXtTestImages.Alpha(JpegXtTestImages.Side, cancellationToken);
        SampleDamage(file, damaged => Decode(damaged, cancellationToken));
        await Assert.That(file.Length).IsGreaterThan(0);
    }

    /// <summary>Checks that a high dynamic range file with bytes changed and its end cut off decodes or is rejected.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DecodeHighDynamicRange_DamagedFile_DecodesOrThrowsDocumentedException(CancellationToken cancellationToken)
    {
        var file = JpegXtTestImages.HighDynamicRange(JpegXtTestImages.Side, cancellationToken);
        SampleDamage(file, damaged => DecodeHighDynamicRange(damaged, cancellationToken));
        await Assert.That(file.Length).IsGreaterThan(0);
    }

    /// <summary>Checks that the extension scan of damaged files finishes or is rejected.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task IsExtended_DamagedFile_ReturnsOrThrowsInvalidData(CancellationToken cancellationToken)
    {
        var file = JpegXtTestImages.Alpha(JpegXtTestImages.Side, cancellationToken);
        SampleDamage(file, damaged => IsExtended(damaged, cancellationToken));
        await Assert.That(file.Length).IsGreaterThan(0);
    }

    /// <summary>Runs an action over files with bytes changed and their ends cut off.</summary>
    /// <param name="file">The undamaged file.</param>
    /// <param name="action">The action to run on each damaged copy.</param>
    private static void SampleDamage(byte[] file, Action<byte[]> action)
    {
        var changes = Gen.Select(Gen.Int[0, file.Length - 1], Gen.Byte, static (position, value) => new JpegXtFuzzChange(position, value)).Array[1, MostChanges];
        Gen.Select(changes, Gen.Int[1, file.Length], static (edits, length) => new JpegXtFuzzDamage(edits, length))
            .Sample(damage => action(damage.Apply(file)), seed: Seed, iter: Cases, threads: 1);
    }

    /// <summary>Decodes a file, accepting only the documented failures.</summary>
    /// <param name="file">The file.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    private static void Decode(byte[] file, CancellationToken cancellationToken)
    {
        var output = new byte[JpegXtTestImages.SampleCount];
        try
        {
            _ = JpegXtImages.Decode(file, output, cancellationToken);
        }
        catch (Exception exception) when (exception is InvalidDataException or NotSupportedException or ArgumentOutOfRangeException)
        {
            // The documented failures for damaged data. A damaged header can declare more pixels than the fixed buffer holds,
            // which the method documents as an out of range destination.
        }
    }

    /// <summary>Decodes a high dynamic range file, accepting only the documented failures.</summary>
    /// <param name="file">The file.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    private static void DecodeHighDynamicRange(byte[] file, CancellationToken cancellationToken)
    {
        var output = new Half[JpegXtTestImages.SampleCount];
        try
        {
            _ = JpegXtImages.DecodeHighDynamicRange(file, output, cancellationToken);
        }
        catch (Exception exception) when (exception is InvalidDataException or NotSupportedException or ArgumentOutOfRangeException)
        {
            // The documented failures for damaged data. A damaged header can declare more pixels than the fixed buffer holds,
            // which the method documents as an out of range destination.
        }
    }

    /// <summary>Scans a file for extensions, accepting only invalid data failures.</summary>
    /// <param name="file">The file.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    private static void IsExtended(byte[] file, CancellationToken cancellationToken)
    {
        try
        {
            _ = JpegXtImages.IsExtended(file, cancellationToken);
        }
        catch (InvalidDataException)
        {
            // The documented failure for damaged data.
        }
    }
}
