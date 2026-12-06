#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Felix.Core.Adventure;
using Felix.Data;
using Felix.Runtime.UI;
using Felix.Runtime.Combat;
using Felix.Runtime.Presentation;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using L = Felix.Runtime.UI.GameLanguage;

namespace Felix.Runtime.Adventure
{
    public sealed partial class AdventureTrial
    {
        private Transform worldCanvas = null!;
        private AdventureClassPicker? classPicker;
        private GameObject? loading;
        private TMP_Text? loadingText;
        private UnityEngine.UI.RawImage? loadingArt;
        private UnityEngine.UI.RawImage? loadingVeil;
        private CanvasGroup? loadingGroup;
        private Scene loadedRegion;
        private bool traveling;
        private Vector3 forestCamp;
        private readonly Dictionary<Renderer, bool> springPracticeSurfaces = new();
        private static readonly HashSet<string> PracticeFixtureRoots = new(StringComparer.Ordinal)
        {
            "CombatPracticeStage", "CombatProbeTargets", "Ground",
            "BoundaryEast", "BoundaryWest", "BoundaryNorth", "BoundarySouth",
            "CameraLaneWest", "CameraLaneEast", "TestBlockA", "TestBlockB", "TestPillar", "TestRamp", "TestWall",
            "Step01", "Step02", "Step03", "JumpBlock060", "JumpBlock090", "JumpBlockTall", "JumpDropPlatform", "JumpCeiling"
        };

        // The campaign still uses the practice scene as the combat host. Its test geometry has
        // no presentation role in Spring, but the host, materials and existing physics stay live.
        internal void SetSpringPracticeVisibility(bool hidden)
        {
            if (hidden == (springPracticeSurfaces.Count > 0)) return;
            arena.SetPracticeOpponentForSpring(hidden);
            if (!hidden)
            {
                foreach (var surface in springPracticeSurfaces)
                    if (surface.Key) surface.Key.forceRenderingOff = surface.Value;
                springPracticeSurfaces.Clear();
                return;
            }

            if (gameObject.scene.name != "DevelopmentTest") return;
            foreach (var root in gameObject.scene.GetRootGameObjects())
            {
                if (!PracticeFixtureRoots.Contains(root.name)) continue;
                foreach (var surface in root.GetComponentsInChildren<Renderer>(true))
                {
                    springPracticeSurfaces.TryAdd(surface, surface.forceRenderingOff);
                    surface.forceRenderingOff = true;
                }
            }
        }

        internal CampaignDefinition? World { get; private set; }
        internal IReadOnlyList<FieldQuest> Quests => World?.Quests ?? Region.Definition.quests;

#if UNITY_EDITOR
        public static void ValidateExpeditionContent()
        {
            var catalog = CampaignDefinition.Load();
            var configuration = Resources.Load<AdventureTrialConfig>("AdventureTrial");
            if (configuration == null) throw new InvalidOperationException("Missing AdventureTrial configuration.");
            var expedition = ExpeditionDefinition.Load();
            expedition.Validate(catalog.regions.Select(area => area.id), configuration.Rules);
            foreach (var site in expedition.sites)
            {
                var area = catalog.Find(site.region)!;
                if (site.x < area.mapMinX || site.x > area.mapMaxX || site.z < area.mapMinZ || site.z > area.mapMaxZ ||
                    site.quest.Length > 0 && !catalog.Quests.Any(quest => quest.id == site.quest) ||
                    site.enemy is { } enemy && enemy.attackAsset.Length > 0 && Resources.Load<MeleeAttackDefinition>(enemy.attackAsset) == null)
                    throw new InvalidOperationException("Invalid expedition world reference: " + site.id);
            }
        }

        public static string[] ValidateWorldContent()
        {
            var catalog = CampaignDefinition.Load();
            var configuration = Resources.Load<Felix.Data.AdventureTrialConfig>("AdventureTrial");
            if (configuration == null) throw new InvalidOperationException("Missing AdventureTrial configuration.");
            var rules = configuration.Rules;
            foreach (var quest in catalog.Quests)
            {
                if (!string.IsNullOrEmpty(quest.item) && !rules.Items.ContainsKey(quest.item) ||
                    !string.IsNullOrEmpty(quest.rewardItem) && !rules.Items.ContainsKey(quest.rewardItem))
                    throw new InvalidOperationException("Unresolved quest item: " + quest.id);
            }
            foreach (var area in catalog.regions)
            {
                if (!string.IsNullOrEmpty(area.map) && Resources.Load<Texture2D>(area.map) == null)
                    throw new InvalidOperationException("Unresolved map image: " + area.map);
                foreach (var spawn in area.Content.spawns)
                {
                    if (!string.IsNullOrEmpty(spawn.lootTable)) configuration.Loot(spawn.lootTable);
                    if (!string.IsNullOrEmpty(spawn.dropItem) && !rules.Items.ContainsKey(spawn.dropItem) ||
                        !string.IsNullOrEmpty(spawn.attackAsset) && Resources.Load<Felix.Data.MeleeAttackDefinition>(spawn.attackAsset) == null)
                        throw new InvalidOperationException("Unresolved encounter reference: " + spawn.id);
                }
                foreach (var actor in area.Content.interactions)
                    if (!string.IsNullOrEmpty(actor.model) && Resources.Load<GameObject>("MarchNpc/" + actor.model) == null)
                        throw new InvalidOperationException("Unresolved actor visual: " + actor.model);
            }
            return catalog.regions.Select(area => area.ScenePath).ToArray();
        }
#endif

        private void InitializeWorld(Transform canvas)
        {
            World = CampaignDefinition.Load();
            ExpeditionCatalog = ExpeditionDefinition.Load();
            worldCanvas = canvas;
            loading = FelixUi.FullScreen(canvas, "Region transition");
            loadingGroup = loading.AddComponent<CanvasGroup>();
            var art = AdventureTrialHud.Box(loading.transform,"Journey backdrop",Vector2.one*.5f,Vector2.zero,Vector2.zero);
            var fitter=art.gameObject.AddComponent<UnityEngine.UI.AspectRatioFitter>();
            fitter.aspectMode=UnityEngine.UI.AspectRatioFitter.AspectMode.EnvelopeParent;
            fitter.aspectRatio=16f/9f;
            loadingArt = art.gameObject.AddComponent<UnityEngine.UI.RawImage>();
            loadingArt.raycastTarget = false;
            var veil = AdventureTrialHud.Box(loading.transform,"Journey crossing light",Vector2.one*.5f,Vector2.zero,Vector2.zero);
            veil.anchorMin = Vector2.zero;
            veil.anchorMax = Vector2.one;
            loadingVeil = veil.gameObject.AddComponent<UnityEngine.UI.RawImage>();
            loadingVeil.raycastTarget = false;
            loadingVeil.texture = Resources.Load<Texture2D>("UI/M101/VFX/threshold_light");
            loadingVeil.enabled = loadingVeil.texture != null;
            var tip=AdventureTrialHud.Text(loading.transform,"Travel tip",new Vector2(0,-90),new Vector2(850,56),21,FelixUi.Ink);
            L.BindKey(tip,"m094.load.hint");
            loadingText = AdventureTrialHud.Text(loading.transform, "Destination", Vector2.zero,
                new Vector2(820, 84), 36, FelixUi.Gold);
            loading.SetActive(false);
        }

        private Vector3 BeginWorld(Vector3 origin)
        {
            forestCamp = origin + new Vector3(-15f, .06f, 15f);
            if (ready) return Region.Checkpoint;
            if (!traveling)
            {
                MigrateSpringLocation();
                var state = Character.Journal.Campaign;
                var target = World!.Find(state.Region);
                if (target == null || !state.IsUnlocked(target.id)) target = World.Start;
                _ = EnterRegion(target, state.Spawn);
            }
            return forestCamp;
        }

        private async Task EnterRegion(CampaignRegion destination, string spawn, Vector3? gate = null)
        {
            if (traveling) return;
            traveling = true;
            Scene next = default;
            ForestMarch? pending = null;
            MarchInterface? pendingHud = null;
            try
            {
                SetPanel(AdventurePanel.None);
                SetStoryLock(true);
                arena.CancelAdventureActions();
                if (gate.HasValue)
                {
                    await FacePassage(gate.Value);
                    if (this == null) return;
                }
                if (loading != null)
                {
                    loading.transform.SetAsLastSibling();
                    loadingText!.text = L.Format("world.loading", L.Get(destination.Label));
                    if (loadingArt != null)
                    {
                        var approved = destination.id==SpringRegion
                            ? Resources.Load<Texture2D>("Art094Local/Maps/M11/ART028/Narrative/academy_to_spring_load")
                            : M10Visuals.RegionCard(destination.id);
                        loadingArt.texture = approved ?? Resources.Load<Texture2D>("UI/Backgrounds/menu_forest_march");
                        loadingArt.color = approved ? new Color(.69f, .71f, .74f) : new Color(.36f, .39f, .45f);
                    }
                    if (loadingVeil != null) loadingVeil.color = new Color(1,1,1,destination.SafeHub ? .26f : .10f);
                    loading.SetActive(true);
                    await FadeTravel(true);
                    if (this == null) return;
                }
                if (!Application.CanStreamedLevelBeLoaded(destination.scene))
                    throw new InvalidOperationException("Scene not in build: " + destination.scene);

                var operation = SceneManager.LoadSceneAsync(destination.scene, LoadSceneMode.Additive);
                if (operation == null) throw new InvalidOperationException("Could not load " + destination.scene);
                await operation;
                next = SceneManager.GetSceneByName(destination.scene);
                if (this == null) return;
                GameObject root;
                if (destination.Authored)
                {
                    root = new GameObject("Region");
                    SceneManager.MoveGameObjectToScene(root, next);
                }
                else root = next.GetRootGameObjects().Single(obj => obj.name == "Region");
                Vector3 origin = destination.LegacyForest && destination.CustomChapter == null ? forestCamp : root.transform.position;
                pending = root.AddComponent<ForestMarch>();
                pending.Initialize(this, origin, player.GetComponent<CombatantBehaviour>(),
                    arena.ActiveEnemyTrial!, arena.GetComponent<HitStopController>(), destination);
                if (destination.id=="academy") BindAcademyGate(next);
                foreach (var link in destination.links)
                {
                    if (IsSpringGate(link)) continue;
                    var point = destination.Arrival(link.id)!;
                    pending.BuildPassage(link.id, pending.Point(point.x, point.z), World!.Find(link.destination)!.Label);
                }
                if (!destination.LegacyForest && destination.id!=SpringRegion)
                    foreach (var id in destination.saves.Where(checkpoint => checkpoint != "camp"))
                    {
                        var marker = destination.Arrival(id)!;
                        Vector3 position = pending.Point(marker.x, marker.z);
                        pending.Shape(pending.transform, "Save beacon", PrimitiveType.Cylinder,
                            pending.Local(position) + Vector3.up * .37f, new Vector3(.45f, .38f, .45f),
                            new Color(.85f, .65f, .28f), false);
                        pending.BuildLabel("checkpoint." + id, position + Vector3.up * 1.85f);
                    }
                pendingHud = new MarchInterface(worldCanvas, this, pending);

                var pointOfEntry = destination.Arrival(spawn) ?? destination.Arrival("camp")!;
                Vector3 arrival = pending.Arrival(pointOfEntry);
                var gateTarget = IsSpringGateArrival(destination, pointOfEntry.id)
                    ? SpringAuthoredScene.Discover?.Invoke(next).Portal : null;
                Transform? landing = pointOfEntry.id=="first_home" ? gateTarget?.FirstHome : gateTarget?.Landing;
                if (destination.id == SpringRegion && pointOfEntry.id is "cave" or "cave_out")
                    landing = SpringAuthoredScene.Discover?.Invoke(next).CaveArrival(pointOfEntry.id == "cave");
                Vector3 facing = Quaternion.Euler(0,destination.arrivalYaw,0)*Vector3.forward;
                if (landing)
                {
                    arrival=landing.position+Vector3.up*.12f;
                    facing=landing.forward;
                }
                var previous = loadedRegion;
                ClearDrops();
                ClearExpeditionRegion();
                if (Region != null) Region.DeactivateEnvironment();
                fieldHud?.Dispose();
                Region = pending;
                fieldHud = pendingHud;
                pending = null;
                pendingHud = null;
                loadedRegion = next;
                camp = Region.Arrival(destination.Arrival("camp")!);
                SceneManager.SetActiveScene(destination.Authored ? next : gameObject.scene);
                Region.ActivateEnvironment();
                player.WorldMovementFilter=null;
                player.ResetAt(arrival, facing);
                Physics.SyncTransforms();
                var state = Character.Journal.Campaign;
                state.SetLocation(destination.id, pointOfEntry.id);
                if (destination.id!=SpringRegion) state.Discover(destination.id, pointOfEntry.id);
                if (destination.LegacyForest)
                {
                    if (pointOfEntry.id == "watch") Character.Journal.VisitWatch();
                    else Character.Journal.ReturnToCamp();
                }
                ready = true;
                SetSpringPracticeVisibility(destination.id == SpringRegion);
                StartSpringWorld(next,pointOfEntry.id,arrival);
                if (gateTarget != null)
                {
                    gateTarget.Open(OwnsSpringHome);
                    gateTarget.Cue();
                    springNextInteraction=Time.unscaledTime+1.1f;
                }
                if (gate.HasValue && destination.id == "forest")
                    QueueStoryMoment(MarchBeat.Forest, arrival + player.transform.forward * 4f + Vector3.up * 1.1f,
                        player.transform.TransformVector(new Vector3(-2.5f, 2.2f, -4.4f)));
                if (destination.id == "academy") M094PerformanceCapture.StartAcademySample(cameraRig.GetComponentInChildren<Camera>() ?? Camera.main);
                if (destination.id==SpringRegion)
                    M094PerformanceCapture.StartFixedSample(cameraRig.GetComponentInChildren<Camera>() ?? Camera.main,"spring-"+pointOfEntry.id);
                BuildExpeditionRegion();
                AdvanceField();
                if (destination.id == "academy" && !state.Awakened && Character.Identity != HeroIdentity.Legacy)
                    RequestAutosave();
                if (destination.id == "academy" && !state.HasEvent("academy.intro"))
                    QueueStoryMoment(MarchBeat.Academy, Region.Point(destination.Content.stations.First(p => p.id == "tutor").x, destination.Content.stations.First(p => p.id == "tutor").z) + Vector3.up * 2f, new Vector3(5, 3, -7));
                if (destination.id == "relay")
                    QueueStoryMoment(MarchBeat.Relay, Region.Point(1, 28) + Vector3.up * 1.5f, new Vector3(5, 3, -8));
                if (previous.IsValid() && previous.isLoaded && SceneManager.UnloadSceneAsync(previous) is { } unload)
                {
                    await unload;
                    await Resources.UnloadUnusedAssets();
                    RequestAutosave();
                }
            }
            catch (Exception error)
            {
                Debug.LogException(error, this);
                pendingHud?.Dispose();
                if (next.IsValid() && next != loadedRegion && next.isLoaded && SceneManager.UnloadSceneAsync(next) is { } cleanup)
                    await cleanup;
                if (ready) Show("world.travelFailed");
                else if (this != null)
                {
                    var session = FindAnyObjectByType<Gameplay.Bootstrap.GameSession>();
                    if (session != null) _ = session.ReturnToMainMenuAsync();
                }
            }
            finally
            {
                await EndTravel();
            }
        }

        private static bool IsSpringGateArrival(CampaignRegion destination,string spawn) =>
            destination.id==SpringRegion && (spawn is "first_home" or "gate") || destination.id=="academy" && spawn=="spring_arrival";

        internal bool LinkAvailable(RegionLink link) => IsSpringGate(link) ? OwnsSpringHome :
            link.requires.Length == 0 || Character.Journal.Submitted(link.requires);

        internal void ObserveCampaign(string trigger)
        {
            if (trigger.Length == 0) return;
            var journal = Character.Journal;
            bool changed = false;
            foreach (var quest in Quests)
            {
                if (quest.target != trigger && !quest.objectives.Any(objective => objective.target == trigger)) continue;
                if (journal.Stage(quest, Character.Inventory) != QuestStage.Active) continue;
                if (!changed) journal.Observe(Quests, trigger);
                changed = true;
            }
            if (!changed) return;
            AdvanceField();
            if (trigger == "relay_delivered" && journal.Submitted("relay_report"))
                QueueStoryMoment(MarchBeat.Report);
        }

        private void BeginAwakening()
        {
            if (Character.Journal.Campaign.Awakened) return;
            if (Character.Identity != HeroIdentity.Legacy)
            {
                if (UsesAcademyTutorial)
                {
                    OfferCrystal();
                    return;
                }
                FinishAwakening(Character.ClassId);
                return;
            }

            SetPanel(AdventurePanel.Awakening);
            classPicker ??= new AdventureClassPicker(worldCanvas, config, id => FinishAwakening(id),
                () => SetPanel(AdventurePanel.None));
            classPicker.Open();
        }

        private void FinishAwakening(string classId, bool queueStory = true)
        {
            if (!Character.Awaken(classId)) return;
            Character.Journal.Campaign.Record("academy.intro");
            SetPanel(AdventurePanel.None);
            arena.RebindAdventureClass();
            ObserveCampaign("awakening");
            RequestAutosave();
            if (queueStory)
            {
                Vector3 focus = player.transform.position + Vector3.up * 1.1f;
                QueueStoryMoment(MarchBeat.Awakening, focus, new Vector3(2.8f, 1.7f, -4.5f));
            }
        }

        private bool MayChangeRegion => ready && !IsDead && !traveling && !story.Active &&
                                        activeChallenge == null && !Region.HasActiveThreat;

        internal string FastTravelBlock(CampaignRegion target, string marker)
        {
            if (!ready || traveling || IsDead || story.Active || NarrativePlaying) return "map.travel.unavailable";
            if (activeChallenge != null || Region.HasActiveThreat) return "map.travel.combat";
            var journal = Character.Journal;
            if (!journal.Campaign.Awakened) return "map.travel.awaken";
            if (!journal.Campaign.IsUnlocked(target.id) ||
                target.unlocksWith.Length > 0 && !journal.Submitted(target.unlocksWith)) return "m091.map.lockedHelp";
            if (!target.saves.Contains(marker) || !journal.Campaign.Discovered(target.id, marker))
                return "m091.map.discoverHelp";
            if (Region.Area == target && Region.NearSave && Region.NearestSaveId == marker) return "map.travel.already";
            return string.Empty;
        }

        internal void FastTravel(CampaignRegion target, string marker = "camp")
        {
            if (FastTravelBlock(target, marker).Length != 0) return;
            if (target != Region.Area) { _ = EnterRegion(target, marker); return; }
            _ = TravelInsideRegion(target,marker);
        }

        private async Task TravelInsideRegion(CampaignRegion region,string marker)
        {
            traveling=true;
            try
            {
                SetPanel(AdventurePanel.None);
                SetStoryLock(true);
                arena.CancelAdventureActions();
                loadingText!.text=L.Format("world.loading",L.Get(region.Label));
                loading!.transform.SetAsLastSibling();
                loading.SetActive(true);
                await FadeTravel(true);
                if (this == null) return;
                player.ResetAt(Region.Arrival(region.Arrival(marker)!),player.transform.forward);
                if (InSpring) springInsideCave=false;
                Physics.SyncTransforms();
                Character.Journal.Campaign.SetLocation(region.id,marker);
                RequestAutosave();
            }
            finally { await EndTravel(); }
        }

        private async Task FadeTravel(bool entering)
        {
            if (loadingGroup == null || !loadingGroup.gameObject.activeInHierarchy) return;
            float start=Time.realtimeSinceStartup;
            float duration=entering ? .32f : .38f;
            while (this != null && loadingGroup != null)
            {
                float t=Mathf.Clamp01((Time.realtimeSinceStartup-start)/duration);
                loadingGroup.alpha=entering ? t : 1f-t;
                if (t>=1f) break;
                await Awaitable.NextFrameAsync();
            }
        }

        private async Task EndTravel()
        {
            if (this == null) return;
            await FadeTravel(false);
            if (this == null) return;
            if (loading != null) loading.SetActive(false);
            traveling=false;
            SetStoryLock(story.Active || NarrativePlaying);
        }

        internal int DiscoveredCount(CampaignRegion target) =>
            target.Content.route.Count(point => Character.Journal.Campaign.Discovered(target.id, point.id));
    }
}

