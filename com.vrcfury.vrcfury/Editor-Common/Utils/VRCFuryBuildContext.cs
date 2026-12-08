using System;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using VF.Exceptions;
using VF.Hooks.UnityFixes;

namespace VF.Utils {
    internal class VRCFuryBuildContext : IDisposable {
        private abstract class Reflection : ReflectionHelper {
            public static readonly PropertyInfo DisableMaterialPropertyDrawers = typeof(EditorMaterialUtility).GetProperty(
                "disableApplyMaterialPropertyDrawers",
                BindingFlags.Static | BindingFlags.NonPublic
            );
        }

        private readonly object previousDisableMaterialPropertyDrawers;
        private readonly IDisposable assetPostprocessors;
        private readonly IDisposable assetEditing;
        private bool disposed;

        public VRCFuryBuildContext() {
            assetPostprocessors = SkipAssetPostprocessorsForVrcfAssetWritesHook.Suppress();
            assetEditing = VRCFuryAssetDatabase.WithAssetEditing();

            // If we don't do this, a unity issue in RepaintImmediately can randomly throw a segfault
            RenderTexture.active = null;
            Camera.SetupCurrent(null);

            // Unity can compile a preview variant before it calls the managed material property drawers.
            previousDisableMaterialPropertyDrawers = Reflection.DisableMaterialPropertyDrawers?.GetValue(null);
            Reflection.DisableMaterialPropertyDrawers?.SetValue(null, true);
        }

        public static bool Run(Action action) {
            return VRCFExceptionUtils.ErrorDialogBoundary(() => {
                using (new VRCFuryBuildContext()) {
                    action();
                }
            });
        }

        public void Dispose() {
            if (disposed) return;
            disposed = true;
            try {
                assetEditing.Dispose();
            } finally {
                try {
                    assetPostprocessors.Dispose();
                } finally {
                    if (previousDisableMaterialPropertyDrawers != null) {
                        Reflection.DisableMaterialPropertyDrawers.SetValue(null, previousDisableMaterialPropertyDrawers);
                    }
                }
            }
        }
    }
}
