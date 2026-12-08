// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images.Webp;

namespace HyperCodecs.Tests;

/// <summary>Checks the per-macroblock skip flag of lossy WebP frames.</summary>
public sealed class WebpMacroblockSkipTests
{
    /// <summary>The probability used for a coded skip flag.</summary>
    private const int Probability = 128;

    /// <summary>Gets partition bytes that decode to a zero and a one.</summary>
    /// <returns>The partition bytes.</returns>
    public static IEnumerable<Func<byte[]>> Partitions()
    {
        yield return static () => [0, 0, 0, 0];
        yield return static () => [byte.MaxValue, byte.MaxValue, byte.MaxValue, byte.MaxValue];
    }

    /// <summary>Reports no skip when the frame codes no flag.</summary>
    /// <returns>The pending assertion.</returns>
    [Test]
    public async Task ReadSkip_NoFlagCoded_IsFalse()
    {
        var skipped = ReadSkip([byte.MaxValue, byte.MaxValue, byte.MaxValue, byte.MaxValue], -1);
        await Assert.That(skipped).IsFalse();
    }

    /// <summary>Reads the coded flag when the frame has a skip probability.</summary>
    /// <param name="partition">The partition bytes.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    [MethodDataSource(nameof(Partitions))]
    public async Task ReadSkip_FlagCoded_MatchesTheBoolean(byte[] partition)
    {
        var expected = ReadFlag(partition);
        await Assert.That(ReadSkip(partition, Probability)).IsEqualTo(expected);
    }

    /// <summary>Reads the flag with the macroblock helper.</summary>
    /// <param name="partition">The partition bytes.</param>
    /// <param name="probability">The skip probability.</param>
    /// <returns>The skip result.</returns>
    private static bool ReadSkip(byte[] partition, int probability)
    {
        var control = new Vp8Boolean(partition);
        return Vp8Macroblock.ReadSkip(ref control, probability);
    }

    /// <summary>Reads one boolean directly.</summary>
    /// <param name="partition">The partition bytes.</param>
    /// <returns>The decoded boolean.</returns>
    private static bool ReadFlag(byte[] partition)
    {
        var control = new Vp8Boolean(partition);
        return control.Read(Probability) != 0;
    }
}
