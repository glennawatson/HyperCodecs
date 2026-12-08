// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Video.Vp6;

namespace HyperCodecs.Tests;

/// <summary>Builds and decodes synthetic VP6 clips.</summary>
internal static class Vp6TestClips
{
    /// <summary>The largest extra value of the largest category.</summary>
    private const int LargestExtra = 2047;

    /// <summary>The most nonzero levels placed in one random block.</summary>
    private const int MostLevels = 12;

    /// <summary>Encodes a clip with one coefficient coding.</summary>
    /// <param name="steps">The pictures.</param>
    /// <param name="coding">Changes each picture's options, for example to choose Huffman coding.</param>
    /// <returns>The encoded pictures.</returns>
    internal static List<byte[]> Encode(IReadOnlyList<Vp6TestPictureStep> steps, Func<Vp6TestPictureOptions, Vp6TestPictureOptions> coding)
    {
        var writer = new Vp6TestPictureWriter();
        List<byte[]> pictures = [];
        foreach (var step in steps)
        {
            pictures.Add(writer.Write(coding(step.Options), step.Macroblocks));
        }

        return pictures;
    }

    /// <summary>Decodes pictures with a fresh colour stream and copies out the last picture's planes.</summary>
    /// <param name="pictures">The pictures.</param>
    /// <returns>The luma, Cb and Cr samples, one after another.</returns>
    /// <exception cref="InvalidOperationException">No picture was decoded.</exception>
    internal static byte[] Decode(IEnumerable<byte[]> pictures)
    {
        var stream = new Vp6Stream(false);
        foreach (var picture in pictures)
        {
            _ = Vp6PictureDecoder.Decode(picture, stream, CancellationToken.None);
        }

        var last = stream.Previous ?? throw new InvalidOperationException("No picture was decoded.");
        return [.. last.Luma, .. last.ChromaBlue, .. last.ChromaRed];
    }

    /// <summary>Makes a macroblock with random levels.</summary>
    /// <param name="random">The random source.</param>
    /// <param name="mode">The coding mode.</param>
    /// <returns>The macroblock.</returns>
    internal static Vp6TestMacroblock RandomLevels(Vp6TestRandom random, Vp6Mode mode)
    {
        var macroblock = new Vp6TestMacroblock(mode);
        for (var block = 0; block < Vp6Geometry.BlocksPerMacroblock; block++)
        {
            var count = random.Next(MostLevels);
            for (var level = 0; level < count; level++)
            {
                var token = random.Next(1, Vp6Tables.TokenMinimum.Length);
                var start = (int)Vp6Tables.TokenMinimum[token];
                var span = token == Vp6Tables.TokenMinimum.Length - 1 ? LargestExtra + 1 : Vp6Tables.TokenMinimum[token + 1] - start;
                var magnitude = start + random.Next(span);
                var index = (block * Vp6TestMacroblock.BlockLevels) + random.Next(Vp6TestMacroblock.BlockLevels);
                macroblock.Levels[index] = (short)(random.NextIsNegative() ? -magnitude : magnitude);
            }
        }

        return macroblock;
    }
}
