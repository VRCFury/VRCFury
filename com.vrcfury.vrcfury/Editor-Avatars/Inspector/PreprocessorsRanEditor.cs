using static VF.Localization.VFLocale;
using UnityEditor;
using UnityEngine.UIElements;
using VF.Model;

namespace VF.Inspector {
    [CustomEditor(typeof(VRCFuryTest), true)]
    internal class PreprocessorsRanEditor : Editor {
        public override VisualElement CreateInspectorGUI() {
            return VRCFuryEditorUtils.Error(
                Tr("preprocessorsRanEditor.thisObjectIsAn"));
        }

        // [VFInit]
        // private static void Init() {
        //     VRCFuryTest.onDestroy = c => {
        //         var wasPlaying = Application.isPlaying;
        //         var go = c.gameObject;
        //
        //         EditorApplication.delayCall += () => {
        //             if (go == null) return; // Whole object was deleted
        //             if (wasPlaying != Application.isPlaying)
        //                 return; // play mode changed, it could have been deleted when leaving play mode
        //
        //             if (!Application.isPlaying) {
        //                 var ok = EditorUtility.DisplayDialog(
        //                     "Warning",
        //                     "This is an avatar test copy. Attepting to save or upload this copy can result in catastrophic future breakage," +
        //                     " including avatars running preprocessors multiple times, asset files being lost (since they are temporary), or other" +
        //                     " irreversible issues. Are you sure you want to continue?",
        //                     "Yes, remove this component",
        //                     "Cancel"
        //                 );
        //                 if (ok) {
        //                     return;
        //                 }
        //             }
        //
        //             go.AddComponent<VRCFuryTest>();
        //         };
        //     };
        // }
    }
    
}
