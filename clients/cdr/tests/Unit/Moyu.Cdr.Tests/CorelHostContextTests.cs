using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moyu.Cdr.Host.Environment;

namespace Moyu.Cdr.Tests
{
    [TestClass]
    public sealed class CorelHostContextTests
    {
        [TestMethod]
        public void ApplicationFallsBackToLazyResolverWhenInitialApplicationIsMissing()
        {
            var application = new FakeCorelApplication();
            var resolveCount = 0;
            var context = new CorelHostContext(null, () =>
            {
                resolveCount++;
                return application;
            });

            Assert.AreSame(application, context.Application);
            Assert.IsTrue(context.HasOpenDocument);
            Assert.AreEqual(1, resolveCount);
        }

        [TestMethod]
        public void HasOpenDocumentDoesNotInvokeLazyResolverBeforeExplicitApplicationAccess()
        {
            var resolveCount = 0;
            var context = new CorelHostContext(null, () =>
            {
                resolveCount++;
                return new FakeCorelApplication();
            });

            Assert.IsFalse(context.HasOpenDocument);
            Assert.AreEqual(0, resolveCount);
        }

        [TestMethod]
        public void ApplicationDoesNotRetryLazyResolverAfterFailure()
        {
            var resolveCount = 0;
            var context = new CorelHostContext(null, () =>
            {
                resolveCount++;
                return null;
            });

            Assert.IsNull(context.Application);
            Assert.IsNull(context.Application);
            Assert.IsFalse(context.HasOpenDocument);
            Assert.AreEqual(1, resolveCount);
        }

        public sealed class FakeCorelApplication
        {
            public object ActiveDocument { get; } = new object();
        }
    }
}
