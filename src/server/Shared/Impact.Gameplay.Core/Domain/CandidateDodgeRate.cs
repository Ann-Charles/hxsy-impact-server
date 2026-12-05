namespace Impact.Server.Domain;

// V15 CalculateDodgeRate985860 candidate, fed only by current compiled
// dodge/2095/2086 sources. A higher cap requires excess rating; it is not
// an unconditional increase in dodge chance.
internal static class CandidateDodgeRate
{
    public static float Resolve(int rating, float demand, float rateExtra, float capExtra, float divisorTenths)
    {
        if (demand <= 0 || !float.IsFinite(demand) || !float.IsFinite(rateExtra)
            || !float.IsFinite(capExtra) || capExtra < 0 || !float.IsFinite(divisorTenths)
            || capExtra != 0 && divisorTenths <= 0)
            throw new InvalidDataException("dodge-overflow-inputs-unqualified");
        float rate = Math.Clamp(rating / demand, 0f, 95f);
        if (capExtra != 0)
            rate += Math.Clamp((rating - demand * 95f) / (divisorTenths / 10f * demand), 0f, capExtra);
        return Math.Clamp(rate + Math.Clamp(rateExtra, -50f, 9999f), 0f, 95f + capExtra);
    }
}
