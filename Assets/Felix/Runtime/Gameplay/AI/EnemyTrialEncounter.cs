#nullable enable

using System;
using System.Collections.Generic;
using Felix.Core.Combat;
using Felix.Runtime.Combat;
using UnityEngine;

namespace Felix.Runtime.AI
{
    public sealed class EnemyTrialEncounter : MonoBehaviour
    {
        [SerializeField] private MeleeEnemy enemyPrefab = null!;
        [SerializeField] private Transform spawn = null!;
        [SerializeField] private GameObject lootMarker = null!;

        private readonly List<GameObject> drops = new();
        private MeleeEnemy? enemy;
        private CombatantBehaviour? player;
        private EnemyRespawnTimer? respawn;
        private Action<Guid, Vector3>? growthReward;

        internal MeleeEnemy Prefab => enemyPrefab;
        public MeleeEnemy? Enemy => enemy;
        public Vector3 SpawnPosition => spawn.position;
        public int RewardCount { get; private set; }
        public double RespawnRemaining => respawn?.Remaining ?? 0d;

        public void Begin(CombatantBehaviour target, HitStopController? hitStop = null, Action<Guid, Vector3>? reward = null)
        {
            End();
            player = target;
            growthReward = reward;
            respawn = new EnemyRespawnTimer(enemyPrefab.Definition.RespawnDelay);
            var spawned = Instantiate(enemyPrefab, spawn.position, spawn.rotation, transform);
            if (!spawned.SpawnAt(spawn.position, target))
            {
                spawned.gameObject.SetActive(false);
                Destroy(spawned.gameObject);
                return;
            }
            spawned.GetComponent<MeleeAttackBehaviour>().SetHitStop(hitStop);
            enemy = spawned;
            enemy.Defeated += OnEnemyDefeated;
        }

        private void Update()
        {
            if (HitStopController.IsFrozen) return;
            if (enemy != null && player != null && respawn?.Tick(Time.deltaTime) == true &&
                !enemy.SpawnAt(spawn.position, player))
            {
                // Fail closed if the active NavMesh no longer contains the spawn.
                enemy.Defeated -= OnEnemyDefeated;
                enemy.gameObject.SetActive(false);
                Destroy(enemy.gameObject);
                enemy = null;
            }
        }

        private void OnEnemyDefeated(DamageResult hit)
        {
            if (enemy == null || respawn?.Schedule() != true || player == null || hit.SourceId != player.State.Id)
            {
                return;
            }

            if (growthReward != null)
            {
                RewardCount++;
                growthReward(hit.TargetId, enemy.transform.position);
                return;
            }

            if (!string.IsNullOrWhiteSpace(enemy.Definition.LootTableId))
            {
                GameObject marker = CreateLootMarker(enemy.transform.position);
                drops.Add(marker);
                RewardCount++;
            }
        }

        internal GameObject CreateLootMarker(Vector3 ground)
        {
            GameObject marker = Instantiate(lootMarker, ground + Vector3.up * 0.3f,
                Quaternion.Euler(30f, 45f, 20f), transform);
            marker.SetActive(true);
            return marker;
        }

        private void OnDisable() => End();
        internal void DismissPracticeOpponent() => End();

        private void End()
        {
            if (enemy != null)
            {
                enemy.Defeated -= OnEnemyDefeated;
                enemy.gameObject.SetActive(false);
                Destroy(enemy.gameObject);
            }
            enemy = null;
            foreach (GameObject drop in drops)
            {
                if (drop != null)
                {
                    drop.SetActive(false);
                    Destroy(drop);
                }
            }
            drops.Clear();
            RewardCount = 0;
            player = null;
            respawn = null;
            growthReward = null;
        }
    }
}
