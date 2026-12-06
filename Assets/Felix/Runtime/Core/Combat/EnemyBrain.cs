using System;

namespace Felix.Core.Combat
{
    public enum EnemyState { Idle, Chase, Attack, Hit, Return, Dead }

    public sealed class EnemyBrain
    {
        public EnemyState State { get; private set; }

        public EnemyState Decide(bool targetInLeash, bool alert, bool canStrike, bool isSwinging, bool atHome, bool hitPause)
        {
            if (State == EnemyState.Dead)
            {
                return State;
            }
            if (State == EnemyState.Return || !targetInLeash)
            {
                State = atHome ? EnemyState.Idle : EnemyState.Return;
            }
            else if (State == EnemyState.Idle && !alert)
            {
                return State;
            }
            else if (isSwinging || canStrike && !hitPause)
            {
                State = EnemyState.Attack;
            }
            else
            {
                State = hitPause ? EnemyState.Hit : EnemyState.Chase;
            }
            return State;
        }

        public void Die() => State = EnemyState.Dead;
    }

    public sealed class EnemyRespawnTimer
    {
        private readonly float delay;

        public EnemyRespawnTimer(float delay)
        {
            if (!CombatNumbers.IsPositive(delay))
            {
                throw new ArgumentOutOfRangeException(nameof(delay));
            }
            this.delay = delay;
        }

        public bool IsPending { get; private set; }
        public double Remaining { get; private set; }

        public bool Schedule()
        {
            if (IsPending)
            {
                return false;
            }
            Remaining = delay;
            IsPending = true;
            return true;
        }

        public bool Tick(float gameDelta)
        {
            if (!IsPending || !CombatNumbers.IsPositive(gameDelta))
            {
                return false;
            }
            Remaining = Math.Max(0d, Remaining - gameDelta);
            if (Remaining > 0d)
            {
                return false;
            }
            IsPending = false;
            return true;
        }
    }
}
