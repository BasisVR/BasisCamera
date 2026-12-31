using System;
using System.IO;
using System.Threading;
using Unity.Scripting.LifecycleManagement;
namespace Basis
{
    /// <summary>How much room is left where recordings go. Asked for on another thread, since a sleeping or distant disk takes a while to answer.</summary>
    [NoAutoStaticsCleanup]
    public static class BasisRecordingDisk
    {
        private const long MillisecondsKept = 5000;

        private static readonly object changing = new object();
        private static string asked = string.Empty;
        private static long askedAt, free = -1;
        private static bool asking;

        /// <summary>Bytes, or -1 while they are not known. The answer is up to a few seconds old.</summary>
        public static long FreeBytes(string folder)
        {
            lock (changing)
            {
                bool same = folder == asked;
                if (!asking && (!same || System.Diagnostics.Stopwatch.GetTimestamp() / (System.Diagnostics.Stopwatch.Frequency / 1000) - askedAt > MillisecondsKept))
                {
                    (asking, asked) = (true, folder);
                    free = same ? free : -1;
                    ThreadPool.QueueUserWorkItem(_ => Ask(folder));
                }
                return folder == asked ? free : -1;
            }
        }

        private static void Ask(string folder)
        {
            long found = -1;
            try
            {
                string place = Path.GetFullPath(folder);
                found = new DriveInfo(Path.DirectorySeparatorChar == '\\' ? Path.GetPathRoot(place) : place).AvailableFreeSpace;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is ArgumentException)
            {
            }
            lock (changing)
            {
                (free, askedAt, asking) = (found, System.Diagnostics.Stopwatch.GetTimestamp() / (System.Diagnostics.Stopwatch.Frequency / 1000), false);
            }
        }

        /// <summary>How long the room lasts, in seconds; -1 when that is not known.</summary>
        public static double SecondsLeft(long freeBytes, float megabytesAMinute) => freeBytes < 0 || megabytesAMinute <= 0f ? -1 : freeBytes / (megabytesAMinute * 1000000.0) * 60.0;
    }
}
