using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using VF.Actions;
using VF.Component;
using VF.Model;
using VF.Model.StateAction;
using VF.Utils;

namespace VF.Tests {
    internal class ChangeSpsChannelsActionBuilderTest {
        [Test]
        public void ChannelEditorFollowsReplacementOnTheSameObject() {
            var owner = new GameObject("Action");
            var target = new GameObject("SPS Target");
            var panelOwner = ScriptableObject.CreateInstance<PanelSettings>();
            try {
                var socket = target.AddComponent<VRCFuryHapticSocket>();
                var component = owner.AddComponent<VF.Model.VRCFury>();
                component.content = new VF.Model.Feature.Toggle {
                    state = new State {
                        actions = { new ChangeSpsChannelsAction { target = target } }
                    }
                };
                using var serialized = new SerializedObject(component);
                using var content = serialized.FindProperty("content");
                using var state = content.FindPropertyRelative("state");
                using var actions = state.FindPropertyRelative("actions");
                using var action = actions.GetArrayElementAtIndex(0);
                using var panel = new InspectorTestBase.Panel(panelOwner);
                var editor = ChangeSpsChannelsActionBuilder.Editor(action);
                panel.root.Add(editor);

                bool HasLabel(string text) => editor.Query<Label>().ToList().Any(label => label.text == text);
                Assert.That(HasLabel("Filter which plugs can target this socket"), Is.True);

                Object.DestroyImmediate(socket);
                EditorChanges.Changed();
                panel.Pump();
                Assert.That(HasLabel("Select an object with exactly one SPS socket or plug."), Is.True);

                target.AddComponent<VRCFuryHapticPlug>();
                EditorChanges.Changed();
                panel.Pump();
                Assert.That(HasLabel("Filter which sockets this plug will target"), Is.True);
            } finally {
                Object.DestroyImmediate(panelOwner);
                Object.DestroyImmediate(owner);
                Object.DestroyImmediate(target);
            }
        }
    }
}
