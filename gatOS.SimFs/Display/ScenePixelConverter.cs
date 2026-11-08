using System.Buffers.Binary;

namespace gatOS.SimFs.Display;

/// <summary>Converts supported linear scene images to the display surface's BGRA8 format.</summary>
public static class ScenePixelConverter
{
    /// <summary>Scene image encodings supported by the CPU fallback.</summary>
    public enum Format
    {
        /// <summary>Unsigned packed 11-bit red, 11-bit green and 10-bit blue.</summary>
        PackedB10G11R11Ufloat,
        /// <summary>Four 16-bit floating-point channels in RGBA order.</summary>
        Rgba16Sfloat,
    }

    /// <summary>Bytes per source pixel.</summary>
    public static int BytesPerPixel(Format format) => format switch
    {
        Format.PackedB10G11R11Ufloat => 4,
        Format.Rgba16Sfloat => 8,
        _ => throw new ArgumentOutOfRangeException(nameof(format)),
    };

    /// <summary>Nearest-neighbor resampling with HDR clamp to opaque BGRA8.</summary>
    public static void Convert(ReadOnlySpan<byte> source, int srcW, int srcH, Span<byte> destination,
        int dstW, int dstH, Format format)
    {
        int bpp = BytesPerPixel(format);
        if (srcW <= 0 || srcH <= 0 || dstW <= 0 || dstH <= 0
            || source.Length < (long)srcW * srcH * bpp || destination.Length < (long)dstW * dstH * 4)
            throw new ArgumentException("Invalid scene image dimensions or buffer length.");
        for (int y = 0; y < dstH; y++)
        for (int x = 0; x < dstW; x++)
        {
            int offset = ((int)((long)y * srcH / dstH) * srcW + (int)((long)x * srcW / dstW)) * bpp;
            float r, g, b;
            if (format == Format.PackedB10G11R11Ufloat)
            {
                uint word = BinaryPrimitives.ReadUInt32LittleEndian(source.Slice(offset, 4));
                r = DecodeUfloat(word & 0x7ff, 6);
                g = DecodeUfloat((word >> 11) & 0x7ff, 6);
                b = DecodeUfloat((word >> 22) & 0x3ff, 5);
            }
            else
            {
                r = (float)BitConverter.UInt16BitsToHalf(BinaryPrimitives.ReadUInt16LittleEndian(source.Slice(offset, 2)));
                g = (float)BitConverter.UInt16BitsToHalf(BinaryPrimitives.ReadUInt16LittleEndian(source.Slice(offset + 2, 2)));
                b = (float)BitConverter.UInt16BitsToHalf(BinaryPrimitives.ReadUInt16LittleEndian(source.Slice(offset + 4, 2)));
            }
            int o = (y * dstW + x) * 4;
            destination[o] = ToByte(b);
            destination[o + 1] = ToByte(g);
            destination[o + 2] = ToByte(r);
            destination[o + 3] = 255;
        }
    }

    private static float DecodeUfloat(uint bits, int mantissaBits)
    {
        uint mantissa = bits & ((1u << mantissaBits) - 1);
        uint exponent = bits >> mantissaBits;
        if (exponent == 31) return mantissa == 0 ? float.PositiveInfinity : float.NaN;
        if (exponent == 0) return MathF.ScaleB(mantissa, -14 - mantissaBits);
        return MathF.ScaleB(1f + mantissa / (float)(1 << mantissaBits), (int)exponent - 15);
    }

    private static byte ToByte(float value)
        => float.IsNaN(value) ? (byte)0 : (byte)(Math.Clamp(value, 0f, 1f) * 255f + 0.5f);
}
