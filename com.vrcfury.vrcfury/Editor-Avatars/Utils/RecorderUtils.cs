using static VF.Localization.VFLocale;
using System;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using UnityEngine.SceneManagement;
using VF.Builder;
using VF.Component;
using VF.Hooks;
using VF.Utils.Controller;
using VRC.SDK3.Avatars.Components;
using Object = UnityEngine.Object;

namespace VF.Utils {
    internal static class RecorderUtils {
        private static Action restore = null;

        private abstract class Reflection : ReflectionHelper {
            private static readonly Type animStateType = ReflectionUtils.GetTypeFromAnyAssembly("UnityEditorInternal.AnimationWindowState");
            public static readonly PropertyInfo selectionField = animStateType?.VFProperty("selection");

#if UNITY_6000_3_OR_NEWER
            private static readonly Type AnimationWindowSelectionItem =
                ReflectionUtils.GetTypeFromAnyAssembly(
                    "UnityEditor.AnimationWindowBuiltin.AnimationWindowSelectionItem");
#else
            private static readonly Type AnimationWindowSelectionItem =
                ReflectionUtils.GetTypeFromAnyAssembly(
                    "UnityEditorInternal.AnimationWindowSelectionItem");
#endif
            public static readonly PropertyInfo gameObjectField = AnimationWindowSelectionItem?.VFProperty("gameObject");
            public static readonly PropertyInfo animationClipField = animStateType?.VFProperty("activeAnimationClip");
#if ! UNITY_6000_0_OR_NEWER
            public static readonly MethodInfo startRecording = animStateType?.VFMethod("StartRecording");
#endif
            public static readonly PropertyInfo isRecordingProperty = animStateType?.VFProperty("recording");
            public static readonly Type AnimationWindow = ReflectionUtils.GetTypeFromAnyAssembly("UnityEditor.AnimationWindow");
            public static readonly PropertyInfo AnimationWindowState = AnimationWindow?.VFProperty("state");
            public static readonly MethodInfo OnSelectionChange = AnimationWindow?.VFMethod("OnSelectionChange");
        }

        [VFInit]
        private static void Init() {
            if (!ReflectionHelper.IsReady<Reflection>()) return;

            EditorApplication.update += () => {
                if (restore != null && !IsRecording()) Cleanup();
            };

            AssemblyReloadEvents.beforeAssemblyReload += Cleanup;
        }

        private static void Cleanup() {
            var previous = restore;
            restore = null;
            previous?.Invoke();
        }

        private static bool IsRecording() {
            if (!ReflectionHelper.IsReady<Reflection>()) return false;
            var animationWindow = EditorWindowFinder.GetWindows(Reflection.AnimationWindow).FirstOrDefault();
            if (animationWindow == null) return false;
            var animState = Reflection.AnimationWindowState.GetValue(animationWindow);
            return (bool)Reflection.isRecordingProperty.GetValue(animState);
        }

        public static void Record(AnimationClip clip, VFGameObject baseObj, bool rewriteClip = true) {
            if (!ReflectionHelper.IsReady<Reflection>()) {
                DialogUtils.DisplayDialog(Tr("recorderUtils.vrcfuryAnimationRecorder"),
                    Tr("recorderUtils.vrcfuryFailedToInitialize"), Tr("common.ok"));
                return;
            }
            if (IsRecording()) {
                DialogUtils.DisplayDialog(Tr("recorderUtils.vrcfuryAnimationRecorder"), Tr("recorderUtils.anAnimationIsAlready"),
                    Tr("common.ok"));
                return;
            }

            Cleanup();
            try {
                StartRecording(clip, baseObj, rewriteClip);
            } catch {
                Cleanup();
                throw;
            }
        }

        private static void StartRecording(AnimationClip clip, VFGameObject baseObj, bool rewriteClip) {
            var animationWindow = EditorWindowFinder.GetOrOpenWindow<AnimationWindow>();
            animationWindow.Focus();
            var animState = Reflection.AnimationWindowState.GetValue(animationWindow);

            var avatarObject = baseObj.GetAvatarRoot();

            var wasActive = avatarObject.active;
            var expanded = CollapseUtils.GetExpanded();
            var wasExpanded = expanded.Contains(avatarObject);
            VFGameObject clone = null;
            restore = () => {
                if (clone != null) Object.DestroyImmediate((GameObject)clone);
                if (baseObj != null) Selection.activeGameObject = baseObj;
                if (avatarObject != null) {
                    if (wasActive) avatarObject.active = true;
                    if (wasExpanded) CollapseUtils.SetExpanded(avatarObject, true);
                }
            };
            avatarObject.active = false;

            clone = avatarObject.Clone();
            clone.active = true;
            clone.name = avatarObject.name + " (VRCFury Recording Copy)";
            if (clone.scene != avatarObject.scene) {
                SceneManager.MoveGameObjectToScene(clone, avatarObject.scene);
            }

            CollapseUtils.SetExpanded(avatarObject, false);
            foreach (var child in avatarObject.GetSelfAndAllChildren()) {
                if (expanded.Contains(child)) {
                    var expandedInClone = clone.Find(child.GetPath(avatarObject));
                    if (expandedInClone != null) CollapseUtils.SetExpanded(expandedInClone, true);
                }
            }

            var prefix = baseObj.GetPath(avatarObject);
            var baseObjInClone = clone.Find(prefix);

            foreach (var an in clone.GetComponentsInSelfAndChildren<Animator>()) {
                Object.DestroyImmediate(an);
            }
            foreach (var a in clone.GetComponentsInSelfAndChildren<Animation>()) {
                Object.DestroyImmediate(a);
            }
            foreach (var a in clone.GetComponentsInSelfAndChildren<VRCFuryComponent>()) {
                Object.DestroyImmediate(a);
            }
            var animator = clone.AddComponent<Animator>();
            var controller = new AnimatorController();
            restore += () => Object.DestroyImmediate(controller);
            controller.AddLayer("Temp Controller For Recording");
            var layer = controller.layers.Last();
            restore += () => Object.DestroyImmediate(layer.stateMachine);
            var state = layer.stateMachine.AddState("Main");
            restore += () => Object.DestroyImmediate(state);
            state.motion = clip;
            animator.runtimeAnimatorController = controller;

            // Initialize the Animation window's selection before configuring its recording state.
            Selection.activeGameObject = baseObjInClone;
            Reflection.OnSelectionChange.Invoke(animationWindow, null);
            var selection = Reflection.selectionField.GetValue(animState);
            Reflection.gameObjectField.SetValue(selection, (GameObject)clone);
            Reflection.animationClipField.SetValue(animState, clip);
#if UNITY_6000_0_OR_NEWER
            Reflection.isRecordingProperty.SetValue(animState, true);
#else
            Reflection.startRecording.Invoke(animState, new object[] { });
#endif

            if (avatarObject == baseObj) rewriteClip = false;
            if (rewriteClip) {
                var wrapped = VFMotion.Load(clip, new VFLoadContext {
                    OwnerObject = baseObj,
                    AnimatorObject = avatarObject,
                    ObjectPaths = VRCFObjectPathCache.GetPerFrame(avatarObject)
                }) as VFClip;
                if (wrapped == null) throw new Exception(Tr("recorderUtils.expectedRecordingClipTo"));
                OverwriteClip(clip, wrapped.Save(avatarObject) as AnimationClip);
            }

            restore += () => {
                if (clip != null && rewriteClip && baseObj != null && avatarObject != null) {
                    var wrapped = VFMotion.Load(clip, new VFLoadContext {
                        OwnerObject = avatarObject,
                        AnimatorObject = avatarObject,
                        ObjectPaths = VRCFObjectPathCache.GetPerFrame(avatarObject)
                    }) as VFClip;
                    if (wrapped == null) throw new Exception(Tr("recorderUtils.expectedRecordingClipTo"));
                    ProjectBindingsForRecorder(wrapped, baseObj, avatarObject);
                    OverwriteClip(clip, wrapped.Save(avatarObject) as AnimationClip);
                }
            };
        }

        private static void OverwriteClip(AnimationClip target, AnimationClip source) {
            if (target == null || source == null || source == target) return;
            // Rewriting the bindings must preserve the authored additive reference, even a self-reference.
            var settings = AnimationUtility.GetAnimationClipSettings(source);
            settings.additiveReferencePoseClip = AnimationUtility.GetAnimationClipSettings(target).additiveReferencePoseClip;
            AnimationUtility.SetAnimationClipSettings(source, settings);
            EditorUtility.CopySerialized(source, target);
        }

        private static void ProjectBindingsForRecorder(VFClip clip, VFGameObject baseObj, VFGameObject avatarObject) {
            clip.Rewrite(AnimationRewriter.RewriteBinding(binding => {
                if (binding.target == null) return binding;
                var bindingRoot = baseObj;
                while (bindingRoot != avatarObject
                       && !binding.target.IsSameOrChildOf(bindingRoot)) {
                    bindingRoot = bindingRoot.parent;
                }
                return binding.WithPath(binding.target.GetPath(bindingRoot));
            }));
        }
    }
}
