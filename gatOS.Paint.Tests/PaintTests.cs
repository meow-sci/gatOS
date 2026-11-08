namespace gatOS.Paint.Tests;

public sealed class PaintTests
{
    [Test]
    public void Bits_RoundTripAndReserveZero()
    {
        Assert.That(PaintBits.Encode(new PaintColor(0, 0, 0)), Is.Not.Zero);
        var effective = PaintBits.Decode(PaintBits.Encode(new PaintColor(1, 0.5, 0)));
        Assert.Multiple(() =>
        {
            Assert.That(effective.R, Is.EqualTo(1));
            Assert.That(effective.G, Is.EqualTo(32d / 63).Within(1e-12));
            Assert.That(effective.B, Is.Zero);
        });
    }

    [Test]
    public void Bits_KeepStockFlagsAndTopBitSeparate()
    {
        const int stockMask = (1 << 13) - 1;
        var colors = new[] { new PaintColor(0, 0, 0), new PaintColor(1, 1, 1),
            new PaintColor(1, 0, 0), new PaintColor(0, 1, 0), new PaintColor(0, 0, 1) };
        foreach (var color in colors)
        {
            var paint = PaintBits.Encode(color);
            Assert.That(paint & stockMask, Is.Zero);
            Assert.That(paint, Is.GreaterThan(0)); // bit 31 remains unused
            Assert.That(PaintBits.Decode(paint | stockMask | int.MinValue), Is.EqualTo(PaintBits.Decode(paint)));
        }
        Assert.That(PaintBits.Decode(stockMask | int.MinValue), Is.EqualTo(new PaintColor(0, 0, 0)));
        Assert.That(PaintBits.Encode(new PaintColor(0, 0, 0)), Is.EqualTo(1 << 13));
    }

    [Test]
    public void ShaderTransform_DecodesSixBitChannelsAndKeepsOriginalMarker()
    {
        const string source = "layout(location=4) in flat uint inStateFlags;\nvec3 sampledColor = vec3(1);\n";
        Assert.That(PaintShaderTransform.TryInject(source, PaintBlendMode.Replace, out var result, out _), Is.True);
        Assert.That(result, Does.Contain("(inStateFlags >> 13u) & 0x3FFFFu"));
        Assert.That(result, Does.Contain("(gatosPaintPacked >> 12u) & 0x3Fu"));
        Assert.That(result, Does.Contain("(gatosPaintPacked >> 6u) & 0x3Fu"));
        Assert.That(result, Does.Contain("1.0 / 63.0"));
        const string previousMarker = "// --- gatOS paint: state bits 11..31 ---";
        Assert.That(PaintShaderTransform.TryInject(previousMarker, PaintBlendMode.Replace, out var unchanged, out _), Is.True);
        Assert.That(unchanged, Is.EqualTo(previousMarker));
    }

    [TestCase(PaintBlendMode.Multiply, "sampledColor *= gatosPaint")]
    [TestCase(PaintBlendMode.Tint, "dot(sampledColor")]
    [TestCase(PaintBlendMode.Replace, "sampledColor = gatosPaint")]
    public void ShaderTransform_InjectsSelectedBlend(PaintBlendMode mode, string expected)
    {
        const string source = "layout(location=4) in flat uint inStateFlags;\nvoid f(){\n vec3 sampledColor = vec3(1);\n}\n";
        Assert.That(PaintShaderTransform.TryInject(source, mode, out var transformed, out var error), Is.True, error);
        Assert.That(transformed, Does.Contain(expected));
        Assert.That(PaintShaderTransform.TryInject(transformed, mode, out var second, out error), Is.True, error);
        Assert.That(second, Is.EqualTo(transformed));
    }

    [Test]
    public void Store_UsesApprovedPartPrecedence()
    {
        var store = new PaintStore();
        store.SetGlobalPart(true, new(0.1, 0.1, 0.1));
        store.SetTemplate("tank", true, new(0.2, 0.2, 0.2));
        store.SetVessel("Hunter", true, new(0.3, 0.3, 0.3));
        store.SetPart("Hunter", 42, true, new(0.4, 0.4, 0.4));
        Assert.That(store.ResolvePart("Hunter", 42, "tank")!.Color.R, Is.EqualTo(0.4));
        store.SetPart("Hunter", 42, false);
        Assert.That(store.ResolvePart("Hunter", 42, "tank")!.Color.R, Is.EqualTo(0.3));
        store.SetVessel("Hunter", false);
        Assert.That(store.ResolvePart("Hunter", 42, "tank")!.Color.R, Is.EqualTo(0.2));
    }

    [Test]
    public void Store_UsesApprovedKittenPrecedence()
    {
        var store = new PaintStore();
        store.SetSharedKitten(true, new(0.1, 0.1, 0.1));
        store.SetSharedMaterial("fur", true, new(0.2, 0.2, 0.2));
        store.SetKitten("Polaris", true, new(0.3, 0.3, 0.3));
        store.SetKittenMaterial("Polaris", "fur", true, new(0.4, 0.4, 0.4));
        Assert.That(store.ResolveKitten("Polaris", "fur")!.Color.R, Is.EqualTo(0.4));
        store.SetKittenMaterial("Polaris", "fur", false);
        Assert.That(store.ResolveKitten("Polaris", "fur")!.Color.R, Is.EqualTo(0.3));
    }
}
