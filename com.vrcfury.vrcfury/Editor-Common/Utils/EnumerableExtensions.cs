using static VF.Localization.VFLocale;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace VF.Utils {
    internal static class EnumerableExtensions {
        public static IEnumerable<T> NotNull<T>(this IEnumerable<T> source) {
            return source.Where(value => value switch {
                null => false,
                UnityEngine.Object unityObject => unityObject != null,
                VFGameObject gameObject => gameObject != null,
                _ => (bool)((dynamic)value != null)
            });
        }
        
        public static void ForEach<T>(this IEnumerable<T> source, Action<T> with) {
            foreach (var item in source) {
                with(item);
            }
        }

        public static IEnumerable<IEnumerable<T>> Chunk<T>(this IEnumerable<T> source, int chunkSize) {
            return source
                .Select((e,i) => (e,i))
                .GroupBy(x => x.i / chunkSize)
                .Select(g => g.Select(x => x.e));
        }
        
        // https://stackoverflow.com/questions/58273898/linq-cross-join-list-of-lists-cartesian-product-for-unknown-number-of-lists
        public static IEnumerable<IEnumerable<T>> CrossProduct<T>(
            this IEnumerable<IEnumerable<T>> source) => 
            source.Aggregate(
                (IEnumerable<IEnumerable<T>>) new[] { Enumerable.Empty<T>() },
                (acc, src) => src.SelectMany(x => acc.Select(a => a.Concat(new[] {x}))));

        public static string Join(this IEnumerable<string> source, string separator) {
            return string.Join(separator, source);
        }
        public static string Join(this IEnumerable<string> source, char separator) {
#if UNITY_2021_2_OR_NEWER
            return string.Join(separator, source);
#else
            return string.Join(separator+"", source);
#endif
        }

        public static string JoinWithMore(this IEnumerable<string> e, int max) {
            var source = e.ToList();
            var count = source.Count();
            return source.Take(max).Join('\n')
                   + (count > max ? Tr("enumerableExtensions.andMore", (count - max)) : "");
        }

        public static IEnumerable<(A, B)> Zip<A, B>(this IEnumerable<A> a, IEnumerable<B> b) {
            return a.Zip(b, (a1, b1) => (a1, b1));
        }
    }
}
