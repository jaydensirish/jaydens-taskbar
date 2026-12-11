using System;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Media3D;

namespace JaydensTaskbar.Glass
{
    /// <summary>Compiles the embedded HLSL with d3dcompiler_47.dll (ships with Windows), so no shader build step is needed.</summary>
    static class ShaderCompiler
    {
        [ComImport, Guid("8BA5FB08-5195-40e2-AC58-0D989C3A0102"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface ID3DBlob
        {
            [PreserveSig] IntPtr GetBufferPointer();
            [PreserveSig] IntPtr GetBufferSize();
        }

        [DllImport("d3dcompiler_47.dll")]
        static extern int D3DCompile(byte[] src, IntPtr size, [MarshalAs(UnmanagedType.LPStr)] string name, IntPtr defines, IntPtr include,
            [MarshalAs(UnmanagedType.LPStr)] string entry, [MarshalAs(UnmanagedType.LPStr)] string target, uint flags1, uint flags2,
            out ID3DBlob code, out ID3DBlob errors);

        public static PixelShader Load(string resource, string profile)
        {
            using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(resource);
            using var mem = new MemoryStream();
            stream.CopyTo(mem);
            byte[] src = mem.ToArray();
            int hr = D3DCompile(src, (IntPtr)src.Length, resource, IntPtr.Zero, IntPtr.Zero, "main", profile, 1u << 15, 0, out var code, out var errors);
            if (hr < 0 || code == null)
                throw new InvalidOperationException($"Shader {resource} did not compile: " + (errors != null ? Marshal.PtrToStringAnsi(errors.GetBufferPointer()) : hr.ToString("X8")));
            var bytes = new byte[(int)code.GetBufferSize()];
            Marshal.Copy(code.GetBufferPointer(), bytes, 0, bytes.Length);
            var ps = new PixelShader();
            ps.SetStreamSource(new MemoryStream(bytes));
            ps.Freeze();
            return ps;
        }
    }

    /// <summary>The liquid glass shader (Glass.hlsl). Constants C0..C8 are documented there.</summary>
    public sealed class GlassEffect : ShaderEffect
    {
        static PixelShader shader;
        public static readonly DependencyProperty InputProperty = RegisterPixelShaderSamplerProperty("Input", typeof(GlassEffect), 0, SamplingMode.Bilinear);
        public static readonly DependencyProperty SharpProperty = RegisterPixelShaderSamplerProperty("Sharp", typeof(GlassEffect), 1, SamplingMode.Bilinear);
        static readonly DependencyProperty[] C = new DependencyProperty[9];

        static GlassEffect()
        {
            for (int i = 0; i < C.Length; i++)
                C[i] = DependencyProperty.Register("C" + i, typeof(Point4D), typeof(GlassEffect), new UIPropertyMetadata(new Point4D(), PixelShaderConstantCallback(i)));
        }

        public GlassEffect()
        {
            PixelShader = shader ??= ShaderCompiler.Load("Glass.hlsl", "ps_3_0");
            UpdateShaderValue(InputProperty);
            UpdateShaderValue(SharpProperty);
            foreach (var c in C) UpdateShaderValue(c);
        }

        public Brush Input { get => (Brush)GetValue(InputProperty); set => SetValue(InputProperty, value); }
        public Brush Sharp { get => (Brush)GetValue(SharpProperty); set => SetValue(SharpProperty, value); }

        public void Set(int register, double x, double y, double z, double w) => SetValue(C[register], new Point4D(x, y, z, w));
    }

    /// <summary>Recolors icons to one tint (Mono.hlsl).</summary>
    public sealed class MonoEffect : ShaderEffect
    {
        static PixelShader shader;
        public static readonly DependencyProperty InputProperty = RegisterPixelShaderSamplerProperty("Input", typeof(MonoEffect), 0);
        public static readonly DependencyProperty TintProperty = DependencyProperty.Register("Tint", typeof(Point4D), typeof(MonoEffect),
            new UIPropertyMetadata(new Point4D(1, 1, 1, 1), PixelShaderConstantCallback(0)));

        public MonoEffect()
        {
            PixelShader = shader ??= ShaderCompiler.Load("Mono.hlsl", "ps_2_0");
            UpdateShaderValue(InputProperty);
            UpdateShaderValue(TintProperty);
        }

        public Brush Input { get => (Brush)GetValue(InputProperty); set => SetValue(InputProperty, value); }

        public void SetColor(Color c) => SetValue(TintProperty, new Point4D(c.R / 255.0, c.G / 255.0, c.B / 255.0, 0.92));
    }
}
