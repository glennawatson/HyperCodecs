// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg;

/// <summary>Describes a component plane including interleaved scan padding.</summary>
/// <param name="Identifier">The identifier referenced by scan headers.</param>
/// <param name="Sampling">The samples of this component per minimum coded unit.</param>
/// <param name="Size">The number of displayed samples on each axis before expansion.</param>
/// <param name="Stride">The width including interleaved scan padding.</param>
/// <param name="Offset">The first sample in the shared buffer.</param>
/// <param name="Quantisation">The inverse quantisation table, or zero for lossless.</param>
internal readonly record struct JpegComponent(byte Identifier, ImageSize Sampling, ImageSize Size, int Stride, int Offset, int Quantisation)
{
    /// <summary>Reads each component's geometry and lays out its working plane.</summary>
    /// <param name="source">The component descriptors in frame order.</param>
    /// <param name="size">The full image dimensions.</param>
    /// <param name="components">The destination plane descriptions.</param>
    /// <param name="side">The sample count per data unit side: one sample or one discrete cosine transform block.</param>
    /// <returns>The maximum sampling width and height and the combined plane length.</returns>
    /// <exception cref="InvalidDataException">The component planes exceed the maximum array length.</exception>
    internal static JpegLayout Read(ReadOnlySpan<byte> source, ImageSize size, Span<JpegComponent> components, int side)
    {
        var sampling = GetMaximumSampling(source);
        var columns = DivideRoundUp(size.Width, sampling.Width * side);
        var rows = DivideRoundUp(size.Height, sampling.Height * side);
        var offset = 0;
        for (var index = 0; index < components.Length; index++)
        {
            var descriptor = source[(index * JpegHeader.ComponentBytes)..];
            var factor = ReadSampling(descriptor[1]);
            var width = DivideRoundUp(size.Width * factor.Width, sampling.Width * side);
            var height = DivideRoundUp(size.Height * factor.Height, sampling.Height * side);
            var stride = columns * factor.Width;
            var table = descriptor[JpegHeader.ComponentBytes - 1];
            ValidateDescriptor(descriptor[0], table, components[..index], side);
            components[index] = new(descriptor[0], factor, new(width, height), stride, offset, table);
            var length = (long)stride * rows * factor.Height;
            if (length > Array.MaxLength - offset)
            {
                throw new InvalidDataException("The JPEG component planes do not fit in one buffer.");
            }

            offset += (int)length;
        }

        return new(sampling, new(columns, rows), offset);
    }

    /// <summary>Finds the component index referenced by the scan.</summary>
    /// <param name="components">The frame descriptions.</param>
    /// <param name="identifier">The scan's component selector.</param>
    /// <returns>The frame index of the selected component.</returns>
    /// <exception cref="InvalidDataException">The component identifier does not occur in the frame.</exception>
    internal static int Find(ReadOnlySpan<JpegComponent> components, byte identifier)
    {
        for (var index = 0; index < components.Length; index++)
        {
            if (components[index].Identifier == identifier)
            {
                return index;
            }
        }

        throw new InvalidDataException("Unknown JPEG scan component.");
    }

    /// <summary>Reads the horizontal and vertical sampling factors.</summary>
    /// <param name="value">The packed sampling fields.</param>
    /// <returns>The factor for each axis.</returns>
    internal static ImageSize ReadSampling(byte value) => new(value >> JpegHeader.NibbleBits, value & JpegHeader.NibbleMask);

    /// <summary>Rounds up the number of minimum coded units needed for an axis.</summary>
    /// <param name="samples">The samples on the axis.</param>
    /// <param name="factor">The sampling factor for the axis.</param>
    /// <returns>The number of units.</returns>
    private static int DivideRoundUp(int samples, int factor) => (samples + factor - 1) / factor;

    /// <summary>Finds the maximum sampling factors across all components.</summary>
    /// <param name="source">The frame descriptors.</param>
    /// <returns>The maximum factor on each axis.</returns>
    private static ImageSize GetMaximumSampling(ReadOnlySpan<byte> source)
    {
        var horizontal = 1;
        var vertical = 1;
        for (var index = 1; index < source.Length; index += JpegHeader.ComponentBytes)
        {
            var factor = ReadSampling(source[index]);
            horizontal = Math.Max(horizontal, factor.Width);
            vertical = Math.Max(vertical, factor.Height);
        }

        return new(horizontal, vertical);
    }

    /// <summary>Rejects a duplicate component identifier or invalid quantisation table selector.</summary>
    /// <param name="identifier">The component identifier.</param>
    /// <param name="table">The quantisation table selector.</param>
    /// <param name="previous">The preceding component descriptors.</param>
    /// <param name="side">The length of the data unit's side.</param>
    /// <exception cref="InvalidDataException">The identifier is repeated or its quantisation table is invalid.</exception>
    private static void ValidateDescriptor(byte identifier, int table, ReadOnlySpan<JpegComponent> previous, int side)
    {
        if (table >= JpegHuffman.TablesPerClass || (side == 1 && table != 0))
        {
            throw new InvalidDataException("A lossless JPEG component cannot use a quantisation table.");
        }

        foreach (var component in previous)
        {
            if (component.Identifier == identifier)
            {
                throw new InvalidDataException("Duplicate JPEG frame component.");
            }
        }
    }
}
