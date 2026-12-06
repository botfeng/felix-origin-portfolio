using System.Collections.Generic;
using Felix.Runtime.UI;
using TMPro;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.UI;
using L = Felix.Runtime.UI.GameLanguage;
using static Felix.Runtime.Adventure.AdventureTrialHud;

namespace Felix.Runtime.Adventure
{
    internal sealed class MapRadar
    {
        private readonly RectTransform root,clip,surface,player,goal;
        private readonly RectTransform overlay,scenePin;
        private readonly TMP_Text metres, floorStatus;
        private readonly RawImage backdrop;
        private readonly List<(ChartMark mark,Image icon)> marks=new();
        private readonly AdventureTrial trial;
        private readonly ForestMarch region;
        private readonly MapAtlas atlas;
        private float scale;
        private float nextRefresh, nextRoute;
        private readonly NavMeshPath route = new();
        private readonly Vector3[] bends = new Vector3[32];
        private Vector3 lastOrigin, lastDestination, guidePoint;
        private bool hasRoute, sampled;
        private int shownDistance = -1;
        private string distanceLanguage;
        private Rect bounds;
        private SpringMapView sheet=(SpringMapView)(-1);
        private const float Radius=92f;

        internal MapRadar(Transform canvas,AdventureTrial owner,ForestMarch region,MapAtlas atlas)
        {
            trial=owner;this.region=region;this.atlas=atlas;
            scale=Radius/(region.Area?.id=="wilds"?85f:region.Area?.SafeHub==true?38f:29f);
            root=Box(canvas,"Local map",new Vector2(0,1),new Vector2(126,-127),new Vector2(201,201));
            Paint(root,FelixUi.Edge,true);
            var open=root.gameObject.AddComponent<Button>(); open.targetGraphic=root.GetComponent<Image>();
            open.onClick.AddListener(()=>trial.SetPanel(AdventurePanel.Map));
            clip=Box(root,"Map crop",Vector2.one*.5f,Vector2.zero,new Vector2(195,195));
            Paint(clip,FelixUi.Panel);
            clip.gameObject.AddComponent<RectMask2D>();
            surface=Box(clip,"Local survey",Vector2.one*.5f,Vector2.zero,Vector2.zero);
            backdrop=surface.gameObject.AddComponent<RawImage>();
            backdrop.raycastTarget=false;
            foreach(var mark in atlas.Marks(region.Area))
            {
                if(mark.Kind is ChartKind.Landmark) continue;
                var m=MakeIcon(clip,mark.Id,17,atlas.Icon(region.Area,mark,false));
                marks.Add((mark,m.GetComponent<Image>()));
            }
            goal=MakeIcon(clip,"Tracked objective",23,"map_quest_target");
            player=MakeIcon(clip,"Heading",24,"map_player");
            var north=Text(clip,"North",new Vector2(0,81),new Vector2(48,24),16,FelixUi.Ink);
            north.alignment=TextAlignmentOptions.Center; north.text="N";
            floorStatus=Text(clip,"Local map floor",new Vector2(0,-77),new Vector2(185,26),15,FelixUi.Ink);
            floorStatus.alignment=TextAlignmentOptions.Center;
            floorStatus.gameObject.SetActive(false);
            overlay=Box(canvas,"World objective overlay",Vector2.zero,Vector2.zero,Vector2.zero);
            overlay.anchorMax=Vector2.one;overlay.offsetMin=overlay.offsetMax=Vector2.zero;
            scenePin=MakeIcon(overlay,"World objective",30,"map_quest_target");
            metres=Text(scenePin,"Distance",new Vector2(0,-23),new Vector2(120,27),17,FelixUi.Ink);
            metres.alignment=TextAlignmentOptions.Center;
        }

        private static RectTransform MakeIcon(Transform parent,string name,int size,string key)
        {
            var rect=Box(parent,name,Vector2.one*.5f,Vector2.zero,Vector2.one*size);
            var image=rect.gameObject.AddComponent<Image>();
            image.raycastTarget=false;image.preserveAspect=true;image.sprite=MapAtlas.SpriteFor(key);
            return rect;
        }
        internal void Refresh(bool show,FieldPoint target)
        {
            root.gameObject.SetActive(show);
            bool spring=M11MapSheet.IsSpring(region.Area);
            Vector3? exact = spring ? trial.SpringQuestTarget ?? trial.SpringQuestPosition : null;
            bool tracking = exact.HasValue || target!=null;
            overlay.gameObject.SetActive(show && tracking);
            if(!show) return;
            var model=region.PlayerModelLocal;
            bool cave=spring && trial.SpringInCave;
            SetSheet(spring?M11MapSheet.LocalView(model,cave):SpringMapView.World);
            Vector2 hero=M11MapSheet.Metres(model);
            atlas.DiscoverNearby(hero);
            surface.anchoredPosition=(bounds.center-hero)*scale;
            var dir=region.PlayerFacing;
            player.localRotation=Quaternion.Euler(0,0,-Mathf.Atan2(dir.x,dir.z)*Mathf.Rad2Deg);
            if(Time.unscaledTime>=nextRefresh)
            {
                nextRefresh=Time.unscaledTime+.15f;
                foreach(var (mark,icon) in marks)
                {
                    var offset=(mark.Metres-hero)*scale;
                    bool visible=Mathf.Abs(offset.x)<Radius && Mathf.Abs(offset.y)<Radius &&
                        (!spring || M11MapSheet.OnSheet(mark,sheet)) && atlas.Visible(region.Area,mark) &&
                        (mark.Kind!=ChartKind.Anchor || trial.Character.Journal.Campaign.Discovered(region.Area.id,mark.Id));
                    icon.gameObject.SetActive(visible);
                    if(visible) icon.sprite=atlas.Marker(region.Area,mark,false);
                }
            }
            foreach(var (mark,icon) in marks)
                if(icon.gameObject.activeSelf) icon.rectTransform.anchoredPosition=(mark.Metres-hero)*scale;
            goal.gameObject.SetActive(tracking);
            if (!tracking)
            {
                sampled = false;
                return;
            }
            Vector3 destination=exact.HasValue ? M11MapSheet.TargetOnFloor(exact.Value,trial.SpringQuestUnderground,cave) : region.Point(target.x,target.z);
            var delta=(exact.HasValue ? M11MapSheet.Metres(destination) : MapAtlas.Surveyed(region.Area,target.x,target.z))-hero;
            goal.anchoredPosition=Vector2.ClampMagnitude(delta*scale,Radius-5f);
            var camera=trial.AdventureCamera;
            if(!camera){scenePin.gameObject.SetActive(false);return;}
            Vector3 origin=region.transform.TransformPoint(region.PlayerLocal);
            UpdateRoute(origin,destination);
            if(!hasRoute)
            {
                scenePin.gameObject.SetActive(false);
                return;
            }
            // The minimap marks the actual goal. Only the world marker follows the next navigable corner.
            var screen=camera.WorldToViewportPoint(guidePoint+Vector3.up*2.15f);
            Vector2 offsetScreen=new(screen.x-.5f,screen.y-.5f);
            if(screen.z<0)offsetScreen=-offsetScreen;
            bool edge=screen.z<=0 || Mathf.Abs(offsetScreen.x)>.43f || Mathf.Abs(offsetScreen.y)>.38f;
            if(edge)
            {
                if(offsetScreen.sqrMagnitude<.001f) offsetScreen=Vector2.down;
                offsetScreen/=Mathf.Max(Mathf.Abs(offsetScreen.x)/.43f,Mathf.Abs(offsetScreen.y)/.38f);
            }
            float distanceToTarget=exact.HasValue ? Vector3.Distance(origin,destination) : delta.magnitude;
            scenePin.gameObject.SetActive(distanceToTarget>2.6f);
            scenePin.anchoredPosition=Vector2.Scale(offsetScreen,overlay.rect.size);
            int distance = Mathf.RoundToInt(distanceToTarget);
            if (shownDistance != distance || distanceLanguage != L.Current)
            {
                shownDistance = distance;
                distanceLanguage = L.Current;
                metres.text = L.Format("chapter.map.metres", distance);
            }
        }

        private void SetSheet(SpringMapView next)
        {
            bool cave=next==SpringMapView.Underground;
            if (cave) floorStatus.text=M11MapSheet.ScaleLabel(next);
            floorStatus.gameObject.SetActive(cave);
            if (sheet==next) return;
            sheet=next;
            if (M11MapSheet.IsSpring(region.Area)) scale=Radius/(cave?26f:85f);
            bounds=M11MapSheet.Bounds(region.Area,sheet);
            surface.sizeDelta=bounds.size*scale;
            backdrop.texture=M11MapSheet.Texture(region.Area,sheet);
            backdrop.uvRect=M11MapSheet.TextureRect(region.Area,sheet);
            nextRefresh=0;
            sampled=false;
        }
        // Use the first meaningful bend around buildings. Reaching the named objective still
        // depends on gameplay; this cue never moves the player or claims a reward.
        private void UpdateRoute(Vector3 origin, Vector3 destination)
        {
            if (sampled && (destination-lastDestination).sqrMagnitude<.04f &&
                ((origin-lastOrigin).sqrMagnitude<1f || Time.unscaledTime<nextRoute)) return;
            sampled=true;
            lastOrigin=origin;
            lastDestination=destination;
            nextRoute=Time.unscaledTime+.65f;
            guidePoint=destination;
            if (NavMesh.SamplePosition(origin,out var start,3f,NavMesh.AllAreas) &&
                NavMesh.SamplePosition(destination,out var end,4f,NavMesh.AllAreas))
            {
                hasRoute=NavMesh.CalculatePath(start.position,end.position,NavMesh.AllAreas,route) &&
                    route.status==NavMeshPathStatus.PathComplete;
                if (!hasRoute || !NavMesh.Raycast(start.position,end.position,out _,NavMesh.AllAreas)) return;
                int count=route.GetCornersNonAlloc(bends);
                for(int i=1;i<count;i++)
                {
                    if((bends[i]-origin).sqrMagnitude<=4f) continue;
                    guidePoint=bends[i];
                    break;
                }
            }
            else
            {
                Vector3 eye=origin+Vector3.up*1.4f;
                Vector3 front=destination+Vector3.up*1.4f;
                Vector3 stop=Vector3.MoveTowards(front,eye,1.4f);
                hasRoute=!Physics.Linecast(eye,stop,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            }
        }
        internal void Dispose(){Object.Destroy(root.gameObject);Object.Destroy(overlay.gameObject);}
    }
}
