using System;
using System.Collections.Generic;
using Felix.Core.Adventure;
using UnityEngine;

namespace Felix.Data
{
    [Serializable]
    public sealed class PrimaryAttackCatalog
    {
        [Serializable]
        public sealed class Hit
        {
            public float time, active, power;
        }

        [Serializable]
        public sealed class Step
        {
            public string action;
            public float duration, link, buffer, recoveryGrace, dodgeFrom, skillFrom, moveFrom, rangeScale, travel;
            public Hit[] hits;
            public float Link => link > 0f ? link : duration;
        }

        [Serializable]
        public sealed class Chain
        {
            public string profession;
            public Step[] steps;

            public float DamageScale(float oldCycle)
            {
                float duration = 0, relativeDamage = 0;
                foreach (var step in steps)
                {
                    duration += step.Link;
                    foreach (var hit in step.hits) relativeDamage += hit.power;
                }
                return duration / (oldCycle * relativeDamage);
            }
        }

        public Chain[] chains;
        private static PrimaryAttackCatalog cached;

        public static PrimaryAttackCatalog Load()
        {
            if (cached != null) return cached;
            var asset = Resources.Load<TextAsset>("PrimaryAttackChains");
            if (!asset) throw new InvalidOperationException("Missing PrimaryAttackChains configuration.");
            var catalog = JsonUtility.FromJson<PrimaryAttackCatalog>(asset.text);
            catalog.Validate();
            return cached = catalog;
        }

        public Chain Find(string profession) => Array.Find(chains, chain => chain.profession == profession);

        private void Validate()
        {
            if (chains == null || chains.Length != 3) throw new InvalidOperationException("Three primary attack chains are required.");
            var professions = new HashSet<string>();
            var actions = new HashSet<string>();
            foreach (var chain in chains)
            {
                int count = chain.profession switch
                {
                    TrialCharacter.Swordsman or TrialCharacter.Mage => 4,
                    TrialCharacter.Archer => 5,
                    _ => 0
                };
                if (count == 0 || !professions.Add(chain.profession) || chain.steps?.Length != count)
                    throw new InvalidOperationException("Invalid primary chain: " + chain.profession);
                for (int i = 0; i < count; i++) ValidateStep(chain, i, actions);
            }
        }

        private static void ValidateStep(Chain chain, int index, HashSet<string> actions)
        {
            var step = chain.steps[index];
            int count = chain.profession == TrialCharacter.Archer && index == 3 ? 2 : 1;
            if (string.IsNullOrWhiteSpace(step.action) || !actions.Add(step.action) ||
                !(step.duration > 0f && step.duration <= 2f && step.buffer >= .15f && step.buffer <= .25f &&
                  step.buffer < step.Link && step.Link <= step.duration &&
                  step.recoveryGrace >= 0f && step.recoveryGrace <= .35f &&
                  step.dodgeFrom >= 0f && step.dodgeFrom <= step.duration &&
                  step.skillFrom >= 0f && step.skillFrom <= step.duration &&
                  step.moveFrom >= 0f && step.moveFrom <= step.duration &&
                  step.rangeScale > 0f && step.rangeScale <= 1f && step.travel >= 0f && step.travel <= .55f) ||
                step.hits?.Length != count)
                throw new InvalidOperationException("Invalid primary attack step: " + step.action);

            float previous = -1f;
            foreach (var hit in step.hits)
            {
                bool melee = chain.profession == TrialCharacter.Swordsman;
                if (!(hit.time > previous && hit.time > 0f && hit.active >= 0f &&
                      (melee ? hit.active > 0f : hit.active == 0f) &&
                      hit.time + hit.active < step.Link &&
                      hit.power > 0f && hit.power <= 3f))
                    throw new InvalidOperationException("Invalid primary attack contact: " + step.action);
                previous = hit.time + hit.active;
            }
            if (step.moveFrom < previous)
                throw new InvalidOperationException("Movement recovery precedes the last contact: " + step.action);
        }
    }
}
