// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Containers;

/// <summary>Turns the length a file's index adds up to into a <see cref="TimeSpan"/>.</summary>
internal static class ContainerDuration
{
    /// <summary>Converts a length in seconds that a file's timestamps gave.</summary>
    /// <param name="seconds">The seconds.</param>
    /// <returns>The length.</returns>
    /// <exception cref="InvalidDataException">The timestamps give a length that is not a number, is negative, or is longer than a <see cref="TimeSpan"/> holds.</exception>
    internal static TimeSpan FromSeconds(double seconds) =>
        seconds is >= 0 && seconds < TimeSpan.MaxValue.TotalSeconds
            ? TimeSpan.FromSeconds(seconds)
            : throw new InvalidDataException("The file's timestamps give a length that cannot be represented.");
}
