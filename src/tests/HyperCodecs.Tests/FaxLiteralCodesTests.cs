// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images;

namespace HyperCodecs.Tests;

/// <summary>Checks the uncompressed-mode codewords shared by the T.4 and T.6 extensions.</summary>
public sealed class FaxLiteralCodesTests
{
    /// <summary>The width of the scan lines used by the tests.</summary>
    private const int Width = 8;

    /// <summary>Checks that white samples beyond the scan line are kept for the next line.</summary>
    /// <param name="cancellationToken">Cancels the reader.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task TryWrite_PendingWhiteRunLongerThanLine_KeepsTheRemainder(CancellationToken cancellationToken)
    {
        const int Overflow = 3;
        const int PendingZeros = Width + Overflow;
        var result = Write([], new(PendingZeros, true, false, false), cancellationToken);
        await Assert.That(result.Error).IsEqualTo(FaxReadError.None);
        await Assert.That(result.Remaining).IsEqualTo(new FaxLiteral(Overflow, true, false, false));
    }

    /// <summary>Checks that a codeword with no set bit in its first eleven bits is refused.</summary>
    /// <param name="cancellationToken">Cancels the reader.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task TryFinishLiteral_NoCodeword_ReportsInvalidLiteral(CancellationToken cancellationToken) =>
        await Assert.That(Finish([], default, cancellationToken)).IsEqualTo(FaxReadError.InvalidLiteral);

    /// <summary>Checks that an exit code cut off before its colour tag is reported as the end of the input.</summary>
    /// <param name="cancellationToken">Cancels the reader.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task TryWrite_ExitWithoutColourTag_ReportsEndOfInput(CancellationToken cancellationToken)
    {
        var result = Write([0x01], default, cancellationToken);
        await Assert.That(result.Error).IsEqualTo(FaxReadError.EndOfInput);
        await Assert.That(result.Remaining).IsNull();
    }

    /// <summary>Checks that an exit code that still has white samples to write is not a valid finish.</summary>
    /// <param name="cancellationToken">Cancels the reader.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task TryFinishLiteral_ExitWithWhiteSamples_ReportsLiteralTooLong(CancellationToken cancellationToken) =>
        await Assert.That(Finish([], new(1, false, true, false), cancellationToken)).IsEqualTo(FaxReadError.LiteralTooLong);

    /// <summary>Checks that a finished exit code is accepted.</summary>
    /// <param name="cancellationToken">Cancels the reader.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task TryFinishLiteral_ExitWithoutSamples_Succeeds(CancellationToken cancellationToken) =>
        await Assert.That(Finish([], new(0, false, true, true), cancellationToken)).IsEqualTo(FaxReadError.None);

    /// <summary>Writes one literal code into a fresh scan line.</summary>
    /// <param name="source">The encoded bytes.</param>
    /// <param name="pending">The pending literal.</param>
    /// <param name="cancellationToken">Cancels the reader.</param>
    /// <returns>The outcome and the literal left over.</returns>
    private static WriteResult Write(byte[] source, FaxLiteral pending, CancellationToken cancellationToken)
    {
        var bits = new FaxBits(source, false, cancellationToken);
        var line = new FaxScanLine(new byte[1], Width);
        var error = FaxLiteralCodes.TryWrite(ref bits, ref line, pending, out var remaining);
        return new(error, remaining);
    }

    /// <summary>Finishes a literal code.</summary>
    /// <param name="source">The encoded bytes.</param>
    /// <param name="pending">The pending literal.</param>
    /// <param name="cancellationToken">Cancels the reader.</param>
    /// <returns>The outcome.</returns>
    private static FaxReadError Finish(byte[] source, FaxLiteral pending, CancellationToken cancellationToken)
    {
        var bits = new FaxBits(source, false, cancellationToken);
        return FaxLiteralCodes.TryFinishLiteral(ref bits, pending);
    }

    /// <summary>The outcome of writing one literal code.</summary>
    /// <param name="Error">The read result.</param>
    /// <param name="Remaining">The literal left for the next line, if any.</param>
    private readonly record struct WriteResult(FaxReadError Error, FaxLiteral? Remaining);
}
