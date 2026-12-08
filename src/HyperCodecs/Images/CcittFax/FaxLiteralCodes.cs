// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;

namespace HyperCodecs.Images;

/// <summary>Reads and writes the uncompressed extension shared by T.4 and T.6.</summary>
internal static class FaxLiteralCodes
{
    /// <summary>The number of zeros for the all-white uncompressed code.</summary>
    private const int WhiteOnly = 5;

    /// <summary>The first zero count that signals an exit.</summary>
    private const int ExitStart = 6;

    /// <summary>The maximum width of an uncompressed code before the optional color tag.</summary>
    private const int LookupWidth = 11;

    /// <summary>Writes part or all of one uncompressed codeword.</summary>
    /// <param name="bits">The reader for subsequent codewords.</param>
    /// <param name="line">The current scan line.</param>
    /// <param name="pending">The remainder of a codeword, or the default value to read another.</param>
    /// <param name="remaining">Receives the remaining codeword or null when returning to run-length coding.</param>
    /// <returns>The result of reading the literal code.</returns>
    internal static FaxReadError TryWrite(scoped ref FaxBits bits, scoped ref FaxScanLine line, FaxLiteral pending, out FaxLiteral? remaining)
    {
        var error = TryRead(ref bits, pending, out var code);
        remaining = null;
        if (error != FaxReadError.None)
        {
            return error;
        }

        var zeros = Math.Min(code.Zeros, line.Remaining);
        line.WriteSamples(zeros, false);
        if (zeros < code.Zeros)
        {
            remaining = code with { Zeros = code.Zeros - zeros };
            return FaxReadError.None;
        }

        if (code.Exit)
        {
            line.Black = code.NextBlack;
            return FaxReadError.None;
        }

        if (code.Black)
        {
            if (line.Remaining == 0)
            {
                remaining = new(0, true, false, false);
                return FaxReadError.None;
            }

            line.WriteSamples(1, true);
        }

        remaining = default(FaxLiteral);
        return FaxReadError.None;
    }

    /// <summary>Reads the exit when an uncompressed code reaches the end of its line or block.</summary>
    /// <param name="bits">The reader positioned after the final pixel codeword.</param>
    /// <param name="pending">Any samples not written in the finished row.</param>
    /// <returns>The result of reading the terminating literal code.</returns>
    internal static FaxReadError TryFinishLiteral(ref FaxBits bits, FaxLiteral pending)
    {
        var error = TryRead(ref bits, pending, out var code);
        if (error != FaxReadError.None)
        {
            return error;
        }

        return code.Exit && code.Zeros == 0 ? FaxReadError.None : FaxReadError.LiteralTooLong;
    }

    /// <summary>Reads a raw pixel pattern or the exit with its run color tag.</summary>
    /// <param name="bits">The reader at an uncompressed codeword.</param>
    /// <param name="pending">A previously read literal, or default to read another.</param>
    /// <param name="code">Receives the decoded pattern and whether it exits uncompressed mode.</param>
    /// <returns>The result of reading the code.</returns>
    private static FaxReadError TryRead(ref FaxBits bits, FaxLiteral pending, out FaxLiteral code)
    {
        code = pending;
        if (pending != default)
        {
            return FaxReadError.None;
        }

        var prefix = bits.Peek(LookupWidth);
        if (prefix == 0)
        {
            return FaxReadError.InvalidLiteral;
        }

        var zeros = BitOperations.LeadingZeroCount((uint)prefix) - (sizeof(uint) * FaxBits.BitsPerByte) + LookupWidth;

        // The set bit is real input, since lookahead beyond the source is zero, so the skip cannot run past the end.
        bits.Skip(zeros + 1);
        if (zeros < ExitStart)
        {
            code = new(zeros, zeros != WhiteOnly, false, false);
            return FaxReadError.None;
        }

        var tag = bits.Peek(1);
        code = new(zeros - ExitStart, false, true, tag != 0);
        return bits.TrySkip(1) ? FaxReadError.None : FaxReadError.EndOfInput;
    }
}
