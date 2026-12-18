// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Images;

/// <summary>Turns unrecoverable fax decoder errors into stream exceptions.</summary>
internal static class FaxReadErrors
{
    /// <summary>Throws only when the decoder reported an error.</summary>
    /// <param name="error">The outcome of the last decode operation.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void ThrowIfError(FaxReadError error)
    {
        if (error != FaxReadError.None)
        {
            Throw(error);
        }
    }

    /// <summary>Reports an error after recovery was skipped or could not succeed.</summary>
    /// <param name="error">The reason the code could not be read.</param>
    /// <exception cref="InvalidDataException">The fax stream is malformed.</exception>
    [DoesNotReturn]
    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static void Throw(FaxReadError error) => throw new InvalidDataException(error switch
    {
        FaxReadError.EndOfInput => "The CCITT codeword extends past the end of the input.",
        FaxReadError.InvalidRun => "Invalid CCITT run code.",
        FaxReadError.RunTooLong => "The CCITT run exceeds the remaining scan line.",
        FaxReadError.InvalidMode => "Invalid CCITT two-dimensional mode code.",
        FaxReadError.InvalidExtension => "Unassigned CCITT fax extension.",
        FaxReadError.InvalidLiteral => "Invalid CCITT uncompressed code.",
        FaxReadError.LiteralTooLong => "The uncompressed code exceeds the bounds of its line or block.",
        FaxReadError.LiteralForbidden => "The enclosing format forbids the CCITT uncompressed extension.",
        FaxReadError.InvalidChange => "The CCITT changing element is outside the scan line.",
        FaxReadError.MissingEndOfLine => "The PDF fax row lacks its required end-of-line code.",
        FaxReadError.InvalidPadding => "The PDF fax row is not padded with zero bits.",
        FaxReadError.InvalidFirstMixedRow => "The first mixed T.4 scan line must be one-dimensional.",
        _ => "Invalid CCITT fax stream.",
    });
}
