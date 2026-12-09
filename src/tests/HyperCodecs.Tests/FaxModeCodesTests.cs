// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images;

namespace HyperCodecs.Tests;

/// <summary>Checks the two-dimensional mode codewords of T.6 Table 1 and their extension.</summary>
public sealed class FaxModeCodesTests
{
    /// <summary>Checks that an extension prefix cut off before its three subcode bits is reported as the end of the input.</summary>
    /// <param name="cancellationToken">Cancels the reader.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task TryRead_ExtensionPrefixWithoutSubcode_ReportsEndOfInput(CancellationToken cancellationToken) =>
        await Assert.That(Read([0x02], cancellationToken)).IsEqualTo(FaxReadError.EndOfInput);

    /// <summary>Checks that an unassigned extension subcode is refused.</summary>
    /// <param name="cancellationToken">Cancels the reader.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task TryRead_UnassignedExtension_ReportsInvalidExtension(CancellationToken cancellationToken) =>
        await Assert.That(Read([0x03, 0x00], cancellationToken)).IsEqualTo(FaxReadError.InvalidExtension);

    /// <summary>Checks that the uncompressed-mode extension is accepted.</summary>
    /// <param name="cancellationToken">Cancels the reader.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task TryRead_UncompressedExtension_Succeeds(CancellationToken cancellationToken) =>
        await Assert.That(Read([0x03, 0xC0], cancellationToken)).IsEqualTo(FaxReadError.None);

    /// <summary>Reads one mode code.</summary>
    /// <param name="source">The encoded bytes.</param>
    /// <param name="cancellationToken">Cancels the reader.</param>
    /// <returns>The outcome.</returns>
    private static FaxReadError Read(byte[] source, CancellationToken cancellationToken)
    {
        var bits = new FaxBits(source, false, cancellationToken);
        return FaxModeCodes.TryRead(ref bits, out _);
    }
}
