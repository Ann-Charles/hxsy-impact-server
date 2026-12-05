namespace Impact.Server.Domain;

// Shared XY metric for authoritative range checks and candidate route traversal.
public static class LocalScenePatrolPosition
{
    internal static double DistanceSquared(ScenePoint left, ScenePoint right) =>
        ((double)left.X - right.X) * ((double)left.X - right.X)
        + ((double)left.Y - right.Y) * ((double)left.Y - right.Y);

}
