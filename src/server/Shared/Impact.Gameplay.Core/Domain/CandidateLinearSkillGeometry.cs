namespace Impact.Server.Domain;

// Explicit local candidate: a current shape1 rectangle sweeps forward. The
// first circle/width contact cuts the entire remaining line, not just a circle
// around the primary target. This is not a recovered official ray algorithm.
public static class CandidateLinearSkillGeometry
{
    public static bool TryContact(ScenePoint origin, ScenePoint aim, ScenePoint center,
        float width, float range, float bodyRadius, out float distance)
    {
        distance = 0;
        if (!float.IsFinite(width) || width <= 0 || !float.IsFinite(range) || range <= 0
            || !float.IsFinite(bodyRadius) || bodyRadius < 0
            || !float.IsFinite(origin.X) || !float.IsFinite(origin.Y)
            || !float.IsFinite(aim.X) || !float.IsFinite(aim.Y)
            || !float.IsFinite(center.X) || !float.IsFinite(center.Y)) return false;
        var dx = (double)aim.X - origin.X; var dy = (double)aim.Y - origin.Y;
        var length = Math.Sqrt(dx * dx + dy * dy);
        if (!double.IsFinite(length)) return false;
        var x = (double)center.X - origin.X; var y = (double)center.Y - origin.Y;
        // Match target selection for an exact zero aim vector: only a body
        // covering the origin can contact, at distance zero. Width/range do
        // not supply a direction or become a radial fallback.
        if (length == 0) return x * x + y * y <= (double)bodyRadius * bodyRadius;
        var along = (x * dx + y * dy) / length;
        var gap = Math.Max(0, Math.Abs(x * dy - y * dx) / length - width / 2d);
        if (gap > bodyRadius) return false;
        var reach = Math.Sqrt(Math.Max(0, (double)bodyRadius * bodyRadius - gap * gap));
        if (along + reach < 0 || along - reach > range) return false;
        distance = (float)Math.Max(0, along - reach);
        return float.IsFinite(distance);
    }
}
