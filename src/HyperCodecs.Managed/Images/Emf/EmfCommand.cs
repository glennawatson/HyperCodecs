// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Emf;

/// <summary>The record identifiers interpreted during EMF playback.</summary>
internal enum EmfCommand : uint
{
    /// <summary>Declares the recording properties and file bounds.</summary>
    Header = 0x01,

    /// <summary>Fills and outlines a 32-bit contour.</summary>
    Polygon = 0x03,

    /// <summary>Outlines a 32-bit contour.</summary>
    Polyline = 0x04,

    /// <summary>Extends the current position with 32-bit line segments.</summary>
    PolylineTo = 0x06,

    /// <summary>Set Window Extent.</summary>
    SetWindowExtent = 0x09,

    /// <summary>Set Window Origin.</summary>
    SetWindowOrigin = 0x0A,

    /// <summary>Set Viewport Extent.</summary>
    SetViewportExtent = 0x0B,

    /// <summary>Set Viewport Origin.</summary>
    SetViewportOrigin = 0x0C,

    /// <summary>Set Brush Origin.</summary>
    SetBrushOrigin = 0x0D,

    /// <summary>Terminates the metafile.</summary>
    End = 0x0E,

    /// <summary>Sets a single pixel.</summary>
    SetPixel = 0x0F,

    /// <summary>Set Mapper Flags.</summary>
    SetMapperFlags = 0x10,

    /// <summary>Set Map Mode.</summary>
    SetMapMode = 0x11,

    /// <summary>Set Background Mode.</summary>
    SetBackgroundMode = 0x12,

    /// <summary>Set Poly Fill Mode.</summary>
    SetPolygonFillMode = 0x13,

    /// <summary>Set Raster Mode.</summary>
    SetRasterMode = 0x14,

    /// <summary>Set Stretch Mode.</summary>
    SetStretchMode = 0x15,

    /// <summary>Set Text Align.</summary>
    SetTextAlign = 0x16,

    /// <summary>Set Text Color.</summary>
    SetTextColor = 0x18,

    /// <summary>Set Background Color.</summary>
    SetBackgroundColor = 0x19,

    /// <summary>Move To.</summary>
    MoveTo = 0x1B,

    /// <summary>Intersect Clip Rectangle.</summary>
    IntersectClipRectangle = 0x1E,

    /// <summary>Save State.</summary>
    SaveState = 0x21,

    /// <summary>Restore State.</summary>
    RestoreState = 0x22,

    /// <summary>Set World Transform.</summary>
    SetWorldTransform = 0x23,

    /// <summary>Modify World Transform.</summary>
    ModifyWorldTransform = 0x24,

    /// <summary>Select Object.</summary>
    SelectObject = 0x25,

    /// <summary>Create Pen.</summary>
    CreatePen = 0x26,

    /// <summary>Create Brush.</summary>
    CreateBrush = 0x27,

    /// <summary>Delete Object.</summary>
    DeleteObject = 0x28,

    /// <summary>Draws and fills an ellipse.</summary>
    Ellipse = 0x2A,

    /// <summary>Draws and fills a rectangle.</summary>
    Rectangle = 0x2B,

    /// <summary>Round Rectangle.</summary>
    RoundRectangle = 0x2C,

    /// <summary>Line To.</summary>
    LineTo = 0x36,

    /// <summary>Set Arc Direction.</summary>
    SetArcDirection = 0x39,

    /// <summary>Set Miter Limit.</summary>
    SetMiterLimit = 0x3A,

    /// <summary>Carries non-replayed comment data.</summary>
    Comment = 0x46,

    /// <summary>Copies pixels from an embedded device-independent bitmap.</summary>
    StretchDeviceIndependentBitmapBits = 0x51,

    /// <summary>Fills and outlines a contour with 16-bit coordinates.</summary>
    Polygon16 = 0x56,

    /// <summary>Outlines a contour with 16-bit coordinates.</summary>
    Polyline16 = 0x57,

    /// <summary>Polyline To16.</summary>
    PolylineTo16 = 0x59,

    /// <summary>Set Color Management Mode.</summary>
    SetColorManagementMode = 0x62,
}
