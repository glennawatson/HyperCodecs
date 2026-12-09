// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;
using System.Xml;
using HyperCodecs.Images.Svg;

namespace HyperCodecs.Tests.Svg;

/// <summary>Checks element shapes, bounds and path length declarations.</summary>
public sealed class SvgGeometryTests
{
    /// <summary>The viewport used for percentage lengths.</summary>
    private static readonly SvgViewBox Frame = new(0, 0, 100, 100);

    /// <summary>Tells shape elements from other elements.</summary>
    /// <param name="name">The element name.</param>
    /// <param name="expected">Whether it is a shape.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("rect", true)]
    [Arguments("circle", true)]
    [Arguments("ellipse", true)]
    [Arguments("line", true)]
    [Arguments("polygon", true)]
    [Arguments("polyline", true)]
    [Arguments("path", true)]
    [Arguments("g", false)]
    [Arguments("text", false)]
    [Arguments("lint", false)]
    [Arguments("pats", false)]
    [Arguments("rest", false)]
    [Arguments("circlx", false)]
    [Arguments("elliptx", false)]
    [Arguments("polygox", false)]
    [Arguments("polylinx", false)]
    public async Task IsShape_Name_ReportsShapes(string name, bool expected) =>
        await Assert.That(SvgGeometry.IsShape(name)).IsEqualTo(expected);

    /// <summary>Rejects every name that is one character away from a shape name.</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task IsShape_NearMisses_AreRejected(CancellationToken cancellationToken)
    {
        string[] names = ["rect", "circle", "ellipse", "line", "polygon", "polyline", "path"];
        var accepted = 0;
        foreach (var name in names)
        {
            for (var position = 0; position < name.Length; position++)
            {
                var miss = string.Concat(name.AsSpan(0, position), "x", name.AsSpan(position + 1));
                accepted += SvgGeometry.IsShape(miss) ? 1 : 0;
                using var reader = await Open($"<{miss}/>");
                var shape = SvgGeometry.Read(reader, Frame, cancellationToken);
                accepted += shape.Rectangle is not null || shape.Contours is not null ? 1 : 0;
            }
        }

        await Assert.That(accepted).IsEqualTo(0);
    }

    /// <summary>Rejects names of other lengths, including ones that start like a shape name.</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task IsShape_OtherLengths_AreRejected(CancellationToken cancellationToken)
    {
        string[] names =
        [
            "r", "re", "rec", "recta", "c", "ci", "cir", "circ", "circl", "circles", "e", "ellipse2", "l", "li", "lin", "lines",
            "p", "pa", "pat", "paths", "po", "pol", "poly", "polyg", "polygons", "polylines", "g", "svg", "image", "symbol", "clipPath", "linearGradient",
        ];
        var accepted = SvgGeometry.IsShape(string.Empty) ? 1 : 0;
        foreach (var name in names)
        {
            accepted += SvgGeometry.IsShape(name) ? 1 : 0;
            using var reader = await Open($"<{name}/>");
            var shape = SvgGeometry.Read(reader, Frame, cancellationToken);
            accepted += shape.Rectangle is not null || shape.Contours is not null ? 1 : 0;
        }

        await Assert.That(accepted).IsEqualTo(0);
    }

    /// <summary>Reads each element kind and returns an empty shape for the others or for empty geometry.</summary>
    /// <param name="markup">The element markup.</param>
    /// <param name="hasGeometry">Whether the shape has a rectangle or contours.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("<rect width=\"4\" height=\"4\"/>", true)]
    [Arguments("<rect width=\"4\" height=\"4\" rx=\"1\"/>", true)]
    [Arguments("<rect width=\"4\" height=\"4\" ry=\"1\"/>", true)]
    [Arguments("<rect width=\"4\" height=\"4\" rx=\"1\" ry=\"0\"/>", true)]
    [Arguments("<rect width=\"0\" height=\"4\"/>", false)]
    [Arguments("<circle r=\"3\"/>", true)]
    [Arguments("<circle r=\"0\"/>", false)]
    [Arguments("<ellipse rx=\"3\" ry=\"2\"/>", true)]
    [Arguments("<ellipse rx=\"3\" ry=\"0\"/>", false)]
    [Arguments("<line x2=\"3\"/>", true)]
    [Arguments("<polygon points=\"0,0 4,0 4,4\"/>", true)]
    [Arguments("<polyline points=\"0,0 4,0 4,4\"/>", true)]
    [Arguments("<path d=\"M0 0 L4 4\"/>", true)]
    [Arguments("<text/>", false)]
    [Arguments("<lint/>", false)]
    [Arguments("<pats/>", false)]
    [Arguments("<rest/>", false)]
    [Arguments("<circlx/>", false)]
    [Arguments("<elliptx/>", false)]
    [Arguments("<polygox/>", false)]
    [Arguments("<polylinx/>", false)]
    public async Task Read_Element_ReturnsTheShape(string markup, bool hasGeometry, CancellationToken cancellationToken)
    {
        using var reader = await Open(markup);

        var shape = SvgGeometry.Read(reader, Frame, cancellationToken);

        await Assert.That(shape.Rectangle is not null || shape.Contours is { Count: > 0 }).IsEqualTo(hasGeometry);
    }

    /// <summary>Reads the author path length from style or attribute, rejecting bad values.</summary>
    /// <param name="markup">The element markup.</param>
    /// <param name="expected">The expected length, or NaN.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("<path style=\"path-length:none\" pathLength=\"5\"/>", float.NaN)]
    [Arguments("<path style=\"path-length:7\"/>", 7F)]
    [Arguments("<path style=\"path-length:50%\" pathLength=\"5\"/>", 5F)]
    [Arguments("<path pathLength=\"5\"/>", 5F)]
    [Arguments("<path pathLength=\"-5\"/>", float.NaN)]
    [Arguments("<path pathLength=\"x\"/>", float.NaN)]
    [Arguments("<path pathLength=\"1e39\"/>", float.NaN)]
    [Arguments("<path/>", float.NaN)]
    public async Task AuthorPathLength_Declaration_ReadsTheLength(string markup, float expected)
    {
        using var reader = await Open(markup);

        var length = SvgGeometry.AuthorPathLength(reader);

        await Assert.That(float.IsNaN(length) ? float.NaN : length).IsEqualTo(expected);
    }

    /// <summary>Returns an empty box for missing shapes and for extents that cannot be represented.</summary>
    /// <param name="cancellationToken">Cancels the scan.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ObjectBounds_Shapes_ReturnsTheBoxOrNothing(CancellationToken cancellationToken)
    {
        var points = new List<Vector2> { new(float.MinValue, 0), new(float.MaxValue, 1) };
        var huge = new SvgShape([new(points, false)], null);
        var plain = new SvgShape([new([new(1, 0x02), new(0x04, 0x06)], false)], null);
        var rectangle = new SvgShape(null, new(1, 0x02, 0x03, 0x04));
        var tooWide = new SvgShape(null, new(0, 0, float.PositiveInfinity, 1));

        await Assert.That(SvgGeometry.ObjectBounds(default, cancellationToken)).IsEqualTo(default);
        await Assert.That(SvgGeometry.ObjectBounds(huge, cancellationToken)).IsEqualTo(default);
        await Assert.That(SvgGeometry.ObjectBounds(tooWide, cancellationToken)).IsEqualTo(default);
        await Assert.That(SvgGeometry.ObjectBounds(plain, cancellationToken)).IsEqualTo(new(1, 0x02, 0x03, 0x04));
        await Assert.That(SvgGeometry.ObjectBounds(rectangle, cancellationToken)).IsEqualTo(new(1, 0x02, 0x03, 0x04));
    }

    /// <summary>Opens an element for reading.</summary>
    /// <param name="markup">The element markup.</param>
    /// <returns>The reader positioned on the element.</returns>
    private static async Task<XmlReader> Open(string markup)
    {
        var reader = XmlReader.Create(new StringReader(markup), new() { Async = true });
        _ = await reader.MoveToContentAsync();
        return reader;
    }
}
