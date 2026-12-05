namespace Impact.Server.Domain;

// A real resource obligation is admitted but has not completed. The scene
// retains the original action and retries observation on a later tick.
internal sealed class SceneAssetDependencyPendingException()
    : InvalidOperationException("The accepted scene action is waiting for its real asset resource obligation.");
