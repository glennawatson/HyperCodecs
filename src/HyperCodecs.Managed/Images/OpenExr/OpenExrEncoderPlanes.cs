// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Images.OpenExr;

/// <summary>Writes a scanline's FLOAT planes in the order A, B, G, R.</summary>
/// <param name="destination">The payload for one scanline.</param>
/// <param name="width">The number of pixels in the scanline.</param>
internal readonly ref struct OpenExrEncoderPlanes(Span<byte> destination, int width)
{
    /// <summary>The plane number of the blue channel.</summary>
    private const int BluePlane = 1;

    /// <summary>The plane number of the green channel.</summary>
    private const int GreenPlane = 2;

    /// <summary>The plane number of the red channel.</summary>
    private const int RedPlane = 3;

    /// <summary>The output scanline payload.</summary>
    private readonly Span<byte> _destination = destination;

    /// <summary>The byte count of one channel plane.</summary>
    private readonly int _planeBytes = width * sizeof(float);

    /// <summary>Writes one pixel using explicit little-endian sample stores.</summary>
    /// <param name="index">The pixel index in the scanline.</param>
    /// <param name="red">The associated red sample.</param>
    /// <param name="green">The associated green sample.</param>
    /// <param name="blue">The associated blue sample.</param>
    /// <param name="alpha">The opacity sample.</param>
    internal void WriteSample(int index, float red, float green, float blue, float alpha)
    {
        var offset = index * sizeof(float);
        BinaryPrimitives.WriteSingleLittleEndian(_destination[offset..], alpha);
        BinaryPrimitives.WriteSingleLittleEndian(_destination[(offset + (BluePlane * _planeBytes))..], blue);
        BinaryPrimitives.WriteSingleLittleEndian(_destination[(offset + (GreenPlane * _planeBytes))..], green);
        BinaryPrimitives.WriteSingleLittleEndian(_destination[(offset + (RedPlane * _planeBytes))..], red);
    }

    /// <summary>Writes four consecutive samples to each plane on a little-endian host.</summary>
    /// <param name="index">The first pixel index in the scanline.</param>
    /// <param name="red">The red samples.</param>
    /// <param name="green">The green samples.</param>
    /// <param name="blue">The blue samples.</param>
    /// <param name="alpha">The opacity samples.</param>
    internal void WriteBlock(int index, Vector128<float> red, Vector128<float> green, Vector128<float> blue, Vector128<float> alpha)
    {
        ref var target = ref MemoryMarshal.GetReference(_destination);
        var offset = index * sizeof(float);
        alpha.AsByte().StoreUnsafe(ref target, (nuint)offset);
        blue.AsByte().StoreUnsafe(ref target, (nuint)(offset + (BluePlane * _planeBytes)));
        green.AsByte().StoreUnsafe(ref target, (nuint)(offset + (GreenPlane * _planeBytes)));
        red.AsByte().StoreUnsafe(ref target, (nuint)(offset + (RedPlane * _planeBytes)));
    }
}
