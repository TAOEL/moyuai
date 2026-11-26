using System;
using Moyu.Cdr.Core.Host;

namespace Moyu.Cdr.Host.Environment
{
    public sealed class CorelHostContext : ICorelHostContext
    {
        private readonly Func<object?>? _applicationResolver;
        private object? _resolvedApplication;
        private bool _resolverAttempted;

        public CorelHostContext(object? application)
            : this(application, null)
        {
        }

        public CorelHostContext(object? application, Func<object?>? applicationResolver)
        {
            InitialApplication = application;
            _applicationResolver = applicationResolver;
        }

        public object? InitialApplication { get; }

        public dynamic? Application => InitialApplication ?? ResolveApplication();

        public bool HasInitialApplication => InitialApplication != null;

        public bool HasOpenDocument
        {
            get
            {
                try
                {
                    if (InitialApplication == null && _resolvedApplication == null)
                    {
                        return false;
                    }

                    dynamic? app = InitialApplication ?? _resolvedApplication;
                    return app?.ActiveDocument != null;
                }
                catch
                {
                    return false;
                }
            }
        }

        private object? ResolveApplication()
        {
            if (_resolvedApplication != null)
            {
                return _resolvedApplication;
            }

            if (_resolverAttempted || _applicationResolver == null)
            {
                return null;
            }

            _resolverAttempted = true;
            _resolvedApplication = _applicationResolver.Invoke();
            return _resolvedApplication;
        }
    }
}
