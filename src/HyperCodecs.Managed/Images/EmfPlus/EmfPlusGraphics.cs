// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Numerics;

namespace HyperCodecs.Images.EmfPlus;

/// <summary>Tracks the objects and transforms in a single EMF+ layer.</summary>
/// <param name="surface">The destination and its device-to-pixel transform.</param>
/// <param name="brushes">Storage for the EMF+ object table.</param>
/// <param name="rasterObjects">Storage for the bitmap and image attributes slots.</param>
/// <param name="source">The complete enclosing EMF file.</param>
internal ref struct EmfPlusGraphics(EmfPlusSurface surface, Span<ulong> brushes, Span<EmfPlusRasterObject> rasterObjects, ReadOnlySpan<byte> source)
{
    /// <summary>The number of entries in the EMF+ object table.</summary>
    internal const int ObjectCount = 64;

    /// <summary>The type of the first EMF+ record.</summary>
    private const ushort Header = 0x4001;

    /// <summary>The end of the EMF+ layer.</summary>
    private const ushort EndOfFile = 0x4002;

    /// <summary>An opaque private comment within the EMF+ layer.</summary>
    private const ushort Comment = 0x4003;

    /// <summary>A graphics object definition.</summary>
    private const ushort Object = 0x4008;

    /// <summary>A background clear operation.</summary>
    private const ushort Clear = 0x4009;

    /// <summary>A series of solid rectangle fills.</summary>
    private const ushort FillRectangles = 0x400A;

    /// <summary>A solid ellipse fill.</summary>
    private const ushort FillEllipse = 0x400E;

    /// <summary>The flag that indicates a literal solid color rather than a brush identifier.</summary>
    private const ushort SolidColor = 0x8000;

    /// <summary>The flag that indicates a rectangle encoded with signed short coordinates.</summary>
    private const ushort CompressedCoordinates = 0x4000;

    /// <summary>The value of the object-type bits for a complete brush object.</summary>
    private const ushort BrushObject = 0x0100;

    /// <summary>The caller-owned viewport.</summary>
    private readonly EmfPlusSurface _surface = surface;

    /// <summary>The object table storing the defined solid brushes.</summary>
    private readonly Span<ulong> _brushes = brushes;

    /// <summary>The object table slots holding bitmap offsets or image attributes.</summary>
    private readonly Span<EmfPlusRasterObject> _rasterObjects = rasterObjects;

    /// <summary>The unmodified source bytes holding bitmap data.</summary>
    private readonly ReadOnlySpan<byte> _source = source;

    /// <summary>The current transform from world coordinates to page coordinates.</summary>
    private Matrix3x2 _world = Matrix3x2.Identity;

    /// <summary>The current transform from page coordinates to device coordinates.</summary>
    private Matrix3x2 _page = Matrix3x2.Identity;

    /// <summary>The logical device resolution from the EMF+ header.</summary>
    private Vector2 _resolution;

    /// <summary>Whether pixels are copied rather than composited.</summary>
    private bool _sourceCopy;

    /// <summary>Whether bitmap interpolation is set to nearest neighbor.</summary>
    private bool _nearestNeighbor;

    /// <summary>Whether pixel centers fall at half-integer coordinates.</summary>
    private bool _halfPixel;

    /// <summary>Gets a value indicating whether the EMF+ end marker has been read.</summary>
    internal bool Finished { get; private set; }

    /// <summary>Reads the required first EMF+ record and its logical device resolution.</summary>
    /// <param name="payload">The first EMF+ comment data.</param>
    /// <exception cref="InvalidDataException">The header is absent, malformed, or has invalid resolution.</exception>
    internal void ReadHeader(ref ReadOnlySpan<byte> payload)
    {
        var record = EmfPlusRecord.Read(ref payload);
        if (record.Type != Header)
        {
            throw new InvalidDataException("The first EMF+ record is not a header.");
        }

        const int resolutionOffset = sizeof(uint) + sizeof(uint);
        const int headerBytes = resolutionOffset + sizeof(uint) + sizeof(uint);
        record.RequireSize(headerBytes);
        EmfPlusRecord.ValidateVersion(BinaryPrimitives.ReadUInt32LittleEndian(record.Data));
        var x = BinaryPrimitives.ReadUInt32LittleEndian(record.Data[resolutionOffset..]);
        var y = BinaryPrimitives.ReadUInt32LittleEndian(record.Data[(resolutionOffset + sizeof(uint))..]);
        if (x == 0 || y == 0)
        {
            throw new InvalidDataException("The EMF+ logical device resolution is zero.");
        }

        _resolution = new(x, y);
    }

    /// <summary>Replays all records in a single EMF+ comment.</summary>
    /// <param name="payload">The complete records in the comment.</param>
    /// <param name="cancellationToken">Cancels playback.</param>
    /// <exception cref="InvalidDataException">The records contain misplaced layer boundaries.</exception>
    internal void Play(scoped ReadOnlySpan<byte> payload, CancellationToken cancellationToken)
    {
        while (!payload.IsEmpty)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var record = EmfPlusRecord.Read(ref payload);
            if (Finished || record.Type == Header)
            {
                throw new InvalidDataException("An EMF+ record appears outside the layer boundaries.");
            }

            Apply(record, cancellationToken);
        }
    }

    /// <summary>Checks the explicit sampling mode required by supported raster playback.</summary>
    /// <param name="record">The bounded property record.</param>
    /// <param name="mode">The supported mode, without reserved flag bits.</param>
    /// <exception cref="NotSupportedException">The requested mode is not supported.</exception>
    private static void RequireRasterMode(scoped EmfPlusRecord record, ushort mode)
    {
        record.RequireSize(0);
        if ((record.Flags & byte.MaxValue) != mode)
        {
            throw new NotSupportedException("The EMF+ bitmap sampling mode is not supported.");
        }
    }

    /// <summary>Dispatches a record after its length and position have been checked.</summary>
    /// <param name="record">The bounded record.</param>
    /// <param name="cancellationToken">Cancels rasterization.</param>
    private void Apply(scoped EmfPlusRecord record, CancellationToken cancellationToken)
    {
        switch (record.Type)
        {
            case EndOfFile:
            {
                record.RequireSize(0);
                Finished = true;
                break;
            }

            case Comment:
            {
                break;
            }

            case Object:
            {
                DefineObject(record);
                break;
            }

            case Clear:
            {
                record.RequireSize(sizeof(uint));
                _surface.Clear(BinaryPrimitives.ReadUInt32LittleEndian(record.Data), cancellationToken);
                break;
            }

            case FillRectangles or FillEllipse:
            {
                Fill(record, cancellationToken);
                break;
            }

            case EmfPlusRasterFormat.SetCompositing:
            {
                SetMode(record);
                break;
            }

            default:
            {
                ApplyRasterOrTransform(record, cancellationToken);
                break;
            }
        }
    }

    /// <summary>Applies a bitmap-specific record or a world-to-device transform.</summary>
    /// <param name="record">The bounded record.</param>
    /// <param name="cancellationToken">Cancels drawing.</param>
    private void ApplyRasterOrTransform(scoped EmfPlusRecord record, CancellationToken cancellationToken)
    {
        switch (record.Type)
        {
            case EmfPlusRasterFormat.DrawImage:
            {
                DrawBitmap(record, cancellationToken);
                break;
            }

            case EmfPlusRasterFormat.SetInterpolation:
            {
                RequireRasterMode(record, EmfPlusRasterFormat.NearestNeighbor);
                _nearestNeighbor = true;
                break;
            }

            case EmfPlusRasterFormat.SetPixelOffset:
            {
                RequireRasterMode(record, EmfPlusRasterFormat.HalfPixel);
                _halfPixel = true;
                break;
            }

            default:
            {
                EmfPlusTransform.Apply(record, _resolution, ref _world, ref _page);
                break;
            }
        }
    }

    /// <summary>Draws the full bitmap only when the supported raster state has been selected.</summary>
    /// <param name="record">The DrawImage record.</param>
    /// <param name="cancellationToken">Cancels drawing.</param>
    /// <exception cref="NotSupportedException">One or more required raster settings is absent.</exception>
    private void DrawBitmap(scoped EmfPlusRecord record, CancellationToken cancellationToken)
    {
        if (!_sourceCopy || !_nearestNeighbor || !_halfPixel)
        {
            throw new NotSupportedException("The EMF+ bitmap drawing requires source-copy, nearest-neighbor and half-pixel settings.");
        }

        EmfPlusRasterPlayback.Draw(record, _rasterObjects, _source, _surface, _world * _page, cancellationToken);
    }

    /// <summary>Sets the compositing rule for future fill operations.</summary>
    /// <param name="record">The mode record.</param>
    /// <exception cref="InvalidDataException">The compositing mode is invalid.</exception>
    private void SetMode(scoped EmfPlusRecord record)
    {
        record.RequireSize(0);
        var mode = record.Flags & byte.MaxValue;
        if (mode > 1)
        {
            throw new InvalidDataException("The EMF+ compositing mode is invalid.");
        }

        _sourceCopy = mode == 1;
    }

    /// <summary>Stores a complete solid brush or raster object in its assigned slot.</summary>
    /// <param name="record">The object definition and table slot.</param>
    /// <exception cref="InvalidDataException">The object identifier is out of bounds.</exception>
    /// <exception cref="NotSupportedException">The object is continued or its type is unsupported.</exception>
    private void DefineObject(scoped EmfPlusRecord record)
    {
        const int typeOffset = sizeof(uint);
        const int colorOffset = typeOffset + sizeof(uint);
        const int solidBrushBytes = colorOffset + sizeof(uint);
        var identifier = record.Flags & byte.MaxValue;
        if (identifier >= _brushes.Length)
        {
            throw new InvalidDataException("The EMF+ object ID is out of bounds.");
        }

        if ((record.Flags & 0xFF00) != BrushObject)
        {
            _rasterObjects[identifier] = EmfPlusRasterPlayback.ReadObject(record, _source);
            _brushes[identifier] = 0;
            return;
        }

        if (record.Data.Length < colorOffset)
        {
            throw new InvalidDataException("The EMF+ brush header is truncated.");
        }

        EmfPlusRecord.ValidateVersion(BinaryPrimitives.ReadUInt32LittleEndian(record.Data));
        if (BinaryPrimitives.ReadUInt32LittleEndian(record.Data[typeOffset..]) != 0)
        {
            throw new NotSupportedException("Only solid EMF+ brush objects are supported.");
        }

        record.RequireSize(solidBrushBytes);

        // Reserve zero for an undefined slot without losing any 32-bit color value.
        _brushes[identifier] = 1UL + BinaryPrimitives.ReadUInt32LittleEndian(record.Data[colorOffset..]);
        _rasterObjects[identifier] = default;
    }

    /// <summary>Validates and draws a list of rectangles or one ellipse.</summary>
    /// <param name="record">The fill record with its color and geometry.</param>
    /// <param name="cancellationToken">Cancels coordinate parsing and drawing.</param>
    /// <exception cref="InvalidDataException">The shape count or payload length is invalid.</exception>
    private void Fill(scoped EmfPlusRecord record, CancellationToken cancellationToken)
    {
        var ellipse = record.Type == FillEllipse;
        var dataOffset = ellipse ? sizeof(uint) : sizeof(uint) + sizeof(uint);
        if (record.Data.Length < dataOffset)
        {
            throw new InvalidDataException("The EMF+ fill header is truncated.");
        }

        var compressed = (record.Flags & CompressedCoordinates) != 0;
        var rectangleBytes = compressed ? EmfPlusRectangle.CompressedBytes : EmfPlusRectangle.FloatBytes;
        var count = ellipse ? 1U : BinaryPrimitives.ReadUInt32LittleEndian(record.Data[sizeof(uint)..]);
        var rectangles = record.Data[dataOffset..];
        if (rectangles.Length % rectangleBytes != 0 || count != (uint)(rectangles.Length / rectangleBytes))
        {
            throw new InvalidDataException("The EMF+ fill shape count does not match its payload.");
        }

        var paint = new EmfPlusPaint(EmfPlusColor.ToRedGreenBlueAlpha(ReadColor(record)), _sourceCopy, ellipse);
        var transform = _world * _page;
        while (!rectangles.IsEmpty)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var rectangle = EmfPlusRectangle.Read(rectangles, compressed);
            _surface.Fill(rectangle, transform, paint, cancellationToken);
            rectangles = rectangles[rectangleBytes..];
        }
    }

    /// <summary>Resolves a literal color or a previously defined solid brush.</summary>
    /// <param name="record">The fill record.</param>
    /// <returns>The EMF+ ARGB color.</returns>
    /// <exception cref="InvalidDataException">The brush index is invalid or has not been defined.</exception>
    private uint ReadColor(scoped EmfPlusRecord record)
    {
        var value = BinaryPrimitives.ReadUInt32LittleEndian(record.Data);
        if ((record.Flags & SolidColor) != 0)
        {
            return value;
        }

        if (value >= (uint)_brushes.Length || _brushes[(int)value] == 0)
        {
            throw new InvalidDataException("The EMF+ fill refers to an undefined brush.");
        }

        return (uint)(_brushes[(int)value] - 1);
    }
}
