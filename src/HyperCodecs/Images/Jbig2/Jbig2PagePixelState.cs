// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jbig2;

/// <summary>Tracks whether page storage contains real samples or a deferred solid fill.</summary>
internal enum Jbig2PagePixelState
{
    /// <summary>The caller's bytes contain the current page.</summary>
    Populated = 0,

    /// <summary>The page is all white and has not been written.</summary>
    EmptyWhite = 1,

    /// <summary>The page is all black and has not been written.</summary>
    EmptyBlack = 2,
}
