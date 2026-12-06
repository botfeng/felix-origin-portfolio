#nullable enable
using System;
using System.Collections.Generic;
using Felix.Core.Adventure;
using Felix.Runtime.UI;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using L = Felix.Runtime.UI.GameLanguage;
using static Felix.Runtime.Adventure.AdventureTrialHud;

namespace Felix.Runtime.Adventure
{
    internal enum SceneAction { Crystal, Quest, Spring, Dialogue, Service, Portal, Anchor, Site, Loot }

    internal readonly struct SceneTarget
    {
        internal readonly string Id, Label;
        internal readonly SceneAction Kind;
        internal readonly float Distance;
        internal readonly bool Available;
        internal readonly FieldInteraction? Npc;
        internal readonly RegionLink? Link;
        internal readonly ExpeditionSite? Site;
        internal readonly AdventureTrial.GroundLoot? Drop;

        internal SceneTarget(string id, string label, SceneAction kind, float distance, FieldInteraction? npc = null,
            RegionLink? link = null, ExpeditionSite? site = null, AdventureTrial.GroundLoot? drop = null, bool available = true)
        {
            (Id, Label, Kind, Distance, Npc, Link, Site, Drop) = (id, label, kind, distance, npc, link, site, drop);
            Available = available;
        }
    }

    internal sealed class SceneInteractionPrompt : IDisposable
    {
        private const int VisibleRows = 4;
        private readonly RectTransform root;
        private readonly CanvasGroup group;
        private readonly Image[] backgrounds = new Image[VisibleRows];
        private readonly Image[] icons = new Image[VisibleRows], keyPlates = new Image[VisibleRows];
        private readonly TMP_Text[] labels = new TMP_Text[VisibleRows], keys = new TMP_Text[VisibleRows];
        private readonly TMP_Text hint;
        private readonly Sprite? normal = SpriteFor("entry_normal"), highlight = SpriteFor("entry_selected"),
            disabled = SpriteFor("entry_disabled");
        private readonly Dictionary<string, Sprite?> symbols = new();
        private int previousCount = -1, previousIndex = -1;
        private string previousLanguage = "";

        internal SceneInteractionPrompt(Transform canvas)
        {
            root = Box(canvas, "Scene E interactions", new Vector2(.6f,.5f), new Vector2(184, 4), new Vector2(454, 260));
            group = root.gameObject.AddComponent<CanvasGroup>();
            group.blocksRaycasts = group.interactable = false;
            hint = Text(root, "Selection guide", new Vector2(0,-119), new Vector2(420,28), 16, FelixUi.Muted);
            var keyPlate = SpriteFor("key_plate");
            for (int i = 0; i < VisibleRows; i++)
            {
                var row = Box(root, "Nearby action " + i, Vector2.one * .5f, new Vector2(0,88 - i * 53), new Vector2(430,47));
                backgrounds[i] = Paint(row, FelixUi.Night);
                backgrounds[i].raycastTarget = false;
                keyPlates[i] = Paint(Box(row,"Key plate",Vector2.one*.5f,new Vector2(-185,0),new Vector2(34,34)),Color.white);
                keyPlates[i].sprite = keyPlate;
                keyPlates[i].type = Image.Type.Sliced;
                keys[i] = Text(row, "Interaction key", new Vector2(-185,0), new Vector2(35,37), 21, FelixUi.Gold);
                keys[i].alignment = TextAlignmentOptions.Center;
                icons[i] = Paint(Box(row,"Interaction symbol",Vector2.one*.5f,new Vector2(-149,0),new Vector2(28,28)),Color.white);
                icons[i].preserveAspect = true;
                labels[i] = Text(row, "Target", new Vector2(46,0), new Vector2(316,40), 22, FelixUi.Ink);
                labels[i].overflowMode = TextOverflowModes.Ellipsis;
            }
            root.gameObject.SetActive(false);
        }

        internal void Refresh(IReadOnlyList<SceneTarget> targets, int selected, bool visible)
        {
            bool show = visible && targets.Count > 0 && selected >= 0;
            if (show && !root.gameObject.activeSelf)
            {
                root.gameObject.SetActive(true);
                group.alpha = 0;
            }
            if (!show)
            {
                if (!root.gameObject.activeSelf) return;
                group.alpha = Mathf.MoveTowards(group.alpha,0,Time.unscaledDeltaTime * 9f);
                if (group.alpha <= 0f) root.gameObject.SetActive(false);
                return;
            }
            group.alpha = Mathf.MoveTowards(group.alpha, 1, Time.unscaledDeltaTime * 10);
            int first = Mathf.Clamp(selected - 1,0,Mathf.Max(0,targets.Count - VisibleRows));
            for (int row = 0; row < VisibleRows; row++)
            {
                int index = first + row;
                bool exists = index < targets.Count;
                if (backgrounds[row].gameObject.activeSelf != exists) backgrounds[row].gameObject.SetActive(exists);
                if (!exists) continue;
                bool focused = index == selected;
                var target = targets[index];
                labels[row].SetText(target.Label);
                labels[row].color = target.Kind is SceneAction.Quest or SceneAction.Crystal or SceneAction.Spring ? FelixUi.Gold : FelixUi.Ink;
                keys[row].SetText(focused ? "E" : "");
                keyPlates[row].enabled = focused && keyPlates[row].sprite != null;
                icons[row].sprite = GetSymbol(target);
                icons[row].enabled = icons[row].sprite != null;
                var sprite = focused ? highlight : !target.Available ? disabled : normal;
                backgrounds[row].sprite = sprite;
                backgrounds[row].type = sprite != null ? Image.Type.Sliced : Image.Type.Simple;
                backgrounds[row].color = sprite != null ? Color.white :
                    focused ? new Color(.24f,.19f,.09f,.94f) : new Color(.055f,.084f,.12f,.85f);
            }
            if (previousCount != targets.Count || previousIndex != selected || previousLanguage != L.Current)
            {
                hint.SetText(targets.Count > 1 ? L.Format("m101.interact.cycle",selected + 1,targets.Count) : "");
                (previousCount,previousIndex,previousLanguage) = (targets.Count,selected,L.Current);
            }
        }

        private static Sprite? SpriteFor(string key) => Resources.Load<Sprite>("UI/M101/Interact/" + key);

        private Sprite? GetSymbol(SceneTarget target)
        {
            string key = target.Kind switch
            {
                SceneAction.Crystal => "crystal",
                SceneAction.Quest => "quest",
                SceneAction.Spring => "inspect",
                SceneAction.Loot => "pickup",
                SceneAction.Portal or SceneAction.Anchor => "waypoint",
                SceneAction.Site when target.Site?.kind == "chest" => "chest",
                SceneAction.Site => "inspect",
                SceneAction.Service => target.Npc?.eventId == "forge" ? "workshop" : "shop",
                _ => target.Npc?.mode == "investigate" ? "inspect" : "talk"
            };
            if (!symbols.TryGetValue(key,out var symbol)) symbols[key] = symbol = SpriteFor("icon_" + key);
            return symbol;
        }
        public void Dispose() => UnityEngine.Object.Destroy(root.gameObject);
    }

    public sealed partial class AdventureTrial
    {
        private readonly List<SceneTarget> sceneTargets = new();
        private readonly RaycastHit[] interactionHits = new RaycastHit[12];
        private SceneInteractionPrompt? scenePrompt;
        private string selectedSceneTarget = "";
        private int selectedSceneIndex;
        private bool selectedByPlayer;
        private float nextSceneScan;
        private ForestMarch? scannedRegion;

        private bool SceneTargetVisible(Vector3 point, Transform? owner = null)
            => TraceSceneTarget(player.transform, point, owner, interactionHits);

        internal static bool TraceSceneTarget(Transform observer, Vector3 point, Transform? owner, RaycastHit[] hits)
        {
            Vector3 head = observer.position + Vector3.up * 1.42f;
            Vector3 toward = point - head;
            float distance = toward.magnitude - .20f;
            if (distance <= 0f) return true;
            int count = Physics.RaycastNonAlloc(head, toward.normalized, hits, distance,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                Transform hit = hits[i].transform;
                if (hit.IsChildOf(observer) || owner != null && hit.IsChildOf(owner)) continue;
                return false;
            }
            return count < hits.Length;
        }

        private void ScanSceneTargets(bool immediate)
        {
            if (!immediate && scannedRegion == Region && Time.unscaledTime < nextSceneScan) return;
            if (scannedRegion != Region)
            {
                selectedByPlayer = haveCourt = false;
                scannedRegion = Region;
            }
            nextSceneScan = Time.unscaledTime + .10f;
            sceneTargets.Clear();
            Vector3 feet = player.transform.position;
            ScanSpringInteractions(feet);
            if (GetAcademyCrystal() is { } crystal && crystal.ReachableFrom(feet))
                sceneTargets.Add(new SceneTarget(CrystalId, L.Get("march." + CrystalId), SceneAction.Crystal,
                    (crystal.transform.position - feet).sqrMagnitude));
            foreach (var node in Region.Definition.interactions)
            {
                if (node.mode == "explore" || !Region.ChapterCanInspect(node) || !M10SiteAvailable(node)) continue;
                Vector3 point = node.exactY ? new Vector3(node.x,node.y,node.z) : Region.Point(node.x,node.z);
                float distance = (point - feet).sqrMagnitude;
                if (distance >= 2.65f * 2.65f ||
                    !SceneTargetVisible(point + Vector3.up, Region.InteractionActor(node.id))) continue;
                bool quest = IsSceneQuestGiver(node.id);
                var kind = quest ? SceneAction.Quest : node.mode is "growth" or "expedition" ? SceneAction.Service : SceneAction.Dialogue;
                string label = L.Get("march." + node.id);
                if (kind == SceneAction.Quest) label = L.Format("m101.interact.quest",label);
                sceneTargets.Add(new SceneTarget(node.id,label,kind,distance,npc:node));
            }
            if (Region.Nearby is { } resident && !sceneTargets.Exists(t => t.Id == resident) &&
                Array.Find(Region.Definition.stations, point => point.id == resident) is { } station)
            {
                Vector3 point = Region.Point(station.x,station.z);
                if (SceneTargetVisible(point + Vector3.up, Region.InteractionActor(resident)))
                {
                    bool quest = IsSceneQuestGiver(resident);
                    string label = L.Get("march." + resident);
                    sceneTargets.Add(new SceneTarget(resident,quest ? L.Format("m101.interact.quest",label) : label,
                        quest ? SceneAction.Quest : SceneAction.Dialogue,(point-feet).sqrMagnitude));
                }
            }
            if (World != null)
            {
                foreach (var link in Region.Area.links)
                {
                    if (Region.Area.Arrival(link.id) is not { } marker || World.Find(link.destination) is not { } destination) continue;
                    if (IsSpringGate(link)) continue;
                    Vector3 point = Region.Point(marker.x,marker.z);
                    float distance = (point-feet).sqrMagnitude;
                    if (distance >= 2.8f * 2.8f || !SceneTargetVisible(point + Vector3.up)) continue;
                    bool open = LinkAvailable(link);
                    string label = L.Format(open ? "m101.portal.prompt" : "m101.portal.lockedPrompt", L.Get(destination.Label));
                    sceneTargets.Add(new SceneTarget(link.id,label,SceneAction.Portal,distance,link:link,available:open));
                }
                string anchor = Region.NearestSaveId;
                if (!InSpring && Region.NearSave && Region.Area.Arrival(anchor) is { } stop)
                {
                    Vector3 point = Region.Arrival(stop);
                    if (SceneTargetVisible(point + Vector3.up * 1.45f))
                    {
                        bool active = Character.Journal.Campaign.Discovered(Region.Area.id,anchor);
                        string label = L.Get(active ? "m101.anchor.save" : "m101.anchor.activate");
                        sceneTargets.Add(new SceneTarget(anchor,label,SceneAction.Anchor,(point-feet).sqrMagnitude));
                    }
                }
            }
            foreach (var marker in expeditionMarkers)
            {
                var view = marker.View;
                if (!view.activeSelf || !SiteAvailable(marker.Site)) continue;
                Vector3 point = view.transform.position;
                float distance = (point-feet).sqrMagnitude;
                if (distance < 2.45f * 2.45f && SceneTargetVisible(point + Vector3.up * .75f, view.transform))
                    sceneTargets.Add(new SceneTarget(marker.Site.id,L.Get(marker.Site.Label),SceneAction.Site,distance,site:marker.Site));
            }
            UpdateNearby();
            foreach (var drop in nearby)
            {
                Vector3 point = drop.Marker.transform.position;
                if (SceneTargetVisible(point + Vector3.up * .32f,drop.Marker.transform))
                    sceneTargets.Add(new SceneTarget(drop.Item.InstanceId.ToString("D"),L.Get(drop.Item.DefinitionId),
                        SceneAction.Loot,(point-feet).sqrMagnitude,drop:drop));
            }
            sceneTargets.Sort((left,right) =>
            {
                int kind = left.Kind.CompareTo(right.Kind);
                if (kind != 0) return kind;
                int distance = left.Distance.CompareTo(right.Distance);
                return distance != 0 ? distance : StringComparer.Ordinal.Compare(left.Id, right.Id);
            });
            selectedSceneIndex = sceneTargets.FindIndex(target => target.Id == selectedSceneTarget);
            if (!selectedByPlayer && selectedSceneIndex > 0 &&
                (sceneTargets[selectedSceneIndex].Kind != sceneTargets[0].Kind ||
                 Mathf.Sqrt(sceneTargets[selectedSceneIndex].Distance) > Mathf.Sqrt(sceneTargets[0].Distance) + .25f))
                selectedSceneIndex = -1;
            if (selectedSceneIndex < 0)
            {
                selectedByPlayer = false;
                selectedSceneIndex = sceneTargets.Count == 0 ? -1 : 0;
            }
            selectedSceneTarget = selectedSceneIndex < 0 ? "" : sceneTargets[selectedSceneIndex].Id;
        }

        private bool IsSceneQuestGiver(string id)
        {
            var journal = Character.Journal;
            return Array.Exists(World?.Quests ?? Region.Definition.quests, quest =>
                    (quest.giver == id || quest.receiver == id || quest.target == id) && journal.Unlocked(quest) &&
                    (quest.id == journal.Tracked || journal.Stage(quest, Character.Inventory) is QuestStage.Available or QuestStage.Ready));
        }

        private void UpdateSceneInput()
        {
            if (!cameraRig.AllowsCombatInput || IsDead || IsPanelOpen || story.Active || NarrativePlaying) return;
            ScanSceneTargets(input.AdventurePickupPressed);
            if (sceneTargets.Count == 0) return;
            if (sceneTargets.Count > 1)
            {
                var keyboard = Keyboard.current;
                float wheel = input.ReadCamera().WheelSteps;
                int shift = keyboard?.downArrowKey.wasPressedThisFrame == true || keyboard?.tabKey.wasPressedThisFrame == true ? 1 :
                    keyboard?.upArrowKey.wasPressedThisFrame == true ? -1 : wheel < -.01f ? 1 : wheel > .01f ? -1 : 0;
                if (Mathf.Abs(wheel) > .01f) input.InteractionWheelFrame = Time.frameCount;
                if (shift != 0)
                {
                    selectedSceneIndex = Mathf.Clamp(selectedSceneIndex + shift,0,sceneTargets.Count - 1);
                    selectedSceneTarget = sceneTargets[selectedSceneIndex].Id;
                    selectedByPlayer = true;
                }
            }
            if (input.AdventurePickupPressed) ActivateSceneTarget(sceneTargets[selectedSceneIndex]);
        }

        private void ActivateSceneTarget(SceneTarget target)
        {
            switch (target.Kind)
            {
                case SceneAction.Crystal: TouchAcademyCrystal(); return;
                case SceneAction.Spring: ActivateSpringTarget(target.Id); return;
                case SceneAction.Loot: Collect(target.Drop!); return;
                case SceneAction.Portal: InspectPassage(target.Link!); return;
                case SceneAction.Anchor:
                    if (!Character.Journal.Campaign.Awakened) { Show(L.Get("map.travel.awaken")); return; }
                    bool first = Character.Journal.Campaign.Discover(Region.Area.id, target.Id);
                    if (first) RecordLesson("anchor");
                    if (TrySafeSave(first) && first) Show(L.Get("m101.anchor.discovered"));
                    return;
                case SceneAction.Site:
                    if (target.Site!.id is "m09.brief" or "m09.recruit") TalkToScout(target.Site);
                    else TryExpeditionInteraction(target.Site);
                    return;
            }
            var node = target.Npc;
            if (node != null && Region.TryChapterInvestigation(node)) return;
            if (node?.mode == "investigate")
            {
                if (TryReadM10SideSite(node)) return;
                ObserveCampaign(node.eventId);
                Show("world.inscription");
                return;
            }
            if (World == null) Speak(target.Id);
            else TalkTo(target.Id,node);
        }
    }
}
