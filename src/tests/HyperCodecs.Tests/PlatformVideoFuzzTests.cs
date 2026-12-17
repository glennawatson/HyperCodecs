// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using CsCheck;
using HyperCodecs.Platform.Video;

namespace HyperCodecs.Tests;

/// <summary>Exercises random, truncated and bit-flipped input in the byte stream readers.</summary>
public sealed class PlatformVideoFuzzTests
{
    /// <summary>The deterministic CsCheck seed.</summary>
    private const string Seed = "0N0XIzNsQ0O2";

    /// <summary>The number of examples per byte stream property.</summary>
    private const int Cases = 512;

    /// <summary>The most bytes of random data tried.</summary>
    private const int LongestRandomInput = 256;

    /// <summary>The number of bits in a byte.</summary>
    private const int ByteBits = 8;

    /// <summary>The longest length field of a packet.</summary>
    private const int LongestLengthSize = 5;

    /// <summary>Checks that random bytes as a byte stream or as length prefixed packets are split without an exception.</summary>
    /// <param name="cancellationToken">Cancels generated cases.</param>
    [Test]
    public void AnnexB_RandomBytes_AreSplitWithoutAnException(CancellationToken cancellationToken) =>
        Gen.Select(Gen.Byte.Array[0, LongestRandomInput], Gen.Int[0, LongestLengthSize], static (data, lengthSize) => (data, lengthSize))
            .Sample(
                input =>
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var units = new List<Range>();
                    AnnexB.ListUnits(input.data, units);
                    _ = AnnexB.WriteUnits(input.data, input.lengthSize, new ArrayBufferWriter<byte>());
                    foreach (var codec in new[] { MediaCodec.H264, MediaCodec.H265 })
                    {
                        _ = AnnexB.LengthSize(codec, input.data);
                        _ = AnnexB.WriteParameterSets(codec, input.data, new ArrayBufferWriter<byte>());
                    }
                },
                seed: Seed,
                iter: Cases,
                threads: 1);
}
