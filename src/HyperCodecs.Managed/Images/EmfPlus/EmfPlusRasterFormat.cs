// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.EmfPlus;

/// <summary>Identifiers and field offsets for EMF+ bitmap drawing records.</summary>
internal static class EmfPlusRasterFormat
{
    /// <summary>The type of an image drawing record.</summary>
    internal const ushort DrawImage = 0x401A;

    /// <summary>The interpolation setting record type.</summary>
    internal const ushort SetInterpolation = 0x4021;

    /// <summary>The pixel sampling offset record type.</summary>
    internal const ushort SetPixelOffset = 0x4022;

    /// <summary>The type of a source copy or source over setting record.</summary>
    internal const ushort SetCompositing = 0x4023;

    /// <summary>The high bits of an image object definition flag.</summary>
    internal const ushort ImageObject = 0x0500;

    /// <summary>The high bits of an image attributes definition flag.</summary>
    internal const ushort AttributesObject = 0x0800;

    /// <summary>The record header type, flags, size, and data size length.</summary>
    internal const int RecordHeaderBytes = sizeof(ushort) + sizeof(ushort) + sizeof(uint) + sizeof(uint);

    /// <summary>The image data type for a bitmap.</summary>
    internal const uint Bitmap = 1;

    /// <summary>The bitmap data type for uncompressed pixels.</summary>
    internal const uint RawPixels = 0;

    /// <summary>The native GDI+ identifier for straight alpha ARGB32.</summary>
    internal const uint AlphaRedGreenBlue32 = 0x0026200A;

    /// <summary>The source position starts after the attributes identifier and unit.</summary>
    internal const int SourceRectangleOffset = sizeof(uint) + sizeof(uint);

    /// <summary>The rectangle in world coordinates starts after the full source rectangle.</summary>
    internal const int DestinationRectangleOffset = SourceRectangleOffset + EmfPlusRectangle.FloatBytes;

    /// <summary>The bitmap width, following the graphics version and image data type.</summary>
    internal const int WidthOffset = sizeof(uint) + sizeof(uint);

    /// <summary>The bitmap height.</summary>
    internal const int HeightOffset = WidthOffset + sizeof(int);

    /// <summary>The positive offset between consecutive top-down bitmap rows.</summary>
    internal const int StrideOffset = HeightOffset + sizeof(int);

    /// <summary>The bitmap pixel format.</summary>
    internal const int PixelFormatOffset = StrideOffset + sizeof(int);

    /// <summary>Whether the bitmap stores raw pixels or a compressed stream.</summary>
    internal const int BitmapDataTypeOffset = PixelFormatOffset + sizeof(uint);

    /// <summary>The pixel data offset from the start of an EmfPlusImage object.</summary>
    internal const int BitmapHeaderBytes = BitmapDataTypeOffset + sizeof(uint);

    /// <summary>The wrap mode offset within an EmfPlusImageAttributes object.</summary>
    internal const int WrapModeOffset = sizeof(uint) + sizeof(uint);

    /// <summary>The object clamp option offset in the image attributes.</summary>
    internal const int ClampOptionOffset = WrapModeOffset + sizeof(uint) + sizeof(uint);

    /// <summary>The length of an EmfPlusImageAttributes object, including reserved fields.</summary>
    internal const int AttributesBytes = ClampOptionOffset + sizeof(uint) + sizeof(uint);

    /// <summary>The graphics version for an EMF+ file recorded with GDI+ 1.0.</summary>
    internal const uint GraphicsVersion = 0xDBC01001;

    /// <summary>The drawing unit for source bitmap coordinates.</summary>
    internal const ushort PixelUnit = 2;

    /// <summary>The setting that writes source color and alpha without blending.</summary>
    internal const ushort SourceCopy = 1;

    /// <summary>The setting that scales without mixing neighboring pixels.</summary>
    internal const ushort NearestNeighbor = 5;

    /// <summary>The pixel offset mode with centers at half-integer positions.</summary>
    internal const ushort HalfPixel = 4;

    /// <summary>The wrap mode that clamps rather than tiles at source edges.</summary>
    internal const uint WrapClamp = 4;

    /// <summary>The image attribute option that clamps at the bitmap boundary.</summary>
    internal const uint BitmapClamp = 1;
}
