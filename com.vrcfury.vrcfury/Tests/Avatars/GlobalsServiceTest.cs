using NUnit.Framework;
using UnityEngine;
using VF.Feature;
using VF.Service;

namespace VF.Tests {
    internal class GlobalsServiceTest {
        [Test]
        public void DescriptionsFollowRegistrationOrderAndIncludeLateAdditions() {
            var root = new GameObject("Avatar");
            try {
                var globals = new GlobalsService();
                ToggleBuilder AddToggle() {
                    var builder = new ToggleBuilder { featureBaseObject = root };
                    globals.allBuildersInRun.Add(builder);
                    return builder;
                }

                var first = AddToggle();
                var second = AddToggle();
                Assert.That(globals.DescribeFeature(second), Does.Contain("#2"));
                var description = globals.DescribeFeature(first);
                Assert.That(description, Does.Contain("#1"));
                var third = AddToggle();
                Assert.That(globals.DescribeFeature(third), Does.Contain("#3"));
                Assert.That(globals.DescribeFeature(first), Is.SameAs(description));
            } finally {
                Object.DestroyImmediate(root);
            }
        }
    }
}
