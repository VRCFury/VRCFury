using System;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using VF.Service;
using VF.Utils;
using Object = UnityEngine.Object;

namespace VF.Tests {
    internal class ValidateBindingsServiceTest {
        [Test]
        public void CachedChecksDistinguishComponentsAndExpireBetweenPasses() {
            var root = new GameObject("Avatar");
            var child = new GameObject("Child");
            try {
                child.transform.SetParent(root.transform);
                VFBinding Binding(Type type, string property) => VFBinding.From(
                    new VFResolvedObject(child, "Child", null, true),
                    EditorCurveBinding.FloatCurve("Child", type, property)
                );
                var service = new ValidateBindingsService();
                var check = service.ForUnchangingHierarchy(root);
                var collider = Binding(typeof(BoxCollider), "m_Enabled");
                Assert.That(check(collider), Is.False);
                Assert.That(check(Binding(typeof(Transform), "m_LocalPosition.x")), Is.True);
                Assert.That(check(Binding(typeof(Transform), "m_LocalPosition.y")), Is.True);
                child.AddComponent<BoxCollider>();
                Assert.That(service.ForUnchangingHierarchy(root)(collider), Is.True);
                child.transform.SetParent(null);
                Assert.That(service.ForUnchangingHierarchy(root)(collider), Is.False);
            } finally {
                Object.DestroyImmediate(child);
                Object.DestroyImmediate(root);
            }
        }
    }
}
