#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Felix.Core.Adventure;
using Felix.Runtime.Combat;
using Felix.Runtime.Presentation;
using UnityEngine;
using UnityEngine.SceneManagement;
using L = Felix.Runtime.UI.GameLanguage;

namespace Felix.Runtime.Adventure
{
    public sealed partial class AdventureTrial
    {
        internal const string SpringRegion = "spring";
        private const string Assigned = "m11.home.assigned";
        private const string ArrivalSeen = "m11.home.arrived";
        private const string Welcomed = "m11.home.welcomed";
        private const string MovedIn = "m11.home.resident";
        private const string FinishedSpring = "m11.chapter.complete";
        private SpringAuthoredScene? springBindings;
        private SpringPortal? academyGate;
        private SpringPortal? transitionPortal;
        private HomeStoragePanel? homeStoragePanel;
        private SpringChapter.Step? springFighting;
        private readonly List<string> springEnemyIds = new();
        private Transform? springSpeaker;
        private string springSpeakerId = "";
        private float springNextInteraction, springWeatherNotice;
        private bool springInsideCave;
        private CampaignProgress SpringFlags => Character.Journal.Campaign;

        internal bool InSpring => Region != null && Region.Area?.id == SpringRegion;
        internal bool SpringInCave => InSpring && springInsideCave;
        internal bool SpringNorthOpen => SpringFlags.HasEvent(FinishedSpring);
        internal bool SpringCombatAllowed => !traveling && !story.Active && !NarrativePlaying;
        internal bool SpringExplorationOpen => SpringFlags.HasEvent(MovedIn);
        private SpringChapter.Step? ActiveSpring => SpringExplorationOpen && !SpringNorthOpen ?
            SpringChapter.Data.steps.FirstOrDefault(step=>!SpringFlags.HasEvent(step.Event)) : null;
        internal int SpringQuestNumber => SpringNorthOpen ? 5 : ActiveSpring is { } step && step.id != "ch01-q01.accept" ?
            step.quest[^1] - '0' : 0;
        internal string SpringQuestLabel => ActiveSpring?.Title ?? L.Get("m11.chapter");
        internal string SpringQuestObjective => ActiveSpring?.Objective ?? L.Get(SpringNorthOpen ? "m11.complete":
            !SpringFlags.HasEvent(Welcomed) ? "m11.home.welcome" : "m11.home.moveIn");
        internal Vector3? SpringQuestTarget => ActiveSpring?.Position;
        internal bool SpringQuestUnderground => ActiveSpring is { } step && step.hook.StartsWith("CH01-Q02/",StringComparison.Ordinal) &&
            !step.hook.EndsWith("/Entry",StringComparison.Ordinal) && !step.hook.EndsWith("/OuterLanding",StringComparison.Ordinal) &&
            !step.hook.EndsWith("/Exit",StringComparison.Ordinal);
        internal Vector3? SpringQuestPosition
        {
            get
            {
                if (!InSpring) return null;
                if (ActiveSpring is not { } step) return SpringNorthOpen ? null :
                    SpringHooks.PointAt(SpringFlags.HasEvent(Welcomed) ? "Home/Inside" : "Home/Merchant");
                bool below = SpringQuestUnderground;
                if (SpringInCave && !below) return SpringHooks.PointAt("CH01-Q02/InsideThreshold");
                if (!SpringInCave && below) return SpringHooks.PointAt("CH01-Q02/Entry");
                return step.Position;
            }
        }

        private static bool IsSpringGate(RegionLink link) => link.id is "spring_gate" or "spring_return";
        private bool OwnsSpringHome => SpringFlags.HasEvent(Assigned);
        private bool AssignSpringHome()
        {
            if (!Character.Journal.Submitted("dispatch") || !SpringFlags.Awakened) return false;
            SpringFlags.Unlock(SpringRegion);
            if (SpringFlags.Record(Assigned)) RequestAutosave();
            academyGate?.Open(true);
            return true;
        }

        private void MigrateSpringLocation()
        {
            if (SpringFlags.HasEvent("m11.world.enabled")) return;
            SpringFlags.Record("m11.world.enabled");
            if (SpringFlags.Region is not ("forest" or "wilds" or "relay")) return;
            if (Character.Journal.Submitted("dispatch") && SpringFlags.Awakened)
            {
                AssignSpringHome();
                SpringFlags.SetLocation(SpringRegion,"first_home");
            }
            else SpringFlags.SetLocation("academy","camp");
        }

        private void BindAcademyGate(Scene scene)
        {
            var prefab=Resources.Load<GameObject>("M11Local/AcademyOutbound");
            if (!prefab) throw new InvalidOperationException("Missing restored ART-027 Academy gate.");
            var gate=Instantiate(prefab,new Vector3(81.5f,-127.929f,-136.30f),Quaternion.Euler(0,22.07f,0));
            SceneManager.MoveGameObjectToScene(gate,scene);
            academyGate=SpringAuthoredScene.Discover?.Invoke(scene).Portal ??
                throw new InvalidOperationException("No Academy portal binding.");
            academyGate.Open(OwnsSpringHome);
        }

        private void StartSpringWorld(Scene scene, string entry, Vector3 feet)
        {
            player.WorldMovementFilter=null;
            springBindings=null;
            springFighting=null;
            springEnemyIds.Clear();
            springSpeaker=null;
            springSpeakerId="";
            springInsideCave=false;
            if (!InSpring) return;
            springBindings=SpringAuthoredScene.Discover?.Invoke(scene) ??
                throw new InvalidOperationException("ART-027 runtime adapter is missing.");
            springBindings.SetPassOpen?.Invoke(SpringNorthOpen);
            springBindings.Portal?.Open(OwnsSpringHome);
            player.WorldMovementFilter=springBindings.FilterMovement;
            springInsideCave=entry=="cave";
            foreach (string anchor in new[]{"camp","temple","watch"})
                springBindings.LightAnchor?.Invoke("waystone.spring." + (anchor=="camp" ? "home" : anchor),
                    SpringFlags.Discovered(SpringRegion,anchor));
            if (!SpringNorthOpen && feet.z > springBindings.StopLine)
            {
                Vector3 rescue=springBindings.SouthOfPass?.Invoke() ?? SpringHooks.PointAt("Home/Spawn");
                player.ResetAt(rescue+Vector3.up*.14f, Vector3.back);
                SpringFlags.SetLocation(SpringRegion,"camp");
            }
            if (entry=="first_home" && SpringFlags.Record(ArrivalSeen))
            {
                var focus=SpringHooks.PointAt("Home/Door")+Vector3.up*1.3f;
                var eye=springBindings.Portal?.Camera.position ?? SpringHooks.PointAt("Home/Camera");
                store.Save(Character,out _);
                QueueStoryMoment(MarchBeat.SpringArrival,focus,eye-focus);
            }
        }

        private void ScanSpringInteractions(Vector3 feet)
        {
            if (World == null || Time.unscaledTime < springNextInteraction) return;
            void Add(string id, string text, Vector3 point, Transform? owner=null, float reach=2.6f)
            {
                float d=(point-feet).sqrMagnitude;
                if (d<=reach*reach && SceneTargetVisible(point+Vector3.up*.88f,owner))
                    sceneTargets.Add(new SceneTarget(id,text,SceneAction.Spring,d));
            }
            if (!InSpring)
            {
                if (Region.Area?.id=="academy" && academyGate is { } gate)
                    Add("m11.gate.out",L.Get(OwnsSpringHome ? "m11.gate.out" : "m11.gate.closed"),
                        gate.Interaction.position-Vector3.up,gate.Interaction.root);
                return;
            }
            if (springBindings?.Portal is { } back)
                Add("m11.gate.back",L.Get("m11.gate.back"),back.Interaction.position-Vector3.up,back.Interaction.root);
            if (!SpringFlags.HasEvent(Welcomed))
                Add("m11.home.welcome",L.Get("m11.home.welcome"),SpringHooks.PointAt("Home/Merchant"),
                    Region.InteractionActor("spring.merchant"), 3.2f);
            else if (!SpringExplorationOpen)
                Add("m11.home.moveIn",L.Get("m11.home.moveIn"),SpringHooks.PointAt("Home/Inside"), reach:2f);
            if (!SpringExplorationOpen) return;
            Add("m11.home.bed",L.Get("m11.home.bed"),SpringHooks.PointAt("Home/Bed"));
            Add("m11.home.storage",L.Get("m11.home.storage"),SpringHooks.PointAt("Home/Storage"));
            Add("m11.home.journal",L.Get("m11.home.journal"),SpringHooks.PointAt("Home/Journal"));
            foreach (string anchor in new[]{"camp","temple","watch"})
            {
                bool lit=SpringFlags.Discovered(SpringRegion,anchor);
                Add("m11.anchor."+anchor,L.Get(lit ? "m101.anchor.save" : "m101.anchor.activate"),
                    SpringHooks.PointAt("waystone.spring."+(anchor=="camp" ? "home" : anchor)+"/Interact_E")+Vector3.up*.55f);
            }
            if (springBindings != null)
                for (int i=0;i<springBindings.CaveDoors.Count;i++)
                {
                    var door=springBindings.CaveDoors[i];
                    bool enters=SpringAuthoredScene.EntersCave(door);
                    // The exterior and interior can overlap in map projection; the formal transition owns the layer.
                    if (springInsideCave == enters) continue;
                    Add("m11.cave."+i,L.Get(enters ? "m11.cave.enter" : "m11.cave.exit"),door.Entrance.position,door.Entrance.root,2.5f);
                }
            if (ActiveSpring is { } step && springFighting==null && SpringQuestUnderground==SpringInCave)
                Add(step.id,step.Title,step.Position,springSpeaker, step.kind=="fight" ? 5.5f : 2.9f);
        }

        private void ActivateSpringTarget(string target)
        {
            if (target is "m11.gate.out" or "m11.gate.back")
            {
                if (!OwnsSpringHome) { Show(L.Get("m11.gate.closed")); return; }
                var link=Region.Area.links.First(entry=>IsSpringGate(entry));
                InspectPassage(link);
                return;
            }
            if (!InSpring || traveling) return;
            if (target=="m11.home.welcome")
            {
                OpenSpringDialogue("march.spring.merchant",new[]{"m11.home.greeting1","m11.home.greeting2","m11.home.greeting3"},
                    () => { SpringFlags.Record(Welcomed); RequestAutosave(); },Region.ReviewedSpeaker("spring.merchant"));
                return;
            }
            if (target=="m11.home.moveIn")
            {
                SpringFlags.Record(MovedIn);
                SpringFlags.SetLocation(SpringRegion,"camp");
                RequestAutosave();
                Show(L.Get("m11.home.ready"));
                return;
            }
            if (target=="m11.home.bed")
            {
                if (!SpringCombatAllowed || Region.HasActiveThreat) return;
                var actor=arena.ActiveSkills?.Owner;
                actor?.Heal(actor.MaximumHealth);
                SpringFlags.SetLocation(SpringRegion,"camp");
                TrySafeSave(true);
                Show(L.Get("m11.home.rested"));
                return;
            }
            if (target=="m11.home.journal") { SetPanel(AdventurePanel.Journal); return; }
            if (target=="m11.home.storage")
            {
                if (SaveBlock.Length != 0) { Show(L.Get(SaveBlock)); return; }
                homeStoragePanel ??= new HomeStoragePanel(worldCanvas,Character,Character.HomeStorage,
                    () => { if (!TrySafeSave(true)) RequestAutosave(); },() => SetPanel(AdventurePanel.None));
                SetPanel(AdventurePanel.HomeStorage);
                homeStoragePanel.Open();
                return;
            }
            if (target.StartsWith("m11.anchor.",StringComparison.Ordinal))
            {
                if (SaveBlock.Length != 0) { Show(L.Get(SaveBlock)); return; }
                string anchor=target.Substring("m11.anchor.".Length);
                SpringFlags.SetLocation(SpringRegion,anchor);
                SpringFlags.Discover(SpringRegion,anchor);
                springBindings?.LightAnchor?.Invoke("waystone.spring."+(anchor=="camp" ? "home" : anchor),true);
                RecordLesson("anchor");
                if (TrySafeSave(false)) Show(L.Get("m101.anchor.discovered"));
                return;
            }
            if (target.StartsWith("m11.cave.",StringComparison.Ordinal) && springBindings != null &&
                int.TryParse(target.Substring("m11.cave.".Length),out int doorId) && doorId>=0 && doorId<springBindings.CaveDoors.Count)
            {
                _=UseSpringCave(springBindings.CaveDoors[doorId].Exit);
                return;
            }
            if (ActiveSpring is not { } current || current.id != target || !SpringCombatAllowed) return;
            if (current.kind=="fight") BeginSpringEncounter(current);
            else if (!Region.HasActiveThreat)
                OpenSpringDialogue(current.SpeakerKey,current.Lines,() => FinishSpringStep(current),springSpeaker,
                    acceptsQuest:current.id=="ch01-q01.accept");
        }

        private void OpenSpringDialogue(string speaker, IEnumerable<string> lines, Action completed, Transform? actor,
            bool acceptsQuest=false)
        {
            opening=guideFromPause=false;
            EnterConversation();
            conversationActor=actor;
            if (actor) FrameConversation(actor,true,actor.parent);
            if (acceptsQuest)
                Stage.Begin("",speaker,"m11.chapter",lines,false,new (string,Action)[]
                {
                    (L.Get("march.accept"),() => { SetPanel(AdventurePanel.None); completed(); }),
                    (L.Get("n94.leave"),() => SetPanel(AdventurePanel.None))
                });
            else Stage.Begin("",speaker,"m11.chapter",lines,false,Array.Empty<(string,Action)>(),completed);
        }

        private async Task UseSpringCave(Transform destination)
        {
            if (!MayChangeRegion || !destination) return;
            traveling=true;
            try
            {
                SetPanel(AdventurePanel.None);
                SetStoryLock(true);
                arena.CancelAdventureActions();
                if (mounted != null) Dismount(true);
                loadingText!.text=L.Get(springInsideCave ? "m11.cave.exit" : "m11.cave.enter");
                loading!.transform.SetAsLastSibling();
                loading.SetActive(true);
                await FadeTravel(true);
                if (this == null || !destination) return;
                player.ResetAt(destination.position+Vector3.up*.12f,destination.forward);
                springInsideCave=!springInsideCave;
                springNextInteraction=Time.unscaledTime+.8f;
                SpringFlags.SetLocation(SpringRegion,springInsideCave ? "cave" : "cave_out");
                RequestAutosave();
            }
            finally { await EndTravel(); }
        }

        private void TickSpring()
        {
            if (!InSpring) return;
            var position=player.transform.position;
            springBindings?.ObserveWeather?.Invoke(position);
            if (!SpringNorthOpen && springBindings is { StopLine: > 0 } world &&
                position.z >= world.StopLine-.4f && Time.unscaledTime >= springWeatherNotice)
            {
                Show(L.Get("m11.pass.locked"));
                springWeatherNotice=Time.unscaledTime+5f;
            }
            var step=ActiveSpring;
            if ((step?.id ?? "")!=springSpeakerId)
            {
                if (springSpeaker && springSpeakerId!="") Destroy(springSpeaker.parent.gameObject);
                springSpeakerId=step?.id ?? "";
                springSpeaker=step?.kind=="talk" ? Region.CreateSpringSpeaker(step.id,step.Position,step.hook) : null;
            }
            if (springFighting is { } active && springEnemyIds.Count>0 &&
                springEnemyIds.All(SpringFlags.HasEvent))
                FinishSpringStep(active);
        }

        private void BeginSpringEncounter(SpringChapter.Step step)
        {
            if (springFighting!=null || Region.HasActiveThreat) return;
            var group=SpringChapter.Data.encounters.Single(encounter=>encounter.id==step.group);
            springFighting=step;
            springEnemyIds.Clear();
            for (int i=0;i<group.wave.Length;i++)
            {
                string id="m11.defeat."+group.id+"."+i;
                springEnemyIds.Add(id);
                if (SpringFlags.HasEvent(id)) continue;
                var spec=SpringEncounterCatalog.Create(group.wave[i]);
                spec.id=id;
                spec.exactY=true;
                var point=group.Position;
                if (i>0 && group.wave[i]=="slinger" && step.quest=="CH01-Q04" && group.id=="spring.beacon.perimeter")
                    point=SpringHooks.PointAt("CH01-Q04/forest.slinger");
                float angle=i*2.399963f;
                if (i>0) point+=new Vector3(Mathf.Sin(angle),0f,Mathf.Cos(angle))*(springInsideCave ? 1.2f : 3.7f);
                (spec.x,spec.y,spec.z)=(point.x,point.y,point.z);
                Region.RegisterSpringEnemy(spec,group.wave[i]=="boss");
            }
            Show(L.Get("m11.encounter.start"));
        }

        private void FinishSpringStep(SpringChapter.Step step)
        {
            bool claimedOldBeacon=step.id=="ch01-q04.report" && Character.Journal.Submitted("beacon");
            if (!Character.ClaimChapterStep(step.Event,claimedOldBeacon ? 0 : step.xp,claimedOldBeacon ? 0 : step.gold,
                    claimedOldBeacon ? "" : step.rewardItem,step.rewardCount))
            { Show(L.Get("bag.full")); return; }
            if (springFighting==step) { springFighting=null; springEnemyIds.Clear(); }
            if (step.id=="ch01-q03.activate")
            {
                springBindings?.PlayCue?.Invoke("q03.seal.fragment.socket","Awaken");
                FelixAudio.Instance?.Play(AudioCue.Quest,step.Position,gain:.75f);
                QueueStoryMoment(MarchBeat.SpringSeal,step.Position+Vector3.up,new Vector3(2.4f,1.5f,-4f));
            }
            if (step.id=="ch01-q04.threshold") springBindings?.PlayCue?.Invoke("q04.gate.energy","Awaken");
            if (step.id=="ch01-q04.sentinel") springBindings?.PlayCue?.Invoke("q04.gate.energy","Death");
            if (step.id=="ch01-q04.report")
            {
                SpringFlags.Record(FinishedSpring);
                springBindings?.SetPassOpen?.Invoke(true);
                QueueStoryMoment(MarchBeat.SpringClear);
            }
            RequestAutosave();
        }

        private void ResetSpringEncounter()
        {
            springFighting=null;
            springEnemyIds.Clear();
            if (InSpring) springInsideCave=SpringFlags.Spawn=="cave";
        }
    }
}
