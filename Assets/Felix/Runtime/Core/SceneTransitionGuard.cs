namespace Felix.Core
{

public enum SceneLoadState
{
    Idle,
    Loading
}

public sealed class SceneTransitionGuard
{
    public SceneLoadState Current { get; private set; }

    public bool IsLoading => Current == SceneLoadState.Loading;

    public bool TryBeginLoading()
    {
        if (IsLoading)
        {
            return false;
        }

        Current = SceneLoadState.Loading;
        return true;
    }

    public bool CompleteLoading()
    {
        if (!IsLoading)
        {
            return false;
        }

        Current = SceneLoadState.Idle;
        return true;
    }
}
}
