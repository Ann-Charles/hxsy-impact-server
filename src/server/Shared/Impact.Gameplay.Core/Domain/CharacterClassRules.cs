namespace Impact.Server.Domain;

public static class CharacterClassRules
{
    public static bool IsClassMask(uint mask) => mask is > 0 and <= 0x100000 && (mask & (mask - 1)) == 0;

    public static void ValidateSecondary(uint primary, uint secondary)
    {
        if (!IsClassMask(primary) || secondary != 0 && (!IsClassMask(secondary) || secondary == primary))
            throw new InvalidDataException($"Invalid primary/secondary class masks: {primary}/{secondary}.");
    }
}
