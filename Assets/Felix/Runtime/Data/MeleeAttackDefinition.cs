using System;
using Felix.Core.Combat;
using UnityEngine;

namespace Felix.Data
{
    [CreateAssetMenu(fileName = "MeleeAttack", menuName = "FELIX/Melee Attack")]
    public sealed class MeleeAttackDefinition : ScriptableObject
    {
        [SerializeField] private DamageType damageType = DamageType.Slash;
        [SerializeField, Min(0.01f)] private float baseDamage = 20f;
        [SerializeField, Min(0f)] private float windup = 0.15f;
        [SerializeField, Min(0.01f)] private float active = 0.1f;
        [SerializeField, Min(0f)] private float recovery = 0.25f;
        [SerializeField, Min(0.01f)] private float reach = 2.25f;
        [SerializeField, Range(1f, 180f)] private float arcDegrees = 100f;
        [SerializeField, Min(0f)] private float originHeight = 0.9f;
        [SerializeField] private LayerMask geometryMask = ~0;
        [SerializeField] private WindowSettings[] hitWindows = Array.Empty<WindowSettings>();

        [SerializeField, Min(0f)] private float hitStopMilliseconds;

        [SerializeField, Range(0f, 2f)] private float impactStrength;

        public Felix.Core.Adventure.GrowthCatalog.Art CultivatedArt { get; private set; }

        public static MeleeAttackDefinition Cultivated(Felix.Core.Adventure.GrowthCatalog.Art art,float damage)
        {
            var asset=CreateInstance<MeleeAttackDefinition>();
            asset.name=art.id;
            asset.CultivatedArt=art;
            asset.damageType=(DamageType)art.type;
            asset.baseDamage=damage;
            asset.windup=art.windup;
            asset.recovery=art.recovery;
            asset.reach=art.reach;
            asset.arcDegrees=art.angle;
            asset.hitStopMilliseconds=art.hitStop;
            asset.impactStrength=art.hitStop>=75?1.25f:.65f;
            if (art.count>1)
            {
                asset.hitWindows=new WindowSettings[art.count];
                for (int i=0;i<art.count;i++) asset.hitWindows[i]=new WindowSettings {start=art.windup+i*.14f,duration=.08f};
            }
            return asset;
        }

        public float HitStopMilliseconds => hitStopMilliseconds;
        public float CycleDuration => windup + active + recovery;
        public float ImpactStrength => Mathf.Clamp(impactStrength, 0f, 2f);

        public AttackSpec Spec
        {
            get
            {
                if (hitWindows.Length == 0)
                {
                    return new AttackSpec(damageType, baseDamage, windup, active, recovery);
                }

                var windows = new AttackWindow[hitWindows.Length];
                for (int index = 0; index < windows.Length; index++)
                {
                    windows[index] = new AttackWindow(hitWindows[index].start, hitWindows[index].duration);
                }
                return new AttackSpec(damageType, baseDamage, recovery, windows);
            }
        }
        public float Reach => reach;
        public float ArcDegrees => arcDegrees;
        public float OriginHeight => originHeight;
        public LayerMask GeometryMask => geometryMask;

        public bool IsValid => Spec.IsValid && reach > 0f && !float.IsInfinity(reach) &&
            arcDegrees > 0f && arcDegrees <= 180f && originHeight >= 0f && !float.IsInfinity(originHeight) &&
            geometryMask.value != 0;

        public MeleeAttackDefinition ForPrimaryStep(PrimaryAttackCatalog.Step step, float damageScale)
        {
            var definition = Instantiate(this);
            var contact = step.hits[0];
            definition.name = step.action;
            definition.baseDamage *= damageScale * contact.power;
            definition.windup = contact.time;
            definition.active = contact.active;
            definition.recovery = step.duration - contact.time - contact.active;
            definition.reach *= step.rangeScale;
            definition.hitWindows = Array.Empty<WindowSettings>();
            return definition;
        }

        [Serializable]
        private struct WindowSettings
        {
            public float start;
            public float duration;
        }
    }
}
