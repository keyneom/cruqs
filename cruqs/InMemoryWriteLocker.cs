using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace cruqs
{
    /// <summary>
    /// Process-local write lock suitable for samples and single-node tests.
    /// Not safe across processes or machines.
    /// </summary>
    public sealed class InMemoryWriteLocker : IWriteLocker
    {
        private readonly HashSet<string> _locks = new();
        private readonly object _gate = new();

        public Task<bool> Lock(string aggregateId, string lockingInstanceId, TimeSpan? optionalExpiration = null)
        {
            lock (_gate) return Task.FromResult(_locks.Add(aggregateId));
        }

        public Task<bool> Lock(IEnumerable<string> aggregateIds, string lockingInstanceId, TimeSpan? optionalExpiration = null)
        {
            lock (_gate)
            {
                var list = aggregateIds as IList<string> ?? aggregateIds.ToList();
                foreach (var id in list)
                {
                    if (_locks.Contains(id)) return Task.FromResult(false);
                }
                foreach (var id in list)
                {
                    _locks.Add(id);
                }
                return Task.FromResult(true);
            }
        }

        public Task<bool> Release(string aggregateId)
        {
            lock (_gate) return Task.FromResult(_locks.Remove(aggregateId));
        }

        public Task<bool> Release(IEnumerable<string> aggregateIds)
        {
            lock (_gate)
            {
                foreach (var id in aggregateIds)
                {
                    _locks.Remove(id);
                }
                return Task.FromResult(true);
            }
        }
    }
}
