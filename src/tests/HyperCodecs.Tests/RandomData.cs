// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>Makes data from a seed, so a test that fails can be run again with the same data.</summary>
internal static class RandomData
{
    /// <summary>Makes random bytes.</summary>
    /// <param name="seed">The seed.</param>
    /// <param name="length">The number of bytes.</param>
    /// <returns>The bytes.</returns>
    internal static byte[] Bytes(int seed, int length)
    {
        var random = new SeededRandom(seed);
        var data = new byte[length];
        random.NextBytes(data);
        return data;
    }
}
