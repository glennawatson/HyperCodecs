// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Numerics;

namespace HyperCodecs.Images.EmfPlus;

/// <summary>Applies the EMF+ world and page transformation records.</summary>
internal static class EmfPlusTransform
{
    /// <summary>The type of the world-transform replacement record.</summary>
    private const ushort SetWorld = 0x402A;

    /// <summary>The type of the world-transform reset record.</summary>
    private const ushort ResetWorld = 0x402B;

    /// <summary>The type of the world-transform matrix multiplication record.</summary>
    private const ushort MultiplyWorld = 0x402C;

    /// <summary>The type of the world-space translation record.</summary>
    private const ushort TranslateWorld = 0x402D;

    /// <summary>The type of the world-space scaling record.</summary>
    private const ushort ScaleWorld = 0x402E;

    /// <summary>The type of the world-space rotation record.</summary>
    private const ushort RotateWorld = 0x402F;

    /// <summary>The type of the page scale and unit record.</summary>
    private const ushort SetPage = 0x4030;

    /// <summary>The flag for multiplying the current world transform on the right.</summary>
    private const ushort Append = 0x2000;

    /// <summary>Changes the current world or page transform.</summary>
    /// <param name="record">The bounded transform record.</param>
    /// <param name="resolution">The logical horizontal and vertical device pixels per inch.</param>
    /// <param name="world">The transform from world to page coordinates.</param>
    /// <param name="page">The transform from page to device coordinates.</param>
    /// <exception cref="NotSupportedException">The EMF+ record type is unsupported.</exception>
    internal static void Apply(scoped EmfPlusRecord record, Vector2 resolution, ref Matrix3x2 world, ref Matrix3x2 page)
    {
        switch (record.Type)
        {
            case SetWorld:
            {
                world = ReadMatrix(record);
                break;
            }

            case ResetWorld:
            {
                record.RequireSize(0);
                world = Matrix3x2.Identity;
                break;
            }

            case MultiplyWorld or TranslateWorld or ScaleWorld or RotateWorld:
            {
                var change = ReadWorldOperation(record);
                world = (record.Flags & Append) != 0 ? world * change : change * world;
                break;
            }

            case SetPage:
            {
                page = ReadPage(record, resolution);
                break;
            }

            default:
            {
                throw new NotSupportedException($"EMF+ record 0x{record.Type:X4} is not supported.");
            }
        }
    }

    /// <summary>Reads a world-space transform to multiply with the current matrix.</summary>
    /// <param name="record">The bounded multiplication, translation, scale or rotation record.</param>
    /// <returns>The incremental transform.</returns>
    private static Matrix3x2 ReadWorldOperation(scoped EmfPlusRecord record)
    {
        if (record.Type == MultiplyWorld)
        {
            return ReadMatrix(record);
        }

        if (record.Type == RotateWorld)
        {
            record.RequireSize(sizeof(float));
            return Matrix3x2.CreateRotation(float.DegreesToRadians(ReadFinite(record.Data)));
        }

        record.RequireSize(sizeof(float) + sizeof(float));
        var x = ReadFinite(record.Data);
        var y = ReadFinite(record.Data[sizeof(float)..]);
        return record.Type == TranslateWorld ? Matrix3x2.CreateTranslation(x, y) : Matrix3x2.CreateScale(x, y);
    }

    /// <summary>Reads the six floating-point fields of an affine matrix in file order.</summary>
    /// <param name="record">The bounded matrix record.</param>
    /// <returns>The transform in the .NET row-vector convention.</returns>
    private static Matrix3x2 ReadMatrix(scoped EmfPlusRecord record)
    {
        const int matrixFieldCount = 6;
        const int shearYOffset = sizeof(float) + sizeof(float);
        const int scaleYOffset = shearYOffset + sizeof(float);
        const int translateXOffset = scaleYOffset + sizeof(float);
        const int translateYOffset = translateXOffset + sizeof(float);
        record.RequireSize(matrixFieldCount * sizeof(float));
        var data = record.Data;
        return new(
            ReadFinite(data),
            ReadFinite(data[sizeof(float)..]),
            ReadFinite(data[shearYOffset..]),
            ReadFinite(data[scaleYOffset..]),
            ReadFinite(data[translateXOffset..]),
            ReadFinite(data[translateYOffset..]));
    }

    /// <summary>Converts a page unit and scale to logical device pixels.</summary>
    /// <param name="record">The page transform record.</param>
    /// <param name="resolution">The logical device pixels per inch.</param>
    /// <returns>The page-to-device transform.</returns>
    /// <exception cref="InvalidDataException">The page scale is not positive.</exception>
    /// <exception cref="NotSupportedException">The page unit is unsupported.</exception>
    private static Matrix3x2 ReadPage(scoped EmfPlusRecord record, Vector2 resolution)
    {
        const int pixel = 2;
        const int point = 3;
        const int inch = 4;
        const int document = 5;
        const int millimeter = 6;
        const float pointsPerInch = 72;
        const float documentUnitsPerInch = 300;
        const float millimetersPerInch = 25.4F;
        record.RequireSize(sizeof(float));
        var scale = ReadFinite(record.Data);
        if (scale <= 0)
        {
            throw new InvalidDataException("The EMF+ page scale is not positive.");
        }

        var pixelsPerUnit = (record.Flags & byte.MaxValue) switch
        {
            pixel => Vector2.One,
            point => resolution / pointsPerInch,
            inch => resolution,
            document => resolution / documentUnitsPerInch,
            millimeter => resolution / millimetersPerInch,
            _ => throw new NotSupportedException("The EMF+ page unit is not supported."),
        };

        return Matrix3x2.CreateScale(pixelsPerUnit * scale);
    }

    /// <summary>Reads one finite, little-endian transform operand.</summary>
    /// <param name="data">The record data at the operand offset.</param>
    /// <returns>The finite operand.</returns>
    /// <exception cref="InvalidDataException">The operand is infinite or not a number.</exception>
    private static float ReadFinite(ReadOnlySpan<byte> data)
    {
        var value = BinaryPrimitives.ReadSingleLittleEndian(data);
        return float.IsFinite(value)
            ? value
            : throw new InvalidDataException("An EMF+ transform operand is not finite.");
    }
}
