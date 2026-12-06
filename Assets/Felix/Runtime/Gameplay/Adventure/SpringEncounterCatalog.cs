#nullable enable
using System;
using System.Collections.Generic;
using Felix.Data;
using Felix.Runtime.Presentation;
using UnityEngine;

namespace Felix.Runtime.Adventure
{
    internal static class SpringEncounterCatalog
    {
        [Serializable]
        private sealed class Catalog
        {
            public Entry[] forms = Array.Empty<Entry>();
        }

        [Serializable]
        private sealed class Entry
        {
            public string key = "";
            public string fallbackVisual = "";
            public float fittedHeight, fittedRadius;
            public FieldSpawn combat = new();
        }

        private static Dictionary<string, FieldSpawn>? forms;

        internal static FieldSpawn Create(string kind)
        {
            forms ??= Load();
            if (!forms.TryGetValue(kind, out var form))
                throw new InvalidOperationException("Unknown M11 encounter enemy: " + kind);
            return form.Copy();
        }

        private static Dictionary<string, FieldSpawn> Load()
        {
            var asset = Resources.Load<TextAsset>("M11Enemies");
            if (!asset) throw new InvalidOperationException("Missing M11 enemy catalogue.");
            var source = JsonUtility.FromJson<Catalog>(asset.text);
            var result = new Dictionary<string, FieldSpawn>(StringComparer.Ordinal);
            foreach (var entry in source.forms)
            {
                var enemy = entry.combat;
                if (string.IsNullOrEmpty(entry.key) || enemy == null ||
                    enemy.kind is not ("guard" or "slinger" or "elite" or "boss") ||
                    string.IsNullOrEmpty(enemy.visual) || enemy.level <= 0 || enemy.health <= 0 || enemy.attackPower <= 0 ||
                    enemy.speed <= 0 || enemy.leash <= 0 || enemy.xp < 0 || enemy.gold < 0 ||
                    !string.IsNullOrEmpty(enemy.id) || enemy.respawn != 0 ||
                    (!string.IsNullOrEmpty(entry.fallbackVisual) &&
                        (!float.IsFinite(entry.fittedHeight) || !float.IsFinite(entry.fittedRadius) ||
                         entry.fittedHeight < .90f || entry.fittedRadius <= 0 || entry.fittedRadius > entry.fittedHeight * .5f)) ||
                    ((enemy.role is "ranged" or "slinger" or "boss") &&
                        (enemy.projectileRange <= 0 || enemy.castWindup <= 0 || enemy.castRecovery <= 0)) ||
                    (!string.IsNullOrEmpty(enemy.attackAsset) && !Resources.Load<MeleeAttackDefinition>(enemy.attackAsset)) ||
                    !result.TryAdd(entry.key, enemy))
                    throw new InvalidOperationException("Invalid M11 enemy form: " + entry.key);
                enemy.id = enemy.eventId = enemy.camp = enemy.dropItem = "";
                enemy.attackAsset ??= "";
                enemy.role ??= "";
                if (!string.IsNullOrEmpty(entry.fallbackVisual))
                {
                    if (!FieldEnemyVisual.SpringPrefab(enemy.visual)) enemy.visual = entry.fallbackVisual;
                    else
                    {
                        enemy.height = entry.fittedHeight;
                        enemy.radius = entry.fittedRadius;
                    }
                }
            }
            return result;
        }
    }
}
