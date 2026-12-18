// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.ScreenVideo;

/// <summary>Decodes one Screen Video packet into the state's picture.</summary>
internal static class ScreenVideoPicture
{
    /// <summary>Decodes a packet.</summary>
    /// <param name="state">The picture, which the packet changes.</param>
    /// <param name="data">The packet.</param>
    /// <param name="isKey">Whether the packet is a key packet.</param>
    /// <param name="cancellationToken">Stops decoding between rows of blocks.</param>
    /// <exception cref="InvalidDataException">The packet is not a valid Screen Video packet for this stream.</exception>
    internal static void Decode(ScreenVideoState state, ReadOnlySpan<byte> data, bool isKey, CancellationToken cancellationToken)
    {
        var header = ScreenVideoHeader.Read(data, state.IsVersionTwo);

        // Every block starts with a size, so the packet shows how large a picture it can describe before any buffer is sized for it.
        if (data.Length - header.Length < header.Columns * header.Rows * ScreenVideoBlocks.SizeBytes)
        {
            throw new InvalidDataException("A Screen Video packet is too short for its grid of blocks.");
        }

        state.Begin(header, isKey);
        var reader = new ScreenVideoReader(data, header.Length);
        if (header.HasPalette)
        {
            LoadPalette(state, ref reader, cancellationToken);
        }

        ScreenVideoBlocks.Decode(state, ref reader, isKey, cancellationToken);
        if (isKey && state.IsVersionTwo)
        {
            state.SaveKeyImage();
        }

        if (header.HasIntraFrameImage)
        {
            ScreenVideoBlocks.Decode(state, ref reader, false, cancellationToken);
        }
    }

    /// <summary>Reads the palette block that comes before the picture's blocks.</summary>
    /// <param name="state">The picture, which holds the palette.</param>
    /// <param name="reader">The packet, positioned at the palette block.</param>
    /// <param name="cancellationToken">Stops decoding.</param>
    /// <exception cref="InvalidDataException">The block does not expand to a whole palette.</exception>
    private static void LoadPalette(ScreenVideoState state, ref ScreenVideoReader reader, CancellationToken cancellationToken)
    {
        var payload = reader.Take(reader.ReadSize());
        var written = state.Inflater.Inflate(default, payload, state.BlockScratch.AsSpan(0, ScreenVideoPalette.DataBytes), cancellationToken);
        if (written != ScreenVideoPalette.DataBytes)
        {
            throw new InvalidDataException("A Screen Video palette block does not hold 128 colours.");
        }

        ScreenVideoPalette.Load(state.BlockScratch, state.Palette);
    }
}
