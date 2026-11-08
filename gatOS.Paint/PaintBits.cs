namespace gatOS.Paint;

/// <summary>6:6:6 sRGB packing in StateBitFlag bits 13..30.</summary>
public static class PaintBits
{
    /// <summary>The first game-unused bit at the audited KSA baseline.</summary>
    public const int Shift = 13;
    /// <summary>Bits per colour channel.</summary>
    public const int ChannelBits = 6;
    /// <summary>Largest encoded channel value.</summary>
    public const int ChannelMax = 63;

    /// <summary>Encodes a validated colour; all-zero is advanced to one because zero means unpainted.</summary>
    public static int Encode(PaintColor color)
    {
        if (!color.IsValid) throw new ArgumentOutOfRangeException(nameof(color));
        var r = Quantize(color.R);
        var g = Quantize(color.G);
        var b = Quantize(color.B);
        var packed = (r << 12) | (g << 6) | b;
        if (packed == 0) packed = 1;
        return unchecked((int)(packed << Shift));
    }

    /// <summary>Decodes the effective quantized sRGB colour.</summary>
    public static PaintColor Decode(int bits)
    {
        var packed = (unchecked((uint)bits) >> Shift) & 0x3FFFFu;
        return new PaintColor(
            ((packed >> 12) & ChannelMax) / (double)ChannelMax,
            ((packed >> 6) & ChannelMax) / (double)ChannelMax,
            (packed & ChannelMax) / (double)ChannelMax);
    }

    private static uint Quantize(double value)
        => (uint)Math.Clamp((int)Math.Round(value * ChannelMax), 0, ChannelMax);
}
