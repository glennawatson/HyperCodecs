// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs;

/// <summary>Checks whether a dependent picture can read the data it needs.</summary>
internal static class ReferencePictureProgress
{
    /// <summary>Accepts ready data even if another part of the reference picture failed.</summary>
    /// <param name="ready">Whether the requested lines or motion data are published.</param>
    /// <param name="decoding">The reference picture's live decode state.</param>
    /// <param name="aborted">The state that means the data cannot become ready.</param>
    /// <param name="failure">The codec-specific failure message.</param>
    /// <returns>Whether the data is ready.</returns>
    /// <exception cref="InvalidDataException">The reference picture failed before publishing the requested data.</exception>
    internal static bool ReadyOrThrow(bool ready, ref int decoding, int aborted, string failure)
    {
        if (!ready && Volatile.Read(ref decoding) == aborted)
        {
            throw new InvalidDataException(failure);
        }

        return ready;
    }
}
