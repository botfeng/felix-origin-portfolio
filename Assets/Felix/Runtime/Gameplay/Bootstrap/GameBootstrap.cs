#nullable enable

using System;
using System.IO;
using Felix.Runtime.Adventure;
using System.Threading.Tasks;
using Felix.Core;
using Felix.Data;
using Felix.Runtime.Presentation;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.SceneManagement;

namespace Felix.Runtime.Gameplay.Bootstrap
{

[DefaultExecutionOrder(-1000)]
public sealed class GameBootstrap : MonoBehaviour
{
    [SerializeField]
    private GameScenesConfig? scenesConfig;
    [SerializeField] private AudioMixer? audioMixer;

    private readonly SceneTransitionGuard transitionGuard = new();
    private bool isPrimary;
    private AdventureTrialConfig? adventureConfig;
    private AdventureSaveStore? adventureSave;

    public bool IsTransitioning => transitionGuard.IsLoading;
    public GameScenesConfig? ScenesConfig => scenesConfig;
    public AdventureTrialConfig? AdventureConfig => adventureConfig != null ? adventureConfig :
        adventureConfig = Resources.Load<AdventureTrialConfig>(AdventureTrialConfig.ResourceName);
    public AdventureSaveStore? AdventureSave => AdventureConfig != null ? adventureSave ??= new AdventureSaveStore(
        ManualSaveDirectory(), AdventureConfig.Rules) : null;

    private static string ManualSaveDirectory()
    {
        // Standalone acceptance runs use a separate slot so Save and Continue never touch a player's campaign.
        var args=Environment.GetCommandLineArgs();
        int flag=Array.IndexOf(args,"-felixVerificationSaves");
        if(flag>=0 && flag+1<args.Length && Path.IsPathRooted(args[flag+1]))
            return Path.Combine(args[flag+1],"manual.1");
        return Path.Combine(Application.persistentDataPath,"FelixOrigin","Saves","manual.1");
    }

    public void SetAdventureSaveDirectory(string directory)
    {
        if (AdventureConfig == null) throw new InvalidOperationException("Adventure configuration is missing.");
        adventureSave = new AdventureSaveStore(directory, AdventureConfig.Rules);
    }

    public void Initialize(GameScenesConfig config)
    {
        if (config == null)
        {
            throw new ArgumentNullException(nameof(config));
        }

        scenesConfig = config;
    }

    private void Awake()
    {
        GameBootstrap[] bootstraps = FindObjectsByType<GameBootstrap>(FindObjectsSortMode.None);
        foreach (GameBootstrap candidate in bootstraps)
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
        if (audioMixer != null) gameObject.AddComponent<FelixAudio>().Initialize(audioMixer);
    }

    private void Start()
    {
        if (isPrimary)
        {
            _ = EnterMainMenuAsync();
        }
    }

    public async Task<bool> EnterMainMenuAsync()
    {
        if (!isPrimary)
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

        if (!transitionGuard.TryBeginLoading())
        {
            return false;
        }

        try
        {
            AsyncOperation operation = SceneManager.LoadSceneAsync(scenesConfig.mainMenuSceneName, LoadSceneMode.Single);
            await operation;
            return true;
        }
        catch (Exception exception)
        {
            Debug.LogException(exception, this);
            return false;
        }
        finally
        {
            transitionGuard.CompleteLoading();
        }
    }
}
}
