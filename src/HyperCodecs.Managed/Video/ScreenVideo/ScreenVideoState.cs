// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using HyperCodecs.Compat;

namespace HyperCodecs.Video.ScreenVideo;

/// <summary>Everything a Screen Video decoder keeps from one packet to the next, in buffers that only grow.</summary>
internal sealed class ScreenVideoState : IDisposable
{
    /// <summary>Initializes a new instance of the <see cref="ScreenVideoState"/> class.</summary>
    /// <param name="isVersionTwo">Whether the stream is Screen Video version 2.</param>
    internal ScreenVideoState(bool isVersionTwo)
    {
        IsVersionTwo = isVersionTwo;
        ScreenVideoPalette.SetDefault(Palette);
    }

    /// <summary>Gets whether the stream is Screen Video version 2.</summary>
    internal bool IsVersionTwo { get; }

    /// <summary>Gets the sizes of the current picture.</summary>
    internal ScreenVideoHeader Geometry { get; private set; }

    /// <summary>Gets a value indicating whether a key picture has been decoded.</summary>
    internal bool HasPicture { get; private set; }

    /// <summary>Gets a value indicating whether a key picture is kept for blocks that change only some lines.</summary>
    internal bool HasKeyImage { get; private set; }

    /// <summary>Gets the picture as blue, green and red bytes, top row first.</summary>
    internal byte[] Canvas { get; private set; } = [];

    /// <summary>Gets the last key picture, laid out like <see cref="Canvas"/>, which version 2 blocks that change only some lines are built on.</summary>
    internal byte[] KeyCanvas { get; private set; } = [];

    /// <summary>Gets the luma samples of the picture.</summary>
    internal byte[] Luma { get; private set; } = [];

    /// <summary>Gets the blue-difference samples of the picture.</summary>
    internal byte[] BlueDifference { get; private set; } = [];

    /// <summary>Gets the red-difference samples of the picture.</summary>
    internal byte[] RedDifference { get; private set; } = [];

    /// <summary>Gets the palette that hybrid pixels name.</summary>
    internal uint[] Palette { get; } = new uint[ScreenVideoPalette.Entries];

    /// <summary>Gets the place a block expands to.</summary>
    internal byte[] BlockScratch { get; private set; } = [];

    /// <summary>Gets the expanded data of the blocks of the last key picture, which later blocks are compressed against.</summary>
    internal byte[] KeyBlockData { get; private set; } = [];

    /// <summary>Gets how many bytes of <see cref="KeyBlockData"/> each block has, or 0 for a block with no data.</summary>
    internal int[] KeyBlockLengths { get; private set; } = [];

    /// <summary>Gets the bytes <see cref="KeyBlockData"/> keeps for each block.</summary>
    internal int BlockCapacity { get; private set; }

    /// <summary>Gets the zlib expander.</summary>
    internal ScreenVideoInflater Inflater { get; } = new();

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Dispose() => Inflater.Dispose();

    /// <summary>Forgets the pictures and the palette, so decoding starts again at a key packet.</summary>
    internal void Reset()
    {
        HasPicture = false;
        HasKeyImage = false;
        ScreenVideoPalette.SetDefault(Palette);
    }

    /// <summary>Gets the state ready for a packet's picture.</summary>
    /// <param name="header">The packet's sizes.</param>
    /// <param name="isKey">Whether the packet is a key packet.</param>
    /// <exception cref="InvalidDataException">An inter packet comes before a key packet, or changes the sizes.</exception>
    internal void Begin(in ScreenVideoHeader header, bool isKey)
    {
        if (!isKey)
        {
            CheckInter(header);
            return;
        }

        if (!HasPicture || !HasSameSizes(header))
        {
            Allocate(header);
        }

        Geometry = header;
        HasPicture = true;
        Array.Clear(KeyBlockLengths);
    }

    /// <summary>Keeps the picture as the key picture.</summary>
    internal void SaveKeyImage()
    {
        Canvas.AsSpan(0, Geometry.ImageWidth * Geometry.ImageHeight * ScreenVideoPixels.BytesPerPixel).CopyTo(KeyCanvas);
        HasKeyImage = true;
    }

    /// <summary>Keeps the expanded data of a block of a key picture.</summary>
    /// <param name="index">The block's number.</param>
    /// <param name="data">The expanded data.</param>
    internal void SaveKeyBlock(int index, ReadOnlySpan<byte> data)
    {
        data.CopyTo(KeyBlockData.AsSpan(index * BlockCapacity));
        KeyBlockLengths[index] = data.Length;
    }

    /// <summary>Gets the expanded data kept for a block of the last key picture.</summary>
    /// <param name="index">The block's number.</param>
    /// <returns>The data, empty when no data was kept.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal ReadOnlySpan<byte> KeyBlock(int index) => KeyBlockData.AsSpan(index * BlockCapacity, KeyBlockLengths[index]);

    /// <summary>Gets an array of at least a length, keeping the one given when it is long enough.</summary>
    /// <typeparam name="T">The element type.</typeparam>
    /// <param name="array">The array held now.</param>
    /// <param name="length">The length needed.</param>
    /// <returns>An array that is at least <paramref name="length"/> long.</returns>
    private static T[] Grown<T>(T[] array, int length) => array.Length >= length ? array : new T[length];

    /// <summary>Checks that an inter packet can follow what was decoded.</summary>
    /// <param name="header">The packet's sizes.</param>
    /// <exception cref="InvalidDataException">No key picture came first, or the sizes differ.</exception>
    private void CheckInter(in ScreenVideoHeader header)
    {
        if (!HasPicture)
        {
            throw new InvalidDataException("A Screen Video inter packet comes before any key packet.");
        }

        if (!HasSameSizes(header))
        {
            throw new InvalidDataException("A Screen Video inter packet changes the picture or block size.");
        }
    }

    /// <summary>Compares the sizes of a packet with those of the current picture.</summary>
    /// <param name="header">The packet's sizes.</param>
    /// <returns>Whether the picture and block sizes are the same.</returns>
    private bool HasSameSizes(in ScreenVideoHeader header) =>
        header.ImageWidth == Geometry.ImageWidth && header.ImageHeight == Geometry.ImageHeight
        && header.BlockWidth == Geometry.BlockWidth && header.BlockHeight == Geometry.BlockHeight;

    /// <summary>Sizes the buffers for a picture, and blanks it.</summary>
    /// <param name="header">The picture's sizes.</param>
    private void Allocate(in ScreenVideoHeader header)
    {
        var pixels = header.ImageWidth * header.ImageHeight;
        var blocks = header.Columns * header.Rows;
        BlockCapacity = header.BlockWidth * header.BlockHeight * ScreenVideoPixels.BytesPerPixel;
        Canvas = Grown(Canvas, pixels * ScreenVideoPixels.BytesPerPixel);
        Luma = Grown(Luma, pixels);
        BlueDifference = Grown(BlueDifference, pixels);
        RedDifference = Grown(RedDifference, pixels);
        BlockScratch = Grown(BlockScratch, BlockCapacity);
        Canvas.AsSpan(0, pixels * ScreenVideoPixels.BytesPerPixel).Clear();
        Luma.AsSpan(0, pixels).Clear();
        BlueDifference.AsSpan(0, pixels).Fill(ScreenVideoColor.Center);
        RedDifference.AsSpan(0, pixels).Fill(ScreenVideoColor.Center);
        HasKeyImage = false;
        if (!IsVersionTwo)
        {
            return;
        }

        KeyCanvas = Grown(KeyCanvas, pixels * ScreenVideoPixels.BytesPerPixel);
        KeyBlockData = Grown(KeyBlockData, blocks * BlockCapacity);
        KeyBlockLengths = Grown(KeyBlockLengths, blocks);
    }
}
