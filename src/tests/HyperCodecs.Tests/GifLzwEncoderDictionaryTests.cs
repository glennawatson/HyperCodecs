// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using HyperCodecs.Images;
using HyperCodecs.Images.Gif;

namespace HyperCodecs.Tests;

/// <summary>Checks the encoder when the final code fills the dictionary exactly.</summary>
public sealed class GifLzwEncoderDictionaryTests
{
    /// <summary>The number of colour indices that add one dictionary entry each until the 4096-entry table is full.</summary>
    private const int FillingPixels = GifLzwDictionary.Capacity - 0x102 + 1;

    /// <summary>The number of distinct colour indices.</summary>
    private const int Colors = GifColours.MaximumColours;

    /// <summary>Round-trips a stream whose last code is assigned the final dictionary slot.</summary>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task EncodeIndexed_FinalCodeFillsDictionary_Roundtrips(CancellationToken cancellationToken)
    {
        var indices = new byte[FillingPixels];
        var sequence = CreateDistinctPairs();
        for (var index = 0; index < indices.Length; index++)
        {
            indices[index] = (byte)sequence[index];
        }

        var redGreenBlue = new byte[GifColours.EntryBytes * Colors];
        for (var index = 0; index < Colors; index++)
        {
            redGreenBlue[index * GifColours.EntryBytes] = (byte)index;
        }

        var size = new ImageSize(FillingPixels, 1);
        var output = new ArrayBufferWriter<byte>();
        GifEncoder.EncodeIndexed(indices, redGreenBlue, -1, size, output, cancellationToken);
        var decoded = new byte[size.RedGreenBlueAlphaByteCount];
        await Assert.That(GifImage.Decode(output.WrittenMemory, decoded, cancellationToken)).IsEqualTo(size);
        for (var index = 0; index < indices.Length; index++)
        {
            await Assert.That(decoded[index * ImageSize.PixelBytes]).IsEqualTo(indices[index]);
        }
    }

    /// <summary>Builds a cyclic sequence over all colour indices in which every ordered pair of neighbours occurs once.</summary>
    /// <returns>The sequence of colour indices.</returns>
    private static List<int> CreateDistinctPairs()
    {
        var prefixes = new int[Colors + Colors];
        var sequence = new List<int>(Colors * Colors);
        Extend(1, 1, prefixes, sequence);
        return sequence;
    }

    /// <summary>Extends a necklace of length two for the de Bruijn construction.</summary>
    /// <param name="position">The position being filled, starting at one.</param>
    /// <param name="period">The period of the necklace so far.</param>
    /// <param name="prefixes">The necklace being built.</param>
    /// <param name="sequence">Receives the finished sequence.</param>
    private static void Extend(int position, int period, int[] prefixes, List<int> sequence)
    {
        const int Order = 2;
        if (position > Order)
        {
            if (Order % period == 0)
            {
                for (var index = 1; index <= period; index++)
                {
                    sequence.Add(prefixes[index]);
                }
            }

            return;
        }

        prefixes[position] = prefixes[position - period];
        Extend(position + 1, period, prefixes, sequence);
        for (var symbol = prefixes[position - period] + 1; symbol < Colors; symbol++)
        {
            prefixes[position] = symbol;
            Extend(position + 1, position, prefixes, sequence);
        }
    }
}
