using static VF.Localization.VFLocale;
using System;
using System.Runtime.ExceptionServices;
using VF.Exceptions;

namespace VF.Utils {
    internal static class BuildScope {
        [ThreadStatic] private static Snapshot current;

        public sealed class Snapshot {
            public string Description { get; }
            public VFGameObject Owner { get; }
            public string OwnerDescription { get; }

            internal Snapshot(string description, VFGameObject owner, string ownerDescription) {
                Description = description;
                Owner = owner;
                OwnerDescription = ownerDescription;
            }
        }

        public static string CurrentDescription => current?.Description ?? "";

        public static Snapshot Capture(
            string name = null,
            VFGameObject owner = null,
            string ownerDescription = null
        ) {
            if (string.IsNullOrEmpty(name)) return current;
            return new Snapshot(
                current == null ? name : $"{current.Description} → {name}",
                owner ?? current?.Owner,
                owner == null ? current?.OwnerDescription : ownerDescription ?? name
            );
        }

        public static void Run(string name, Action action) => Run(Capture(name), action);

        public static void Run(string name, VFGameObject owner, Action action) => Run(Capture(name, owner), action);

        public static T Run<T>(string name, Func<T> action) => Run(Capture(name), action);

        public static void Run(Snapshot scope, Action action) {
            Run<object>(scope, () => {
                action();
                return null;
            });
        }

        /**
         * Restores the scope of the code that queued deferred work for the duration of that work.
         */
        public static T Run<T>(Snapshot scope, Func<T> action) {
            var previous = current;
            current = scope;
            try {
                return action();
            } catch (Exception e) when (scope != null) {
                var cause = VRCFExceptionUtils.GetGoodCause(e);
                if (cause is ScopeException) {
                    if (cause == e) throw;
                    ExceptionDispatchInfo.Capture(cause).Throw();
                }
                throw new ScopeException(scope.Description, cause);
            } finally {
                current = previous;
            }
        }

        private sealed class ScopeException : ExceptionWithCause {
            public ScopeException(string description, Exception cause) : base(Tr("scopeException.vrcfuryBuildFailedIn", description), cause) {
            }
        }
    }
}
