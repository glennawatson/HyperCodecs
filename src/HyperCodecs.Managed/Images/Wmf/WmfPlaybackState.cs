// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;

namespace HyperCodecs.Images.Wmf;

/// <summary>Applies graphics object and drawing context state records.</summary>
internal static class WmfPlaybackState
{
    /// <summary>The default raster operation copies the pen color.</summary>
    private const ushort CopyPen = 13;

    /// <summary>The alternate polygon fill mode.</summary>
    private const ushort AlternateFill = 1;

    /// <summary>The nonzero winding polygon fill mode.</summary>
    private const ushort WindingFill = 2;

    /// <summary>Consumes object records, clipping, and saved drawing state.</summary>
    /// <param name="type">The identified record type.</param>
    /// <param name="data">The record payload.</param>
    /// <param name="context">The active playback state.</param>
    /// <param name="objects">The dynamically allocated object slots.</param>
    /// <param name="saved">The saved drawing states.</param>
    /// <param name="canvas">The raster and drawing work budget.</param>
    /// <returns>Whether the record was recognized and applied.</returns>
    internal static bool TryApply(
        WmfRecordType type,
        scoped ReadOnlySpan<byte> data,
        ref WmfContext context,
        scoped ref WmfObjects objects,
        scoped ref WmfSavedContexts saved,
        scoped ref WmfCanvas canvas)
    {
        switch (type)
        {
            case WmfRecordType.CreatePen:
            {
                objects.Add(WmfObject.ReadPen(data), ref canvas);
                return true;
            }

            case WmfRecordType.CreateBrush:
            {
                objects.Add(WmfObject.ReadBrush(data), ref canvas);
                return true;
            }

            case WmfRecordType.SelectObject:
            {
                context = objects.Select(WmfParameters.ReadWord(data), in context);
                return true;
            }

            case WmfRecordType.DeleteObject:
            {
                objects.Delete(WmfParameters.ReadWord(data));
                return true;
            }

            case WmfRecordType.Save:
            {
                WmfParameters.RequireLength(data, 0);
                saved.Save(in context);
                return true;
            }

            case WmfRecordType.Restore:
            {
                context = saved.Restore(unchecked((short)WmfParameters.ReadWord(data)));
                return true;
            }

            default:
            {
                return TryApplyMode(type, data, ref context);
            }
        }
    }

    /// <summary>Applies drawing modes and validates records for unused text and background state.</summary>
    /// <param name="type">The identified record type.</param>
    /// <param name="data">The record payload.</param>
    /// <param name="context">The active playback state.</param>
    /// <returns>Whether the record was recognized and applied.</returns>
    private static bool TryApplyMode(WmfRecordType type, ReadOnlySpan<byte> data, ref WmfContext context)
    {
        switch (type)
        {
            case WmfRecordType.IntersectClip:
            {
                context = context with { Clip = context.Clip.Intersect(context.Mapping.Map(WmfParameters.ReadRectangle(data))) };
                return true;
            }

            case WmfRecordType.SetRasterOperation:
            {
                RequireCopyPen(ReadMode(data));
                return true;
            }

            case WmfRecordType.SetFillMode:
            {
                context = context with { WindingFill = ReadWindingFill(ReadMode(data)) };
                return true;
            }

            case WmfRecordType.SetBackgroundMode:
            {
                _ = ReadMode(data);
                return true;
            }

            case WmfRecordType.SetBackgroundColor or WmfRecordType.SetTextColor:
            {
                WmfParameters.RequireLength(data, sizeof(uint));
                return true;
            }

            default:
            {
                return false;
            }
        }
    }

    /// <summary>Reads a mode word followed by an optional reserved word.</summary>
    /// <param name="data">The mode record payload.</param>
    /// <returns>The selected mode.</returns>
    /// <exception cref="InvalidDataException">The mode operand is missing or too long.</exception>
    private static ushort ReadMode(ReadOnlySpan<byte> data)
    {
        if (data.Length is not (sizeof(ushort) or sizeof(uint)))
        {
            throw new InvalidDataException("A WMF mode record has an invalid operand length.");
        }

        return BinaryPrimitives.ReadUInt16LittleEndian(data);
    }

    /// <summary>Rejects raster operations that require combining destination and pen colors.</summary>
    /// <param name="mode">The binary raster operation.</param>
    /// <exception cref="NotSupportedException">The operation does not copy the pen color.</exception>
    private static void RequireCopyPen(ushort mode)
    {
        if (mode != CopyPen)
        {
            throw new NotSupportedException("The WMF binary raster operation is not supported.");
        }
    }

    /// <summary>Validates the polygon fill mode.</summary>
    /// <param name="mode">The fill rule operand.</param>
    /// <returns>Whether to use nonzero winding.</returns>
    /// <exception cref="InvalidDataException">The fill rule is undefined.</exception>
    private static bool ReadWindingFill(ushort mode) => mode switch
    {
        AlternateFill => false,
        WindingFill => true,
        _ => throw new InvalidDataException("The WMF polygon fill mode is invalid."),
    };
}
