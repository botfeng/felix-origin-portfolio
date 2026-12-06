using System;
using System.Collections.Generic;
using Felix.Core.Adventure;
using Felix.Core.Combat;
using Felix.Core.Skills;
using Felix.Data;
using Felix.Runtime.Characters;
using Felix.Runtime.Presentation;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Felix.Runtime.Combat
{
    public enum ProjectileEnd { Range, Target, Obstacle, Cancelled }

    internal sealed class RangedCombat : IDisposable
    {
        private readonly RangedLoadout config;
        private readonly ThirdPersonPlayerController player;
        private readonly CombatantBehaviour source;
        private readonly HitStopController stop;
        private readonly Action<DamageResult,int> landed;
        private readonly List<Missile> flying = new();
        private readonly Stack<GameObject> pool = new();
        private readonly GameObject projectiles;
        private readonly Material material;
        private readonly CombatVfx effects;
        private readonly Mesh arrowMesh, shardMesh;
        private readonly Mesh orbMesh;
        private readonly MaterialPropertyBlock tint = new();
        private RangedLoadout.Shot pending;
        private float windup, recovery, multiplier;
        private readonly ChargeState charge;
        public float Raise { get; private set; }
        public bool ShoulderHeld { get; private set; }
        private float firedAt = float.NegativeInfinity;
        public float Recoil => Mathf.Clamp01(1f - (Time.time - firedAt) / .18f);
        private int releasedSlot = -1;
        private int pendingSlot;
        private Vector3 releaseOrigin, shotDirection;
        private Vector3 automaticFallback;
        private CombatantBehaviour preferredTarget, pendingTarget;
        private PrimaryAttackCatalog.Step primary;
        private int nextPrimaryHit;
        private float primaryScale;
        internal float PrimaryElapsed { get; private set; }
        internal bool PrimaryActive => primary != null;
        private readonly Collider[] targetQuery = new Collider[64];
        private readonly HashSet<CombatantBehaviour> visitedTargets = new();
        internal Vector3 VisualAim(Camera camera)
        {
            if ((ShoulderHeld || Charging) && camera != null) return camera.transform.forward;
            if ((pending != null || recovery > 0f || PrimaryActive) && shotDirection.sqrMagnitude > .001f) return shotDirection;
            return player.transform.forward;
        }
        internal ArcherMotionFrame ArcherFrame => new(ShoulderHeld, Charging, ChargeFraction,
            pending != null ? pendingSlot : PrimaryActive ? 0 : -1,
            pending != null && pending.windup > 0f ? 1f - windup / pending.windup :
                PrimaryActive ? Mathf.Clamp01(PrimaryElapsed / primary.hits[0].time) : 0f,
            releasedSlot, Time.time - firedAt, releaseOrigin);
        public bool Charging => charge.Active;
        public float ChargeFraction => charge.Fraction;
        public int InFlight => flying.Count;
        public event Action<Guid,ProjectileEnd> Ended;
        public float DrawPose => Charging ? ChargeFraction : pending!=null && pending.windup>0f ? Mathf.Clamp01(1f-windup/pending.windup) : 0f;
        public bool Aiming => Charging || pending != null || recovery > 0f || PrimaryActive;
        public Transform Mount { get; set; }

        private sealed class Missile
        {
            public GameObject view;
            public Vector3 direction;
            public float distance, damage;
            public RangedLoadout.Shot shot;
            public CombatVfxProfile style;
            public CombatHitSequence hits;
            public int remainingTargets, slot;
            public ProjectileEnd reason;
        }

        public RangedCombat(RangedLoadout config, ThirdPersonPlayerController player, CombatantBehaviour source,
            HitStopController stop, Action<DamageResult,int> landed)
        {
            if(!config.IsValid) throw new ArgumentException("Incomplete ranged class configuration.",nameof(config));
            charge=new ChargeState(config.minimumCharge,config.fullCharge,config.fullMultiplier);
            this.config=config; this.player=player; this.source=source; this.stop=stop; this.landed=landed;
            effects = CombatVfx.For(source);
            projectiles=new GameObject("Class projectiles");
            projectiles.transform.SetParent(player.transform.parent,false);
            arrowMesh=BuildMissileMesh(true);shardMesh=BuildMissileMesh(false);orbMesh=Resources.GetBuiltinResource<Mesh>("Sphere.fbx");
            material = config.projectileMaterial;
        }

        private bool CanAct => player.IsGrounded && !player.IsDodging && !source.State.IsDead && !source.State.IsRetired && !source.State.Statuses.BlocksAttacks;
        internal bool ManualAimActive => ShoulderHeld && CanAct;
        private bool IsArcher => config.classId == TrialCharacter.Archer;
        public void BeginAim()
        {
            if (!CanAct) return;
            ShoulderHeld = true;
            player.ShoulderAim = true;
            player.AimMovementScale = config.movementScale;
            if (!Aiming) charge.Begin();
            FelixAudio.Instance?.SetCharge(charge.Active, IsArcher);
        }

        public void CancelCharge()
        {
            ShoulderHeld = false;
            player.ShoulderAim = false;
            charge.Cancel();
            FelixAudio.Instance?.SetCharge(false, IsArcher);
            effects.StopCharge(source);
            if (player != null) player.AimMovementScale = 1f;
        }
        public void Interrupt()
        {
            CancelCharge(); pending=null; windup=0;
            CancelPrimary();
        }

        internal SkillUseResult TryPrimary(SkillExecution execution, PrimaryAttackCatalog.Step step, float scale)
        {
            var shot = config.slots[0];
            return execution.TryUse(shot.Spec, () =>
            {
                if (!CanAct || Aiming || ShoulderHeld || !TryShotOrigin(out _, out var origin)) return false;
                primary = step;
                primaryScale = scale;
                PrimaryElapsed = 0f;
                nextPrimaryHit = 0;
                releasedSlot = -1;
                shotDirection = player.transform.forward;
                effects.Warmup(source, origin, Presentation(shot));
                return true;
            });
        }

        internal void CancelPrimary()
        {
            if (primary == null) return;
            primary = null;
            releasedSlot = -1;
        }
        public SkillUseResult FireAimed(SkillExecution execution, out int slot)
        {
            bool charged = charge.Release(out float strength);
            FelixAudio.Instance?.SetCharge(false, IsArcher);
            effects.StopCharge(source);
            slot = charged ? 4 : 0;
            return Start(execution, config.slots[slot], slot, charged ? strength : 1f, manual: true);
        }
        public SkillUseResult TryStart(SkillExecution execution,int slot,float scale=1f,Func<bool> beforeStart=null) =>
            Start(execution,config.slots[slot],slot,scale,beforeStart:beforeStart);

        internal SkillUseResult TryCultivated(SkillExecution execution,GrowthCatalog.Art art,int grade,float growth,int slot,Func<bool> beforeStart=null)
        {
            var element=(DamageType)art.type;
            var shot=new RangedLoadout.Shot
            {
                cultivated=art,id=art.id,damageType=element,damage=art.DamageAt(grade,growth),
                cost=art.cost,cooldown=art.cooldown,speed=art.speed,range=art.reach,spread=art.spread,
                radius=art.effect=="chain"?0:art.radius,windup=art.windup,recovery=art.recovery,
                count=art.count,targets=art.targets,hitStopMs=art.hitStop,color=element switch
                {
                    DamageType.Fire=>new Color(1f,.37f,.12f),
                    DamageType.Frost=>new Color(.30f,.79f,1f),
                    DamageType.Lightning=>new Color(.72f,.61f,1f),
                    DamageType.Shadow=>new Color(.67f,.38f,1f),
                    _=>config.slots[slot].color
                }
            };
            return Start(execution,shot,slot,1,beforeStart:beforeStart);
        }

        private SkillUseResult Start(SkillExecution execution,RangedLoadout.Shot shot,int slot,float scale,bool manual=false,Func<bool> beforeStart=null)
        {
            return execution.TryUse(shot.Spec,()=>{
                if (!CanAct || (Aiming && !(PrimaryActive && beforeStart != null)) || !TryShotOrigin(out var center, out var origin) ||
                    (beforeStart != null && !beforeStart()) || Aiming) return false;
                Vector3 heading;
                pendingTarget = null;
                automaticFallback = player.transform.forward;
                if (manual)
                {
                    if (!TryManualDirection(shot, origin, out heading)) return false;
                }
                else
                {
                    pendingTarget = SelectTarget(center, origin, shot.range, out heading);
                    preferredTarget = pendingTarget;
                }
                if (shot.cultivated is { } art) GrowthCombatEffects.OnCast(art, source, heading);
                shotDirection=heading;
                multiplier=scale; pending=shot; pendingSlot=slot; windup=shot.windup;
                if (windup > 0f) effects.Warmup(source, origin, Presentation(shot));
                if (windup<=0) Emit();
                return true;
            });
        }
        public void Tick(float dt)
        {
            if (!CanAct) Interrupt();
            if (source.State.IsDead || source.State.IsRetired) { Clear(); return; }
            charge.Tick(dt);
            recovery=Mathf.Max(0,recovery-dt);
            if (ShoulderHeld && !Aiming) charge.Begin();
            FelixAudio.Instance?.SetCharge(charge.Active, IsArcher);
            if (charge.Active && Mount != null)
                effects.Charge(source, Mount.position, player.transform.forward, charge.Fraction, IsArcher);
            else effects.StopCharge(source);
            Raise = Mathf.MoveTowards(Raise, ShoulderHeld || Aiming ? 1f : 0f, dt / .16f);
            if (pending!=null && (windup-=dt)<=0) Emit();
            TickPrimary(dt);
            for(int i=flying.Count-1;i>=0;i--)
                if (!Advance(flying[i],dt)) Recycle(i);
        }
        private const int WorldMask = Physics.DefaultRaycastLayers & ~(1<<30);
        private static bool IsShotSurface(Collider collider)
        {
            var actor = collider.GetComponentInParent<CombatantBehaviour>();
            return actor != null ? actor.IsShotSurface(collider) : !collider.isTrigger;
        }
        private static RaycastHit[] Sweep(Vector3 origin,Vector3 direction,float length,float radius)
        {
            var hits=radius>0 ? Physics.SphereCastAll(origin,radius,direction,length,WorldMask,QueryTriggerInteraction.Collide) :
                Physics.RaycastAll(origin,direction,length,WorldMask,QueryTriggerInteraction.Collide);
            hits = Array.FindAll(hits, hit => IsShotSurface(hit.collider));
            Array.Sort(hits,(a,b)=>a.distance.CompareTo(b.distance)); return hits;
        }
        private bool TryShotOrigin(out Vector3 center, out Vector3 origin)
        {
            center = player.transform.position + Vector3.up + player.transform.TransformVector(player.ExpeditionSeat);
            origin = Mount != null ? Mount.position : center + player.transform.forward * .3f;
            Vector3 reach = origin - center;
            foreach (var hit in Sweep(center, reach.normalized, reach.magnitude, .045f))
                if (IsWorldObstacle(hit.collider)) return false;
            foreach (var collider in Physics.OverlapSphere(origin, .045f, WorldMask, QueryTriggerInteraction.Ignore))
                if (IsWorldObstacle(collider)) return false;
            return true;
        }

        private bool IsWorldObstacle(Collider collider) => !collider.transform.IsChildOf(player.transform) &&
            collider.GetComponentInParent<CombatantBehaviour>() == null;

        private bool CanAutoTarget(CombatantBehaviour target)
        {
            if (!target || target == source || !target.isActiveAndEnabled) return false;
            var state = target.State;
            return !state.IsDead && !state.IsRetired && state.Faction != CombatFaction.Neutral && state.Faction != source.State.Faction;
        }

        private bool TryAutomaticDirection(CombatantBehaviour target, Vector3 origin, float range, out Vector3 direction)
        {
            direction = Vector3.zero;
            if (!CanAutoTarget(target) || target.AutomaticAimBody is not { enabled: true } body) return false;
            Vector3 path = body.bounds.center - origin;
            float distance = path.magnitude;
            if (distance < .01f || distance > range) return false;
            direction = path / distance;
            foreach (var hit in Sweep(origin, direction, distance, .045f))
            {
                if (hit.collider.transform.IsChildOf(player.transform)) continue;
                var actor = hit.collider.GetComponentInParent<CombatantBehaviour>();
                if (actor == target) return true;
                if (!actor || CanAutoTarget(actor)) return false;
            }
            return false;
        }

        private CombatantBehaviour SelectTarget(Vector3 center, Vector3 origin, float range, out Vector3 direction)
        {
            direction = automaticFallback;
            int count = Physics.OverlapSphereNonAlloc(origin, range, targetQuery, WorldMask, QueryTriggerInteraction.Collide);
            var candidates = count == targetQuery.Length
                ? Physics.OverlapSphere(origin, range, WorldMask, QueryTriggerInteraction.Collide) : targetQuery;
            if (candidates != targetQuery) count = candidates.Length;
            visitedTargets.Clear();
            CombatantBehaviour best = null;
            float bestScore = float.NegativeInfinity;
            for (int i = 0; i < count; i++)
            {
                var target = candidates[i].GetComponentInParent<CombatantBehaviour>();
                if (!CanAutoTarget(target) || !visitedTargets.Add(target)) continue;
                Vector3 offset = target.transform.position - center;
                offset.y = 0f;
                float distance = offset.magnitude;
                float alignment = distance > .01f ? Vector3.Dot(automaticFallback, offset / distance) : 1f;
                if (alignment < .16f) continue;
                float score = .62f * alignment + .38f * (1f - distance / range);
                if (target == preferredTarget) score += .10f;
                if (score <= bestScore || !TryAutomaticDirection(target, origin, range, out var heading)) continue;
                bestScore = score;
                direction = heading;
                best = target;
            }
            Array.Clear(targetQuery, 0, Mathf.Min(count, targetQuery.Length));
            visitedTargets.Clear();
            return best;
        }

        private bool TryManualDirection(RangedLoadout.Shot shot, Vector3 origin, out Vector3 direction)
        {
            var cam = Camera.main;
            direction = Vector3.zero;
            if (cam == null) return false;
            Ray aim=cam.ViewportPointToRay(new Vector3(.5f,.5f));
            Vector3 point=aim.GetPoint(shot.range+Vector3.Distance(aim.origin,origin));
            Collider sightCollider = null;
            foreach (var hit in Sweep(aim.origin, aim.direction, Vector3.Distance(point, aim.origin), 0))
            {
                if (hit.collider.transform.IsChildOf(player.transform)) continue;
                point = hit.point;
                sightCollider = hit.collider;
                break;
            }
            direction = (point - origin).normalized;
            if (Vector3.Dot(direction, aim.direction) <= 0f)
            {
                // At point-blank range the hand can extend beyond the visible surface of the aimed actor.
                // Keep the exact sight intersection and the muzzle sweep, including any cover between them.
                var aimedActor = sightCollider != null ? sightCollider.GetComponentInParent<CombatantBehaviour>() : null;
                if (aimedActor == null) return false;
                Vector3 flatSight = Vector3.ProjectOnPlane(aim.direction, Vector3.up).normalized;
                Vector3 targetOffset = aimedActor.transform.position - player.transform.position;
                // Elevation must not turn a visible face above the hand into a target behind the player.
                // Allow contacts at the side of the player's capsule as well as across its forward plane.
                if (Vector3.Dot(targetOffset, flatSight) < -player.GetComponent<CharacterController>().radius)
                    return false;
                if (direction == Vector3.zero) direction = aim.direction;
            }
            return true;
        }

        private void Emit()
        {
            var shot = pending;
            pending = null;
            recovery = shot.recovery;
            var chosen = pendingTarget;
            pendingTarget = null;
            if (!TryShotOrigin(out _, out Vector3 origin)) return;
            Vector3 direction = shotDirection;
            if (chosen) direction = TryAutomaticDirection(chosen, origin, shot.range, out var heading) ? heading : automaticFallback;
            EmitShot(shot, pendingSlot, origin, direction, multiplier, shot.range, shot.count);
        }

        private void TickPrimary(float dt)
        {
            var step = primary;
            if (step == null) return;
            PrimaryElapsed += dt;
            var shot = config.slots[0];
            while (nextPrimaryHit < step.hits.Length && step.hits[nextPrimaryHit].time <= PrimaryElapsed)
            {
                var hit = step.hits[nextPrimaryHit++];
                if (!TryShotOrigin(out var center, out var origin)) continue;
                float range = shot.range * step.rangeScale;
                automaticFallback = player.transform.forward;
                preferredTarget = SelectTarget(center, origin, range, out var direction);
                if (PrimaryAttackSequence.TraceEnabled) PrimaryAttackSequence.Trace("release", step.action, nextPrimaryHit - 1);
                EmitShot(shot, 0, origin, direction, hit.power * primaryScale, range, 1);
            }
            if (PrimaryElapsed >= step.duration) CancelPrimary();
        }

        private void EmitShot(RangedLoadout.Shot shot, int slot, Vector3 origin, Vector3 direction, float damageScale, float range, int count)
        {
            firedAt = Time.time;
            releasedSlot = slot;
            releaseOrigin = origin;
            shotDirection = direction;
            var cue = IsArcher ? AudioCue.BowRelease : FelixAudio.CastCue(shot.damageType);
            FelixAudio.Instance?.Play(cue, origin, releasedSlot == 4 ? .84f : .61f, source.State.Id);
            var style = Presentation(shot);
            effects.Release(source, origin, direction, style);
            for(int i=0;i<count;i++)
            {
                Vector3 heading=Quaternion.AngleAxis((i-(count-1)*.5f)*shot.spread,Vector3.up)*direction;
                GameObject view=TakeView();
                view.name=shot.id; view.transform.SetPositionAndRotation(origin,Quaternion.LookRotation(heading));
                bool arrow=config.classId==TrialCharacter.Archer;
                view.GetComponent<MeshFilter>().sharedMesh=arrow ? arrowMesh : shot.damageType==DamageType.Arcane || shot.radius>0 ? orbMesh : shardMesh;
                view.transform.localScale=arrow ? Vector3.one : (shot.damageType==DamageType.Lightning ? new Vector3(.09f,.09f,.72f) :
                    shot.radius>0 ? Vector3.one*.28f : new Vector3(.15f,.15f,.29f))*Mathf.Sqrt(damageScale);
                var trail=view.GetComponent<TrailRenderer>();
                effects.StyleTrail(trail, style, damageScale);
                trail.emitting = true;
                tint.SetColor("_BaseColor", Color.Lerp(style.Tint, Color.white, .21f));
                view.GetComponent<MeshRenderer>().SetPropertyBlock(tint);
                flying.Add(new Missile { view=view,direction=heading,distance=range,shot=shot,damage=shot.damage*damageScale,
                    remainingTargets=shot.targets,slot=releasedSlot,hits=new CombatHitSequence(source.State),style=style });
            }
        }

        private CombatVfxProfile Presentation(RangedLoadout.Shot shot) =>
            CombatVfxProfiles.TryGet(shot.id, out var style) ? style :
                new CombatVfxProfile(IsArcher ? FxForm.Arrow : FxForm.Orb, shot.color, IsArcher ? .035f : .10f, .16f, 8);
        private static Mesh BuildMissileMesh(bool arrow)
        {
            var vertices=new List<Vector3>();var triangles=new List<int>();
            void Face(Vector3 a,Vector3 b,Vector3 c)
            {
                int start=vertices.Count;vertices.Add(a);vertices.Add(b);vertices.Add(c);
                triangles.Add(start);triangles.Add(start+1);triangles.Add(start+2);
            }
            Vector3 Ring(int i,float radius,float z)
            {
                float angle=i*Mathf.PI*.5f;
                return new Vector3(Mathf.Cos(angle)*radius,Mathf.Sin(angle)*radius,z);
            }
            for(int i=0;i<4;i++)
            {
                if(!arrow)
                {
                    Face(Ring(i,.48f,-.12f),Ring(i+1,.48f,-.12f),Vector3.forward*.65f);
                    Face(Ring(i+1,.48f,-.12f),Ring(i,.48f,-.12f),Vector3.back*.5f);
                    continue;
                }
                var a=Ring(i,.018f,-.38f);var b=Ring(i+1,.018f,-.38f);
                var c=Ring(i,.018f,.18f);var d=Ring(i+1,.018f,.18f);
                Face(a,b,c);Face(b,d,c);
                Face(Ring(i,.061f,.16f),Ring(i+1,.061f,.16f),Vector3.forward*.37f);
                var vane=Ring(i,.064f,-.36f);Face(a,c*.1f+Vector3.back*.23f,vane);Face(vane,c*.1f+Vector3.back*.23f,a);
            }
            var mesh=new Mesh{name=arrow?"Fletched arrow":"Faceted magic shard"};
            mesh.SetVertices(vertices);mesh.SetTriangles(triangles,0);mesh.RecalculateNormals();return mesh;
        }

        private GameObject TakeView()
        {
            if(pool.Count>0){var old=pool.Pop();old.SetActive(true);return old;}
            var view=GameObject.CreatePrimitive(config.classId==TrialCharacter.Archer ? PrimitiveType.Cube : PrimitiveType.Sphere);
            var c=view.GetComponent<Collider>(); c.enabled=false;Object.Destroy(c);
            view.transform.SetParent(projectiles.transform,false);
            view.GetComponent<MeshRenderer>().sharedMaterial=material;
            var trail=view.AddComponent<TrailRenderer>();trail.sharedMaterial=material;trail.minVertexDistance=.04f;
            trail.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;trail.emitting=false;
            return view;
        }
        private bool Advance(Missile m,float dt)
        {
            Vector3 start=m.view.transform.position;
            float step=Mathf.Min(m.distance,dt*m.shot.speed);
            foreach(var c in Physics.OverlapSphere(start,.045f,WorldMask,QueryTriggerInteraction.Collide))
                if(IsShotSurface(c) && Impact(m,c,start)) return false;
            foreach(var hit in Sweep(start,m.direction,step,.045f))
                if(Impact(m,hit.collider,hit.point)) return false;
            m.view.transform.position=start+m.direction*step;
            m.distance-=step;return m.distance>.0001f;
        }
        private bool Impact(Missile m,Collider collider,Vector3 point)
        {
            var target=collider.GetComponentInParent<CombatantBehaviour>();
            if(target==source || collider.transform.IsChildOf(player.transform)) return false;
            if(target!=null && (target.State.Faction==source.State.Faction || target.State.IsDead)) return false;
            if(m.shot.radius>0)
            {
                m.reason=target!=null ? ProjectileEnd.Target : ProjectileEnd.Obstacle;
                if(target!=null) Apply(m,target,point,target.DirectMultiplier(point,collider));
                Vector3 blast=point-m.direction*.06f;
                effects.Area(source, blast, m.shot.radius, m.style);
                foreach(var c in Physics.OverlapSphere(blast,m.shot.radius,WorldMask,QueryTriggerInteraction.Ignore))
                {
                    var other=c.GetComponentInParent<CombatantBehaviour>();
                    if(other==null || other==target || other==source) continue;
                    Vector3 nearest=c.ClosestPoint(blast), path=nearest-blast;
                    bool blocked=false;
                    foreach(var h in Sweep(blast,path.normalized,path.magnitude,0))
                        if(h.collider.GetComponentInParent<CombatantBehaviour>()==null){blocked=true;break;}
                    if(!blocked) Apply(m,other,nearest);
                }
                return true;
            }
            if(target==null)
            {
                m.reason=ProjectileEnd.Obstacle;
                effects.Obstacle(source, point, m.direction, m.style);
                return true;
            }
            if(!Apply(m,target,point,target.DirectMultiplier(point,collider)) || --m.remainingTargets>0) return false;
            m.reason=ProjectileEnd.Target;return true;
        }
        private bool Apply(Missile m,CombatantBehaviour target,Vector3 point,float directMultiplier=1f)
        {
            var art=m.shot.cultivated;
            if (directMultiplier>1f && art?.effect=="precision") directMultiplier=Mathf.Max(directMultiplier,art.weakPoint);
            var result=m.hits.RegisterHit(target.State,new CombatHit(0,0,m.shot.damageType,m.damage,true,directMultiplier));
            if(result.Outcome!=HitOutcome.Applied || result.AppliedDamage<=0) return false;
            target.PresentImpact(new MeleeImpact(result,point,m.direction,.34f));
            stop?.Request(result,m.shot.hitStopMs);
            GrowthCombatEffects.Apply(art, source.State, target);
            landed(result,m.slot);
            if (art?.effect=="chain") Fork(m,art,target,point);
            return true;
        }
        private void Fork(Missile missile,GrowthCatalog.Art art,CombatantBehaviour first,Vector3 pivot)
        {
            CombatantBehaviour candidate=null;
            Vector3 endpoint=default;
            float best=art.radius*art.radius;
            foreach (var collider in Physics.OverlapSphere(pivot,art.radius,WorldMask,QueryTriggerInteraction.Ignore))
            {
                var actor=collider.GetComponentInParent<CombatantBehaviour>();
                if (actor==null || actor==first || actor.State.Faction==source.State.Faction ||
                    actor.State.Faction==CombatFaction.Neutral || actor.State.IsDead) continue;
                Vector3 point=collider.ClosestPoint(pivot), path=point-pivot;
                if (path.sqrMagnitude>=best) continue;
                bool blocked=false;
                foreach (var hit in Sweep(pivot,path.normalized,path.magnitude,0))
                    if (hit.collider.GetComponentInParent<CombatantBehaviour>()==null) { blocked=true; break; }
                if (blocked) continue;
                candidate=actor; endpoint=point; best=path.sqrMagnitude;
            }
            if (candidate==null) return;
            var result=missile.hits.RegisterHit(candidate.State,new CombatHit(0,0,DamageType.Lightning,art.tickDamage));
            if (result.Outcome==HitOutcome.Applied && result.AppliedDamage>0)
            {
                candidate.PresentImpact(new MeleeImpact(result,endpoint,(endpoint-pivot).normalized,.28f));
                effects.Chain(source, pivot, endpoint);
            }
        }

        private void Recycle(int index)
        {
            var m=flying[index]; m.hits.Close();
            if(m.view!=null){m.view.SetActive(false);pool.Push(m.view);}
            flying.RemoveAt(index);
            Ended?.Invoke(m.hits.Id,m.reason);
        }
        public void Clear()
        {
            Interrupt();recovery=0;
            preferredTarget = pendingTarget = null;
            for(int i=flying.Count-1;i>=0;i--) {flying[i].reason=ProjectileEnd.Cancelled;Recycle(i);}
            effects.ClearRibbons(source);
        }
        public void Dispose(){Clear(); Object.Destroy(projectiles); Object.Destroy(arrowMesh);Object.Destroy(shardMesh);}
    }
}
