using System.Text;

namespace gatOS.Paint;

/// <summary>Pure transformation of KSA's part fragment shader source.</summary>
public static class PaintShaderTransform
{
    // Keep the original marker so an already-injected shader is never injected a second time.
    private const string Marker = "// --- gatOS paint: state bits 11..31 ---";

    /// <summary>Injects the paint block immediately after the sampledColor declaration.</summary>
    public static bool TryInject(string source, PaintBlendMode mode, out string transformed, out string? error)
    {
        transformed = source;
        error = null;
        if (source.Contains(Marker, StringComparison.Ordinal)) return true;
        var normalized = source.Replace("\r\n", "\n", StringComparison.Ordinal);
        if (!normalized.Contains("inStateFlags", StringComparison.Ordinal))
        {
            error = "inStateFlags varying was not found";
            return false;
        }

        var lines = normalized.Split('\n');
        var anchor = -1;
        for (var i = 0; i < lines.Length; i++)
        {
            var trimmed = lines[i].Trim();
            if (trimmed.StartsWith("vec3 sampledColor", StringComparison.Ordinal)
                && trimmed.EndsWith(';'))
            {
                anchor = i;
                break;
            }
        }
        if (anchor < 0)
        {
            error = "vec3 sampledColor albedo anchor was not found";
            return false;
        }

        var apply = mode switch
        {
            PaintBlendMode.Tint =>
                "            sampledColor = gatosPaint * (dot(sampledColor, vec3(0.2126, 0.7152, 0.0722)) * 2.0);",
            PaintBlendMode.Replace => "            sampledColor = gatosPaint;",
            _ => "            sampledColor *= gatosPaint;",
        };
        var snippet = $$"""

    {{Marker}}
    {
        uint gatosPaintPacked = (inStateFlags >> {{PaintBits.Shift}}u) & 0x3FFFFu;
        if (gatosPaintPacked != 0u)
        {
            vec3 gatosPaint = gammaToLinear(vec3(
                float((gatosPaintPacked >> 12u) & 0x3Fu),
                float((gatosPaintPacked >> 6u) & 0x3Fu),
                float( gatosPaintPacked        & 0x3Fu)) * (1.0 / 63.0));
{{apply}}
        }
    }
""";

        var builder = new StringBuilder(normalized.Length + snippet.Length + 1);
        for (var i = 0; i < lines.Length; i++)
        {
            builder.Append(lines[i]).Append('\n');
            if (i == anchor) builder.Append(snippet);
        }
        transformed = builder.ToString();
        return true;
    }
}
