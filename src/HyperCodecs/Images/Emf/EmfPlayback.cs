// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Runtime.InteropServices;

namespace HyperCodecs.Images.Emf;

/// <summary>Replays the checked sequence of records into the caller's surface.</summary>
internal static class EmfPlayback
{
    /// <summary>The number of graphics handles to reserve on the stack.</summary>
    private const int StackHandles = 64;

    /// <summary>The number of nested saved device contexts to keep on the stack.</summary>
    private const int StackContexts = 8;

    /// <summary>Replays records through the declared end of the metafile.</summary>
    /// <param name="source">The complete enhanced metafile.</param>
    /// <param name="destination">The exact RGBA output region.</param>
    /// <param name="header">The validated header and record limits.</param>
    /// <param name="token">Cancels parsing and playback.</param>
    internal static void Play(ReadOnlySpan<byte> source, Span<byte> destination, EmfHeader header, CancellationToken token)
    {
        var rented = header.HandleCount > StackHandles ? ArrayPool<EmfObject>.Shared.Rent(header.HandleCount) : null;
        scoped Span<EmfObject> objects = rented is null ? stackalloc EmfObject[StackHandles] : rented;
        objects = objects[..header.HandleCount];
        objects.Clear();
        destination.Clear();
        var surface = new EmfSurface(MemoryMarshal.Cast<byte, uint>(destination), header.Size.Width, token);
        try
        {
            PlayRecords(source[header.HeaderLength..], header, objects, surface, token);
        }
        finally
        {
            if (rented is not null)
            {
                ArrayPool<EmfObject>.Shared.Return(rented);
            }
        }
    }

    /// <summary>Dispatches bounded records and requires a terminal record at the declared position.</summary>
    /// <param name="source">The bytes following the header.</param>
    /// <param name="header">The validated header.</param>
    /// <param name="objects">The initialized graphics handle table.</param>
    /// <param name="surface">The output surface.</param>
    /// <param name="token">Cancels playback.</param>
    /// <exception cref="InvalidDataException">An EMF control record occurs before the declared end.</exception>
    private static void PlayRecords(ReadOnlySpan<byte> source, EmfHeader header, Span<EmfObject> objects, EmfSurface surface, CancellationToken token)
    {
        var state = EmfDrawingState.Create(header.Size);
        var origin = new EmfPoint(header.OriginX, header.OriginY);
        Span<EmfDrawingState> stack = stackalloc EmfDrawingState[StackContexts];
        var saved = new EmfSaveStack(stack);
        try
        {
            for (uint index = 1; index < header.RecordCount - 1; index++)
            {
                token.ThrowIfCancellationRequested();
                var record = EmfRecord.Read(source);
                var command = (EmfCommand)EmfRecord.UInt32(record, 0);
                if (command is EmfCommand.End or EmfCommand.Header)
                {
                    throw new InvalidDataException("An enhanced metafile control record is out of sequence.");
                }

                Dispatch(command, record, objects, surface, origin, ref state, ref saved);
                source = source[record.Length..];
            }

            token.ThrowIfCancellationRequested();
            ValidateEnd(source);
        }
        finally
        {
            saved.Dispose();
        }
    }

    /// <summary>Requires the terminal record to consume all remaining data.</summary>
    /// <param name="source">The bytes following the last playback record.</param>
    /// <exception cref="InvalidDataException">The final record is not EOF or does not end at the file boundary.</exception>
    private static void ValidateEnd(ReadOnlySpan<byte> source)
    {
        var end = EmfRecord.Read(source);
        if (end.Length != source.Length || EmfRecord.UInt32(end, 0) != (uint)EmfCommand.End)
        {
            throw new InvalidDataException("The enhanced metafile end record is missing or misplaced.");
        }

        EmfRecord.ValidateEnd(end);
    }

    /// <summary>Dispatches commands to drawing, object, or device context playback.</summary>
    /// <param name="command">The record type.</param>
    /// <param name="record">The bounded record.</param>
    /// <param name="objects">The graphics object slots.</param>
    /// <param name="surface">The output surface.</param>
    /// <param name="origin">The recorded device origin.</param>
    /// <param name="state">The active device context.</param>
    /// <param name="saved">Any saved device contexts.</param>
    private static void Dispatch(
        EmfCommand command,
        ReadOnlySpan<byte> record,
        Span<EmfObject> objects,
        EmfSurface surface,
        EmfPoint origin,
        ref EmfDrawingState state,
        scoped ref EmfSaveStack saved)
    {
        switch (command)
        {
            case EmfCommand.CreatePen:
            {
                EmfObject.CreatePen(record, objects);
                break;
            }

            case EmfCommand.CreateBrush:
            {
                EmfObject.CreateBrush(record, objects);
                break;
            }

            case EmfCommand.SelectObject:
            {
                state = EmfObject.Select(record, objects, state);
                break;
            }

            case EmfCommand.DeleteObject:
            {
                EmfObject.Delete(record, objects);
                break;
            }

            case EmfCommand.SaveState:
            {
                saved.Push(state);
                break;
            }

            case EmfCommand.RestoreState:
            {
                state = saved.Restore(EmfRecord.Int32(record, EmfRecord.PrefixLength));
                break;
            }

            case EmfCommand.MoveTo or EmfCommand.LineTo or EmfCommand.SetPixel:
            {
                state = EmfShapes.PaintPoint(command, record, surface, state, origin);
                break;
            }

            default:
            {
                DrawOrUpdateContext(command, record, surface, origin, ref state);
                break;
            }
        }
    }

    /// <summary>Plays a shape or bitmap record or updates device settings.</summary>
    /// <param name="command">The record type.</param>
    /// <param name="record">The bounded record.</param>
    /// <param name="surface">The output surface.</param>
    /// <param name="origin">The recorded device origin.</param>
    /// <param name="state">The active device context.</param>
    private static void DrawOrUpdateContext(EmfCommand command, ReadOnlySpan<byte> record, EmfSurface surface, EmfPoint origin, ref EmfDrawingState state)
    {
        switch (command)
        {
            case EmfCommand.Rectangle or EmfCommand.RoundRectangle or EmfCommand.Ellipse:
            {
                EmfShapes.PaintBox(command, record, surface, state, origin);
                break;
            }

            case EmfCommand.Polygon or EmfCommand.Polygon16 or EmfCommand.Polyline or EmfCommand.Polyline16 or EmfCommand.PolylineTo or EmfCommand.PolylineTo16:
            {
                state = EmfShapes.PaintPoints(command, record, surface, state, origin, surface.Cancellation);
                break;
            }

            case EmfCommand.StretchDeviceIndependentBitmapBits:
            {
                EmfDeviceIndependentBitmapTransfer.Copy(record, surface, state, origin, surface.Cancellation);
                break;
            }

            default:
            {
                state = EmfContext.Apply(command, record, state, origin);
                break;
            }
        }
    }
}
