using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace VF.Tests {
    internal class CompactCollapsedInspectorHeadersHookTest : InspectorTestBase {
        [Test]
        public void CollapsedHeaderUsesOneLessPointOfLayout() {
            var obj = new GameObject("Inspector header test");
            var owner = ScriptableObject.CreateInstance<Fields>();
            var editor = Editor.CreateEditor(obj.AddComponent<BoxCollider>());
            try {
                using var panel = new Panel(owner);
                panel.ApplyEditorTheme();
                panel.root.style.width = 400;
                panel.root.style.height = 200;
                var expanded = new IMGUIContainer(() => EditorGUILayout.InspectorTitlebar(true, editor));
                var collapsed = new IMGUIContainer(() => EditorGUILayout.InspectorTitlebar(false, editor));
                panel.root.Add(expanded);
                panel.root.Add(collapsed);
                panel.Layout();

                Assert.That(expanded.layout.height, Is.GreaterThan(1));
                Assert.That(collapsed.layout.height, Is.EqualTo(expanded.layout.height - 1));
                Assert.That(collapsed.layout.yMin, Is.EqualTo(expanded.layout.yMax));
            } finally {
                Object.DestroyImmediate(editor);
                Object.DestroyImmediate(owner);
                Object.DestroyImmediate(obj);
            }
        }
    }
}
