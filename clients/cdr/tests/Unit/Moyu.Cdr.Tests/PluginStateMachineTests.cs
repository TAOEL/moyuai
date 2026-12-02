using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moyu.Cdr.Infrastructure.State;
using Moyu.Cdr.Shared;

namespace Moyu.Cdr.Tests
{
    [TestClass]
    public sealed class PluginStateMachineTests
    {
        [TestMethod]
        public void AllowsNormalStartupAndBusyCycle()
        {
            var stateMachine = new PluginStateMachine();

            stateMachine.TransitionTo(PluginState.Preheating);
            stateMachine.TransitionTo(PluginState.Ready);

            Assert.IsTrue(stateMachine.TryEnterBusy());
            Assert.AreEqual(PluginState.Busy, stateMachine.Current);

            stateMachine.CompleteBusy();
            Assert.AreEqual(PluginState.Ready, stateMachine.Current);
        }

        [TestMethod]
        public void RejectsStartingToReadyDirectly()
        {
            var stateMachine = new PluginStateMachine();

            Assert.ThrowsException<InvalidOperationException>(() => stateMachine.TransitionTo(PluginState.Ready));
        }
        [TestMethod]
        public async Task PreheatingWaitsForReadyInsteadOfRejecting()
        {
            var stateMachine = new PluginStateMachine();
            stateMachine.TransitionTo(PluginState.Preheating);

            var entering = stateMachine.TryEnterBusyAsync(TimeSpan.FromSeconds(5), CancellationToken.None);

            await Task.Delay(150).ConfigureAwait(false);
            stateMachine.TransitionTo(PluginState.Ready);

            Assert.IsTrue(await entering.ConfigureAwait(false), "预热期间的业务命令应等待就绪后成功进入 Busy。");
            Assert.AreEqual(PluginState.Busy, stateMachine.Current);

            stateMachine.CompleteBusy();
            Assert.AreEqual(PluginState.Ready, stateMachine.Current);
        }

        [TestMethod]
        public async Task BusyStateStillRejectsSecondBusinessCommandImmediately()
        {
            var stateMachine = new PluginStateMachine();
            stateMachine.TransitionTo(PluginState.Preheating);
            stateMachine.TransitionTo(PluginState.Ready);
            Assert.IsTrue(stateMachine.TryEnterBusy());

            var accepted = await stateMachine
                .TryEnterBusyAsync(TimeSpan.FromSeconds(5), CancellationToken.None)
                .ConfigureAwait(false);

            Assert.IsFalse(accepted, "Busy 期间必须继续拒绝并发业务命令，不能退化为排队执行。");
            Assert.AreEqual(PluginState.Busy, stateMachine.Current);
        }

        [TestMethod]
        public async Task ReadinessWaitTimesOutWhenPreheatNeverCompletes()
        {
            var stateMachine = new PluginStateMachine();
            stateMachine.TransitionTo(PluginState.Preheating);

            var accepted = await stateMachine
                .TryEnterBusyAsync(TimeSpan.FromMilliseconds(200), CancellationToken.None)
                .ConfigureAwait(false);

            Assert.IsFalse(accepted);
            Assert.AreEqual(PluginState.Preheating, stateMachine.Current);
        }
    }
}
