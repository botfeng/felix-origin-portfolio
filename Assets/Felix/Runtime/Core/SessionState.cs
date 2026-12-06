#nullable enable

using System;

namespace Felix.Core
{

public sealed class SessionState : IDisposable
{
    public event Action<AppFlowState>? StateChanged;

    public bool IsActive { get; private set; }
    public AppFlowState Current { get; private set; }

    public SessionState(AppFlowState initialState)
    {
        if (initialState is not (AppFlowState.MainMenu or AppFlowState.DevelopmentTest))
        {
            throw new ArgumentOutOfRangeException(nameof(initialState));
        }

        Current = initialState;
        IsActive = true;
    }

    public bool EnterDevelopmentTest()
    {
        return TryTransition(AppFlowState.DevelopmentTest);
    }

    public bool ReturnToMainMenu()
    {
        return TryTransition(AppFlowState.MainMenu);
    }

    public bool TryTransition(AppFlowState nextState)
    {
        if (!IsActive || Current == nextState)
        {
            return false;
        }

        bool isValid = Current == AppFlowState.MainMenu && nextState == AppFlowState.DevelopmentTest
            || Current == AppFlowState.DevelopmentTest && nextState == AppFlowState.MainMenu;
        if (!isValid)
        {
            return false;
        }

        Current = nextState;
        StateChanged?.Invoke(nextState);
        return true;
    }

    public void Release()
    {
        if (!IsActive)
        {
            return;
        }

        IsActive = false;
        StateChanged = null;
    }

    public void Dispose()
    {
        Release();
    }
}
}
