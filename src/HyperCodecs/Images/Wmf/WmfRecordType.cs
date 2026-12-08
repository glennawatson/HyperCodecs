// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Wmf;

/// <summary>Identifies WMF records by the low byte of their function word.</summary>
internal enum WmfRecordType
{
    /// <summary>Terminates the record stream.</summary>
    End = 0x00,

    /// <summary>Changes the background color.</summary>
    SetBackgroundColor = 0x01,

    /// <summary>Changes the background mix mode.</summary>
    SetBackgroundMode = 0x02,

    /// <summary>Changes the mapping mode.</summary>
    SetMapMode = 0x03,

    /// <summary>Changes the binary raster operation.</summary>
    SetRasterOperation = 0x04,

    /// <summary>Changes how polygon interiors are filled.</summary>
    SetFillMode = 0x06,

    /// <summary>Changes the text color.</summary>
    SetTextColor = 0x09,

    /// <summary>Sets the logical origin.</summary>
    SetWindowOrigin = 0x0B,

    /// <summary>Sets the logical extents.</summary>
    SetWindowExtent = 0x0C,

    /// <summary>Sets the device origin.</summary>
    SetViewportOrigin = 0x0D,

    /// <summary>Sets the device extents.</summary>
    SetViewportExtent = 0x0E,

    /// <summary>Moves the logical origin relative to its current position.</summary>
    OffsetWindowOrigin = 0x0F,

    /// <summary>Moves the device origin relative to its current position.</summary>
    OffsetViewportOrigin = 0x11,

    /// <summary>Draws a line from the current point.</summary>
    LineTo = 0x13,

    /// <summary>Moves the current point without drawing.</summary>
    MoveTo = 0x14,

    /// <summary>Intersects the clipping region with a rectangle.</summary>
    IntersectClip = 0x16,

    /// <summary>Draws an ellipse.</summary>
    Ellipse = 0x18,

    /// <summary>Draws a rectangle.</summary>
    Rectangle = 0x1B,

    /// <summary>Saves the playback device context.</summary>
    Save = 0x1E,

    /// <summary>Sets a pixel at a logical coordinate.</summary>
    SetPixel = 0x1F,

    /// <summary>Draws and fills a closed polygon.</summary>
    Polygon = 0x24,

    /// <summary>Draws connected line segments.</summary>
    Polyline = 0x25,

    /// <summary>Restores a saved playback device context.</summary>
    Restore = 0x27,

    /// <summary>Selects a graphics object into the playback device context.</summary>
    SelectObject = 0x2D,

    /// <summary>Copies a packed device-independent bitmap to a destination rectangle.</summary>
    StretchDeviceIndependentBitmap = 0x43,

    /// <summary>Deletes a graphics object.</summary>
    DeleteObject = 0xF0,

    /// <summary>Creates a pen object.</summary>
    CreatePen = 0xFA,

    /// <summary>Creates a brush object.</summary>
    CreateBrush = 0xFC,
}
