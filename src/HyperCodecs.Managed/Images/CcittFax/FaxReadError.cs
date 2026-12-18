// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images;

/// <summary>A malformed fax code or row, reported without throwing until recovery is ruled out.</summary>
internal enum FaxReadError
{
    /// <summary>The operation succeeded.</summary>
    None = 0,

    /// <summary>The bitstream ended within a code.</summary>
    EndOfInput = 1,

    /// <summary>The run prefix is not assigned.</summary>
    InvalidRun = 2,

    /// <summary>The run cannot fit the remaining line.</summary>
    RunTooLong = 3,

    /// <summary>The two-dimensional mode prefix is not assigned.</summary>
    InvalidMode = 4,

    /// <summary>The mode extension is not assigned.</summary>
    InvalidExtension = 5,

    /// <summary>The uncompressed code is not assigned.</summary>
    InvalidLiteral = 6,

    /// <summary>The unfinished literal exceeds the line or block.</summary>
    LiteralTooLong = 7,

    /// <summary>The enclosing format forbids an uncompressed extension.</summary>
    LiteralForbidden = 8,

    /// <summary>The next changing element is outside the remaining line.</summary>
    InvalidChange = 9,

    /// <summary>The required line synchronization code is missing.</summary>
    MissingEndOfLine = 10,

    /// <summary>The line is not aligned through legal zero fill.</summary>
    InvalidPadding = 11,

    /// <summary>The first mixed Group 3 line is not one-dimensional.</summary>
    InvalidFirstMixedRow = 12,
}
