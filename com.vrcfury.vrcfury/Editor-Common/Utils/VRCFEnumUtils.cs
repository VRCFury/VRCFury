using static VF.Localization.VFLocale;
using System;
using System.Collections.Generic;

namespace VF.Utils {
    internal static class VRCFEnumUtils {
        public static string GetName(Enum enumval) {
            try {
                return Enum.GetName(enumval.GetType(), enumval);
            } catch(Exception) {
                return Tr("vrcfEnumUtils.unknownEnum");
            }
        }

        public static T Parse<T>(string name) where T : Enum {
            try {
                return (T)Enum.Parse(typeof(T), name);
            } catch(Exception) {
                return default;
            }
        }
        
        public static IList<T> GetValues<T>() {
            return (T[])Enum.GetValues(typeof(T));
        }
        
        private static class DefinedValues<T> where T : struct, Enum {
            public static readonly HashSet<T> values = new HashSet<T>(GetValues<T>());
        }

        public static bool IsValid<T>(T value) where T : struct, Enum {
            return DefinedValues<T>.values.Contains(value);
        }
    }
}
