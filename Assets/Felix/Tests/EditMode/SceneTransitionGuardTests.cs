using Felix.Core;
using NUnit.Framework;

namespace Felix.Tests.EditMode
{

public class SceneTransitionGuardTests
{
    [Test]
    public void PreventsReentryUntilLoadingCompletes()
    {
        SceneTransitionGuard guard = new();

        Assert.IsFalse(guard.IsLoading);
        Assert.IsTrue(guard.TryBeginLoading());
        Assert.IsFalse(guard.TryBeginLoading());
        Assert.IsTrue(guard.CompleteLoading());
        Assert.IsFalse(guard.CompleteLoading());
        Assert.IsTrue(guard.TryBeginLoading());
    }
}
}
