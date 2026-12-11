// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Compression;

namespace HyperCodecs.Tests;

/// <summary>Checks the buffer and cancellation rules shared by PDF stream filters.</summary>
public sealed class PdfFilterChecksTests
{
    /// <summary>Verifies that a short destination is rejected even when the input and output are separate.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task CheckDestination_TooShort_Throws() =>
        await Assert.That(static () => PdfFilterChecks.CheckDestination([0], [], 1)).Throws<ArgumentException>();

    /// <summary>Verifies that sufficient capacity does not permit the input and output to overlap.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task CheckDestination_OverlappingBuffers_Throws()
    {
        var buffer = new byte[1];
        await Assert.That(() => PdfFilterChecks.CheckDestination(buffer, buffer, buffer.Length)).Throws<ArgumentException>();
    }

    /// <summary>Verifies that a canceled token is observed at a block boundary, not between boundaries.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task CheckCancellation_BlockBoundary_ObservesCanceledToken()
    {
        const int BlockLength = 16;
        var token = new CancellationToken(canceled: true);
        PdfFilterChecks.CheckCancellation(BlockLength - 1, BlockLength - 1, token);
        await Assert.That(() => PdfFilterChecks.CheckCancellation(BlockLength, BlockLength - 1, token)).Throws<OperationCanceledException>();
    }
}
