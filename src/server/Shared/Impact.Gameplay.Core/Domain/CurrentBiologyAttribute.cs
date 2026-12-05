namespace Impact.Server.Domain;

// Impact .58 0x14045DB40 and the initialization at 0x14045E7F9 use
// this ordered selection. The alternate template's resource mapping is
// still unknown; callers must supply its code or preserve unknown presence.
public sealed record CurrentBiologyAttributeInputs(ushort? RuntimeOverride,
    bool? HasAlternateTemplate, ushort? AlternateTemplateCode,
    bool? HasBiologyTemplate, ushort? BiologyTemplateCode);

public sealed record CurrentBiologyAttributeResolution(ushort? Code,
    string? Source, string? Gap)
{
    public bool Qualified => Code.HasValue && Gap is null;
}

public static class CurrentBiologyAttributeSelection
{
    public static CurrentBiologyAttributeResolution Resolve(CurrentBiologyAttributeInputs inputs)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        if (inputs.RuntimeOverride is not { } runtime)
            return Unknown("unknown-biology-attribute-override");
        if (runtime != ushort.MaxValue) return Qualify(runtime, "runtime-override");
        if (inputs.HasAlternateTemplate is not { } hasAlternate)
            return Unknown("unknown-alternate-biology-template-presence");
        if (hasAlternate)
            return inputs.AlternateTemplateCode is { } alternate
                ? Qualify(alternate, "alternate-template")
                : Unknown("unknown-alternate-biology-template-attribute");
        if (inputs.HasBiologyTemplate is not { } hasBiology)
            return Unknown("unknown-biology-template-presence");
        if (!hasBiology) return Qualify(0, "no-template");
        return inputs.BiologyTemplateCode is { } biology
            ? Qualify(biology, "biology-template-column27")
            : Unknown("unknown-biology-template-attribute");
    }

    private static CurrentBiologyAttributeResolution Qualify(ushort code, string source) =>
        // 0x1403FB112 bounds the current visual selector to 0..6. Do not
        // reinterpret unsupported codes or the override sentinel as neutral.
        code <= 6 ? new(code, source, null) : new(null, source, "unsupported-biology-attribute-code");

    private static CurrentBiologyAttributeResolution Unknown(string gap) => new(null, null, gap);
}

public sealed record CurrentBiologyTemplateAttribute(uint BiologyClientId,
    ushort NativeCode, bool WasEmpty, string ClientKey, int SourceRow,
    string SourceVersion, string SourceSha256, string ResourceHash);

public sealed record CurrentBiologyTemplateAttributeLookup(CurrentBiologyTemplateAttribute? Definition,
    string? Gap);
