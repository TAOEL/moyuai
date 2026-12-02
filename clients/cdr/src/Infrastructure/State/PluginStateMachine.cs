using System;
using System.Threading;
using System.Threading.Tasks;
using Moyu.Cdr.Shared;

namespace Moyu.Cdr.Infrastructure.State
{
    public sealed class PluginStateMachine
    {
        private readonly object _sync = new object();

        public PluginState Current { get; private set; } = PluginState.Starting;

        public event EventHandler<PluginState>? StateChanged;

        public bool CanAcceptBusinessRequest => Current == PluginState.Ready;

        /// <summary>
        /// 启动预热或浏览器恢复期间，业务命令不再立即失败，而是在限定时间内等待进入 Ready 后再占用 Busy。
        /// 已经处于 Busy 时仍然立即返回 false，保持“同一时刻只允许一个业务命令”的既有约束。
        /// </summary>
        public async Task<bool> TryEnterBusyAsync(TimeSpan readinessTimeout, CancellationToken token)
        {
            if (TryEnterBusy())
            {
                return true;
            }

            if (!CanWaitForReadiness(Current))
            {
                return false;
            }

            var deadline = DateTime.UtcNow + readinessTimeout;
            while (DateTime.UtcNow < deadline)
            {
                token.ThrowIfCancellationRequested();

                if (TryEnterBusy())
                {
                    return true;
                }

                if (!CanWaitForReadiness(Current))
                {
                    return false;
                }

                await Task.Delay(50, token).ConfigureAwait(false);
            }

            return TryEnterBusy();
        }

        private static bool CanWaitForReadiness(PluginState state)
        {
            return state == PluginState.Preheating || state == PluginState.Recovering;
        }

        public void TransitionTo(PluginState next)
        {
            lock (_sync)
            {
                if (!IsAllowed(Current, next))
                {
                    throw new InvalidOperationException($"Illegal plugin state transition: {Current} -> {next}");
                }

                if (Current == next)
                {
                    return;
                }

                Current = next;
            }

            StateChanged?.Invoke(this, next);
        }

        public bool TryEnterBusy()
        {
            lock (_sync)
            {
                if (Current != PluginState.Ready)
                {
                    return false;
                }

                Current = PluginState.Busy;
            }

            StateChanged?.Invoke(this, PluginState.Busy);
            return true;
        }

        public void CompleteBusy()
        {
            lock (_sync)
            {
                if (Current != PluginState.Busy)
                {
                    return;
                }

                Current = PluginState.Ready;
            }

            StateChanged?.Invoke(this, PluginState.Ready);
        }

        private static bool IsAllowed(PluginState current, PluginState next)
        {
            if (current == next)
            {
                return true;
            }

            if (next == PluginState.Faulted)
            {
                return current != PluginState.Disposed;
            }

            switch (current)
            {
                case PluginState.Starting:
                    return next == PluginState.Preheating || next == PluginState.Disposing;
                case PluginState.Preheating:
                    return next == PluginState.Ready || next == PluginState.Recovering || next == PluginState.Disposing;
                case PluginState.Ready:
                    return next == PluginState.Busy || next == PluginState.Disposing || next == PluginState.Recovering;
                case PluginState.Busy:
                    return next == PluginState.Ready || next == PluginState.Disposing;
                case PluginState.Faulted:
                    return next == PluginState.Recovering || next == PluginState.Disposing;
                case PluginState.Recovering:
                    return next == PluginState.Ready || next == PluginState.Disposing || next == PluginState.Faulted;
                case PluginState.Disposing:
                    return next == PluginState.Disposed;
                case PluginState.Disposed:
                    return false;
                default:
                    return false;
            }
        }
    }
}
