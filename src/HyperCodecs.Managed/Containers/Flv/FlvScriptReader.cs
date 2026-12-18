// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;

namespace HyperCodecs.Containers.Flv;

/// <summary>
/// Reads the AMF0 values of an FLV script tag, Adobe's Video File Format Specification version 10.1, sections E.4.4.1 to E.4.4.10.
/// Every read checks the bytes it needs, so damaged data ends the read rather than reaching past the tag.
/// </summary>
/// <param name="data">The SCRIPTDATA body.</param>
internal ref struct FlvScriptReader(ReadOnlySpan<byte> data)
{
    /// <summary>The type of a double-precision number.</summary>
    private const int NumberType = 0;

    /// <summary>The type of a Boolean value.</summary>
    private const int BooleanType = 1;

    /// <summary>The type of a string with a 16-bit length.</summary>
    private const int StringType = 2;

    /// <summary>The type of an anonymous object.</summary>
    private const int ObjectType = 3;

    /// <summary>The type of a null value.</summary>
    private const int NullType = 5;

    /// <summary>The type of an undefined value.</summary>
    private const int UndefinedType = 6;

    /// <summary>The type of a reference to an earlier object.</summary>
    private const int ReferenceType = 7;

    /// <summary>The type of an associative array.</summary>
    private const int EcmaArrayType = 8;

    /// <summary>The type that ends an object's property list.</summary>
    private const int ObjectEndType = 9;

    /// <summary>The type of an array with ordinal indices.</summary>
    private const int StrictArrayType = 10;

    /// <summary>The type of a date with its time zone offset.</summary>
    private const int DateType = 11;

    /// <summary>The type of a string with a 32-bit length.</summary>
    private const int LongStringType = 12;

    /// <summary>How deeply objects may nest before the reader gives up, which bounds the stack a hostile file can use.</summary>
    private const int MaximumDepth = 32;

    /// <summary>The body being read.</summary>
    private readonly ReadOnlySpan<byte> _data = data;

    /// <summary>The offset of the next unread byte.</summary>
    private int _position;

    /// <summary>Reads the method name and checks that it is onMetaData.</summary>
    /// <returns>Whether the body is an onMetaData call.</returns>
    internal bool ReadsMetadataName() => TryReadByte(out var type) && type == StringType && TryReadShortString(out var name) && name.SequenceEqual("onMetaData"u8);

    /// <summary>Reads the properties of the onMetaData object or associative array.</summary>
    /// <returns>The duration and picture size, keeping whatever was read before any damaged value.</returns>
    internal FlvMetadata ReadMetadata()
    {
        var metadata = FlvMetadata.Empty;
        if (!TryReadByte(out var type) || type is not (ObjectType or EcmaArrayType) || (type == EcmaArrayType && !TrySkip(sizeof(uint))))
        {
            return metadata;
        }

        while (TryReadShortString(out var name) && !name.IsEmpty && TryReadProperty(name, ref metadata))
        {
            // Each property moves the reader forward; the loop stops at the end marker or the first damaged value.
        }

        return metadata;
    }

    /// <summary>Applies one numeric property to the metadata.</summary>
    /// <param name="metadata">The metadata read so far.</param>
    /// <param name="name">The property name.</param>
    /// <param name="value">The property's number.</param>
    /// <returns>The metadata, changed when the property is one this library uses.</returns>
    private static FlvMetadata Apply(FlvMetadata metadata, ReadOnlySpan<byte> name, double value)
    {
        if (name.SequenceEqual("duration"u8))
        {
            return metadata with { Duration = FlvMetadata.ToDuration(value) };
        }

        if (name.SequenceEqual("width"u8))
        {
            return metadata with { Width = FlvMetadata.ToDimension(value) };
        }

        return name.SequenceEqual("height"u8) ? metadata with { Height = FlvMetadata.ToDimension(value) } : metadata;
    }

    /// <summary>Reads one property value, applying it when it is a number.</summary>
    /// <param name="name">The property name.</param>
    /// <param name="metadata">The metadata read so far.</param>
    /// <returns>Whether the value was complete.</returns>
    private bool TryReadProperty(ReadOnlySpan<byte> name, ref FlvMetadata metadata)
    {
        const int NumberBytes = 1 + sizeof(double);
        if (_position + NumberBytes <= _data.Length && _data[_position] == NumberType)
        {
            metadata = Apply(metadata, name, BinaryPrimitives.ReadDoubleBigEndian(_data[(_position + 1)..]));
            _position += NumberBytes;
            return true;
        }

        return TrySkipValue(0);
    }

    /// <summary>Skips one typed value, including everything nested in it.</summary>
    /// <param name="depth">How many objects enclose the value.</param>
    /// <returns>Whether the value was complete and of a defined type.</returns>
    private bool TrySkipValue(int depth)
    {
        if (depth > MaximumDepth || !TryReadByte(out var type))
        {
            return false;
        }

        return type switch
        {
            NumberType => TrySkip(sizeof(double)),
            BooleanType => TrySkip(1),
            StringType => TryReadShortString(out _),
            ObjectType => TrySkipProperties(depth),
            NullType or UndefinedType => true,
            ReferenceType => TrySkip(sizeof(ushort)),
            EcmaArrayType => TrySkip(sizeof(uint)) && TrySkipProperties(depth),
            StrictArrayType => TrySkipElements(depth),
            DateType => TrySkip(sizeof(double) + sizeof(short)),
            LongStringType => TryReadLength(out var length) && TrySkip(length),
            _ => false,
        };
    }

    /// <summary>Skips named properties up to and including the object end marker.</summary>
    /// <param name="depth">How many objects enclose the properties.</param>
    /// <returns>Whether the list ended with a valid marker.</returns>
    private bool TrySkipProperties(int depth)
    {
        while (TryReadShortString(out var name))
        {
            if (name.IsEmpty)
            {
                return TryReadByte(out var end) && end == ObjectEndType;
            }

            if (!TrySkipValue(depth + 1))
            {
                return false;
            }
        }

        return false;
    }

    /// <summary>Skips the counted values of a strict array.</summary>
    /// <param name="depth">How many objects enclose the array.</param>
    /// <returns>Whether every value was complete.</returns>
    private bool TrySkipElements(int depth)
    {
        if (!TryReadLength(out var count))
        {
            return false;
        }

        // Each value takes at least one byte, so a count larger than the data ends at the first missing value.
        for (var index = 0; index < count; index++)
        {
            if (!TrySkipValue(depth + 1))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Reads a string with a 16-bit length.</summary>
    /// <param name="text">Receives the string's bytes.</param>
    /// <returns>Whether the whole string was present.</returns>
    private bool TryReadShortString(out ReadOnlySpan<byte> text)
    {
        text = default;
        if (_position + sizeof(ushort) > _data.Length)
        {
            return false;
        }

        var length = BinaryPrimitives.ReadUInt16BigEndian(_data[_position..]);
        if (_position + sizeof(ushort) + length > _data.Length)
        {
            return false;
        }

        text = _data.Slice(_position + sizeof(ushort), length);
        _position += sizeof(ushort) + length;
        return true;
    }

    /// <summary>Reads a 32-bit count or length.</summary>
    /// <param name="length">Receives the value, limited to what an index can hold.</param>
    /// <returns>Whether the four bytes were present.</returns>
    private bool TryReadLength(out int length)
    {
        length = 0;
        if (_position + sizeof(uint) > _data.Length)
        {
            return false;
        }

        length = (int)Math.Min(BinaryPrimitives.ReadUInt32BigEndian(_data[_position..]), int.MaxValue);
        _position += sizeof(uint);
        return true;
    }

    /// <summary>Reads one byte.</summary>
    /// <param name="value">Receives the byte.</param>
    /// <returns>Whether a byte was left.</returns>
    private bool TryReadByte(out int value)
    {
        value = 0;
        if (_position >= _data.Length)
        {
            return false;
        }

        value = _data[_position];
        _position++;
        return true;
    }

    /// <summary>Moves past bytes that hold no needed value.</summary>
    /// <param name="count">The bytes to skip.</param>
    /// <returns>Whether that many bytes were left.</returns>
    private bool TrySkip(int count)
    {
        if (count > _data.Length - _position)
        {
            return false;
        }

        _position += count;
        return true;
    }
}
