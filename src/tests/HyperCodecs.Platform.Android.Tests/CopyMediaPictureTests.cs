// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.InteropServices;
using HyperCodecs.Platform.Video.AndroidMedia;

namespace HyperCodecs.Tests;

/// <summary>Exercises the decoder's borrowed buffers without an Android device.</summary>
public sealed class CopyMediaPictureTests
{
    /// <summary>Width and height of the visible region.</summary>
    private const int Side = 2;

    /// <summary>Width and height of the padded image.</summary>
    private const int Stride = 4;

    /// <summary>Verifies that cropping and payload offsets apply to both chroma layouts.</summary>
    /// <param name="format">The Android colour format.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(CopyMediaPicture.Planar)]
    [Arguments(CopyMediaPicture.Interleaved)]
    public async Task Copy_CroppedPicture_RespectsRowPadding(int format)
    {
        byte[] bytes = [0, .. "abcdefghijklmnop"u8, .. "ABCDEFGH"u8];
        var frame = new VideoFrame(Side, Side, 0);
        var layout = new PictureLayout(format, Stride, Stride, Side, Side);
        Copy(bytes, layout, frame);

        await Assert.That(frame.Y.AsSpan().SequenceEqual("klop"u8)).IsTrue();
        await Assert.That(frame.U[0]).IsEqualTo((byte)(format == CopyMediaPicture.Planar ? 'D' : 'G'));
        await Assert.That(frame.V[0]).IsEqualTo((byte)'H');
    }

    /// <summary>Verifies that truncated chroma is rejected before the luma plane is modified.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Copy_TruncatedPicture_LeavesFrameUntouched()
    {
        var frame = new VideoFrame(Side, Side, 0);
        var layout = new PictureLayout(CopyMediaPicture.Planar, Side, Side, 0, 0);
        await Assert.That(() => Copy("XabcdU"u8.ToArray(), layout, frame)).Throws<InvalidDataException>();
        await Assert.That(frame.Y[0]).IsEqualTo((byte)0);
    }

    /// <summary>Models a decoder buffer with a one-byte prefix before the frame.</summary>
    /// <param name="bytes">Borrowed storage.</param>
    /// <param name="layout">The output format.</param>
    /// <param name="frame">The receiving frame.</param>
    private static void Copy(byte[] bytes, PictureLayout layout, VideoFrame frame)
    {
        var pin = GCHandle.Alloc(bytes, GCHandleType.Pinned);
        try
        {
            using var buffer = new MediaCodecBuffer();
            buffer.Bind(pin.AddrOfPinnedObject(), bytes.Length);
            CopyMediaPicture.Copy(buffer, 1, layout, frame);
        }
        finally
        {
            pin.Free();
        }
    }
}
