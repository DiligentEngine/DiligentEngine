using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using SysNativeLibrary = System.Runtime.InteropServices.NativeLibrary;

namespace Evergine.Bindings.Vulkan
{
    public class NativeLibrary : IDisposable
    {
        private readonly string libraryName;
        private readonly IntPtr libraryHandle;
        internal VkInstance instance;

        public IntPtr NativeHandle => libraryHandle;

        protected NativeLibrary(string libraryName)
        {
            this.libraryName = libraryName;
            libraryHandle = LoadLibrary(this.libraryName);
            if (libraryHandle == IntPtr.Zero)
            {
                throw new InvalidOperationException("Could not load " + libraryName);
            }
        }

        protected NativeLibrary(string[] libraryNames)
        {
            foreach (var name in libraryNames)
            {
                libraryHandle = LoadLibrary(name);
                if (libraryHandle != IntPtr.Zero)
                {
                    libraryName = name;
                    return;
                }
            }

            throw new InvalidOperationException("Could not load any of the following libraries: " + string.Join(", ", libraryNames));
        }

        protected IntPtr LoadLibrary(string libraryName)
        {
            if (SysNativeLibrary.TryLoad(libraryName, typeof(NativeLibrary).Assembly, null, out var lib))
            {
                return lib;
            }

            Debug.WriteLine($" ===> Error loading native library {libraryName}");
            return IntPtr.Zero;
        }

        protected void FreeLibrary(IntPtr libraryHandle)
        {
            if (libraryHandle != IntPtr.Zero)
            {
                SysNativeLibrary.Free(libraryHandle);
            }
        }

        /// The names this loader could not find, in the order they were asked for.
        ///
        /// The fork's addition. Upstream wrote a Debug line and moved on, which a release build
        /// never sees; Bulkan's loader reported a missing command as an error per command. A
        /// caller reads this after LoadFunctionPointers to learn what the driver does not offer,
        /// and an unloaded function pointer is a null one: calling it faults rather than throwing,
        /// as it did in the Beef.
        public List<string> Missing { get; } = new List<string>();

        /// The address of an exported function, or the instance's own, or zero.
        ///
        /// Returns the raw address where LoadFunction&lt;T&gt; marshalled a delegate: a function
        /// pointer type cannot be a generic type argument in C#, so the generated loader casts
        /// this instead.
        public unsafe IntPtr LoadFunctionPointer(string name)
        {
            SysNativeLibrary.TryGetExport(libraryHandle, name, out IntPtr funcPtr);
            if (funcPtr == IntPtr.Zero)
            {
                IntPtr namePtr = Marshal.StringToHGlobalAnsi(name);

                try
                {
                    funcPtr = VulkanNative.vkGetInstanceProcAddr(instance, (byte*)namePtr);
                }
                finally
                {
                    Marshal.FreeHGlobal(namePtr);
                }
            }

            if (funcPtr == IntPtr.Zero)
            {
                Missing.Add(name);
            }

            return funcPtr;
        }

        public unsafe void LoadFunction<T>(string name, out T field)
        {
            SysNativeLibrary.TryGetExport(libraryHandle, name, out IntPtr funcPtr);
            if (funcPtr == IntPtr.Zero)
            {
                IntPtr namePtr = Marshal.StringToHGlobalAnsi(name);

                try
                {
                    funcPtr = VulkanNative.vkGetInstanceProcAddr(instance, (byte*)namePtr);
                }
                finally
                {
                    Marshal.FreeHGlobal(namePtr);
                }
            }

            if (funcPtr != IntPtr.Zero)
            {
                field = Marshal.GetDelegateForFunctionPointer<T>(funcPtr);
            }
            else
            {
                field = default(T);
                Debug.WriteLine($" ===> Error loading function {name}");
            }
        }

        public void Dispose()
        {
            FreeLibrary(libraryHandle);
        }

        public static NativeLibrary Load(string libraryName)
        {
            return new NativeLibrary(libraryName);
        }

        public static NativeLibrary Load(string[] libraryNames)
        {
            return new NativeLibrary(libraryNames);
        }
    }
}
