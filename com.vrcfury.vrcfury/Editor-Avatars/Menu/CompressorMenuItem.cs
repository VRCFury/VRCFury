using UnityEditor;

namespace VF.Menu {
    internal static class CompressorMenuItem {
        private const string EditorPref = "com.vrcfury.parameterCompressor";

        public enum Value {
            Compress,
            Ask,
            Fail
        }

        public static Value Get() {
            var i = EditorPrefs.GetInt(EditorPref, 0);
            if (i == 1) return Value.Ask;
            if (i == 2) return Value.Fail;
            return Value.Compress;
        }
        internal static void Set(Value value) => EditorPrefs.SetInt(EditorPref, (int)value);
    }
}
