// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Pict;

/// <summary>Owns the current QuickDraw state and the caller's RGBA output.</summary>
internal ref struct PictCanvas
{
    /// <summary>The caller's output with the picture-frame stride.</summary>
    private readonly Span<byte> _pixels;

    /// <summary>Initializes a new instance of the <see cref="PictCanvas"/> struct.</summary>
    /// <param name="pixels">The caller's packed RGBA output buffer.</param>
    /// <param name="frame">The bounds described by the picture header.</param>
    /// <param name="cancellationToken">Cancels picture playback.</param>
    internal PictCanvas(Span<byte> pixels, PictRectangle frame, CancellationToken cancellationToken)
    {
        _pixels = pixels;
        Frame = frame;
        Clip = frame;
        CancellationToken = cancellationToken;
        _pixels.Fill(byte.MaxValue);
    }

    /// <summary>Gets the token for record and row checkpoints.</summary>
    internal readonly CancellationToken CancellationToken { get; }

    /// <summary>Gets the frame in QuickDraw coordinates.</summary>
    internal readonly PictRectangle Frame { get; }

    /// <summary>Gets or sets the current clip, bounded by the frame.</summary>
    internal PictRectangle Clip { get; set; }

    /// <summary>Gets or sets the rectangle reused by the same-rectangle operation codes.</summary>
    internal PictRectangle LastRectangle { get; set; }

    /// <summary>Gets or sets the rectangle reused by the same-rounded-rectangle operation codes.</summary>
    internal PictRectangle LastRoundedRectangle { get; set; }

    /// <summary>Gets or sets the rectangle reused by the same-oval operation codes.</summary>
    internal PictRectangle LastOval { get; set; }

    /// <summary>Gets or sets the region reused by the same-region operation codes.</summary>
    internal PictRectangle LastRegion { get; set; }

    /// <summary>Gets or sets the pen height and width.</summary>
    internal PictPoint PenSize { get; set; } = new(1, 1);

    /// <summary>Gets or sets the corner ellipse diameters for rounded rectangles.</summary>
    internal PictPoint OvalSize { get; set; }

    /// <summary>Gets or sets the transfer mode for framed or painted shapes.</summary>
    internal ushort PenMode { get; set; } = PictShapes.CopyPattern;

    /// <summary>Gets or sets the monochrome pattern for framed or painted shapes.</summary>
    internal ulong PenPattern { get; set; } = ulong.MaxValue;

    /// <summary>Gets or sets the monochrome pattern for filled shapes.</summary>
    internal ulong FillPattern { get; set; } = ulong.MaxValue;

    /// <summary>Gets or sets the monochrome pattern for erased shapes.</summary>
    internal ulong BackgroundPattern { get; set; }

    /// <summary>Gets or sets the color for set pattern and bitmap bits.</summary>
    internal uint Foreground { get; set; } = PictColor.Black;

    /// <summary>Gets or sets the color for clear pattern and bitmap bits.</summary>
    internal uint Background { get; set; } = PictColor.White;

    /// <summary>Finds an output row at a frame-relative position.</summary>
    /// <param name="top">The vertical QuickDraw coordinate within the frame.</param>
    /// <returns>The writable row in packed RGBA order.</returns>
    internal Span<byte> GetRow(int top)
    {
        var rowBytes = Frame.Width * ImageSize.PixelBytes;
        return _pixels.Slice((top - Frame.Top) * rowBytes, rowBytes);
    }
}
