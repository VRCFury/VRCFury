#if UNITY_EDITOR_OSX
using System;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Remoting;
using System.Runtime.Remoting.Messaging;
using System.Runtime.Remoting.Proxies;
using HarmonyLib;

namespace VF.Hooks {
    /**
     * This hook patches the VRCSDK's old version of Harmony to work on apple silicon.
     *
     * Harmony 2.0.5 fails its first patch on Apple Silicon because macOS won't let
     * MonoMod use mprotect to make Mono's JIT pages writable.
     *
     * We install this proxy before Harmony's self-test so MonoMod writes the jump
     * to a temporary buffer and we can copy it into the method ourselves.
     *
     * Calling pthread_jit_write_protect_np(0) from C# would crash as soon as it
     * returned, since the C# code we're returning to is on those same JIT pages.
     * That's why the ARM64 code below runs on a separate page and turns write
     * protection back on before returning.
     */
    internal sealed class LegacyHarmonyAppleSilicon : RealProxy {
        private const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
        private const int Arm64DetourSize = 16;
        private readonly object armPlatform;
        private readonly FieldInfo detourAddress;
        private readonly FieldInfo detourSize;
        private readonly byte arm64DetourType;

        public static void Initialize() {
            var assembly = typeof(Harmony).Assembly;
            if (RuntimeInformation.ProcessArchitecture != Architecture.Arm64
                || assembly.GetName().Version != new Version(2, 0, 5, 0)) return;

            var helper = assembly.GetType("MonoMod.RuntimeDetour.DetourHelper", true);
            var nativeField = helper.GetField("_Native", All);
            var current = nativeField.GetValue(null);
            if (current != null && (RemotingServices.IsTransparentProxy(current)
                || current.GetType().Assembly != assembly)) return;
            if (SupportsJitWrites() == 0) return;

            var platform = assembly.GetType("MonoMod.RuntimeDetour.Platforms.DetourNativeARMPlatform", true);
            var data = assembly.GetType("MonoMod.RuntimeDetour.NativeDetourData", true);
            var proxy = new LegacyHarmonyAppleSilicon(nativeField.FieldType, platform, data);
            helper.GetProperty("Native", All).SetValue(null, proxy.GetTransparentProxy());
        }

        private LegacyHarmonyAppleSilicon(Type contract, Type platform, Type data) : base(contract) {
            armPlatform = Activator.CreateInstance(platform, true);
            detourAddress = data.GetField("Method");
            detourSize = data.GetField("Size");
            var detourType = platform.GetNestedType("DetourType", BindingFlags.Public | BindingFlags.NonPublic);
            arm64DetourType = Convert.ToByte(Enum.Parse(detourType, "AArch64"));
        }

        [DllImport("libSystem.B.dylib", EntryPoint = "pthread_jit_write_protect_supported_np")]
        private static extern int SupportsJitWrites();

        [DllImport("libSystem.B.dylib", SetLastError = true)]
        private static extern IntPtr mmap(IntPtr address, ulong length, int protection, int flags, int fd, long offset);

        [DllImport("libSystem.B.dylib", SetLastError = true)]
        private static extern int mprotect(IntPtr address, ulong length, int protection);

        [DllImport("libSystem.B.dylib")]
        private static extern int munmap(IntPtr address, ulong length);

        [DllImport("libSystem.B.dylib")]
        private static extern IntPtr dlsym(IntPtr handle, string symbol);

        [DllImport("libSystem.B.dylib")]
        private static extern void sys_icache_invalidate(IntPtr address, ulong length);

        // Copy16 is the machine code for this delegate. On macOS ARM64 the three pointers
        // arrive in x0, x1 and x2, in that order. writeProtect is pthread_jit_write_protect_np.
        private delegate void CopyDetour(IntPtr destination, IntPtr source, IntPtr writeProtect);

        // Equivalent C, kept here so you can see exactly what runs outside Mono:
        //
        //   void copy16(void *dst, const void *src, void (*writeProtect)(int)) {
        //       writeProtect(0);
        //       memcpy(dst, src, 16);
        //       writeProtect(1);
        //   }
        //
        // Each uint is one ARM64 instruction. To check the hex, put the instructions from
        // the right column in copy16.s and run clang -arch arm64 -c copy16.s && otool -t copy16.o
        private static readonly uint[] Copy16 = {
            // Save the caller's frame pointer (x29) and return address (x30). We need
            // 40 bytes for those and our three pointers, rounded up to keep sp 16-byte aligned.
            0xa9bd7bfd, // stp x29, x30, [sp, #-48]!
            0x910003fd, // mov x29, sp

            // The call can overwrite all three argument registers. Save them before
            // setting w0 (the low 32 bits of x0) to the int argument for writeProtect(0).
            0xa90107e0, // stp x0, x1, [sp, #16]
            0xf90013e2, // str x2, [sp, #32]
            0x52800000, // mov w0, #0
            0xd63f0040, // blr x2

            // This thread can now write JIT pages but can't execute them. Reload dst
            // and src, then copy the entire jump through the 128-bit register q0.
            // The single store doesn't guarantee an atomic patch across threads.
            0xa94107e0, // ldp x0, x1, [sp, #16]
            0x3dc00020, // ldr q0, [x1]
            0x3d800000, // str q0, [x0]

            // Reload writeProtect into scratch register x16 and restore the caller's
            // stack and return address. Unlike blr, br leaves x30 alone, so writeProtect(1)
            // returns straight to Mono once JIT code is executable again.
            0xf94013f0, // ldr x16, [sp, #32]
            0x52800020, // mov w0, #1
            0xa8c37bfd, // ldp x29, x30, [sp], #48
            0xd61f0200  // br x16
        };

        private static void WriteJit(IntPtr destination, IntPtr source) {
            const int read = 1, write = 2, execute = 4, mapPrivate = 2, mapAnon = 0x1000;

            // Look up the native address in the loaded libraries (RTLD_DEFAULT on macOS).
            // Copy16 needs to call libSystem directly. A managed wrapper would run JIT code.
            var writeProtect = dlsym(new IntPtr(-2), "pthread_jit_write_protect_np"); // RTLD_DEFAULT
            if (writeProtect == IntPtr.Zero) throw new EntryPointNotFoundException("pthread_jit_write_protect_np");

            // Allocate a private, anonymous page for the 52-byte copier. Leave MAP_JIT off
            // so changing this thread's JIT permissions won't stop the copier itself.
            // mmap rounds up to a page and returns MAP_FAILED (-1) on failure.
            var length = (ulong)Copy16.Length * sizeof(uint);
            var callback = mmap(IntPtr.Zero, length, read | write, mapPrivate | mapAnon, -1, 0);
            if (callback == new IntPtr(-1)) throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
            try {
                // Write the instruction bits verbatim, including words with the sign bit set.
                // Only this temporary page goes from read/write to read/execute. We never
                // ask mprotect for write and execute together or call it on Mono's pages.
                for (var i = 0; i < Copy16.Length; i++) {
                    Marshal.WriteInt32(callback, i * sizeof(uint), unchecked((int)Copy16[i]));
                }
                if (mprotect(callback, length, read | execute) != 0) {
                    throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
                }

                // ARM64 can fetch stale instructions after a write. We wrote code in two
                // places, so invalidate the copier before calling it and the patched method
                // after the copier returns. Only the 16-byte jump stays in the method.
                sys_icache_invalidate(callback, length);
                Marshal.GetDelegateForFunctionPointer<CopyDetour>(callback)(destination, source, writeProtect);
                sys_icache_invalidate(destination, Arm64DetourSize);
            } finally {
                // The delegate is only used for the synchronous call above.
                munmap(callback, length);
            }
        }

        public override IMessage Invoke(IMessage message) {
            var call = (IMethodCallMessage)message;
            try {
                var result = Dispatch(call);
                return new ReturnMessage(result, null, 0, call.LogicalCallContext, call);
            } catch (TargetInvocationException exception) {
                return new ReturnMessage(exception.InnerException ?? exception, call);
            } catch (Exception exception) {
                return new ReturnMessage(exception, call);
            }
        }

        private object Dispatch(IMethodCallMessage call) {
            var args = call.Args;
            switch (call.MethodName) {
                // WriteJit handles both permission changes and instruction cache invalidation.
                case "MakeWritable":
                case "MakeExecutable":
                case "FlushICache":
                    return null;
                case "Apply":
                    Apply(call.MethodBase, args);
                    return null;
                case "Copy":
                    // MonoMod passes (source, destination, type). Copy16 takes destination first.
                    if ((byte)args[2] != arm64DetourType) throw new NotSupportedException("Expected an ARM64 detour.");
                    WriteJit((IntPtr)args[1], (IntPtr)args[0]);
                    return null;
                default:
                    return call.MethodBase.Invoke(armPlatform, args);
            }
        }

        private void Apply(MethodBase apply, object[] args) {
            var detour = args[0];
            if ((uint)detourSize.GetValue(detour) != Arm64DetourSize) throw new NotSupportedException("Unexpected ARM64 detour size.");
            var address = (IntPtr)detourAddress.GetValue(detour);
            var buffer = Marshal.AllocHGlobal(Arm64DetourSize);
            try {
                // MonoMod emits two 4-byte instructions (load and branch) followed by the
                // 8-byte target address. The load reads that address relative to itself,
                // so moving all 16 bytes together keeps the jump valid.
                detourAddress.SetValue(detour, buffer);
                apply.Invoke(armPlatform, args);
                WriteJit(address, buffer);
            } finally {
                detourAddress.SetValue(detour, address);
                Marshal.FreeHGlobal(buffer);
            }
        }
    }
}
#endif
