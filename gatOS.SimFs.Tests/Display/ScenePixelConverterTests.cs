using System.Buffers.Binary;
using gatOS.SimFs.Display;

namespace gatOS.SimFs.Tests.Display;

public sealed class ScenePixelConverterTests
{
    [Test]
    public void PackedFloat_ConvertsChannelsAndNearestNeighbor()
    {
        // R=1, G=0.5, B=0.25; second pixel R=2, G=+inf, B=NaN.
        uint first = 0x3c0u | (0x380u << 11) | (0x1a0u << 22);
        uint second = 0x400u | (0x7c0u << 11) | (0x3e1u << 22);
        byte[] source = new byte[8];
        BinaryPrimitives.WriteUInt32LittleEndian(source, first);
        BinaryPrimitives.WriteUInt32LittleEndian(source.AsSpan(4), second);
        byte[] result = new byte[8];
        ScenePixelConverter.Convert(source, 2, 1, result, 2, 1, ScenePixelConverter.Format.PackedB10G11R11Ufloat);
        Assert.That(result, Is.EqualTo(new byte[] { 64, 128, 255, 255, 0, 255, 255, 255 }));
        byte[] reduced = new byte[4];
        ScenePixelConverter.Convert(source, 2, 1, reduced, 1, 1, ScenePixelConverter.Format.PackedB10G11R11Ufloat);
        Assert.That(reduced, Is.EqualTo(new byte[] { 64, 128, 255, 255 }));
    }

    [Test]
    public void HalfFloat_ConvertsAndRejectsShortBuffersAndUnknownFormats()
    {
        byte[] rgba = new byte[8];
        BinaryPrimitives.WriteUInt16LittleEndian(rgba, BitConverter.HalfToUInt16Bits((Half)0.5f));
        BinaryPrimitives.WriteUInt16LittleEndian(rgba.AsSpan(2), BitConverter.HalfToUInt16Bits((Half)1f));
        BinaryPrimitives.WriteUInt16LittleEndian(rgba.AsSpan(4), BitConverter.HalfToUInt16Bits((Half)0.25f));
        byte[] result = new byte[4];
        ScenePixelConverter.Convert(rgba, 1, 1, result, 1, 1, ScenePixelConverter.Format.Rgba16Sfloat);
        Assert.That(result, Is.EqualTo(new byte[] { 64, 255, 128, 255 }));
        Assert.Throws<ArgumentException>(() => ScenePixelConverter.Convert(new byte[3], 1, 1, result, 1, 1, ScenePixelConverter.Format.PackedB10G11R11Ufloat));
        Assert.Throws<ArgumentOutOfRangeException>(() => ScenePixelConverter.BytesPerPixel((ScenePixelConverter.Format)99));
    }
}
