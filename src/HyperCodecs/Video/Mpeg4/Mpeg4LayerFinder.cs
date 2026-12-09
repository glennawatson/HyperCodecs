// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Bits;

namespace HyperCodecs.Video.Mpeg4;

/// <summary>Finds and reads the video object layer header in configuration bytes or in a packet.</summary>
internal static class Mpeg4LayerFinder
{
    /// <summary>The shift that leaves the two bit picture coding type of the byte after a picture start code.</summary>
    private const int PictureTypeShift = 6;

    /// <summary>Reads the first video object layer header in the bytes.</summary>
    /// <param name="data">The bytes, which hold start codes.</param>
    /// <returns>The layer, or <see langword="null"/> when the bytes hold no layer header.</returns>
    /// <exception cref="InvalidDataException">The layer header is not valid.</exception>
    /// <exception cref="NotSupportedException">The layer uses a tool outside the Simple and Advanced Simple profiles.</exception>
    internal static Mpeg4VideoObjectLayer? Find(ReadOnlySpan<byte> data)
    {
        var position = 0;
        while ((position = Mpeg4StartCodes.FindNext(data, position)) >= 0)
        {
            var code = data[position + Mpeg4StartCodes.Length - 1];
            position += Mpeg4StartCodes.Length;
            if (code is < Mpeg4StartCodes.FirstLayer or > Mpeg4StartCodes.LastLayer)
            {
                continue;
            }

            var bits = new MostSignificantBitReader(data[position..]);
            return Mpeg4LayerReader.Read(ref bits);
        }

        return null;
    }

    /// <summary>Tells whether the bytes hold a picture that is coded without prediction.</summary>
    /// <param name="data">The bytes, which hold start codes.</param>
    /// <returns><see langword="true"/> when the first picture start code is followed by the intra coding type.</returns>
    internal static bool StartsWithIntraPicture(ReadOnlySpan<byte> data)
    {
        var position = 0;
        while ((position = Mpeg4StartCodes.FindNext(data, position)) >= 0)
        {
            position += Mpeg4StartCodes.Length;
            if (data[position - 1] != Mpeg4StartCodes.Plane)
            {
                continue;
            }

            return position < data.Length && (data[position] >> PictureTypeShift) == 0;
        }

        return false;
    }
}
