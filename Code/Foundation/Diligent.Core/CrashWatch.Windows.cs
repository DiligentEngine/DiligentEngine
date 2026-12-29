using System;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Diligent.Core;

public static partial class CrashWatch
{
    /// On Windows, the child is put in a job that ends its process when the last handle to it
    /// closes. The watcher holds the only handle, and the system closes it when the watcher dies,
    /// killed included, which is what Linux's parent death signal is on that side.
    [SupportedOSPlatform("windows")]
    private sealed partial class WindowsJob : IDisposable
    {
        private const int ExtendedLimitInformation = 9;
        private const uint KillOnJobClose = 0x2000;

        /// What the child starts is not in the job, so it outlives the watcher: a launcher's
        /// editor, a build the editor runs.
        private const uint SilentBreakawayOk = 0x1000;

        private nint m_job;

        private WindowsJob(nint job)
        {
            m_job = job;
        }

        public static unsafe WindowsJob? Create(System.Diagnostics.Process child)
        {
            nint job = CreateJobObjectW(0, 0);
            if (job == 0)
            {
                return null;
            }

            ExtendedLimit limit = default;
            limit.Basic.LimitFlags = KillOnJobClose | SilentBreakawayOk;
            if ((SetInformationJobObject(job, ExtendedLimitInformation, &limit,
                    (uint)sizeof(ExtendedLimit)) == 0)
                || (AssignProcessToJobObject(job, child.Handle) == 0))
            {
                _ = CloseHandle(job);
                return null;
            }

            return new WindowsJob(job);
        }

        public void Dispose()
        {
            if (m_job != 0)
            {
                _ = CloseHandle(m_job);
                m_job = 0;
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct BasicLimit
        {
            public long PerProcessUserTimeLimit;
            public long PerJobUserTimeLimit;
            public uint LimitFlags;
            public nuint MinimumWorkingSetSize;
            public nuint MaximumWorkingSetSize;
            public uint ActiveProcessLimit;
            public nuint Affinity;
            public uint PriorityClass;
            public uint SchedulingClass;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct IoCounters
        {
            public ulong ReadOperationCount;
            public ulong WriteOperationCount;
            public ulong OtherOperationCount;
            public ulong ReadTransferCount;
            public ulong WriteTransferCount;
            public ulong OtherTransferCount;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct ExtendedLimit
        {
            public BasicLimit Basic;
            public IoCounters Io;
            public nuint ProcessMemoryLimit;
            public nuint JobMemoryLimit;
            public nuint PeakProcessMemoryUsed;
            public nuint PeakJobMemoryUsed;
        }

        [LibraryImport("kernel32", EntryPoint = "CreateJobObjectW")]
        private static partial nint CreateJobObjectW(nint attributes, nint name);

        [LibraryImport("kernel32", EntryPoint = "SetInformationJobObject")]
        private static unsafe partial int SetInformationJobObject(nint job, int infoClass,
            void* info, uint length);

        [LibraryImport("kernel32", EntryPoint = "AssignProcessToJobObject")]
        private static partial int AssignProcessToJobObject(nint job, nint process);

        [LibraryImport("kernel32", EntryPoint = "CloseHandle")]
        private static partial int CloseHandle(nint handle);
    }
}
