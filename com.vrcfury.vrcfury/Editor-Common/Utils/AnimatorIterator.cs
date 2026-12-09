using System;
using System.Collections.Generic;
using System.Linq;
using VF.Utils.Controller;

namespace VF.Utils {
    // Traverses animator graphs, including shared motions and additive reference poses.
    internal static class AnimatorIterator {

        public abstract class Iterator<T> {
            public virtual IReadOnlyCollection<T> From(VFMotion root) => Array.Empty<T>();
            public IReadOnlyCollection<T> From(VFState state) => From(state?.motion);
            public abstract IReadOnlyCollection<T> From(VFLayer layer);
            public abstract IReadOnlyCollection<T> From(IEnumerable<VFLayer> layers);
            public IReadOnlyCollection<T> From(VFController controller) => From(controller?.GetLayers());
        }

        public class States : Iterator<VFState> {
            public override IReadOnlyCollection<VFState> From(VFLayer root) {
                return root.allStates.ToHashSet();
            }

            public override IReadOnlyCollection<VFState> From(IEnumerable<VFLayer> layers) {
                if (layers == null) return Array.Empty<VFState>();
                return layers.SelectMany(layer => layer.allStates).ToHashSet();
            }
        }

        public abstract class MotionIterator<T> : Iterator<T> where T : VFMotion {
            public override IReadOnlyCollection<T> From(VFMotion root) {
                if (root == null) return Array.Empty<T>();
                if (root is VFClip clip && clip.GetAdditiveReferencePoseClip() == null) {
                    return root is T match ? new[] { match } : Array.Empty<T>();
                }
                return Collect(new[] { root });
            }

            public override IReadOnlyCollection<T> From(VFLayer root) {
                return FromStates(root.allStates);
            }

            public override IReadOnlyCollection<T> From(IEnumerable<VFLayer> layers) {
                if (layers == null) return Array.Empty<T>();
                return FromStates(layers.SelectMany(layer => layer.allStates));
            }

            public IReadOnlyCollection<T> FromStates(IEnumerable<VFState> states) {
                return Collect(states.Select(state => state?.motion));
            }

            private static IReadOnlyCollection<T> Collect(IEnumerable<VFMotion> roots) {
                var visited = new HashSet<VFMotion>();
                var output = new List<T>();
                var stack = new Stack<VFMotion>(roots);
                while (stack.Count > 0) {
                    var motion = stack.Pop();
                    if (motion == null || !visited.Add(motion)) continue;
                    if (motion is T match) output.Add(match);
                    if (motion is VFTree tree) {
                        foreach (var child in tree.children) stack.Push(child.motion);
                    } else if (motion is VFClip clip) {
                        stack.Push(clip.GetAdditiveReferencePoseClip());
                    }
                }
                return output;
            }
        }

        public class Motions : MotionIterator<VFMotion> { }
        public class Clips : MotionIterator<VFClip> { }
        public class Trees : MotionIterator<VFTree> { }
    }
}
