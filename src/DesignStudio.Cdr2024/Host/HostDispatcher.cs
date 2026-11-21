using System;
using System.Collections.Concurrent;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;
using DesignStudio.Cdr2024.Logging;

namespace DesignStudio.Cdr2024.Host
{
    /// <summary>
    /// Serializes all CDR COM calls onto one long-lived STA thread.
    /// When a WPF Dispatcher is supplied, that dispatcher's STA UI thread is
    /// used instead: the CorelDRAW Add-on application object is apartment-bound
    /// to the host UI thread and must not be touched from a second STA thread.
    /// </summary>
    internal sealed class HostDispatcher : IDisposable
    {
        private readonly BlockingCollection<WorkItem> _queue =
            new BlockingCollection<WorkItem>(new ConcurrentQueue<WorkItem>(), 64);
        private readonly Thread _thread;
        private readonly Dispatcher _uiDispatcher;
        private readonly Action _onStart;
        private int _threadId;
        private bool _disposed;

        internal HostDispatcher(Action onStart)
            : this(onStart, null)
        {
        }

        internal HostDispatcher(Action onStart, Dispatcher uiDispatcher)
        {
            _onStart = onStart;
            _uiDispatcher = uiDispatcher;
            if (uiDispatcher != null)
            {
                _threadId = Thread.CurrentThread.ManagedThreadId;
                if (_onStart != null)
                {
                    _onStart();
                }
                return;
            }

            _thread = new Thread(Run)
            {
                IsBackground = true,
                Name = "DesignStudio.CDR.STA"
            };
            _thread.SetApartmentState(ApartmentState.STA);
            _thread.Start();
        }

        internal bool IsDispatcherThread
        {
            get { return Thread.CurrentThread.ManagedThreadId == _threadId; }
        }

        internal T Invoke<T>(Func<T> work, int timeoutMs)
        {
            if (work == null)
            {
                throw new HostException("HOST_DISPATCH_FAILED", "Dispatcher 工作项为空。");
            }
            if (IsDispatcherThread)
            {
                return work();
            }
            if (_disposed)
            {
                throw new HostException("HOST_DISPOSED", "宿主调度器已释放。");
            }

            if (_uiDispatcher != null)
            {
                var operation = _uiDispatcher.InvokeAsync(work);
                try
                {
                    if (!operation.Task.Wait(timeoutMs))
                    {
                        throw new HostException(
                            "HOST_TIMEOUT",
                            "宿主操作超时（" + timeoutMs + " ms）。CDR 可能正在显示对话框或忙。");
                    }
                    return operation.Task.Result;
                }
                catch (AggregateException exception)
                {
                    var inner = exception.InnerException ?? exception;
                    var hostException = inner as HostException;
                    if (hostException != null)
                    {
                        throw hostException;
                    }
                    throw new HostException("HOST_DISPATCH_FAILED", "宿主操作失败：" + inner.Message, inner);
                }
            }

            var item = new WorkItem(() => (object)work());
            if (!_queue.TryAdd(item))
            {
                throw new HostException("HOST_BUSY", "宿主调度队列已满，请稍后重试。");
            }

            try
            {
                if (!item.Completion.Task.Wait(timeoutMs))
                {
                    item.Abandoned = true;
                    throw new HostException(
                        "HOST_TIMEOUT",
                        "宿主操作超时（" + timeoutMs + " ms）。CDR 可能正在显示对话框或忙。");
                }

                return (T)item.Completion.Task.Result;
            }
            catch (AggregateException exception)
            {
                var inner = exception.InnerException ?? exception;
                var hostException = inner as HostException;
                if (hostException != null)
                {
                    throw hostException;
                }
                throw new HostException("HOST_DISPATCH_FAILED", "宿主操作失败：" + inner.Message, inner);
            }
        }

        internal bool TryPost(Action work)
        {
            if (work == null || _disposed)
            {
                return false;
            }

            if (_uiDispatcher != null)
            {
                try
                {
                    _uiDispatcher.BeginInvoke(work);
                    return true;
                }
                catch (Exception exception)
                {
                    PocLog.Error("host.dispatch", "Dispatcher event post failed.", exception);
                    return false;
                }
            }

            var item = new WorkItem(() =>
            {
                work();
                return true;
            });
            if (!_queue.TryAdd(item))
            {
                PocLog.Error("host.dispatch", "Dispatcher queue is full; event dropped.", null);
                return false;
            }
            return true;
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }
            _disposed = true;
            try
            {
                _queue.CompleteAdding();
            }
            catch (Exception exception)
            {
                PocLog.Error("host.dispatch", "Dispatcher stop failed.", exception);
            }
            if (_thread != null && !IsDispatcherThread)
            {
                try
                {
                    _thread.Join(2000);
                }
                catch (Exception exception)
                {
                    PocLog.Error("host.dispatch", "Dispatcher join failed.", exception);
                }
            }
        }

        private void Run()
        {
            _threadId = Thread.CurrentThread.ManagedThreadId;
            try
            {
                if (_onStart != null)
                {
                    _onStart();
                }
            }
            catch (Exception exception)
            {
                PocLog.Error("host.dispatch", "Dispatcher startup failed.", exception);
            }

            try
            {
                foreach (var item in _queue.GetConsumingEnumerable())
                {
                    if (item.Abandoned)
                    {
                        continue;
                    }
                    try
                    {
                        item.Completion.TrySetResult(item.Work());
                    }
                    catch (Exception exception)
                    {
                        item.Completion.TrySetException(exception);
                    }
                }
            }
            catch (Exception exception)
            {
                PocLog.Error("host.dispatch", "Dispatcher loop failed.", exception);
            }
        }

        private sealed class WorkItem
        {
            internal WorkItem(Func<object> work)
            {
                Work = work;
                Completion = new TaskCompletionSource<object>();
            }

            internal Func<object> Work { get; private set; }
            internal TaskCompletionSource<object> Completion { get; private set; }
            internal bool Abandoned { get; set; }
        }
    }
}
