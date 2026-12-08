// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images;
using HyperCodecs.Images.Jbig2;

namespace HyperCodecs.Tests;

/// <summary>Checks the standalone file header and end-of-file rules of the segment reader.</summary>
public sealed class Jbig2StandaloneHeaderTests
{
    /// <summary>The file flags for a sequential file with no page count.</summary>
    private const byte SequentialUnknownPages = 0x03;

    /// <summary>A file flag that no version of the format defines.</summary>
    private const byte UndefinedFlag = 0x80;

    /// <summary>The number of the end-of-file segment.</summary>
    private const uint EndNumber = 1;

    /// <summary>The standalone file signature.</summary>
    private static readonly byte[] Signature = [0x97, 0x4A, 0x42, 0x32, 0x0D, 0x0A, 0x1A, 0x0A];

    /// <summary>Rejects file flags that this decoder does not know.</summary>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>A task that completes after the header is rejected.</returns>
    [Test]
    public async Task Create_UndefinedFileFlag_ThrowsNotSupported(CancellationToken cancellationToken)
    {
        var file = Jbig2TestStream.Join(Signature, [UndefinedFlag]);
        await Assert.That(() => Read(file, cancellationToken)).Throws<NotSupportedException>();
    }

    /// <summary>Rejects bytes after the end-of-file segment.</summary>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>A task that completes after the file is rejected.</returns>
    [Test]
    public async Task TryRead_DataAfterEndOfFile_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        var end = Jbig2TestStream.Segment(EndNumber, SegmentPayloads.EndOfFile, 0, []);
        var file = Jbig2TestStream.Join(Signature, [SequentialUnknownPages], end, [0]);
        await Assert.That(() => Read(file, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Reads the first segment of a standalone file.</summary>
    /// <param name="file">The file bytes.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    private static void Read(byte[] file, CancellationToken cancellationToken)
    {
        var reader = new Jbig2SegmentReader(file, false, cancellationToken);
        _ = reader.TryRead(out _, cancellationToken);
    }
}
