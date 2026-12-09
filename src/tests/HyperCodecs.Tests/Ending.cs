// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>The shapes of the bits that follow the last macroblock of an H.263 picture.</summary>
public enum Ending
{
    /// <summary>A whole byte of zero bits, so no bits are left over.</summary>
    Nothing = 0,

    /// <summary>Zero bits that fill the last byte.</summary>
    ZeroFill = 1,

    /// <summary>A stuffing code.</summary>
    Stuffing = 2,

    /// <summary>An end of sequence code.</summary>
    EndCode = 3,

    /// <summary>Zero bits that fill the byte, then an end of sequence code.</summary>
    FillThenEndCode = 4,

    /// <summary>A one bit where the fill should be zero.</summary>
    FillWithOne = 5,

    /// <summary>A code that is not the end of sequence code.</summary>
    CodeAfterPicture = 6,

    /// <summary>A reader that has gone past its data.</summary>
    Overrun = 7,
}
