// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>Checks forward lookup conversion for tables with flat and steep segments.</summary>
public sealed class Jpeg2000NonlinearLookupTests
{
    /// <summary>The number of byte values.</summary>
    private const int ByteCodes = byte.MaxValue + 1;

    /// <summary>The main-header selector.</summary>
    private const int MainHeader = -1;

    /// <summary>The coded precision of the component.</summary>
    private const int FourBits = 4;

    /// <summary>The largest decoded value of the steep tables.</summary>
    private const int SteepMaximum = 0x1E;

    /// <summary>Skips flat intervals when splitting a curve into monotone runs.</summary>
    /// <param name="token">Cancels the split.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetRuns_FlatInterval_IsIgnored(CancellationToken token)
    {
        const int Intervals = 3;
        const int LastCode = 0xF;
        ReadOnlySpan<byte> entries = [0x00, 0x00, 0x40, 0xFF];
        var lookup = new Jpeg2000NonlinearLookup(entries, Intervals, 0, LastCode, Jpeg2000SamplePrecision.ByteBits, new(FourBits, false), new(FourBits, false));
        Span<Jpeg2000NonlinearLookupRun> initial = stackalloc Jpeg2000NonlinearLookupRun[1];
        var buffer = new Jpeg2000LayerBuffer<Jpeg2000NonlinearLookupRun>(initial);
        lookup.GetRuns(ref buffer, token);
        var count = buffer.Items.Length;
        var descending = buffer.Items[0].Descending;
        buffer.Dispose();

        await Assert.That(count).IsEqualTo(1);
        await Assert.That(descending).IsFalse();
    }

    /// <summary>Encodes every byte through a four-bit lookup and checks the reconstruction.</summary>
    /// <param name="table">The hexadecimal marker body of the lookup.</param>
    /// <param name="brightest">The reconstruction of the largest source value.</param>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("FFFF0702000200000000FFFFFFFF080000FF", byte.MaxValue)]
    [Arguments("FFFF0702000100000000FFFFFFFF08001E", SteepMaximum)]
    [Arguments("FFFF0702000100000000FFFFFFFF081E00", SteepMaximum)]
    public async Task EncodePackedCodestream_Lookup_ReconstructsTheNearestValue(string table, int brightest, CancellationToken token)
    {
        var layout = new Jpeg2000PackedLayout(new(ByteCodes, 1), 1, Jpeg2000SamplePrecision.ByteBits);
        var options = Jpeg2000EncodingOptions.Default with
        {
            TileSize = layout.Size,
            NonlinearTransforms = new Jpeg2000NonlinearTransformSegment[] { new(MainHeader, Convert.FromHexString(table)) },
            NonlinearCodedPrecisions = new Jpeg2000SamplePrecision[] { new(FourBits, false) },
        };
        var samples = new byte[ByteCodes];
        for (var index = 0; index < samples.Length; index++)
        {
            samples[index] = (byte)index;
        }

        var encoded = new ArrayBufferWriter<byte>();
        Jpeg2000Encoder.EncodePackedCodestream(samples, layout, options, encoded, token);
        var decoded = new int[ByteCodes];
        _ = Jpeg2000Decoder.DecodePlanar(encoded.WrittenSpan, decoded, token);

        await Assert.That(decoded[0]).IsEqualTo(0);
        await Assert.That(decoded[byte.MaxValue]).IsEqualTo(brightest);
    }
}
