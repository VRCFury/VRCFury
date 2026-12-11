using System;
using System.Reflection;
using System.Threading;
using NUnit.Framework;
using VF.Exceptions;
using VF.Utils;

namespace VF.Tests {
    internal class BuildScopeTest {
        [Test]
        public void DeferredWorkUsesItsOriginAndRestoresTheActiveScope() {
            var captured = BuildScope.Run("Origin", () => BuildScope.Capture("Component"));
            Assert.That(BuildScope.CurrentDescription, Is.Empty);

            BuildScope.Run("Later step", () => {
                var description = BuildScope.Run(captured, () => BuildScope.CurrentDescription);
                Assert.That(description, Is.EqualTo("Origin → Component"));
                Assert.That(BuildScope.CurrentDescription, Is.EqualTo("Later step"));
            });
            Assert.That(BuildScope.CurrentDescription, Is.Empty);
        }

        [Test]
        public void NestedFailureKeepsItsOriginalCauseThroughReflection() {
            var cause = new InvalidOperationException("Original failure");
            BuildScope.Run("Outer", () => {
                var error = Assert.Catch<ExceptionWithCause>(() => BuildScope.Run("Middle", () => {
                    try {
                        BuildScope.Run("Inner", () => throw cause);
                    } catch (Exception e) {
                        throw new TargetInvocationException(e);
                    }
                }));

                Assert.That(error.InnerException, Is.SameAs(cause));
                Assert.That(error.Message, Is.EqualTo("VRCFury build failed in Outer → Middle → Inner\n\nOriginal failure"));
                Assert.That(BuildScope.CurrentDescription, Is.EqualTo("Outer"));
            });
            Assert.That(BuildScope.CurrentDescription, Is.Empty);
        }

        [Test]
        public void ActiveScopesAreLocalToTheThread() {
            BuildScope.Run("Main thread", () => {
                string workerBefore = null;
                string workerInScope = null;
                var worker = new Thread(() => {
                    workerBefore = BuildScope.CurrentDescription;
                    workerInScope = BuildScope.Run("Worker", () => BuildScope.CurrentDescription);
                });
                worker.Start();
                worker.Join();

                Assert.That(workerBefore, Is.Empty);
                Assert.That(workerInScope, Is.EqualTo("Worker"));
                Assert.That(BuildScope.CurrentDescription, Is.EqualTo("Main thread"));
            });
        }
    }
}
