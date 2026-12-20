using System;
using System.Collections.Generic;
using SabberStoneCore.Kettle;

namespace SabberStoneCore.Presentation
{
    internal sealed class SubSpellBatch : IDisposable
    {
        private readonly PowerHistory _history;

        private SubSpellBatch(PowerHistory history, string prefab, int sourceId, List<int> targets)
        {
            _history = history;
            history.Add(new PowerHistorySubSpellStart {
                SpellPrefabGuid = prefab, Source = sourceId, Targets = targets
            });
        }

        internal static SubSpellBatch Open(PowerHistory history, string prefab, int sourceId, List<int> targets) =>
            history?.CurrentBlock == null ? null : new SubSpellBatch(history, prefab, sourceId, targets);

        public void Dispose() => _history.Add(new PowerHistorySubSpellEnd());
    }
}
