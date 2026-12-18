// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Xbm;

/// <summary>Collects the four optional or required XBM macro values.</summary>
internal ref struct XbmMetadata
{
    /// <summary>The required width declaration.</summary>
    private int? _width;

    /// <summary>The required height declaration.</summary>
    private int? _height;

    /// <summary>The optional horizontal hotspot.</summary>
    private int? _hotspotX;

    /// <summary>The optional vertical hotspot.</summary>
    private int? _hotspotY;

    /// <summary>Sets a metadata field exactly once.</summary>
    /// <param name="suffix">The metadata suffix.</param>
    /// <param name="value">The declared value.</param>
    internal void Set(ReadOnlySpan<byte> suffix, int value)
    {
        if (suffix.SequenceEqual("_width"u8))
        {
            SetValue(ref _width, value);
        }
        else if (suffix.SequenceEqual("_height"u8))
        {
            SetValue(ref _height, value);
        }
        else if (suffix.SequenceEqual("_x_hot"u8))
        {
            SetValue(ref _hotspotX, value);
        }
        else
        {
            SetValue(ref _hotspotY, value);
        }
    }

    /// <summary>Validates the dimensions and fills in absent hotspot values.</summary>
    /// <returns>The bitmap metadata.</returns>
    internal readonly XbmImageInformation GetInformation()
    {
        var width = _width.GetValueOrDefault();
        var height = _height.GetValueOrDefault();
        var size = new ImageSize(width, height);
        _ = size.RedGreenBlueAlphaByteCount;
        return new(size, _hotspotX.GetValueOrDefault(-1), _hotspotY.GetValueOrDefault(-1));
    }

    /// <summary>Sets a field or rejects a duplicate declaration.</summary>
    /// <param name="field">The metadata field.</param>
    /// <param name="value">The declared value.</param>
    /// <exception cref="InvalidDataException">The field already has a value.</exception>
    private static void SetValue(ref int? field, int value)
    {
        if (field.HasValue)
        {
            throw new InvalidDataException("Duplicate XBM metadata declaration.");
        }

        field = value;
    }
}
