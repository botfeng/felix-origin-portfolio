using System;

namespace Felix.Core.Skills
{
    public sealed class ChargeState
    {
        private readonly double minimum, full, maximumFactor;
        private double elapsed;
        public bool Active { get; private set; }
        public float Fraction => (float)(elapsed/full);
        public ChargeState(float minimum,float full,float maximumFactor)
        {
            if (!(minimum>0 && full>minimum && maximumFactor>=1) || float.IsInfinity(maximumFactor) || float.IsInfinity(full))
                throw new ArgumentOutOfRangeException(nameof(full));
            this.minimum=minimum;this.full=full;this.maximumFactor=maximumFactor;
        }
        public bool Begin()
        {
            if(Active) return false;
            Active=true;elapsed=0;return true;
        }
        public void Tick(float gameSeconds)
        {
            if(Active && gameSeconds>0 && !float.IsInfinity(gameSeconds)) elapsed=Math.Min(full,elapsed+gameSeconds);
        }
        public bool Release(out float multiplier)
        {
            bool valid=Active && elapsed>=minimum;
            multiplier=valid ? (float)(1+(maximumFactor-1)*(elapsed-minimum)/(full-minimum)) : 0f;
            Cancel();return valid;
        }
        public void Cancel(){elapsed=0;Active=false;}
    }
}
