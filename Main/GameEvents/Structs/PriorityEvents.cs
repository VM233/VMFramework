using System;
using System.Collections;
using System.Collections.Generic;
using Sirenix.OdinInspector;

namespace VMFramework.GameEvents
{
    public class PriorityEvents<TDelegate> : IReadOnlyCollection<TDelegate>, IReadOnlyPriorityEvents<TDelegate>
        where TDelegate : Delegate
    {
        public int Count => priorityLookup.Count;

        [ShowInInspector]
        private readonly SortedList<int, CallbackGroup> callbacks = new();

        [ShowInInspector]
        protected readonly Dictionary<TDelegate, int> priorityLookup = new();

        private readonly CombinedCallbackCollection combinedCallbacks;
        private int version;

        public PriorityEvents()
        {
            combinedCallbacks = new CombinedCallbackCollection(this);
        }

        public CombinedCallbackCollection GetCombinedCallbacks()
        {
            return combinedCallbacks;
        }

        public void Clear()
        {
            callbacks.Clear();
            priorityLookup.Clear();
            version++;
        }

        public void Add(int priority, TDelegate callback)
        {
            if (callback == null)
            {
                throw new ArgumentNullException(nameof(callback));
            }

            if (priorityLookup.TryAdd(callback, priority) == false)
            {
                return;
            }

            if (callbacks.TryGetValue(priority, out var group) == false)
            {
                group = new CallbackGroup();
            }

            group.Add(callback);
            callbacks[priority] = group;
            version++;
        }

        public void Remove(TDelegate callback)
        {
            if (callback == null)
            {
                throw new ArgumentNullException(nameof(callback));
            }

            if (priorityLookup.Remove(callback, out var priority) == false)
            {
                return;
            }

            var group = callbacks[priority];
            group.Remove(callback);
            version++;

            if (group.Count == 0)
            {
                callbacks.Remove(priority);
                return;
            }

        }

        public IEnumerator<TDelegate> GetEnumerator()
        {
            return priorityLookup.Keys.GetEnumerator();
        }

        IEnumerator IEnumerable.GetEnumerator()
        {
            return GetEnumerator();
        }

        private sealed class CallbackGroup
        {
            private readonly List<TDelegate> registrations = new();
            private TDelegate combined;

            public int Count => registrations.Count;

            public void Add(TDelegate callback)
            {
                registrations.Add(callback);
                combined = null;
            }

            public void Remove(TDelegate callback)
            {
                registrations.Remove(callback);
                combined = null;
            }

            public TDelegate GetCombinedCallback()
            {
                if (combined == null)
                {
                    combined = Compose(0, registrations.Count);
                }
                return combined;
            }

            private TDelegate Compose(int start, int count)
            {
                if (count == 1)
                {
                    return registrations[start];
                }
                int leftCount = count / 2;
                return (TDelegate)Delegate.Combine(Compose(start, leftCount),
                    Compose(start + leftCount, count - leftCount));
            }
        }

        public sealed class CombinedCallbackCollection : IReadOnlyCollection<TDelegate>
        {
            private readonly PriorityEvents<TDelegate> owner;

            internal CombinedCallbackCollection(PriorityEvents<TDelegate> owner)
            {
                this.owner = owner;
            }

            public int Count => owner.callbacks.Count;

            public Enumerator GetEnumerator() => new(owner);

            IEnumerator<TDelegate> IEnumerable<TDelegate>.GetEnumerator() => GetEnumerator();
            IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

            public struct Enumerator : IEnumerator<TDelegate>
            {
                private readonly PriorityEvents<TDelegate> owner;
                private int version;
                private int index;
                private bool completed;

                public TDelegate Current { get; private set; }
                object IEnumerator.Current => Current;

                internal Enumerator(PriorityEvents<TDelegate> owner)
                {
                    this.owner = owner;
                    version = 0;
                    index = -1;
                    completed = false;
                    Current = null;
                }

                public bool MoveNext()
                {
                    if (completed) return false;
                    if (index == -1) version = owner.version;

                    if (version != owner.version)
                    {
                        completed = true;
                        throw new InvalidOperationException("Priority event registrations changed during enumeration.");
                    }

                    index++;
                    if (index >= owner.callbacks.Count)
                    {
                        completed = true;
                        Current = null;
                        return false;
                    }

                    Current = owner.callbacks.Values[index].GetCombinedCallback();
                    return true;
                }

                void IEnumerator.Reset() => throw new NotSupportedException();
                void IDisposable.Dispose() { }
            }
        }
    }
}
