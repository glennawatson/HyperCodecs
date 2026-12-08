// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images;
using HyperCodecs.Images.JpegXr;

namespace HyperCodecs.Tests;

/// <summary>Checks JPEG XR pixel output through orientation, cropping and scaled colour formatting.</summary>
public sealed class JpegXrAveragePixelsTests
{
    /// <summary>The width of the test image: a flat gray, a colored and a flat gray macroblock.</summary>
    private const int Width = 48;

    /// <summary>The height of the test image.</summary>
    private const int Height = 16;

    /// <summary>The width of a macroblock.</summary>
    private const int Edge = 16;

    /// <summary>The window flag in the low flags byte, together with the short dimension flag.</summary>
    private const byte WindowedShortFlags = 0xA0;

    /// <summary>The format byte of an 8-bit RGB image.</summary>
    private const byte RedGreenBlueFormat = 0x71;

    /// <summary>The first plane header byte of a scaled 4:4:4 plane.</summary>
    private const byte ScaledPlane = 0x73;

    /// <summary>The index of the first plane header byte after the dimensions.</summary>
    private const int PlaneOffset = JpegXrTestImages.ShortHeaderBytes;

    /// <summary>The number of bits of one window margin.</summary>
    private const int MarginBits = 6;

    /// <summary>The luma coefficient of the non-flat macroblock.</summary>
    private const int DetailY = 5;

    /// <summary>The first chroma coefficient of the non-flat macroblock.</summary>
    private const int DetailU = 3;

    /// <summary>The second chroma coefficient of the non-flat macroblock.</summary>
    private const int DetailV = 1;

    /// <summary>The margin that hides one macroblock.</summary>
    private const uint FullMargin = 16;

    /// <summary>The stored form of a sixteen-pixel dimension.</summary>
    private const byte StoredEdge = 15;

    /// <summary>The bytes that hold a flat gray macroblock between two colored ones.</summary>
    private static readonly byte[] Colours = [128, 128, 128, 200, 60, 30, 128, 128, 128];

    /// <summary>The colors of a two-macroblock image.</summary>
    private static readonly byte[] TwoColours = [200, 60, 30, 20, 220, 90];

    /// <summary>Maps each stored pixel to its place under every orientation.</summary>
    /// <param name="orientation">The orientation code.</param>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    [Arguments(1)]
    [Arguments(2)]
    [Arguments(3)]
    [Arguments(4)]
    [Arguments(5)]
    [Arguments(6)]
    [Arguments(7)]
    public async Task Decode_Orientation_MapsEveryPixel(int orientation, CancellationToken cancellationToken)
    {
        var file = JpegXrTestImages.Encode(new(Width, Height), Colours);
        var raw = file[JpegXrTestImages.CodestreamOffset(file)..];
        var identity = JpegXrTestImages.Decode(raw, new(Width, Height));
        raw[JpegXrTestImages.FlagsOffset] |= (byte)(orientation << JpegXrTestImages.OrientationShift);
        var rotated = orientation >= (int)JpegXrOrientation.Rotate;
        var stored = new ImageSize(Width, Height);
        var size = rotated ? new ImageSize(stored.Height, stored.Width) : stored;
        var decoded = JpegXrTestImages.Decode(raw, size);
        await Assert.That(IsMapped(identity, decoded, orientation, new(Width, Height))).IsTrue();
        await Assert.That(ImageDecoders.GetSize(raw, cancellationToken)).IsEqualTo(size);
    }

    /// <summary>Skips a macroblock that the left margin hides.</summary>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task Decode_LeftMarginHidesFirstMacroblock_ShowsTheSecond()
    {
        var file = JpegXrTestImages.Encode(new(Edge << 1, Edge), TwoColours);
        var full = JpegXrTestImages.Decode(file, new(Edge << 1, Edge));
        var cropped = JpegXrTestImages.Decode(Windowed(file, FullMargin, 0, 0, 0), new(Edge, Edge));
        await Assert.That(SameRows(full, Edge, Edge << 1, cropped)).IsTrue();
    }

    /// <summary>Skips a macroblock row that the top margin hides.</summary>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task Decode_TopMarginHidesFirstRow_ShowsTheSecond()
    {
        var file = JpegXrTestImages.Encode(new(Edge, Edge << 1), TwoColours);
        var full = JpegXrTestImages.Decode(file, new(Edge, Edge << 1));
        var cropped = JpegXrTestImages.Decode(Windowed(file, 0, FullMargin, 0, 0), new(Edge, Edge));
        await Assert.That(SameRows(full, Edge * Edge, Edge, cropped)).IsTrue();
    }

    /// <summary>Decodes a macroblock that is not flat the same way in its vector and per-pixel paths.</summary>
    /// <param name="scaled">Whether the plane is scaled.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task Decode_NonFlatMacroblock_MatchesTheOrientedPerPixelPath(bool scaled)
    {
        var raw = JpegXrTestImages.RawWithResidual(new(DetailY, DetailU, DetailV), scaled);
        var identity = JpegXrTestImages.Decode(raw, new(Edge, Edge));
        raw[JpegXrTestImages.FlagsOffset] |= (byte)((int)JpegXrOrientation.FlipBoth << JpegXrTestImages.OrientationShift);
        var flipped = JpegXrTestImages.Decode(raw, new(Edge, Edge));
        await Assert.That(IsMapped(identity, flipped, (int)JpegXrOrientation.FlipBoth, new(Edge, Edge))).IsTrue();
    }

    /// <summary>Applies the scaled colour formatting.</summary>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task Decode_ScaledPlane_WritesOpaquePixels()
    {
        var file = JpegXrTestImages.Encode(new(Edge, Edge), TwoColours);
        var raw = file[JpegXrTestImages.CodestreamOffset(file)..];
        var unscaled = JpegXrTestImages.Decode(raw, new(Edge, Edge));
        raw[PlaneOffset] = ScaledPlane;
        var scaled = JpegXrTestImages.Decode(raw, new(Edge, Edge));
        await Assert.That(scaled[^1]).IsEqualTo(byte.MaxValue);
        await Assert.That(scaled.AsSpan().SequenceEqual(unscaled)).IsFalse();
    }

    /// <summary>Compares a decoded image with the original under an orientation.</summary>
    /// <param name="identity">The unoriented pixels.</param>
    /// <param name="decoded">The oriented pixels.</param>
    /// <param name="orientation">The orientation code.</param>
    /// <param name="size">The stored size.</param>
    /// <returns>Whether every pixel is where the orientation puts it.</returns>
    private static bool IsMapped(byte[] identity, byte[] decoded, int orientation, ImageSize size)
    {
        for (var y = 0; y < size.Height; y++)
        {
            for (var x = 0; x < size.Width; x++)
            {
                var source = ((y * size.Width) + x) * ImageSize.PixelBytes;
                var target = Target(orientation, x, y, size) * ImageSize.PixelBytes;
                if (!identity.AsSpan(source, ImageSize.PixelBytes).SequenceEqual(decoded.AsSpan(target, ImageSize.PixelBytes)))
                {
                    return false;
                }
            }
        }

        return true;
    }

    /// <summary>Gives the output pixel index of a stored pixel.</summary>
    /// <param name="orientation">The orientation code.</param>
    /// <param name="x">The stored column.</param>
    /// <param name="y">The stored row.</param>
    /// <param name="size">The stored size.</param>
    /// <returns>The index in the oriented raster.</returns>
    private static int Target(int orientation, int x, int y, ImageSize size)
    {
        var (width, height) = size;
        return (JpegXrOrientation)orientation switch
        {
            JpegXrOrientation.FlipVertical => ((height - 1 - y) * width) + x,
            JpegXrOrientation.FlipHorizontal => (y * width) + width - 1 - x,
            JpegXrOrientation.FlipBoth => ((height - 1 - y) * width) + width - 1 - x,
            JpegXrOrientation.Rotate => (x * height) + height - 1 - y,
            JpegXrOrientation.RotateVertical => ((width - 1 - x) * height) + height - 1 - y,
            JpegXrOrientation.RotateHorizontal => (x * height) + y,
            JpegXrOrientation.RotateBoth => ((width - 1 - x) * height) + y,
            _ => (y * width) + x,
        };
    }

    /// <summary>Compares the rows of a sixteen-pixel-wide crop with the same rows of the full image.</summary>
    /// <param name="full">The full image.</param>
    /// <param name="first">The pixel index of the first cropped pixel in the full image.</param>
    /// <param name="stride">The width of the full image in pixels.</param>
    /// <param name="cropped">The cropped image.</param>
    /// <returns>Whether the crop equals the region.</returns>
    private static bool SameRows(byte[] full, int first, int stride, byte[] cropped)
    {
        for (var y = 0; y < Edge; y++)
        {
            var expected = full.AsSpan((first + (y * stride)) * ImageSize.PixelBytes, Edge * ImageSize.PixelBytes);
            var actual = cropped.AsSpan(y * Edge * ImageSize.PixelBytes, Edge * ImageSize.PixelBytes);
            if (!expected.SequenceEqual(actual))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Rebuilds a raw codestream with a crop window over the entropy data of a larger image.</summary>
    /// <param name="file">The wrapped file of the larger image.</param>
    /// <param name="left">The left margin.</param>
    /// <param name="top">The top margin.</param>
    /// <param name="right">The right margin.</param>
    /// <param name="bottom">The bottom margin.</param>
    /// <returns>The raw codestream of a sixteen-pixel square image.</returns>
    private static byte[] Windowed(byte[] file, uint left, uint top, uint right, uint bottom)
    {
        var raw = file.AsSpan(JpegXrTestImages.CodestreamOffset(file)).ToArray();
        var margins = new MostSignificantBitSequence().Write(top, MarginBits).Write(left, MarginBits).Write(bottom, MarginBits).Write(right, MarginBits).ToArray();
        return
        [
            .. raw.AsSpan(0, JpegXrTestImages.SignatureBytes),
            0,
            WindowedShortFlags,
            RedGreenBlueFormat,
            0,
            StoredEdge,
            0,
            StoredEdge,
            .. margins,
            .. raw.AsSpan(JpegXrTestImages.ShortHeaderBytes),
        ];
    }
}
