// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Reads the progression volumes from a tile's applicable POC segments (T.800 A.6.6 and B.12.2).</summary>
internal ref struct Jpeg2000ProgressionVolumes
{
    /// <summary>One progression record when the codestream has fewer than 257 components.</summary>
    internal const int VolumeBytes = 7;

    /// <summary>One progression record when component indices occupy two bytes.</summary>
    private const int ExtendedVolumeBytes = VolumeBytes + sizeof(ushort);

    /// <summary>The full codestream backing the marker payloads.</summary>
    private readonly ReadOnlySpan<byte> _source;

    /// <summary>The indexed continuation parts of all tiles.</summary>
    private readonly ReadOnlySpan<Jpeg2000TilePartsLink> _parts;

    /// <summary>The unconsumed records of the current POC marker.</summary>
    private ReadOnlySpan<byte> _volumes;

    /// <summary>The next tile-part eligible to introduce progression volumes.</summary>
    private int _next;

    /// <summary>Initializes a new instance of the <see cref="Jpeg2000ProgressionVolumes"/> struct.</summary>
    /// <param name="source">The complete codestream.</param>
    /// <param name="parts">The continuation links.</param>
    /// <param name="first">The initial POC (either main or tile-local) length-field offset.</param>
    /// <param name="next">The first continuation to scan, or zero for a main POC.</param>
    internal Jpeg2000ProgressionVolumes(ReadOnlySpan<byte> source, ReadOnlySpan<Jpeg2000TilePartsLink> parts, int first, int next)
    {
        _source = source;
        _parts = parts;
        _volumes = Jpeg2000Header.ReadParameter(source, first);
        _next = next;
    }

    /// <summary>Gets the earliest tile-part where the current volume is allowed.</summary>
    internal int Part { readonly get; private set; }

    /// <summary>Gets the record size for the component-index width used by the codestream.</summary>
    /// <param name="components">The number of components from SIZ.</param>
    /// <returns>The complete size of one progression record in bytes.</returns>
    internal static int RecordBytes(int components) => components <= byte.MaxValue + 1 ? VolumeBytes : ExtendedVolumeBytes;

    /// <summary>Decodes POC fields bounded by Table A.32.</summary>
    /// <param name="data">The current POC record followed by later records in the same segment.</param>
    /// <param name="limits">The dimensions of the tile's packet grid.</param>
    /// <returns>The progression volume intersected with the available packet grid.</returns>
    /// <exception cref="InvalidDataException">The record contains invalid bounds or an unknown progression.</exception>
    internal static Jpeg2000ProgressionVolumesVolume ReadVolume(ReadOnlySpan<byte> data, Jpeg2000ProgressionVolumesLimits limits)
    {
        const int ImplicitComponentEnd = byte.MaxValue + 1;
        var resolution = data[0];
        var wide = data.Length == ExtendedVolumeBytes;
        var width = wide ? sizeof(ushort) : 1;
        var component = ReadComponent(data[1..], wide);
        var layers = BinaryPrimitives.ReadUInt16BigEndian(data[(1 + width)..]);
        var resolutionEndIndex = 1 + width + sizeof(ushort);
        var resolutionEnd = data[resolutionEndIndex];
        var componentEnd = ReadComponent(data[(resolutionEndIndex + 1)..], wide);
        componentEnd = componentEnd == 0 ? ImplicitComponentEnd : componentEnd;
        var order = data[^1];
        if (resolutionEnd <= resolution || resolutionEnd > Jpeg2000Header.MaximumDecodedLevels + 1 || componentEnd <= component
            || componentEnd > Jpeg2000Header.MaximumCodestreamComponents || layers == 0 || order > (byte)Jpeg2000Progression.ComponentPositionResolutionLayer)
        {
            throw new InvalidDataException("Invalid JPEG 2000 progression volume.");
        }

        return new(resolution, Math.Min(resolutionEnd, limits.Resolutions), component, Math.Min(componentEnd, limits.Components), Math.Min(layers, limits.Layers), (Jpeg2000Progression)order);
    }

    /// <summary>Reads the next explicit volume and intersects it with the tile's available packets.</summary>
    /// <param name="limits">The dimensions of the tile's packet grid.</param>
    /// <param name="volume">The next progression volume.</param>
    /// <returns>Whether another record was present.</returns>
    internal bool TryRead(Jpeg2000ProgressionVolumesLimits limits, out Jpeg2000ProgressionVolumesVolume volume)
    {
        if (_volumes.IsEmpty)
        {
            FindNextMarker();
        }

        if (_volumes.IsEmpty)
        {
            volume = default;
            return false;
        }

        var length = RecordBytes(limits.Components);
        volume = ReadVolume(_volumes[..length], limits);
        _volumes = _volumes[length..];
        return true;
    }

    /// <summary>Reads one component bound with the index width selected by SIZ.</summary>
    /// <param name="source">The data beginning at the field.</param>
    /// <param name="wide">Whether the field occupies two bytes.</param>
    /// <returns>The encoded component bound.</returns>
    private static int ReadComponent(ReadOnlySpan<byte> source, bool wide) => wide ? BinaryPrimitives.ReadUInt16BigEndian(source) : source[0];

    /// <summary>Finds the next tile-local declaration in chronological order.</summary>
    private void FindNextMarker()
    {
        while (_next != 0)
        {
            ref readonly Jpeg2000TilePartsLink part = ref _parts[_next - 1];
            _next = part.Next;
            Part++;
            if (part.Progression == 0)
            {
                continue;
            }

            _volumes = Jpeg2000Header.ReadParameter(_source, part.Progression);
            return;
        }
    }
}
