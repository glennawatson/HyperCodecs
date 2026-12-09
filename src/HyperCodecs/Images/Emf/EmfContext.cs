// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;

namespace HyperCodecs.Images.Emf;

/// <summary>Applies saved device context, map, clipping and drawing mode records.</summary>
internal static class EmfContext
{
    /// <summary>The first byte following the record prefix.</summary>
    private const int Data = EmfRecord.PrefixLength;

    /// <summary>The nonzero polygon fill mode.</summary>
    private const int Winding = 2;

    /// <summary>The raster operation that copies the selected pen.</summary>
    private const int CopyPen = 13;

    /// <summary>The coordinate count in an XForm structure.</summary>
    private const int TransformValues = 6;

    /// <summary>Applies a supported state record or validates neutral metadata.</summary>
    /// <param name="command">The record type.</param>
    /// <param name="record">The bounded record.</param>
    /// <param name="state">The active device context.</param>
    /// <param name="origin">The recorded device origin.</param>
    /// <returns>The updated device context.</returns>
    internal static EmfDrawingState Apply(EmfCommand command, ReadOnlySpan<byte> record, in EmfDrawingState state, EmfPoint origin) =>
        command switch
        {
            EmfCommand.SetWindowExtent or EmfCommand.SetViewportExtent or EmfCommand.SetWindowOrigin or EmfCommand.SetViewportOrigin =>
                state with { Map = ChangeCoordinate(command, record, state.Map) },
            EmfCommand.SetMapMode => state with { Map = ChangeMode(record, state.Map) },
            EmfCommand.SetWorldTransform or EmfCommand.ModifyWorldTransform => state with { Map = ChangeWorld(command, record, state.Map) },
            EmfCommand.IntersectClipRectangle => state with { Clip = Intersect(record, state, origin) },
            EmfCommand.SetPolygonFillMode => state with { Winding = ReadFillMode(record) },
            _ => ValidateNeutral(command, record, state),
        };

    /// <summary>Changes a window or viewport point in the recorded mapping.</summary>
    /// <param name="command">The origin or extent record.</param>
    /// <param name="record">The map record.</param>
    /// <param name="map">The current mapping.</param>
    /// <returns>The changed mapping.</returns>
    private static EmfMapping ChangeCoordinate(EmfCommand command, ReadOnlySpan<byte> record, in EmfMapping map)
    {
        var point = EmfShapes.ReadPoint(record[Data..], compact: false);
        if (command == EmfCommand.SetWindowOrigin)
        {
            return map with { WindowOrigin = point };
        }

        if (command == EmfCommand.SetViewportOrigin)
        {
            return map with { ViewportOrigin = point };
        }

        if (!UsableExtent(point, map.Mode))
        {
            return map;
        }

        return command == EmfCommand.SetWindowExtent ? map with { WindowExtent = point } : map with { ViewportExtent = point };
    }

    /// <summary>Checks whether the current mapping can apply a new scale.</summary>
    /// <param name="extent">The desired scale on each axis.</param>
    /// <param name="mode">The active map mode.</param>
    /// <returns>Whether both axes have a usable scale.</returns>
    private static bool UsableExtent(EmfPoint extent, int mode) => mode != EmfMapping.Text && extent.X is not 0 && extent.Y is not 0;

    /// <summary>Selects the recorded mapping mode.</summary>
    /// <param name="record">The map mode record.</param>
    /// <param name="map">The current mapping.</param>
    /// <returns>The changed mapping.</returns>
    /// <exception cref="NotSupportedException">The selected mode does not map to the supported pixel or variable coordinate systems.</exception>
    private static EmfMapping ChangeMode(ReadOnlySpan<byte> record, in EmfMapping map)
    {
        var mode = EmfRecord.Int32(record, Data);
        return mode is EmfMapping.Text or EmfMapping.Anisotropic or EmfMapping.Isotropic
            ? map with { Mode = mode }
            : throw new NotSupportedException("The enhanced metafile map mode is not supported.");
    }

    /// <summary>Sets or composes the affine world transform.</summary>
    /// <param name="command">The transform record type.</param>
    /// <param name="record">The transform record.</param>
    /// <param name="map">The current mapping.</param>
    /// <returns>The changed mapping.</returns>
    /// <exception cref="InvalidDataException">The composition mode is invalid or the composed transform overflows.</exception>
    private static EmfMapping ChangeWorld(EmfCommand command, ReadOnlySpan<byte> record, in EmfMapping map)
    {
        const int MultiplyLeft = 2;
        const int MultiplyRight = 3;
        const int Set = 4;
        var matrix = ReadTransform(record[Data..]);
        if (command == EmfCommand.SetWorldTransform)
        {
            return map with { World = matrix };
        }

        var mode = EmfRecord.Int32(record, Data + (TransformValues * sizeof(float)));
        var world = mode switch
        {
            1 => Matrix3x2.Identity,
            MultiplyLeft => matrix * map.World,
            MultiplyRight => map.World * matrix,
            Set => matrix,
            _ => throw new InvalidDataException("Invalid enhanced metafile world-transform mode."),
        };
        return IsFinite(world) ? map with { World = world } : throw new InvalidDataException("Enhanced metafile world transform overflowed.");
    }

    /// <summary>Reads six floating-point fields in EMF transform order.</summary>
    /// <param name="data">The transform fields.</param>
    /// <returns>The affine transform.</returns>
    private static Matrix3x2 ReadTransform(ReadOnlySpan<byte> data)
    {
        const int ShearXOffset = 8;
        const int ScaleYOffset = 12;
        const int DeltaX = 16;
        const int DeltaY = 20;
        return new(
            EmfRecord.Single(data, 0),
            EmfRecord.Single(data, sizeof(float)),
            EmfRecord.Single(data, ShearXOffset),
            EmfRecord.Single(data, ScaleYOffset),
            EmfRecord.Single(data, DeltaX),
            EmfRecord.Single(data, DeltaY));
    }

    /// <summary>Checks the result of transform composition.</summary>
    /// <param name="matrix">The composed affine matrix.</param>
    /// <returns>Whether every matrix component is finite.</returns>
    private static bool IsFinite(Matrix3x2 matrix) =>
        float.IsFinite(matrix.M11) && float.IsFinite(matrix.M12) && float.IsFinite(matrix.M21)
        && float.IsFinite(matrix.M22) && float.IsFinite(matrix.M31) && float.IsFinite(matrix.M32);

    /// <summary>Intersects the device clip with a transformed rectangular region.</summary>
    /// <param name="record">The intersection record.</param>
    /// <param name="state">The current mapping and clip.</param>
    /// <param name="origin">The recorded device origin.</param>
    /// <returns>A clip rectangle contained in the existing clip.</returns>
    /// <exception cref="NotSupportedException">The active transform rotates or shears the rectangular clip.</exception>
    private static EmfRectangle Intersect(ReadOnlySpan<byte> record, in EmfDrawingState state, EmfPoint origin)
    {
        var bounds = EmfRectangle.Read(record[Data..]);
        if (state.Map.World.M12 is not 0 || state.Map.World.M21 is not 0)
        {
            throw new NotSupportedException("Rotated enhanced metafile clips are not supported.");
        }

        var start = state.Map.Map(new(bounds.Left, bounds.Top), origin);
        var end = state.Map.Map(new(bounds.Right, bounds.Bottom), origin);
        var clip = state.Clip;
        return new(
            EmfSurface.Boundary(Math.Min(start.X, end.X), clip.Left, clip.Right),
            EmfSurface.Boundary(Math.Min(start.Y, end.Y), clip.Top, clip.Bottom),
            EmfSurface.Boundary(Math.Max(start.X, end.X), clip.Left, clip.Right),
            EmfSurface.Boundary(Math.Max(start.Y, end.Y), clip.Top, clip.Bottom));
    }

    /// <summary>Reads the alternate or nonzero polygon fill rule.</summary>
    /// <param name="record">The polygon fill record.</param>
    /// <returns>Whether nonzero winding is selected.</returns>
    /// <exception cref="InvalidDataException">The record selects an invalid fill rule.</exception>
    private static bool ReadFillMode(ReadOnlySpan<byte> record) => EmfRecord.Int32(record, Data) switch
    {
        1 => false,
        Winding => true,
        _ => throw new InvalidDataException("Invalid enhanced metafile polygon fill mode."),
    };

    /// <summary>Checks lengths of metadata irrelevant to the supported drawing records.</summary>
    /// <param name="command">The record type.</param>
    /// <param name="record">The bounded record.</param>
    /// <param name="state">The active device context.</param>
    /// <returns>The unchanged state.</returns>
    /// <exception cref="NotSupportedException">The command is not supported.</exception>
    private static EmfDrawingState ValidateNeutral(EmfCommand command, ReadOnlySpan<byte> record, in EmfDrawingState state)
    {
        const int PointLength = sizeof(long);
        switch (command)
        {
            case EmfCommand.Comment:
            {
                ValidateComment(record);
                break;
            }

            case EmfCommand.SetRasterMode:
            {
                ValidateRasterMode(record);
                break;
            }

            case EmfCommand.SetBrushOrigin:
            {
                EmfRecord.Require(record, Data + PointLength);
                break;
            }

            case EmfCommand.SetArcDirection or EmfCommand.SetBackgroundColor or EmfCommand.SetBackgroundMode
                or EmfCommand.SetColorManagementMode or EmfCommand.SetMapperFlags or EmfCommand.SetMiterLimit
                or EmfCommand.SetStretchMode or EmfCommand.SetTextAlign or EmfCommand.SetTextColor:
            {
                EmfRecord.Require(record, Data + sizeof(uint));
                break;
            }

            default:
            {
                throw new NotSupportedException($"Enhanced metafile record 0x{(uint)command:X8} is not supported.");
            }
        }

        return state;
    }

    /// <summary>Checks that a comment does not extend outside its record.</summary>
    /// <param name="record">The comment record.</param>
    /// <exception cref="InvalidDataException">The declared payload extends past the record.</exception>
    private static void ValidateComment(ReadOnlySpan<byte> record)
    {
        var size = EmfRecord.UInt32(record, Data);
        if (size > record.Length - Data - sizeof(uint))
        {
            throw new InvalidDataException("Truncated enhanced metafile comment.");
        }
    }

    /// <summary>Requires the raster operation to copy the selected pen.</summary>
    /// <param name="record">The raster mode record.</param>
    /// <exception cref="NotSupportedException">The selected operation is not copy-pen.</exception>
    private static void ValidateRasterMode(ReadOnlySpan<byte> record)
    {
        if (EmfRecord.Int32(record, Data) != CopyPen)
        {
            throw new NotSupportedException("The enhanced metafile raster operation is not supported.");
        }
    }
}
