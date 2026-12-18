// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Fits;

/// <summary>Record and card sizes from FITS sections 3 and 4.</summary>
internal static class FitsFraming
{
    /// <summary>The byte count of every logical FITS block.</summary>
    internal const int BlockBytes = 2880;

    /// <summary>The byte count of each header card.</summary>
    internal const int CardBytes = 80;

    /// <summary>The width of a keyword field.</summary>
    internal const int KeywordBytes = 8;

    /// <summary>The first index of a value.</summary>
    internal const int ValueStart = 10;

    /// <summary>The exclusive end of a fixed-width value.</summary>
    internal const int ValueEnd = 30;

    /// <summary>The greatest axis count named by NAXISn cards.</summary>
    internal const int MaximumAxes = 999;

    /// <summary>The greatest axis count whose numbered ZNAXIS keywords fit eight characters.</summary>
    internal const int MaximumTileAxes = 99;

    /// <summary>The byte used to fill unused portions of a header.</summary>
    internal const byte Space = (byte)' ';

    /// <summary>Rounds up to a FITS block.</summary>
    /// <param name="bytes">The unpadded length.</param>
    /// <returns>The length including padding.</returns>
    internal static long Padded(int bytes) => (((long)bytes + BlockBytes - 1) / BlockBytes) * BlockBytes;
}
