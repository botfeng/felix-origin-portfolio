#nullable enable

using System;
using System.Collections.Generic;

namespace Felix.Core.Combat
{
    // Shared by combatants in one combat scope. A caller supplies the depth policy explicitly.
    public sealed class CombatEffectQueue
    {
        private readonly int maximumDepth;
        private readonly Queue<(EffectLineage Lineage, Action Execute)> pending = new();
        private bool dispatching;

        public CombatEffectQueue(int maximumDepth)
        {
            if (maximumDepth < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(maximumDepth));
            }
            this.maximumDepth = maximumDepth;
        }

        public int CurrentDepth => CurrentLineage?.Depth ?? 0;
        internal EffectLineage? CurrentLineage { get; private set; }
        internal bool IsPublishing { get; private set; }

        public bool TryEnqueue(string effectId, Action execute)
        {
            if (!dispatching || CurrentDepth >= maximumDepth ||
                string.IsNullOrWhiteSpace(effectId) || execute == null)
            {
                return false;
            }
            for (EffectLineage? ancestor = CurrentLineage; ancestor != null; ancestor = ancestor.Parent)
            {
                if (string.Equals(ancestor.Id, effectId, StringComparison.Ordinal))
                {
                    return false;
                }
            }

            pending.Enqueue((new EffectLineage(effectId, CurrentDepth + 1, CurrentLineage), execute));
            return true;
        }

        internal T WithLineage<T>(EffectLineage? origin, Func<T> execute)
        {
            if (origin == null || dispatching)
            {
                return execute();
            }

            // A delayed hit keeps the origin of the effect that created its registration sequence.
            CurrentLineage = origin;
            try
            {
                return execute();
            }
            finally
            {
                CurrentLineage = null;
            }
        }

        internal void Publish(Action notify)
        {
            bool opensDispatch = !dispatching;
            EffectLineage? origin = CurrentLineage;
            dispatching = true;
            try
            {
                IsPublishing = true;
                try
                {
                    notify();
                }
                finally
                {
                    IsPublishing = false;
                }

                if (opensDispatch)
                {
                    while (pending.Count > 0)
                    {
                        (EffectLineage lineage, Action execute) = pending.Dequeue();
                        CurrentLineage = lineage;
                        execute();
                    }
                }
            }
            finally
            {
                if (opensDispatch)
                {
                    CurrentLineage = origin;
                    dispatching = false;
                    pending.Clear();
                }
            }
        }

        internal sealed class EffectLineage
        {
            public EffectLineage(string id, int depth, EffectLineage? parent)
            {
                Id = id;
                Depth = depth;
                Parent = parent;
            }

            public string Id { get; }
            public int Depth { get; }
            public EffectLineage? Parent { get; }
        }
    }
}
