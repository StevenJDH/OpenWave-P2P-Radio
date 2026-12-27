/*
 * This file is part of OpenWave P2P Radio <https://github.com/StevenJDH/OpenWave-P2P-Radio>.
 * Copyright (C) 2026-2027 Steven Jenkins De Haro.
 *
 * OpenWave P2P Radio is free software: you can redistribute it and/or modify
 * it under the terms of the GNU General Public License as published by
 * the Free Software Foundation, either version 3 of the License, or
 * (at your option) any later version.
 *
 * OpenWave P2P Radio is distributed in the hope that it will be useful,
 * but WITHOUT ANY WARRANTY; without even the implied warranty of
 * MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
 * GNU General Public License for more details.
 *
 * You should have received a copy of the GNU General Public License
 * along with OpenWave P2P Radio.  If not, see <http://www.gnu.org/licenses/>.
 */

using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using Avalonia;
using Avalonia.Media;
using Avalonia.Platform;

namespace OpenWave.Desktop.Infrastructure;

/// <summary>
/// Renders the project's bundled SVG sharing assets with Avalonia's native vector primitives.
/// Only the SVG features used by these assets are supported: groups, paths, rounded rectangles,
/// circles, solid colors and translate/scale transforms. This is not a general SVG renderer.
/// </summary>
internal static partial class StationSharePreviewImage
{
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    private readonly record struct Paint(string Fill, string Stroke, double Width,
        PenLineCap Cap, PenLineJoin Join);

    [GeneratedRegex(@"[,\s]+", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex NumberSeparatorRegex();

    [GeneratedRegex(@"(translate|scale)\(([^)]*)\)", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex TransformRegex();

    public static DrawingImage Load(string fileName)
    {
        // These are bundled, project-controlled assets, not user-supplied SVG documents.
        using var stream = AssetLoader.Open(new Uri($"avares://openwave-p2p-radio/Assets/{fileName}"));
        using var reader = XmlReader.Create(stream, new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null
        });
        var root = XDocument.Load(reader).Root ??
            throw new InvalidDataException($"Missing root element in {fileName}.");

        if (root.Name.LocalName != "svg")
        {
            throw new InvalidDataException($"Unexpected SVG root in {fileName}.");
        }

        var width = Number(root, "width");
        var height = Number(root, "height");

        return new DrawingImage
        {
            Drawing = Group(root, new Paint("#000000", "none", 1,
                PenLineCap.Flat, PenLineJoin.Miter)),
            // The standalone tower SVG uses a cropped, offset viewBox (12 10 76 80).
            // Its pixel dimensions (56 x 56) are not the source-coordinate bounds.
            Viewbox = Attribute(root, "viewBox") is { } viewBox
                ? ParseViewBox(viewBox) : new Rect(0, 0, width, height)
        };
    }

    private static Rect ParseViewBox(string value)
    {
        var parts = NumberSeparatorRegex().Split(value.Trim());

        if (parts.Length != 4)
        {
            throw new InvalidDataException($"Invalid sharing SVG viewBox: {value}.");
        }

        var x = double.Parse(parts[0], Invariant);
        var y = double.Parse(parts[1], Invariant);
        var width = double.Parse(parts[2], Invariant);
        var height = double.Parse(parts[3], Invariant);

        if (!double.IsFinite(x) || !double.IsFinite(y) ||
            !double.IsFinite(width) || !double.IsFinite(height) || width <= 0 || height <= 0)
        {
            throw new InvalidDataException($"Invalid sharing SVG viewBox: {value}.");
        }

        return new Rect(x, y, width, height);
    }

    private static DrawingGroup Group(XElement element, Paint inherited)
    {
        var paint = ApplyPaint(element, inherited);
        var group = new DrawingGroup();

        if (Attribute(element, "transform") is { } transform)
        {
            group.Transform = SvgTransform(transform);
        }

        if (Attribute(element, "clip-path") is { } clip)
        {
            if (!clip.StartsWith("url(#", StringComparison.Ordinal) ||
                !clip.EndsWith(')'))
            {
                throw new InvalidDataException($"Unsupported sharing SVG clip path: {clip}.");
            }

            string id = clip[5..^1];
            var shape = element.Document?.Root?.Descendants()
                .SingleOrDefault(item => item.Name.LocalName == "clipPath" &&
                    Attribute(item, "id") == id)?.Elements().SingleOrDefault();

            if (shape is null || shape.Name.LocalName != "rect")
            {
                throw new InvalidDataException($"Unsupported sharing SVG clip path: {clip}.");
            }

            group.ClipGeometry = new RectangleGeometry(new Rect(Number(shape, "x"), Number(shape, "y"),
                Number(shape, "width"), Number(shape, "height")), Number(shape, "rx"), Number(shape, "rx"));
        }

        foreach (var child in element.Elements())
        {
            if (child.Name.LocalName is "title" or "defs")
            {
                continue;
            }

            group.Children.Add(Element(child, paint));
        }

        return group;
    }

    private static Drawing Element(XElement element, Paint inherited)
    {
        if (element.Name.LocalName == "g")
        {
            return Group(element, inherited);
        }

        var paint = ApplyPaint(element, inherited);

        Geometry geometry = element.Name.LocalName switch
        {
            "path" => StreamGeometry.Parse(Attribute(element, "d") ??
                throw new InvalidDataException("SVG path is missing its geometry.")),
            "rect" => new RectangleGeometry(new Rect(Number(element, "x"), Number(element, "y"),
                Number(element, "width"), Number(element, "height")),
                Number(element, "rx"), Number(element, "rx")),
            "circle" => new EllipseGeometry
            {
                Center = new Point(Number(element, "cx"), Number(element, "cy")),
                RadiusX = Number(element, "r"),
                RadiusY = Number(element, "r")
            },
            _ => throw new InvalidDataException($"Unsupported sharing SVG element: {element.Name.LocalName}.")
        };
        var drawing = new GeometryDrawing { Geometry = geometry };

        if (!string.Equals(paint.Fill, "none", StringComparison.OrdinalIgnoreCase))
        {
            drawing.Brush = new SolidColorBrush(Color.Parse(paint.Fill));
        }

        if (!string.Equals(paint.Stroke, "none", StringComparison.OrdinalIgnoreCase))
        {
            var brush = new SolidColorBrush(Color.Parse(paint.Stroke));

            if (Attribute(element, "stroke-opacity") is { } strokeOpacity)
            {
                var opacity = double.Parse(strokeOpacity, Invariant);

                if (!double.IsFinite(opacity) || opacity is < 0 or > 1)
                {
                    throw new InvalidDataException($"Invalid sharing SVG stroke opacity: {strokeOpacity}.");
                }

                brush.Opacity = opacity;
            }

            drawing.Pen = new Pen
            {
                Brush = brush,
                Thickness = paint.Width,
                LineCap = paint.Cap,
                LineJoin = paint.Join
            };
        }

        if (Attribute(element, "transform") is not { } transform)
        {
            return drawing;
        }

        var group = new DrawingGroup { Transform = SvgTransform(transform) };

        group.Children.Add(drawing);

        return group;
    }

    private static Paint ApplyPaint(XElement element, Paint paint)
    {
        var cap = Attribute(element, "stroke-linecap") switch
        {
            "round" => PenLineCap.Round,
            "square" => PenLineCap.Square,
            _ => paint.Cap
        };
        var join = Attribute(element, "stroke-linejoin") switch
        {
            "round" => PenLineJoin.Round,
            "bevel" => PenLineJoin.Bevel,
            _ => paint.Join
        };

        return paint with
        {
            Fill = Attribute(element, "fill") ?? paint.Fill,
            Stroke = Attribute(element, "stroke") ?? paint.Stroke,
            Width = Attribute(element, "stroke-width") is { } width
                ? double.Parse(width, Invariant) : paint.Width,
            Cap = cap,
            Join = join
        };
    }

    private static MatrixTransform SvgTransform(string value)
    {
        // Our SVG assets use only translate(x,y) and scale(x,y), in that order.
        // SVG applies transformations from right to left, so retain the translation
        // when applying the scale to the geometry.
        var commands = TransformRegex().Matches(value);

        if (commands.Count == 0)
        {
            throw new InvalidDataException($"Unsupported sharing SVG transform: {value}.");
        }

        double scaleX = 1, scaleY = 1, x = 0, y = 0;

        foreach (var groups in commands.Select(command => command.Groups))
        {
            var args = NumberSeparatorRegex().Split(groups[2].Value.Trim())
                .Select(arg => double.Parse(arg, Invariant)).ToArray();

            if (args.Length is < 1 or > 2)
            {
                throw new InvalidDataException($"Invalid sharing SVG transform: {value}.");
            }

            if (groups[1].Value == "translate")
            {
                x += scaleX * args[0];

                if (args.Length == 2)
                {
                    y += scaleY * args[1];
                }
            }
            else
            {
                scaleX *= args[0];
                scaleY *= args[^1];
            }
        }

        return new MatrixTransform(new Matrix(scaleX, 0, 0, scaleY, x, y));
    }

    private static string? Attribute(XElement element, string name) => (string?)element.Attribute(name);

    private static double Number(XElement element, string attribute) => Attribute(element, attribute) is { } value
            ? double.Parse(value, Invariant) : 0;
}
