using System;
using System.Threading;

namespace PKHeX.Core.AutoMod;

/// <summary>
/// Synchronous, reentrant exclusion for plugin repair kernels. Never hold this
/// across await or a UI callback. Not a lock for arbitrary PKHeX Core callers.
/// </summary>
internal static class RepairCoreGate
{
    private static readonly object Sync = new();

    internal static IDisposable Enter(CancellationToken cancellationToken = default)
    {
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            APILegality.CheckSearchBudget();
            if (!Monitor.TryEnter(Sync, 25))
                continue;
            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                APILegality.CheckSearchBudget();
                return new Lease();
            }
            catch
            {
                Monitor.Exit(Sync);
                throw;
            }
        }
    }

    private sealed class Lease : IDisposable
    {
        private bool disposed;
        public void Dispose()
        {
            if (disposed) return;
            Monitor.Exit(Sync);
            disposed = true;
        }
    }
}
