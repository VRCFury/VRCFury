using static VF.Localization.VFLocale;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using VF.Feature.Base;
using VF.Injector;
using VF.Utils;
using VF.Utils.Controller;
using VRC.SDK3.Avatars.Components;

namespace VF.Service {
    [VFService]
    internal class FixAudioService {
        [VFAutowired] private readonly ControllersService controllers;
        [VFAutowired] private readonly AnimatorHolderService animators;
        [VFAutowired] private readonly VFGameObject avatarObject;

        private IEnumerable<VFController> GetAllControllers() {
            return controllers.GetAllUsedControllers()
                .Cast<VFController>()
                .Concat(animators.GetSubControllers().Select(entry => entry.controller));
        }
        
        [FeatureBuilderAction(FeatureOrder.FixAudio)]
        public void Apply() {
            if (!BuildTargetUtils.IsDesktop()) {
                foreach (var audio in avatarObject.GetComponentsInSelfAndChildren<AudioSource>()) {
                    Object.DestroyImmediate(audio);
                }
#if VRCSDK_HAS_ANIMATOR_PLAY_AUDIO
                foreach (var c in GetAllControllers()) {
                    foreach (var layer in c.GetLayers()) {
                        layer.RewriteBehaviours<VRCAnimatorPlayAudio>(b => null);
                    }
                }
#endif
                return;
            }

            var cache = new Dictionary<AudioClip, AudioClip>();
            AudioClip FixClip(AudioClip input) {
                if (input == null) return null;
                if (cache.TryGetValue(input, out var cached)) return cached;
                AudioClip output;
                if (input.loadInBackground || input.loadType != AudioClipLoadType.DecompressOnLoad) {
                    output = input;
                } else {
                    output = input.Clone(Tr("fixAudioService.enabledLoadInBackground"));
                    using var so = new SerializedObject(output);
                    so.FindProperty("m_LoadInBackground").boolValue = true;
                    so.ApplyModifiedPropertiesWithoutUndo();
                }
                cache[input] = output;
                return output;
            }
            
            foreach (var audio in avatarObject.GetComponentsInSelfAndChildren<AudioSource>()) {
                var newClip = FixClip(audio.clip);
                if (newClip != audio.clip) {
                    var wasEnabled = audio.enabled;
                    audio.enabled = false;
                    audio.clip = newClip;
                    EditorUtility.SetDirty(audio);
                    audio.enabled = wasEnabled;
                }
            }
#if VRCSDK_HAS_ANIMATOR_PLAY_AUDIO
            foreach (var c in GetAllControllers()) {
                foreach (var layer in c.GetLayers()) {
                    layer.RewriteBehaviours<VRCAnimatorPlayAudio>(audio => {
                        audio.Clips = audio.Clips.Select(FixClip).ToArray();
                        return audio;
                    });
                }
            }
#endif
        }
    }
}
