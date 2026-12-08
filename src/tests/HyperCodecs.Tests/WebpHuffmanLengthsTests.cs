// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images.Webp;

namespace HyperCodecs.Tests;

/// <summary>Checks the bounded Huffman code lengths for skewed symbol counts.</summary>
public sealed class WebpHuffmanLengthsTests
{
    /// <summary>The number of Fibonacci-weighted symbols, enough to exceed the length limit.</summary>
    private const int Symbols = 20;

    /// <summary>The count of seed values before the recurrence.</summary>
    private const int Seeds = 2;

    /// <summary>The weight of a one-bit code.</summary>
    private const double Half = 0.5;

    /// <summary>The length limit of the prefix alphabet.</summary>
    private const int MaximumLength = 15;

    /// <summary>Falls back to a complete balanced tree when the optimal tree is too deep.</summary>
    /// <param name="spacing">The distance between used symbols; larger values leave unused symbols between them.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    [Arguments(1)]
    [Arguments(2)]
    public async Task Build_FibonacciCounts_UsesCompleteBoundedTree(int spacing)
    {
        var used = new int[Symbols];
        used[0] = 1;
        used[1] = 1;
        for (var index = Seeds; index < Symbols; index++)
        {
            used[index] = used[index - 1] + used[index - Seeds];
        }

        var frequencies = new int[Symbols * spacing];
        for (var index = 0; index < Symbols; index++)
        {
            frequencies[index * spacing] = used[index];
        }

        var lengths = new byte[frequencies.Length];
        var count = WebpHuffmanLengths.Build(frequencies, lengths, MaximumLength);
        double kraft = 0;
        foreach (var length in lengths.Where(static length => length != 0))
        {
            kraft += Math.Pow(Half, length);
        }

        await Assert.That(count).IsEqualTo(Symbols);
        await Assert.That((int)lengths.Max()).IsLessThanOrEqualTo(MaximumLength);
        await Assert.That(kraft).IsEqualTo(1.0);
    }
}
