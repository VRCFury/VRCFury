using static VF.Localization.VFLocale;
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
        // Replacing a binding must replace its writer too, even when the dictionary keeps the old key.
        internal struct CurveEntry {
            public FloatOrObjectCurve curve;
            public BuildScope.Snapshot scope;
            public AnimationClip clip;
            public VFState state;

            public CurveEntry WithCurve(FloatOrObjectCurve replacement) {
                var copy = this;
                copy.curve = replacement;
                return copy;
            }
        }

        private Dictionary<VFBinding, CurveEntry> curves = new();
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

            var scope = BuildScope.Capture();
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
                var entry = new CurveEntry { curve = curve, scope = scope, clip = raw };
                if (VFBinding.IsAnimatorBinding(rawBinding)) {
                    output.curves[context.GetAnimatorBinding(rawBinding.propertyName)] = entry;
                    continue;
                }
                var resolvedObject = VFResolvedObject.Load(rawBinding.path, context, rawBinding.type);
                if (!resolvedObject.HasValue) {
                    output.changedFromOriginalSourceClip = true;
                    output.RecordBindingChange(Tr(
                        "vfClip.droppedWhileRewritingIts",
                        rawBinding.path,
                        rawBinding.type.Name,
                        rawBinding.propertyName
                    ));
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
                    entry.curve = curve.Scale(rootScale);
                    output.changedFromOriginalSourceClip = true;
                }
                output.curves[binding] = entry;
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
            foreach (var (binding, entry) in curves) {
                var curve = entry.curve;
                var rawBinding = binding.ToEditorCurveBindingForSave(saveBindingRoot, context.BindingPaths);
                if (!rawBinding.HasValue) {
                    context.ReportBindingChange?.Invoke(
                        this,
                        Tr("vfClip.droppedBecauseItsTarget", DescribeSourceBinding(binding))
                    );
                    continue;
                }
                if (context.ReportBindingChange != null && originalSourceClip != null && !binding.IsAnimatorBinding()
                    && rawBinding.Value.path != binding.GetStoredPath()) {
                    context.ReportBindingChange(
                        this,
                        Tr(
                            "vfClip.retargetedTo",
                            DescribeSourceBinding(binding),
                            rawBinding.Value.path
                        )
                    );
                }
                savableCurves.Add((rawBinding.Value, curve));
                keyCount += curve.IsFloat ? curve.FloatCurve.length : curve.ObjectCurve.Length;
            }
            clip.name = clipName ?? clip.name;
            if (clip.events.Length > 0) {
                AnimationUtility.SetAnimationEvents(clip, new AnimationEvent[] { });
            }

            // Set the frame rate with no curves present to avoid rebuilding Unity's humanoid animation data.
            if (originalSourceClip != null) clip.ClearCurves();
            if (clip.frameRate != frameRate) clip.frameRate = frameRate;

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
            Func<FloatOrObjectCurve, FloatOrObjectCurve> copyCurve,
            VFState sourceState = null
        ) {
            if (context == null) context = new VFCloneContext();
            if (context.Motions.TryGetValue(this, out var existing)) {
                return existing;
            }
            var clone = new VFClip(sourceRaw as AnimationClip);
            context.Motions[this] = clone;
            var scope = BuildScope.Capture();
            clone.curves = curves.ToDictionary(
                pair => pair.Key,
                pair => {
                    var copy = pair.Value;
                    copy.curve = copyCurve(copy.curve);
                    copy.scope ??= scope;
                    copy.state ??= sourceState;
                    return copy;
                }
            );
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
            var beforeCurves = rewriter.Matches == null
                ? curves.ToArray()
                : curves.Where(pair => rewriter.Matches(pair.Key)).ToArray();
            if (beforeCurves.Length == 0) return;
            var changes = new List<(VFBinding, CurveEntry)>();
            foreach (var (binding, entry) in beforeCurves) {
                var curve = entry.curve;
                var (newBinding, newCurve, curveUpdated) = rewriter.RewriteMatchedCurve(binding, curve);
                if (newCurve == null) {
                    if (originalSourceClip != null) RecordBindingChange(Tr("vfClip.droppedDuringAnAnimation", DescribeSourceBinding(binding)));
                    changes.Add((binding, default));
                } else if (binding != newBinding) {
                    if (originalSourceClip != null && (binding.type != newBinding.type || binding.propertyName != newBinding.propertyName)) {
                        RecordBindingChange(
                            Tr(
                                "vfClip.rewroteTo",
                                DescribeSourceBinding(binding),
                                newBinding.type?.Name,
                                newBinding.propertyName
                            )
                        );
                    }
                    changes.Add((binding, default));
                    changes.Add((newBinding, entry.WithCurve(newCurve)));
                } else if (curve != newCurve || curveUpdated) {
                    changes.Add((binding, entry.WithCurve(newCurve)));
                }
            }
            foreach (var (binding, entry) in changes) SetEntry(binding, entry);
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

        internal IReadOnlyCollection<VFBinding> GetAllBindings() => curves.Keys;

        internal IReadOnlyDictionary<VFBinding, CurveEntry> curveEntries => curves;

        internal IEnumerable<(VFBinding binding, bool isFloat)> GetBindingTypes() {
            return curves.Select(pair => (pair.Key, pair.Value.curve.IsFloat));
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
                    RecordBindingChange(Tr("vfClip.droppedDuringBindingCleanup", DescribeSourceBinding(binding)));
                }
                curves.Remove(binding);
            }
            changedFromOriginalSourceClip = true;
        }

        internal (VFBinding, FloatOrObjectCurve)[] GetAllCurves(Func<VFBinding, bool> filter = null) {
            return curves
                .Where(pair => filter == null || filter(pair.Key))
                .Select(pair => (pair.Key, pair.Value.curve.Clone()))
                .ToArray();
        }

        internal IEnumerable<(VFBinding binding, FloatOrObject value)> GetLastValues() {
            return curves.Select(pair => (pair.Key, pair.Value.curve.GetLast()));
        }

        internal (VFBinding, AnimationCurve)[] GetFloatCurves(Func<VFBinding, bool> filter = null) {
            return curves
                .Where(pair => pair.Value.curve.IsFloat && (filter == null || filter(pair.Key)))
                .Select(pair => (pair.Key, pair.Value.curve.FloatCurve))
                .ToArray();
        }

        internal override VFBinding[] GetFloatBindings() => GetFloatBindings(null);

        internal IEnumerable<string> GetAnimatedParameters() {
            foreach (var pair in curves) {
                if (pair.Value.curve.IsFloat && pair.Key.GetPropType() == EditorCurveBindingType.Aap) {
                    yield return pair.Key.propertyName;
                }
            }
        }

        internal VFBinding[] GetFloatBindings(Func<VFBinding, bool> filter) {
            return curves
                .Where(pair => pair.Value.curve.IsFloat && (filter == null || filter(pair.Key)))
                .Select(pair => pair.Key)
                .ToArray();
        }

        internal VFBinding[] GetObjectBindings() {
            return curves
                .Where(pair => !pair.Value.curve.IsFloat)
                .Select(pair => pair.Key)
                .ToArray();
        }

        internal void SetCurve(VFBinding binding, FloatOrObjectCurve curve) {
            var entry = new CurveEntry {
                curve = curve,
                scope = BuildScope.Capture(),
                clip = sourceRaw as AnimationClip
            };
            SetEntry(binding, entry);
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

        internal void SetEntry(VFBinding binding, CurveEntry entry) {
            changedFromOriginalSourceClip = true;
            if (entry.curve == null) {
                curves.Remove(binding);
            } else {
                UpdateLengthIfLonger(entry.curve.lengthInSeconds);
                entry.curve = entry.curve.Clone();
                curves[binding] = entry;
            }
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
            foreach (var entry in curves.Values) {
                var curve = entry.curve;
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
            foreach (var entry in curves.Values) {
                var curve = entry.curve;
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
                    pair => pair.Value.WithCurve(pair.Value.curve.ScaleTime(1 / length))
                );
            }
            output.lengthInSeconds = length > 0 ? 1 : 0;
            output.changedFromOriginalSourceClip = true;
            return output;
        }

        internal override bool IsEmptyOrZeroLength() {
            return GetLengthInSeconds() == 0 || curves.Count == 0;
        }

        internal override VFMotion EvaluateMotion(float fraction, VFState sourceState = null) {
            var timeSeconds = fraction * GetLengthInSeconds();
            FloatOrObjectCurve Sample(FloatOrObjectCurve curve) {
                if (curve.IsFloat) {
                    return curve.FloatCurve.Evaluate(timeSeconds);
                }
                var keys = curve.ObjectCurve;
                for (var i = keys.Length - 1; i >= 0; i--) {
                    if (timeSeconds >= keys[i].time) return keys[i].value;
                }
                return keys.Length > 0 ? keys[0].value : null;
            }
            var output = (VFClip)CloneWithCurves(null, Sample, sourceState);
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
            if (curves.TryGetValue(binding, out var entry) && entry.curve.IsFloat) {
                return entry.curve.FloatCurve;
            }
            return null;
        }

        internal FloatOrObjectCurve GetCurve(VFBinding binding, bool isFloat) {
            if (!curves.TryGetValue(binding, out var entry)) return null;
            if (entry.curve.IsFloat != isFloat) return null;
            return entry.curve.Clone();
        }

        internal bool HasCurve(VFBinding binding, bool isFloat) {
            return curves.TryGetValue(binding, out var entry) && entry.curve.IsFloat == isFloat;
        }

        internal ObjectReferenceKeyframe[] GetObjectCurve(VFBinding binding) {
            if (curves.TryGetValue(binding, out var entry) && !entry.curve.IsFloat) {
                return entry.curve.ObjectCurve.ToArray();
            }
            return null;
        }

        internal void Clear() {
            curves.Clear();
            lengthInSeconds = 0;
            changedFromOriginalSourceClip = true;
        }

        internal void CopyFrom(VFClip clip) {
            if (clip == null || clip == this) return;
            foreach (var (binding, entry) in clip.curves) {
                curves[binding] = entry.WithCurve(entry.curve.Clone());
            }
            lengthInSeconds = Math.Max(lengthInSeconds, clip.lengthInSeconds);
            changedFromOriginalSourceClip = true;
        }

        internal void Reverse() {
            var length = GetLengthInSeconds();
            curves = curves.ToDictionary(
                pair => pair.Key,
                pair => pair.Value.WithCurve(pair.Value.curve.Reverse(length))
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
            VisitEulerOrders(originalSourceClip, (path, order) => {
                if (finalizedPathsByStoredPath.TryGetValue(path, out var paths)) {
                    foreach (var finalPath in paths) nonStandardEulerOrders[finalPath] = order;
                } else {
                    nonStandardEulerOrders[path] = order;
                }
                return order;
            }, onlyNonStandard: true);
            if (nonStandardEulerOrders.Count > 0) {
                VisitEulerOrders(clip, (path, order) =>
                    nonStandardEulerOrders.TryGetValue(path, out var replacement) ? replacement : order);
            }
        }

        // These describe Unity's native array element types. They contain no data from the clip.
        private static readonly Dictionary<string, EulerElementLayout> EulerLayouts = new();

        /** Unity stores rotation order alongside the keys in both runtime and editor curve arrays. */
        private static void VisitEulerOrders(AnimationClip clip, Func<string, int, int> visit, bool onlyNonStandard = false) {
            using var serialized = new SerializedObject(clip);
            foreach (var name in new[] { "m_EulerCurves", "m_EditorCurves", "m_EulerEditorCurves" }) {
                using var array = serialized.FindProperty(name);
                var count = array?.arraySize ?? 0;
                if (count == 0) continue;
                using var first = array.GetArrayElementAtIndex(0);
                if (!EulerLayouts.TryGetValue(name, out var layout)) {
                    EulerLayouts[name] = layout = new EulerElementLayout(first);
                }
                if (!layout.IsValid) continue;

                // Finish reading paths before editing. Native property lookups get very slow
                // while Unity tracks changes to a large array.
                int?[] changes = null;
                using var reader = first.Copy();
                for (var i = 0; i < count; i++) {
                    var (path, order) = layout.Read(reader, onlyNonStandard);
                    if (onlyNonStandard && order == 4) continue;
                    var replacement = visit(path, order);
                    if (replacement == order) continue;
                    changes ??= new int?[count];
                    changes[i] = replacement;
                }
                if (changes == null) continue;
                foreach (var change in changes) {
                    if (change.HasValue) layout.Write(first, change.Value);
                    else first.Next(false);
                }
            }
            if (serialized.hasModifiedProperties) serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        /**
         * Each array has a fixed element type. Find its path and rotation order once, then
         * walk the same fields in each element. Skip the variable-length keyframe array.
         */
        private sealed class EulerElementLayout {
            private readonly List<bool> steps = new();
            private readonly int pathStep = -1;
            private readonly int orderStep = -1;
            public bool IsValid => pathStep >= 0 && orderStep >= 0;

            public EulerElementLayout(SerializedProperty element) {
                using var p = element.Copy();
                var root = p.depth;
                var enter = true;
                while (true) {
                    steps.Add(enter);
                    if (!p.Next(enter) || p.depth <= root) return;
                    var depth = p.depth - root;
                    enter = depth == 1 && p.name == "curve";
                    if (depth == 1 && p.name == "path" && p.propertyType == SerializedPropertyType.String) {
                        pathStep = steps.Count - 1;
                    } else if (depth == 2 && p.name == "m_RotationOrder" && p.propertyType == SerializedPropertyType.Integer) {
                        orderStep = steps.Count - 1;
                    }
                }
            }

            public (string path, int order) Read(SerializedProperty p, bool onlyNonStandard) {
                string path = null;
                var order = 0;
                for (var i = 0; i < steps.Count; i++) {
                    p.Next(steps[i]);
                    if (i == pathStep && (!onlyNonStandard || order != 4)) path = p.stringValue;
                    else if (i == orderStep) order = p.intValue;
                }
                return (path, order);
            }

            public void Write(SerializedProperty p, int order) {
                for (var i = 0; i < steps.Count; i++) {
                    p.Next(steps[i]);
                    if (i == orderStep) p.intValue = order;
                }
            }
        }

    }
}
