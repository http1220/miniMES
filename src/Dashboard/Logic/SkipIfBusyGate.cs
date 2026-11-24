using System;
using System.Threading;

namespace Dashboard.Logic
{
    public sealed class SkipIfBusyGate
    {
        private int busy;

        public bool TryEnter()
        {
            return Interlocked.CompareExchange(ref busy, 1, 0) == 0;
        }

        public void Exit()
        {
            if (Interlocked.CompareExchange(ref busy, 0, 1) == 0)
                throw new InvalidOperationException("The gate is not held.");
        }
    }
}
