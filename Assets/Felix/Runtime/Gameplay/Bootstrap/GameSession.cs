#nullable enable

using System;
using System.Threading.Tasks;
using Felix.Core;
using Felix.Core.Adventure;
using Felix.Runtime.Adventure;
using Felix.Data;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Felix.Runtime.Gameplay.Bootstrap
{

public sealed class GameSession : MonoBehaviour, IDisposable
{
    [SerializeField]
    private GameScenesConfig? scenesConfig;

    private SessionState? state;
    private readonly SceneTransitionGuard transitionGuard = new();
    private bool disposed;
    private bool isPrimary;

    public event Action<AppFlowState>? FlowStateChanged;

    public bool IsActive => isPrimary && state is { IsActive: true } && !disposed;
    public AppFlowState FlowState => state?.Current ?? AppFlowState.MainMenu;
    public bool IsTransitioning => transitionGuard.IsLoading;
    public TrialCharacter? Adventure { get; private set; }
    public bool IsCampaign { get; private set; }
    public AdventureTrialConfig? AdventureConfig { get; private set; }
    public AdventureSaveStore? AdventureSave { get; private set; }

    private void Awake()
    {
        GameSession[] sessions = FindObjectsByType<GameSession>(FindObjectsSortMode.None);
        foreach (GameSession candidate in sessions)
        {
            if (candidate != this && candidate.GetInstanceID() < GetInstanceID())
            {
                isPrimary = false;
                Destroy(gameObject);
                return;
            }
        }

        isPrimary = true;
        DontDestroyOnLoad(gameObject);
        state = new SessionState(AppFlowState.MainMenu);
        state.StateChanged += HandleStateChanged;
    }

    public void Initialize(GameScenesConfig config)
    {
        if (disposed || !IsActive)
        {
            throw new InvalidOperationException("Cannot initialize a released game session.");
        }

        scenesConfig = config ? config : throw new ArgumentNullException(nameof(config));
    }

    public Task<bool> StartNewGameAsync() => EnterGameplayAsync(null, null, null, false);

    public Task<bool> StartAdventureAsync(TrialCharacter character, AdventureTrialConfig config, AdventureSaveStore save, bool campaign = false) =>
        campaign && AdventureTrial.NeedsCreationBeforeEntry(character)
            ? Task.FromResult(false)
            : EnterGameplayAsync(character, config, save, campaign);

    private async Task<bool> EnterGameplayAsync(TrialCharacter? character, AdventureTrialConfig? config, AdventureSaveStore? save, bool campaign)
    {
        if (disposed || !IsActive || state is not { IsActive: true })
        {
            return false;
        }

        if (scenesConfig == null)
        {
            Debug.LogError("Game scene configuration is missing.", this);
            return false;
        }

        if (!scenesConfig.Validate(out string error))
        {
            Debug.LogError($"Game scene configuration is invalid: {error}", this);
            return false;
        }

        if (!state.EnterDevelopmentTest())
        {
            return false;
        }

        if (!transitionGuard.TryBeginLoading())
        {
            state.ReturnToMainMenu();
            return false;
        }

        Adventure = character;
        IsCampaign = campaign;
        AdventureConfig = config;
        AdventureSave = save;
        try
        {
            AsyncOperation operation = SceneManager.LoadSceneAsync(scenesConfig.developmentTestSceneName, LoadSceneMode.Single);
            await operation;
            return !disposed && state is { IsActive: true };
        }
        catch (Exception exception)
        {
            Debug.LogException(exception, this);
            Adventure = null;
            IsCampaign = false;
            AdventureConfig = null;
            AdventureSave = null;
            state.ReturnToMainMenu();
            return false;
        }
        finally
        {
            transitionGuard.CompleteLoading();
        }
    }

    public async Task<bool> ReturnToMainMenuAsync()
    {
        if (disposed || !IsActive || state is not { IsActive: true })
        {
            return false;
        }

        if (scenesConfig == null)
        {
            Debug.LogError("Game scene configuration is missing.", this);
            return false;
        }

        if (!scenesConfig.Validate(out string error))
        {
            Debug.LogError($"Game scene configuration is invalid: {error}", this);
            return false;
        }

        if (!state.ReturnToMainMenu())
        {
            return false;
        }

        if (!transitionGuard.TryBeginLoading())
        {
            state.EnterDevelopmentTest();
            return false;
        }

        try
        {
            AsyncOperation operation = SceneManager.LoadSceneAsync(scenesConfig.mainMenuSceneName, LoadSceneMode.Single);
            await operation;
            if (disposed)
            {
                return false;
            }

            Dispose();
            Destroy(gameObject);
            return true;
        }
        catch (Exception exception)
        {
            Debug.LogException(exception, this);
            state.EnterDevelopmentTest();
            return false;
        }
        finally
        {
            transitionGuard.CompleteLoading();
        }
    }

    public void Dispose()
    {
        if (disposed)
        {
            return;
        }

        disposed = true;
        if (state != null)
        {
            state.StateChanged -= HandleStateChanged;
            state.Release();
        }

        FlowStateChanged = null;
    }

    private void OnDestroy()
    {
        Dispose();
    }

    private void HandleStateChanged(AppFlowState flowState)
    {
        FlowStateChanged?.Invoke(flowState);
    }
}
}
