using System;
using System.Collections.Generic;
using Sirenix.OdinInspector;
using Unity.Profiling;
using UnityEngine;
using VMFramework.Procedure;
using Stopwatch = System.Diagnostics.Stopwatch;

namespace VMFramework.Timers
{
    [ManagerCreationProvider(ManagerType.TimerCore)]
    [DisallowMultipleComponent]
    public class LogicTickManager : ManagerBehaviour<ILogicTickManager>, ILogicTickManager
    {
        public const int DEFAULT_TICKS_PER_SECOND = 30;
        public const double DEFAULT_TICK_GAP = 1.0 / DEFAULT_TICKS_PER_SECOND;

        private static readonly ProfilerMarker PreTickMarker = new("LogicTick.PreTick");
        private static readonly ProfilerMarker TickMarker = new("LogicTick.Tick");
        private static readonly ProfilerMarker NextTickActionsMarker = new("LogicTick.NextTickActions");
        private static readonly ProfilerMarker PreSimulationMarker = new("LogicTick.PreSimulation");
        private static readonly ProfilerMarker SimulationMarker = new("LogicTick.Simulation");
        private static readonly ProfilerMarker PostSimulationMarker = new("LogicTick.PostSimulation");
        private static readonly ProfilerMarker PostTickMarker = new("LogicTick.PostTick");

        public static float CurrentTickDeltaTime =>
            Instance?.TickDeltaTime ?? (float)DEFAULT_TICK_GAP;

        public static float CurrentTickInterpolationAlpha =>
            Instance?.TickInterpolationAlpha ?? 1;

        public bool autoStart = true;
        
        public bool enableTickGapOverride;
        
        [ShowIf(nameof(enableTickGapOverride))]
        public double tickGapOverride = DEFAULT_TICK_GAP;
        
        [ShowInInspector, DisplayAsString]
        public double TickGap { get; private set; }

        [ShowInInspector, DisplayAsString]
        public float TickDeltaTime => isIncreasingTick
            ? admittedTickDeltaTime
            : (float)TickGap;

        [ShowInInspector, DisplayAsString]
        public float TickInterpolationAlpha =>
            TickGap > 0
                ? Mathf.Clamp01((float)(TimeLeftOver / TickGap))
                : 1;
        
        [ShowInInspector, DisplayAsString]
        public bool IsTicking { get; private set; } = false;
        
        [ShowInInspector, DisplayAsString]
        public ulong Tick { get; private set; } = 0;
        
        [ShowInInspector, DisplayAsString]
        public double TimeLeftOver { get; private set; } = 0;

        public event Action OnPreTick;
        public event Action OnTick;
        public event Action OnPreSimulationTick;
        public event Action OnSimulationTick;
        public event Action OnPostSimulationTick;
        public event Action OnPostTick;

        public event Action OnNextTick
        {
            add => nextTickActions.Add(value);
            remove => nextTickActions.Remove(value);
        }
        
        protected readonly HashSet<Action> nextTickActions = new();
        protected readonly List<Action> nextTickActionsTemp = new();

        private bool isIncreasingTick;
        private float admittedTickDeltaTime;
        private double updateBudgetTimestampTicks = double.PositiveInfinity;

        protected override void Awake()
        {
            base.Awake();

            IsTicking = false;
            Tick = 0;
            TimeLeftOver = 0;
            isIncreasingTick = false;
            admittedTickDeltaTime = 0;
            SetTickGap(enableTickGapOverride
                ? tickGapOverride
                : DEFAULT_TICK_GAP);
            nextTickActions.Clear();
            nextTickActionsTemp.Clear();
        }

        protected override void OnBeforeInitStart()
        {
            base.OnBeforeInitStart();

            if (autoStart)
            {
                StartTick();
            }
        }

        public void IncreaseTick()
        {
            IncreaseTick(TickGap);
        }

        private void IncreaseTick(double admittedTickGap)
        {
            if (isIncreasingTick)
            {
                throw new InvalidOperationException(
                    "A Logic Tick cannot be advanced recursively.");
            }

            isIncreasingTick = true;
            admittedTickDeltaTime = (float)admittedTickGap;
            try
            {
                Tick++;

                using (PreTickMarker.Auto()) OnPreTick?.Invoke();

                using (TickMarker.Auto()) OnTick?.Invoke();

                using (NextTickActionsMarker.Auto())
                {
                    if (nextTickActions.Count > 0)
                    {
                        nextTickActionsTemp.Clear();
                        nextTickActionsTemp.AddRange(nextTickActions);
                        nextTickActions.Clear();

                        foreach (var action in nextTickActionsTemp)
                        {
                            action.Invoke();
                        }
                    }
                }

                using (PreSimulationMarker.Auto()) OnPreSimulationTick?.Invoke();

                using (SimulationMarker.Auto()) OnSimulationTick?.Invoke();

                using (PostSimulationMarker.Auto()) OnPostSimulationTick?.Invoke();

                using (PostTickMarker.Auto()) OnPostTick?.Invoke();
            }
            finally
            {
                isIncreasingTick = false;
            }
        }

        protected virtual void Update()
        {
            if (IsTicking == false)
            {
                return;
            }

            double deadline = double.IsPositiveInfinity(updateBudgetTimestampTicks)
                ? double.PositiveInfinity : Stopwatch.GetTimestamp() + updateBudgetTimestampTicks;
            AdvanceTimeUntil(Time.deltaTime, deadline);
        }

        public int AdvanceTime(double deltaTime) => AdvanceTimeUntil(deltaTime, double.PositiveInfinity);

        /// <summary>
        /// Advances complete ticks and retains any elapsed time left when the frame deadline is reached.
        /// The deadline uses the Stopwatch clock. One due tick can run even if the deadline has passed.
        /// </summary>
        internal int AdvanceTimeUntil(double deltaTime, double deadlineTimestamp)
        {
            if (double.IsNaN(deltaTime) ||
                double.IsInfinity(deltaTime) ||
                deltaTime < 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(deltaTime), deltaTime,
                    "Logic tick elapsed time must be finite and non-negative.");
            }

            if (IsTicking == false || deltaTime == 0)
            {
                return 0;
            }

            TimeLeftOver += deltaTime;
            var advancedTickCount = 0;
            while (IsTicking)
            {
                // A tick callback may deliberately change the cadence. The elapsed time paid by
                // the current tick must remain the gap that admitted it; the new gap applies to
                // the next scheduler decision.
                var admittedTickGap = TickGap;
                if (TimeLeftOver < admittedTickGap ||
                    (advancedTickCount != 0 && !double.IsPositiveInfinity(deadlineTimestamp) &&
                     Stopwatch.GetTimestamp() >= deadlineTimestamp))
                {
                    break;
                }

                IncreaseTick(admittedTickGap);
                TimeLeftOver -= admittedTickGap;
                advancedTickCount++;
            }

            return advancedTickCount;
        }

        /// <summary>Sets the automatic Update work budget. Explicit advancement remains synchronous.</summary>
        public void SetAutomaticUpdateBudget(TimeSpan budget)
        {
            if (budget <= TimeSpan.Zero)
                throw new ArgumentOutOfRangeException(nameof(budget));

            updateBudgetTimestampTicks = budget.TotalSeconds * Stopwatch.Frequency;
        }
        
        public void SetTickGap(double tickGap)
        {
            if (double.IsNaN(tickGap) ||
                double.IsInfinity(tickGap) ||
                tickGap <= 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(tickGap), tickGap,
                    "Logic tick gap must be finite and greater than zero.");
            }

            TickGap = tickGap;
        }

        [Button]
        public void StartTick()
        {
            IsTicking = true;
        }
        
        [Button]
        public void StopTick()
        {
            IsTicking = false;
        }
    }
}
