// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;

namespace HyperCodecs.Images.Png;

/// <summary>The frame rectangle and compositing operations from PNG Third Edition §11.3.6.2.</summary>
/// <param name="Size">The dimensions of the frame rectangle.</param>
/// <param name="X">The left edge of the rectangle in the output.</param>
/// <param name="Y">The top edge of the rectangle in the output.</param>
/// <param name="Disposal">The operation applied before a subsequent frame.</param>
/// <param name="Blend">How the frame is combined with earlier frames.</param>
/// <param name="DelayNumerator">The numerator of the frame delay in seconds.</param>
/// <param name="DelayDenominator">The denominator of the frame delay in seconds.</param>
internal readonly record struct PngFrameControl(ImageSize Size, int X, int Y, byte Disposal, byte Blend, ushort DelayNumerator, ushort DelayDenominator)
{
    /// <summary>The disposal operation that retains the drawn frame.</summary>
    internal const byte Keep = (byte)PngFrameDisposal.Keep;

    /// <summary>The disposal operation that clears the frame rectangle.</summary>
    internal const byte Clear = (byte)PngFrameDisposal.Background;

    /// <summary>The disposal operation that restores the preceding contents.</summary>
    internal const byte Restore = (byte)PngFrameDisposal.Previous;

    /// <summary>The blend operation that replaces every channel.</summary>
    internal const byte Source = (byte)PngFrameBlend.Source;

    /// <summary>The blend operation that composites using alpha.</summary>
    internal const byte Over = (byte)PngFrameBlend.Over;

    /// <summary>The height offset in an fcTL payload.</summary>
    private const int HeightOffset = 8;

    /// <summary>The horizontal offset in an fcTL payload.</summary>
    private const int XOffset = 12;

    /// <summary>The vertical offset in an fcTL payload.</summary>
    private const int YOffset = 16;

    /// <summary>The offset of the delay numerator in an fcTL payload.</summary>
    private const int DelayOffset = YOffset + sizeof(uint);

    /// <summary>The disposal byte in an fcTL payload.</summary>
    private const int DisposalOffset = 24;

    /// <summary>The blend byte in an fcTL payload.</summary>
    private const int BlendOffset = DisposalOffset + 1;

    /// <summary>Writes the frame's rectangle, timing and compositing fields.</summary>
    /// <param name="destination">The animation writer.</param>
    /// <param name="control">The frame to describe.</param>
    /// <param name="sequence">The sequence number of this frame control.</param>
    /// <param name="cancellationToken">Cancels the chunk write.</param>
    internal static void Write(IBufferWriter<byte> destination, in PngFrameControl control, uint sequence, CancellationToken cancellationToken)
    {
        Span<byte> data = stackalloc byte[BlendOffset + 1];
        PngIdatChunks.WriteSequence(data, sequence);
        BinaryPrimitives.WriteInt32BigEndian(data[sizeof(uint)..], control.Size.Width);
        BinaryPrimitives.WriteInt32BigEndian(data[HeightOffset..], control.Size.Height);
        BinaryPrimitives.WriteInt32BigEndian(data[XOffset..], control.X);
        BinaryPrimitives.WriteInt32BigEndian(data[YOffset..], control.Y);
        BinaryPrimitives.WriteUInt16BigEndian(data[DelayOffset..], control.DelayNumerator);
        BinaryPrimitives.WriteUInt16BigEndian(data[(DelayOffset + sizeof(ushort))..], control.DelayDenominator);
        data[DisposalOffset] = control.Disposal;
        data[BlendOffset] = control.Blend;
        PngEncodedChunk.Write(destination, PngAnimationReader.FrameControl, data, cancellationToken);
    }

    /// <summary>Reads a frame rectangle after the sequence number has been checked.</summary>
    /// <param name="data">The fcTL payload.</param>
    /// <param name="canvas">The IHDR image dimensions.</param>
    /// <returns>The bounded frame layout.</returns>
    /// <exception cref="InvalidDataException">The payload has an invalid length, rectangle or operation.</exception>
    internal static PngFrameControl Read(ReadOnlySpan<byte> data, ImageSize canvas)
    {
        if (data.Length != BlendOffset + 1 || data[DisposalOffset] > Restore || data[BlendOffset] > Over)
        {
            throw new InvalidDataException("Invalid APNG frame control.");
        }

        var size = new ImageSize(BinaryPrimitives.ReadInt32BigEndian(data[sizeof(uint)..]), BinaryPrimitives.ReadInt32BigEndian(data[HeightOffset..]));
        var x = BinaryPrimitives.ReadInt32BigEndian(data[XOffset..]);
        var y = BinaryPrimitives.ReadInt32BigEndian(data[YOffset..]);
        if (size.Width <= 0 || size.Height <= 0 || x < 0 || y < 0 || x > canvas.Width - size.Width || y > canvas.Height - size.Height)
        {
            throw new InvalidDataException("The APNG frame is outside the image.");
        }

        return new(
            size,
            x,
            y,
            data[DisposalOffset],
            data[BlendOffset],
            BinaryPrimitives.ReadUInt16BigEndian(data[DelayOffset..]),
            BinaryPrimitives.ReadUInt16BigEndian(data[(DelayOffset + sizeof(ushort))..]));
    }
}
