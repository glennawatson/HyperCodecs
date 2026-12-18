// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Icc;

/// <summary>Converts packed red-green-blue or grayscale samples to ICC D50 XYZ.</summary>
[DebuggerDisplay("{ChannelCount} input channels")]
public readonly ref struct IccMatrixTransform
{
    /// <summary>The count of samples in one packed red-green-blue pixel.</summary>
    private const int RedGreenBlueChannels = 3;

    /// <summary>The blue sample's offset in a packed red-green-blue pixel.</summary>
    private const int BlueOffset = 2;

    /// <summary>The CIELAB lightness threshold between its linear and cubic portions.</summary>
    private const double LabLinearLightness = 8;

    /// <summary>The denominator for the low-lightness linear segment.</summary>
    private const double LabLinearDenominator = 24_389.0 / 27.0;

    /// <summary>The offset of the cubic lightness response.</summary>
    private const double LabCubicOffset = 16;

    /// <summary>The denominator of the cubic lightness response.</summary>
    private const double LabCubicDenominator = 116;

    /// <summary>The scale from a normalized gray response to L*.</summary>
    private const double LabLightnessScale = 100;

    /// <summary>The device model and colorimetric interpretation.</summary>
    private readonly IccTransformModel _model;

    /// <summary>The red curve and colorant, or the grayscale curve and profile connection space white point.</summary>
    private readonly IccMatrixColumn _first;

    /// <summary>The green curve and colorant in a red-green-blue model.</summary>
    private readonly IccMatrixColumn _green;

    /// <summary>The blue curve and colorant in a red-green-blue model.</summary>
    private readonly IccMatrixColumn _blue;

    /// <summary>The post-conversion XYZ mapping for the chosen rendering intent.</summary>
    private readonly IccProfileConnectionSpaceAdjustment _adjustment;

    /// <summary>Initializes a new instance of the <see cref="IccMatrixTransform"/> struct from validated ICC elements.</summary>
    /// <param name="model">The colorimetric model.</param>
    /// <param name="first">The red or grayscale tone response and colorant.</param>
    /// <param name="green">The green tone response and colorant for red-green-blue.</param>
    /// <param name="blue">The blue tone response and colorant for red-green-blue.</param>
    /// <param name="adjustment">The optional XYZ mapping applied after conversion.</param>
    internal IccMatrixTransform(IccTransformModel model, IccMatrixColumn first, IccMatrixColumn green, IccMatrixColumn blue, scoped in IccProfileConnectionSpaceAdjustment adjustment)
    {
        _model = model;
        _first = first;
        _green = green;
        _blue = blue;
        _adjustment = adjustment;
    }

    /// <summary>Gets the number of input samples per pixel, or zero for an uninitialized transform.</summary>
    public int ChannelCount => _model switch
    {
        IccTransformModel.RedGreenBlue => RedGreenBlueChannels,
        IccTransformModel.Uninitialized => 0,
        _ => 1,
    };

    /// <summary>Gets the first curve and colorant for a validated monochrome or red-green-blue transform.</summary>
    internal IccMatrixColumn FirstColumn => _first;

    /// <summary>Gets the green curve and colorant for a validated red-green-blue transform.</summary>
    internal IccMatrixColumn GreenColumn => _green;

    /// <summary>Gets the blue curve and colorant for a validated red-green-blue transform.</summary>
    internal IccMatrixColumn BlueColumn => _blue;

    /// <summary>Reads a red-green-blue matrix or grayscale tone curve without selecting a rendering intent or using lookup table tags.</summary>
    /// <param name="profile">The profile supplying the matrix and curves.</param>
    /// <param name="cancellationToken">Cancels tag parsing.</param>
    /// <returns>The transform, borrowing any sampled curves from the profile.</returns>
    /// <exception cref="InvalidDataException">A matrix or curve element is malformed.</exception>
    /// <exception cref="NotSupportedException">The profile does not provide a supported matrix or grayscale transform.</exception>
    public static IccMatrixTransform Read(IccProfile profile, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return IccMatrixTags.Read(profile, default, cancellationToken);
    }

    /// <summary>Reads a matrix or grayscale transform for the requested intent without applying black-point compensation.</summary>
    /// <param name="profile">The profile supplying the matrix and curves.</param>
    /// <param name="intent">Absolute colorimetry preserves media white; the other intents use the same D50 matrix or grayscale curve.</param>
    /// <param name="cancellationToken">Cancels tag parsing.</param>
    /// <returns>The transform, borrowing any sampled curves from the profile.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static IccMatrixTransform Read(IccProfile profile, IccLookupIntent intent, CancellationToken cancellationToken) =>
        Read(profile, intent, default, cancellationToken);

    /// <summary>Reads a matrix or grayscale transform with a caller-supplied black-point mapping.</summary>
    /// <param name="profile">The profile supplying the matrix and curves.</param>
    /// <param name="intent">Absolute colorimetry preserves media white; the other intents use the same D50 matrix or grayscale curve.</param>
    /// <param name="compensation">An optional black-point mapping, ignored for absolute colorimetry.</param>
    /// <param name="cancellationToken">Cancels tag parsing.</param>
    /// <returns>The transform, borrowing any sampled curves from the profile.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The intent is not defined.</exception>
    public static IccMatrixTransform Read(IccProfile profile, IccLookupIntent intent, scoped in IccProfileConnectionSpaceAdjustment compensation, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentOutOfRangeException.ThrowIfGreaterThan((uint)intent, (uint)IccLookupIntent.AbsoluteColorimetric);
        var adjustment = IccProfileConnectionSpaceAdjustment.Resolve(profile, intent, compensation, cancellationToken);
        return IccMatrixTags.Read(profile, adjustment, cancellationToken);
    }

    /// <summary>Writes one ICC D50 XYZ value per packed device pixel.</summary>
    /// <param name="source">Packed 8-bit samples in grayscale or red-green-blue order, with no alpha or padding.</param>
    /// <param name="destination">At least one entry per source pixel; it must not overlap the source.</param>
    /// <param name="cancellationToken">Cancels conversion. An output prefix may already be written.</param>
    /// <exception cref="InvalidOperationException">The transform is not initialized.</exception>
    /// <exception cref="ArgumentException">The source contains a partial pixel.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The destination is too short.</exception>
    public void Transform(ReadOnlySpan<byte> source, Span<IccXyz> destination, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var channels = RequireChannels();
        if (source.Length % channels != 0)
        {
            throw new ArgumentException("The source contains a partial ICC device pixel.", nameof(source));
        }

        ArgumentOutOfRangeException.ThrowIfLessThan(destination.Length, source.Length / channels, nameof(destination));

        if (channels == RedGreenBlueChannels)
        {
            if (source.Length >= RedGreenBlueChannels * IccMatrixRows.MinimumPixels)
            {
                IccMatrixRows.TransformRedGreenBlue(this, source, destination, _adjustment, cancellationToken);
            }
            else
            {
                TransformRedGreenBlue(source, destination, cancellationToken);
            }
        }
        else
        {
            TransformGray(source, destination, cancellationToken);
        }
    }

    /// <summary>Converts packed device samples to straight BGRA8 without quantizing the input row.</summary>
    /// <param name="row">The high-bit-first device samples, normalized decode endpoints and straight opacity.</param>
    /// <param name="destination">Four bytes per pixel, with no overlap with the inputs. Extra bytes are unchanged.</param>
    /// <param name="cancellationToken">Cancels conversion. A destination prefix may already be written.</param>
    /// <exception cref="InvalidOperationException">The transform is not initialized.</exception>
    /// <exception cref="ArgumentException">The packed row or output does not match the device layout.</exception>
    public void TransformToBlueGreenRedAlpha(scoped IccPackedRow row, Span<byte> destination, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _ = RequireChannels();
        IccBlueGreenRedAlphaRows.FromMatrix(row, destination, this, _adjustment, cancellationToken);
    }

    /// <summary>Converts a normalized monochrome sample to relative D50 XYZ before intent adjustment.</summary>
    /// <param name="sample">A sample in the range zero through one.</param>
    /// <returns>The tristimulus value on the neutral axis.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal IccXyz EvaluateGray(double sample)
    {
        var response = _first.Curve.Evaluate(sample);
        var luminance = _model == IccTransformModel.GrayLab ? LightnessToLuminance(response) : response;
        var white = _first.Colorant;
        return new(luminance * white.X, luminance, luminance * white.Z);
    }

    /// <summary>Converts normalized neutral L* into luminance relative to the reference white.</summary>
    /// <param name="response">The unit-range lightness returned by the grayscale tone curve.</param>
    /// <returns>The Y component of neutral D50 XYZ.</returns>
    private static double LightnessToLuminance(double response)
    {
        var lightness = response * LabLightnessScale;
        var root = (lightness + LabCubicOffset) / LabCubicDenominator;
        return lightness <= LabLinearLightness ? lightness / LabLinearDenominator : root * root * root;
    }

    /// <summary>Converts packed red-green-blue by multiplying the decoded linear samples by the profile matrix.</summary>
    /// <param name="source">The packed red-green-blue samples.</param>
    /// <param name="destination">One XYZ entry per red-green-blue pixel.</param>
    /// <param name="cancellationToken">Cancels conversion.</param>
    private void TransformRedGreenBlue(ReadOnlySpan<byte> source, Span<IccXyz> destination, CancellationToken cancellationToken)
    {
        IccRedGreenBlueMatrix matrix = new(_first.Colorant, _green.Colorant, _blue.Colorant);
        var pixel = 0;
        for (var offset = 0; offset < source.Length; offset += RedGreenBlueChannels)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var red = _first.Curve.Evaluate(source[offset] / (double)byte.MaxValue);
            var green = _green.Curve.Evaluate(source[offset + 1] / (double)byte.MaxValue);
            var blue = _blue.Curve.Evaluate(source[offset + BlueOffset] / (double)byte.MaxValue);
            destination[pixel] = _adjustment.Apply(matrix.Multiply(red, green, blue));
            pixel++;
        }
    }

    /// <summary>Converts grayscale device samples along the D50 neutral axis.</summary>
    /// <param name="source">The packed grayscale samples.</param>
    /// <param name="destination">One XYZ entry per sample.</param>
    /// <param name="cancellationToken">Cancels conversion.</param>
    private void TransformGray(ReadOnlySpan<byte> source, Span<IccXyz> destination, CancellationToken cancellationToken)
    {
        for (var index = 0; index < source.Length; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            destination[index] = _adjustment.Apply(EvaluateGray(source[index] / (double)byte.MaxValue));
        }
    }

    /// <summary>Checks that the transform was initialized with a supported profile.</summary>
    /// <returns>The device channel count.</returns>
    /// <exception cref="InvalidOperationException">The transform is not initialized.</exception>
    private int RequireChannels() => ChannelCount != 0 ? ChannelCount : throw new InvalidOperationException("The ICC transform is not initialized.");
}
