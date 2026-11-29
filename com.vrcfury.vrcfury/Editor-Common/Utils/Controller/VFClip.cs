using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using VF.Utils;

namespace VF.Utils.Controller {
    internal sealed class VFClip : VFMotion {
        private Dictionary<VFBinding, FloatOrObjectCurve> curves = new Dictionary<VFBinding, FloatOrObjectCurve>();
        private AnimationClip originalSourceClip;
        private List<string> bindingChanges;
        private bool changedFromOriginalSourceClip;
        private bool originalSourceIsProxyClip;
        private float lengthInSeconds;
        private string clipName;
        private float frameRate = 60;
        private bool loopTime;
        private VFClip additiveReferencePoseClip;

        private VFClip(
            AnimationClip sourceRaw
        ) : base(sourceRaw) {
        }

        public static VFClip Create(string name = null) {
            var clipName = string.IsNullOrEmpty(name) ? "New Clip" : name;
            return new VFClip(null) {
                changedFromOriginalSourceClip = true,
                clipName = clipName,
                frameRate = 60,
                loopTime = false
            };
        }

        internal static VFClip Load(AnimationClip raw, VFLoadContext context) {
            if (raw == null) return null;
            var output = new VFClip(raw);
            context.Motions[raw] = output;
            output.curves = new Dictionary<VFBinding, FloatOrObjectCurve>();
            output.originalSourceClip = raw;
            output.changedFromOriginalSourceClip = false;
            output.originalSourceIsProxyClip = false;
            output.lengthInSeconds = 0;
            output.clipName = raw.name;
            output.frameRate = raw.frameRate;
            var settings = AnimationUtility.GetAnimationClipSettings(raw);
            output.loopTime = settings.loopTime;
            output.additiveReferencePoseClip = VFMotion.Load(settings.additiveReferencePoseClip, context) as VFClip;

            if (!raw.IsSaved()) {
                output.changedFromOriginalSourceClip = true;
            } else if (raw.name.StartsWith("proxy_")) {
                output.originalSourceIsProxyClip = true;
            }

            var rawPairs = GetRawCurves(raw).ToList();

            if (raw.events.Length > 0) {
                output.changedFromOriginalSourceClip = true;
            }

            foreach (var rawPair in rawPairs) {
                var rawBinding = rawPair.Item1;
                var curve = rawPair.Item2;
                if (curve.FloatCurve == null && curve.ObjectCurve == null) {
                    output.changedFromOriginalSourceClip = true;
                    continue;
                }
                output.lengthInSeconds = Math.Max(output.lengthInSeconds, curve.lengthInSeconds);
                if (rawBinding.path == null || rawBinding.propertyName == null || rawBinding.type == null) {
                    output.changedFromOriginalSourceClip = true;
                    continue;
                }
                if (VFBinding.IsAnimatorBinding(rawBinding)) {
                    output.curves[VFBinding.MakeAnimatorBinding(rawBinding.propertyName)] = curve;
                    continue;
                }
                var resolvedObject = VFResolvedObject.Load(rawBinding.path, context, rawBinding.type);
                if (!resolvedObject.HasValue) {
                    output.changedFromOriginalSourceClip = true;
                    output.RecordBindingChange($"Dropped '{rawBinding.path}' / {rawBinding.type.Name}.{rawBinding.propertyName} while rewriting its path.");
                    continue;
                }
                var binding = VFBinding.From(resolvedObject.Value, rawBinding);
                if (context.AdjustRootScale
                    && context.AnimatorObject != null
                    && curve.IsFloat
                    && binding.target == context.AnimatorObject
                    && binding.type == typeof(Transform)
                    && binding.propertyName.StartsWith("m_LocalScale.")
                    && binding.TryGetCurrentFloat(context.AnimatorObject, out var rootScale)
                    && rootScale != 1) {
                    curve = curve.Scale(rootScale);
                    output.changedFromOriginalSourceClip = true;
                }
                output.curves[binding] = curve;
            }
            return output;
        }

        internal static IEnumerable<(EditorCurveBinding binding, FloatOrObjectCurve curve)> GetRawCurves(AnimationClip clip) {
            return AnimationUtility.GetObjectReferenceCurveBindings(clip)
                .Select(binding => (binding, (FloatOrObjectCurve)AnimationUtility.GetObjectReferenceCurve(clip, binding)))
                .Concat(AnimationUtility.GetCurveBindings(clip)
                    .Select(binding => (binding, (FloatOrObjectCurve)AnimationUtility.GetEditorCurve(clip, binding))));
        }

        internal override Motion Save(VFSaveContext context) {
            if (context.Motions.TryGetValue(this, out var existing)) {
                return existing;
            }
            var saveBindingRoot = context.BindingRoot;
            if (context.ReportBindingChange != null && bindingChanges != null) {
                foreach (var change in bindingChanges) context.ReportBindingChange(this, change);
            }
            if (context.ReuseSourceAssets) {
                var reuseSource = GetUseOriginalUserClip(saveBindingRoot, context.BindingPaths);
                if (reuseSource != null) {
                    context.Motions[this] = reuseSource;
                    var savedAdditiveReferencePoseClip = additiveReferencePoseClip?.Save(context) as AnimationClip;
                    if (AnimationUtility.GetAnimationClipSettings(reuseSource).additiveReferencePoseClip == savedAdditiveReferencePoseClip) {
                        return reuseSource;
                    }
                }
            }
            var clip = originalSourceClip != null
                ? originalSourceClip.Clone()
                : VrcfObjectFactory.Create<AnimationClip>();
            context.Motions[this] = clip;
            var savableCurves = new List<(EditorCurveBinding binding, FloatOrObjectCurve curve)>(curves.Count);
            var keyCount = 0L;
            foreach (var (binding, curve) in curves) {
                var rawBinding = binding.ToEditorCurveBindingForSave(saveBindingRoot, context.BindingPaths);
                if (!rawBinding.HasValue) {
                    context.ReportBindingChange?.Invoke(
                        this,
                        $"Dropped {DescribeSourceBinding(binding)} because its target was removed or moved outside the Animator."
                    );
                    continue;
                }
                if (context.ReportBindingChange != null && originalSourceClip != null && !binding.IsAnimatorBinding()
                    && rawBinding.Value.path != binding.GetStoredPath()) {
                    context.ReportBindingChange(
                        this,
                        $"Retargeted {DescribeSourceBinding(binding)} to '{rawBinding.Value.path}'."
                    );
                }
                savableCurves.Add((rawBinding.Value, curve));
                keyCount += curve.IsFloat ? curve.FloatCurve.length : curve.ObjectCurve.Length;
            }
            clip.name = clipName ?? clip.name;
            clip.frameRate = frameRate;
            if (clip.events.Length > 0) {
                AnimationUtility.SetAnimationEvents(clip, new AnimationEvent[] { });
            }

            if (originalSourceClip != null) clip.ClearCurves();

            var curveLength = savableCurves
                .Select(c => c.curve.lengthInSeconds)
                .DefaultIfEmpty(0)
                .Max();
            var addLengthBinding = lengthInSeconds > curveLength;
#if UNITY_2018_1_OR_NEWER
            var floatCurves = savableCurves
                .Where(pair => pair.curve.IsFloat)
                .Select(pair => (pair.binding, pair.curve.FloatCurve))
                .ToList();
            if (addLengthBinding) {
                floatCurves.Add((
                    EditorCurveBinding.FloatCurve("__vrcf_length", typeof(GameObject), "m_IsActive"),
                    AnimationCurve.Constant(0, lengthInSeconds, 0)
                ));
            }
            if (floatCurves.Any()) {
                AnimationUtility.SetEditorCurves(clip,
                    floatCurves.Select(p => p.Item1).ToArray(),
                    floatCurves.Select(p => p.Item2).ToArray()
                );
            }
            var objectCurves = savableCurves
                .Where(pair => !pair.curve.IsFloat)
                .Select(pair => (pair.binding, pair.curve.ObjectCurve))
                .ToList();
            foreach (var (_, curve) in objectCurves) {
                foreach (var keyframe in curve) {
                    if (VrcfObjectFactory.DidCreate(keyframe.value)) {
                        context.AddOtherAsset(keyframe.value);
                    }
                }
            }
            if (objectCurves.Any()) {
                AnimationUtility.SetObjectReferenceCurves(clip,
                    objectCurves.Select(p => p.Item1).ToArray(),
                    objectCurves.Select(p => p.Item2).ToArray()
                );
            }
#else
            foreach (var (b, c) in savableCurves) {
                if (c.IsFloat) {
                    AnimationUtility.SetEditorCurve(clip, b, c.FloatCurve);
                } else {
                    AnimationUtility.SetObjectReferenceCurve(clip, b, c.ObjectCurve);
                }
            }
            if (addLengthBinding) {
                AnimationUtility.SetEditorCurve(
                    clip,
                    EditorCurveBinding.FloatCurve("__vrcf_length", typeof(GameObject), "m_IsActive"),
                    FloatOrObjectCurve.DummyFloatCurve(lengthInSeconds)
                );
            }
#endif

            PreserveNonStandardEulerOrders(clip, saveBindingRoot, context.BindingPaths);

            var settings = AnimationUtility.GetAnimationClipSettings(clip);
            settings.loopTime = loopTime;
            settings.additiveReferencePoseClip = additiveReferencePoseClip?.Save(context) as AnimationClip;
            AnimationUtility.SetAnimationClipSettings(clip, settings);

            context.AddNewClip(clip, keyCount);
            context.Motions[this] = clip;
            return clip;
        }

        internal override VFMotion Clone(VFCloneContext context = null) {
            return CloneWithCurves(context, curve => curve.Clone());
        }

        private VFMotion CloneWithCurves(
            VFCloneContext context,
            Func<FloatOrObjectCurve, FloatOrObjectCurve> copyCurve
        ) {
            if (context == null) context = new VFCloneContext();
            if (context.Motions.TryGetValue(this, out var existing)) {
                return existing;
            }
            var clone = new VFClip(sourceRaw as AnimationClip);
            context.Motions[this] = clone;
            clone.curves = curves.ToDictionary(pair => pair.Key, pair => copyCurve(pair.Value));
            clone.originalSourceClip = originalSourceClip;
            if (bindingChanges != null) clone.bindingChanges = new List<string>(bindingChanges);
            clone.changedFromOriginalSourceClip = changedFromOriginalSourceClip;
            clone.originalSourceIsProxyClip = originalSourceIsProxyClip;
            clone.lengthInSeconds = lengthInSeconds;
            clone.clipName = clipName;
            clone.frameRate = frameRate;
            clone.loopTime = loopTime;
            clone.additiveReferencePoseClip = additiveReferencePoseClip?.Clone(context) as VFClip;
            return clone;
        }

        internal override void Rewrite(AnimationRewriter rewriter) {
            var beforeCurves = curves.ToArray();
            var changes = new List<(VFBinding, FloatOrObjectCurve)>();
            foreach (var (binding, curve) in beforeCurves) {
                var (newBinding, newCurve, curveUpdated) = rewriter.RewriteOneForLoaded(binding, curve);
                if (newCurve == null) {
                    if (originalSourceClip != null) RecordBindingChange($"Dropped {DescribeSourceBinding(binding)} during an animation rewrite.");
                    changes.Add((binding, null));
                } else if (binding != newBinding) {
                    if (originalSourceClip != null && (binding.type != newBinding.type || binding.propertyName != newBinding.propertyName)) {
                        RecordBindingChange(
                            $"Rewrote {DescribeSourceBinding(binding)} to {newBinding.type?.Name}.{newBinding.propertyName}."
                        );
                    }
                    changes.Add((binding, null));
                    changes.Add((newBinding, newCurve));
                } else if (curve != newCurve || curveUpdated) {
                    changes.Add((binding, newCurve));
                }
            }
            SetCurves(changes);
        }

        private void RecordBindingChange(string change) => (bindingChanges ??= new List<string>()).Add(change);

        private static string DescribeSourceBinding(VFBinding binding) =>
            $"'{binding.GetStoredPath()}' / {binding.type?.Name}.{binding.propertyName}";

        internal string name {
            get => clipName;
            set {
                if (clipName == value) return;
                clipName = value;
                changedFromOriginalSourceClip = true;
            }
        }

        internal AnimationClip GetUseOriginalUserClip(
            VFGameObject bindingRoot,
            Dictionary<VFGameObject, string> cachedPaths = null
        ) {
            if (bindingRoot == null) throw new ArgumentNullException(nameof(bindingRoot));
            if (changedFromOriginalSourceClip || originalSourceClip == null) {
                return null;
            }
            foreach (var binding in curves.Keys) {
                if (binding.GetPath(bindingRoot, cachedPaths) != binding.GetStoredPath()) {
                    return null;
                }
            }
            return originalSourceClip;
        }

        internal VFBinding[] GetAllBindings() {
            return curves.Keys.ToArray();
        }

        internal bool SharesBindingWith(VFClip other) {
            return curves.Count <= other.curves.Count
                ? curves.Keys.Any(other.curves.ContainsKey)
                : other.curves.Keys.Any(curves.ContainsKey);
        }

        internal void RemoveBindings(Func<VFBinding, bool> remove) {
            List<VFBinding> matches = null;
            foreach (var binding in curves.Keys) {
                if (remove(binding)) (matches ??= new List<VFBinding>()).Add(binding);
            }
            if (matches == null) return;
            foreach (var binding in matches) {
                if (originalSourceClip != null && !binding.IsAnimatorBinding()) {
                    RecordBindingChange($"Dropped {DescribeSourceBinding(binding)} during binding cleanup.");
                }
                curves.Remove(binding);
            }
            changedFromOriginalSourceClip = true;
        }

        internal (VFBinding, FloatOrObjectCurve)[] GetAllCurves(Func<VFBinding, bool> filter = null) {
            return curves
                .Where(pair => filter == null || filter(pair.Key))
                .Select(pair => (pair.Key, pair.Value.Clone()))
                .ToArray();
        }

        internal IEnumerable<(VFBinding binding, FloatOrObject value)> GetLastValues() {
            return curves.Select(pair => (pair.Key, pair.Value.GetLast()));
        }

        internal (VFBinding, AnimationCurve)[] GetFloatCurves() {
            return curves
                .Where(pair => pair.Value.IsFloat)
                .Select(pair => (pair.Key, pair.Value.FloatCurve))
                .ToArray();
        }

        internal override VFBinding[] GetFloatBindings() => GetFloatBindings(null);

        internal VFBinding[] GetFloatBindings(Func<VFBinding, bool> filter) {
            return curves
                .Where(pair => pair.Value.IsFloat && (filter == null || filter(pair.Key)))
                .Select(pair => pair.Key)
                .ToArray();
        }

        internal VFBinding[] GetObjectBindings() {
            return curves
                .Where(pair => !pair.Value.IsFloat)
                .Select(pair => pair.Key)
                .ToArray();
        }

        internal void SetCurve(VFBinding binding, FloatOrObjectCurve curve) {
            SetCurves(new[] { (binding, curve) });
        }

        internal void SetCurve(VFGameObject target, Type type, string propertyName, FloatOrObjectCurve curve) {
            var binding = curve == null || curve.IsFloat
                ? EditorCurveBinding.FloatCurve("", type, propertyName)
                : EditorCurveBinding.PPtrCurve("", type, propertyName);
            SetCurve(VFBinding.From(
                new VFResolvedObject(target, null, null, true),
                binding
            ), curve);
        }

        internal void SetCurve(UnityEngine.Object componentOrObject, string propertyName, FloatOrObjectCurve curve) {
            VFGameObject owner;
            Type type;
            if (componentOrObject is UnityEngine.Component c) {
                owner = c.gameObject;
                type = c.GetType();
            } else if (componentOrObject is GameObject o) {
                owner = o;
                type = typeof(GameObject);
            } else {
                return;
            }
            SetCurve(owner, type, propertyName, curve);
        }

        internal void SetEnabled(UnityEngine.Object componentOrObject, FloatOrObjectCurve enabledCurve) {
            SetCurve(componentOrObject, componentOrObject is GameObject ? "m_IsActive" : "m_Enabled", enabledCurve);
        }

        internal void SetEnabled(UnityEngine.Object componentOrObject, bool enabled) {
            SetEnabled(componentOrObject, enabled ? 1f : 0f);
        }

        internal void SetAap(string paramName, FloatOrObjectCurve curve) {
            SetCurve(VFBinding.MakeAnimatorBinding(paramName), curve);
        }

        internal void SetCurves(IEnumerable<(VFBinding, FloatOrObjectCurve)> newCurves) {
            var longestNewCurve = 0f;
            foreach (var (binding, curve) in newCurves) {
                changedFromOriginalSourceClip = true;
                if (curve == null) {
                    curves.Remove(binding);
                } else {
                    longestNewCurve = Math.Max(longestNewCurve, curve.lengthInSeconds);
                    curves[binding] = curve.Clone();
                }
            }
            UpdateLengthIfLonger(longestNewCurve);
        }

        internal void UpdateLengthIfLonger(float length) {
            var clamped = Math.Max(0, length);
            if (clamped < lengthInSeconds) return;
            if (Math.Abs(lengthInSeconds - clamped) < 0.000001f) return;
            lengthInSeconds = clamped;
            changedFromOriginalSourceClip = true;
        }

        internal float GetLengthInSeconds() {
            return lengthInSeconds;
        }

        internal int GetLengthInFrames() {
            return (int)Math.Round(GetLengthInSeconds() * frameRate);
        }

        internal bool IsLooping() {
            return loopTime;
        }

        internal VFClip GetAdditiveReferencePoseClip() {
            return additiveReferencePoseClip;
        }

        internal void SetLooping(bool looping) {
            if (loopTime == looping) return;
            loopTime = looping;
            changedFromOriginalSourceClip = true;
        }

        internal bool IsProxyClip() {
            return originalSourceIsProxyClip;
        }

        internal override bool IsStatic() {
            if (originalSourceIsProxyClip) return false;
            foreach (var curve in curves.Values) {
                if (curve.IsFloat) {
                    var keys = curve.FloatCurve.keys;
                    if (keys.All(key => key.time != 0)) return false;
                    if (keys.Select(k => k.value).Distinct().Count() > 1) return false;
                } else {
                    var keys = curve.ObjectCurve;
                    if (keys.All(key => key.time != 0)) return false;
                    if (keys.Select(k => k.value).Distinct().Count() > 1) return false;
                }
            }
            return true;
        }

        internal override bool IsTwoState() {
            var times = new HashSet<float>();
            foreach (var curve in curves.Values) {
                if (curve.IsFloat) {
                    times.UnionWith(curve.FloatCurve.keys.Select(key => key.time));
                } else {
                    times.UnionWith(curve.ObjectCurve.Select(key => key.time));
                }
            }

            // A two-page flipbook holds its second key until the clip ends. Blending
            // the endpoints would lose the page switch in the middle of the clip.
            return times.Count == 2 && times.Contains(0) && times.Contains(GetLengthInSeconds());
        }

        internal override VFClip FlattenToClip(VFMotionFlattenMode mode) {
            var output = Clone() as VFClip;
            var length = GetLengthInSeconds();
            if (length > 0) {
                output.curves = output.curves.ToDictionary(
                    pair => pair.Key,
                    pair => pair.Value.ScaleTime(1 / length)
                );
            }
            output.lengthInSeconds = length > 0 ? 1 : 0;
            output.changedFromOriginalSourceClip = true;
            return output;
        }

        internal override bool IsEmptyOrZeroLength() {
            return GetLengthInSeconds() == 0 || curves.Count == 0;
        }

        internal override VFMotion EvaluateMotion(float fraction) {
            var timeSeconds = fraction * GetLengthInSeconds();
            var output = (VFClip)CloneWithCurves(null, curve => {
                if (curve.IsFloat) {
                    return curve.FloatCurve.Evaluate(timeSeconds);
                }
                var keys = curve.ObjectCurve;
                for (var i = keys.Length - 1; i >= 0; i--) {
                    if (timeSeconds >= keys[i].time) return keys[i].value;
                }
                return keys.Length > 0 ? keys[0].value : null;
            });
            output.name = $"{name} (sampled at {timeSeconds}s)";
            output.lengthInSeconds = 0;
            return output;
        }

        internal IImmutableSet<VFBinding.MuscleBindingType> GetMuscleBindingTypes() {
            return GetFloatBindings()
                .Select(binding => binding.GetMuscleBindingType())
                .ToImmutableHashSet();
        }

        internal void UseConstantTangents() {
            Rewrite(AnimationRewriter.RewriteCurve((binding, curve) => {
                if (curve.IsFloat) {
                    foreach (var i in Enumerable.Range(0, curve.FloatCurve.keys.Length)) {
                        AnimationUtility.SetKeyRightTangentMode(curve.FloatCurve, i, AnimationUtility.TangentMode.Constant);
                    }
                    return (binding, curve, true);
                }
                return (binding, curve, false);
            }));
        }

        internal void UseLinearTangents() {
            Rewrite(AnimationRewriter.RewriteCurve((binding, curve) => {
                if (curve.IsFloat) {
                    foreach (var i in Enumerable.Range(0, curve.FloatCurve.keys.Length)) {
                        AnimationUtility.SetKeyLeftTangentMode(curve.FloatCurve, i, AnimationUtility.TangentMode.Linear);
                        AnimationUtility.SetKeyRightTangentMode(curve.FloatCurve, i, AnimationUtility.TangentMode.Linear);
                    }
                    return (binding, curve, true);
                }
                return (binding, curve, false);
            }));
        }

        internal void SetScale(VFGameObject obj, Vector3 scale) {
            SetCurve((Transform)obj, "m_LocalScale.x", scale.x);
            SetCurve((Transform)obj, "m_LocalScale.y", scale.y);
            SetCurve((Transform)obj, "m_LocalScale.z", scale.z);
        }

        internal AnimationCurve GetFloatCurve(VFBinding binding) {
            if (curves.TryGetValue(binding, out var curve) && curve.IsFloat) {
                return curve.FloatCurve;
            }
            return null;
        }

        internal FloatOrObjectCurve GetCurve(VFBinding binding, bool isFloat) {
            if (!curves.TryGetValue(binding, out var curve)) return null;
            if (curve.IsFloat != isFloat) return null;
            return curve.Clone();
        }

        internal bool HasCurve(VFBinding binding, bool isFloat) {
            return curves.TryGetValue(binding, out var curve) && curve != null && curve.IsFloat == isFloat;
        }

        internal ObjectReferenceKeyframe[] GetObjectCurve(VFBinding binding) {
            if (curves.TryGetValue(binding, out var curve) && !curve.IsFloat) {
                return curve.ObjectCurve.ToArray();
            }
            return null;
        }

        internal void Clear() {
            curves.Clear();
            lengthInSeconds = 0;
            changedFromOriginalSourceClip = true;
        }

        internal void CopyFrom(VFClip clip) {
            if (clip == null) return;
            foreach (var (binding, curve) in clip.GetAllCurves()) {
                curves[binding] = curve;
            }
            lengthInSeconds = Math.Max(lengthInSeconds, clip.lengthInSeconds);
            changedFromOriginalSourceClip = true;
        }

        internal void Reverse() {
            var length = GetLengthInSeconds();
            curves = curves.ToDictionary(
                pair => pair.Key,
                pair => pair.Value.Reverse(length)
            );
            changedFromOriginalSourceClip = true;
        }

        private void PreserveNonStandardEulerOrders(
            AnimationClip clip,
            VFGameObject bindingRoot,
            Dictionary<VFGameObject, string> cachedPaths
        ) {
            if (originalSourceClip == null) return;
            // Rotation order only affects transform curves.
            if (!curves.Keys.Any(binding => typeof(Transform).IsAssignableFrom(binding.type))) return;

            var nonStandardEulerOrders = new Dictionary<string, int>();
            var finalizedPathsByStoredPath = curves.Keys
                .GroupBy(binding => binding.GetStoredPath())
                .ToDictionary(
                    group => group.Key,
                    group => group
                        .Select(binding => binding.GetPath(bindingRoot, cachedPaths))
                        .Distinct()
                        .ToArray()
                );
            using (var so = new SerializedObject(originalSourceClip)) {
                so.Update();
                void ProcessArray(string arrayPath) {
                    using var array = so.FindProperty(arrayPath);
                    var length = array?.arraySize ?? 0;
                    if (length == 0) return;
                    using var element = array.GetArrayElementAtIndex(0);
                    for (var i = 0; i < length; i++, element.Next(false)) {
                        using var rotationOrderProp = element.FindPropertyRelative("curve.m_RotationOrder");
                        if (rotationOrderProp == null || rotationOrderProp.propertyType != SerializedPropertyType.Integer) continue;
                        var rotationOrder = rotationOrderProp.intValue;
                        if (rotationOrder == 4) continue;
                        using var pathProp = element.FindPropertyRelative("path");
                        if (pathProp == null || pathProp.propertyType != SerializedPropertyType.String) continue;
                        var storedPath = pathProp.stringValue;
                        if (!finalizedPathsByStoredPath.TryGetValue(storedPath, out var finalizedPaths)) {
                            finalizedPaths = new[] { storedPath };
                        }
                        foreach (var finalizedPath in finalizedPaths) {
                            nonStandardEulerOrders[finalizedPath] = rotationOrder;
                        }
                    }
                }
                ProcessArray("m_EulerCurves");
                ProcessArray("m_EditorCurves");
                ProcessArray("m_EulerEditorCurves");
            }
            if (!nonStandardEulerOrders.Any()) return;

            using (var so = new SerializedObject(clip)) {
                so.Update();
                var changedOne = false;
                void ProcessArray(string arrayPath) {
                    using var array = so.FindProperty(arrayPath);
                    var length = array?.arraySize ?? 0;
                    if (length == 0) return;
                    using var element = array.GetArrayElementAtIndex(0);
                    var elementDepth = element.depth;
                    for (var i = 0; i < length; i++) {
                        using var path = element.FindPropertyRelative("path");
                        if (path == null || path.propertyType != SerializedPropertyType.String
                            || !nonStandardEulerOrders.TryGetValue(path.stringValue, out var rotationOrder)) {
                            element.Next(false);
                            continue;
                        }

                        // Resolve the rotation order by walking the curve fields in place. Unity's
                        // relative lookup is slow here while it tracks pending edits to the array.
                        var enterChildren = true;
                        while (element.Next(enterChildren)) {
                            var depth = element.depth - elementDepth;
                            if (depth <= 0) break;
                            enterChildren = depth == 1 && element.name == "curve";
                            if (depth == 2 && element.name == "m_RotationOrder"
                                && element.propertyType == SerializedPropertyType.Integer) {
                                element.intValue = rotationOrder;
                                changedOne = true;
                            }
                        }
                    }
                }
                ProcessArray("m_EulerCurves");
                ProcessArray("m_EditorCurves");
                ProcessArray("m_EulerEditorCurves");
                if (changedOne) {
                    so.ApplyModifiedPropertiesWithoutUndo();
                }
            }
        }

    }
}
