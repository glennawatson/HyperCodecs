// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;

namespace HyperCodecs.Containers.Asf;

/// <summary>The parts of the file properties object that reading data packets and timing needs.</summary>
/// <param name="PlayDuration">How long the file plays, in 100 nanosecond units, preroll included; 0 when it does not say.</param>
/// <param name="PrerollMilliseconds">The milliseconds of data a player buffers before it starts; presentation times count it.</param>
/// <param name="MinimumPacketSize">The smallest data packet in bytes.</param>
/// <param name="MaximumPacketSize">The largest data packet in bytes, which is every packet's size in a file of equal packets.</param>
internal readonly record struct AsfFileProperties(long PlayDuration, long PrerollMilliseconds, int MinimumPacketSize, int MaximumPacketSize)
{
    /// <summary>The bytes of the object's data that hold the fields this reader uses.</summary>
    internal const int DataLength = 80;

    /// <summary>The largest packet size accepted, to bound the memory a damaged header can ask for.</summary>
    internal const int LargestPacketSize = 1 << 24;

    /// <summary>The offset of the play duration in the object's data.</summary>
    private const int PlayDurationField = 40;

    /// <summary>The offset of the preroll in the object's data.</summary>
    private const int PrerollField = 56;

    /// <summary>The offset of the smallest packet size in the object's data.</summary>
    private const int MinimumPacketField = 68;

    /// <summary>The offset of the largest packet size in the object's data.</summary>
    private const int MaximumPacketField = 72;

    /// <summary>Gets a value indicating whether every data packet has the same size.</summary>
    internal bool HasFixedPacketSize => MinimumPacketSize == MaximumPacketSize;

    /// <summary>Reads the file properties object's data.</summary>
    /// <param name="data">The data after the object's identifier and size.</param>
    /// <returns>The properties.</returns>
    /// <exception cref="InvalidDataException">The object is too short or its packet sizes are not usable.</exception>
    internal static AsfFileProperties Read(ReadOnlySpan<byte> data)
    {
        if (data.Length < DataLength)
        {
            throw new InvalidDataException("The ASF file properties object is too short.");
        }

        var minimum = BinaryPrimitives.ReadUInt32LittleEndian(data[MinimumPacketField..]);
        var maximum = BinaryPrimitives.ReadUInt32LittleEndian(data[MaximumPacketField..]);
        if (maximum == 0 || maximum > LargestPacketSize || minimum > maximum)
        {
            throw new InvalidDataException("The ASF data packet sizes are not usable.");
        }

        var play = BinaryPrimitives.ReadUInt64LittleEndian(data[PlayDurationField..]);
        var preroll = BinaryPrimitives.ReadUInt64LittleEndian(data[PrerollField..]);
        return new((long)Math.Min(play, long.MaxValue), (long)Math.Min(preroll, long.MaxValue), (int)minimum, (int)maximum);
    }
}
