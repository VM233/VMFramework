using System;
using System.Reflection;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using VMFramework.Timers;

namespace VMFramework.Tests
{
    public sealed class LogicTickManagerTests
    {
        private GameObject managerObject;
        private LogicTickManager manager;

        [SetUp]
        public void SetUp()
        {
            managerObject = new GameObject(nameof(LogicTickManagerTests));
            Assert.That(ReferenceEquals(LogicTickManager.Instance, null), Is.True);
            manager = managerObject.AddComponent<LogicTickManager>();
            typeof(LogicTickManager).GetMethod("Awake", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(manager, null);
        }

        [TearDown]
        public void TearDown()
        {
            if (managerObject != null)
            {
                try
                {
                    typeof(LogicTickManager).GetMethod("OnDestroy", BindingFlags.Instance | BindingFlags.NonPublic)
                        .Invoke(manager, null);
                }
                finally { UnityEngine.Object.DestroyImmediate(managerObject); }
            }
            Assert.That(ReferenceEquals(LogicTickManager.Instance, null), Is.True);

        }

        [Test]
        public void IncreaseTickRunsSimulationPhasesAfterNextTickActions()
        {
            var order = new List<string>();
            Action deferredFromSimulation = () => order.Add("deferred");

            manager.OnPreTick += () => order.Add("pre");
            manager.OnTick += () => order.Add("logic");
            manager.OnNextTick += () => order.Add("next");
            manager.OnPreSimulationTick += () => order.Add("pre-simulation");
            manager.OnSimulationTick += () =>
            {
                order.Add("simulation");
                manager.OnNextTick += deferredFromSimulation;
            };
            manager.OnPostSimulationTick += () =>
                order.Add("post-simulation");
            manager.OnPostTick += () => order.Add("post");

            manager.IncreaseTick();

            Assert.That(order, Is.EqualTo(new[]
            {
                "pre",
                "logic",
                "next",
                "pre-simulation",
                "simulation",
                "post-simulation",
                "post"
            }));

            order.Clear();
            manager.IncreaseTick();

            Assert.That(order, Is.EqualTo(new[]
            {
                "pre",
                "logic",
                "deferred",
                "pre-simulation",
                "simulation",
                "post-simulation",
                "post"
            }));
        }

        [Test]
        public void AdvanceTimeUsesTheActiveTickGap()
        {
            manager.SetTickGap(0.25);
            manager.StartTick();

            var tickCount = 0;
            manager.OnTick += () => tickCount++;

            var advanced = manager.AdvanceTime(0.6);

            Assert.That(advanced, Is.EqualTo(2));
            Assert.That(tickCount, Is.EqualTo(2));
            Assert.That(manager.Tick, Is.EqualTo(2));
            Assert.That(manager.TickDeltaTime, Is.EqualTo(0.25f));
            Assert.That(manager.TimeLeftOver, Is.EqualTo(0.1).Within(0.000001));
            Assert.That(manager.TickInterpolationAlpha,
                Is.EqualTo(0.4f).Within(0.000001f));

            manager.StopTick();
            Assert.That(manager.AdvanceTime(1), Is.EqualTo(0));
            Assert.That(manager.Tick, Is.EqualTo(2));
        }

        [Test]
        public void TickGapChangesApplyAfterTheAdmittedTick()
        {
            manager.SetTickGap(0.25);
            manager.StartTick();
            var simulationDeltaTime = 0f;
            manager.OnTick += () =>
            {
                if (manager.Tick == 1)
                {
                    manager.SetTickGap(0.5);
                }
            };
            manager.OnSimulationTick += () =>
                simulationDeltaTime = manager.TickDeltaTime;

            var advanced = manager.AdvanceTime(0.6);

            Assert.That(advanced, Is.EqualTo(1));
            Assert.That(manager.Tick, Is.EqualTo(1));
            Assert.That(simulationDeltaTime,
                Is.EqualTo(0.25f));
            Assert.That(manager.TimeLeftOver,
                Is.EqualTo(0.35).Within(0.000001));
            Assert.That(manager.TickGap, Is.EqualTo(0.5));
            Assert.That(manager.TickDeltaTime,
                Is.EqualTo(0.5f));
        }

        [Test]
        public void AnOverBudgetFrameLeavesCompleteTicksForLaterFrames()
        {
            manager.SetTickGap(0.25);
            manager.StartTick();
            var simulated = new List<ulong>();
            manager.OnSimulationTick += () => simulated.Add(manager.Tick);

            Assert.That(manager.AdvanceTimeUntil(0.8, 0), Is.EqualTo(1));
            Assert.That(manager.TimeLeftOver, Is.EqualTo(0.55).Within(0.000001));
            manager.StopTick();
            Assert.That(manager.AdvanceTimeUntil(0.25, 0), Is.Zero);
            Assert.That(manager.TimeLeftOver, Is.EqualTo(0.55).Within(0.000001));
            manager.StartTick();
            Assert.That(manager.AdvanceTimeUntil(0.05, 0), Is.EqualTo(1));
            Assert.That(manager.AdvanceTime(0.05), Is.EqualTo(1));

            CollectionAssert.AreEqual(new ulong[] { 1, 2, 3 }, simulated);
            Assert.That(manager.TimeLeftOver, Is.EqualTo(0.15).Within(0.000001));
        }

        [Test]
        public void PauseDuringAnAdmittedTickCompletesItsSimulationAndRetainsTheRest()
        {
            manager.SetTickGap(0.25);
            manager.StartTick();
            manager.OnTick += manager.StopTick;
            int simulated = 0;
            manager.OnSimulationTick += () => simulated++;

            Assert.That(manager.AdvanceTimeUntil(0.75, double.PositiveInfinity), Is.EqualTo(1));
            Assert.That(simulated, Is.EqualTo(1));
            Assert.That(manager.TimeLeftOver, Is.EqualTo(0.5));
        }

        [Test]
        public void RecursiveTickAdvancementIsRejected()
        {
            manager.OnTick += manager.IncreaseTick;

            Assert.Throws<InvalidOperationException>(
                manager.IncreaseTick);
            Assert.That(manager.Tick, Is.EqualTo(1));
            Assert.That(manager.TickDeltaTime,
                Is.EqualTo((float)manager.TickGap));
        }

        [TestCase(0)]
        [TestCase(-0.1)]
        [TestCase(double.NaN)]
        [TestCase(double.PositiveInfinity)]
        public void SetTickGapRejectsInvalidValues(double tickGap)
        {
            Assert.Throws<ArgumentOutOfRangeException>(
                () => manager.SetTickGap(tickGap));
        }
    }
}
