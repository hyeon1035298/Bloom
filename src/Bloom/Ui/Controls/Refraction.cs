using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Media3D;

namespace Bloom.Ui;

/// A single filter on the lifted block only. The shared program has no dependency on the
/// Windows SDK at runtime. Shader model 2 also works on WPF's software renderer.
internal sealed class Refraction : ShaderEffect
{
    private static readonly DependencyProperty Plate = RegisterPixelShaderSamplerProperty("Plate", typeof(Refraction), 0, SamplingMode.Bilinear);
    private static readonly DependencyProperty Home = RegisterPixelShaderSamplerProperty("Home", typeof(Refraction), 1, SamplingMode.Bilinear);
    private static readonly DependencyProperty Box = DependencyProperty.Register("Box", typeof(Point4D), typeof(Refraction),
        new PropertyMetadata(default(Point4D), PixelShaderConstantCallback(0)));
    private static readonly DependencyProperty Curve = DependencyProperty.Register("Curve", typeof(Point4D), typeof(Refraction),
        new PropertyMetadata(default(Point4D), PixelShaderConstantCallback(1)));
    private static readonly PixelShader Program = Load();

    private static PixelShader Load()
    {
        using var bytes = typeof(Refraction).Assembly.GetManifestResourceStream("Bloom.Bend.ps");
        var program = new PixelShader();
        program.SetStreamSource(bytes!);
        program.Freeze();
        return program;
    }

    public Refraction()
    {
        PixelShader = Program;
        UpdateShaderValue(Plate);
        UpdateShaderValue(Home);
        UpdateShaderValue(Box);
        UpdateShaderValue(Curve);
    }

    public void Place(VisualBrush source, Size size, CornerRadius corners)
    {
        SetValue(Home, source);
        SetValue(Box, new Point4D(size.Width, size.Height, 1 / size.Width, 1 / size.Height));
        SetValue(Curve, new Point4D(corners.TopLeft, corners.TopRight, corners.BottomRight, corners.BottomLeft));
    }
}
