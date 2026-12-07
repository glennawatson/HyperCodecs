// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images.Jbig2;

namespace HyperCodecs.Tests;

/// <summary>Checks segment addresses when the batch needs more than one rental.</summary>
public sealed class RetainedBilevelPayloadsTests
{
    /// <summary>Checks that each candidate stays intact after crossing block boundaries.</summary>
    /// <returns>The saved payload assertions.</returns>
    [Test]
    public async Task Add_PayloadsAcrossBlocks_PreservesEarlierBytes()
    {
        const int LargeLength = 137 * 1024;
        const byte Prefix = 0x7C;
        const byte Middle = 0xD1;
        const byte Suffix = 0x04;
        var large = new byte[LargeLength];
        large.AsSpan().Fill(Middle);
        RetainedBilevelPayloads payloads = default;
        bool correct;
        try
        {
            var first = payloads.Add([Prefix]);
            var second = payloads.Add(large);
            var third = payloads.Add([Suffix]);
            var empty = payloads.Add([]);
            correct = first.Block != second.Block && second.Block == third.Block
                && payloads.Read(first).SequenceEqual([Prefix]) && payloads.Read(second).SequenceEqual(large)
                && payloads.Read(third).SequenceEqual([Suffix]) && payloads.Read(empty).IsEmpty;
        }
        finally
        {
            payloads.Release();
        }

        await Assert.That(correct).IsTrue();
    }
}
