using System;
using System.Reflection;
using System.Threading;
using NUnit.Framework;
using VF.Exceptions;
using VF.Utils;

namespace VF.Tests {
    internal class BuildScopeTest {
        [Test]
        public void DeferredStepInheritsItsOwnerAndRestoresTheOuterOwner() {
            var outer = new UnityEngine.GameObject("Avatar");
            var plug = new UnityEngine.GameObject("Plug");
            try {
                BuildScope.Run("Build", outer, () => {
                    BuildScope.Snapshot queued = null;
                    BuildScope.Run("SPS Plug", plug, () => queued = BuildScope.Capture("Post bake"));
                    BuildScope.Run(queued, () => {
                        Assert.That(BuildScope.Capture().Owner, Is.EqualTo(plug.asVf()));
                        Assert.That(BuildScope.Capture().OwnerDescription, Is.EqualTo("SPS Plug"));
                        Assert.That(BuildScope.CurrentDescription, Is.EqualTo("Build → SPS Plug → Post bake"));
                    });
                    Assert.That(BuildScope.Capture().Owner, Is.EqualTo(outer.asVf()));
                });
                Assert.That(BuildScope.Capture(), Is.Null);
            } finally {
                UnityEngine.Object.DestroyImmediate(plug);
                UnityEngine.Object.DestroyImmediate(outer);
            }
        }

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
